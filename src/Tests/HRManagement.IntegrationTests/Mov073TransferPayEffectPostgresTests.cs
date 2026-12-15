using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-73 (P-3 0.3, P-11) on PostgreSQL with Payroll's real consumers (<see cref="Mov073PayrollHost"/>). A transfer whose grade
/// difference is 50,000 goes through the saga's party step and then the final event. Before this plan both applied it: the base rose
/// by 100,000 and one-off payments of 100,000 were made, and a compensation undid nothing. These tests were written first, red on
/// that code for that reason, and stay as the regression with the right numbers: one version through the applier, no adjustment.
/// </summary>
[Collection("PgRabbit")]
public sealed partial class Mov073TransferPayEffectPostgresTests(PgRabbitFixture fixture)
{
    private static object PartyCommand(Guid request, Guid employee, bool compensate = false) => new
    {
        TransferRequestId = request,
        EmployeeId = employee,
        FromOrgUnitId = Mov073PayrollHost.UnitA,
        ToOrgUnitId = Mov073PayrollHost.UnitB,
        Party = ProcessParties.Payroll,
        ExecutedAt = DateTime.UtcNow,
        // What the executor typed before this plan: the difference of the two grades.
        SalaryChange = 50_000m,
        AllowanceChange = 0m,
        PayrollRegimeCode = "law50",
        CorrelationId = request.ToString("D"),
        TenantId = Mov073PayrollHost.Agency,
        Compensate = compensate,
        EffectiveDate = Mov073PayrollHost.FirstOfThisMonth,
        TargetPayGradeCode = "G-UP",
        // P-9: what the approver approved, for Payroll's comparison (never an instruction to pay).
        ApprovedPayGradeCode = "G-UP",
        ApprovedBaseSalary = 450_000m,
        ApprovedPayStartsFrom = Mov073PayrollHost.FirstOfThisMonth,
    };

    private static object FinalEvent(Guid request, Guid employee) => new
    {
        TransferRequestId = request,
        EmployeeId = employee,
        FromOrgUnitId = Mov073PayrollHost.UnitA,
        ToOrgUnitId = Mov073PayrollHost.UnitB,
        ExecutedAt = DateTime.UtcNow,
        SalaryChange = 50_000m,
        AllowanceChange = 0m,
        PayrollRegimeCode = "law50",
        SourceSystem = "TransferSaga",
        TenantId = Mov073PayrollHost.Agency,
        EffectiveDate = Mov073PayrollHost.FirstOfThisMonth,
        TargetPayGradeCode = "G-UP",
    };

    private static async Task PartyStepAsync(Mov073PayrollHost host, Guid request, Guid employee, int acks, bool compensate = false)
    {
        await host.PublishAsync<IExecuteTransferParty>(PartyCommand(request, employee, compensate));
        await host.WaitAcksAsync(request, acks);
    }

    private static async Task FinalEventAsync(Mov073PayrollHost host, Guid request, Guid employee)
    {
        var id = Guid.NewGuid();
        await host.PublishAsync<ITransferExecuted>(FinalEvent(request, employee), id);
        await host.WaitConsumedAsync(id);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_transfer_through_the_party_step_and_the_final_event_raises_the_base_once_and_pays_nothing_once_off()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var request = Guid.NewGuid();

        await PartyStepAsync(host, request, employee, acks: 1);
        await FinalEventAsync(host, request, employee);

        // Before this plan: (500000, 1, 1, 4, 100000) — the base raised twice in place, two payments of 50,000 and two zero lines.
        var pay = await host.PayAsync(employee);
        Assert.Equal((450_000m, 1L, 2L, 1L, 0L, 0m), (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments, pay.AdjustmentSum));
        Assert.Equal(Mov073PayrollHost.UnitB, await host.ScalarAsync<Guid>(
            $"""SELECT "OrgUnitId" FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}' AND "IsActive" """));
        Assert.StartsWith("completed:payroll:transfer:", Mov073PayrollHost.Acks.For(request).Single(), StringComparison.Ordinal);

        // A resume sends the party command again under a new message id, and the final event may come again: nothing more.
        await PartyStepAsync(host, request, employee, acks: 2);
        await FinalEventAsync(host, request, employee);
        Assert.Equal(pay, await host.PayAsync(employee));
        Assert.Equal(Mov073PayrollHost.Acks.For(request)[0], Mov073PayrollHost.Acks.For(request)[1]);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_secondment_through_the_party_step_and_the_final_event_pays_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, _, _) = await host.SeedAsync(secondmentPercent: 10m);
        var request = Guid.NewGuid();
        var start = Mov073PayrollHost.FirstOfThisMonth;

        await host.PublishAsync<IExecuteSecondmentParty>(new
        {
            SecondmentRequestId = request,
            EmployeeId = employee,
            Party = ProcessParties.Payroll,
            ActivatedAt = DateTime.UtcNow,
            StartDate = start,
            CorrelationId = request.ToString("D"),
            TenantId = Mov073PayrollHost.Agency,
            Compensate = false,
        });
        await host.WaitAcksAsync(request, 1);
        var id = Guid.NewGuid();
        await host.PublishAsync<ISecondmentExecuted>(new
        {
            SecondmentRequestId = request,
            EmployeeId = employee,
            HostOrg = "جهة مضيفة",
            StartDate = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            EndDate = start.AddMonths(6).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            CorrelationId = request,
            SourceSystem = "SecondmentSaga",
            TenantId = Mov073PayrollHost.Agency,
        }, id);
        await host.WaitConsumedAsync(id);

        // Before this plan: (400000, 1, 0, 4, 80000) — 10 % of the base paid as a one-off twice, and two zero lines.
        var pay = await host.PayAsync(employee);
        Assert.Equal((400_000m, 1L, 0L, 0L, 0m), (pay.Base, pay.Versions, pay.Requests, pay.Adjustments, pay.AdjustmentSum));
        Assert.Equal("completed:payroll:secondment:no-change", Mov073PayrollHost.Acks.For(request).Single());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_compensated_transfer_restores_the_pay_it_changed()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, lowGrade, _) = await host.SeedAsync();
        var request = Guid.NewGuid();

        await PartyStepAsync(host, request, employee, acks: 1);
        await PartyStepAsync(host, request, employee, acks: 2, compensate: true);

        // Before this plan: (450000, 1, 1, 2, 50000) — the compensation acknowledged and left the raise and the payment in place.
        var pay = await host.PayAsync(employee);
        Assert.Equal((400_000m, 1L, 3L, 2L, 0L, 0m), (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments, pay.AdjustmentSum));
        Assert.Equal((lowGrade, Mov073PayrollHost.UnitA), (
            await host.ScalarAsync<Guid>($"""SELECT "PayGradeId" FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}' AND "IsActive" """),
            await host.ScalarAsync<Guid>($"""SELECT "OrgUnitId" FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}' AND "IsActive" """)));
        Assert.StartsWith("completed:payroll:transfer-compensate:", Mov073PayrollHost.Acks.For(request)[1], StringComparison.Ordinal);
    }
}
