using HR.Contracts.Application.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Infrastructure.Services;

/// <summary>
/// PLAN-71 (§2, P-5, P-6): once a day, for each known agency inside that agency (TenantScope.RunForEachAsync), opens the leave year —
/// this one, and the next from <c>Leave:YearOpening:DaysAhead</c> days before it — for every employee in service without a balance, then
/// closes the previous year where a policy has a carry-over value (<see cref="LeaveYearRunner"/>). It can run twice: the unique indexes
/// make a second pass make nothing. An agency whose employees HR.Core cannot list fails by name (its run is recorded Failed) and is tried
/// again on the next pass; the other agencies go on. One replica runs it (an advisory lock).
/// </summary>
public sealed class LeaveYearOpeningJob(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<LeaveYearOpeningOptions> options,
    ILogger<LeaveYearOpeningJob> logger) : BackgroundService
{
    public const string JobName = "leave-year-opening";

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
                    logger.LogError(ex, "Leave year opening cycle failed.");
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

    /// <summary>One pass over the known agencies (also what a test calls). Returns the pass's record.</summary>
    public async Task<TenantScopeRun?> RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
        TenantScopeRun? run = null;
        await AdvisoryLeaderElection.TryRunAsLeaderAsync(
            db,
            AdvisoryLockKeys.LeaveYearOpening,
            async c => run = await TenantScope.RunForEachAsync(scopeFactory, JobName, async (sp, tenant, token) =>
            {
                var (opened, closed) = await sp.GetRequiredService<LeaveYearRunner>().RunDailyAsync(token);
                foreach (var year in opened)
                {
                    logger.LogInformation(
                        "Leave year {Year} of agency {TenantId}: {InService} in service, {Made} balance(s) made, {Skipped} skipped, {Refused} refused.",
                        year.Year, tenant, year.InService, year.Made, year.Skipped, year.Refusals.Count);
                }

                if (closed.RunId is not null)
                    logger.LogInformation("Leave year {Year} of agency {TenantId} closed: {Closed} balance(s), {Carried} day(s) carried, {Expired} expired.",
                        closed.Year, tenant, closed.Closed, closed.CarriedDays, closed.ExpiredDays);
            }, c, logger),
            ct);
        return run;
    }
}
