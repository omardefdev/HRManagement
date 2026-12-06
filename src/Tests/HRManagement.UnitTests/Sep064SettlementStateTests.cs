using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.EndOfService;
using Payroll.Application.Features.PayrollRuns;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services.EndOfService;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-64 (§3, §4): the settlement's state machine and its separation of duties. <c>Draft → Approved → PaymentRequested → Paid</c>; a hold
/// (the clearance not closed, an estate) keeps the stage it holds and an approval acts on it; the approver is never whoever created,
/// calculated or recalculated it; the requester of its payment is never its approver; a legacy settlement, a cancelled separation's, an
/// estate's or a held one moves nowhere; «مدفوعة» comes only from the confirmed settlement of its batch, and a rejected batch takes it
/// back to «معتمدة» with the batch's reason.
/// </summary>
public sealed class Sep064SettlementStateTests
{
    private static readonly Guid Employee = Guid.Parse("64000000-0000-4000-8005-000000000001");
    private static readonly Guid Approver = Guid.Parse("64000000-0000-4000-8005-0000000000a1");
    private static readonly Guid Poster = Guid.Parse("64000000-0000-4000-8005-0000000000b1");
    private static readonly Guid Processor = Guid.Parse("64000000-0000-4000-8005-0000000000c1");

    private static PayrollDbContext Db(string name) =>
        new(new DbContextOptionsBuilder<PayrollDbContext>().UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options);

    private static EndOfServiceSettlement Settlement(EosStatus status = EosStatus.Draft, string clearance = SeparationClearanceState.Closed,
        EosPayeeKind payee = EosPayeeKind.Employee, decimal payable = 900_000m) => new()
        {
            EmployeeId = Employee,
            SeparationRecordId = Guid.NewGuid(),
            Status = status,
            ClearanceStatus = clearance,
            PayeeKind = payee,
            NetSettlement = payable,
            NetPayable = payable,
            InputsJson = "{}",
            InputsHash = new string('a', 64),
            EffectiveDate = new DateOnly(2026, 9, 20),
        };

