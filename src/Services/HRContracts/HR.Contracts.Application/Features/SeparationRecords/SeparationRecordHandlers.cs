using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Models;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Application.Services;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Legal;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Contracts.Application.Features.SeparationRecords;

/// <summary>Separation list, newest first, at most MaxPageSize rows. <c>EmployeeIds</c> (QA-034): when set, only these
/// employees' rows — applied before the page limit, so a branch user's list is not cut to the tenant's newest rows.</summary>
public record GetSeparationRecordsQuery(IReadOnlyCollection<Guid>? EmployeeIds = null) : IRequest<IReadOnlyList<SeparationRecord>>;
public record GetSeparationRecordByIdQuery(Guid Id) : IRequest<SeparationRecord?>;
public record CreateSeparationRecordCommand(SeparationRecordDto Model, string? TransactionNote = null) : IRequest<SeparationRecordCreateResult>;
public record UpdateSeparationRecordCommand(Guid Id, SeparationRecordDto Model) : IRequest<(bool Success, string? Error)>;
/// <summary>PLAN-60 (§5): the execution replaces the publication — only on an approved record, with its decision and items, on Damascus's date.</summary>
public record ExecuteSeparationCommand(Guid Id, Guid? ActorUserId) : IRequest<(bool Success, string? Error)>;

/// <summary>
/// PLAN-60 (§5): a cancellation needs a reason; a record is never deleted. PLAN-63 (D-SEP-6): it also runs from Executing or
/// AwaitingIntervention (the caller holds <c>HrContractsApprove</c>; a reason of 20 characters or more) — the one cancel of an executed
/// separation: the record goes to Compensating and the saga compensates its parties.
/// </summary>
public record CancelSeparationCommand(Guid Id, string? Reason, Guid? ActorUserId) : IRequest<(bool Success, string? Error)>;

public class GetSeparationRecordsHandler(IContractsRepository repository) : IRequestHandler<GetSeparationRecordsQuery, IReadOnlyList<SeparationRecord>>
{
    public async Task<IReadOnlyList<SeparationRecord>> Handle(GetSeparationRecordsQuery request, CancellationToken cancellationToken)
    {
        var query = repository.SeparationRecords
            .Include(s => s.Contract)
            .AsNoTracking();
        if (request.EmployeeIds is { } employeeIds)
            query = query.Where(s => employeeIds.Contains(s.EmployeeId));
        return await query
            .OrderByDescending(s => s.EffectiveDate)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync(cancellationToken);
    }
}

public class GetSeparationRecordByIdHandler(IContractsRepository repository) : IRequestHandler<GetSeparationRecordByIdQuery, SeparationRecord?>
{
    public async Task<SeparationRecord?> Handle(GetSeparationRecordByIdQuery request, CancellationToken cancellationToken) =>
        await repository.SeparationRecords
            .Include(s => s.Contract)
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
}

public class CreateSeparationRecordHandler(SeparationRecordFactory factory)
    : IRequestHandler<CreateSeparationRecordCommand, SeparationRecordCreateResult>
{
    /// <summary>PLAN-60 (§6): the form's entry goes through the one factory, like the wizard's and the inbound requests'.</summary>
    public Task<SeparationRecordCreateResult> Handle(CreateSeparationRecordCommand request, CancellationToken cancellationToken)
    {
        var vm = request.Model;
        return factory.CreateAsync(
            new SeparationRecordDraft(vm.EmployeeId, vm.ContractId, vm.SeparationType, vm.EffectiveDate, vm.Reason, vm.Documents,
                request.TransactionNote ?? "تسجيل إنهاء خدمة")
            {
                Evidence = new SeparationEvidence(vm.EvidenceReference, vm.EvidenceDate, vm.NoticeExceptionReason),
                EvidenceFileId = vm.EvidenceFileId
            },
            cancellationToken);
    }
}

