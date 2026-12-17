using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using Payroll.Application.Features.Movements;
using Payroll.Infrastructure.Consumers;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-8) on PostgreSQL with Payroll's real consumers as <c>payroll_app</c> (<see cref="Mov073PayrollHost"/>): a promotion from G-LOW
/// (400,000) to G-UP (450,000) through the saga's party step — the one point of application — and its final event, which applies nothing.
/// Every case counts the versions, the change requests and the adjustments before and after.
/// </summary>
[Collection("PgRabbit")]
public sealed class Mov074PromotionEffectPostgresTests(PgRabbitFixture fixture)
{
    private static Task<Mov073PayrollHost> HostAsync(PgRabbitFixture fixture) =>
        Mov073PayrollHost.StartAsync(fixture, consumers: x =>
        {
            x.AddConsumer<PromotionPartyConsumer>();
            x.AddConsumer<PromotionExecutedConsumer>();
        });

    private static object Party(Guid request, Guid execution, Guid employee, bool compensate = false, string from = "G-LOW", decimal approvedBase = 450_000m) => new
    {
        PromotionRequestId = request,
        ExecutionId = execution,
        EmployeeId = employee,
        Party = ProcessParties.Payroll,
        ExecutedAt = DateTime.UtcNow,
        EffectiveDate = Mov073PayrollHost.FirstOfThisMonth,
        FromGradeCode = from,
        ToGradeCode = "G-UP",
        ApprovedPayGradeCode = "G-UP",
        ApprovedBaseSalary = approvedBase,
        ApprovedPayStartsFrom = Mov073PayrollHost.FirstOfThisMonth,
        CorrelationId = request.ToString("D"),
        TenantId = Mov073PayrollHost.Agency,
        Compensate = compensate,
    };

    private static object Final(Guid request, Guid execution, Guid employee) => new
    {
        PromotionRequestId = request,
        EmployeeId = employee,
        SourceLegalRegimeId = "law50",
        FromGrade = 0,
        ToGrade = 0,
        FromStep = 0,
        ToStep = 0,
        TransitionDecisionRef = "قرار 74",
        EffectiveDate = Mov073PayrollHost.FirstOfThisMonth.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        CorrelationId = request,
        SourceSystem = "PromotionSaga",
        TenantId = Mov073PayrollHost.Agency,
        FromGradeCode = "G-LOW",
        ToGradeCode = "G-UP",
        ExecutionId = execution,
        SchemaVersion = 2,
    };

    private static async Task PartyAsync(Mov073PayrollHost host, object command, Guid execution, int acks)
    {
        await host.PublishAsync<IExecutePromotionParty>(command);
        await host.WaitAcksAsync(execution, acks);
    }

