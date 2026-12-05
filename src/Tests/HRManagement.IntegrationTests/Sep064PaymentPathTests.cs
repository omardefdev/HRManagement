using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.BankAccounts;
using Payroll.Application.Features.EndOfService;
using Payroll.Application.Features.PartialDisbursement;
using Payroll.Application.Features.PayrollRuns;
using Payroll.Application.Features.PayrollRuns.Lifecycle;
using Payroll.Application.Services;
using Payroll.Domain.Constants;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Services;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-64 (§4, P-8): a final settlement is paid on PLAN-58's single path. Its payment request makes a batch with no run and one order for
/// its net, to the verified account; the batch leaves only through <c>process</c> (the settlement's separation of duties, the employee's
/// own fraud check and the gate, the bank file's row with the settlement's date as its period), is acknowledged, and is settled by two
/// people — only then is the settlement «مدفوعة». A rejection by two people takes it back to «معتمدة» and a new request makes the next
/// batch. A partial funding of a settlement's batch is refused; a held settlement's batch does not leave.
/// </summary>
[Collection("IntegrationSerial")]
public sealed class Sep064PaymentPathTests
{
    private static Task<bool> Holds(PayrollDualControlKind _) => Task.FromResult(true);

    private static PayrollDualControlService Service(Pay056RunScope scope) => scope.Services.GetRequiredService<PayrollDualControlService>();

    private static async Task<(Guid Employee, Guid Settlement, EmployeeBankAccount Account)> ApprovedAsync(Pay056RunScope scope, decimal net = 1_250_000m)
    {
        var employee = Guid.NewGuid();
        var account = Pay055TestAccounts.Active(employee);
        var settlement = new EndOfServiceSettlement
        {
            EmployeeId = employee,
            SeparationRecordId = Guid.NewGuid(),
            Status = EosStatus.Approved,
            ApprovedBy = Pay056RunScope.Approver,
            RecalculatedBy = Pay056RunScope.Processor,
            NetSettlement = net,
            NetPayable = net,
            ClearanceStatus = SeparationClearanceState.Closed,
            InputsJson = "{}",
            InputsHash = new string('b', 64),
            EffectiveDate = new DateOnly(2026, 9, 20),
        };
        scope.Db.AddRange(account, settlement);
        await scope.Db.SaveChangesAsync();
        return (employee, settlement.Id, account);
    }

    private static async Task<Guid> RequestedAsync(Pay056RunScope scope, Guid settlement)
    {
        var (success, batchId, error) = await scope.Mediator.Send(new RequestEosPaymentCommand(settlement, Pay056RunScope.Poster));
        Assert.True(success, error);
        return batchId!.Value;
    }

    private static async Task<EndOfServiceSettlement> SettlementAsync(Pay056RunScope scope, Guid id)
    {
        scope.Db.ChangeTracker.Clear();
        return await scope.Db.EndOfServiceSettlements.AsNoTracking().SingleAsync(e => e.Id == id);
    }

