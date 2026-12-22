using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Consumers;
using Compliance.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Compliance.Infrastructure.Services;

/// <summary>
/// PLAN-46 (section 4): the disciplinary action's side of the contract. A draft or a rejected action is submitted to its chain (PLAN-75:
/// by the penalty — a warning, a suspension or «other», a dismissal), the creator, the submitter and the inquiry's investigator excluded.
/// PLAN-75: the approval opens the decision's cycle (awaiting notification) and publishes nothing, but an approved expedited execution;
/// the effect is published at finality (<see cref="DisciplinaryDecisionService"/>). Every call runs under the action's tenant.
/// </summary>
public sealed class DisciplinaryApprovalService(
    ComplianceDbContext db,
    IWorkflowApprovalClient client,
    IPublishEndpoint publish,
    ILogger<DisciplinaryApprovalService> logger,
    DisciplinarySanctionResolver sanctions)
{
    public const string EntityType = "DisciplinaryAction";
    /// <summary>The warning's chain (PLAN-46); a suspension and a dismissal take their own (PLAN-75, <see cref="DisciplinaryWorkflowRules.WorkflowCodeFor"/>).</summary>
    public const string WorkflowCode = DisciplinaryWorkflowRules.WarningWorkflowCode;

    public const string NotSubmittableMessage = "يُقدَّم الإجراء وهو مسودة أو بعد رفضه فقط.";
    public const string NotPendingMessage = "لا يوجد اعتماد جارٍ لهذا الإجراء.";
    public const string RefusedApprovalReason = "رُفض الاعتماد: سجّله منشئ الإجراء أو مقدّمه أو المحقق في تحقيقه.";
    public const string StaleChainReason = "رُفض الاعتماد: سلسلة الاعتماد لا تطابق نوع الجزاء الحالي. عدّل الإجراء وقدّمه من جديد.";

    /// <param name="employeeName">For the title the inbox shows; never a national number.</param>
    public async Task<WorkflowApprovalSubmitResult> SubmitAsync(
        DisciplinaryAction action, Guid submitter, string? employeeName, CancellationToken ct = default)
    {
        if (!DisciplinaryWorkflowRules.CanSubmit(action.ApprovalStatus))
            return new WorkflowApprovalSubmitResult(false, NotSubmittableMessage);

        // PLAN-75 (P-4): no submission without a closed inquiry, with its record, about the same employee, backing no other decision.
        var inquiry = await InquiryOfAsync(action, ct);
        var used = inquiry is not null
            && await db.DisciplinaryActions.AsNoTracking().AnyAsync(a => a.InquiryId == inquiry.Id && a.Id != action.Id, ct);
        if (DisciplinaryInquiryRules.CheckBacksDecision(inquiry, action.EmployeeId, used) is { } refusal)
            return new WorkflowApprovalSubmitResult(false, refusal);

        using var tenant = WorkflowApprovalSubmission.UseTenant(action.TenantId);

        // PLAN-76 (P-6): a decision names a type of the catalogue published for the employee's regime; its effect is frozen now, and the four
        // words and the chain follow from it. A draft or a rejected decision from before PLAN-76 takes a type before it is submitted.
        var frozen = await sanctions.FreezeAsync(action.EmployeeId, action.SanctionTypeId,
            DisciplinaryDecisionService.DayOf(DateTime.UtcNow), ct);
        if (frozen.Snapshot is not { } snapshot)
            return new WorkflowApprovalSubmitResult(false, frozen.Error);
        action.CatalogVersionId = snapshot.VersionId;
        action.EffectSnapshotJson = snapshot.ToJson();
        action.EffectiveSnapshotJson = null;
        action.ActionType = snapshot.ActionType;

        return await WorkflowApprovalSubmission.SubmitAsync(client, action.SubmissionNo, new WorkflowApprovalSubmitSteps
        {
            Request = number => StartRequest(action, inquiry!, submitter, employeeName, number),
            LinkAndSaveAsync = async (instanceId, number, token) =>
            {
                action.ApprovalStatus = DisciplinaryApprovalStatus.PendingApproval;
                action.ApprovalWorkflowCode = ExpectedWorkflowCode(action);
                // PLAN-75 (P-8): every submitter and approver of every round is a participant of the decision.
                action.ApprovalDeciders = Participants(action.ApprovalDeciders, [submitter]);
                action.WorkflowInstanceId = instanceId;
                action.SubmissionNo = number;
                action.SubmittedBy = submitter;
                action.SubmittedAt = DateTime.UtcNow;
                action.RejectionReason = null;
                await db.SaveChangesAsync(token);
            },
            SpendNumberAsync = async (number, token) =>
            {
                action.SubmissionNo = number;
                await db.SaveChangesAsync(token);
            },
            IsLinkedToAsync = (instanceId, token) =>
                db.DisciplinaryActions.AsNoTracking().AnyAsync(a => a.Id == action.Id && a.WorkflowInstanceId == instanceId
                    && a.ApprovalStatus != DisciplinaryApprovalStatus.Draft, token),
            ApplyOutcomeAsync = ApplyOutcomeAsync
        }, logger, ct);
    }

    public async Task<WorkflowApprovalWithdrawResult> WithdrawAsync(
        DisciplinaryAction action, Guid? actor, string reason, CancellationToken ct = default)
    {
        if (!DisciplinaryWorkflowRules.CanWithdraw(action.ApprovalStatus) || action.WorkflowInstanceId is not Guid instanceId)
            return new WorkflowApprovalWithdrawResult(false, NotPendingMessage);

        using var tenant = WorkflowApprovalSubmission.UseTenant(action.TenantId);
        return await WorkflowApprovalSubmission.WithdrawAsync(
            client, EntityType, action.Id, instanceId, actor, reason, ApplyOutcomeAsync, ct);
    }

    /// <summary>
    /// The one place an outcome changes an action, for the consumer and the sweep alike. Approved stages <c>IDisciplinaryActionTaken</c>
    /// with the status in one save: inside the consumer through its outbox, in the sweep through the bus outbox. An approval that names the
    /// creator or the submitter is refused and logged; an action already published is never published again.
    /// </summary>
    public async Task ApplyOutcomeAsync(IWorkflowOutcomeDecided outcome, CancellationToken ct = default)
    {
        var action = await db.DisciplinaryActions.FirstOrDefaultAsync(a => a.Id == outcome.EntityId, ct);
        var pending = action is { ApprovalStatus: DisciplinaryApprovalStatus.PendingApproval };
        if (!WorkflowOutcomeGuard.ShouldApply(action?.WorkflowInstanceId, pending, outcome, logger) || action is null)
            return;

        switch (outcome.Outcome)
        {
            case WorkflowApprovalOutcomes.Approved:
                // PLAN-75 (P-4): the investigator who closed the decision's inquiry joins its creator and its submitter.
                var investigator = (await InquiryOfAsync(action, ct))?.ClosedBy;
                // PLAN-75 (review): an instance started for another type (a start whose answer was lost, then the draft edited) never
                // approves the decision as it now stands.
                if (DisciplinaryWorkflowRules.IsDisciplinaryCode(outcome.WorkflowCode)
                    && !string.Equals(outcome.WorkflowCode, ExpectedWorkflowCode(action), StringComparison.Ordinal))
                {
                    logger.LogError("Disciplinary action {ActionId}: an approval on chain {Code} does not match its type; refused.", action.Id, outcome.WorkflowCode);
                    action.ApprovalStatus = DisciplinaryApprovalStatus.Rejected;
                    action.RejectionReason = StaleChainReason;
                    break;
                }

                if (WorkflowOutcomeGuard.HasExcludedDecider(outcome, [action.CreatedBy, action.SubmittedBy, investigator], logger))
                {
                    // Back to the authors as rejected, never published: the sweep would otherwise read it again on every cycle.
                    logger.LogError("Disciplinary action {ActionId}: an approval by its creator, submitter or investigator was refused.", action.Id);
                    action.ApprovalStatus = DisciplinaryApprovalStatus.Rejected;
                    action.RejectionReason = RefusedApprovalReason;
                    break;
                }

                action.ApprovalStatus = DisciplinaryApprovalStatus.Approved;
                // PLAN-75 (P-7, D-ER-3): the approval opens the decision's cycle and publishes nothing; the effect waits for finality.
                if (action.DecisionState == DisciplinaryDecisionState.None)
                    action.DecisionState = DisciplinaryDecisionState.AwaitingNotification;
                action.ApprovalDeciders = Participants(action.ApprovalDeciders, Deciders(outcome));
                // An expedited execution the chain approved with its stored reason is executed now, once; its notification and appeal go on.
                if (action.ExpeditedExecution && !string.IsNullOrWhiteSpace(action.ExpeditedReason)
                    && action.OutcomePublishedAt is null && !action.ApprovedBeforeEngine)
                {
                    // PLAN-76 (P-6): the effect's day is the approval's, in Damascus's calendar.
                    await DisciplinaryApprovalOutcomeConsumer.StageActionTakenAsync(publish, action,
                        DisciplinaryDecisionService.DayOf(outcome.DecidedAt == default ? DateTime.UtcNow : outcome.DecidedAt), ct);
                    action.OutcomePublishedAt = DateTime.UtcNow;
                }

                break;
            case WorkflowApprovalOutcomes.Rejected:
                action.ApprovalStatus = DisciplinaryApprovalStatus.Rejected;
                action.RejectionReason = outcome.Reason;
                action.ApprovalDeciders = Participants(action.ApprovalDeciders, Deciders(outcome));
                break;
            default:
                // Withdrawn: back to a draft that can be edited and submitted again under the next number.
                action.ApprovalStatus = DisciplinaryApprovalStatus.Draft;
                break;
        }

        action.DecidedBy = outcome.DecidedByUserId;
        action.DecidedAt = outcome.DecidedAt;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Disciplinary action {ActionId} is {Status} after instance {InstanceId}.", action.Id, action.ApprovalStatus, outcome.InstanceId);
    }

    /// <summary>PLAN-75 (P-8): everyone who took a step of the request (approved or rejected) and its last decider.</summary>
    private static IEnumerable<Guid?> Deciders(IWorkflowOutcomeDecided outcome) =>
        (outcome.Decisions ?? []).Select(d => d.UserId).Append(outcome.DecidedByUserId);

    /// <summary>
    /// PLAN-75 (P-8, review): the participants stored on the decision, accumulated over every round (submitters and step takers), none of
    /// whom decides its appeal. The column holds up to ten ids; the earliest are kept.
    /// </summary>
    private static string? Participants(string? stored, IEnumerable<Guid?> more)
    {
        var ids = DisciplinaryDecisionRules.ParseDeciders(stored)
            .Concat(more.Where(id => id is not null && id != Guid.Empty).Select(id => id!.Value))
            .Distinct()
            .Take(10)
            .Select(id => id.ToString("D"))
            .ToList();
        return ids.Count == 0 ? null : string.Join(',', ids);
    }

    /// <summary>
    /// PLAN-76 (P-6): the chain a decision's approval must come from — by the frozen sanction's category for a typed decision (minor, major,
    /// dismissal), by PLAN-75's four words for an untyped one.
    /// </summary>
    public static string ExpectedWorkflowCode(DisciplinaryAction action) =>
        SanctionEffectSnapshot.FromJson(action.EffectSnapshotJson) is { } snapshot
            ? SanctionCatalogRules.WorkflowCodeFor(snapshot.Category)
            : DisciplinaryWorkflowRules.WorkflowCodeFor(action.ActionType);

    private Task<DisciplinaryInquiry?> InquiryOfAsync(DisciplinaryAction action, CancellationToken ct) =>
        action.InquiryId is Guid inquiryId
            ? db.DisciplinaryInquiries.AsNoTracking().FirstOrDefaultAsync(i => i.Id == inquiryId, ct)
            : Task.FromResult<DisciplinaryInquiry?>(null);

    /// <summary>A fact the engine accepts: 200 characters at most.</summary>
    private static string Fact(string value) => value.Length > 190 ? value[..190] + "…" : value;

    private static WorkflowApprovalStartRequest StartRequest(
        DisciplinaryAction action, DisciplinaryInquiry inquiry, Guid submitter, string? employeeName, int number)
    {
        var excluded = new[] { action.CreatedBy, submitter, inquiry.ClosedBy }
            .Where(id => id is not null && id != Guid.Empty)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        var type = SanctionEffectSnapshot.FromJson(action.EffectSnapshotJson)?.NameAr ?? TypeLabel(action.ActionType);
        var title = string.IsNullOrWhiteSpace(employeeName) || employeeName.Any(char.IsDigit)
            ? $"إجراء تأديبي — {type}"
            : $"إجراء تأديبي — {employeeName.Trim()} — {type}";

        var facts = new Dictionary<string, string>
        {
            ["actionType"] = type,
            ["employeeId"] = action.EmployeeId.ToString("D"),
            ["issuedAt"] = action.IssuedAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
        };
        // PLAN-76 (P-6): every approver sees the sanction's name, its legal reference and its effect in words, as frozen now.
        if (SanctionEffectSnapshot.FromJson(action.EffectSnapshotJson) is { } snapshot)
        {
            facts["sanctionName"] = Fact(snapshot.NameAr);
            facts["sanctionLegalReference"] = Fact(snapshot.LegalReference);
            facts["sanctionEffect"] = Fact(snapshot.EffectInWords());
            if (snapshot.IsLab)
                facts["sanctionLab"] = "مختبري — ليست قيماً قانونية";
        }
        if (action.ComplaintId is Guid complaint)
            facts["complaintId"] = complaint.ToString("D");
        // PLAN-75 (P-7): an expedited execution is asked for with its reason, which every approver sees.
        if (action.ExpeditedExecution)
        {
            facts["expeditedExecution"] = "تنفيذ معجّل قبل مضي مهلة الاستئناف";
            facts["expeditedReason"] = Fact(action.ExpeditedReason ?? string.Empty);
        }
        // PLAN-75 (P-4): every approver sees the inquiry the decision rests on.
        facts["inquiryClosedOn"] = (inquiry.ClosedAt ?? inquiry.UpdatedAt).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        facts["inquiryHearing"] = inquiry.Hearing == InquiryHearing.WaivedInWriting ? "تنازل خطياً عن سماع أقواله" : "سُمعت أقواله";
        facts["inquiryConclusion"] = Fact(inquiry.Conclusion ?? string.Empty);

        return new WorkflowApprovalStartRequest(
            EntityType,
            action.Id,
            // PLAN-75 (P-6): the chain follows the penalty; PLAN-76: the sanction's category.
            ExpectedWorkflowCode(action),
            $"{EntityType}:{action.Id:D}:{number}",
            excluded,
            null,
            title.Length > 300 ? title[..300] : title,
            $"/ui/compliance/DisciplinaryActions/Details/{action.Id:D}",
            facts,
            action.EmployeeId);
    }

    private static string TypeLabel(ActionType type) => type switch
    {
        ActionType.Warning => "إنذار",
        ActionType.Suspension => "إيقاف",
        ActionType.Dismissal => "فصل",
        _ => "أخرى"
    };
}
