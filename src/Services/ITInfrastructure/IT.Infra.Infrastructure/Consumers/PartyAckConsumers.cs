using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using IT.Infra.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace IT.Infra.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (§3, P-8): the separation's IT.Infra party revokes the leaver's system permissions, as before, but no longer detaches a device:
/// the devices assigned to him are marked with the separation and reported; evidence <c>it-infra:perm={p}:open={n}</c> or
/// <c>it-infra:perm={p}:clear</c>. PLAN-63 (§2, P-7): each permission it revokes carries the separation; its
/// compensation restores only those (an older revocation stays revoked), clears this separation's device marks and withdraws their items.
/// </summary>
public class SeparationPartyAckConsumer(ITInfraDbContext db)
    : SeparationPartyAckConsumerBase(ProcessParties.ItInfra)
{
    protected override async Task<string?> ExecuteAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var openPermissions = await db.SystemPermissionRecords
            .Where(p => p.UserId == m.EmployeeId && p.RevokedAt == null)
            .ToListAsync(context.CancellationToken);
        foreach (var p in openPermissions)
        {
            p.RevokedAt = DateTime.UtcNow;
            p.RevokedBySeparationId = m.SeparationRecordId;
        }

        var items = await SeparationClearanceReporting.MarkAssignedDevicesAsync(db, m.EmployeeId, m.SeparationRecordId, onlyNewlyMarked: false, context.CancellationToken);
        await SeparationClearanceReporting.PublishReportAsync(context, m.SeparationRecordId, m.EmployeeId, m.TenantId, items, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
        return items.Count > 0
            ? $"it-infra:perm={openPermissions.Count}:open={items.Count}"
            : $"it-infra:perm={openPermissions.Count}:clear";
    }

    protected override async Task<string?> CompensateAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var revokedPermissions = await db.SystemPermissionRecords
            .Where(p => p.UserId == m.EmployeeId && p.RevokedBySeparationId == m.SeparationRecordId)
            .ToListAsync(context.CancellationToken);
        foreach (var p in revokedPermissions)
        {
            p.RevokedAt = null;
            p.RevokedBySeparationId = null;
        }

        var marked = await db.UserDevices
            .Where(d => d.PendingSeparationRecordId == m.SeparationRecordId)
            .ToListAsync(context.CancellationToken);
        foreach (var device in marked)
        {
            await SeparationClearanceReporting.PublishClosedAsync(
                context, device, m.SeparationRecordId, m.EmployeeId, SeparationClearanceResolutions.Withdrawn, "separation-compensated", null,
                m.TenantId, context.CancellationToken);
            device.PendingSeparationRecordId = null;
        }

        await db.SaveChangesAsync(context.CancellationToken);
        return revokedPermissions.Count > 0 || marked.Count > 0
            ? $"it-infra:compensate-restored-perm={revokedPermissions.Count}:withdrawn={marked.Count}"
            : "it-infra:compensate-noop";
    }
}

public class HirePartyAckConsumer() : HirePartyAckConsumerBase(ProcessParties.ItInfra);
