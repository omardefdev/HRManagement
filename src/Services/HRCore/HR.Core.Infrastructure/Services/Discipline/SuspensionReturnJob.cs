using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HR.Core.Infrastructure.Services.Discipline;

/// <summary>PLAN-76 (P-8): the return job's settings (<c>Discipline:SuspensionReturn</c>).</summary>
public sealed class DisciplineSuspensionReturnOptions
{
    public const string SectionName = "Discipline:SuspensionReturn";

    public bool Enabled { get; set; } = true;

    /// <summary>Minutes between passes (60; 1 on the acceptance stacks).</summary>
    public int IntervalMinutes { get; set; } = 60;
}

/// <summary>
/// PLAN-76 (P-8, D-76-3): every <c>Discipline:SuspensionReturn:IntervalMinutes</c>, for each known agency inside that agency
/// (TenantScope.RunForEachAsync), brings back to Active every employee whose disciplinary suspension's last day has passed — the day after it,
/// in Damascus's calendar of the injected clock — once (the row's mark), and only if he is still Suspended and no other sanction suspends him
/// (<see cref="DisciplinarySanctionService.RunReturnsAsync"/>). One replica runs it (an advisory lock); the restore drill holds it.
/// </summary>
public sealed class SuspensionReturnJob(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<DisciplineSuspensionReturnOptions> options,
    ILogger<SuspensionReturnJob> logger) : BackgroundService
{
    public const string JobName = "disciplinary-suspension-return";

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
                    logger.LogError(ex, "Disciplinary suspension return cycle failed.");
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

    /// <summary>One pass over the known agencies (also what a test calls). Returns the pass's record, or null when another replica leads.</summary>
    public async Task<TenantScopeRun?> RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        if (RestoreDrillJobHold.SkipCycle(scope.ServiceProvider.GetService<IConfiguration>(), scope.ServiceProvider.GetService<TimeProvider>(),
                logger, JobName))
            return null;

        var db = scope.ServiceProvider.GetRequiredService<HRCoreDbContext>();
        TenantScopeRun? run = null;
        await AdvisoryLeaderElection.TryRunAsLeaderAsync(
            db,
            AdvisoryLockKeys.DisciplinarySuspensionReturn,
            async c => run = await TenantScope.RunForEachAsync(scopeFactory, JobName, async (sp, tenant, token) =>
            {
                var returned = await sp.GetRequiredService<DisciplinarySanctionService>().RunReturnsAsync(token);
                if (returned > 0)
                    logger.LogInformation("Disciplinary suspension return of agency {TenantId}: {Returned} employee(s) back in service.", tenant, returned);
            }, c, logger),
            ct);
        return run;
    }
}
