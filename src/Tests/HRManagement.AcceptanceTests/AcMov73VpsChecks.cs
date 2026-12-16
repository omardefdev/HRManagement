using System.Globalization;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-73 (P-10, P-13) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only</b>: the
/// migrations MOV073 of payroll_db and hr_movements_db are recorded and the effects' unique index is in place under forced row security; since
/// the deploy no PayrollAdjustment was made by a movement (the old handler's reasons) and every profile version has its change request (the
/// applier is the one writer); Payroll's missing-effect counter has no sample; the free financial impact's page answers 404; the pending
/// differences' report and page load for a payroll user. The demo has no executed transfer: no check executes one. Evidence under
/// <c>artifacts/plan73/vps</c>, never committed.
/// </summary>
[Trait("Plan", "73")]
[Trait("Wave", "2")]
public partial class AcOps36VpsBootTests
{
    private const string Mov73Movements = "e2e-movements-ops";
    private const string Mov73Payroll = "e2e-payroll-processor";
    private static readonly string Mov73Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan73", "vps");

    private static EvidenceRecorder StartMov73(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"mov73-{key}-{Guid.NewGuid():N}", Mov73Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_MOV_73_vps_the_migrations_and_the_one_row_per_request_index_are_in_place_under_forced_row_security()
    {
        var recorder = StartMov73("migration", "Demo server: MOV073 is recorded in payroll_db and hr_movements_db; MovementPayEffects has its unique index (TenantId, MovementType, MovementRequestId), ENABLE and FORCE row security and its policy; the request's target grade and the read model's columns exist");
        var payroll = Sql("payroll_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%MOV073_MovementPayEffects'").Single();
        var movements = Sql("hr_movements_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%MOV073_TransferPayEffect'").Single();
        var index = Sql("payroll_db", "select count(*) from pg_indexes where indexname = 'IX_MovementPayEffects_OnePerRequest' and indexdef like '%UNIQUE%' " +
                                      "and indexdef like '%\"TenantId\", \"MovementType\", \"MovementRequestId\"%'").Single();
        var security = Sql("payroll_db", "select (relrowsecurity and relforcerowsecurity)::text from pg_class where oid = '\"MovementPayEffects\"'::regclass").Single();
        var policy = Sql("payroll_db", "select count(*) from pg_policies where tablename = 'MovementPayEffects' and policyname = 'tenant_isolation'").Single();
        var columns = Sql("hr_movements_db", "select count(*) from information_schema.columns where (table_name = 'TransferRequests' and column_name in ('TargetPayGradeCode', 'PayEstimateNewBase', 'PayEstimateStartsFrom')) " +
                                             "or (table_name = 'TransferFinancialImpacts' and column_name in ('Origin', 'PayrollOutcome'))").Single();
        recorder.WriteScenarioDbChecks(new { payroll, movements, index, security, policy, columns });
        Assert.Equal(["1", "1", "1", "true", "1", "5"], [payroll, movements, index, security, policy, columns]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_MOV_73_vps_since_the_deploy_no_movement_made_an_adjustment_and_every_profile_version_has_its_change_request()
    {
        var recorder = StartMov73("writers", "Demo server, since MOV073 was applied: no PayrollAdjustment with a movement's reason (نقل من، تسجيل نقل، بدل انتداب، انتداب لدى); every pay profile version created since has its change request (the applier is the one writer), except a new employee's first, inactive profile");
        var created = Sql("payroll_db",
            // «none» rather than an empty text: the helper drops empty lines, and the demo has no effect row until a movement runs.
            "select coalesce(to_char((select min(\"CreatedAt\") from \"MovementPayEffects\"), 'YYYY-MM-DD\"T\"HH24:MI:SS'), 'none')").Single();
        var bound = Mov73DeployBound();
        var movementAdjustments = Sql("payroll_db",
            "select count(*) from \"PayrollAdjustments\" where \"CreatedAt\" >= '" + bound + "' and (\"AdjustmentReason\" like 'نقل من%' or \"AdjustmentReason\" like 'تسجيل نقل%' " +
            "or \"AdjustmentReason\" like 'بدل انتداب%' or \"AdjustmentReason\" like 'انتداب لدى%')").Single();
        var versionsWithoutRequest = Sql("payroll_db",
            "select count(*) from \"EmployeePayProfiles\" p where p.\"CreatedAt\" >= '" + bound + "' and p.\"IsActive\" " +
            "and not exists (select 1 from \"PayProfileChangeRequests\" r where r.\"AppliedProfileId\" = p.\"Id\")").Single();
        var effects = Sql("payroll_db", "select count(*) from \"MovementPayEffects\"").Single();
        recorder.WriteScenarioDbChecks(new { bound, firstEffect = created, movementAdjustments, versionsWithoutRequest, effects });
        Assert.Equal(["0", "0"], [movementAdjustments, versionsWithoutRequest]);
        recorder.WriteResult("Pass");
    }

    /// <summary>The deploy's bound: when payroll-web's container started (the deploy recreates it), read on the host.</summary>
    private static string Mov73DeployBound()
    {
        var payroll = ContainerOf("payroll-web");
        Assert.False(string.IsNullOrEmpty(payroll), "no running payroll-web container of the demo's compose project");
        var (code, output) = Sh($"docker inspect -f '{{{{.State.StartedAt}}}}' {payroll}");
        Assert.True(code == 0, $"docker inspect payroll-web: {output}");
        var started = DateTimeOffset.Parse(output.Trim(), CultureInfo.InvariantCulture).UtcDateTime;
        return started.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
    }

    [SkippableFact]
    public void AC_MOV_73_vps_payrolls_missing_effect_counter_has_no_sample()
    {
        var recorder = StartMov73("counter", "Demo server: inside payroll-web, /metrics has no movement_pay_effect_missing_total sample (no final movement event without its party step's row)");
        var payroll = ContainerOf("payroll-web");
        Assert.False(string.IsNullOrEmpty(payroll), "no running payroll-web container of the demo's compose project");
        var (code, output) = Sh($"docker exec {payroll} sh -c {Q("curl -s http://localhost:8080/metrics | grep '^movement_pay_effect_missing_total' || true")}");
        var (_, legacy) = Sh($"docker exec {payroll} sh -c {Q("curl -s http://localhost:8080/metrics | grep '^movement_legacy_message_total' || true")}");
        recorder.WriteScenarioDbChecks(new { exit = code, missing = output.Trim(), legacy = legacy.Trim() });
        Assert.Equal(0, code);
        Assert.Equal(string.Empty, output.Trim());
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_MOV_73_vps_the_free_impact_page_is_gone_and_the_pending_report_loads_for_a_payroll_user()
    {
        var recorder = StartMov73("pages", "Demo server: GET /ui/hr-movements/TransferFinancialImpacts/Create answers 404 and the impacts' read page 200 for e2e-movements-ops; GET /api/payroll/movement-retro-pending and the page /ui/payroll/MovementRetroPending answer 200 for e2e-payroll-processor");
        var password = DemoPassword();
        var (movements, _) = await SignInAsync(Mov73Movements, password, "/ui/hr-movements/");
        var (payroll, _) = await SignInAsync(Mov73Payroll, password, "/ui/payroll/");
        using (movements)
        using (payroll)
        {
            using var create = await movements.GetAsync($"https://{AppDomain}/ui/hr-movements/TransferFinancialImpacts/Create");
            using var index = await movements.GetAsync($"https://{AppDomain}/ui/hr-movements/TransferFinancialImpacts");
            var indexPage = System.Net.WebUtility.HtmlDecode(await index.Content.ReadAsStringAsync());
            using var report = await payroll.GetAsync($"https://{AppDomain}/api/payroll/movement-retro-pending");
            var reportBody = await report.Content.ReadAsStringAsync();
            using var page = await payroll.GetAsync($"https://{AppDomain}/ui/payroll/MovementRetroPending");
            var pageHtml = System.Net.WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
            recorder.WriteScenarioDbChecks(new
            {
                create = (int)create.StatusCode,
                index = (int)index.StatusCode,
                indexIsTheReadPage = indexPage.Contains("data-transfer-financial-impacts", StringComparison.Ordinal),
                report = (int)report.StatusCode,
                reportShape = reportBody.Contains("\"items\"", StringComparison.Ordinal) && reportBody.Contains("\"totalAmount\"", StringComparison.Ordinal),
                page = (int)page.StatusCode,
                pageIsTheReport = pageHtml.Contains("data-movement-retro-pending", StringComparison.Ordinal),
            });
            Assert.Equal((404, 200, 200, 200), ((int)create.StatusCode, (int)index.StatusCode, (int)report.StatusCode, (int)page.StatusCode));
            Assert.Contains("data-transfer-financial-impacts", indexPage, StringComparison.Ordinal);
            Assert.Contains("\"totalAmount\"", reportBody, StringComparison.Ordinal);
            Assert.Contains("data-movement-retro-pending", pageHtml, StringComparison.Ordinal);
        }

        recorder.WriteResult("Pass");
    }
}
