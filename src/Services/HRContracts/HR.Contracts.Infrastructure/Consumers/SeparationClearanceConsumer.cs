using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Contracts.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (§3, P-9): the leaver's clearance in HR.Contracts. It takes the services' reports and their items' closures in any order, any
/// number of times: the first event of either makes the item's row, the other completes it; a closure never reopens and never closes twice.
/// It records which clearance services reported, computes <see cref="SeparationRecord.ClearanceStatus"/>, completes
/// <see cref="SeparationStep.AssetsReturned"/> or <see cref="SeparationStep.ItAccessRevoked"/> once its service's part is clear and its
/// party acknowledged, and publishes <see cref="ISeparationClearanceStatusChanged"/> on a change. The events of one record are serialized
/// by a row lock on the record (PostgreSQL), so a concurrent duplicate finds the row its twin made.
/// </summary>
public class SeparationClearanceConsumer(
    ContractsDbContext db,
    ILogger<SeparationClearanceConsumer> logger)
    : IConsumer<ISeparationClearanceItemsReported>, IConsumer<ISeparationClearanceItemClosed>
{
    public async Task Consume(ConsumeContext<ISeparationClearanceItemsReported> context)
    {
        var m = context.Message;
        var record = await LockRecordAsync(m.SeparationRecordId, context.CancellationToken);
        if (record is null)
            return;

        var items = await db.SeparationClearanceItems.Where(i => i.SeparationRecordId == record.Id).ToListAsync(context.CancellationToken);
        foreach (var reported in m.Items ?? [])
        {
            if (string.IsNullOrWhiteSpace(reported.ItemRef))
                continue;
            var row = items.FirstOrDefault(i => SameItem(i, m.Service, reported.ItemRef));
            if (row is null)
            {
                row = NewRow(record, m.Service, reported.ItemRef);
                db.SeparationClearanceItems.Add(row);
                items.Add(row);
            }

            // A row a closure made first gets its details; its status stays as the closure left it.
            row.ItemType = reported.ItemType;
            row.Description = Truncate(reported.Description, 512);
            row.IsPrivileged = reported.IsPrivileged;
            row.ReportedAt ??= m.ReportedAt == default ? DateTime.UtcNow : m.ReportedAt;
        }

        SeparationClearanceRules.MarkReported(record, m.Service);
        await SettleAsync(context, record, items, context.CancellationToken);
    }

    public async Task Consume(ConsumeContext<ISeparationClearanceItemClosed> context)
    {
        var m = context.Message;
        var record = await LockRecordAsync(m.SeparationRecordId, context.CancellationToken);
        if (record is null)
            return;

        var items = await db.SeparationClearanceItems.Where(i => i.SeparationRecordId == record.Id).ToListAsync(context.CancellationToken);
        var row = items.FirstOrDefault(i => SameItem(i, m.Service, m.ItemRef));
        if (row is null)
        {
            // The closure came first: the row is made now, closed; its report completes the details.
            row = NewRow(record, m.Service, m.ItemRef);
            db.SeparationClearanceItems.Add(row);
            items.Add(row);
        }

        if (row.Status == SeparationClearanceItemStatus.Open)
        {
            row.Status = m.Resolution == SeparationClearanceResolutions.Withdrawn
                ? SeparationClearanceItemStatus.Withdrawn
                : SeparationClearanceItemStatus.Closed;
            row.Resolution = m.Resolution;
            row.EvidenceRef = Truncate(m.EvidenceRef, 256);
            row.ClosedByUserId = m.ClosedByUserId;
            row.LiabilityAmount = m.LiabilityAmount;
            row.ClosedAt = m.ClosedAt == default ? DateTime.UtcNow : m.ClosedAt;
        }
        else
        {
            logger.LogInformation("Separation {RecordId}: clearance item of {Service} already {Status}; a second closure changes nothing.",
                record.Id, row.Service, row.Status);
        }

        await SettleAsync(context, record, items, context.CancellationToken);
    }

    /// <summary>The status, the two clearance items of the checklist, and the event on a change; then one save.</summary>
    private async Task SettleAsync(ConsumeContext context, SeparationRecord record, List<SeparationClearanceItem> items, CancellationToken ct)
    {
        var reported = SeparationClearanceRules.ReportedServices(record);
        await SeparationClearanceChecklist.CompleteClearItemsAsync(db, record, reported, items, ct);

        var status = SeparationClearanceRules.Compute(reported, items);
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

        await db.SaveChangesAsync(ct);
    }

    private async Task<SeparationRecord?> LockRecordAsync(Guid separationRecordId, CancellationToken ct)
    {
        await SeparationClearanceChecklist.LockAsync(db, separationRecordId, ct);
        var record = await db.SeparationRecords.FirstOrDefaultAsync(r => r.Id == separationRecordId, ct);
        if (record is null)
            logger.LogWarning("Clearance event for an unknown separation record {RecordId}; ignored.", separationRecordId);
        return record;
    }

    private static SeparationClearanceItem NewRow(SeparationRecord record, string service, string itemRef) => new()
    {
        SeparationRecordId = record.Id,
        TenantId = record.TenantId,
        Service = service,
        ItemRef = itemRef,
        Status = SeparationClearanceItemStatus.Open
    };

    private static bool SameItem(SeparationClearanceItem item, string service, string itemRef) =>
        string.Equals(item.Service, service, StringComparison.OrdinalIgnoreCase) && string.Equals(item.ItemRef, itemRef, StringComparison.Ordinal);

    private static string? Truncate(string? value, int max) => value is null ? null : value.Length > max ? value[..max] : value;
}

