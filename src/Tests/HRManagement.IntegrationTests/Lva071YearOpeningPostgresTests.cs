using System.Diagnostics;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Employment;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 (§2, P-5) on PostgreSQL, as the application role under forced row security: the daily pass of the leave year over two agencies
/// of 2,000 employees in service (1,200 and 800), on 15 December 2026 in Damascus — 2026 and 2027 open. Every employee gets a balance of
/// each year he served in, in proportion to his hire date, with one Accrual line; an employee with no hire date gets none and is named in
/// the run's record; one hired in February 2027 gets 2027 only. The second pass makes nothing. An agency whose employees HR.Core cannot
/// list fails by name (a Failed run, nothing made) while the other goes on. The time of each pass is written to the test's output.
/// </summary>
[Collection("PostgreSql")]
public sealed class Lva071YearOpeningPostgresTests(PostgreSqlFixture fixture, ITestOutputHelper output)
{
    internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>HR.Core's list, per agency in the caller's flow (what the service client's X-Tenant-ID selects).</summary>
    internal sealed class FakeDirectory : IHrCoreServiceRecordClient
    {
        public Dictionary<Guid, List<InServiceEmployee>> ByTenant { get; } = [];
        public HashSet<Guid> Unreachable { get; } = [];

        public Task<ServiceRecordLookup> GetAsync(Guid employeeId, DateOnly? asOf, CancellationToken ct = default) =>
            Task.FromResult(ServiceRecordLookup.Refused(HrCoreServiceRecordClient.NotFoundMessage));

        public Task<InServiceLookup> ListInServiceAsync(int skip, int take, CancellationToken ct = default)
        {
            var tenant = TenantIdFlow.Get() ?? Guid.Empty;
            if (Unreachable.Contains(tenant))
                return Task.FromResult(InServiceLookup.Refused(HrCoreServiceRecordClient.UnavailableMessage + " (503)"));
            var all = ByTenant.GetValueOrDefault(tenant) ?? [];
            return Task.FromResult(new InServiceLookup(new InServiceEmployeesPage(all.Skip(skip).Take(take).ToList(), all.Count, skip, take), null));
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_daily_pass_opens_both_years_for_two_thousand_employees_in_two_agencies_and_a_second_pass_makes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "open");
        var app = await Lva071Pg.ForcedAppAsync(fixture, admin);
        var directory = new FakeDirectory();
        await using var provider = Provider(app, directory);

        var noDate = Guid.NewGuid();
        var february = Guid.NewGuid();
        var july = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToList();
        var a = new List<InServiceEmployee> { new(noDate, null, "Active"), new(february, new DateOnly(2027, 2, 1), "Active") };
        a.AddRange(july.Select(id => new InServiceEmployee(id, new DateOnly(2026, 7, 1), "OnLeave")));
        a.AddRange(Enumerable.Range(0, 1190).Select(_ => new InServiceEmployee(Guid.NewGuid(), new DateOnly(2015, 1, 1), "Active")));
        var b = Enumerable.Range(0, 800).Select(_ => new InServiceEmployee(Guid.NewGuid(), new DateOnly(2010, 5, 3), "Seconded")).ToList();
        directory.ByTenant[Lva071Pg.TenantA] = a;
        directory.ByTenant[Lva071Pg.TenantB] = b;
        foreach (var tenant in new[] { Lva071Pg.TenantA, Lva071Pg.TenantB })
            await Lva071Pg.AsTenantAsync(provider, tenant, async sp => await PoliciesAsync(sp));

        var watch = Stopwatch.StartNew();
        var first = await PassAsync(provider);
        output.WriteLine($"PLAN-71 year opening, first pass (2,000 employees, 2 agencies, 2026 and 2027): {watch.ElapsedMilliseconds} ms");
        Assert.Equal(2, first.Processed.Count);
        Assert.Empty(first.Failed);

        // Agency A: 2026 for everyone but the one without a date and the one hired in 2027; 2027 for everyone but the one without a date.
        Assert.Equal(1198, await CountAsync(provider, Lva071Pg.TenantA, 2026));
        Assert.Equal(1199, await CountAsync(provider, Lva071Pg.TenantA, 2027));
        Assert.Equal(800, await CountAsync(provider, Lva071Pg.TenantB, 2026));
        Assert.Equal(800, await CountAsync(provider, Lva071Pg.TenantB, 2027));
        // In proportion: hired 2026-07-01 → 30 × 184 ÷ 365 = 15 in 2026, 30 in 2027; hired 2027-02-01 → 30 × 334 ÷ 365 = 27.45 → 27.
        var julyBalances = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalances.AsNoTracking()
            .Where(x => july.Contains(x.EmployeeId)).Select(x => new { x.Year, x.TotalEntitlement, x.EntitlementFrom }).ToListAsync());
        Assert.All(julyBalances.Where(x => x.Year == 2026), x => Assert.Equal((15, (DateOnly?)new DateOnly(2026, 7, 1)), (x.TotalEntitlement, x.EntitlementFrom)));
        Assert.All(julyBalances.Where(x => x.Year == 2027), x => Assert.Equal((30, (DateOnly?)null), (x.TotalEntitlement, x.EntitlementFrom)));
        Assert.Equal([(2027, 27)], (await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalances.AsNoTracking()
            .Where(x => x.EmployeeId == february).Select(x => new { x.Year, x.TotalEntitlement }).ToListAsync())).Select(x => (x.Year, x.TotalEntitlement)));
        // One Accrual line per balance; every balance equals its lines.
        Assert.Equal(1198 + 1199, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().LeaveBalanceEntries.CountAsync(e => e.Kind == LeaveBalanceEntryKind.Accrual)));
        foreach (var tenant in new[] { Lva071Pg.TenantA, Lva071Pg.TenantB })
            Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, tenant, sp =>
                LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<HR.Contracts.Application.Abstractions.IContractsRepository>(), tenant, CancellationToken.None)));
        // The record: two openings per agency, the employee without a date named in agency A's.
        var runsA = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveYearRuns.AsNoTracking().ToListAsync());
        Assert.Equal(2, runsA.Count(r => r.Step == LeaveYearStep.Opening && r.Outcome == LeaveYearRunOutcome.Completed));
        Assert.All(runsA, r => Assert.Equal(1, r.Refused));
        Assert.All(runsA, r => Assert.Contains(noDate.ToString("D"), r.Details!, StringComparison.Ordinal));

        watch.Restart();
        var second = await PassAsync(provider);
        output.WriteLine($"PLAN-71 year opening, second pass (nothing to make): {watch.ElapsedMilliseconds} ms");
        Assert.Empty(second.Failed);
        Assert.Equal(1198, await CountAsync(provider, Lva071Pg.TenantA, 2026));
        Assert.Equal(800, await CountAsync(provider, Lva071Pg.TenantB, 2027));
        // Four openings recorded in agency B (two per pass; the test's clock is fixed, so their times are equal): the first pass's made 800
        // each, the second's nothing.
        var secondRuns = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, sp => sp.GetRequiredService<ContractsDbContext>().LeaveYearRuns.AsNoTracking()
            .ToListAsync());
        Assert.Equal([0, 0, 800, 800], secondRuns.Select(r => r.Made).Order());

        // HR.Core cannot list agency A's employees: A fails by name with a Failed run and nothing made; B goes on.
        directory.Unreachable.Add(Lva071Pg.TenantA);
        directory.ByTenant[Lva071Pg.TenantB].Add(new InServiceEmployee(Guid.NewGuid(), new DateOnly(2026, 10, 1), "Active"));
        var third = await PassAsync(provider);
        Assert.Equal([Lva071Pg.TenantA], third.Failed.Select(f => f.TenantId));
        Assert.Equal(1198, await CountAsync(provider, Lva071Pg.TenantA, 2026));
        Assert.Equal(801, await CountAsync(provider, Lva071Pg.TenantB, 2026));
        Assert.Equal(1, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().LeaveYearRuns.CountAsync(r => r.Outcome == LeaveYearRunOutcome.Failed)));
    }

    internal static ServiceProvider Provider(string app, FakeDirectory directory)
    {
        var services = Lva071Pg.AppServices(app);
        services.AddSingleton<IHrCoreServiceRecordClient>(directory);
        services.AddSingleton<TimeProvider>(new FixedTime(new DateTimeOffset(2026, 12, 15, 7, 0, 0, TimeSpan.Zero)));
        services.AddSingleton(Options.Create(new LeaveAccrualOptions()));
        services.AddSingleton(Options.Create(new LeaveYearOpeningOptions()));
        services.AddScoped<LeaveEntitlementService>();
        services.AddScoped<LeaveYearClosingService>();
        services.AddScoped<LeaveYearRunner>();
        return services.BuildServiceProvider();
    }

    private static async Task<bool> PoliciesAsync(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<ContractsDbContext>();
        db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true, MaxDaysPerRequest = 30 });
        db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Sick, MaxDaysPerYear = 15, UsesBalance = false, MaxDaysPerRequest = 15 });
        await db.SaveChangesAsync();
        return true;
    }

    internal static Task<TenantScopeRun> PassAsync(ServiceProvider provider) =>
        TenantScope.RunForTenantsAsync(provider.GetRequiredService<IServiceScopeFactory>(), "leave-year-opening", [Lva071Pg.TenantA, Lva071Pg.TenantB],
            (sp, _, ct) => sp.GetRequiredService<LeaveYearRunner>().RunDailyAsync(ct), CancellationToken.None);

    private static Task<int> CountAsync(ServiceProvider provider, Guid tenant, int year) =>
        Lva071Pg.AsTenantAsync(provider, tenant, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalances.CountAsync(x => x.Year == year && x.LeaveType == LeaveType.Annual));
}
