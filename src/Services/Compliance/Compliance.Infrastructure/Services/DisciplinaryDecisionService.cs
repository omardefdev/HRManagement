using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Consumers;
using Compliance.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Compliance.Infrastructure.Services;

/// <summary>What a notification records (P-7, D-75-3).</summary>
public sealed record DisciplinaryNotificationRequest(
    DateOnly NotifiedOn,
    DisciplinaryNotificationMethod? Method,
    bool Refused,
    string? WitnessOne,
    string? WitnessTwo,
    Guid? DocumentFileId);

/// <summary>What an appeal records (P-8): the appellant, the representative's name and proof, the grounds.</summary>
public sealed record DisciplinaryAppealRequest(AppealAppellant Appellant, string? RepresentativeName, Guid? RepresentationProofFileId, string? Grounds);

/// <summary>What an appeal's decision carries (P-8).</summary>
public sealed record DisciplinaryAppealDecisionRequest(AppealOutcome? Outcome, ActionType? SubstituteType, string? Reasoning, Guid? SubstituteSanctionTypeId = null);

public sealed record DisciplinaryDecisionResult(bool Success, string? Error = null)
{
    public static readonly DisciplinaryDecisionResult Ok = new(true);

    public static DisciplinaryDecisionResult Refused(string error) => new(false, error);
}