public class UpdateSeparationRecordHandler(
    IContractsRepository repository,
    SeparationRecordFactory factory,
    SeparationTypeCatalog catalog,
    SeparationClock clock)
    : IRequestHandler<UpdateSeparationRecordCommand, (bool Success, string? Error)>
{
    public const string NotDraftMessage = "يُعدَّل سجل الفصل وهو مسودة فقط.";
    public const string SubjectLockedMessage = "لا يتغير الموظف ولا العقد بعد إكمال أي بند من قائمة الإخلاء أو استثنائه.";
    public const string SourceLockedMessage = "سجل وارد من مصدر: لا يتغير موظفه ولا نوعه — يُلغى بسبب إن لم يكن صحيحاً.";

    /// <summary>
    /// PLAN-60 (§6): the substance is locked. Edits only in Draft; once an item is completed or excepted, the employee and the contract no
    /// longer change; a changed employee or contract is checked as a creation is. The status, the published flag and the old approver are
    /// never taken from a form.
    /// </summary>
    public async Task<(bool Success, string? Error)> Handle(UpdateSeparationRecordCommand request, CancellationToken cancellationToken)
    {
        var entity = await repository.GetSeparationRecordAsync(request.Id, cancellationToken);
        if (entity is null) return (false, null);
        if (entity.Status != SeparationStatus.Draft) return (false, NotDraftMessage);

        var vm = request.Model;
        // PLAN-61: a record an inbound source opened keeps the source's employee and type.
        if (entity.SourceKind != SeparationSourceKind.Manual
            && (vm.EmployeeId != entity.EmployeeId || vm.SeparationType != entity.SeparationType))
            return (false, SourceLockedMessage);

        // PLAN-61 (§1): the edited type and date against the catalog again, from the record's own creation date in Damascus.
        var evidence = new SeparationEvidence(vm.EvidenceReference, vm.EvidenceDate, vm.NoticeExceptionReason);
        var legal = await catalog.ValidateAsync(
            vm.EmployeeId, vm.SeparationType, vm.EffectiveDate, clock.DateOf(entity.CreatedAt), evidence, SeparationCheckPoint.Edit,
            cancellationToken);
        if (!legal.Success)
            return (false, legal.Error);

        var subjectChanged = vm.EmployeeId != entity.EmployeeId || vm.ContractId != entity.ContractId;
        if (subjectChanged)
        {
            var touched = await repository.SeparationChecklists.AnyAsync(
                c => c.SeparationRecordId == entity.Id && (c.IsCompleted || c.ExceptionApprovedAt != null), cancellationToken);
            if (touched)
                return (false, SubjectLockedMessage);

            var check = await factory.CheckSubjectAsync(vm.EmployeeId, vm.ContractId, entity.Id, cancellationToken);
            if (!check.Success)
                return (false, check.Error);
            entity.EmployeeId = vm.EmployeeId;
            entity.ContractId = check.ContractId;

            var transaction = await repository.ServiceTransactions
                .FirstOrDefaultAsync(t => t.SeparationRecordId == entity.Id, cancellationToken);
            if (transaction is not null)
                transaction.EmployeeId = vm.EmployeeId;
        }

        entity.SeparationType = vm.SeparationType;
        entity.EffectiveDate = vm.EffectiveDate;
        entity.Reason = string.IsNullOrWhiteSpace(vm.Reason) ? null : vm.Reason.Trim();
        entity.Documents = string.IsNullOrWhiteSpace(vm.Documents) ? null : vm.Documents.Trim();
        // An inbound Draft keeps its source reference as its evidence unless HR gives another.
        entity.EvidenceReference = string.IsNullOrWhiteSpace(vm.EvidenceReference)
            ? (entity.SourceKind != SeparationSourceKind.Manual ? entity.SourceReference : null)
            : Cut(vm.EvidenceReference, 200);
        entity.EvidenceDate = vm.EvidenceDate;
        entity.EvidenceFileId = vm.EvidenceFileId ?? entity.EvidenceFileId;
        entity.NoticeExceptionReason = legal.NoticeShortened ? Cut(vm.NoticeExceptionReason, 1000) : null;
        entity.LegalRuleStatus = legal.Rule?.Status;
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (SeparationRecordFactory.IsOpenRecordViolation(ex))
        {
            return (false, SeparationRecordFactory.OpenRecordMessage);
        }

        return (true, null);
    }

    private static string? Cut(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var clean = value.Trim();
        return clean.Length <= max ? clean : clean[..max];
    }
}

