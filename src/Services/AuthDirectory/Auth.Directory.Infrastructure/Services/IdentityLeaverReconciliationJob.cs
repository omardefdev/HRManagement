using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>
/// PLAN-62 (P-5): runs <see cref="IdentityLeaverReconciler"/> daily. One replica runs a cycle (an advisory lock); the agencies are found
/// in the audit log, which is outside row security and holds a row for every saved login from its own save; each agency runs in its own
/// scope under its own tenant, as the system actor, and one agency's failure does not hide the others.
/// <c>Keycloak:DirectorySync:Reconcile:Enabled</c> (true) and <c>IntervalHours</c> (24); the first pass waits
/// <c>FirstDelayMinutes</c> (10) so a deploy's start-up is not loaded with it.
/// </summary>
public sealed class IdentityLeaverReconciliationJob(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<IdentityLeaverReconciliationJob> logger) : BackgroundService
{
    private const string Section = "Keycloak:DirectorySync:Reconcile";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, configuration.GetValue($"{Section}:FirstDelayMinutes", 10))), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (configuration.GetValue($"{Section}:Enabled", true))
            {
                try { await RunOnceAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception ex) { logger.LogError(ex, "Identity leaver reconciliation cycle failed."); }
            }

            try { await Task.Delay(TimeSpan.FromHours(Math.Max(1, configuration.GetValue($"{Section}:IntervalHours", 24))), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>One cycle, if this replica holds the lock. Returns the summary of each agency it ran.</summary>
    public async Task<IReadOnlyDictionary<Guid, LeaverReconcileSummary>> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        var summaries = new Dictionary<Guid, LeaverReconcileSummary>();
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>();
        await AdvisoryLeaderElection.TryRunAsLeaderAsync(
            db, AdvisoryLockKeys.IdentityLeaverReconciliation, ct => ReconcileAllTenantsAsync(db, summaries, ct), cancellationToken);
        return summaries;
    }

    /// <summary>The agencies that ever saved a login: the audit log is outside row security, and the interceptor writes a login's audit row
    /// in its own save.</summary>
    public static Task<List<Guid>> FindTenantsAsync(AuthDirectoryDbContext db, CancellationToken ct = default) =>
        db.AuditLogs.AsNoTracking()
            .Where(l => l.EntityType == nameof(AuthUser) && l.TenantId != Guid.Empty)
            .Select(l => l.TenantId)
            .Distinct()
            .ToListAsync(ct);

    private async Task ReconcileAllTenantsAsync(
        AuthDirectoryDbContext db, Dictionary<Guid, LeaverReconcileSummary> summaries, CancellationToken ct)
    {
        foreach (var tenantId in await FindTenantsAsync(db, ct))
        {
            var previous = TenantIdFlow.Get();
            TenantIdFlow.Set(tenantId);
            try
            {
                using var tenantScope = scopeFactory.CreateScope();
                var reconciler = tenantScope.ServiceProvider.GetRequiredService<IdentityLeaverReconciler>();
                summaries[tenantId] = await reconciler.RunAsync("system:identity-leaver-reconciliation", ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Identity leaver reconciliation failed for tenant {TenantId}.", tenantId);
            }
            finally
            {
                TenantIdFlow.Set(previous);
            }
        }
    }
}