    private static async Task<(string Name, Guid Id)> SeedAsync(EndOfServiceSettlement settlement, bool withAccount = true)
    {
        var name = Guid.NewGuid().ToString();
        await using var db = Db(name);
        db.EndOfServiceSettlements.Add(settlement);
        if (withAccount)
        {
            db.EmployeeBankAccounts.Add(new EmployeeBankAccount
            {
                EmployeeId = Employee,
                AccountKind = BankAccountKind.Iban,
                AccountNumber = "SY00TEST",
                Status = BankAccountStatus.Active,
                VerifiedAt = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        }

        await db.SaveChangesAsync();
        return (name, settlement.Id);
    }

    private static async Task<(bool Success, string? Error)> ApproveAsync(string name, Guid id, Guid by)
    {
        await using var db = Db(name);
        return await new ApproveEosSettlementHandler(new PayrollRepository(db)).Handle(new ApproveEosSettlementCommand(id, by), CancellationToken.None);
    }

    private static async Task<(bool Success, Guid? BatchId, string? Error)> RequestAsync(string name, Guid id, Guid by)
    {
        await using var db = Db(name);
        var repository = new PayrollRepository(db);
        return await new RequestEosPaymentHandler(repository, new PaymentBatchIssuer(repository)).Handle(new RequestEosPaymentCommand(id, by), CancellationToken.None);
    }

    private static async Task<EndOfServiceSettlement> ReadAsync(string name, Guid id)
    {
        await using var db = Db(name);
        return await db.EndOfServiceSettlements.AsNoTracking().SingleAsync(e => e.Id == id);
    }

    [Theory]
    [InlineData(SeparationClearanceState.NotStarted)]
    [InlineData(SeparationClearanceState.Open)]
    [InlineData("anything else")]
    public void A_clearance_not_closed_holds_the_settlement_and_keeps_its_stage(string clearance)
    {
        var settlement = Settlement(EosStatus.Draft, clearance);
        EosSettlementRules.ApplyHolds(settlement);
        Assert.Equal((EosStatus.OnHold, (EosStatus?)EosStatus.Draft, EosSettlementRules.ClearanceHold),
            (settlement.Status, settlement.StatusBeforeHold, settlement.HoldReason));

        settlement.ClearanceStatus = SeparationClearanceState.Closed;
        EosSettlementRules.ApplyHolds(settlement);
        Assert.Equal((EosStatus.Draft, (EosStatus?)null, (string?)null), (settlement.Status, settlement.StatusBeforeHold, settlement.HoldReason));
    }

    [Fact]
    public void An_estate_stays_held_when_the_clearance_closes_and_paid_cancelled_or_legacy_are_never_touched()
    {
        var estate = Settlement(EosStatus.Draft, SeparationClearanceState.Open, EosPayeeKind.Estate);
        EosSettlementRules.ApplyHolds(estate);
        Assert.Contains(EosSettlementRules.EstateHold, estate.HoldReason);
        Assert.Contains(EosSettlementRules.ClearanceHold, estate.HoldReason);
        estate.ClearanceStatus = SeparationClearanceState.Closed;
        EosSettlementRules.ApplyHolds(estate);
        Assert.Equal((EosStatus.OnHold, EosSettlementRules.EstateHold), (estate.Status, estate.HoldReason));

        foreach (var untouched in new[] { Settlement(EosStatus.Paid, "Open"), Settlement(EosStatus.Cancelled, "Open"), Settlement(EosStatus.Draft, "Open") })
        {
            if (untouched.Status == EosStatus.Draft)
                untouched.IsLegacy = true;
            var before = untouched.Status;
            EosSettlementRules.ApplyHolds(untouched);
            Assert.Equal(before, untouched.Status);
        }
    }

    [Fact]
    public async Task A_held_draft_is_approved_held_and_the_maker_never_approves()
    {
        var settlement = Settlement(EosStatus.OnHold);
        settlement.StatusBeforeHold = EosStatus.Draft;
        settlement.HoldReason = EosSettlementRules.ClearanceHold;
        settlement.RecalculatedBy = Processor;
        var (name, id) = await SeedAsync(settlement);

        Assert.Equal(EosSettlementMessages.ApproverIsMaker, (await ApproveAsync(name, id, Processor)).Error);
        Assert.True((await ApproveAsync(name, id, Approver)).Success);
        var approved = await ReadAsync(name, id);
        Assert.Equal((EosStatus.OnHold, (EosStatus?)EosStatus.Approved, (Guid?)Approver), (approved.Status, approved.StatusBeforeHold, approved.ApprovedBy));
        Assert.Equal(EosSettlementMessages.ApproveDraftOnly, (await ApproveAsync(name, id, Guid.NewGuid())).Error);
    }

    [Theory]
    [InlineData("creator")]
    [InlineData("calculator")]
    public async Task Whoever_created_or_calculated_it_never_approves(string who)
    {
        var settlement = Settlement();
        if (who == "creator") settlement.CreatedBy = Processor; else settlement.CalculatedBy = Processor;
        var (name, id) = await SeedAsync(settlement);
        Assert.Equal(EosSettlementMessages.ApproverIsMaker, (await ApproveAsync(name, id, Processor)).Error);
    }

    [Fact]
    public async Task A_legacy_or_a_cancelled_separation_s_settlement_is_never_approved_recalculated_or_requested()
    {
        var legacy = Settlement(EosStatus.Approved);
        legacy.IsLegacy = true;
        legacy.InputsJson = null;
        var (legacyName, legacyId) = await SeedAsync(legacy);
        Assert.Equal(EosSettlementRules.LegacyRefusal, (await ApproveAsync(legacyName, legacyId, Approver)).Error);
        Assert.Equal(EosSettlementRules.LegacyRefusal, (await RequestAsync(legacyName, legacyId, Poster)).Error);
        await using (var db = Db(legacyName))
        {
            var refused = await new RecalculateEndOfServiceHandler(new PayrollRepository(db), new HRManagement.ServiceDefaults.Integration.UnavailableHrCoreServiceRecordClient(),
                    new PayrollCalendar(TimeProvider.System))
                .Handle(new RecalculateEndOfServiceCommand(legacyId, "سبب طويل بما يكفي لإعادة الحساب", Processor), CancellationToken.None);
            Assert.Equal(EosSettlementRules.LegacyRefusal, refused.Error);
        }

        var (cancelledName, cancelledId) = await SeedAsync(Settlement(EosStatus.Cancelled));
        Assert.Equal(EosSettlementMessages.CancelledSeparation, (await ApproveAsync(cancelledName, cancelledId, Approver)).Error);
    }

    [Fact]
    public async Task A_recalculation_needs_a_reason_of_twenty_characters_and_a_draft()
    {
        var (name, id) = await SeedAsync(Settlement(EosStatus.Approved));
        await using var db = Db(name);
        var handler = new RecalculateEndOfServiceHandler(new PayrollRepository(db), new HRManagement.ServiceDefaults.Integration.UnavailableHrCoreServiceRecordClient(),
            new PayrollCalendar(TimeProvider.System));
        Assert.Equal(EosSettlementMessages.ReasonTooShort, (await handler.Handle(new RecalculateEndOfServiceCommand(id, "قصير", Processor), CancellationToken.None)).Error);
        Assert.Equal(EosSettlementMessages.RecalculateDraftOnly,
            (await handler.Handle(new RecalculateEndOfServiceCommand(id, "سبب طويل بما يكفي لإعادة الحساب", Processor), CancellationToken.None)).Error);
    }

    [Fact]
    public async Task The_payment_request_refuses_the_approver_a_held_an_estate_a_debt_and_no_account()
    {
        var approved = Settlement(EosStatus.Approved);
        approved.ApprovedBy = Approver;
        var (name, id) = await SeedAsync(approved);
        Assert.Equal(EosSettlementMessages.RequesterIsApprover, (await RequestAsync(name, id, Approver)).Error);

        var held = Settlement(EosStatus.OnHold, SeparationClearanceState.Open);
        held.StatusBeforeHold = EosStatus.Approved;
        held.HoldReason = EosSettlementRules.ClearanceHold;
        held.ApprovedBy = Approver;
        var (heldName, heldId) = await SeedAsync(held);
        Assert.Equal(EosSettlementRules.ClearanceHold, (await RequestAsync(heldName, heldId, Poster)).Error);

        var estate = Settlement(EosStatus.Approved, payee: EosPayeeKind.Estate);
        var (estateName, estateId) = await SeedAsync(estate);
        Assert.Equal(EosSettlementMessages.EstateNoPayment, (await RequestAsync(estateName, estateId, Poster)).Error);

        var debt = Settlement(EosStatus.Approved, payable: 0m);
        var (debtName, debtId) = await SeedAsync(debt);
        Assert.Equal(EosSettlementMessages.NothingPayable, (await RequestAsync(debtName, debtId, Poster)).Error);

        var (noAccountName, noAccountId) = await SeedAsync(Settlement(EosStatus.Approved), withAccount: false);
        Assert.Equal(EosSettlementMessages.NoVerifiedAccount, (await RequestAsync(noAccountName, noAccountId, Poster)).Error);

        var (draftName, draftId) = await SeedAsync(Settlement(EosStatus.Draft));
        Assert.Equal(EosSettlementMessages.RequestApprovedOnly, (await RequestAsync(draftName, draftId, Poster)).Error);

        await using var db = Db(name);
        Assert.Empty(db.PaymentBatches);
    }

    [Fact]
    public async Task The_request_makes_a_run_less_batch_of_one_order_and_only_its_confirmed_settlement_pays()
    {
        var approved = Settlement(EosStatus.Approved);
        approved.ApprovedBy = Approver;
        var (name, id) = await SeedAsync(approved);

        var (success, batchId, error) = await RequestAsync(name, id, Poster);
        Assert.True(success, error);
        await using (var db = Db(name))
        {
            var batch = await db.PaymentBatches.SingleAsync(b => b.Id == batchId);
            Assert.Equal((PaymentBatchSource.FinalSettlement, (Guid?)null, (Guid?)id, 900_000m, PaymentBatchStatus.Pending),
                (batch.Source, batch.PayrollRunId, batch.EndOfServiceSettlementId, batch.TotalAmount, batch.Status));
            var order = await db.PaymentOrders.SingleAsync(o => o.PaymentBatchId == batchId);
            Assert.Equal(((Guid?)null, (Guid?)null, (Guid?)id, 900_000m, "SY00TEST", PaymentOrderStatus.Draft),
                (order.PayrollRunId, order.SalaryLineId, order.EndOfServiceSettlementId, order.Amount, order.BeneficiaryIban, order.Status));
            var requested = await db.EndOfServiceSettlements.SingleAsync(e => e.Id == id);
            Assert.Equal((EosStatus.PaymentRequested, (Guid?)Poster, batchId), (requested.Status, requested.PaymentRequestedBy, requested.PaymentBatchId));
            Assert.Null(await PaymentBatchLedger.CheckAsync(new PayrollRepository(db), batch, CancellationToken.None));

            // Sent and acknowledged (the coordinator's acts), then the confirmed settlement: «مدفوعة».
            batch.Status = PaymentBatchStatus.Acked;
            order.Status = PaymentOrderStatus.Acknowledged;
            await db.SaveChangesAsync();
        }

        await using (var db = Db(name))
        {
            var repository = new PayrollRepository(db);
            var settled = await new SettlePaymentBatchHandler(repository, new Payroll.Infrastructure.Services.PaymentOrderCoordinator(db), new NoReconciliation())
                .Handle(new SettlePaymentBatchCommand(batchId!.Value, "BANK-REF-1", 900_000m), CancellationToken.None);
            Assert.True(settled.Success, settled.Error);
        }

        var paid = await ReadAsync(name, id);
        Assert.Equal(EosStatus.Paid, paid.Status);
        Assert.NotNull(paid.PaidAt);
    }

    [Fact]
    public async Task A_rejected_batch_takes_the_settlement_back_to_approved_with_its_reason()
    {
        var approved = Settlement(EosStatus.Approved);
        approved.ApprovedBy = Approver;
        var (name, id) = await SeedAsync(approved);
        var (_, batchId, _) = await RequestAsync(name, id, Poster);
        await using (var db = Db(name))
        {
            (await db.PaymentBatches.SingleAsync(b => b.Id == batchId)).Status = PaymentBatchStatus.Submitted;
            (await db.PaymentOrders.SingleAsync(o => o.PaymentBatchId == batchId)).Status = PaymentOrderStatus.Submitted;
            await db.SaveChangesAsync();
        }

        await using (var db = Db(name))
        {
            var rejected = await new RejectPaymentBatchHandler(new PayrollRepository(db), new Payroll.Infrastructure.Services.PaymentOrderCoordinator(db))
                .Handle(new RejectPaymentBatchCommand(batchId!.Value, "رفض المصرف الحساب"), CancellationToken.None);
            Assert.True(rejected.Success, rejected.Error);
        }

        var back = await ReadAsync(name, id);
        Assert.Equal((EosStatus.Approved, (Guid?)null), (back.Status, back.PaymentBatchId));
        Assert.Contains("رفض المصرف الحساب", back.PaymentReturnReason);
    }

    private sealed class NoReconciliation : Payroll.Application.Abstractions.IBankReconciliationCoordinator
    {
        public Task<int> ReconcileBatchAsync(Guid paymentBatchId, CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}
