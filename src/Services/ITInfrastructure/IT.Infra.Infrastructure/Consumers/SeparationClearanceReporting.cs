using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using IT.Infrastructure.Domain.Entities;
using IT.Infra.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace IT.Infra.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (§3, rule 1): a leaver's devices are reported, never detached by a consumer. A device assigned to the employee is marked with
/// the separation and reported to HR.Contracts; IT receives it from the leaver with a reference (<c>UserDevicesController.ReturnFromLeaver</c>).
/// </summary>
public static class SeparationClearanceReporting
{
    public const string Service = ProcessParties.ItInfra;

    public static string ItemRef(Guid deviceId) => $"user-device:{deviceId:N}";

    /// <summary>Marks the employee's devices no separation holds yet, and returns this separation's items (all, or only the new ones).</summary>
    public static async Task<List<SeparationClearanceReportedItem>> MarkAssignedDevicesAsync(
        ITInfraDbContext db, Guid employeeId, Guid separationRecordId, bool onlyNewlyMarked, CancellationToken ct)
    {
        var devices = await db.UserDevices.Where(d => d.AssignedTo == employeeId).ToListAsync(ct);
        var items = new List<SeparationClearanceReportedItem>();
        foreach (var device in devices)
        {
            var isNew = device.PendingSeparationRecordId is null;
            if (isNew)
                device.PendingSeparationRecordId = separationRecordId;
            if (device.PendingSeparationRecordId != separationRecordId || (onlyNewlyMarked && !isNew))
                continue;
            items.Add(new SeparationClearanceReportedItem
            {
                ItemType = SeparationClearanceItemTypes.Device,
                ItemRef = ItemRef(device.Id),
                Description = $"{device.AssetTag} — {device.DeviceType}",
                IsPrivileged = false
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

    /// <summary>Publishes the closure of one marked device; the caller saves.</summary>
    [StagesOutboxMessages]
    public static Task PublishClosedAsync(
        IPublishEndpoint publish, UserDevice device, Guid separationRecordId, Guid employeeId, string resolution, string? evidenceRef,
        Guid? closedBy, Guid? tenantId, CancellationToken ct) =>
        publish.Publish<ISeparationClearanceItemClosed>(new
        {
            SeparationRecordId = separationRecordId,
            EmployeeId = employeeId,
            Service,
            ItemRef = ItemRef(device.Id),
            Resolution = resolution,
            EvidenceRef = evidenceRef,
            ClosedByUserId = closedBy,
            LiabilityAmount = (decimal?)null,
            ClosedAt = DateTime.UtcNow,
            TenantId = tenantId,
            SchemaVersion = 1
        }, ct);
}