    [Fact]
    public async Task A_settlement_s_batch_is_sent_acknowledged_and_settled_by_two_people_and_only_then_paid()
    {
        await using var scope = await Pay056RunScope.CreateAsync();
        var (employee, settlementId, account) = await ApprovedAsync(scope);
        var batchId = await RequestedAsync(scope, settlementId);
        Assert.Equal(EosStatus.PaymentRequested, (await SettlementAsync(scope, settlementId)).Status);

        // The settlement's separation of duties: its approver, and whoever recalculated it, never send it.
        Assert.Equal(PaymentBatchMessages.ExecutorIsSettlementApprover,
            (await scope.Mediator.Send(new ProcessPaymentBatchCommand(batchId, Pay056RunScope.Approver))).Error);
        Assert.Equal(PaymentBatchMessages.ExecutorIsSettlementMaker,
            (await scope.Mediator.Send(new ProcessPaymentBatchCommand(batchId, Pay056RunScope.Processor))).Error);
        // No partial funding of a settlement's batch.
        Assert.Equal(FundingDecisionMessages.NotForAFinalSettlement,
            (await scope.Mediator.Send(new CreateFundingDecisionCommand(batchId, null, 0.5m, null, Pay056RunScope.Approver))).Error);

        var sent = await scope.Mediator.Send(new ProcessPaymentBatchCommand(batchId, Pay056RunScope.Poster));
        Assert.True(sent.Success, sent.Error);
        scope.Db.ChangeTracker.Clear();
        var order = await scope.Db.PaymentOrders.AsNoTracking().SingleAsync(o => o.PaymentBatchId == batchId);
        Assert.Equal((PaymentOrderStatus.Submitted, 1_250_000m, account.AccountNumber, (Guid?)settlementId), (order.Status, order.Amount, order.BeneficiaryIban, order.EndOfServiceSettlementId));
        var file = await scope.Db.PaymentBatchFiles.AsNoTracking().SingleAsync(f => f.PaymentBatchId == batchId);
        var rows = Encoding.UTF8.GetString(file.Content).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, rows.Length);
        var cells = rows[1].Split(',');
        Assert.Equal(("", "2026-09-20", "2026-09-20", employee.ToString(), "1250000.00"), (cells[0], cells[1], cells[2], cells[4], cells[^1]));
        Assert.Equal((1, 1_250_000m), (file.ControlCount, file.ControlTotal));
        Assert.Equal(EosStatus.PaymentRequested, (await SettlementAsync(scope, settlementId)).Status);

        Assert.True((await scope.Mediator.Send(new AckPaymentBatchCommand(batchId, "ACK-64"))).Success);
        Assert.Equal(EosStatus.PaymentRequested, (await SettlementAsync(scope, settlementId)).Status);

        var service = Service(scope);
        var asked = await service.RequestAsync(PayrollDualControlKind.BatchSettle, batchId,
            new PayrollDualControlPayload("تسوية", Amount: 1_250_000m, Reference: "STMT-64"), Pay056RunScope.Poster, default);
        Assert.True(asked.Success, asked.Error);
        Assert.Equal(EosStatus.PaymentRequested, (await SettlementAsync(scope, settlementId)).Status);
        Assert.True((await service.DecideAsync(asked.Id!.Value, true, "طابق الكشف", Pay056RunScope.OtherApprover, Holds, default)).Success);

