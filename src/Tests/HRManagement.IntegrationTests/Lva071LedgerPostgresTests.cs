using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.Policy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 (§1, P-4) on PostgreSQL, as the application role under forced row security: an approval and a cancellation each write one
/// ledger line in their transaction and the balance always equals its lines; two approvals at once cannot overdraw; the same movement is
/// never written twice; a request without a transaction of its own is refused before anything is claimed (no engine question, no claim,
/// no debit, no other transaction touched); another agency sees none of it.
/// </summary>
[Collection("PostgreSql")]
public sealed class Lva071LedgerPostgresTests(PostgreSqlFixture fixture)
{
    // 2027-03-07 is a Sunday: Sunday to Tuesday holds three working days.
    private static readonly DateOnly Sunday = new(2027, 3, 7);

    private static ApproveLeaveRequestHandler Approve(IServiceProvider sp, FakePolicyEnforceClient? policy = null) =>
        new(sp.GetRequiredService<IContractsRepository>(), Mock.Of<IEventPublisher>(), policy ?? new FakePolicyEnforceClient());

    private static CancelLeaveRequestHandler Cancel(IServiceProvider sp) =>
        new(sp.GetRequiredService<IContractsRepository>(), Mock.Of<IEventPublisher>());

    private static async Task<Guid> BalanceAsync(IServiceProvider sp, Guid employee, int entitlement, int year = 2027)
    {
        var repository = sp.GetRequiredService<IContractsRepository>();
        var balance = await LeaveBalanceLedger.CreateAsync(repository, new LeaveBalanceOpening(employee, LeaveType.Annual, year, entitlement),
            LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, $"lva071-test-{year}"), CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return balance.Id;
    }

