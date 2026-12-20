using Compliance.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Compliance.Infrastructure.Services;

/// <summary>
/// PLAN-75 (P-7, D-ER-3): every <c>Discipline:Finality:IntervalMinutes</c> (60; 1 on the acceptance stacks), for each known agency inside
/// that agency (TenantScope.RunForEachAsync), makes final every notified disciplinary decision whose appeal window ended with no appeal,
/// and publishes its effect then (<see cref="DisciplinaryDecisionService.RunFinalityAsync"/>). The day is the agency's (Damascus) day of
/// the injected clock. It can run twice: a final decision is never read again and its effect is published once. One replica runs it (an
/// advisory lock). Decisions approved before PLAN-75 have no state and are never read.
/// </summary>
public sealed class DisciplinaryFinalityJob(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<DisciplineOptions> options,
    ILogger<DisciplinaryFinalityJob> logger) : BackgroundService
{
    public const string JobName = "disciplinary-finality";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
            if (options.CurrentValue.Finality.Enabled)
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
                    logger.LogError(ex, "Disciplinary finality cycle failed.");
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, options.CurrentValue.Finality.IntervalMinutes)), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>One pass over the known agencies (also what a test calls). Returns the pass's record, or null when another replica leads.</summary>
    public async Task<TenantScopeRun?> RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        if (RestoreDrillJobHold.SkipCycle(scope.ServiceProvider.GetService<IConfiguration>(), scope.ServiceProvider.GetService<TimeProvider>(),
                logger, JobName))
            return null;

        var db = scope.ServiceProvider.GetRequiredService<ComplianceDbContext>();
        TenantScopeRun? run = null;
        await AdvisoryLeaderElection.TryRunAsLeaderAsync(
            db,
            AdvisoryLockKeys.DisciplinaryFinality,
            async c => run = await TenantScope.RunForEachAsync(scopeFactory, JobName, async (sp, tenant, token) =>
            {
                var made = await sp.GetRequiredService<DisciplinaryDecisionService>().RunFinalityAsync(token);
                if (made > 0)
                    logger.LogInformation("Disciplinary finality of agency {TenantId}: {Final} decision(s) became final.", tenant, made);
            }, c, logger),
            ct);
        return run;
    }
}
