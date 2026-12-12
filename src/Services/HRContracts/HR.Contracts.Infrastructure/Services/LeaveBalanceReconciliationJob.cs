using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Infrastructure.Services;

/// <summary>PLAN-71 (P-4): the reconciliation's settings (<c>Leave:Reconciliation</c>).</summary>
public sealed class LeaveReconciliationOptions
{
    public const string SectionName = "Leave:Reconciliation";

    /// <summary><c>Leave:Reconciliation:Enabled</c> (default true).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary><c>Leave:Reconciliation:IntervalMinutes</c> (default 1440, daily).</summary>
    public int IntervalMinutes { get; set; } = 1440;
}

/// <summary>
/// PLAN-71 (§1, P-4): once a day, for each known agency inside that agency (<see cref="TenantScope.RunForEachAsync(IServiceScopeFactory, string, Func{IServiceProvider, Guid, CancellationToken, Task}, CancellationToken, ILogger?, bool)"/>),
/// counts the leave balances whose numbers differ from their ledger lines: a log line per agency and the gauge
/// <c>leave_balance_ledger_differences</c>; the page «فروقات سجل الأرصدة» lists them. It reads only and corrects nothing. One replica runs
/// it (an advisory lock).
/// </summary>
public sealed class LeaveBalanceReconciliationJob(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<LeaveReconciliationOptions> options,
    ILogger<LeaveBalanceReconciliationJob> logger) : BackgroundService
{
    public const string JobName = "leave-balance-reconciliation";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (options.CurrentValue.Enabled)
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
                    logger.LogError(ex, "Leave balance reconciliation cycle failed.");
                }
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

    /// <summary>One pass over the known agencies (also what a test calls).</summary>
    public async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
        await AdvisoryLeaderElection.TryRunAsLeaderAsync(
            db,
            AdvisoryLockKeys.LeaveBalanceReconciliation,
            c => TenantScope.RunForEachAsync(scopeFactory, JobName, async (sp, tenant, token) =>
            {
                var count = await LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), tenant, token);
                if (count > 0)
                    logger.LogWarning("Leave balance reconciliation: {Count} balance(s) of agency {TenantId} differ from their ledger lines.", count, tenant);
                else
                    logger.LogInformation("Leave balance reconciliation: every balance of agency {TenantId} equals its ledger lines.", tenant);
            }, c, logger),
            ct);
    }
}
