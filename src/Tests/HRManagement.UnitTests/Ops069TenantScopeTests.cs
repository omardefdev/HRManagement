using System.Diagnostics.Metrics;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-69 (P-5): <see cref="TenantScope.RunForEachAsync"/> runs a job's work once per known active agency, each inside that agency
/// (every database command then carries it) and in a dependency-injection scope of its own; one agency's failure does not stop the
/// others and is recorded by agency; a leader lock is taken once around the loop.
/// </summary>
public sealed class Ops069TenantScopeTests
{
    private static readonly Guid A = Guid.Parse("a0000001-0000-4000-8000-000000000069");
    private static readonly Guid B = Guid.Parse("b0000002-0000-4000-8000-000000000069");

    private sealed class FixedSource(params Guid[] tenants) : IKnownTenantSource
    {
        public Task<IReadOnlyList<Guid>> ActiveTenantIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(tenants);
    }

    private sealed class PerScope
    {
        public Guid Instance { get; } = Guid.NewGuid();
    }

    private static ServiceProvider Services(params Guid[] tenants)
    {
        var services = new ServiceCollection();
        services.AddScoped<IKnownTenantSource>(_ => new FixedSource(tenants));
        services.AddScoped<PerScope>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Each_agency_runs_inside_itself_and_a_scope_of_its_own()
    {
        await using var provider = Services(A, B);
        var seen = new List<(Guid Tenant, Guid? Flow, Guid Scope)>();
        TenantIdFlow.Set(null);

        var run = await TenantScope.RunForEachAsync(provider, "ops069-test", (sp, tenant, _) =>
        {
            seen.Add((tenant, TenantIdFlow.Get(), sp.GetRequiredService<PerScope>().Instance));
            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal([A, B], run.Processed);
        Assert.Empty(run.Failed);
        Assert.Equal([A, B], seen.Select(s => s.Tenant));
        Assert.All(seen, s => Assert.Equal(s.Tenant, s.Flow));
        Assert.NotEqual(seen[0].Scope, seen[1].Scope);
        Assert.Null(TenantIdFlow.Get());
        Assert.Equal(2, run.ElapsedMsByTenant.Count);
    }

    [Fact]
    public async Task One_failing_agency_does_not_stop_the_others_and_is_recorded_by_agency()
    {
        await using var provider = Services(A, B);
        var counted = new List<(string? Tenant, string? Outcome)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == TenantScope.RunsCounterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            string? tenant = null, outcome = null, job = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "tenant") tenant = tag.Value as string;
                if (tag.Key == "outcome") outcome = tag.Value as string;
                if (tag.Key == "job") job = tag.Value as string;
            }
            if (job == "ops069-failing")
            {
                lock (counted)
                    counted.Add((tenant, outcome));
            }
        });
        listener.Start();

        var run = await TenantScope.RunForEachAsync(provider, "ops069-failing", (_, tenant, _) =>
            tenant == A ? throw new InvalidOperationException("agency A's work fails") : Task.CompletedTask, CancellationToken.None);

        Assert.Equal([B], run.Processed);
        var failure = Assert.Single(run.Failed);
        Assert.Equal(A, failure.TenantId);
        Assert.Equal(nameof(InvalidOperationException), failure.Error);
        lock (counted)
        {
            Assert.Contains((A.ToString("D"), "failed"), counted);
            Assert.Contains((B.ToString("D"), "processed"), counted);
        }
    }

    [Fact]
    public async Task A_cancelled_pass_stops_and_restores_the_flow()
    {
        await using var provider = Services(A, B);
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TenantScope.RunForEachAsync(provider, "ops069-cancel", (_, _, _) =>
        {
            cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }, cts.Token));
        Assert.Null(TenantIdFlow.Get());
    }

    private sealed class LockContext(DbContextOptions<LockContext> options) : DbContext(options);

    [Fact]
    public async Task A_leader_lock_is_taken_once_around_the_loop()
    {
        await using var provider = Services(A, B);
        await using var db = new LockContext(new DbContextOptionsBuilder<LockContext>().UseSqlite("Data Source=:memory:").Options);
        var leaderRuns = 0;
        var agencies = new List<Guid>();

        var ran = await AdvisoryLeaderElection.TryRunAsLeaderAsync(db, 4_069_001, async ct =>
        {
            leaderRuns++;
            await TenantScope.RunForEachAsync(provider, "ops069-leader", (_, tenant, _) =>
            {
                agencies.Add(tenant);
                return Task.CompletedTask;
            }, ct);
        });

        Assert.True(ran);
        Assert.Equal(1, leaderRuns);
        Assert.Equal([A, B], agencies);
    }

    private sealed class ActiveAndInactiveSource(Guid active, Guid inactive) : IKnownTenantSource
    {
        public Task<IReadOnlyList<Guid>> ActiveTenantIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([active]);

        public Task<IReadOnlyList<Guid>> AllTenantIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([active, inactive]);
    }

    [Fact]
    public async Task A_data_lifecycle_job_reaches_an_inactive_agency_and_a_business_job_does_not()
    {
        // PLAN-69 (review): retention, deliveries owed, scans and purges run for an agency that stopped too.
        var services = new ServiceCollection();
        services.AddScoped<IKnownTenantSource>(_ => new ActiveAndInactiveSource(A, B));
        await using var provider = services.BuildServiceProvider();

        var business = await TenantScope.RunForEachAsync(provider, "ops069-business", (_, _, _) => Task.CompletedTask, CancellationToken.None);
        var lifecycle = await TenantScope.RunForEachAsync(provider, "ops069-lifecycle", (_, _, _) => Task.CompletedTask, CancellationToken.None,
            includeInactive: true);

        Assert.Equal([A], business.Processed);
        Assert.Equal([A, B], lifecycle.Processed);
    }

    [Fact]
    public async Task No_agency_known_means_no_work_and_no_error()
    {
        await using var provider = Services();
        var run = await TenantScope.RunForEachAsync(provider, "ops069-empty", (_, _, _) => throw new InvalidOperationException(), CancellationToken.None);
        Assert.Empty(run.Processed);
        Assert.Empty(run.Failed);
    }
}
