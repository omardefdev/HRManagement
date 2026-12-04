using Admin.Logistics.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace Admin.Logistics.Infrastructure.Consumers;

// INT-002: inbox handled by InboxConsumeFilter
/// <summary>
/// PLAN-62 (§3, P-8): the separation's safety net no longer returns anything. Open custody of the employee that no separation holds yet
/// (a custody given after the party ran) is marked with this separation and reported; its owner closes it with evidence.
/// </summary>
public class SeparationCompletedConsumer(AdminLogisticsDbContext db, ILogger<SeparationCompletedConsumer> logger) : IConsumer<ISeparationCompleted>
{
    public async Task Consume(ConsumeContext<ISeparationCompleted> context)
    {
        var m = context.Message;
        if (!EventSchemaVersion.Supports(m.SchemaVersion, supportedMax: 3, logger, nameof(ISeparationCompleted)))
            return;
        if (m.SeparationRecordId is not Guid separationRecordId)
        {
            logger.LogWarning("Admin.Logistics: SeparationCompleted without a separation record for {EmployeeId}; nothing to report.", m.EmployeeId);
            return;
        }

        var items = await SeparationClearanceReporting.MarkOpenCustodyAsync(db, m.EmployeeId, separationRecordId, onlyNewlyMarked: true, context.CancellationToken);
        if (items.Count == 0)
            return;

        logger.LogInformation("Admin.Logistics: {Count} custody item(s) of {EmployeeId} reported after the separation", items.Count, m.EmployeeId);
        await SeparationClearanceReporting.PublishReportAsync(context, separationRecordId, m.EmployeeId, m.TenantId, items, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
