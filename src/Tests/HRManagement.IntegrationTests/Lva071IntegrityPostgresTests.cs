using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 (§1, P-10, D-71-5) on PostgreSQL, as the application role: the integrity report lists an approved request with no transaction,
/// one whose transaction is not completed, and one of a type that uses a balance with no Debit line (not one whose debit is there, nor a
/// sick leave); a restricted caller sees his unit's only. A repair is recorded by one person with a reason and approved by another: a
/// transaction of the request's own is made and completed, or its own completed; a Debit line the balance's used days do not cover is
/// refused with the numbers; the maker decides nothing; another agency sees none of it. Nothing is repaired in bulk.
/// </summary>
[Collection("PostgreSql")]
public sealed class Lva071IntegrityPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly DateOnly Sunday = new(2027, 3, 7);

    private static ServiceProvider Provider(string app)
    {
        var services = Lva071Pg.AppServices(app);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<HRManagement.ServiceDefaults.CodeGeneration.ICodeGenerationClient>(new HRManagement.TestSupport.CodeGeneration.FakeCodeGenerationClient());
        services.AddScoped<LeaveIntegrityService>();
        return services.BuildServiceProvider();
    }

    private static async Task<Guid> ApprovedAsync(IServiceProvider sp, LeaveType type, Guid unit, ServiceTransactionState? transactionState)
    {
        var db = sp.GetRequiredService<ContractsDbContext>();
        var leave = new LeaveRequest
        {
            EmployeeId = Guid.NewGuid(),
            OrgUnitId = unit,
            LeaveType = type,
            StartDate = Sunday,
            EndDate = Sunday.AddDays(2),
            DurationDays = 3,
            Status = ApprovalStatus.Approved,
            CreatedBy = Guid.NewGuid()
        };
        if (transactionState is { } state)
        {
            var transaction = new ServiceTransaction { EmployeeId = leave.EmployeeId, TransactionType = ServiceTransactionType.LeaveAdvance };
            if (state is ServiceTransactionState.Completed or ServiceTransactionState.Archived)
                ServiceTransactionWorkflowHelper.AdvanceToCompleted(transaction, Guid.NewGuid(), "seed");
            if (state == ServiceTransactionState.Archived)
                transaction.MoveTo(ServiceTransactionState.Archived, null, "Archived: the archive's ITransactionArchived");
            db.ServiceTransactions.Add(transaction);
            leave.ServiceTransactionId = transaction.Id;
        }

        db.LeaveRequests.Add(leave);
        await db.SaveChangesAsync();
        return leave.Id;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_report_lists_each_kind_in_scope_and_two_people_repair_one_request_at_a_time()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "integrity");
        await using var provider = Provider(await Lva071Pg.ForcedAppAsync(fixture, admin));
        var unitA = Guid.NewGuid();
        var unitB = Guid.NewGuid();
        var (noTransaction, notCompleted, noDebit, debited, sick, archived) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true });
            db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Sick, MaxDaysPerYear = 15, UsesBalance = false });
            await db.SaveChangesAsync();
            var a = await ApprovedAsync(sp, LeaveType.Annual, unitA, null);
            var b = await ApprovedAsync(sp, LeaveType.Annual, unitA, ServiceTransactionState.Draft);
            var c = await ApprovedAsync(sp, LeaveType.Annual, unitB, ServiceTransactionState.Completed);
            // A request whose Debit line is there: not listed.
            var d = await ApprovedAsync(sp, LeaveType.Annual, unitB, ServiceTransactionState.Completed);
            var repository = sp.GetRequiredService<IContractsRepository>();
            var request = await db.LeaveRequests.AsNoTracking().SingleAsync(r => r.Id == d);
            var balance = await LeaveBalanceLedger.CreateAsync(repository, new LeaveBalanceOpening(request.EmployeeId, LeaveType.Annual, 2027, 30),
                LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, "x"), CancellationToken.None);
            await db.SaveChangesAsync();
            await repository.ExecuteAtomicAsync(t => LeaveBalanceLedger.TryDebitAsync(repository, balance.Id, 3, d, null, t), CancellationToken.None);
            // A sick leave (no balance type) with its completed transaction: not listed.
            var e = await ApprovedAsync(sp, LeaveType.Sick, unitA, ServiceTransactionState.Completed);
            // A sick leave whose transaction the archive took after its approval (Completed → Archived): not listed.
            var f = await ApprovedAsync(sp, LeaveType.Sick, unitA, ServiceTransactionState.Archived);
            return (a, b, c, d, e, f);
        });

        var report = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveIntegrityService>().ReportAsync(null, 1, 50, CancellationToken.None));
        Assert.Equal(3, report.Total);
        var byId = report.Items.ToDictionary(i => i.LeaveRequestId, i => i.Kinds);
        Assert.Equal([LeaveIntegrityKind.NoTransaction, LeaveIntegrityKind.NoDebitLine], byId[noTransaction]);
        Assert.Equal([LeaveIntegrityKind.TransactionNotCompleted, LeaveIntegrityKind.NoDebitLine], byId[notCompleted]);
        Assert.Equal([LeaveIntegrityKind.NoDebitLine], byId[noDebit]);
        Assert.DoesNotContain(debited, byId.Keys);
        Assert.DoesNotContain(sick, byId.Keys);
        Assert.DoesNotContain(archived, byId.Keys);
        // A restricted caller of unit B sees unit B's only; another agency none.
        var scoped = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<LeaveIntegrityService>().ReportAsync([unitB], 1, 50, CancellationToken.None));
        Assert.Equal([noDebit], scoped.Items.Select(i => i.LeaveRequestId));
        Assert.Equal(0, (await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, sp =>
            sp.GetRequiredService<LeaveIntegrityService>().ReportAsync(null, 1, 50, CancellationToken.None))).Total);

        var maker = Guid.NewGuid();
        var checker = Guid.NewGuid();
        Task<T> A<T>(Func<LeaveIntegrityService, Task<T>> work) => Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => work(sp.GetRequiredService<LeaveIntegrityService>()));

        // No transaction: recorded with a reason by one, refused to its maker, approved by another — the request has its own completed
        // transaction, with the repair named in its history.
        Assert.Equal((null, LeaveIntegrityService.ReasonRequired), await A(s => s.RecordAsync(noTransaction, LeaveIntegrityKind.NoTransaction, " ", maker, CancellationToken.None)));
        var (repair, _) = await A(s => s.RecordAsync(noTransaction, LeaveIntegrityKind.NoTransaction, "طلب قديم من البيانات التجريبية", maker, CancellationToken.None));
        Assert.Equal((null, LeaveIntegrityService.AlreadyPending), await A(s => s.RecordAsync(noTransaction, LeaveIntegrityKind.NoTransaction, "مرة ثانية", maker, CancellationToken.None)));
        Assert.Equal((false, LeaveIntegrityService.MakerCannotDecide), await A(s => s.ApproveAsync(repair!.Value, maker, CancellationToken.None)));
        Assert.Equal((true, (string?)null), await A(s => s.ApproveAsync(repair!.Value, checker, CancellationToken.None)));
        var linked = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var r = await db.LeaveRequests.AsNoTracking().SingleAsync(x => x.Id == noTransaction);
            var t = await db.ServiceTransactions.AsNoTracking().Include(x => x.StateHistory).SingleAsync(x => x.Id == r.ServiceTransactionId);
            return (t.State, t.EmployeeId == r.EmployeeId, t.StateHistory.Any(h => h.Reason!.Contains(repair!.Value.ToString("D"), StringComparison.Ordinal)));
        });
        Assert.Equal((ServiceTransactionState.Completed, true, true), linked);
        Assert.Equal((false, LeaveIntegrityService.AlreadyDecided), await A(s => s.ApproveAsync(repair!.Value, Guid.NewGuid(), CancellationToken.None)));

        // Its own transaction not completed: completed by the repair.
        var (second, _) = await A(s => s.RecordAsync(notCompleted, LeaveIntegrityKind.TransactionNotCompleted, "معاملة عالقة", maker, CancellationToken.None));
        Assert.Equal((true, (string?)null), await A(s => s.ApproveAsync(second!.Value, checker, CancellationToken.None)));

        // No Debit line and a balance whose used days do not include the request: refused with the numbers; the way is an adjustment.
        await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var r = await db.LeaveRequests.AsNoTracking().SingleAsync(x => x.Id == noDebit);
            await LeaveBalanceLedger.CreateAsync(sp.GetRequiredService<IContractsRepository>(), new LeaveBalanceOpening(r.EmployeeId, LeaveType.Annual, 2027, 30),
                LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, "x"), CancellationToken.None);
            await db.SaveChangesAsync();
            return true;
        });
        var (third, _) = await A(s => s.RecordAsync(noDebit, LeaveIntegrityKind.NoDebitLine, "قيد ناقص", maker, CancellationToken.None));
        Assert.Equal((false, LeaveIntegrityService.DebitNotCovered(0, 0, 3)), await A(s => s.ApproveAsync(third!.Value, checker, CancellationToken.None)));

        var after = await A(s => s.ReportAsync(null, 1, 50, CancellationToken.None));
        Assert.Equal([LeaveIntegrityKind.NoDebitLine], after.Items.Single(i => i.LeaveRequestId == noTransaction).Kinds);
        Assert.Equal([LeaveIntegrityKind.NoDebitLine], after.Items.Single(i => i.LeaveRequestId == noDebit).Kinds);
    }
}
