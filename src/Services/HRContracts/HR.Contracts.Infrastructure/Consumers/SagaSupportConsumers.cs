using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Archiving;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Contracts.Infrastructure.Consumers;

public class ProcessInterventionRequestedConsumer(
    ContractsDbContext db,
    ILogger<ProcessInterventionRequestedConsumer> logger) : IConsumer<IProcessInterventionRequested>
{
    public async Task Consume(ConsumeContext<IProcessInterventionRequested> context)
    {
        var m = context.Message;
        if (m.SagaType is not (SagaTypeNames.Separation or SagaTypeNames.Hire))
            return;

        var exists = await db.ProcessInterventions.AnyAsync(
            i => i.SagaType == m.SagaType
                 && i.CorrelationId == m.CorrelationId
                 && i.Status == ProcessInterventionStatuses.Open,
            context.CancellationToken);
        if (exists)
            return;

        db.ProcessInterventions.Add(new ProcessIntervention
        {
            SagaType = m.SagaType,
            CorrelationId = m.CorrelationId,
            Reason = m.Reason,
            FailedParty = m.FailedParty,
            Status = ProcessInterventionStatuses.Open,
            TenantId = m.TenantId ?? Guid.Empty
        });
        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogWarning(
            "Process intervention opened {SagaType} {CorrelationId}: {Reason}",
            m.SagaType, m.CorrelationId, m.Reason);
    }
}