    private static async Task FinalAsync(Mov073PayrollHost host, Guid request, Guid execution, Guid employee)
    {
        var id = Guid.NewGuid();
        await host.PublishAsync<IPromotionExecuted>(Final(request, execution, employee), id);
        await host.WaitConsumedAsync(id);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_party_step_applies_the_grade_and_the_base_once_and_the_final_event_and_a_resume_apply_nothing_more()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var (request, execution) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal((400_000m, 1L, 1L, 0L, 0L), Short(await host.PayAsync(employee)));

        await PartyAsync(host, Party(request, execution, employee), execution, 1);
        await FinalAsync(host, request, execution, employee);

        // D-74-4: the target grade's scale value (450,000) above the paid base (400,000); one version, one request, no adjustment.
        var pay = await host.PayAsync(employee);
        Assert.Equal((450_000m, 1L, 2L, 1L, 0L), Short(pay));
        Assert.Equal($"3|PromotionRequest:{request:D}|G-UP", await host.ScalarAsync<string>(
            $"""SELECT r."Source"::text || '|' || r."SourceReference" || '|' || g."GradeCode" FROM "PayProfileChangeRequests" r JOIN "PayGrades" g ON g."Id" = r."ProposedPayGradeId" WHERE r."EmployeeId" = '{employee:D}'"""));
        // Kind Promotion (2), outcome Applied (1).
        Assert.Equal("2|1", await host.ScalarAsync<string>(
            $"""SELECT "MovementType"::text || '|' || "Outcome"::text FROM "MovementPayEffects" WHERE "MovementRequestId" = '{execution:D}'"""));
        Assert.StartsWith("completed:payroll:promotion:", Mov073PayrollHost.Acks.For(execution).Single(), StringComparison.Ordinal);

        // A resume sends the command again, and the final event may come again: nothing more.
        await PartyAsync(host, Party(request, execution, employee), execution, 2);
        await FinalAsync(host, request, execution, employee);
        Assert.Equal(pay, await host.PayAsync(employee));
        Assert.Equal(Mov073PayrollHost.Acks.For(execution)[0], Mov073PayrollHost.Acks.For(execution)[1]);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_same_command_twice_at_once_applies_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var (request, execution) = (Guid.NewGuid(), Guid.NewGuid());

        await Task.WhenAll(
            host.PublishAsync<IExecutePromotionParty>(Party(request, execution, employee)),
            host.PublishAsync<IExecutePromotionParty>(Party(request, execution, employee)));
        await host.WaitAcksAsync(execution, 2);

        Assert.Equal((450_000m, 1L, 2L, 1L, 0L), Short(await host.PayAsync(employee)));
        Assert.Equal(1L, await host.ScalarAsync<long>($"""SELECT count(*) FROM "MovementPayEffects" WHERE "MovementRequestId" = '{execution:D}'"""));
        var acks = Mov073PayrollHost.Acks.For(execution);
        Assert.All(acks, ack => Assert.StartsWith("completed:payroll:promotion:", ack, StringComparison.Ordinal));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_stale_estimate_or_a_grade_changed_since_the_request_faults_the_party_and_applies_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var (stale, moved) = (Guid.NewGuid(), Guid.NewGuid());

        await PartyAsync(host, Party(Guid.NewGuid(), stale, employee, approvedBase: 460_000m), stale, 1);
        await PartyAsync(host, Party(Guid.NewGuid(), moved, employee, from: "G-OTHER"), moved, 1);

        Assert.Equal($"faulted:{MovementPayMessages.StaleEstimate}", Mov073PayrollHost.Acks.For(stale).Single());
        Assert.Equal($"faulted:{MovementPayMessages.GradeChangedSinceRequest}", Mov073PayrollHost.Acks.For(moved).Single());
        Assert.Equal((400_000m, 1L, 1L, 0L, 0L), Short(await host.PayAsync(employee)));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_compensation_restores_the_pay_once_and_a_second_one_changes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var (request, execution) = (Guid.NewGuid(), Guid.NewGuid());
        await PartyAsync(host, Party(request, execution, employee), execution, 1);

        await PartyAsync(host, Party(request, execution, employee, compensate: true), execution, 2);
        await PartyAsync(host, Party(request, execution, employee, compensate: true), execution, 3);

        // One reverse change (source «تصحيح») restored G-LOW at 400,000 from the same date: three versions, two requests, no adjustment.
        Assert.Equal((400_000m, 1L, 3L, 2L, 0L), Short(await host.PayAsync(employee)));
        Assert.Equal("G-LOW", await host.ScalarAsync<string>(
            $"""SELECT g."GradeCode" FROM "EmployeePayProfiles" p JOIN "PayGrades" g ON g."Id" = p."PayGradeId" WHERE p."EmployeeId" = '{employee:D}' AND p."IsActive" """));
        var acks = Mov073PayrollHost.Acks.For(execution);
        Assert.StartsWith("completed:payroll:promotion-compensate:", acks[1], StringComparison.Ordinal);
        Assert.Equal(acks[1], acks[2]);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_compensation_before_anything_applied_leaves_nothing_a_late_command_can_apply()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var (request, execution) = (Guid.NewGuid(), Guid.NewGuid());

        await PartyAsync(host, Party(request, execution, employee, compensate: true), execution, 1);
        await PartyAsync(host, Party(request, execution, employee), execution, 2);

        Assert.Equal("completed:payroll:promotion-compensate:none", Mov073PayrollHost.Acks.For(execution)[0]);
        Assert.Equal($"faulted:{MovementPayMessages.CompensatedBeforeApplied}", Mov073PayrollHost.Acks.For(execution)[1]);
        Assert.Equal((400_000m, 1L, 1L, 0L, 0L), Short(await host.PayAsync(employee)));
    }

    private static (decimal Base, long Active, long Versions, long Requests, long Adjustments) Short(
        (decimal Base, long Active, long Versions, long Requests, long Adjustments, decimal AdjustmentSum) pay) =>
        (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments);
}
