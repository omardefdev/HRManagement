namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-3, the baseline's reproduction, kept as the regression with the right outcome): an approved promotion executed by HR.Movements'
/// own action, with HR.Core's and Payroll's real consumers on PostgreSQL as their application roles. Before this plan the promotion became
/// «منفَّذ» and nothing changed: HR.Core appended a line to the employment record's notes and kept no grade, Payroll's profile stayed as it
/// was (400,000 · 1 · 1 · 0 · 0 in G-LOW), and no position moved. Now the approval holds the target position in HR.Core, the execution runs
/// the saga with Payroll as its party, and the final event reaches HR.Movements and HR.Core once.
/// </summary>
[Collection("PgRabbit")]
public sealed class Mov074PromotionFlowPostgresTests(PgRabbitFixture fixture)
{
    /// <summary>
    /// How long the messages of one decision may take to land: the execution crosses five hops (the start through the bus outbox, the
    /// saga, Payroll's party step, its acknowledgement, the final event to HR.Movements and HR.Core). Alone it takes seconds; in the full
    /// Testcontainers step, beside every other collection, it once took more than 90 s, so the window is wide — the assertions are the same.
    /// </summary>
    private const int MessagesWindow = 240;

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_executed_promotion_changes_the_grade_and_the_base_once_and_moves_the_employee_to_the_held_position()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov074PromotionFlowHost.StartAsync(fixture);
        var (employee, _, _) = await host.Payroll.SeedAsync();
        var (_, before, target) = await host.SeedCoreAsync(employee, "G-LOW", "G-UP");
        var promotion = await host.PendingPromotionAsync(employee, "G-LOW", "G-UP");

        // The approval: every check passes (the seeded version is no decision: 36 months from the hire date), Payroll's estimate is stored,
        // and HR.Core holds the target position through the outbox.
        Assert.Null(await host.ApproveAsync(promotion));
        Assert.Equal("1|2", await Mov074PromotionFlowHost.WaitForAsync(host.MovementsAdmin,
            $"""SELECT "Status"::text || '|' || "HoldState"::text FROM "PromotionRequests" WHERE "Id" = '{promotion:D}'""", "1|2", MessagesWindow));

        // The execution starts the saga; the request is executed when Payroll has applied.
        Assert.Null(await host.ExecuteAsync(promotion));
        Assert.Equal("2", await Mov074PromotionFlowHost.WaitForAsync(host.MovementsAdmin,
            $"""SELECT "Status"::text FROM "PromotionRequests" WHERE "Id" = '{promotion:D}'""", "2", MessagesWindow));
        Assert.Equal("G-UP", await Mov074PromotionFlowHost.WaitForAsync(host.CoreAdmin,
            $"""SELECT coalesce("PayGradeCode", 'none') FROM "EmploymentRecords" WHERE "EmployeeId" = '{employee:D}' AND "EndDate" IS NULL""", "G-UP", MessagesWindow));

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

        // Payroll applied through the applier with the promotion's source and its request as reference; the hold became the occupancy.
        Assert.Equal($"3|PromotionRequest:{promotion:D}", await host.Payroll.ScalarAsync<string>(
            $"""SELECT "Source"::text || '|' || "SourceReference" FROM "PayProfileChangeRequests" WHERE "EmployeeId" = '{employee:D}'"""));
        Assert.Equal("Occupied", await Mov074PromotionFlowHost.ScalarAsync<string>(host.CoreAdmin,
            $"""SELECT "State" FROM "PromotionPositionHolds" WHERE "PromotionRequestId" = '{promotion:D}'"""));
        Assert.Equal(1L, await Mov074PromotionFlowHost.ScalarAsync<long>(host.MovementsAdmin,
            $"""SELECT count(*) FROM "MovementExecutionRecords" WHERE "PromotionRequestId" = '{promotion:D}'"""));
    }
}
