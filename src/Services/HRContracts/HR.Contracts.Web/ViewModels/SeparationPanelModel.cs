using System.Security.Claims;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Web.ViewModels;

/// <summary>
/// PLAN-60 (P-11): what the separation pages show of a record — its status, its approval instance (link and state), its decision, its
/// clearance items by mode, who created it (or its source), and the actions its status allows the signed-in person.
/// </summary>
public sealed class SeparationPanelModel
{
    public required SeparationRecord Record { get; init; }

    public required IReadOnlyList<SeparationChecklist> Items { get; init; }

    /// <summary>PLAN-62 (§3): the clearance («براءة الذمة») item by item, as the owning services reported and closed them. Read only.</summary>
    public IReadOnlyList<SeparationClearanceItem> ClearanceItems { get; init; } = [];

    public string? EmployeeName { get; init; }

    public AdministrativeDecision? Decision { get; init; }

    public WorkflowApprovalStatusDto? Approval { get; init; }

    /// <summary>The record has an instance, and the engine did not answer about it.</summary>
    public bool ApprovalUnavailable { get; init; }

    public bool CanWrite { get; init; }

    public bool CanApprove { get; init; }

    public bool IsCreator { get; init; }

    public DateOnly TodayInDamascus { get; init; }

    /// <summary>PLAN-61 (rule 5): the type's legal source and article as the pack gives them; never invented.</summary>
    public string RuleSourceLabel { get; init; } = HR.Contracts.Application.Services.SeparationTypeCatalog.SourcePending;

    public string RuleArticleLabel { get; init; } = HR.Contracts.Application.Services.SeparationTypeCatalog.ArticlePending;

    /// <summary>PLAN-63 (P-6): the saga's parties as the page shows them (pending and done), and its mode.</summary>
    public string? SagaPendingParties { get; init; }

    public string? SagaCompletedParties { get; init; }

    public bool SagaCompensating { get; init; }

    public SeparationStatus Status => Record.Status;

    /// <summary>PLAN-63 (D-SEP-6): the cancel of an executing record is its compensation (a reason of 20 characters or more).</summary>
    public bool CancelIsCompensation => SeparationWorkflowRules.IsExecutionCancel(Status);

    public bool CanSubmit => CanWrite && Status == SeparationStatus.Draft;

    public bool CanWithdraw => CanWrite && Status == SeparationStatus.PendingApproval;

    public bool CanReopen => CanWrite && Status == SeparationStatus.Rejected;

    public bool CanIssueDecision => CanApprove && Status == SeparationStatus.Approved && Record.DecisionId is null;

    public bool CanExecute => CanApprove && Status == SeparationStatus.Approved;

    public bool CanCancel => CanApprove && SeparationWorkflowRules.IsCancellable(Status);

    public bool ItemsEditable => Status is SeparationStatus.Draft or SeparationStatus.PendingApproval or SeparationStatus.Approved;

    public bool HasOpenExceptionRequest => Items.Any(i => i.ExceptionRequestedBy is not null && !i.IsExcepted && !i.IsCompleted);
}

/// <summary>Builds <see cref="SeparationPanelModel"/> for the record pages and the wizard alike.</summary>
public sealed class SeparationPanelBuilder(
    ContractsDbContext db,
    IWorkflowApprovalClient approvals,
    IHrCoreLookupClient hrCoreLookup,
    IAuthorizationService authorization,
    HR.Contracts.Application.Features.SeparationRecords.SeparationClock clock,
    HR.Contracts.Application.Services.SeparationTypeCatalog catalog,
    ILogger<SeparationPanelBuilder> logger)
{
    public async Task<SeparationPanelModel?> BuildAsync(Guid id, ClaimsPrincipal user, CancellationToken ct)
    {
        var record = await db.SeparationRecords.AsNoTracking().Include(r => r.Contract).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (record is null)
            return null;

        var items = await db.SeparationChecklists.AsNoTracking()
            .Where(c => c.SeparationRecordId == id)
            .OrderBy(c => c.Step)
            .ToListAsync(ct);
        var clearance = await db.SeparationClearanceItems.AsNoTracking()
            .Where(c => c.SeparationRecordId == id)
            .OrderBy(c => c.Service).ThenBy(c => c.ReportedAt).ThenBy(c => c.ItemRef)
            .ToListAsync(ct);
        var decision = record.DecisionId is Guid decisionId
            ? await db.AdministrativeDecisions.AsNoTracking().FirstOrDefaultAsync(d => d.Id == decisionId, ct)
            : null;

        WorkflowApprovalStatusDto? approval = null;
        var unavailable = false;
        if (record.WorkflowInstanceId is Guid instanceId)
        {
            try
            {
                using var tenant = WorkflowApprovalSubmission.UseTenant(record.TenantId);
                approval = await approvals.GetStatusAsync(instanceId, ct);
                unavailable = approval is null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "The approval state of separation {RecordId} could not be read.", record.Id);
                unavailable = true;
            }
        }

        string? name = null;
        try
        {
            name = (await hrCoreLookup.GetEmployeesByIdsAsync([record.EmployeeId], ct)).FirstOrDefault()?.Label;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Employee name lookup failed for separation {RecordId}.", record.Id);
        }

        // PLAN-61: the rule's source and article, from the regime the execution snapshotted, else the employee's regime now.
        var regime = record.SourceLegalRegimeId;
        if (string.IsNullOrWhiteSpace(regime))
            regime = (await catalog.ResolveRegimeAsync(record.EmployeeId, ct)).RegimeId;
        var rule = HRManagement.SharedKernel.Legal.ServiceRegimeSeparationRules.GetTypeRule(
            regime, HRManagement.SharedKernel.Legal.ServiceRegimeSeparationRules.ToSeparationTypeCode(record.SeparationType.ToString()));

        var saga = await db.SeparationSagaStates.AsNoTracking()
            .Where(s => s.SeparationRecordId == record.Id)
            .OrderByDescending(s => s.UpdatedAt)
            .Select(s => new { s.PendingParties, s.CompletedParties, s.IsCompensating })
            .FirstOrDefaultAsync(ct);

        var userId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out var u) ? u : (Guid?)null;
        return new SeparationPanelModel
        {
            SagaPendingParties = saga?.PendingParties,
            SagaCompletedParties = saga?.CompletedParties,
            SagaCompensating = saga?.IsCompensating == true,
            RuleSourceLabel = HR.Contracts.Application.Services.SeparationTypeCatalog.SourceLabel(rule?.LegalSourceId),
            RuleArticleLabel = HR.Contracts.Application.Services.SeparationTypeCatalog.ArticleLabel(rule?.Article),
            Record = record,
            Items = items,
            ClearanceItems = clearance,
            EmployeeName = name,
            Decision = decision,
            Approval = approval,
            ApprovalUnavailable = unavailable,
            CanWrite = (await authorization.AuthorizeAsync(user, HrManagementPolicies.HrContractsWrite)).Succeeded,
            CanApprove = (await authorization.AuthorizeAsync(user, HrManagementPolicies.HrContractsApprove)).Succeeded,
            IsCreator = userId is not null && userId == record.CreatedBy,
            TodayInDamascus = clock.Today
        };
    }
}
