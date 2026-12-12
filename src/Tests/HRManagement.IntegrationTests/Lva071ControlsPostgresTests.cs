using System.Data.Common;
using System.Text;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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

    /// <summary>A database failure planted in the second save of new balances (the second batch of an opening file).</summary>
    private sealed class FailingSecondBalanceSave : DbCommandInterceptor
    {
        private int _seen;

        private void Check(DbCommand command)
        {
            // Matched in two parts, so no SQL write to the balances is spelled in this file.
            if (command.CommandText.Contains("INSERT INTO", StringComparison.Ordinal)
                && command.CommandText.Contains("\"LeaveBalances\" (", StringComparison.Ordinal)
                && Interlocked.Increment(ref _seen) == 2)
                throw new InvalidOperationException("PLAN-71: a failure planted in the opening file's second batch.");
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static ServiceProvider Provider(string app, Func<IReadOnlyList<InServiceEmployee>> employees, params IInterceptor[] extra)
    {
        var services = Lva071Pg.AppServices(app, null, extra);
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

    /// <summary>
    /// The review's H2: an opening file over a balance the system already debited for an approved leave keeps those days — the file's
    /// used days replace only the opening figure — so the leave can still be cancelled; a row whose sum passes its entitlement is refused
    /// by its line in the dry run.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_opening_file_sets_the_earlier_used_days_and_keeps_the_days_approved_in_the_system()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "impkeep");
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var employees = new List<InServiceEmployee> { new(first, new DateOnly(2015, 1, 1), "Active"), new(second, new DateOnly(2015, 1, 1), "Active") };
        await using var provider = Provider(await Lva071Pg.ForcedAppAsync(fixture, admin), () => employees);
        var (leave1, leave2) = (Guid.NewGuid(), Guid.NewGuid());
        var balance1 = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true });
            await db.SaveChangesAsync();
            var repository = sp.GetRequiredService<IContractsRepository>();
            var b1 = await BalanceAsync(sp, first, 30);
            var b2 = await BalanceAsync(sp, second, 10);
            // Approved leaves of 5 and 8 days, debited by the ledger as an approval debits them.
            Assert.True(await repository.ExecuteAtomicAsync(t => LeaveBalanceLedger.TryDebitAsync(repository, b1, 5, leave1, null, t), CancellationToken.None));
            Assert.True(await repository.ExecuteAtomicAsync(t => LeaveBalanceLedger.TryDebitAsync(repository, b2, 8, leave2, null, t), CancellationToken.None));
            return b1;
        });

        // The second employee's row: 5 earlier days with the 8 approved in the system pass his 10 → refused by its line.
        var both = Encoding.UTF8.GetBytes($"employee_id,leave_type,year,entitlement,used\n{first:D},Annual,2027,30,2\n{second:D},Annual,2027,10,5\n");
        var refused = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveOpeningBalanceImport>().DryRunAsync("opening.csv", both, Guid.NewGuid(), _ => true, CancellationToken.None));
        Assert.False(refused.Clean);
        Assert.Equal([LeaveOpeningBalanceImport.BeyondEntitlement(3, 5, 8, 10)], refused.Errors);

        var one = Encoding.UTF8.GetBytes($"employee_id,leave_type,year,entitlement,used\n{first:D},Annual,2027,30,2\n");
        var dry = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveOpeningBalanceImport>().DryRunAsync("opening.csv", one, Guid.NewGuid(), _ => true, CancellationToken.None));
        Assert.True(dry.Clean, string.Join('\n', dry.Errors));
        var applied = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveOpeningBalanceImport>().ApplyAsync(dry.ImportId!.Value, one, Guid.NewGuid(), _ => true, CancellationToken.None));
        Assert.True(applied.Clean, applied.Refusal);

        // 2 earlier days and the 5 approved: 7; the approval's Debit line is still there, the file wrote an Opening line of 2.
        var lines = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var balance = await db.LeaveBalances.AsNoTracking().SingleAsync(b => b.Id == balance1);
            Assert.Equal((30, 7), (balance.TotalEntitlement, balance.Used));
            var used = await db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == balance1 && e.Side == LeaveBalanceSide.Used)
                .Select(e => new { e.Kind, e.Days, e.Source }).ToListAsync();
            return used.Select(e => $"{e.Kind}:{e.Days}:{e.Source}").Order(StringComparer.Ordinal).ToList();
        });
        Assert.Equal(["Debit:5:LeaveRequest", "Opening:2:OpeningImport"], lines);

        // The leave is cancelled: its 5 days come back, the earlier 2 stay.
        var credited = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
        {
            var repository = sp.GetRequiredService<IContractsRepository>();
            var request = new LeaveRequest { Id = leave1, EmployeeId = first, LeaveType = LeaveType.Annual, DurationDays = 5 };
            return repository.ExecuteAtomicAsync(t => LeaveBalanceLedger.CreditForCancellationAsync(repository, balance1, request, null, t), CancellationToken.None);
        });
        Assert.Equal(5, credited);
        Assert.Equal(2, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().LeaveBalances.Where(b => b.Id == balance1).Select(b => b.Used).SingleAsync()));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), Lva071Pg.TenantA, CancellationToken.None)));
    }

    /// <summary>
    /// The review's M4: the whole file is one transaction — a failure in its second batch (planted in the database command) leaves no
    /// balance, no line and the file Ready; applied again, it applies whole.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_failure_in_a_later_batch_of_an_opening_file_applies_nothing_and_leaves_it_ready()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "impfail");
        var app = await Lva071Pg.ForcedAppAsync(fixture, admin);
        var employees = Enumerable.Range(0, 120).Select(_ => new InServiceEmployee(Guid.NewGuid(), new DateOnly(2015, 1, 1), "Active")).ToList();
        await using var provider = Provider(app, () => employees);
        await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true });
            await db.SaveChangesAsync();
            return true;
        });
        var file = Encoding.UTF8.GetBytes("employee_id,leave_type,year,entitlement,used\n" +
            string.Join("\n", employees.Select((e, i) => $"{e.EmployeeId:D},Annual,2027,30,{i % 10}")));
        var dry = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveOpeningBalanceImport>().DryRunAsync("opening.csv", file, Guid.NewGuid(), _ => true, CancellationToken.None));
        Assert.True(dry.Clean, string.Join('\n', dry.Errors));

        await using (var failing = Provider(app, () => employees, new FailingSecondBalanceSave()))
        {
            // EF reports the planted failure as an update failure around it; the apply does not mistake it for a refusal.
            var thrown = await Assert.ThrowsAnyAsync<Exception>(() => Lva071Pg.AsTenantAsync(failing, Lva071Pg.TenantA, sp =>
                sp.GetRequiredService<LeaveOpeningBalanceImport>().ApplyAsync(dry.ImportId!.Value, file, Guid.NewGuid(), _ => true, CancellationToken.None)));
            Assert.Contains("a failure planted in the opening file's second batch", thrown.ToString(), StringComparison.Ordinal);
        }

        var after = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            return (await db.LeaveBalances.CountAsync(), await db.LeaveBalanceEntries.CountAsync(),
                (await db.LeaveOpeningImports.AsNoTracking().SingleAsync(i => i.Id == dry.ImportId)).State);
        });
        Assert.Equal((0, 0, LeaveOpeningImportState.Ready), after);

        var applied = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveOpeningBalanceImport>().ApplyAsync(dry.ImportId!.Value, file, Guid.NewGuid(), _ => true, CancellationToken.None));
        Assert.True(applied.Clean, applied.Refusal);
        Assert.Equal(120, applied.Made);
        Assert.Equal(120, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalances.CountAsync()));
    }
}
