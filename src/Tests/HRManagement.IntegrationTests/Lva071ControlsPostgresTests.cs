using System.Text;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 (§3, §4, P-7) on PostgreSQL, as the application role under forced row security: two people approving one adjustment at once —
/// one claim wins, one Adjustment line; an adjustment beside an approval's debit keeps the balance equal to its lines; two applies of one
/// opening file at once — one wins, and the unique index of an applied file keeps the agency's year to one; another agency sees none of it.
/// </summary>
[Collection("PostgreSql")]
public sealed class Lva071ControlsPostgresTests(PostgreSqlFixture fixture)
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Directory(Func<IReadOnlyList<InServiceEmployee>> employees) : IHrCoreServiceRecordClient
    {
        public Task<ServiceRecordLookup> GetAsync(Guid employeeId, DateOnly? asOf, CancellationToken ct = default) =>
            Task.FromResult(ServiceRecordLookup.Refused(HrCoreServiceRecordClient.NotFoundMessage));

        public Task<InServiceLookup> ListInServiceAsync(int skip, int take, CancellationToken ct = default)
        {
            var all = employees();
            return Task.FromResult(new InServiceLookup(new InServiceEmployeesPage(all.Skip(skip).Take(take).ToList(), all.Count, skip, take), null));
        }
    }

    private static ServiceProvider Provider(string app, Func<IReadOnlyList<InServiceEmployee>> employees)
    {
        var services = Lva071Pg.AppServices(app);
        services.AddSingleton<TimeProvider>(new FixedTime(new DateTimeOffset(2027, 2, 10, 8, 0, 0, TimeSpan.Zero)));
        services.AddSingleton<IHrCoreServiceRecordClient>(new Directory(employees));
        services.AddSingleton(Options.Create(new LeaveAdjustmentOptions()));
        services.AddSingleton(Options.Create(new LeaveOpeningImportOptions { BatchSize = 50 }));
        services.AddScoped<LeaveAdjustmentService>();
        services.AddScoped<LeaveOpeningBalanceImport>();
        return services.BuildServiceProvider();
    }

    private static async Task<Guid> BalanceAsync(IServiceProvider sp, Guid employee, int entitlement)
    {
        var repository = sp.GetRequiredService<IContractsRepository>();
        var balance = await LeaveBalanceLedger.CreateAsync(repository, new LeaveBalanceOpening(employee, LeaveType.Annual, 2027, entitlement),
            LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, "lva071-controls"), CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return balance.Id;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_approvals_of_one_adjustment_at_once_write_one_line_beside_a_debit_and_the_balance_equals_its_lines()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "adj");
        await using var provider = Provider(await Lva071Pg.ForcedAppAsync(fixture, admin), () => []);
        var maker = Guid.NewGuid();
        var balanceId = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => BalanceAsync(sp, Guid.NewGuid(), 30));
        var (adjustment, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveAdjustmentService>().RecordAsync(balanceId, 3, "تصحيح رصيد منقول", maker, CancellationToken.None));

        var results = await Task.WhenAll(
            Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<LeaveAdjustmentService>().ApproveAsync(adjustment!.Value, Guid.NewGuid(), CancellationToken.None)),
            Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<LeaveAdjustmentService>().ApproveAsync(adjustment!.Value, Guid.NewGuid(), CancellationToken.None)),
            // Beside them, an approval's debit on the same balance.
            Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
            {
                var repository = sp.GetRequiredService<IContractsRepository>();
                var ok = await repository.ExecuteAtomicAsync(t => LeaveBalanceLedger.TryDebitAsync(repository, balanceId, 5, Guid.NewGuid(), null, t), CancellationToken.None);
                return (ok, (string?)null);
            }));

        Assert.Equal(1, results.Take(2).Count(r => r.Item1));
        Assert.True(results[2].Item1);
        var (total, used, lines) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var b = await db.LeaveBalances.AsNoTracking().SingleAsync(x => x.Id == balanceId);
            var l = await db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == balanceId).ToListAsync();
            Assert.Equal(b.TotalEntitlement, l.Where(x => x.Side == LeaveBalanceSide.Entitlement).Sum(x => x.Days));
            Assert.Equal(b.Used, l.Where(x => x.Side == LeaveBalanceSide.Used).Sum(x => x.Days));
            return (b.TotalEntitlement, b.Used, l.Count(x => x.Kind == LeaveBalanceEntryKind.Adjustment));
        });
        Assert.Equal((33, 5, 1), (total, used, lines));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalanceAdjustments.CountAsync()));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_applies_of_one_opening_file_at_once_apply_it_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "imp");
        var employees = Enumerable.Range(0, 120).Select(_ => new InServiceEmployee(Guid.NewGuid(), new DateOnly(2015, 1, 1), "Active")).ToList();
        await using var provider = Provider(await Lva071Pg.ForcedAppAsync(fixture, admin), () => employees);
        await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true });
            await db.SaveChangesAsync();
            return true;
        });
        var file = Encoding.UTF8.GetBytes("employee_id,leave_type,year,entitlement,used\n" +
            string.Join("\n", employees.Select((e, i) => $"{e.EmployeeId:D},Annual,2027,30,{i % 10}")));
        var uploader = Guid.NewGuid();
        var dry = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveOpeningBalanceImport>().DryRunAsync("opening.csv", file, uploader, _ => true, CancellationToken.None));
        Assert.True(dry.Clean, string.Join('\n', dry.Errors));

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveOpeningBalanceImport>().ApplyAsync(dry.ImportId!.Value, file, Guid.NewGuid(), _ => true, CancellationToken.None))));

        Assert.Equal(1, results.Count(r => r.Clean));
        Assert.Equal(LeaveOpeningBalanceImport.AlreadyApplied(2027), results.Single(r => !r.Clean).Refusal);
        Assert.Equal(120, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalances.CountAsync()));
        Assert.Equal(120 + 108, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().LeaveBalanceEntries.CountAsync(e => e.Kind == LeaveBalanceEntryKind.Opening)));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), Lva071Pg.TenantA, CancellationToken.None)));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, sp => sp.GetRequiredService<ContractsDbContext>().LeaveOpeningImports.CountAsync()));
    }
}
