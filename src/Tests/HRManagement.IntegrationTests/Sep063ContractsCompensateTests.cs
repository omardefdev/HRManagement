using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HRManagement.IntegrationTests.Support;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.Integration;
using HRManagement.TestSupport.Workflow;
using MassTransit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-63 (§3, P-9, P-7 rule 1): HR.Contracts' separation party. Its execution closes the leaver's pending leave and advance and his
/// approved leave that starts after the effective date (through the leave's own cancellation: the balance credited back, its transaction
/// cancelled, <c>ILeaveCancelled</c> published) with this separation's marker; an approved leave before the effective date, an older
/// cancelled request and another employee's request are not touched. Its compensation gives back the contract the execution ended (its
/// status and end date before), the pending requests (Pending again), and lists the approved leave for manual re-entry — never approving
/// it again. A second compensation changes nothing.
/// </summary>
public sealed class Sep063ContractsCompensateTests
{
    private static readonly DateOnly Effective = new(2026, 11, 1);

    private sealed record Host(IServiceScope Scope, ContractsDbContext Db, SpyEventPublisher Spy) : IDisposable
    {
        public IServiceProvider Services => Scope.ServiceProvider;
        public void Dispose() => Scope.Dispose();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static async Task<Host> HostAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var spy = new SpyEventPublisher();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ContractsDbContext>(o => o.UseSqlite(connection));
        services.AddSingleton<IEventPublisher>(spy);
        services.AddSingleton<IEmployeeLifecycleGate, AllowAllLifecycleGate>();
        services.AddSingleton<TimeProvider>(new FixedTime(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero)));
        services.AddSingleton<IWorkflowApprovalClient>(new FakeWorkflowApprovalClient());
        services.AddContractsApplicationForTests(new FakeHrCoreActiveRegimeClient());
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
        await db.Database.EnsureCreatedAsync();
        return new Host(scope, db, spy);
    }

    private sealed class AllowAllLifecycleGate : IEmployeeLifecycleGate
    {
        public Task<SeparationGateResult> AssertCanStartSeparationAsync(Guid employeeId, CancellationToken ct) => Task.FromResult(SeparationGateResult.Allow);
        public Task<SeparationGateResult> AssertCanPublishSeparationAsync(Guid employeeId, CancellationToken ct) => Task.FromResult(SeparationGateResult.Allow);
    }

    private sealed class Captured
    {
        public List<object> Acknowledged { get; } = [];
        public List<object> LeavesCancelled { get; } = [];
    }

    private static ConsumeContext<IExecuteSeparationParty> Context(Guid employee, Guid separation, bool compensate, Captured captured)
    {
        var context = new Mock<ConsumeContext<IExecuteSeparationParty>>();
        context.SetupGet(c => c.Message).Returns(Mock.Of<IExecuteSeparationParty>(m =>
            m.EmployeeId == employee && m.SeparationRecordId == separation && m.Party == ProcessParties.Contracts
            && m.Compensate == compensate && m.EffectiveDate == Effective.ToDateTime(TimeOnly.MinValue)));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.Setup(c => c.Publish<ISeparationPartyCompleted>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((v, _) => captured.Acknowledged.Add(v)).Returns(Task.CompletedTask);
        context.Setup(c => c.Publish<ISeparationPartyFaulted>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((v, _) => throw new Xunit.Sdk.XunitException($"faulted: {v}")).Returns(Task.CompletedTask);
        context.Setup(c => c.Publish<ILeaveCancelled>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((v, _) => captured.LeavesCancelled.Add(v)).Returns(Task.CompletedTask);
        return context.Object;
    }

    private static string Evidence(object acknowledged) => (string)acknowledged.GetType().GetProperty("EvidenceRef")!.GetValue(acknowledged)!;

    private static LeaveRequest Leave(Guid employee, ApprovalStatus status, DateOnly start, int days = 3) => new()
    {
        EmployeeId = employee,
        LeaveType = LeaveType.Annual,
        StartDate = start,
        EndDate = start.AddDays(days - 1),
        DurationDays = days,
        Status = status
    };

    [Fact]
    public async Task The_party_closes_only_this_leavers_open_requests_and_its_compensation_gives_back_only_what_it_took()
    {
        using var h = await HostAsync();
        var employee = Guid.NewGuid();
        var type = TestDataFactory.CreateContractType();
        var contract = TestDataFactory.CreatePendingContract(employee, type);
        contract.Status = ContractStatus.Active;
        contract.StartDate = new DateOnly(2024, 1, 1);
        contract.EndDate = new DateOnly(2027, 12, 31);
        h.Db.ContractTypes.Add(type);
        h.Db.Contracts.Add(contract);
        await h.Db.SaveChangesAsync();
        var separation = await SeparationJourneyDriver.ReadyToExecuteAsync(h.Services, employee, contract.Id, Effective);
        Assert.True((await SeparationJourneyDriver.ExecuteAsync(h.Services, separation)).Success);
        h.Db.ChangeTracker.Clear();
        var ended = await h.Db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal((ContractStatus.Terminated, (DateOnly?)Effective, (Guid?)separation, (ContractStatus?)ContractStatus.Active, (DateOnly?)new DateOnly(2027, 12, 31)),
            (ended.Status, ended.EndDate, ended.TerminatedBySeparationId, ended.StatusBeforeSeparation, ended.EndDateBeforeSeparation));

        var pending = Leave(employee, ApprovalStatus.Pending, new DateOnly(2026, 12, 10));
        var approvedLater = Leave(employee, ApprovalStatus.Approved, new DateOnly(2026, 12, 20), days: 5);
        var approvedBefore = Leave(employee, ApprovalStatus.Approved, new DateOnly(2026, 10, 5));
        // Planted history: a request cancelled long ago, and another employee's pending request.
        var olderCancelled = Leave(employee, ApprovalStatus.Cancelled, new DateOnly(2026, 3, 1));
        var someoneElses = Leave(Guid.NewGuid(), ApprovalStatus.Pending, new DateOnly(2026, 12, 10));
        var advance = new AdvanceRequest { EmployeeId = employee, Amount = 100_000m, Status = ApprovalStatus.Pending, Reason = "سلفة" };
        h.Db.LeaveRequests.AddRange(pending, approvedLater, approvedBefore, olderCancelled, someoneElses);
        h.Db.AdvanceRequests.Add(advance);
        // PLAN-71: the balance through the ledger — 30 days, 8 used before the ledger (an Opening and a Debit line, as the migration
        // writes for an older balance).
        var balance = await LeaveBalanceLedger.CreateAsync(h.Services.GetRequiredService<IContractsRepository>(),
            new LeaveBalanceOpening(employee, LeaveType.Annual, 2026, 30), LeaveBalanceEntryKind.Opening,
            new LeaveBalanceMovement(LeaveBalanceEntrySource.Migration, LeaveBalanceLedger.MigrationSourceRef), CancellationToken.None, usedDays: 8);
        await h.Db.SaveChangesAsync();
        h.Db.ChangeTracker.Clear();

        var consumer = new ContractsSeparationPartyConsumer(h.Db, h.Services.GetRequiredService<IContractsRepository>(),
            NullLogger<ContractsSeparationPartyConsumer>.Instance);
        var captured = new Captured();
        // The bus runs a consumer inside its outbox's database transaction; PLAN-71's ledger credits a balance only inside one.
        await using (var transaction = await h.Db.Database.BeginTransactionAsync())
        {
            await consumer.Consume(Context(employee, separation, compensate: false, captured));
            await transaction.CommitAsync();
        }

        Assert.Equal("contracts:leave=2:advance=1", Evidence(Assert.Single(captured.Acknowledged)));
        Assert.Single(captured.LeavesCancelled);
        h.Db.ChangeTracker.Clear();
        async Task<LeaveRequest> ReadLeave(Guid id) => await h.Db.LeaveRequests.AsNoTracking().SingleAsync(l => l.Id == id);
        Assert.Equal((ApprovalStatus.Cancelled, (Guid?)separation, ContractsSeparationPartyConsumer.SeparationCancellationReason),
            ((await ReadLeave(pending.Id)).Status, (await ReadLeave(pending.Id)).CancelledBySeparationId, (await ReadLeave(pending.Id)).CancellationReason!));
        Assert.Equal((ApprovalStatus.Cancelled, (ApprovalStatus?)ApprovalStatus.Approved),
            ((await ReadLeave(approvedLater.Id)).Status, (await ReadLeave(approvedLater.Id)).StatusBeforeSeparation));
        Assert.Equal(3, (await h.Db.LeaveBalances.AsNoTracking().SingleAsync(b => b.Id == balance.Id)).Used);
        // PLAN-71: the days came back with a Credit line, so the balance still equals its lines (8 − 5).
        Assert.Equal(3, await h.Db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == balance.Id && e.Side == LeaveBalanceSide.Used).SumAsync(e => e.Days));
        Assert.Equal(ApprovalStatus.Approved, (await ReadLeave(approvedBefore.Id)).Status);
        Assert.Equal((ApprovalStatus.Cancelled, (Guid?)null), ((await ReadLeave(olderCancelled.Id)).Status, (await ReadLeave(olderCancelled.Id)).CancelledBySeparationId));
        Assert.Equal(ApprovalStatus.Pending, (await ReadLeave(someoneElses.Id)).Status);
        Assert.Equal(ApprovalStatus.Cancelled, (await h.Db.AdvanceRequests.AsNoTracking().SingleAsync(a => a.Id == advance.Id)).Status);

        captured = new Captured();
        await consumer.Consume(Context(employee, separation, compensate: true, captured));
        Assert.StartsWith("contracts:compensated:contract=1:leave=1:advance=1:reenter=1:", Evidence(Assert.Single(captured.Acknowledged)));
        Assert.Empty(captured.LeavesCancelled);

        h.Db.ChangeTracker.Clear();
        var restored = await h.Db.Contracts.AsNoTracking().SingleAsync(c => c.Id == contract.Id);
        Assert.Equal((ContractStatus.Active, (DateOnly?)new DateOnly(2027, 12, 31), (Guid?)null), (restored.Status, restored.EndDate, restored.TerminatedBySeparationId));
        Assert.Equal((ApprovalStatus.Pending, (Guid?)null), ((await ReadLeave(pending.Id)).Status, (await ReadLeave(pending.Id)).CancelledBySeparationId));
        Assert.Equal((ApprovalStatus.Cancelled, (Guid?)separation), ((await ReadLeave(approvedLater.Id)).Status, (await ReadLeave(approvedLater.Id)).CancelledBySeparationId));
        Assert.Equal(ApprovalStatus.Pending, (await h.Db.AdvanceRequests.AsNoTracking().SingleAsync(a => a.Id == advance.Id)).Status);
        Assert.Equal(ApprovalStatus.Cancelled, (await ReadLeave(olderCancelled.Id)).Status);
        var history = await h.Db.ServiceTransactions.AsNoTracking().Include(t => t.StateHistory).SingleAsync(t => t.SeparationRecordId == separation);
        Assert.Contains(history.StateHistory, x => x.Reason != null && x.Reason.Contains(approvedLater.Id.ToString()));

        captured = new Captured();
        await consumer.Consume(Context(employee, separation, compensate: true, captured));
        Assert.StartsWith("contracts:compensated:contract=0:leave=0:advance=0:reenter=1", Evidence(Assert.Single(captured.Acknowledged)));
    }
}
