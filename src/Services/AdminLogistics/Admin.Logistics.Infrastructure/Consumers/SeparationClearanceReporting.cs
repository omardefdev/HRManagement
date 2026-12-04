using Admin.Logistics.Domain.Entities;
using Admin.Logistics.Domain.Enums;
using Admin.Logistics.Infrastructure.Data;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Admin.Logistics.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (§3, rule 1): a leaver's custody is reported, never returned by a consumer. The open custody of the employee (an active
/// assignment with no return) is marked with the separation and reported to HR.Contracts; its owner closes it later — the return with
/// evidence (<c>AssetsController.ReturnAssignment</c>) or an approved loss (<c>AssetLossApprovedConsumer</c>).
/// </summary>
public static class SeparationClearanceReporting
{
    public const string Service = ProcessParties.AdminLogistics;

    public static string ItemRef(Guid assignmentId) => $"asset-assignment:{assignmentId:N}";

    /// <summary>
    /// Marks the employee's open custody with <paramref name="separationRecordId"/> (only custody no separation holds yet) and returns
    /// the items this separation holds: all of them when <paramref name="onlyNewlyMarked"/> is false (the party's full report), the new
    /// ones otherwise (the safety net's).
    /// </summary>
    public static async Task<List<SeparationClearanceReportedItem>> MarkOpenCustodyAsync(
        AdminLogisticsDbContext db, Guid employeeId, Guid separationRecordId, bool onlyNewlyMarked, CancellationToken ct)
    {
        var open = await db.AssetAssignments
            .Include(a => a.Asset)
            .Where(a => a.EmployeeId == employeeId && a.ReturnedAt == null && a.Status == AssetAssignmentStatus.Active)
            .ToListAsync(ct);
        var items = new List<SeparationClearanceReportedItem>();
        foreach (var assignment in open)
        {
            var isNew = assignment.PendingSeparationRecordId is null;
            if (isNew)
                assignment.PendingSeparationRecordId = separationRecordId;
            if (assignment.PendingSeparationRecordId != separationRecordId || (onlyNewlyMarked && !isNew))
                continue;
            items.Add(new SeparationClearanceReportedItem
            {
                ItemType = SeparationClearanceItemTypes.Asset,
                ItemRef = ItemRef(assignment.Id),
                Description = $"{assignment.Asset.TagNumber} — {assignment.Asset.Name}",
                IsPrivileged = assignment.Asset.IsPrivileged
            });
        }

        return items;
    }

    /// <summary>Publishes a report (empty or not) for the separation; the caller saves.</summary>
    [StagesOutboxMessages]
    public static Task PublishReportAsync(
        IPublishEndpoint publish, Guid separationRecordId, Guid employeeId, Guid? tenantId, List<SeparationClearanceReportedItem> items, CancellationToken ct) =>
        publish.Publish<ISeparationClearanceItemsReported>(new
        {
            SeparationRecordId = separationRecordId,
            EmployeeId = employeeId,
            Service,
            Items = items.ToArray(),
            ReportedAt = DateTime.UtcNow,
            TenantId = tenantId,
            SchemaVersion = 1
        }, ct);

    /// <summary>Publishes the closure of one marked assignment; the caller saves.</summary>
    [StagesOutboxMessages]
    public static Task PublishClosedAsync(
        IPublishEndpoint publish, AssetAssignment assignment, string resolution, string? evidenceRef, Guid? closedBy, decimal? liability,
        Guid? tenantId, CancellationToken ct) =>
        publish.Publish<ISeparationClearanceItemClosed>(new
        {
            SeparationRecordId = assignment.PendingSeparationRecordId!.Value,
            assignment.EmployeeId,
            Service,
            ItemRef = ItemRef(assignment.Id),
            Resolution = resolution,
            EvidenceRef = evidenceRef,
            ClosedByUserId = closedBy,
            LiabilityAmount = liability,
            ClosedAt = DateTime.UtcNow,
            TenantId = tenantId,
            SchemaVersion = 1
        }, ct);
}
