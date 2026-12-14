using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.Policy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-71 (§5, P-8, D-71-1): leave types without a balance are measured by their policy's limits — a sick leave with no balance row,
/// within the limits, is approved and debits nothing; one past the per-request limit, or past the yearly limit with the year's approved
/// days, is refused with the limit's message; a type with no policy of the agency is refused; the annual type still needs its balance (a
/// missing one refuses, as before). A cancelled leave of a type without a balance gives nothing back to an older balance of that type.
/// </summary>
public sealed class Lva071LimitsTests : IAsyncDisposable
{
    // 2027-03-07 is a Sunday: Sunday to Thursday holds five working days.
    private static readonly DateOnly Sunday = new(2027, 3, 7);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ContractsDbContext _db;
    private readonly ContractsRepository _repository;
    private readonly Guid _employee = Guid.NewGuid();

    public Lva071LimitsTests()
    {
        _connection.Open();
        _db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _repository = new ContractsRepository(_db);
        _db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true, MaxDaysPerRequest = 30 });
        _db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Sick, MaxDaysPerYear = 15, UsesBalance = false, MaxDaysPerRequest = 7 });
        _db.SaveChanges();
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<Guid> LeaveAsync(LeaveType type, DateOnly start, DateOnly end, ApprovalStatus status = ApprovalStatus.Pending)
    {
        var transaction = new ServiceTransaction { EmployeeId = _employee, TransactionType = ServiceTransactionType.LeaveAdvance };
        var leave = new LeaveRequest
        {
            EmployeeId = _employee,
            LeaveType = type,
            StartDate = start,
            EndDate = end,
            DurationDays = LeaveAndAdvanceRules.ComputeLeaveDurationDays(start, end),
            Status = status,
            CreatedBy = Guid.NewGuid(),
            ServiceTransactionId = transaction.Id
        };
        _db.ServiceTransactions.Add(transaction);
        _db.LeaveRequests.Add(leave);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return leave.Id;
    }

    private Task<(bool Success, string? Error)> ApproveAsync(Guid leave) =>
        new ApproveLeaveRequestHandler(_repository, Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
            .Handle(new ApproveLeaveRequestCommand(leave, Guid.NewGuid()), CancellationToken.None);

    [Fact]
    public async Task A_sick_leave_without_a_balance_row_within_its_limits_is_approved_and_debits_nothing()
    {
        var leave = await LeaveAsync(LeaveType.Sick, Sunday, Sunday.AddDays(4));
        Assert.Equal((true, (string?)null), await ApproveAsync(leave));
        Assert.Equal(0, await _db.LeaveBalances.CountAsync());
        Assert.Equal(0, await _db.LeaveBalanceEntries.CountAsync());
    }

    [Fact]
    public async Task Past_the_per_request_limit_is_refused_with_the_limits_message()
    {
        // Two working weeks: ten days, past the sick policy's seven.
        var leave = await LeaveAsync(LeaveType.Sick, Sunday, Sunday.AddDays(11));
        var refused = await ApproveAsync(leave);
        Assert.False(refused.Success);
        Assert.Equal("مدة الإجازة (10 يوم) تتجاوز الحد الأقصى للطلب الواحد من إجازة مرضية (7 يوم).", refused.Error);
        Assert.Equal(ApprovalStatus.Pending, (await _db.LeaveRequests.AsNoTracking().SingleAsync(l => l.Id == leave)).Status);
    }

    [Fact]
    public async Task Past_the_yearly_limit_with_the_years_approved_days_is_refused()
    {
        // Already approved in 2027: five and five days; this one adds six: 16 > 15.
        await LeaveAsync(LeaveType.Sick, new DateOnly(2027, 1, 3), new DateOnly(2027, 1, 7), ApprovalStatus.Approved);
        await LeaveAsync(LeaveType.Sick, new DateOnly(2027, 2, 7), new DateOnly(2027, 2, 11), ApprovalStatus.Approved);
        // Another year's and a cancelled one do not count.
        await LeaveAsync(LeaveType.Sick, new DateOnly(2026, 2, 8), new DateOnly(2026, 2, 12), ApprovalStatus.Approved);
        await LeaveAsync(LeaveType.Sick, new DateOnly(2027, 4, 4), new DateOnly(2027, 4, 8), ApprovalStatus.Cancelled);
        var leave = await LeaveAsync(LeaveType.Sick, Sunday, Sunday.AddDays(7));

        var refused = await ApproveAsync(leave);

        Assert.Equal((false, "أيام إجازة مرضية المعتمدة في 2027 (10 يوم) مع هذا الطلب (6 يوم) تتجاوز الحد السنوي (15 يوم)."), refused);
        var five = await LeaveAsync(LeaveType.Sick, Sunday.AddDays(14), Sunday.AddDays(18));
        Assert.True((await ApproveAsync(five)).Success);
    }

    [Fact]
    public async Task A_type_without_a_policy_is_refused_and_the_annual_type_still_needs_its_balance()
    {
        Assert.Equal((false, LeaveAndAdvanceRules.NoPolicyError), await ApproveAsync(await LeaveAsync(LeaveType.Unpaid, Sunday, Sunday.AddDays(2))));
        Assert.Equal((false, "لا يوجد رصيد إجازات مسجل لهذا الموظف/النوع/السنة."), await ApproveAsync(await LeaveAsync(LeaveType.Annual, Sunday, Sunday.AddDays(2))));
    }

    [Fact]
    public async Task A_cancelled_leave_of_a_type_without_a_balance_gives_nothing_to_an_older_balance_of_that_type()
    {
        // An older sick balance (from before PLAN-71), now not in use.
        await LeaveBalanceLedger.CreateAsync(_repository, new LeaveBalanceOpening(_employee, LeaveType.Sick, 2027, 15),
            LeaveBalanceEntryKind.Opening, new LeaveBalanceMovement(LeaveBalanceEntrySource.Migration, LeaveBalanceLedger.MigrationSourceRef),
            CancellationToken.None, usedDays: 5);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var leave = await LeaveAsync(LeaveType.Sick, Sunday, Sunday.AddDays(2));
        Assert.True((await ApproveAsync(leave)).Success);

        var cancelled = await new CancelLeaveRequestHandler(_repository, Mock.Of<IEventPublisher>())
            .Handle(new CancelLeaveRequestCommand(leave, Guid.NewGuid()), CancellationToken.None);

        Assert.True(cancelled.Success, cancelled.Error);
        var balance = await _db.LeaveBalances.AsNoTracking().SingleAsync();
        Assert.Equal((15, 5), (balance.TotalEntitlement, balance.Used));
        Assert.Equal(0, await _db.LeaveBalanceEntries.CountAsync(e => e.Kind == LeaveBalanceEntryKind.Credit));
    }
}
