using HR.Movements.Infrastructure.Messaging;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-3, the baseline's reproduction): an approved promotion executed by HR.Movements' own action, with HR.Core's and Payroll's
/// real consumers on PostgreSQL as their application roles. Before this plan the promotion became «منفَّذ» and nothing changed: HR.Core
/// appended a line to the employment record's notes and kept no grade, Payroll's profile stayed as it was, and no position moved. This
/// test was written first, red on that code for that reason, and stays as the regression with the right outcome.
/// </summary>
[Collection("PgRabbit")]
public sealed class Mov074PromotionFlowPostgresTests(PgRabbitFixture fixture)
{
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_executed_promotion_changes_the_grade_and_the_base_once_and_moves_the_employee_to_the_held_position()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov074PromotionFlowHost.StartAsync(fixture);
        var (employee, _, _) = await host.Payroll.SeedAsync();
        var (_, before, target) = await host.SeedCoreAsync(employee, "G-LOW", "G-UP");
        host.GradeAnswers.Standing = Mov074Payroll.InGrade(employee, "G-LOW");
        var promotion = await host.ApprovedPromotionAsync(employee);

        Assert.Null(await host.ExecuteAsync(promotion));
        await host.WaitCoreConsumedAsync(MovementExecutedEvents.PromotionMessageId(promotion));

        // One comparison of every outcome, so a failure shows them all. Before this plan: the notes gained «PromotionExecuted 5/1->6/1
        // …», Payroll kept one version at 400,000 in G-LOW, the target stayed vacant, the old position occupied, and no grade was kept.
        var pay = await host.Payroll.PayAsync(employee);
        var outcome = (
            Notes: await Mov074PromotionFlowHost.ScalarAsync<string>(host.CoreAdmin,
                $"""SELECT coalesce("Notes", 'none') FROM "EmploymentRecords" WHERE "EmployeeId" = '{employee:D}' AND "EndDate" IS NULL"""),
            Pay: (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments),
            PayGrade: await host.Payroll.ScalarAsync<string>(
                $"""SELECT g."GradeCode" FROM "EmployeePayProfiles" p JOIN "PayGrades" g ON g."Id" = p."PayGradeId" WHERE p."EmployeeId" = '{employee:D}' AND p."IsActive" """),
            Target: await Mov074PromotionFlowHost.ScalarAsync<string>(host.CoreAdmin,
                $"""SELECT "Status" || '|' || coalesce("OccupantEmployeeId"::text, 'none') FROM "FundedPositions" WHERE "Id" = '{target:D}'"""),
            Before: await Mov074PromotionFlowHost.ScalarAsync<string>(host.CoreAdmin,
                $"""SELECT "Status" || '|' || coalesce("OccupantEmployeeId"::text, 'none') FROM "FundedPositions" WHERE "Id" = '{before:D}'"""),
            RecordGrade: await Mov074PromotionFlowHost.ScalarAsync<string>(host.CoreAdmin,
                $"""SELECT coalesce(to_jsonb(r) ->> 'PayGradeCode', 'none') FROM "EmploymentRecords" r WHERE r."EmployeeId" = '{employee:D}' AND r."EndDate" IS NULL"""));
        Assert.Equal(
            (Notes: "none", Pay: (450_000m, 1L, 2L, 1L, 0L), PayGrade: "G-UP", Target: $"Occupied|{employee:D}", Before: "Vacant|none", RecordGrade: "G-UP"),
            outcome);
    }
}
