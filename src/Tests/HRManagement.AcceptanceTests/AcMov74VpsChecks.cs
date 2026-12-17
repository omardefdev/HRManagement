namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-74 (P-11, P-14) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only</b>:
/// the migrations MOV074 of hr_movements_db and hr_core_db are recorded, the hold's unique indexes and the new tables' forced row security
/// are in place; since the deploy no promotion is executed without Payroll's effect row; every hold belongs to an approved promotion and no
/// position is both held and under a blocking requisition; no employee occupies two positions; the creation page loads and shows a grade read
/// from Payroll; the open requests recorded before this plan (no grade code) are counted. No check records, decides or executes anything.
/// Evidence under <c>artifacts/plan74/vps</c>, never committed.
/// </summary>
[Trait("Plan", "74")]
[Trait("Wave", "2")]
public partial class AcOps36VpsBootTests
{
    private const string Mov74Movements = "e2e-movements-ops";
    private static readonly string Mov74Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan74", "vps");

    private static EvidenceRecorder StartMov74(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"mov74-{key}-{Guid.NewGuid():N}", Mov74Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_MOV_74_vps_the_migrations_the_holds_unique_indexes_and_the_new_tables_row_security_are_in_place()
    {
        var recorder = StartMov74("migration", "Demo server: MOV074 is recorded in hr_movements_db (the grades, the saga) and hr_core_db (the holds, the employment grade); PromotionPositionHolds has one row per request and one held row per position; PromotionPositionHolds, DelegationRecords and PromotionSagaStates have ENABLE and FORCE row security with the tenant policy");
        var movements = Sql("hr_movements_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%MOV074_PromotionGrades' or \"MigrationId\" like '%MOV074_PromotionSaga'").Single();
        var core = Sql("hr_core_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%MOV074_PositionHolds' or \"MigrationId\" like '%MOV074_EmploymentGrade'").Single();
        var indexes = Sql("hr_core_db", "select count(*) from pg_indexes where indexname in ('UX_PromotionPositionHolds_OnePerRequest', 'UX_PromotionPositionHolds_OneHeldPerPosition') and indexdef like '%UNIQUE%'").Single();
        var coreSecurity = Sql("hr_core_db", "select count(*) from pg_class c where c.relname in ('PromotionPositionHolds', 'DelegationRecords') and c.relrowsecurity and c.relforcerowsecurity " +
                                             "and exists (select 1 from pg_policies p where p.tablename = c.relname and p.policyname = 'tenant_isolation')").Single();
        var sagaSecurity = Sql("hr_movements_db", "select count(*) from pg_class c where c.relname = 'PromotionSagaStates' and c.relrowsecurity and c.relforcerowsecurity " +
                                                  "and exists (select 1 from pg_policies p where p.tablename = c.relname and p.policyname = 'tenant_isolation')").Single();
        var columns = Sql("hr_core_db", "select count(*) from information_schema.columns where table_name = 'EmploymentRecords' and column_name in ('PayGradeCode', 'GradeStep', 'GradeEffectiveFrom')").Single();
        recorder.WriteScenarioDbChecks(new { movements, core, indexes, coreSecurity, sagaSecurity, columns });
        Assert.Equal(["2", "2", "2", "2", "1", "3"], [movements, core, indexes, coreSecurity, sagaSecurity, columns]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_MOV_74_vps_no_promotion_is_executed_without_its_effect_and_every_hold_belongs_to_an_approved_promotion()
    {
        var recorder = StartMov74("integrity", "Demo server, read: every promotion executed with grade codes has Payroll's effect row (its attempt); every held position belongs to a promotion that is approved and not cancelled; no position is both held and under a blocking requisition; no employee occupies two positions; the open requests without a grade code are counted");
        // «none» rather than an empty text: the helper drops empty lines, and the demo has no promotion until one is decided.
        var executed = Sql("hr_movements_db", "select coalesce(string_agg(coalesce(\"ExecutionId\", \"Id\")::text, ','), 'none') from \"PromotionRequests\" where \"Status\" = 2 and \"FromGradeCode\" is not null").Single();
        var withoutEffect = executed == "none" ? "0" : Sql("payroll_db",
            "select count(*) from unnest(string_to_array('" + executed + "', ',')::uuid[]) e(id) where not exists (select 1 from \"MovementPayEffects\" m where m.\"MovementType\" = 2 and m.\"MovementRequestId\" = e.id)").Single();
        var held = Sql("hr_core_db", "select coalesce(string_agg(\"PromotionRequestId\"::text, ','), 'none') from \"PromotionPositionHolds\" where \"State\" = 'Held'").Single();
        var heldNotApproved = held == "none" ? "0" : Sql("hr_movements_db",
            "select count(*) from unnest(string_to_array('" + held + "', ',')::uuid[]) h(id) where not exists (select 1 from \"PromotionRequests\" p where p.\"Id\" = h.id and p.\"Status\" = 1 and not p.\"IsCancelled\")").Single();
        var heldAndRequisitioned = Sql("hr_core_db",
            "select count(*) from \"PromotionPositionHolds\" h join \"RecruitmentRequisitions\" r on r.\"FundedPositionId\" = h.\"FundedPositionId\" " +
            "where h.\"State\" = 'Held' and r.\"Status\" in ('Draft', 'PendingApproval', 'Approved', 'Published')").Single();
        var twoPositions = Sql("hr_core_db",
            "select count(*) from (select \"OccupantEmployeeId\" from \"FundedPositions\" where \"OccupantEmployeeId\" is not null group by \"TenantId\", \"OccupantEmployeeId\" having count(*) > 1) t").Single();
        var openWithoutGrades = Sql("hr_movements_db",
            "select count(*) from \"PromotionRequests\" where \"Status\" in (0, 1) and not \"IsCancelled\" and \"FromGradeCode\" is null").Single();
        recorder.WriteScenarioDbChecks(new { executed, withoutEffect, held, heldNotApproved, heldAndRequisitioned, twoPositions, openWithoutGrades });
        Assert.Equal(["0", "0", "0", "0"], [withoutEffect, heldNotApproved, heldAndRequisitioned, twoPositions]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_MOV_74_vps_no_promotions_final_event_lacks_its_effect_row()
    {
        var recorder = StartMov74("counter", "Demo server: inside payroll-web, /metrics has no movement_pay_effect_missing_total sample of kind promotion");
        var payroll = ContainerOf("payroll-web");
        Assert.False(string.IsNullOrEmpty(payroll), "no running payroll-web container of the demo's compose project");
        var (code, output) = Sh($"docker exec {payroll} sh -c {Q("curl -s http://localhost:8080/metrics | grep '^movement_pay_effect_missing_total{kind=\"promotion\"' || true")}");
        recorder.WriteScenarioDbChecks(new { exit = code, missing = output.Trim() });
        Assert.Equal(0, code);
        Assert.Equal(string.Empty, output.Trim());
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_MOV_74_vps_the_promotions_creation_page_loads_and_shows_a_grade_read_from_Payroll()
    {
        var recorder = StartMov74("page", "Demo server: e2e-movements-ops opens /ui/hr-movements/PromotionRequests/Create?employeeId=… for an active employee with a priced pay profile: 200, the employee's grade read from Payroll (data-promotion-current-grade) and the higher grades offered; nothing is recorded");
        var employee = Sql("payroll_db",
            "select coalesce((select p.\"EmployeeId\"::text from \"EmployeePayProfiles\" p join \"PayGrades\" g on g.\"Id\" = p.\"PayGradeId\" " +
            "join \"SalaryScales\" s on s.\"Id\" = g.\"SalaryScaleId\" where p.\"IsActive\" and s.\"IsActive\" and s.\"EffectiveFrom\" <= now() " +
            "and (s.\"EffectiveTo\" is null or s.\"EffectiveTo\" >= now()) order by p.\"EmployeeId\" limit 1), 'none')").Single();
        Assert.True(Guid.TryParse(employee, out _), "no active, graded pay profile on the demo");
        var grade = Sql("payroll_db", $"select g.\"GradeCode\" from \"EmployeePayProfiles\" p join \"PayGrades\" g on g.\"Id\" = p.\"PayGradeId\" where p.\"IsActive\" and p.\"EmployeeId\" = '{employee}'").Single();
        var before = Sql("hr_movements_db", "select count(*) from \"PromotionRequests\"").Single();
        var (movements, _) = await SignInAsync(Mov74Movements, DemoPassword(), "/ui/hr-movements/");
        using (movements)
        {
            using var create = await movements.GetAsync($"https://{AppDomain}/ui/hr-movements/PromotionRequests/Create?employeeId={employee}");
            var html = System.Net.WebUtility.HtmlDecode(await create.Content.ReadAsStringAsync());
            var after = Sql("hr_movements_db", "select count(*) from \"PromotionRequests\"").Single();
            recorder.WriteScenarioDbChecks(new
            {
                status = (int)create.StatusCode,
                currentGrade = html.Contains($"data-promotion-current-grade=\"{grade}\"", StringComparison.Ordinal),
                targetList = html.Contains("data-promotion-target-grade", StringComparison.Ordinal),
                before,
                after,
            });
            Assert.Equal(200, (int)create.StatusCode);
            Assert.Contains($"data-promotion-current-grade=\"{grade}\"", html, StringComparison.Ordinal);
            Assert.Contains("data-promotion-target-grade", html, StringComparison.Ordinal);
            Assert.Equal(before, after);
        }

        recorder.WriteResult("Pass");
    }
}
