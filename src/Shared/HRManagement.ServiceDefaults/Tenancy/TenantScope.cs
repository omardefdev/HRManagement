using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRManagement.ServiceDefaults.Tenancy;

/// <summary>What one pass of a job did, agency by agency.</summary>
public sealed record TenantScopeRun(
    string Job,
    IReadOnlyList<Guid> Processed,
    IReadOnlyList<TenantScopeFailure> Failed,
    IReadOnlyDictionary<Guid, long> ElapsedMsByTenant);

public sealed record TenantScopeFailure(Guid TenantId, string Error);

/// <summary>
/// PLAN-69 (P-5, D-69-1): system work agency by agency. A job's pass loops over the service's known active agencies
/// (<see cref="IKnownTenantSource"/>); for each, it enters the agency (<see cref="TenantIdFlow.Enter"/>, so every database command of
/// the work carries it), opens a new dependency-injection scope (a new context and connection), runs the work, and records what was
/// processed and what failed. One agency's failure does not stop the others and is logged with its agency. A leader lock, where a job
/// has one, is taken once around the call. No bypass is needed: under row-level security the work sees and writes its agency's rows.
/// <para>
/// The record of each pass is a log line naming every agency with its time (OPS-I reads the time per agency), and the counter
/// <c>tenant_scope_runs_total{job,tenant,outcome}</c>.
/// </para>
/// </summary>
public static class TenantScope
{
    public const string RunsCounterName = "tenant_scope_runs_total";

    private static readonly Meter Meter = new(TenantResolution.MeterName);

    private static readonly Counter<long> Runs = Meter.CreateCounter<long>(
        RunsCounterName,
        description: "PLAN-69: system work done inside one agency (TenantScope.RunForEachAsync), by job, agency and outcome (processed, failed).");

    /// <summary>
    /// Runs <paramref name="work"/> once per known active agency (<paramref name="includeInactive"/>: every known agency — the
    /// data-lifecycle jobs), each inside that agency and a scope of its own.
    /// </summary>
    public static Task<TenantScopeRun> RunForEachAsync(
        IServiceProvider services,
        string job,
        Func<IServiceProvider, Guid, CancellationToken, Task> work,
        CancellationToken cancellationToken,
        ILogger? logger = null,
        bool includeInactive = false) =>
        RunForEachAsync(services.GetRequiredService<IServiceScopeFactory>(), job, work, cancellationToken, logger, includeInactive);

    /// <inheritdoc cref="RunForEachAsync(IServiceProvider, string, Func{IServiceProvider, Guid, CancellationToken, Task}, CancellationToken, ILogger?)"/>
    public static async Task<TenantScopeRun> RunForEachAsync(
        IServiceScopeFactory scopeFactory,
        string job,
        Func<IServiceProvider, Guid, CancellationToken, Task> work,
        CancellationToken cancellationToken,
        ILogger? logger = null,
        bool includeInactive = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(job);
        logger ??= NullLogger.Instance;

        IReadOnlyList<Guid> tenants;
        await using (var registryScope = scopeFactory.CreateAsyncScope())
        {
            var source = registryScope.ServiceProvider.GetRequiredService<IKnownTenantSource>();
            tenants = includeInactive
                ? await source.AllTenantIdsAsync(cancellationToken)
                : await source.ActiveTenantIdsAsync(cancellationToken);
        }

        return await RunForTenantsAsync(scopeFactory, job, tenants, work, cancellationToken, logger);
    }

    /// <summary>The loop itself, over a given list of agencies (tests; a job that was handed its agencies).</summary>
    public static async Task<TenantScopeRun> RunForTenantsAsync(
        IServiceScopeFactory scopeFactory,
        string job,
        IReadOnlyList<Guid> tenants,
        Func<IServiceProvider, Guid, CancellationToken, Task> work,
        CancellationToken cancellationToken,
        ILogger? logger = null)
    {
        logger ??= NullLogger.Instance;
        var processed = new List<Guid>();
        var failed = new List<TenantScopeFailure>();
        var elapsed = new Dictionary<Guid, long>();
        foreach (var tenantId in tenants)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var watch = Stopwatch.StartNew();
            try
            {
                using (TenantIdFlow.Enter(tenantId))
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    await work(scope.ServiceProvider, tenantId, cancellationToken);
                }

                processed.Add(tenantId);
                Count(job, tenantId, "processed");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                failed.Add(new TenantScopeFailure(tenantId, ex.GetType().Name));
                Count(job, tenantId, "failed");
                logger.LogError(ex, "Job {Job} failed for agency {TenantId}; the other agencies go on.", job, tenantId);
            }
            finally
            {
                elapsed[tenantId] = watch.ElapsedMilliseconds;
            }
        }

        if (tenants.Count > 0)
        {
            logger.LogInformation(
                "Job {Job} ran in {Count} agencies: processed {Processed}, failed {Failed}; ms by agency {Elapsed}.",
                job, tenants.Count, string.Join(",", processed), string.Join(",", failed.Select(f => f.TenantId)),
                string.Join(",", elapsed.Select(e => $"{e.Key}={e.Value}")));
        }

        return new TenantScopeRun(job, processed, failed, elapsed);
    }

    private static void Count(string job, Guid tenantId, string outcome) =>
        Runs.Add(1,
            new KeyValuePair<string, object?>("job", job),
            new KeyValuePair<string, object?>("tenant", tenantId.ToString("D")),
            new KeyValuePair<string, object?>("outcome", outcome));
}
