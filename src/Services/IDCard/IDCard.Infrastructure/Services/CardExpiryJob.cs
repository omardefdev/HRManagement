using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using IDCard.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IDCard.Infrastructure.Services;

/// <summary>PLAN-77 (P-7): the expiry job's settings (<c>IdCard:Expiry</c>).</summary>
public sealed class CardExpiryOptions
{
    public const string SectionName = "IdCard:Expiry";

    public bool Enabled { get; set; } = true;

    /// <summary>Minutes between passes (a day).</summary>
    public int IntervalMinutes { get; set; } = 1440;

    /// <summary>The first pass, soon after the service starts.</summary>
    public int StartDelaySeconds { get; set; } = 60;
}

/// <summary>
/// PLAN-77 (P-7): every <c>IdCard:Expiry:IntervalMinutes</c>, and once soon after the service starts, for each known agency inside that agency
/// (TenantScope.RunForEachAsync), every active card whose last day has passed — in Damascus's calendar of the injected clock — becomes expired,
/// once (<see cref="CardLifecycleService.ExpireDueAsync"/>). One replica runs it (an advisory lock); the restore drill holds it.
/// </summary>
public sealed class CardExpiryJob(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<CardExpiryOptions> options,
    ILogger<CardExpiryJob> logger) : BackgroundService
{
    public const string JobName = "idcard-expiry";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, options.CurrentValue.StartDelaySeconds)), stoppingToken);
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
                    logger.LogError(ex, "Card expiry cycle failed.");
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

        var db = scope.ServiceProvider.GetRequiredService<IDCardDbContext>();
        TenantScopeRun? run = null;
        await AdvisoryLeaderElection.TryRunAsLeaderAsync(
            db,
            AdvisoryLockKeys.IdCardExpiry,
            async c => run = await TenantScope.RunForEachAsync(scopeFactory, JobName, async (sp, tenant, token) =>
            {
                var expired = await sp.GetRequiredService<CardLifecycleService>().ExpireDueAsync(token);
                if (expired > 0)
                    logger.LogInformation("Card expiry of agency {TenantId}: {Expired} card(s) expired.", tenant, expired);
            }, c, logger),
            ct);
        return run;
    }
}