    private static async Task<(int Total, int Used, int EntitlementLines, int UsedLines, int Lines)> ReadAsync(IServiceProvider sp, Guid balanceId)
    {
        var db = sp.GetRequiredService<ContractsDbContext>();
        var b = await db.LeaveBalances.AsNoTracking().SingleAsync(x => x.Id == balanceId);
        var lines = await db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == balanceId).ToListAsync();
        return (b.TotalEntitlement, b.Used,
            lines.Where(l => l.Side == LeaveBalanceSide.Entitlement).Sum(l => l.Days),
            lines.Where(l => l.Side == LeaveBalanceSide.Used).Sum(l => l.Days),
            lines.Count);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_approval_and_a_cancellation_write_a_debit_and_a_credit_and_the_balance_equals_its_lines()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "flow");
        await using var provider = Lva071Pg.AppProvider(await Lva071Pg.ForcedAppAsync(fixture, admin));
        var employee = Guid.NewGuid();
        var approver = Guid.NewGuid();

        var balanceId = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => BalanceAsync(sp, employee, 30));
        var (leave, transaction) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, Sunday, Sunday.AddDays(2)));

        var approved = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Approve(sp).Handle(new ApproveLeaveRequestCommand(leave, approver), CancellationToken.None));
        Assert.True(approved.Success, approved.Error);
        var afterApproval = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => ReadAsync(sp, balanceId));
        Assert.Equal((30, 3, 30, 3, 2), afterApproval);
        var debit = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().LeaveBalanceEntries.AsNoTracking().SingleAsync(e => e.Kind == LeaveBalanceEntryKind.Debit));
        Assert.Equal((LeaveBalanceSide.Used, 3, LeaveBalanceEntrySource.LeaveRequest, leave.ToString("D"), (Guid?)approver, Lva071Pg.TenantA),
            (debit.Side, debit.Days, debit.Source, debit.SourceRef, debit.ActorId, debit.TenantId));
        Assert.Equal(ServiceTransactionState.Completed, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().ServiceTransactions.AsNoTracking().Where(t => t.Id == transaction).Select(t => t.State).SingleAsync()));

        var cancelled = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Cancel(sp).Handle(new CancelLeaveRequestCommand(leave, approver), CancellationToken.None));
        Assert.True(cancelled.Success, cancelled.Error);
        Assert.Equal((30, 0, 30, 0, 3), await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => ReadAsync(sp, balanceId)));
        var credit = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().LeaveBalanceEntries.AsNoTracking().SingleAsync(e => e.Kind == LeaveBalanceEntryKind.Credit));
        Assert.Equal((-3, leave.ToString("D")), (credit.Days, credit.SourceRef));

        // The reconciliation counts nothing; another agency sees no balance and no line of agency A.
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            LeaveBalanceReconciliation.CountAsync(sp.GetRequiredService<IContractsRepository>(), Lva071Pg.TenantA, CancellationToken.None)));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalanceEntries.CountAsync()));
        Assert.Equal(0, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalances.CountAsync()));

        // Each line has its audit row (inserted through the context).
        Assert.Equal(3L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "AuditLogs" WHERE "EntityType" = 'LeaveBalanceEntry' AND "Action" = 'Created'"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_approvals_at_once_cannot_overdraw_and_each_debit_has_one_line()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "race");
        await using var provider = Lva071Pg.AppProvider(await Lva071Pg.ForcedAppAsync(fixture, admin));
        var employee = Guid.NewGuid();
        var balanceId = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => BalanceAsync(sp, employee, 5));
        var (first, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, Sunday, Sunday.AddDays(2)));
        var (second, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, Sunday.AddDays(7), Sunday.AddDays(9)));

        var results = await Task.WhenAll(
            Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Approve(sp).Handle(new ApproveLeaveRequestCommand(first, Guid.NewGuid()), CancellationToken.None)),
            Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Approve(sp).Handle(new ApproveLeaveRequestCommand(second, Guid.NewGuid()), CancellationToken.None)));

        Assert.Equal(1, results.Count(r => r.Success));
        Assert.Equal((5, 3, 5, 3, 2), await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => ReadAsync(sp, balanceId)));
        var statuses = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveRequests.AsNoTracking()
            .Where(l => l.Id == first || l.Id == second).Select(l => l.Status).ToListAsync());
        Assert.Equal([ApprovalStatus.Approved, ApprovalStatus.Pending], statuses.OrderBy(s => s == ApprovalStatus.Pending));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_same_movement_is_never_written_twice()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "repeat");
        await using var provider = Lva071Pg.AppProvider(await Lva071Pg.ForcedAppAsync(fixture, admin));
        var employee = Guid.NewGuid();
        var balanceId = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => BalanceAsync(sp, employee, 30));
        var (leave, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, Sunday, Sunday.AddDays(2)));
        Assert.True((await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Approve(sp).Handle(new ApproveLeaveRequestCommand(leave, Guid.NewGuid()), CancellationToken.None))).Success);

        // The approval again: the request is no longer pending, nothing moves.
        var again = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Approve(sp).Handle(new ApproveLeaveRequestCommand(leave, Guid.NewGuid()), CancellationToken.None));
        Assert.False(again.Success);

        // The same debit written again for the same request: the ledger's unique index refuses it and the transaction rolls back, so the
        // row count it made is undone too.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var repository = sp.GetRequiredService<IContractsRepository>();
            return await repository.ExecuteAtomicAsync(token => LeaveBalanceLedger.TryDebitAsync(repository, balanceId, 3, leave, null, token), CancellationToken.None);
        }));
        Assert.Equal((30, 3, 30, 3, 2), await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => ReadAsync(sp, balanceId)));

        // A balance made twice for one employee, type and year: the second is refused by the unique index.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => BalanceAsync(sp, employee, 30)));
        Assert.Equal(1, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveBalances.CountAsync()));

        // Outside a transaction the ledger refuses to move a balance at all.
        var outside = await Assert.ThrowsAsync<InvalidOperationException>(() => Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            LeaveBalanceLedger.TryDebitAsync(sp.GetRequiredService<IContractsRepository>(), balanceId, 1, Guid.NewGuid(), null, CancellationToken.None)));
        Assert.Equal(LeaveBalanceLedger.OutsideTransactionError, outside.Message);
        Assert.Equal((30, 3, 30, 3, 2), await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => ReadAsync(sp, balanceId)));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_request_without_its_own_transaction_is_refused_before_anything_is_claimed()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "notx");
        await using var provider = Lva071Pg.AppProvider(await Lva071Pg.ForcedAppAsync(fixture, admin));
        var employee = Guid.NewGuid();
        var balanceId = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => BalanceAsync(sp, employee, 30));
        // The employee's newest LeaveAdvance transaction is an advance's, pending: the older approval would have completed it.
        var advanceTransaction = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            var t = new ServiceTransaction { EmployeeId = employee, TransactionType = ServiceTransactionType.LeaveAdvance, Notes = "سلفة" };
            db.ServiceTransactions.Add(t);
            await db.SaveChangesAsync();
            return t.Id;
        });
        var stateBefore = await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "State" || '|' || "UpdatedAt"::text FROM "ServiceTransactions" WHERE "Id" = '{advanceTransaction}'""");
        var (leave, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, Sunday, Sunday.AddDays(2), withTransaction: false));

        var policy = new FakePolicyEnforceClient();
        var refused = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Approve(sp, policy).Handle(new ApproveLeaveRequestCommand(leave, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal((false, ApproveLeaveRequestHandler.NoTransactionError), refused);
        Assert.Empty(policy.Requests);
        Assert.Equal(ApprovalStatus.Pending, await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            sp.GetRequiredService<ContractsDbContext>().LeaveRequests.AsNoTracking().Where(l => l.Id == leave).Select(l => l.Status).SingleAsync()));
        Assert.Equal((30, 0, 30, 0, 1), await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => ReadAsync(sp, balanceId)));
        Assert.Equal(stateBefore, await Pol047Pg.ScalarAsync<string>(admin, $"""SELECT "State" || '|' || "UpdatedAt"::text FROM "ServiceTransactions" WHERE "Id" = '{advanceTransaction}'"""));
    }
}
