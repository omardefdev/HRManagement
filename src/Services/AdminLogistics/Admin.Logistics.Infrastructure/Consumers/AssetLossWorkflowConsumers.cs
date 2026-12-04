using Admin.Logistics.Domain.Entities;
using Admin.Logistics.Domain.Enums;
using Admin.Logistics.Domain.Services;
using Admin.Logistics.Infrastructure.Abstractions;
using Admin.Logistics.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Admin.Logistics.Infrastructure.Consumers;

public class AssetLossApprovedConsumer(
    AdminLogisticsDbContext db,
    IEmployeeLookup employeeLookup,
    ILogger<AssetLossApprovedConsumer> logger) : IConsumer<IAssetLossApproved>
{
    public async Task Consume(ConsumeContext<IAssetLossApproved> context)
    {
        if (!EventSchemaVersion.Supports(context.Message.SchemaVersion, supportedMax: 2, logger, nameof(IAssetLossApproved))
            || !WorkflowOutcomeLink.IsCurrentVersion(context.Message.SchemaVersion, logger, nameof(IAssetLossApproved)))
            return;

        var m = context.Message;
        var report = await db.AssetLossReports
            .Include(r => r.Asset)
            .FirstOrDefaultAsync(r => r.Id == m.LossReportId, context.CancellationToken);
        if (report is null || report.Status != AssetLossReportStatus.PendingApproval)
            return;

        if (!WorkflowOutcomeLink.IsLinked(m.WorkflowInstanceId, report.WorkflowInstanceId, report.Id, logger, nameof(IAssetLossApproved)))
            return;

        // PLAN-43: the asset comes from the report, not from the message.
        var open = await db.AssetAssignments
            .Where(a => a.AssetId == report.AssetId && a.ReturnedAt == null)
            .ToListAsync(context.CancellationToken);

        string? holderName = null;
        var holderId = open.FirstOrDefault()?.EmployeeId;
        if (holderId is Guid hid && hid != Guid.Empty)
        {
            var names = await employeeLookup.GetEmployeeDisplayNamesAsync([hid], context.CancellationToken);
            names.TryGetValue(hid, out holderName);
        }

        AssetLostRules.ApplyLost(report.Asset, open, report, holderName);
        report.SettlementApprovedAt = m.OccurredAt;
        report.SettlementApprovedBy = m.SourceSystem;

        // PLAN-62 (§3): a leaver's custody (marked by its separation) closes its clearance item on the approved loss — written off for
        // damage beyond repair, lost otherwise — with the loss report as its evidence and the asset's value as the book value.
        var resolution = report.Reason == AssetLossReason.DamagedBeyondRepair
            ? SeparationClearanceResolutions.WrittenOff
            : SeparationClearanceResolutions.Lost;
        foreach (var assignment in open.Where(a => a.PendingSeparationRecordId is not null))
        {
            await SeparationClearanceReporting.PublishClosedAsync(
                context, assignment, resolution, $"loss-report:{report.Id:N}", null, report.Asset.Value,
                report.TenantId == Guid.Empty ? null : report.TenantId, context.CancellationToken);
        }

        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogInformation("Asset loss report {ReportId} confirmed after approval", m.LossReportId);
    }
}

public class AssetLossRejectedConsumer(
    AdminLogisticsDbContext db,
    ILogger<AssetLossRejectedConsumer> logger) : IConsumer<IAssetLossRejected>
{
    public async Task Consume(ConsumeContext<IAssetLossRejected> context)
    {
        if (!EventSchemaVersion.Supports(context.Message.SchemaVersion, supportedMax: 2, logger, nameof(IAssetLossRejected))
            || !WorkflowOutcomeLink.IsCurrentVersion(context.Message.SchemaVersion, logger, nameof(IAssetLossRejected)))
            return;

        var report = await db.AssetLossReports.FindAsync([context.Message.LossReportId], context.CancellationToken);
        if (report is null || report.Status != AssetLossReportStatus.PendingApproval)
            return;

        if (!WorkflowOutcomeLink.IsLinked(context.Message.WorkflowInstanceId, report.WorkflowInstanceId, report.Id, logger, nameof(IAssetLossRejected)))
            return;

        AssetApprovalRules.ApplyRejected(report, context.Message.Reason);
        await db.SaveChangesAsync(context.CancellationToken);
        logger.LogInformation("Asset loss report {ReportId} rejected", context.Message.LossReportId);
    }
}
