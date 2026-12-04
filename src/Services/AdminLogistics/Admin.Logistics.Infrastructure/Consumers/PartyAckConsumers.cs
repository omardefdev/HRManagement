using Admin.Logistics.Infrastructure.Data;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Admin.Logistics.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (§3, P-8): the separation's Admin.Logistics party returns nothing and changes no asset. It marks the leaver's open custody
/// with the separation, reports it to HR.Contracts (empty or not), and acknowledges <c>admin-logistics:open={n}</c> or
/// <c>admin-logistics:clear</c>. Its compensation clears only this separation's marks and withdraws their items.
/// </summary>
public class SeparationPartyAckConsumer(AdminLogisticsDbContext db)
    : SeparationPartyAckConsumerBase(ProcessParties.AdminLogistics)
{
    protected override async Task<string?> ExecuteAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var items = await SeparationClearanceReporting.MarkOpenCustodyAsync(db, m.EmployeeId, m.SeparationRecordId, onlyNewlyMarked: false, context.CancellationToken);
        await SeparationClearanceReporting.PublishReportAsync(context, m.SeparationRecordId, m.EmployeeId, m.TenantId, items, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
        return items.Count > 0 ? $"admin-logistics:open={items.Count}" : "admin-logistics:clear";
    }

    protected override async Task<string?> CompensateAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var marked = await db.AssetAssignments
            .Where(a => a.EmployeeId == m.EmployeeId && a.PendingSeparationRecordId == m.SeparationRecordId)
            .ToListAsync(context.CancellationToken);
        foreach (var assignment in marked)
        {
            if (assignment.ReturnedAt is null)
            {
                await SeparationClearanceReporting.PublishClosedAsync(
                    context, assignment, SeparationClearanceResolutions.Withdrawn, "separation-compensated", null, null, m.TenantId, context.CancellationToken);
            }

            assignment.PendingSeparationRecordId = null;
        }

        await db.SaveChangesAsync(context.CancellationToken);
        return marked.Count > 0 ? $"admin-logistics:compensate-withdrawn:{marked.Count}" : "admin-logistics:compensate-noop";
    }
}

public class TransferPartyAckConsumer() : TransferPartyAckConsumerBase(ProcessParties.AdminLogistics);