/// <summary>
/// PLAN-62 (§3, P-9): PLAN-60's rule for <see cref="SeparationStep.AssetsReturned"/> and <see cref="SeparationStep.ItAccessRevoked"/>, shared
/// by the clearance consumer, the acknowledgement consumer and the saga's end: such an item completes when its party acknowledged (the
/// item carries the acknowledgement's evidence) and its service's part of the clearance is clear — never on the acknowledgement alone.
/// </summary>
public static class SeparationClearanceChecklist
{
    /// <summary>Serializes the clearance's events of one record (a row lock in the consumer's transaction); nothing on another provider.</summary>
    public static async Task LockAsync(ContractsDbContext db, Guid separationRecordId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "SeparationRecords" WHERE "Id" = {separationRecordId} FOR UPDATE""", ct);
    }

    public static async Task CompleteClearItemsAsync(
        ContractsDbContext db, SeparationRecord record, IReadOnlyList<string> reported, IReadOnlyCollection<SeparationClearanceItem> items, CancellationToken ct)
    {
        var steps = new[] { SeparationStep.AssetsReturned, SeparationStep.ItAccessRevoked };
        var checklist = await db.SeparationChecklists
            .Where(c => c.SeparationRecordId == record.Id && steps.Contains(c.Step) && !c.IsCompleted)
            .ToListAsync(ct);
        foreach (var item in checklist)
        {
            var service = SeparationClearanceRules.ServiceFor(item.Step)!;
            var acknowledged = !string.IsNullOrWhiteSpace(item.EvidenceRef);
            if (acknowledged && SeparationClearanceRules.IsServiceClear(service, reported, items))
                Complete(item);
            else if (acknowledged)
                item.Notes = SeparationClearanceRules.OpenItemsNote(SeparationClearanceRules.OpenCount(items, service));
        }
    }

    /// <summary>
    /// Completes a clearance item of the checklist, with no person. <paramref name="byClosure"/>: its service's items were closed after
    /// the acknowledgement (the evidence notes it); otherwise the acknowledgement itself said nothing was open.
    /// </summary>
    public static void Complete(SeparationChecklist item, bool byClosure = true)
    {
        item.IsCompleted = true;
        item.CompletedAt = DateTime.UtcNow;
        item.CompletedBy = null;
        item.SourceSystem = item.PartyName;
        item.Notes = null;
        if (!byClosure && !string.IsNullOrWhiteSpace(item.EvidenceRef))
            return;
        item.EvidenceRef = string.IsNullOrWhiteSpace(item.EvidenceRef) ? "clearance:closed" : $"{item.EvidenceRef};clearance:closed";
        if (item.EvidenceRef.Length > 256)
            item.EvidenceRef = item.EvidenceRef[..256];
    }
}
