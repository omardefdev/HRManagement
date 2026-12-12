using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using MassTransit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-71 (P-5): the balance at hire — <c>EmployeeCreatedConsumer</c> makes this year's annual balance (Damascus's year) in proportion to
/// the event's service start, and next year's inside the opening window; a redelivery adds no second balance and no second line; an event
/// without a start takes HR.Core's hire date; an employee HR.Core does not know gets nothing (and the message is acknowledged); HR.Core
/// unreachable throws (the bus retries); an agency without a policy that uses a balance gets nothing.
/// </summary>
public sealed class Lva071EntitlementAtHireTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ContractsDbContext _db;
    private readonly ContractsRepository _repository;
    private readonly Mock<IHrCoreServiceRecordClient> _hrCore = new(MockBehavior.Strict);

    public Lva071EntitlementAtHireTests()
    {
        _connection.Open();
        _db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _repository = new ContractsRepository(_db);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task PoliciesAsync()
    {
        _db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true, MaxDaysPerRequest = 30 });
        _db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Sick, MaxDaysPerYear = 15, UsesBalance = false, MaxDaysPerRequest = 15 });
        await _db.SaveChangesAsync();
    }

    private EmployeeCreatedConsumer Consumer(DateTimeOffset now)
    {
        var clock = new FixedTime(now);
        var opening = Options.Create(new LeaveYearOpeningOptions());
        var service = new LeaveEntitlementService(_repository, _hrCore.Object, Options.Create(new LeaveAccrualOptions()), opening, clock,
            NullLogger<LeaveEntitlementService>.Instance);
        return new EmployeeCreatedConsumer(_db, NullLogger<EmployeeCreatedConsumer>.Instance, service, opening, clock);
    }

    private static ConsumeContext<IEmployeeCreated> Context(Guid employee, DateOnly? start)
    {
        var message = new Mock<IEmployeeCreated>();
        message.SetupGet(m => m.EmployeeId).Returns(employee);
        message.SetupGet(m => m.FullName).Returns("موظف اختبار");
        message.SetupGet(m => m.NationalIdHash).Returns("hash");
        message.SetupGet(m => m.EmploymentType).Returns("Permanent");
        message.SetupGet(m => m.ServiceStartDate).Returns(start);
        var context = new Mock<ConsumeContext<IEmployeeCreated>>();
        context.SetupGet(c => c.Message).Returns(message.Object);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    private async Task<List<LeaveBalance>> BalancesAsync(Guid employee) =>
        await _db.LeaveBalances.AsNoTracking().Where(b => b.EmployeeId == employee).OrderBy(b => b.Year).ToListAsync();

    [Fact]
    public async Task A_hire_inside_the_year_gets_the_proportion_and_a_redelivery_adds_nothing()
    {
        await PoliciesAsync();
        var employee = Guid.NewGuid();
        // 2027-03-10 in Damascus: only 2027 is open.
        var consumer = Consumer(new DateTimeOffset(2027, 3, 10, 9, 0, 0, TimeSpan.Zero));
        var start = new DateOnly(2027, 7, 1);

        await consumer.Consume(Context(employee, start));
        _db.ChangeTracker.Clear();
        await consumer.Consume(Context(employee, start));
        _db.ChangeTracker.Clear();

        var balance = Assert.Single(await BalancesAsync(employee));
        // Computed here from the policy's value and the date, not by the product's rule: 30 × 184 ÷ 365 = 15.12, down to 15.
        Assert.Equal((LeaveType.Annual, 2027, 15, 0, (DateOnly?)start), (balance.LeaveType, balance.Year, balance.TotalEntitlement, balance.Used, balance.EntitlementFrom));
        var line = Assert.Single(await _db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == balance.Id).ToListAsync());
        Assert.Equal((LeaveBalanceEntryKind.Accrual, LeaveBalanceSide.Entitlement, 15, LeaveBalanceEntrySource.Hire), (line.Kind, line.Side, line.Days, line.Source));
        // The sick type does not use a balance: none made.
        Assert.DoesNotContain(await BalancesAsync(employee), b => b.LeaveType == LeaveType.Sick);
        // The snapshot keeps the service start.
        Assert.Equal(start, await _db.EmployeeOrgUnitSnapshots.AsNoTracking().Where(s => s.EmployeeId == employee)
            .Select(s => EF.Property<DateOnly?>(s, ContractsDbContext.EmployeeServiceStartDateProperty)).SingleAsync());
    }

    [Fact]
    public async Task Inside_the_opening_window_the_next_year_is_made_too()
    {
        await PoliciesAsync();
        var employee = Guid.NewGuid();
        // 2026-12-15 in Damascus: 2026 and 2027 are open. Hired 2026-12-01: 2026 is 31 of 365 days (2.55 → 2), 2027 whole.
        await Consumer(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero)).Consume(Context(employee, new DateOnly(2026, 12, 1)));

        var balances = await BalancesAsync(employee);
        Assert.Equal([(2026, 2), (2027, 30)], balances.Select(b => (b.Year, b.TotalEntitlement)));
        Assert.Null(balances[1].EntitlementFrom);
    }

    [Fact]
    public async Task Without_a_start_on_the_event_HR_Core_s_hire_date_is_taken_and_an_unknown_employee_gets_nothing()
    {
        await PoliciesAsync();
        var known = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        _hrCore.Setup(c => c.GetAsync(known, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceRecordLookup(new ServiceRecordDto(known, new DateOnly(2027, 10, 1), null, null, [], null), null));
        _hrCore.Setup(c => c.GetAsync(unknown, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServiceRecordLookup.Refused(HrCoreServiceRecordClient.NotFoundMessage));
        var consumer = Consumer(new DateTimeOffset(2027, 10, 5, 9, 0, 0, TimeSpan.Zero));

        await consumer.Consume(Context(known, null));
        await consumer.Consume(Context(unknown, null));

        Assert.Equal(7, Assert.Single(await BalancesAsync(known)).TotalEntitlement); // 30 × 92 ÷ 365 = 7.56 → 7
        Assert.Empty(await BalancesAsync(unknown));
    }

    [Fact]
    public async Task HR_Core_unreachable_throws_so_the_message_is_retried_and_nothing_is_made()
    {
        await PoliciesAsync();
        var employee = Guid.NewGuid();
        _hrCore.Setup(c => c.GetAsync(employee, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ServiceRecordLookup.Refused(HrCoreServiceRecordClient.UnavailableMessage + " (503)"));

        await Assert.ThrowsAsync<LeaveYearOpeningUnavailableException>(() =>
            Consumer(new DateTimeOffset(2027, 3, 10, 9, 0, 0, TimeSpan.Zero)).Consume(Context(employee, null)));
        _db.ChangeTracker.Clear();
        Assert.Empty(await BalancesAsync(employee));
    }

    [Fact]
    public async Task An_agency_without_a_policy_that_uses_a_balance_gets_nothing()
    {
        var employee = Guid.NewGuid();
        await Consumer(new DateTimeOffset(2027, 3, 10, 9, 0, 0, TimeSpan.Zero)).Consume(Context(employee, new DateOnly(2020, 1, 1)));
        Assert.Empty(await BalancesAsync(employee));
    }
}