/// <summary>
/// PLAN-75 (P-7, P-8, D-ER-3, D-75-2, D-75-3): the decision's cycle after its approval, on the server. The notification starts the appeal's
/// window (its deadline stored with it); the finality job makes a notified decision final the day after its deadline; an appeal recorded
/// inside the window is decided by an authority who took no part in the decision. <see cref="IDisciplinaryActionTaken"/> is published when
/// the decision becomes final — never before, unless its expedited execution was approved — and once: <c>OutcomePublishedAt</c> and the
/// message id from the decision make a second pass publish nothing. Every state change and its messages leave in one save.
/// </summary>
public sealed class DisciplinaryDecisionService(
    ComplianceDbContext db,
    IPublishEndpoint publish,
    IFileReferenceClient fileRefs,
    IWorkflowApprovalClient engine,
    IOptionsMonitor<DisciplineOptions> options,
    TimeProvider clock,
    ILogger<DisciplinaryDecisionService> logger)
{
    public const string ChangedMessage = "تغيّر القرار أثناء التسجيل: أعد فتح الصفحة وحاول مجدداً.";
    public const string RefusedFileMessage = "رفض مخزن الملفات الوثيقة: ارفعها أولاً ثم أعد المحاولة (FILE-002).";
    public const string ParticipantsUnknownMessage = "تعذّر التحقق ممن شارك في اعتماد القرار من محرك الاعتماد؛ أعد المحاولة.";

    /// <summary>The agency's day (Damascus) of the injected clock.</summary>
    public DateOnly Today() => DayOf(clock.GetUtcNow().UtcDateTime);

    public static DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(HrLocalTime.ToLocal(utc, HrLocalTime.DefaultZone));

    /// <summary>The decision's notification: its day, method, the acknowledgement or the refusal with two witnesses, and its document.</summary>
    public async Task<DisciplinaryDecisionResult> NotifyAsync(
        DisciplinaryAction action, DisciplinaryNotificationRequest request, Guid? actor, CancellationToken ct = default)
    {
        var approvedOn = DayOf(action.DecidedAt ?? action.UpdatedAt);
        var error = DisciplinaryDecisionRules.CheckNotification(action.DecisionState, request.NotifiedOn, approvedOn, Today(),
            request.Method, request.Refused, request.WitnessOne, request.WitnessTwo, request.DocumentFileId);
        if (error is not null)
            return DisciplinaryDecisionResult.Refused(error);

        if (!await RegisterAsync(request.DocumentFileId!.Value, nameof(DisciplinaryAction), action.Id, nameof(DisciplinaryAction.NotificationFileId), ct))
            return DisciplinaryDecisionResult.Refused(RefusedFileMessage);

        action.NotifiedOn = request.NotifiedOn;
        action.NotificationMethod = request.Method;
        action.NotificationRefused = request.Refused;
        action.RefusalWitnessOne = request.Refused ? Bounded(request.WitnessOne, 200) : null;
        action.RefusalWitnessTwo = request.Refused ? Bounded(request.WitnessTwo, 200) : null;
        action.NotificationFileId = request.DocumentFileId;
        action.NotifiedBy = actor;
        action.NotificationRecordedAt = clock.GetUtcNow().UtcDateTime;
        // D-75-2: stored now, so a later change of the setting moves no running window.
        action.AppealDeadline = DisciplinaryDecisionRules.AppealDeadline(request.NotifiedOn, options.CurrentValue.AppealWindowDays);
        action.DecisionState = DisciplinaryDecisionState.Notified;
        return await SaveAsync(ct);
    }

    /// <summary>
    /// One pass of the finality job in the current agency: every notified decision whose deadline has passed with no appeal becomes final,
    /// and its effect is published if it was not (an expedited decision's was). Returns how many became final. A second pass finds none.
    /// </summary>
    public async Task<int> RunFinalityAsync(CancellationToken ct = default)
    {
        var today = Today();
        var due = await db.DisciplinaryActions.AsNoTracking()
            .Where(a => a.DecisionState == DisciplinaryDecisionState.Notified && a.AppealDeadline != null && a.AppealDeadline < today)
            .OrderBy(a => a.AppealDeadline)
            .Select(a => a.Id)
            .Take(500)
            .ToListAsync(ct);

        var made = 0;
        foreach (var id in due)
        {
            db.ChangeTracker.Clear();
            var action = await db.DisciplinaryActions.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (action is null
                || action.AppealDeadline is not DateOnly deadline
                || !DisciplinaryDecisionRules.WindowElapsed(deadline, today)
                || !DisciplinaryDecisionRules.CanMove(action.DecisionState, DisciplinaryDecisionState.Final))
                continue;

            action.DecisionState = DisciplinaryDecisionState.Final;
            action.FinalAt = clock.GetUtcNow().UtcDateTime;
            await StageEffectIfDueAsync(action, ct);
            try
            {
                await db.SaveChangesAsync(ct);
                made++;
                logger.LogInformation("Disciplinary action {ActionId} is final: its appeal window ended on {Deadline}.", action.Id, deadline);
            }
            catch (DbUpdateConcurrencyException)
            {
                // An appeal recorded at the same moment won: the next pass reads the decision again.
                logger.LogWarning("Disciplinary action {ActionId} changed during its finality; left for the next pass.", action.Id);
            }
        }

        db.ChangeTracker.Clear();
        return made;
    }

    /// <summary>An appeal, recorded by compliance for the employee, for a notified decision on or before its deadline.</summary>
    public async Task<DisciplinaryDecisionResult> RecordAppealAsync(
        DisciplinaryAction action, DisciplinaryAppealRequest request, Guid? actor, CancellationToken ct = default)
    {
        var error = DisciplinaryDecisionRules.CheckAppealWindow(action.DecisionState, action.AppealDeadline, Today());
        if (error is null && !Enum.IsDefined(request.Appellant))
            error = DisciplinaryDecisionRules.RepresentativeMessage;
        if (error is null && string.IsNullOrWhiteSpace(request.Grounds))
            error = DisciplinaryDecisionRules.AppealGroundsMessage;
        if (error is null && request.Appellant == AppealAppellant.Representative
            && (string.IsNullOrWhiteSpace(request.RepresentativeName) || request.RepresentationProofFileId is not Guid proof || proof == Guid.Empty))
            error = DisciplinaryDecisionRules.RepresentativeMessage;
        if (error is null && await db.DisciplinaryAppeals.AnyAsync(a => a.DisciplinaryActionId == action.Id, ct))
            error = DisciplinaryDecisionRules.NotAppealableMessage;
        if (error is not null)
            return DisciplinaryDecisionResult.Refused(error);

        var appeal = new DisciplinaryAppeal
        {
            TenantId = action.TenantId,
            DisciplinaryActionId = action.Id,
            EmployeeId = action.EmployeeId,
            Appellant = request.Appellant,
            RepresentativeName = request.Appellant == AppealAppellant.Representative ? Bounded(request.RepresentativeName, 200) : null,
            Grounds = Bounded(request.Grounds, 2000)!,
            RecordedBy = actor,
            RecordedAt = clock.GetUtcNow().UtcDateTime
        };
        if (request.Appellant == AppealAppellant.Representative)
        {
            if (!await RegisterAsync(request.RepresentationProofFileId!.Value, nameof(DisciplinaryAppeal), appeal.Id,
                    nameof(DisciplinaryAppeal.RepresentationProofFileId), ct))
                return DisciplinaryDecisionResult.Refused(RefusedFileMessage);
            appeal.RepresentationProofFileId = request.RepresentationProofFileId;
        }

        db.DisciplinaryAppeals.Add(appeal);
        action.DecisionState = DisciplinaryDecisionState.Appealed;
        return await SaveAsync(ct);
    }

    /// <summary>
    /// The appeal's decision, by a holder of <c>er-decision-authority</c> who took no part in the decision (its creator, its submitter, its
    /// investigator, any approver of its request). Upheld → final; modified → final with a lighter type; revoked → annulled. A decision not
    /// executed yet publishes its effect when it becomes final (the substitute type when modified) and none when annulled; one executed
    /// before (expedited, or from before PLAN-75) publishes no second effect — its reversal is PLAN-76's. An appeal pending before PLAN-75
    /// (the old flag) is recorded first, then decided: the one change such a decision may take.
    /// </summary>
    public async Task<DisciplinaryDecisionResult> DecideAppealAsync(
        Guid actionId, DisciplinaryAppealDecisionRequest request, Guid? decider, CancellationToken ct = default) =>
        await DecideAppealAsync(actionId, request, decider, deciderEmployee: null, ct);

    /// <param name="deciderEmployee">The decider's employee (his account's <c>employee_id</c>): the inquiry's investigator never decides,
    /// whichever of his accounts he uses.</param>
    public async Task<DisciplinaryDecisionResult> DecideAppealAsync(
        Guid actionId, DisciplinaryAppealDecisionRequest request, Guid? decider, Guid? deciderEmployee, CancellationToken ct = default)
    {
        var action = await db.DisciplinaryActions.FirstOrDefaultAsync(a => a.Id == actionId, ct);
        if (action is null)
            return DisciplinaryDecisionResult.Refused(DisciplinaryDecisionRules.NotAppealedMessage);

        var appeal = await db.DisciplinaryAppeals.FirstOrDefaultAsync(a => a.DisciplinaryActionId == actionId, ct);
        var oldPending = IsOldPendingAppeal(action) && appeal is null;
        if (!oldPending && (appeal is null || appeal.DecidedAt is not null || action.DecisionState != DisciplinaryDecisionState.Appealed))
            return DisciplinaryDecisionResult.Refused(DisciplinaryDecisionRules.NotAppealedMessage);

        var (participants, verified) = await ParticipantsAsync(action, ct);
        if (!verified)
            return DisciplinaryDecisionResult.Refused(ParticipantsUnknownMessage);
        // PLAN-76 (P-6): a typed decision is modified to a lower rank of its own frozen version (the lowest cannot be modified); PLAN-75's
        // order of the four words stays for an untyped one. The substitute's effect is frozen now.
        var decided = SanctionEffectSnapshot.FromJson(action.EffectSnapshotJson);
        SanctionEffectSnapshot? substitute = null;
        var error = DisciplinaryDecisionRules.CheckAppealDecider(decider, participants)
            ?? (deciderEmployee is Guid employee && employee == await InvestigatorEmployeeAsync(action, ct) ? DisciplinaryDecisionRules.ParticipantMessage : null);
        if (error is null && decided is null)
            error = DisciplinaryDecisionRules.CheckAppealOutcome(request.Outcome, action.ActionType, request.SubstituteType, request.Reasoning);
        if (error is null && decided is not null)
        {
            error = request.Outcome is null || !Enum.IsDefined(request.Outcome.Value) ? DisciplinaryDecisionRules.OutcomeMessage
                : string.IsNullOrWhiteSpace(request.Reasoning) ? DisciplinaryDecisionRules.ReasoningMessage
                : null;
            if (error is null && request.Outcome == AppealOutcome.Modified)
            {
                var version = await db.DisciplinaryCatalogVersions.AsNoTracking().Include(v => v.Types)
                    .FirstOrDefaultAsync(v => v.Id == decided.VersionId, ct);
                var lighter = version?.Types.FirstOrDefault(t => t.Id == request.SubstituteSanctionTypeId);
                error = SanctionCatalogRules.CheckSubstitute(decided.VersionId, decided.Rank, decided.LowestRank, lighter);
                if (error is null)
                    substitute = SanctionEffectSnapshot.Of(version!, lighter!);
            }
        }

        if (error is not null)
            return DisciplinaryDecisionResult.Refused(error);

        var now = clock.GetUtcNow().UtcDateTime;
        if (appeal is null)
        {
            appeal = new DisciplinaryAppeal
            {
                TenantId = action.TenantId,
                DisciplinaryActionId = action.Id,
                EmployeeId = action.EmployeeId,
                Appellant = AppealAppellant.Employee,
                Grounds = "استئناف سُجّل قبل قاعدة الاستئناف (PLAN-75)",
                RecordedBy = decider,
                RecordedAt = now,
                RecordedForAnOldDecision = true
            };
            db.DisciplinaryAppeals.Add(appeal);
        }

        var executedBefore = action.OutcomePublishedAt is not null || action.ApprovedBeforeEngine;
        appeal.Outcome = request.Outcome;
        appeal.SubstituteType = request.Outcome == AppealOutcome.Modified ? substitute?.ActionType ?? request.SubstituteType : null;
        appeal.SubstituteSanctionTypeId = substitute?.TypeId;
        appeal.Reasoning = Bounded(request.Reasoning, 2000);
        appeal.DecidedBy = decider;
        appeal.DecidedAt = now;
        appeal.EffectPublishedBefore = executedBefore;

        if (request.Outcome == AppealOutcome.Revoked)
        {
            action.DecisionState = DisciplinaryDecisionState.Annulled;
        }
        else
        {
            if (request.Outcome == AppealOutcome.Modified)
            {
                action.EffectiveActionType = substitute?.ActionType ?? request.SubstituteType;
                if (substitute is not null)
                {
                    action.EffectiveSnapshotJson = substitute.ToJson();
                    // PLAN-76 (P-10): an executed decision's standing effect counts its periods from the first effect's day.
                    if (executedBefore && action.EffectFrom is DateOnly from)
                        action.ErasureDueOn = substitute.ErasureMonths is int months ? from.AddMonths(months) : null;
                }
            }

            action.DecisionState = DisciplinaryDecisionState.Final;
            action.FinalAt = now;
            if (!executedBefore)
                await StageEffectIfDueAsync(action, ct);
        }

        await StageAppealDecidedAsync(publish, appeal, action, executedBefore, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return DisciplinaryDecisionResult.Refused(ChangedMessage);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Two authorities deciding an old pending appeal at once: the one appeal per decision keeps the first.
            db.ChangeTracker.Clear();
            return DisciplinaryDecisionResult.Refused(DisciplinaryDecisionRules.NotAppealedMessage);
        }

        logger.LogInformation("The appeal of disciplinary action {ActionId} was decided: {Outcome}.", action.Id, appeal.Outcome);
        return DisciplinaryDecisionResult.Ok;
    }

    /// <summary>A decision from before PLAN-75 whose appeal was already pending under the old flag.</summary>
    public static bool IsOldPendingAppeal(DisciplinaryAction action) =>
        action.DecisionState == DisciplinaryDecisionState.None
        && action.ApprovalStatus == DisciplinaryApprovalStatus.Approved
        && action.AppealStatus == AppealStatus.Pending;

    /// <summary>
    /// Everyone who took part in the decision: its creator and issuer, its submitter, its inquiry's investigator, every submitter and step
    /// taker of every round (stored since PLAN-75). For a decision approved through the engine before PLAN-75 (no stored participants), the
    /// engine's own list of its instance's deciders; <c>Verified</c> is false when the engine cannot be read, and then nobody decides.
    /// </summary>
    public async Task<(IReadOnlyList<Guid?> Participants, bool Verified)> ParticipantsAsync(DisciplinaryAction action, CancellationToken ct = default)
    {
        var investigator = action.InquiryId is Guid inquiryId
            ? await db.DisciplinaryInquiries.AsNoTracking().Where(i => i.Id == inquiryId).Select(i => i.ClosedBy).FirstOrDefaultAsync(ct)
            : null;
        var participants = new List<Guid?> { action.CreatedBy, action.IssuedBy, action.SubmittedBy, action.DecidedBy, investigator };
        participants.AddRange(DisciplinaryDecisionRules.ParseDeciders(action.ApprovalDeciders).Select(id => (Guid?)id));
        var verified = true;
        if (string.IsNullOrWhiteSpace(action.ApprovalDeciders) && action.WorkflowInstanceId is Guid instance)
        {
            using var tenant = WorkflowApprovalSubmission.UseTenant(action.TenantId);
            var status = await engine.GetStatusAsync(instance, ct);
            if (status is null)
                verified = false;
            else
                participants.AddRange(status.Decisions.Select(d => d.UserId));
        }

        return (participants.Where(p => p is not null && p != Guid.Empty).Distinct().ToList(), verified);
    }

    private Task<Guid> InvestigatorEmployeeAsync(DisciplinaryAction action, CancellationToken ct) =>
        action.InquiryId is Guid inquiryId
            ? db.DisciplinaryInquiries.AsNoTracking().Where(i => i.Id == inquiryId).Select(i => i.InvestigatorEmployeeId).FirstOrDefaultAsync(ct)
            : Task.FromResult(Guid.Empty);

    private static bool IsUniqueViolation(DbUpdateException ex) => ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    /// <summary>The effect, once: staged with the state change by the caller's save; a decision already published publishes nothing.</summary>
    [StagesOutboxMessages]
    private async Task StageEffectIfDueAsync(DisciplinaryAction action, CancellationToken ct)
    {
        if (action.OutcomePublishedAt is not null || action.ApprovedBeforeEngine)
            return;
        await DisciplinaryApprovalOutcomeConsumer.StageActionTakenAsync(publish, action, Today(), ct);
        action.OutcomePublishedAt = clock.GetUtcNow().UtcDateTime;
    }

    /// <summary>
    /// PLAN-76 consumes it. Its message id comes from the appeal, so a second copy is dropped whatever its path. PLAN-76 (P-6): whether the
    /// published effect carried a sanction of the catalogue, and the effect that stands — the substitute's for «modified»; none for «revoked»
    /// or «upheld».
    /// </summary>
    [StagesOutboxMessages]
    public static Task StageAppealDecidedAsync(
        IPublishEndpoint publish, DisciplinaryAppeal appeal, DisciplinaryAction action, bool effectPublished, CancellationToken ct) =>
        publish.Publish<IDisciplinaryAppealDecided>(new
        {
            TenantId = (Guid?)action.TenantId,
            AppealId = appeal.Id,
            ActionId = action.Id,
            action.EmployeeId,
            Outcome = appeal.Outcome?.ToString() ?? string.Empty,
            ActionType = action.ActionType.ToString(),
            SubstituteActionType = appeal.SubstituteType?.ToString(),
            EffectPublished = effectPublished,
            DecidedAt = appeal.DecidedAt ?? DateTime.UtcNow,
            SourceSystem = "Compliance",
            EffectHadSnapshot = effectPublished && action.EffectSnapshotJson is not null,
            StandingEffect = appeal.Outcome == AppealOutcome.Modified
                ? DisciplinaryApprovalOutcomeConsumer.ToDto(SanctionEffectSnapshot.FromJson(action.EffectiveSnapshotJson))
                : null
        }, p => p.MessageId = DeterministicMessageId.For<IDisciplinaryAppealDecided>(appeal.Id), ct);

    private async Task<bool> RegisterAsync(Guid fileId, string entityType, Guid entityId, string field, CancellationToken ct)
    {
        try
        {
            await fileRefs.RegisterReferenceAsync(fileId,
                FileReferenceClientExtensions.BuildHolderKey(HrFileServices.Compliance, entityType, entityId, field), ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "File.Storage refused a document of {EntityType} {EntityId}.", entityType, entityId);
            return false;
        }
    }

    private async Task<DisciplinaryDecisionResult> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return DisciplinaryDecisionResult.Ok;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return DisciplinaryDecisionResult.Refused(ChangedMessage);
        }
    }

    private static string? Bounded(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