/// <summary>
/// Completes and archives the separation once every saga party has succeeded.
/// <para>
/// Archival used to happen the moment the saga was published, which declared the separation
/// finished before any party had acknowledged. A party failing afterwards then left an archived
/// record of work that never completed. Archival now depends on the saga's own success signal.
/// </para>
/// </summary>
public class SeparationSagaFinalizedConsumer(
    ContractsDbContext db,
    IContractsRepository repository,
    ILogger<SeparationSagaFinalizedConsumer> logger) : IConsumer<ISeparationSagaFinalized>
{
    public const string CompletedReason = "اكتملت رحلة الفصل: أقرّت جميع الأطراف الإلزامية (النظام)";

    /// <summary>PLAN-63 (P-6): the compensation's end, the system as the actor.</summary>
    public const string CancelledReason = "اكتمل التعويض: أُلغي الفصل (النظام)";

    /// <summary>PLAN-63 (P-5): an intervention the saga's end left open (a late acknowledgement ended it, no person resumed it).</summary>
    public const string InterventionClosedByEndNote = "اكتملت الأطراف بعد التدخل (النظام)";

    /// <summary>
    /// PLAN-63 (review): a cancel staged while the saga completed (every party acknowledged first): the separation is complete and is not
    /// cancelled; a person's intervention says so — undoing it now needs a corrective decision.
    /// </summary>
    public const string CancelAfterCompletionReason = "ورد إلغاء الفصل بعد اكتمال أطرافه: اكتمل الفصل ولم يُلغَ — يلزم قرار تصحيحي";

    /// <summary>The interventions that outlive the saga's end: a person closes each (HR.Core's refusal after the completion, a late cancel).</summary>
    public static bool OutlivesTheEnd(string? reason) =>
        reason is not null
        && (reason.StartsWith("تعذر تطبيق الحالة في HR.Core", StringComparison.Ordinal)
            || reason.StartsWith(CancelAfterCompletionReason, StringComparison.Ordinal));

    /// <summary>The clearance items a cancelled separation gives back.</summary>
    public const string WithdrawnByCancelEvidence = "separation-cancelled";

    /// <summary>
    /// PLAN-60 (§5): a successful saga completes the record — <c>Executing</c> (or <c>AwaitingIntervention</c> resumed) → <c>Completed</c> —
    /// and its own transaction, found by <c>SeparationRecordId</c>, follows. The saga's row is the parties' truth: an item of a party it
    /// counts as done is completed here if its acknowledgement has not been stamped yet, so <c>Completed</c> always means every mandatory
    /// party acknowledged. The actor is the system (null), named in the reason.
    /// </summary>
    public async Task Consume(ConsumeContext<ISeparationSagaFinalized> context)
    {
        var message = context.Message;
        if (!message.Success)
        {
            // PLAN-63 (P-6): the compensation ended — the record and its transaction are cancelled; anything else stays as it is, visible.
            if (message.Cancelled)
                await CancelledAsync(context, message.SeparationRecordId, context.CancellationToken);
            return;
        }

        // PLAN-62: serialized with the clearance's events of this record (its two clearance items).
        await SeparationClearanceChecklist.LockAsync(db, message.SeparationRecordId, context.CancellationToken);
        var record = await db.SeparationRecords.FirstOrDefaultAsync(r => r.Id == message.SeparationRecordId, context.CancellationToken);
        if (record is null || record.Status == SeparationStatus.Completed)
            return;
        // PLAN-63 (review): the record's cancel was staged while the saga completed — the parties all acknowledged, ISeparationCompleted is
        // out: the record completes (through AwaitingIntervention, its transaction along) and a person is told the cancel came too late.
        var cancelCameTooLate = record.Status == SeparationStatus.Compensating;
        if (cancelCameTooLate)
            await SeparationStatusSync.TransitionAsync(
                repository, record, SeparationStatus.AwaitingIntervention, null, CancelAfterCompletionReason, context.CancellationToken);
        if (record.Status is not (SeparationStatus.Executing or SeparationStatus.AwaitingIntervention))
        {
            logger.LogWarning("Separation {RecordId} finalized while {Status}; left as it is.", record.Id, record.Status);
            return;
        }

        var saga = await db.SeparationSagaStates.AsNoTracking()
            .FirstOrDefaultAsync(x => x.SeparationRecordId == record.Id, context.CancellationToken);
        var acknowledged = (saga?.CompletedParties ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var items = await db.SeparationChecklists
            .Where(c => c.SeparationRecordId == record.Id && c.CompletionMode == SeparationStepCompletionMode.PartyAck && !c.IsCompleted)
            .ToListAsync(context.CancellationToken);
        foreach (var item in items.Where(i => acknowledged.Contains(i.PartyName, StringComparer.OrdinalIgnoreCase)))
        {
            // PLAN-62 (§3): the two clearance items follow their clearance, not the acknowledgement alone; they stay open with their note
            // until their service's items are closed. The record still completes on its date (D-SEP-5).
            if (SeparationClearanceRules.ServiceFor(item.Step) is not null)
            {
                item.EvidenceRef ??= $"saga:{item.PartyName}";
                continue;
            }

            item.IsCompleted = true;
            item.CompletedAt = DateTime.UtcNow;
            item.SourceSystem = item.PartyName;
            item.EvidenceRef ??= $"saga:{item.PartyName}";
        }

        var clearanceItems = await db.SeparationClearanceItems.Where(i => i.SeparationRecordId == record.Id).ToListAsync(context.CancellationToken);
        await SeparationClearanceChecklist.CompleteClearItemsAsync(
            db, record, SeparationClearanceRules.ReportedServices(record), clearanceItems, context.CancellationToken);

        if (record.Status == SeparationStatus.AwaitingIntervention)
            await SeparationStatusSync.TransitionAsync(
                repository, record, SeparationStatus.Executing, null, "استئناف آلي عند اكتمال الأطراف (النظام)", context.CancellationToken);
        await SeparationStatusSync.TransitionAsync(
            repository, record, SeparationStatus.Completed, null, CompletedReason, context.CancellationToken);
        await CloseOpenInterventionsAsync(record.Id, context.CancellationToken);
        if (cancelCameTooLate)
        {
            db.ProcessInterventions.Add(new ProcessIntervention
            {
                SagaType = SagaTypeNames.Separation,
                CorrelationId = record.Id,
                Reason = CancelAfterCompletionReason,
                Status = ProcessInterventionStatuses.Open,
                TenantId = record.TenantId
            });
            logger.LogWarning("Separation {RecordId}: its cancel came after every party acknowledged; completed, an intervention is open.", record.Id);
        }

        await db.SaveChangesAsync(context.CancellationToken);
    }

    /// <summary>
    /// PLAN-63 (P-6): <c>Cancelled=true</c> — the record <c>Cancelled</c> (through Compensating when an intervention still held it) and its
    /// transaction <c>Cancelled</c>, found by <c>SeparationRecordId</c>, in one save; its open clearance items withdrawn and its clearance
    /// status recomputed; an intervention its end left open closed. Idempotent: a record already cancelled is left as it is.
    /// </summary>
    private async Task CancelledAsync(ConsumeContext context, Guid separationRecordId, CancellationToken ct)
    {
        await SeparationClearanceChecklist.LockAsync(db, separationRecordId, ct);
        var record = await db.SeparationRecords.FirstOrDefaultAsync(r => r.Id == separationRecordId, ct);
        if (record is null || record.Status == SeparationStatus.Cancelled)
            return;
        if (!SeparationWorkflowRules.RunningStatuses.Contains(record.Status))
        {
            logger.LogWarning("Separation {RecordId} cancelled by its saga while {Status}; left as it is.", record.Id, record.Status);
            return;
        }

        var reason = record.CancellationReason ?? CancelledReason;
        if (record.Status != SeparationStatus.Compensating)
            await SeparationStatusSync.TransitionAsync(repository, record, SeparationStatus.Compensating, null, reason, ct);
        // The cancel's own reason stays the record's; the actor is the system (null).
        await SeparationStatusSync.TransitionAsync(repository, record, SeparationStatus.Cancelled, null, reason, ct);

        var items = await db.SeparationClearanceItems.Where(i => i.SeparationRecordId == record.Id).ToListAsync(ct);
        foreach (var item in items.Where(i => i.Status == SeparationClearanceItemStatus.Open))
        {
            item.Status = SeparationClearanceItemStatus.Withdrawn;
            item.Resolution = SeparationClearanceResolutions.Withdrawn;
            item.EvidenceRef = WithdrawnByCancelEvidence;
            item.ClosedAt = DateTime.UtcNow;
        }

        var status = SeparationClearanceRules.Compute(SeparationClearanceRules.ReportedServices(record), items);
        if (status != record.ClearanceStatus)
        {
            record.ClearanceStatus = status;
            await context.Publish<ISeparationClearanceStatusChanged>(new
            {
                SeparationRecordId = record.Id,
                record.EmployeeId,
                Status = status.ToString(),
                OpenItems = SeparationClearanceRules.OpenCount(items),
                ChangedAt = DateTime.UtcNow,
                TenantId = record.TenantId == Guid.Empty ? (Guid?)null : record.TenantId,
                SchemaVersion = 1
            }, ct);
        }

        await CloseOpenInterventionsAsync(record.Id, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task CloseOpenInterventionsAsync(Guid separationRecordId, CancellationToken ct)
    {
        var open = await db.ProcessInterventions
            .Where(i => i.SagaType == SagaTypeNames.Separation && i.CorrelationId == separationRecordId
                        && i.Status == ProcessInterventionStatuses.Open)
            .ToListAsync(ct);
        // PLAN-63 (review): a refusal after the completion (or a late cancel) is a person's to close, never the end's.
        foreach (var intervention in open.Where(i => !OutlivesTheEnd(i.Reason)))
        {
            intervention.Status = ProcessInterventionStatuses.Resolved;
            intervention.ResolvedAt = DateTime.UtcNow;
            intervention.ResolutionNotes = InterventionClosedByEndNote;
        }
    }
}

/// <summary>
/// PLAN-60 (§4): a party's acknowledgement of the execution completes its own PartyAck item — IsCompleted, the party's evidence, the party
/// as the source, no person (CompletedBy null is allowed here only). It generalises FUN-002-B's PayrollSettled stamp to the eight parties.
/// PLAN-62 (§3): AssetsReturned and ItAccessRevoked keep the acknowledgement and complete with their clearance (an acknowledgement
/// <c>:clear</c> at once, <c>open={n}</c> when the service's items are closed or withdrawn).
/// Only while the record is executing (or waiting for an intervention) and its saga is not compensating: a compensation's acknowledgement
/// completes nothing.
/// </summary>
public class SeparationPartyAckChecklistConsumer(
    ContractsDbContext db,
    ILogger<SeparationPartyAckChecklistConsumer> logger) : IConsumer<ISeparationPartyCompleted>
{
    public async Task Consume(ConsumeContext<ISeparationPartyCompleted> context)
    {
        var m = context.Message;
        if (SeparationChecklistDefaults.StepForParty(m.Party) is not SeparationStep step)
            return;

        var record = await db.SeparationRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == m.SeparationRecordId, context.CancellationToken);
        if (record?.Status == SeparationStatus.Completed)
        {
            await ReplaceFinalizePlaceholderAsync(m, step, context.CancellationToken);
            return;
        }

        if (m.Compensated)
        {
            logger.LogInformation("Separation {RecordId}: {Party}'s acknowledgement of a compensation completes no item.", m.SeparationRecordId, m.Party);
            return;
        }

        if (record is null || record.Status is not (SeparationStatus.Executing or SeparationStatus.AwaitingIntervention))
            return;

        // PLAN-63 (P-5): the saga's mode, not its state's name — any acknowledgement while compensating (or after the cancel) completes
        // no item, wherever the saga waits (an intervention included).
        var saga = await db.SeparationSagaStates.AsNoTracking()
            .Where(s => s.SeparationRecordId == m.SeparationRecordId)
            .Select(s => new { s.CurrentState, s.IsCompensating })
            .FirstOrDefaultAsync(context.CancellationToken);
        if (saga is not null && (saga.IsCompensating || saga.CurrentState == "Cancelled"))
        {
            logger.LogInformation("Separation {RecordId}: {Party}'s acknowledgement while compensating completes no item.", m.SeparationRecordId, m.Party);
            return;
        }

        var clearanceService = SeparationClearanceRules.ServiceFor(step);
        if (clearanceService is not null)
            await SeparationClearanceChecklist.LockAsync(db, m.SeparationRecordId, context.CancellationToken);

        var item = await db.SeparationChecklists.FirstOrDefaultAsync(
            c => c.SeparationRecordId == m.SeparationRecordId && c.Step == step, context.CancellationToken);
        if (item is null || item.IsCompleted || item.CompletionMode != SeparationStepCompletionMode.PartyAck)
            return;

        var evidence = string.IsNullOrWhiteSpace(m.EvidenceRef) ? $"ack:{m.Party}" : m.EvidenceRef;
        if (clearanceService is not null)
        {
            // PLAN-62 (§3): AssetsReturned and ItAccessRevoked complete when every item of their service is closed or withdrawn. The
            // acknowledgement is kept on the item; «بنود مفتوحة: n» shows while items are open.
            item.EvidenceRef = evidence.Length > 256 ? evidence[..256] : evidence;
            var tracked = await db.SeparationRecords.FirstAsync(r => r.Id == m.SeparationRecordId, context.CancellationToken);
            var clearanceItems = await db.SeparationClearanceItems
                .Where(i => i.SeparationRecordId == m.SeparationRecordId)
                .ToListAsync(context.CancellationToken);
            var reported = SeparationClearanceRules.ReportedServices(tracked);
            var nothingOpen = SeparationClearanceRules.OpenInEvidence(m.EvidenceRef) == 0;
            if (nothingOpen || SeparationClearanceRules.IsServiceClear(clearanceService, reported, clearanceItems))
            {
                SeparationClearanceChecklist.Complete(item, byClosure: !nothingOpen);
                item.SourceSystem = m.Party;
            }
            else
            {
                var open = SeparationClearanceRules.OpenInEvidence(m.EvidenceRef) ?? SeparationClearanceRules.OpenCount(clearanceItems, clearanceService);
                item.Notes = SeparationClearanceRules.OpenItemsNote(open);
            }

            await db.SaveChangesAsync(context.CancellationToken);
            return;
        }

        item.IsCompleted = true;
        item.CompletedAt = DateTime.UtcNow;
        item.CompletedBy = null;
        item.EvidenceRef = evidence;
        item.SourceSystem = m.Party;
        await db.SaveChangesAsync(context.CancellationToken);
    }

    /// <summary>
    /// PLAN-62: the saga's finalize can be consumed before the last party's acknowledgement, and then writes <c>saga:{Party}</c> on that
    /// party's item. The party's own evidence (for Auth.Directory, the confirmed cut-off) replaces that placeholder and nothing else: the
    /// item's completion, its time and its source stay as the finalize wrote them; an item with any other evidence is left as it is.
    /// </summary>
    private async Task ReplaceFinalizePlaceholderAsync(ISeparationPartyCompleted m, SeparationStep step, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(m.EvidenceRef))
            return;
        var clearanceService = SeparationClearanceRules.ServiceFor(step);
        if (clearanceService is not null)
            await SeparationClearanceChecklist.LockAsync(db, m.SeparationRecordId, ct);

        var item = await db.SeparationChecklists.FirstOrDefaultAsync(c => c.SeparationRecordId == m.SeparationRecordId && c.Step == step, ct);
        var placeholder = $"saga:{item?.PartyName}";
        if (item?.EvidenceRef is not { } current || item.CompletionMode != SeparationStepCompletionMode.PartyAck
            || !(current == placeholder || current.StartsWith(placeholder + ";", StringComparison.Ordinal)))
            return;

        // The placeholder alone, or followed by what the clearance added when it closed (";clearance:closed"), which is kept.
        var evidence = m.EvidenceRef + current[placeholder.Length..];
        item.EvidenceRef = evidence.Length > 256 ? evidence[..256] : evidence;
        if (clearanceService is not null && !item.IsCompleted)
        {
            var open = SeparationClearanceRules.OpenCount(
                await db.SeparationClearanceItems.Where(i => i.SeparationRecordId == m.SeparationRecordId).ToListAsync(ct), clearanceService);
            if (open > 0)
                item.Notes = SeparationClearanceRules.OpenItemsNote(open);
        }

        logger.LogInformation("Separation {RecordId}: {Party}'s acknowledgement replaced the finalize's placeholder on {Step}.",
            m.SeparationRecordId, m.Party, step);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// PLAN-63 (§3, P-9): HR.Contracts' separation party, the first of the saga's parties (through <see cref="PartyAckFlow"/>).
/// <list type="bullet">
/// <item>Its execution cancels the leaver's pending leave and advance requests («إنهاء خدمة», the separation's marker), and his approved
/// leaves that start after the effective date through the leave's own cancellation (the balance credited back, the transaction
/// cancelled, <c>ILeaveCancelled</c> published here); evidence <c>contracts:leave={n}:advance={m}</c> (its item PendingRequestsClosed).</item>
/// <item>Its compensation gives back the contract the execution ended (its status and end date before), the pending requests it cancelled
/// (Pending again), and lists the approved leaves it cancelled for manual re-entry on the separation's transaction — never publishing an
/// approval again. Nothing older is touched: every step filters on this separation's marker.</item>
/// </list>
/// </summary>
public class ContractsSeparationPartyConsumer(
    ContractsDbContext db,
    IContractsRepository repository,
    ILogger<ContractsSeparationPartyConsumer> logger) : IConsumer<IExecuteSeparationParty>
{
    public const string SeparationCancellationReason = "إنهاء خدمة";
    public const string ReEntryNote = "إجازات معتمدة أُلغيت بإنهاء الخدمة ثم أُلغي الفصل — تُعاد يدوياً";

    public async Task Consume(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        if (!string.Equals(m.Party, ProcessParties.Contracts, StringComparison.OrdinalIgnoreCase))
            return;

        await PartyAckFlow.RunAsync(context, async () =>
        {
            var evidence = m.Compensate ? await CompensateAsync(m, context.CancellationToken) : await ExecuteAsync(context);
            await context.Publish<ISeparationPartyCompleted>(new
            {
                m.SeparationRecordId,
                m.EmployeeId,
                m.Party,
                EvidenceRef = evidence,
                m.CorrelationId,
                m.TenantId,
                Compensated = m.Compensate
            });
        }, ex => context.Publish<ISeparationPartyFaulted>(new
        {
            m.SeparationRecordId,
            m.EmployeeId,
            m.Party,
            Reason = ex.Message,
            m.CorrelationId,
            m.TenantId,
            Compensated = m.Compensate
        }));
    }

    private async Task<string> ExecuteAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var ct = context.CancellationToken;
        // One command of this separation at a time (the bus runs up to eight of the endpoint at once).
        await SeparationClearanceChecklist.LockAsync(db, m.SeparationRecordId, ct);

        var pendingLeaves = await db.LeaveRequests
            .Where(l => l.EmployeeId == m.EmployeeId && l.Status == ApprovalStatus.Pending)
            .ToListAsync(ct);
        foreach (var leave in pendingLeaves)
            Mark(leave, m.SeparationRecordId, ApprovalStatus.Pending);

        var pendingAdvances = await db.AdvanceRequests
            .Where(a => a.EmployeeId == m.EmployeeId && a.Status == ApprovalStatus.Pending)
            .ToListAsync(ct);
        foreach (var advance in pendingAdvances)
        {
            advance.Status = ApprovalStatus.Cancelled;
            advance.CancelledBySeparationId = m.SeparationRecordId;
            advance.CancellationReason = SeparationCancellationReason;
        }

        var effective = DateOnly.FromDateTime(m.EffectiveDate);
        var approvedLater = await db.LeaveRequests
            .Where(l => l.EmployeeId == m.EmployeeId && l.Status == ApprovalStatus.Approved && l.StartDate > effective)
            .ToListAsync(ct);
        var approvedCancelled = 0;
        foreach (var leave in approvedLater)
        {
            if (!await LeaveCancellation.CancelApprovedAsync(repository, leave, null, $"{SeparationCancellationReason} (النظام)", ct))
                continue;
            leave.CancelledBySeparationId = m.SeparationRecordId;
            leave.StatusBeforeSeparation = ApprovalStatus.Approved;
            leave.CancellationReason = SeparationCancellationReason;
            approvedCancelled++;
            // PLAN-63 (§3): the leave's own cancellation's event, published by this party (Payroll and HR.Core consume it).
            await context.Publish<ILeaveCancelled>(new
            {
                TransactionId = leave.ServiceTransactionId ?? Guid.Empty,
                LeaveRequestId = leave.Id,
                leave.EmployeeId,
                CancelledBy = Guid.Empty,
                OccurredAt = DateTime.UtcNow,
                m.CorrelationId,
                SourceSystem = "HR.Contracts",
                LeaveType = leave.LeaveType.ToString(),
                StartDate = leave.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                EndDate = leave.EndDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                leave.DurationDays
            }, ct);
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Separation {Id}: HR.Contracts closed {Leaves} leave(s) ({Approved} approved later) and {Advances} advance(s).",
            m.SeparationRecordId, pendingLeaves.Count + approvedCancelled, approvedCancelled, pendingAdvances.Count);
        return $"contracts:leave={pendingLeaves.Count + approvedCancelled}:advance={pendingAdvances.Count}";
    }

    private static void Mark(LeaveRequest leave, Guid separationRecordId, ApprovalStatus before)
    {
        leave.Status = ApprovalStatus.Cancelled;
        leave.CancelledBySeparationId = separationRecordId;
        leave.StatusBeforeSeparation = before;
        leave.CancellationReason = SeparationCancellationReason;
    }

    private async Task<string> CompensateAsync(IExecuteSeparationParty m, CancellationToken ct)
    {
        await SeparationClearanceChecklist.LockAsync(db, m.SeparationRecordId, ct);

        var contracts = await db.Contracts
            .Where(c => c.EmployeeId == m.EmployeeId && c.TerminatedBySeparationId == m.SeparationRecordId)
            .ToListAsync(ct);
        foreach (var contract in contracts)
        {
            contract.Status = contract.StatusBeforeSeparation ?? contract.Status;
            contract.EndDate = contract.EndDateBeforeSeparation;
            contract.TerminatedBySeparationId = null;
            contract.StatusBeforeSeparation = null;
            contract.EndDateBeforeSeparation = null;
        }

        var leaves = await db.LeaveRequests
            .Where(l => l.EmployeeId == m.EmployeeId && l.CancelledBySeparationId == m.SeparationRecordId)
            .ToListAsync(ct);
        var restoredLeaves = 0;
        foreach (var leave in leaves.Where(l => l.StatusBeforeSeparation == ApprovalStatus.Pending && l.Status == ApprovalStatus.Cancelled))
        {
            leave.Status = ApprovalStatus.Pending;
            leave.CancelledBySeparationId = null;
            leave.StatusBeforeSeparation = null;
            leave.CancellationReason = null;
            restoredLeaves++;
        }

        var advances = await db.AdvanceRequests
            .Where(a => a.EmployeeId == m.EmployeeId && a.CancelledBySeparationId == m.SeparationRecordId && a.Status == ApprovalStatus.Cancelled)
            .ToListAsync(ct);
        foreach (var advance in advances)
        {
            advance.Status = ApprovalStatus.Pending;
            advance.CancelledBySeparationId = null;
            advance.CancellationReason = null;
        }

        // The approved leaves this separation cancelled stay cancelled (no approval is ever published again): listed for re-entry.
        var reEnter = leaves.Where(l => l.StatusBeforeSeparation == ApprovalStatus.Approved).Select(l => l.Id).ToList();
        if (reEnter.Count > 0)
        {
            var transaction = await db.ServiceTransactions.Include(t => t.StateHistory)
                .FirstOrDefaultAsync(t => t.SeparationRecordId == m.SeparationRecordId, ct);
            var line = $"{ReEntryNote}: {string.Join("، ", reEnter)}";
            if (transaction is not null && !transaction.StateHistory.Any(h => h.Reason == line))
            {
                var before = transaction.StateHistory.Count;
                transaction.AppendHistory(null, line);
                foreach (var row in transaction.StateHistory.Skip(before).ToList())
                    db.Add(row);
            }

            logger.LogWarning("Separation {Id} compensated: {Count} approved leave(s) to re-enter by hand: {Leaves}",
                m.SeparationRecordId, reEnter.Count, string.Join(",", reEnter));
        }

        await db.SaveChangesAsync(ct);
        var evidence = $"contracts:compensated:contract={contracts.Count}:leave={restoredLeaves}:advance={advances.Count}:reenter={reEnter.Count}";
        if (reEnter.Count > 0)
            evidence += ":" + string.Join(",", reEnter.Select(id => id.ToString("N")[..8]));
        return evidence.Length <= 256 ? evidence : evidence[..256];
    }
}

/// <summary>
/// PLAN-81 (P-8, G-ARC-01): the archive's answer, the only thing that archives a hire, a separation, a leave or an advance. The reference and
/// its time are kept first, whatever the transaction's state, and a completed one is archived; a hire's step «أرشفة التعيين» is done with the
/// reference as its evidence. The work's end may arrive after it: the two wait for each other on a row (<see cref="LockAsync"/>), so either
/// order ends in <c>Archived</c>. A second answer changes nothing.
/// </summary>
public class TransactionArchivedConsumer(ContractsDbContext db, ILogger<TransactionArchivedConsumer> logger) : IConsumer<ITransactionArchived>
{
    public const string HireArchivedNote = "أكد الأرشيف حفظ ملف التعيين (النظام)";

    public async Task Consume(ConsumeContext<ITransactionArchived> context)
    {
        var message = context.Message;
        var ct = context.CancellationToken;
        if (string.IsNullOrWhiteSpace(message.ArchiveRef))
            throw new InvalidOperationException("جواب الأرشيف بلا مرجع عنصره.");

        ServiceTransaction? tx;
        if (message.SourceType == ArchiveSourceCodes.Separation && message.SourceId is { } recordId)
        {
            // The archive knows a separation by its record: the message that names the completion names no transaction.
            await SeparationClearanceChecklist.LockAsync(db, recordId, ct);
            tx = await db.ServiceTransactions.FirstOrDefaultAsync(t => t.SeparationRecordId == recordId, ct);
        }
        else
        {
            await LockAsync(db, message.TransactionId, ct);
            tx = await db.ServiceTransactions.FirstOrDefaultAsync(t => t.Id == message.TransactionId, ct);
        }

        if (tx is null)
        {
            logger.LogWarning("The archive answered with {ArchiveRef} for a transaction that is not here; nothing to do.", message.ArchiveRef);
            return;
        }

        tx.KeepArchiveAnswer(message.ArchiveRef, message.ArchivedAt);
        if (tx.TransactionType == ServiceTransactionType.Appointment
            && await db.HireChecklists.FirstOrDefaultAsync(
                c => c.ServiceTransactionId == tx.Id && c.Step == HireStep.HireArchived && !c.IsCompleted, ct) is { } step)
            HireWorkflowRules.MarkStepCompleted(step, HireArchivedNote, evidenceRef: tx.ArchiveReference);

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Serializes the archive's answer and the hire's end on the transaction's row; nothing on another provider.</summary>
    public static async Task LockAsync(ContractsDbContext db, Guid transactionId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "ServiceTransactions" WHERE "Id" = {transactionId} FOR UPDATE""", ct);
    }
}

/// <summary>
/// The hire's saga ended: every party did its part. PLAN-81 (P-8): the transaction is complete from now on, with the end's time, which is what
/// closes the hire; it is archived here only if the archive has answered already.
/// </summary>
public class HireCaseCompletedConsumer(ContractsDbContext db) : IConsumer<IHireCaseCompleted>
{
    public const string CompletedReason = "اكتملت رحلة التعيين: أقرّت جميع الأطراف (النظام)";

    public async Task Consume(ConsumeContext<IHireCaseCompleted> context)
    {
        var message = context.Message;
        await TransactionArchivedConsumer.LockAsync(db, message.ServiceTransactionId, context.CancellationToken);
        var tx = await db.ServiceTransactions.FirstOrDefaultAsync(t => t.Id == message.ServiceTransactionId, context.CancellationToken);
        if (tx is null)
            return;

        // The publish set the state already, with no row of its own: the saga's end writes one.
        var publishedAsCompleted = tx.State == ServiceTransactionState.Completed && tx.CompletedAt is null;
        if (tx.State == ServiceTransactionState.Executing)
            tx.MoveTo(ServiceTransactionState.PostProcessing, null, null);
        if (tx.State == ServiceTransactionState.PostProcessing)
            tx.MoveTo(ServiceTransactionState.Completed, null, CompletedReason);
        else if (publishedAsCompleted)
            tx.AppendHistory(null, CompletedReason);

        if (tx.State is ServiceTransactionState.Completed or ServiceTransactionState.Archived)
            tx.EndHire(message.CompletedAt);
        tx.ArchiveWhenAnswered();

        await db.SaveChangesAsync(context.CancellationToken);
    }
}