        var paid = await SettlementAsync(scope, settlementId);
        Assert.Equal(EosStatus.Paid, paid.Status);
        Assert.NotNull(paid.PaidAt);
        Assert.Equal(PaymentBatchStatus.Settled, (await scope.Db.PaymentBatches.AsNoTracking().SingleAsync(b => b.Id == batchId)).Status);
    }

    [Fact]
    public async Task A_rejection_by_two_people_takes_the_settlement_back_and_a_new_request_makes_the_next_batch()
    {
        await using var scope = await Pay056RunScope.CreateAsync();
        var (_, settlementId, _) = await ApprovedAsync(scope);
        var first = await RequestedAsync(scope, settlementId);
        Assert.True((await scope.Mediator.Send(new ProcessPaymentBatchCommand(first, Pay056RunScope.Poster))).Success);

        var service = Service(scope);
        var rejection = await service.RequestAsync(PayrollDualControlKind.BatchReject, first, new PayrollDualControlPayload("رقم حساب مغلق"), Pay056RunScope.Poster, default);
        Assert.True(rejection.Success, rejection.Error);
        Assert.True((await service.DecideAsync(rejection.Id!.Value, true, null, Pay056RunScope.OtherApprover, Holds, default)).Success);

        var back = await SettlementAsync(scope, settlementId);
        Assert.Equal((EosStatus.Approved, (Guid?)null), (back.Status, back.PaymentBatchId));
        Assert.Contains("رقم حساب مغلق", back.PaymentReturnReason);

        var second = await RequestedAsync(scope, settlementId);
        Assert.NotEqual(first, second);
        scope.Db.ChangeTracker.Clear();
        var references = await scope.Db.PaymentBatches.AsNoTracking().Where(b => b.EndOfServiceSettlementId == settlementId)
            .OrderBy(b => b.CreatedAt).Select(b => b.BankTransferReference).ToListAsync();
        Assert.Equal([$"EOS-{settlementId:N}-1", $"EOS-{settlementId:N}-2"], references);
    }

    [Fact]
    public async Task A_held_settlement_s_batch_never_leaves_and_an_employee_s_critical_alert_holds_its_order()
    {
        await using var scope = await Pay056RunScope.CreateAsync();
        var (employee, settlementId, _) = await ApprovedAsync(scope);
        var batchId = await RequestedAsync(scope, settlementId);

        // The clearance reopened after the request: the settlement is held, and the batch does not leave.
        var settlement = await scope.Db.EndOfServiceSettlements.SingleAsync(e => e.Id == settlementId);
        settlement.ClearanceStatus = SeparationClearanceState.Open;
        Payroll.Domain.Services.EndOfService.EosSettlementRules.ApplyHolds(settlement);
        await scope.Db.SaveChangesAsync();
        Assert.Equal(Payroll.Domain.Services.EndOfService.EosSettlementRules.ClearanceHold,
            (await scope.Mediator.Send(new ProcessPaymentBatchCommand(batchId, Pay056RunScope.Poster))).Error);

        scope.Db.ChangeTracker.Clear();
        settlement = await scope.Db.EndOfServiceSettlements.SingleAsync(e => e.Id == settlementId);
        settlement.ClearanceStatus = SeparationClearanceState.Closed;
        Payroll.Domain.Services.EndOfService.EosSettlementRules.ApplyHolds(settlement);
        Assert.Equal(EosStatus.PaymentRequested, settlement.Status);
        scope.Db.FraudAlerts.Add(new FraudAlert
        {
            EmployeeId = employee,
            RuleId = FraudRuleIds.MissingSourceRecord,
            Severity = FraudAlertSeverity.Critical,
            Status = FraudAlertStatus.Open
        });
        await scope.Db.SaveChangesAsync();
        Assert.Equal(PaymentBatchMessages.NothingToSend, (await scope.Mediator.Send(new ProcessPaymentBatchCommand(batchId, Pay056RunScope.Poster))).Error);
        scope.Db.ChangeTracker.Clear();
        Assert.Equal(PaymentBatchStatus.Pending, (await scope.Db.PaymentBatches.AsNoTracking().SingleAsync(b => b.Id == batchId)).Status);
    }

    [Fact]
    public async Task The_sum_rule_holds_for_a_settlement_s_batch_and_breaks_when_its_order_differs()
    {
        await using var scope = await Pay056RunScope.CreateAsync();
        var (_, settlementId, _) = await ApprovedAsync(scope);
        var batchId = await RequestedAsync(scope, settlementId);
        var repository = scope.Services.GetRequiredService<Payroll.Application.Abstractions.IPayrollRepository>();
        var batch = await scope.Db.PaymentBatches.AsNoTracking().SingleAsync(b => b.Id == batchId);
        Assert.Null(await PaymentBatchLedger.CheckAsync(repository, batch, default));

        var order = await scope.Db.PaymentOrders.SingleAsync(o => o.PaymentBatchId == batchId);
        order.Amount -= 1m;
        await scope.Db.SaveChangesAsync();
        Assert.Equal(PaymentBatchLedger.Broken, await PaymentBatchLedger.CheckAsync(repository, batch, default));
    }

    [Fact]
    public async Task A_run_s_batch_beside_a_settlement_s_is_unchanged()
    {
        await using var scope = await Pay056RunScope.CreateAsync();
        var employee = await scope.EmployeeAsync();
        scope.Db.Add(Pay055TestAccounts.Active(employee));
        await scope.Db.SaveChangesAsync();
        var (_, settlementId, _) = await ApprovedAsync(scope);
        var settlementBatch = await RequestedAsync(scope, settlementId);

        var runId = await scope.PostedRunAsync();
        scope.Db.ChangeTracker.Clear();
        var batch = await scope.Db.PaymentBatches.AsNoTracking().SingleAsync(b => b.PayrollRunId == runId);
        Assert.NotEqual(settlementBatch, batch.Id);
        Assert.Equal((PaymentBatchSource.PayrollRunPosted, (Guid?)null, false), (batch.Source, batch.EndOfServiceSettlementId, batch.IsFinalSettlement));
        var orders = await scope.Db.PaymentOrders.AsNoTracking().Where(o => o.PaymentBatchId == batch.Id).ToListAsync();
        Assert.NotEmpty(orders);
        Assert.All(orders, o => Assert.Equal(((Guid?)runId, true, (Guid?)null), (o.PayrollRunId, o.SalaryLineId is not null, o.EndOfServiceSettlementId)));

        Assert.True((await scope.Mediator.Send(new ProcessPaymentBatchCommand(batch.Id, Pay056RunScope.Poster))).Success);
        scope.Db.ChangeTracker.Clear();
        var file = await scope.Db.PaymentBatchFiles.AsNoTracking().SingleAsync(f => f.PaymentBatchId == batch.Id);
        var row = Encoding.UTF8.GetString(file.Content).Split('\n', StringSplitOptions.RemoveEmptyEntries)[1].Split(',');
        var run = await scope.RunAsync(runId);
        Assert.Equal((runId.ToString(), run.PeriodStart.ToString("yyyy-MM-dd"), run.PeriodEnd.ToString("yyyy-MM-dd")), (row[0], row[1], row[2]));
    }

    [Fact]
    public async Task A_requested_settlement_s_order_follows_a_newly_verified_account_when_the_pinned_one_is_retired()
    {
        // The review's case: the payment was requested to account A; A is retired and B verified before the batch leaves. The pending
        // batch's draft order takes B (on the order and the settlement), so the batch is never stuck holding an order no one can repin.
        await using var scope = await Pay056RunScope.CreateAsync();
        var (employee, settlementId, first) = await ApprovedAsync(scope);
        var batchId = await RequestedAsync(scope, settlementId);
        var pinned = await scope.Db.EmployeeBankAccounts.SingleAsync(a => a.Id == first.Id);
        pinned.Status = BankAccountStatus.Retired;
        var second = Pay055TestAccounts.Active(employee, variant: 2);
        scope.Db.EmployeeBankAccounts.Add(second);
        await scope.Db.SaveChangesAsync();

        var repository = scope.Services.GetRequiredService<IPayrollRepository>();
        Assert.Equal(1, await HeldOrderRepinning.RepinAsync(repository, second, Pay056RunScope.Approver, DateTime.UtcNow, default));
        await repository.SaveChangesAsync(default);

        var sent = await scope.Mediator.Send(new ProcessPaymentBatchCommand(batchId, Pay056RunScope.Poster));
        Assert.True(sent.Success, sent.Error);
        scope.Db.ChangeTracker.Clear();
        var order = await scope.Db.PaymentOrders.AsNoTracking().SingleAsync(o => o.PaymentBatchId == batchId);
        Assert.Equal((PaymentOrderStatus.Submitted, second.AccountNumber), (order.Status, order.BeneficiaryIban));
        Assert.Equal(second.Id, (await SettlementAsync(scope, settlementId)).BankAccountId);
    }

    [Fact]
    public async Task An_older_batch_of_the_settlement_never_sends_while_a_newer_request_is_live()
    {
        await using var scope = await Pay056RunScope.CreateAsync();
        var (_, settlementId, _) = await ApprovedAsync(scope);
        var first = await RequestedAsync(scope, settlementId);
        // The settlement now names another batch (a newer request): the first one is refused at its sending and its order stays a draft.
        var settlement = await scope.Db.EndOfServiceSettlements.SingleAsync(e => e.Id == settlementId);
        settlement.PaymentBatchId = Guid.NewGuid();
        await scope.Db.SaveChangesAsync();
        Assert.Equal(PaymentBatchMessages.SettlementNotRequested, (await scope.Mediator.Send(new ProcessPaymentBatchCommand(first, Pay056RunScope.Poster))).Error);
        scope.Db.ChangeTracker.Clear();
        Assert.Equal(PaymentOrderStatus.Draft, (await scope.Db.PaymentOrders.AsNoTracking().SingleAsync(o => o.PaymentBatchId == first)).Status);
    }
}