public class ExecuteSeparationHandler(
    IContractsRepository repository,
    IEventPublisher eventPublisher,
    IEmployeeLifecycleGate lifecycleGate,
    SeparationTypeCatalog catalog,
    SeparationClock clock,
    IHrCoreServiceRecordClient serviceRecords,
    IOptions<SeparationSettlementOptions>? settlementOptions = null) : IRequestHandler<ExecuteSeparationCommand, (bool Success, string? Error)>
{
    public const string NotApprovedMessage = "لا يُنفَّذ الفصل قبل اعتماده في محرك سير العمل.";
    public const string AlreadyExecutedMessage = "نُفِّذ هذا الفصل مسبقاً — بدأت رحلة الأطراف.";
    public const string NoDecisionMessage = "لا يُنفَّذ الفصل دون قرار إداري مرقّم: أصدر القرار أولاً.";
    public const string NoActorMessage = "تعذّر تحديد المستخدم الحالي — لم يُنفَّذ الفصل.";

    public static string NotYetMessage(DateOnly effective, DateOnly today) =>
        $"تاريخ النفاذ ({effective:yyyy-MM-dd}) لم يحن بعد بتوقيت دمشق (اليوم {today:yyyy-MM-dd}) — لا يُنفَّذ الفصل قبله.";

    /// <summary>
    /// PLAN-60 (§5, D-SEP-6): the order of the checks is the plan's — the status, the decision, the pre-execution items, the effective
    /// date in Damascus, the legal hold (PLAN-42, fail-closed), the service regime. Then one save: the contract ended at the effective date,
    /// its item (System), <c>Executing</c> with its actor, the transaction moved, and <c>IStartSeparationSaga</c> in the outbox — all or
    /// nothing. No other path starts the saga.
    /// </summary>
    public async Task<(bool Success, string? Error)> Handle(ExecuteSeparationCommand request, CancellationToken cancellationToken)
    {
        if (request.ActorUserId is not Guid actor || actor == Guid.Empty)
            return (false, NoActorMessage);

        var entity = await repository.GetSeparationRecordAsync(request.Id, cancellationToken);
        if (entity is null) return (false, null);
        if (SeparationWorkflowRules.IsExecutedOrLater(entity.Status))
            return (false, AlreadyExecutedMessage);
        if (entity.Status != SeparationStatus.Approved)
            return (false, NotApprovedMessage);

        // PLAN-63 (§1): the decision's number travels with the saga to HR.Core's vacated position version.
        if (entity.DecisionId is not Guid decisionId)
            return (false, NoDecisionMessage);
        var decision = await repository.AdministrativeDecisions.AsNoTracking()
            .Where(d => d.Id == decisionId)
            .Select(d => new { d.DecisionNumber })
            .FirstOrDefaultAsync(cancellationToken);
        if (decision is null)
            return (false, NoDecisionMessage);

        var checklists = await repository.SeparationChecklists
            .Where(c => c.SeparationRecordId == entity.Id)
            .ToListAsync(cancellationToken);
        var open = SeparationWorkflowRules.GetOpenPreExecutionSteps(checklists);
        if (open.Count > 0)
            return (false, $"لا يمكن تنفيذ الفصل: بنود لم تُكمل بعد: {string.Join("، ", open.Select(o => SeparationWorkflowRules.DisplayName(o.Step)))}");

        var today = clock.Today;
        if (!SeparationWorkflowRules.IsEffectiveDateReached(entity, today))
            return (false, NotYetMessage(entity.EffectiveDate, today));

        var (holdOk, holdError) = await lifecycleGate.AssertCanPublishSeparationAsync(entity.EmployeeId, cancellationToken);
        if (!holdOk)
            return (false, holdError);

        // PLAN-64 (§1, D-S2S-4): HR.Core's service record as of the effective date, read before anything changes; no answer refuses the
        // execution with its reason.
        var service = await serviceRecords.GetAsync(entity.EmployeeId, entity.EffectiveDate, cancellationToken);
        if (service.Record is not { } serviceRecord)
            return (false, service.Error ?? HrCoreServiceRecordClient.UnavailableMessage);

        // PLAN-61 (§1): the type against the employee's regime again (it may have changed since the approval), fail-closed; the regime's
        // snapshot is kept on the record from its first execution.
        var legal = await catalog.ValidateAsync(
            entity.EmployeeId, entity.SeparationType, entity.EffectiveDate, clock.DateOf(entity.CreatedAt),
            SeparationApprovalService.EvidenceOf(entity), SeparationCheckPoint.Execution, cancellationToken);
        if (!legal.Success)
            return (false, legal.Error);
        entity.LegalRuleStatus = legal.Rule?.Status ?? entity.LegalRuleStatus;
        if (string.IsNullOrWhiteSpace(entity.SourceLegalRegimeId))
            (entity.SourceLegalRegimeId, entity.PayrollRegimeCode) = SeparationRegimeValidationService.Snapshot(legal.RegimeId!);

        // The contract ends at the effective date, and its item is the service's own (System).
        var (contract, contractError) = await SeparationRecordSupport.TerminateLinkedContractAsync(repository, entity, cancellationToken);
        if (contractError is not null)
            return (false, contractError);
        var contractItem = checklists.FirstOrDefault(c => c.Step == SeparationStep.ContractTerminated);
        if (contractItem is not null && !contractItem.IsCompleted)
        {
            contractItem.IsCompleted = true;
            contractItem.CompletedAt = clock.UtcNow;
            contractItem.CompletedBy = actor;
            contractItem.SourceSystem = "HRContracts";
            contractItem.EvidenceRef = contract is null
                ? "لا عقد مرتبط بسجل الفصل"
                : $"contract:{contract.Id:D}:end:{entity.EffectiveDate:yyyy-MM-dd}";
        }

        // PLAN-64 (§1, D-SEP-3): the service snapshot, frozen on the record in this one save and carried by the saga to its parties.
        var leave = await SeparationLeaveBalanceCalculator.LoadAsync(
            repository, entity.EmployeeId, entity.EffectiveDate,
            settlementOptions?.Value.LeaveCarryOverYears ?? new SeparationSettlementOptions().LeaveCarryOverYears, cancellationToken);
        entity.ServiceStartDate = serviceRecord.ServiceStart;
        entity.ServiceInterruptionDays = serviceRecord.InterruptionDays;
        entity.LeaveDaysBalance = leave.Days;
        entity.LeaveBalanceBasis = Snapshot(leave.Basis);
        entity.ServiceRecordSummary = Snapshot(serviceRecord.SummaryAr());
        var remainingLeaveDays = (int)decimal.Floor(Math.Max(0m, leave.Days));

        await eventPublisher.StartSeparationSagaAsync(
            entity.Id,
            entity.EmployeeId,
            entity.SeparationType.ToString(),
            entity.EffectiveDate,
            cancellationToken,
            contractId: entity.ContractId,
            remainingLeaveDays: remainingLeaveDays,
            sourceLegalRegimeId: entity.SourceLegalRegimeId,
            payrollRegimeCode: entity.PayrollRegimeCode,
            decisionNumber: decision.DecisionNumber,
            service: new SeparationServiceSnapshot(entity.ServiceStartDate, entity.ServiceInterruptionDays ?? 0, leave.Days, entity.LeaveBalanceBasis ?? leave.Basis));

        // The record's transition moves its own transaction, with the actor (P-4).
        await SeparationStatusSync.TransitionAsync(
            repository, entity, SeparationStatus.Executing, actor, "تنفيذ الفصل", cancellationToken);

        await repository.SaveChangesAsync(cancellationToken);
        return (true, null);
    }

    private static string Snapshot(string value) =>
        value.Length <= SeparationRecord.MaxSnapshotTextLength ? value : value[..SeparationRecord.MaxSnapshotTextLength];
}

