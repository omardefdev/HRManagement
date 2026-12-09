using HRManagement.ServiceDefaults.Tenancy;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HR.Core.Infrastructure.Services.Workflow;

/// <summary>PLAN-44: <c>Workflow:Reconciliation</c>.</summary>
public sealed class WorkflowReconciliationOptions
{
    public const string SectionName = "Workflow:Reconciliation";

    public int IntervalMinutes { get; set; } = 15;

    /// <summary>False: the job detects, logs and updates the metric. Repair goes through the operator endpoint, dry run first.</summary>
    public bool AutoApply { get; set; }
}

/// <summary>
/// PLAN-44 (G-WF-12): every <see cref="WorkflowReconciliationOptions.IntervalMinutes"/>, looks for outcomes that slipped in every tenant.
/// Each tenant runs in its own scope with <see cref="TenantIdFlow"/> set before the connection opens: under forced row security a session
/// with no tenant sees no row, and would report that nothing is wrong. Guarded by an advisory lock, so one replica runs a cycle.
/// </summary>
public sealed class WorkflowOutcomeReconciliationJob(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<WorkflowReconciliationOptions> options,
    ILogger<WorkflowOutcomeReconciliationJob> logger) : BackgroundService
{
    /// <summary>Stable key; the recruitment jobs use 8675311 to 8675316.</summary>
    private const long AdvisoryLockKey = 8675344;

    private const string ActorName = "workflow-reconciliation";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Stagger the first pass so a rolling deploy does not have every replica contend at once.
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Workflow reconciliation cycle failed.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, options.CurrentValue.IntervalMinutes)), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HRCoreDbContext>();

        await AdvisoryLeaderElection.TryRunAsLeaderAsync(db, AdvisoryLockKey, ct => ReconcileAllTenantsAsync(db, ct), cancellationToken);
    }

    /// <summary>
    /// PLAN-69 (P-5): every known agency (HR.Core's <c>Tenants</c>, a platform table outside row security), each inside itself and a
    /// scope of its own (TenantScope); one agency's failure does not hide the others.
    /// </summary>
    internal async Task ReconcileAllTenantsAsync(HRCoreDbContext db, CancellationToken ct)
    {
        _ = db;
        var autoApply = options.CurrentValue.AutoApply;
        var found = 0;

        var run = await TenantScope.RunForEachAsync(scopeFactory, "workflow-outcome-reconciliation", async (sp, _, c) =>
        {
            var report = await sp.GetRequiredService<ApprovalRepairService>()
                .RunAsync(!autoApply, actorUserId: null, ActorName, c, ApprovalRepairScope.Outcomes);
            found += report.Found;
            foreach (var item in report.Items)
            {
                logger.LogWarning(
                    "Workflow reconciliation: {EntityType} {EntityId}, instance {WorkflowInstanceId}: {Result}",
                    item.EntityType, item.EntityId, item.WorkflowInstanceId, item.Result);
            }
        }, ct, logger, includeInactive: true);

        logger.LogInformation(
            "Workflow reconciliation: {Tenants} tenant(s), {Found} item(s), auto-apply {AutoApply}.",
            run.Processed.Count + run.Failed.Count, found, autoApply);
    }
}
