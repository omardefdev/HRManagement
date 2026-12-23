using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Services;
using HR.Contracts.Application.Features.AdvanceRequests;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Policy;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Services;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-38 (P6), the two demo-breaking defects of PLAN-37 (§11), on PostgreSQL:
/// <list type="number">
/// <item>Leave approval claims the row with ExecuteUpdate; saving the tracked entity afterwards used the old xmin and
/// failed every time (DbUpdateConcurrencyException, HTTP 500). Now one approval succeeds, and a second approval racing it
/// (it read the request while it was still Pending) loses cleanly with "not pending" and no double debit. Advance
/// approval has no separate claim: it succeeds, and the racing loser gets the xmin conflict that
/// ConcurrencyConflictMiddleware answers with HTTP 409, without a second installment plan.</item>
/// <item>IDCard <c>IssuedCards/Create</c> bound the entity, whose non-nullable navigation MVC treats as required, so it
/// never succeeded. PLAN-77 (P-4) removed that page: a card is issued only from its approved request, through
/// <see cref="CardIssuanceService"/>, which these tests drive.</item>
/// </list>
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops038DemoDefectTests(PostgreSqlFixture fixture)
{
    private const string Skip = "Set RUN_TESTCONTAINERS=true and start Docker to run this test.";
    private static readonly Guid Approver = Guid.NewGuid();

    private static ContractsDbContext Contracts(string cs) =>
        new(new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(cs, n => n.MigrationsAssembly(typeof(ContractsDbContext).Assembly.GetName().Name))
            .Options);

    /// <summary>Holds a handler right after it read the request (still Pending) until the competing approval finished.</summary>
    private sealed class GatedRepository(IContractsRepository inner, Task gate) : IContractsRepository
    {
        public IQueryable<LeaveRequest> LeaveRequests => inner.LeaveRequests;
        public IQueryable<AdvanceRequest> AdvanceRequests => inner.AdvanceRequests;
        public IQueryable<AdministrativeDecision> AdministrativeDecisions => inner.AdministrativeDecisions;
        public IQueryable<CommencementRecord> CommencementRecords => inner.CommencementRecords;
        public IQueryable<ProbationRecord> ProbationRecords => inner.ProbationRecords;
        public IQueryable<SeparationRecord> SeparationRecords => inner.SeparationRecords;
        public IQueryable<ContractType> ContractTypes => inner.ContractTypes;
        public IQueryable<ContractTypeRegimeMap> ContractTypeRegimeMaps => inner.ContractTypeRegimeMaps;
        public IQueryable<Contract> Contracts => inner.Contracts;
        public IQueryable<ServiceTransaction> ServiceTransactions => inner.ServiceTransactions;
        public IQueryable<LeaveBalance> LeaveBalances => inner.LeaveBalances;
        public IQueryable<LeavePolicy> LeavePolicies => inner.LeavePolicies;
        public IQueryable<LeaveBalanceEntry> LeaveBalanceEntries => inner.LeaveBalanceEntries;
        public bool IsInTransaction => inner.IsInTransaction;
        public IQueryable<AdvanceInstallmentPlan> AdvanceInstallmentPlans => inner.AdvanceInstallmentPlans;
        public IQueryable<SeparationChecklist> SeparationChecklists => inner.SeparationChecklists;
        public IQueryable<HireChecklist> HireChecklists => inner.HireChecklists;

        public async Task<LeaveRequest?> GetLeaveRequestAsync(Guid id, CancellationToken ct)
        {
            var entity = await inner.GetLeaveRequestAsync(id, ct);
            await gate;
            return entity;
        }

        public async Task<AdvanceRequest?> GetAdvanceRequestAsync(Guid id, CancellationToken ct)
        {
            var entity = await inner.GetAdvanceRequestAsync(id, ct);
            await gate;
            return entity;
        }

        public Task<AdministrativeDecision?> GetAdministrativeDecisionAsync(Guid id, CancellationToken ct) => inner.GetAdministrativeDecisionAsync(id, ct);
        public Task<CommencementRecord?> GetCommencementRecordAsync(Guid id, CancellationToken ct) => inner.GetCommencementRecordAsync(id, ct);
        public Task<SeparationRecord?> GetSeparationRecordAsync(Guid id, CancellationToken ct) => inner.GetSeparationRecordAsync(id, ct);
        public Task<ServiceTransaction?> GetServiceTransactionAsync(Guid id, CancellationToken ct) => inner.GetServiceTransactionAsync(id, ct);
        public Task<Contract?> GetContractAsync(Guid id, CancellationToken ct) => inner.GetContractAsync(id, ct);
        public Task AddAsync<T>(T entity, CancellationToken ct) where T : class => inner.AddAsync(entity, ct);
        public void Remove<T>(T entity) where T : class => inner.Remove(entity);
        public Task<int> SaveChangesAsync(CancellationToken ct) => inner.SaveChangesAsync(ct);
        public Task<T> ExecuteAtomicAsync<T>(Func<CancellationToken, Task<T>> body, CancellationToken ct) => inner.ExecuteAtomicAsync(body, ct);
        public Task ReloadAsync<T>(T entity, CancellationToken ct) where T : class => inner.ReloadAsync(entity, ct);
    }

    /// <summary>Names the stale entities of a concurrency failure (types and states only, no values).</summary>
    private static async Task<T> Describe<T>(Func<Task<T>> run)
    {
        try
        {
            return await run();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new InvalidOperationException(
                "stale: " + string.Join(", ", ex.Entries.Select(e => $"{e.Metadata.ClrType.Name}/{e.State}")), ex);
        }
    }

    private async Task<(string Cs, Guid LeaveId, Guid AdvanceId, Guid BalanceId)> SeedAsync()
    {
        var cs = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("ops038_p6_"));
        await using var db = Contracts(cs);
        await db.Database.MigrateAsync();
        var employee = Guid.NewGuid();
        var start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);
        var leaveTx = new ServiceTransaction { EmployeeId = employee, TransactionType = ServiceTransactionType.LeaveAdvance };
        var advanceTx = new ServiceTransaction { EmployeeId = employee, TransactionType = ServiceTransactionType.LeaveAdvance };
        db.ServiceTransactions.AddRange(leaveTx, advanceTx);
        await db.SaveChangesAsync();

        var leave = new LeaveRequest
        {
            EmployeeId = employee,
            LeaveType = LeaveType.Annual,
            StartDate = start,
            EndDate = start.AddDays(2),
            DurationDays = 3,
            Status = ApprovalStatus.Pending,
            ServiceTransactionId = leaveTx.Id,
        };
        var advance = new AdvanceRequest
        {
            EmployeeId = employee,
            Amount = 1000m,
            Reason = "PLAN-38 P6",
            Status = ApprovalStatus.Pending,
            ServiceTransactionId = advanceTx.Id,
        };
        db.LeaveRequests.Add(leave);
        // PLAN-71: the balance through the ledger (an Opening line), as every balance is made.
        var balance = await LeaveBalanceLedger.CreateAsync(new ContractsRepository(db),
            new LeaveBalanceOpening(employee, LeaveType.Annual, start.Year, 30), LeaveBalanceEntryKind.Opening,
            new LeaveBalanceMovement(LeaveBalanceEntrySource.SingleCreate, "ops038-test"), CancellationToken.None);
        db.AdvanceRequests.Add(advance);
        await db.SaveChangesAsync();
        return (cs, leave.Id, advance.Id, balance.Id);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Leave_approval_succeeds_on_postgresql_and_a_racing_second_approval_loses_cleanly()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);
        var (cs, leaveId, _, balanceId) = await SeedAsync();

        await using var winnerDb = Contracts(cs);
        await using var loserDb = Contracts(cs);
        var gate = new TaskCompletionSource();
        var loser = new ApproveLeaveRequestHandler(new GatedRepository(new ContractsRepository(loserDb), gate.Task), Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
            .Handle(new ApproveLeaveRequestCommand(leaveId, Approver), CancellationToken.None);

        // The loser has read the request (Pending) and waits; the winner approves completely.
        var winner = await Describe(() => new ApproveLeaveRequestHandler(new ContractsRepository(winnerDb), Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
            .Handle(new ApproveLeaveRequestCommand(leaveId, Approver), CancellationToken.None));
        Assert.True(winner.Success, winner.Error);

        gate.SetResult();
        var lost = await loser; // no exception: the claim matched no Pending row
        Assert.False(lost.Success);
        Assert.Equal("الطلب ليس قيد الانتظار", lost.Error);

        await using var verify = Contracts(cs);
        var leave = await verify.LeaveRequests.AsNoTracking().SingleAsync(l => l.Id == leaveId);
        Assert.Equal(ApprovalStatus.Approved, leave.Status);
        Assert.Equal(Approver, leave.ApprovedBy);
        Assert.Equal(3, await verify.LeaveBalances.Where(b => b.Id == balanceId).Select(b => b.Used).SingleAsync());
        Assert.Equal(ServiceTransactionState.Completed,
            await verify.ServiceTransactions.Where(t => t.Id == leave.ServiceTransactionId).Select(t => t.State).SingleAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Leave_approval_refuses_a_request_edited_after_it_was_read_and_debits_nothing()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);
        var (cs, leaveId, _, balanceId) = await SeedAsync();

        await using var approverDb = Contracts(cs);
        var gate = new TaskCompletionSource();
        var approval = new ApproveLeaveRequestHandler(new GatedRepository(new ContractsRepository(approverDb), gate.Task), Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
            .Handle(new ApproveLeaveRequestCommand(leaveId, Approver), CancellationToken.None);

        // The approver validated a 3-day leave; an edit to 20 days commits before its claim (review finding F1).
        await using (var editorDb = Contracts(cs))
        {
            var edited = await editorDb.LeaveRequests.Where(l => l.Id == leaveId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(l => l.DurationDays, 20)
                    .SetProperty(l => l.EndDate, l => l.StartDate.AddDays(19)));
            Assert.Equal(1, edited);
        }

        gate.SetResult();
        var result = await approval;
        Assert.False(result.Success);
        Assert.Equal(ApproveLeaveRequestHandler.LeaveRequestChangedError, result.Error);

        await using var verify = Contracts(cs);
        var leave = await verify.LeaveRequests.AsNoTracking().SingleAsync(l => l.Id == leaveId);
        Assert.Equal(ApprovalStatus.Pending, leave.Status);
        Assert.Null(leave.ApprovedBy);
        Assert.Equal(20, leave.DurationDays);
        Assert.Equal(0, await verify.LeaveBalances.Where(b => b.Id == balanceId).Select(b => b.Used).SingleAsync());

        // Read again, the edited request is validated and approved as edited.
        await using var againDb = Contracts(cs);
        var again = await new ApproveLeaveRequestHandler(new ContractsRepository(againDb), Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
            .Handle(new ApproveLeaveRequestCommand(leaveId, Approver), CancellationToken.None);
        Assert.True(again.Success, again.Error);
        Assert.Equal(20, await verify.LeaveBalances.Where(b => b.Id == balanceId).Select(b => b.Used).SingleAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Leave_cancellation_after_approval_succeeds_on_postgresql()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);
        var (cs, leaveId, _, balanceId) = await SeedAsync();
        await using (var db = Contracts(cs))
        {
            var approved = await new ApproveLeaveRequestHandler(new ContractsRepository(db), Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
                .Handle(new ApproveLeaveRequestCommand(leaveId, Approver), CancellationToken.None);
            Assert.True(approved.Success, approved.Error);
        }

        await using (var db = Contracts(cs))
        {
            var cancelled = await new CancelLeaveRequestHandler(new ContractsRepository(db), Mock.Of<IEventPublisher>())
                .Handle(new CancelLeaveRequestCommand(leaveId, Approver), CancellationToken.None);
            Assert.True(cancelled.Success, cancelled.Error);
        }

        await using var verify = Contracts(cs);
        Assert.Equal(ApprovalStatus.Cancelled, await verify.LeaveRequests.Where(l => l.Id == leaveId).Select(l => l.Status).SingleAsync());
        Assert.Equal(0, await verify.LeaveBalances.Where(b => b.Id == balanceId).Select(b => b.Used).SingleAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Advance_approval_succeeds_on_postgresql_and_a_racing_second_approval_gets_the_conflict()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);
        var (cs, _, advanceId, _) = await SeedAsync();

        await using var winnerDb = Contracts(cs);
        await using var loserDb = Contracts(cs);
        var gate = new TaskCompletionSource();
        var loser = new ApproveAdvanceRequestHandler(new GatedRepository(new ContractsRepository(loserDb), gate.Task), Mock.Of<IEventPublisher>())
            .Handle(new ApproveAdvanceRequestCommand(advanceId, Approver), CancellationToken.None);

        var winner = await new ApproveAdvanceRequestHandler(new ContractsRepository(winnerDb), Mock.Of<IEventPublisher>())
            .Handle(new ApproveAdvanceRequestCommand(advanceId, Approver), CancellationToken.None);
        Assert.True(winner.Success, winner.Error);

        gate.SetResult();
        // The stale write is refused by the xmin token; ConcurrencyConflictMiddleware turns it into HTTP 409, not 500.
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => loser);

        await using var verify = Contracts(cs);
        Assert.Equal(ApprovalStatus.Approved, await verify.AdvanceRequests.Where(a => a.Id == advanceId).Select(a => a.Status).SingleAsync());
        Assert.Equal(1, await verify.AdvanceInstallmentPlans.CountAsync(p => p.AdvanceRequestId == advanceId));
    }

    // ------------------------------------------------------------------------------------------- IDCard

    private sealed class InServiceHolders : ICardHolderStatusCheck
    {
        public Task<CardHolderStanding> CheckAsync(Guid employeeId, Guid? tenantId, CancellationToken ct = default) =>
            Task.FromResult(CardHolderStanding.InService);
    }

    private static CardIssuanceService Issuance(IDCardDbContext db, FakeCodeGenerationClient codes) =>
        new(db, codes, new InServiceHolders(), new FakePolicyEnforceClient(), Mock.Of<IPublishEndpoint>(), TimeProvider.System,
            Options.Create(new CardIssuanceOptions()), NullLogger<CardIssuanceService>.Instance);

    private static async Task<CardRequest> ApprovedRequestAsync(IDCardDbContext db, Guid employee)
    {
        // PLAN-46: a card is issued only from a request approved in the engine.
        var request = new CardRequest
        {
            EmployeeId = employee,
            RequestDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = CardRequestStatus.Approved,
            WorkflowInstanceId = Guid.NewGuid(),
            SubmissionNo = 1
        };
        db.CardRequests.Add(request);
        await db.SaveChangesAsync();
        return request;
    }

    private async Task<(string Cs, Guid DesignId)> SeedCardsAsync()
    {
        var cs = await fixture.CreateDatabaseAsync(TestDatabaseNames.Unique("ops038_idcard_"));
        var options = new DbContextOptionsBuilder<IDCardDbContext>()
            .UseNpgsql(cs, n => n.MigrationsAssembly(typeof(IDCardDbContext).Assembly.GetName().Name)).Options;
        await using var db = new IDCardDbContext(options);
        await db.Database.MigrateAsync();
        var design = new CardDesign { Name = "PLAN-38 design" };
        db.CardDesigns.Add(design);
        await db.SaveChangesAsync();
        return (cs, design.Id);
    }

    private static IDCardDbContext Cards(string cs) =>
        new(new DbContextOptionsBuilder<IDCardDbContext>()
            .UseNpgsql(cs, n => n.MigrationsAssembly(typeof(IDCardDbContext).Assembly.GetName().Name)).Options);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Id_card_is_issued_from_its_approved_request_with_a_generated_serial_and_an_expiry()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);
        var (cs, designId) = await SeedCardsAsync();
        await using var db = Cards(cs);
        var employee = Guid.NewGuid();
        var request = await ApprovedRequestAsync(db, employee);

        var result = await Issuance(db, new FakeCodeGenerationClient()).IssueFromRequestAsync(request.Id, designId, Approver);

        Assert.True(result.Success, result.Error);
        await using var verify = Cards(cs);
        var card = await verify.IssuedCards.AsNoTracking().SingleAsync(c => c.EmployeeId == employee);
        Assert.Equal(designId, card.CardDesignId);
        Assert.Equal(CardStatus.Active, card.Status);
        Assert.StartsWith("TEST-", card.SerialNumber, StringComparison.Ordinal);
        Assert.NotNull(card.ExpiresAt);
        var processed = await verify.CardRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);
        Assert.Equal(CardRequestStatus.Processed, processed.Status);
        Assert.Equal(card.Id, processed.IssuedCardId);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Id_card_issue_refuses_no_design_an_unknown_design_and_no_approved_request_and_saves_nothing()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);
        var (cs, designId) = await SeedCardsAsync();
        await using var db = Cards(cs);
        var issuance = Issuance(db, new FakeCodeGenerationClient());
        var request = await ApprovedRequestAsync(db, Guid.NewGuid());

        Assert.Equal(CardIssuanceRules.NoDesignMessage, (await issuance.IssueFromRequestAsync(request.Id, null, Approver)).Error);
        Assert.Equal(CardIssuanceRules.UnknownDesignMessage, (await issuance.IssueFromRequestAsync(request.Id, Guid.NewGuid(), Approver)).Error);

        var draft = new CardRequest { EmployeeId = Guid.NewGuid(), RequestDate = DateOnly.FromDateTime(DateTime.UtcNow), Status = CardRequestStatus.Pending };
        db.CardRequests.Add(draft);
        await db.SaveChangesAsync();
        Assert.Equal(CardIssuanceRules.NotApprovedMessage, (await issuance.IssueFromRequestAsync(draft.Id, designId, Approver)).Error);
        Assert.True((await issuance.IssueFromRequestAsync(Guid.NewGuid(), designId, Approver)).RequestMissing);

        await using var verify = Cards(cs);
        Assert.Equal(0, await verify.IssuedCards.CountAsync());
    }
}