public class CancelSeparationHandler(IContractsRepository repository, SeparationApprovalService approvals, IEventPublisher eventPublisher)
    : IRequestHandler<CancelSeparationCommand, (bool Success, string? Error)>
{
    public const string ReasonRequiredMessage = "سبب الإلغاء إلزامي.";

    /// <summary>The intervention the record's cancel closes keeps this note with the reason.</summary>
    public const string InterventionClosedNote = "أُلغي الفصل بسبب";

    /// <summary>
    /// PLAN-60 (§5): from Draft, PendingApproval or Approved, with a reason; the transaction follows. From PendingApproval the engine's
    /// instance is withdrawn first: when it had ended, its outcome is applied and the request is judged again on the status that results.
    /// From Approved no saga exists, and a decision already issued stays linked, as history.
    /// PLAN-63 (P-6, D-SEP-6): from Executing or AwaitingIntervention, a reason of 20 characters or more; the record goes to Compensating
    /// with its actor and <c>ICancelSeparationSaga</c> is staged in the same save (the outbox); from AwaitingIntervention the record's open
    /// intervention is closed (Cancelled, with the reason), whichever page the cancel came from. A record executed before this release, or
    /// whose saga started before it, is refused («فصل سابق لـ PLAN-63 — تعويض يدوي»), nothing changed. Completed needs a corrective decision.
    /// </summary>
    public async Task<(bool Success, string? Error)> Handle(CancelSeparationCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return (false, ReasonRequiredMessage);
        var reason = request.Reason.Trim();

        var entity = await repository.GetSeparationRecordAsync(request.Id, cancellationToken);
        if (entity is null) return (false, null);

        if (SeparationWorkflowRules.IsExecutionCancel(entity.Status))
            return await CancelExecutionAsync(entity, reason, request.ActorUserId, cancellationToken);
        // Compensating → Cancelled is the compensation's own end (the saga's), never a person's second cancel.
        if (entity.Status == SeparationStatus.Compensating)
            return (false, SeparationWorkflowRules.AlreadyCompensatingMessage);

        if (SeparationWorkflowRules.RefusalFor(entity.Status, SeparationStatus.Cancelled) is { } refusal)
            return (false, refusal);

        if (entity.Status == SeparationStatus.PendingApproval)
        {
            var withdrawn = await approvals.WithdrawAsync(entity, request.ActorUserId, reason, cancellationToken);
            if (!withdrawn.Success && withdrawn.Error is not null)
                return (false, withdrawn.Error);

            // Withdrawn (back to Draft), or the instance had ended and its outcome was applied: judged again on what the record is now.
            await repository.ReloadAsync(entity, cancellationToken);
            if (SeparationWorkflowRules.RefusalFor(entity.Status, SeparationStatus.Cancelled) is { } after)
                return (false, after);
        }

        await SeparationStatusSync.TransitionAsync(repository, entity, SeparationStatus.Cancelled, request.ActorUserId, reason, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return (true, null);
    }

    private async Task<(bool Success, string? Error)> CancelExecutionAsync(
        SeparationRecord entity, string reason, Guid? actor, CancellationToken cancellationToken)
    {
        if (reason.Length < SeparationWorkflowRules.ExecutionCancelReasonMinLength)
            return (false, SeparationWorkflowRules.ExecutionCancelReasonTooShortMessage);

        // An older execution (the seed's records have no saga row; an older saga's parties marked nothing): a person undoes it by hand.
        if (!entity.CompensatesByMarker)
            return (false, SeparationWorkflowRules.LegacyExecutionCancelMessage);
        var saga = await repository.GetSeparationSagaAsync(entity.Id, cancellationToken);
        if (saga is { CompensatesByMarker: false })
            return (false, SeparationWorkflowRules.LegacyExecutionCancelMessage);
        // PLAN-63 (review): a cancel is told to a saga that exists — before it consumed its start, the person retries in a moment — and
        // never to one that completed already (the parties all acknowledged: a corrective decision, not a compensation).
        if (saga is null)
            return (false, SeparationWorkflowRules.SagaNotStartedCancelMessage);
        if (string.Equals(saga.CurrentState, "Completed", StringComparison.Ordinal))
            return (false, SeparationWorkflowRules.CompletedCancelMessage);

        if (entity.Status == SeparationStatus.AwaitingIntervention)
        {
            var open = await repository.ProcessInterventions
                .Where(i => i.SagaType == HRManagement.SharedKernel.Entities.SagaTypeNames.Separation
                            && i.CorrelationId == entity.Id
                            && i.Status == HRManagement.SharedKernel.Entities.ProcessInterventionStatuses.Open)
                .ToListAsync(cancellationToken);
            foreach (var intervention in open)
            {
                intervention.Status = HRManagement.SharedKernel.Entities.ProcessInterventionStatuses.Cancelled;
                intervention.ResolvedAt = DateTime.UtcNow;
                intervention.ResolvedBy = actor;
                var note = $"{InterventionClosedNote}: {reason}";
                intervention.ResolutionNotes = note.Length <= 500 ? note : note[..500];
            }
        }

        // The cancel and the record's status in one save: the saga is told through the outbox only if the record moved.
        await eventPublisher.CancelSeparationSagaAsync(entity.Id, reason, cancellationToken);
        await SeparationStatusSync.TransitionAsync(repository, entity, SeparationStatus.Compensating, actor, reason, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return (true, null);
    }
}
