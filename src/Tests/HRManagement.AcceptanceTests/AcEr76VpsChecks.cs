using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-76 (P-11, P-14) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only</b>: the
/// ER076 migrations are recorded in the four databases and the new tenant tables force row security; every regime of the pack has one
/// published version in the demo's agency, marked lab; no employee is still suspended by a sanction whose last day passed more than a day
/// ago; the catalogue's page loads for compliance. No check records, decides, approves or publishes anything. Evidence under
/// <c>artifacts/plan76/vps</c>, never committed.
/// </summary>
[Trait("Plan", "76")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Er76Compliance = "e2e-compliance";
    private static readonly string Er76Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan76", "vps");

    private static EvidenceRecorder StartEr76(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"er76-{key}-{Guid.NewGuid():N}", Er76Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_ER_76_vps_the_migrations_are_recorded_and_the_new_tables_force_row_security()
    {
        var recorder = StartEr76("migration", "Demo server: ER076_SanctionCatalog and ER076_DecisionSanction (compliance_db), ER076_DeductionSchedule (payroll_db), ER076_ActiveSanction (hr_core_db) and ER076_ArchiveItemSource (archive_db) are recorded; DisciplinaryCatalogVersions, DisciplinarySanctionTypes, DisciplinaryDeductionSchedules and ActiveSanctions have ENABLE and FORCE row security with the tenant policy");
        string Count(string db, string like) =>
            Sql(db, $"select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%{like}'").Single();
        string Forced(string db, string tables) =>
            Sql(db, $"select count(*) from pg_class c where c.relname in ({tables}) and c.relrowsecurity and c.relforcerowsecurity " +
                    "and exists (select 1 from pg_policies p where p.tablename = c.relname and p.policyname = 'tenant_isolation')").Single();
        var migrations = new[]
        {
            Count("compliance_db", "ER076_SanctionCatalog"), Count("compliance_db", "ER076_DecisionSanction"), Count("payroll_db", "ER076_DeductionSchedule"),
            Count("hr_core_db", "ER076_ActiveSanction"), Count("archive_db", "ER076_ArchiveItemSource")
        };
        var security = new[]
        {
            Forced("compliance_db", "'DisciplinaryCatalogVersions', 'DisciplinarySanctionTypes'"),
            Forced("payroll_db", "'DisciplinaryDeductionSchedules'"),
            Forced("hr_core_db", "'ActiveSanctions'")
        };
        recorder.WriteScenarioDbChecks(new { migrations, security });
        Assert.Equal(["1", "1", "1", "1", "1"], migrations);
        Assert.Equal(["2", "1", "1"], security);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ER_76_vps_every_regime_has_one_published_lab_catalogue_in_the_demos_agency()
    {
        var recorder = StartEr76("catalogue", "Demo server, read: in the default agency each of the four regimes of the pack (law50, law53, special_banking, special_judiciary) has exactly one published catalogue version, and it is the lab one with its six types");
        var published = Sql("compliance_db",
            "select v.\"LegalRegimeId\" || '|' || v.\"IsLab\"::text || '|' || (select count(*) from \"DisciplinarySanctionTypes\" t where t.\"CatalogVersionId\" = v.\"Id\")::text " +
            "from \"DisciplinaryCatalogVersions\" v where v.\"State\" = 3 and v.\"TenantId\" = '00000000-0000-4000-8000-000000000001' order by v.\"LegalRegimeId\"");
        recorder.WriteScenarioDbChecks(new { published });
        Assert.Equal(["law50|true|6", "law53|true|6", "special_banking|true|6", "special_judiciary|true|6"], published);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ER_76_vps_no_employee_stays_suspended_past_his_sanctions_last_day()
    {
        var recorder = StartEr76("returns", "Demo server, read: no applied disciplinary suspension whose last day passed more than a day ago is still without its return, and no employee carries a disciplinary suspension's end that has passed");
        var late = Sql("hr_core_db",
            "select count(*) from \"ActiveSanctions\" where \"SuspensionApplied\" and \"SuspensionEndedOn\" is null and \"SuspensionLastDay\" < current_date - 1").Single();
        var stale = Sql("hr_core_db",
            "select count(*) from \"Employees\" where \"DisciplinarySuspendedUntil\" is not null and \"DisciplinarySuspendedUntil\" < current_date - 1").Single();
        recorder.WriteScenarioDbChecks(new { late, stale });
        Assert.Equal(["0", "0"], [late, stale]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_ER_76_vps_the_catalogues_page_loads_and_marks_the_lab_versions()
    {
        var recorder = StartEr76("page", $"Demo server: {Er76Compliance} opens the catalogue of sanctions; the page lists the versions and marks the lab ones «مختبري — ليست قيماً قانونية»");
        var (client, _) = await SignInAsync(Er76Compliance, DemoPassword(), "/ui/compliance/DisciplinaryCatalog");
        int status;
        bool lab;
        using (client)
        {
            using var page = await client.GetAsync($"https://{AppDomain}/ui/compliance/DisciplinaryCatalog");
            var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
            status = (int)page.StatusCode;
            lab = html.Contains("مختبري — ليست قيماً قانونية", StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains("سلّم العقوبات", html, StringComparison.Ordinal);
        }

        recorder.WriteScenarioDbChecks(new { status, lab });
        Assert.True(lab, "The catalogue's page does not mark the lab versions.");
        recorder.WriteResult("Pass");
    }
}
