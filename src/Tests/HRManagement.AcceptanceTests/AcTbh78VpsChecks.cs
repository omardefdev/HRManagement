using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-78 (P-11, P-14) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only</b>: HR.Health's
/// two migrations are recorded with the consents' table, and HR.Movements' and Payroll's request tables exist, all under forced row
/// security; every medical record whose old fields were a consent has its carried-over row, and no consent recorded on a page lacks its
/// document; no committee report is approved with no approver unless it is marked as from before; the committees' page and the overrides'
/// list load. No check records a consent, forms a committee, proposes or decides anything. Evidence under <c>artifacts/plan78/vps</c>,
/// never committed.
/// </summary>
[Trait("Plan", "78")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Tbh78Director = "e2e-health-director";
    private const string Tbh78Clinician = "e2e-clinician";
    private static readonly string Tbh78Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan78", "vps");

    private static EvidenceRecorder StartTbh78(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"tbh78-{key}-{Guid.NewGuid():N}", Tbh78Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    private static string Forced(string database, string table) =>
        Sql(database, $"select coalesce((select (relrowsecurity and relforcerowsecurity)::text from pg_class where relname = '{table}'), 'none')").Single();

    [SkippableFact]
    public void AC_TBH_78_vps_the_migrations_are_recorded_and_the_new_tables_are_under_forced_row_security()
    {
        var recorder = StartTbh78("migrations", "Demo server: TBH078_Consents and TBH078_Committee are recorded in hr_health_db, TBH078_MedicalDutyAdjustments in hr_movements_db and TBH078_MedicalCompensationRequests in payroll_db; MedicalConsents, EmergencyOverrides, the committees' three tables, MedicalDutyAdjustmentRequests and MedicalCompensationRequests are under forced row security");
        var health = Sql("hr_health_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%TBH078_Consents' or \"MigrationId\" like '%TBH078_Committee'").Single();
        var movements = Sql("hr_movements_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%TBH078_MedicalDutyAdjustments'").Single();
        var payroll = Sql("payroll_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%TBH078_MedicalCompensationRequests'").Single();
        var forced = new[]
        {
            Forced("hr_health_db", "MedicalConsents"), Forced("hr_health_db", "EmergencyOverrides"), Forced("hr_health_db", "MedicalCommittees"),
            Forced("hr_health_db", "MedicalCommitteeMembers"), Forced("hr_health_db", "MedicalCommitteeAttendance"),
            Forced("hr_movements_db", "MedicalDutyAdjustmentRequests"), Forced("payroll_db", "MedicalCompensationRequests")
        };
        recorder.WriteScenarioDbChecks(new { health, movements, payroll, forced });
        Assert.Equal(["2", "1", "1"], [health, movements, payroll]);
        Assert.All(forced, f => Assert.Equal("true", f));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_TBH_78_vps_every_old_consent_was_carried_over_and_no_recorded_consent_lacks_its_document()
    {
        var recorder = StartTbh78("consents", "Demo server, read: every medical record whose old fields were a consent (a time and a purpose) has one carried-over row with the same time and purpose; none was invented; no consent recorded on a page lacks its document");
        var oldConsents = Sql("hr_health_db",
            "select count(*) from \"MedicalRecords\" where \"ConsentGivenAt\" is not null and \"ConsentPurpose\" is not null and btrim(\"ConsentPurpose\") <> ''").Single();
        var carried = Sql("hr_health_db", "select count(*) from \"MedicalConsents\" where \"Origin\" = 1").Single();
        var uncarried = Sql("hr_health_db",
            "select count(*) from \"MedicalRecords\" r where r.\"ConsentGivenAt\" is not null and r.\"ConsentPurpose\" is not null and btrim(r.\"ConsentPurpose\") <> '' " +
            "and not exists (select 1 from \"MedicalConsents\" c where c.\"MedicalRecordId\" = r.\"Id\" and c.\"Origin\" = 1 " +
            "and c.\"GivenAt\" = r.\"ConsentGivenAt\" and c.\"Purpose\" = left(r.\"ConsentPurpose\", 256))").Single();
        var invented = Sql("hr_health_db",
            "select count(*) from \"MedicalConsents\" c join \"MedicalRecords\" r on r.\"Id\" = c.\"MedicalRecordId\" where c.\"Origin\" = 1 and r.\"ConsentGivenAt\" is null").Single();
        var noDocument = Sql("hr_health_db", "select count(*) from \"MedicalConsents\" where \"Origin\" = 0 and \"DocumentFileId\" is null").Single();
        recorder.WriteScenarioDbChecks(new { oldConsents, carried, uncarried, invented, noDocument });
        Assert.Equal(oldConsents, carried);
        Assert.Equal(["0", "0", "0"], [uncarried, invented, noDocument]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_TBH_78_vps_no_report_is_approved_with_no_approver_unless_it_is_from_before()
    {
        var recorder = StartTbh78("approvals", "Demo server, read: every approved committee report either names its approver or is marked «صدر قبل حوكمة اللجنة» (no committee, from before PLAN-78); every report from before is approved");
        var unapproved = Sql("hr_health_db",
            "select count(*) from \"MedicalCommitteeReports\" where \"Status\" = 2 and \"DecidedBy\" is null and not \"IssuedBeforeGovernance\"").Single();
        var before = Sql("hr_health_db", "select count(*) from \"MedicalCommitteeReports\" where \"IssuedBeforeGovernance\"").Single();
        var beforeNotApproved = Sql("hr_health_db",
            "select count(*) from \"MedicalCommitteeReports\" where \"IssuedBeforeGovernance\" and (\"Status\" <> 2 or \"CommitteeId\" is not null or \"DecidedBy\" is not null)").Single();
        recorder.WriteScenarioDbChecks(new { unapproved, before, beforeNotApproved });
        Assert.Equal(["0", "0"], [unapproved, beforeNotApproved]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_TBH_78_vps_the_committees_page_and_the_overrides_list_load()
    {
        var recorder = StartTbh78("pages", $"Demo server: {Tbh78Director} opens the medical committees' page; {Tbh78Clinician} opens the emergency overrides' list");
        int committees, overrides;
        bool committeesTitled, overridesTitled;
        var (director, _) = await SignInAsync(Tbh78Director, DemoPassword(), "/ui/hr-health/MedicalCommittees");
        using (director)
        {
            using var page = await director.GetAsync($"https://{AppDomain}/ui/hr-health/MedicalCommittees");
            committees = (int)page.StatusCode;
            committeesTitled = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync()).Contains("اللجان الطبية", StringComparison.Ordinal);
        }

        var (clinician, _) = await SignInAsync(Tbh78Clinician, DemoPassword(), "/ui/hr-health/EmergencyOverrides");
        using (clinician)
        {
            using var page = await clinician.GetAsync($"https://{AppDomain}/ui/hr-health/EmergencyOverrides");
            overrides = (int)page.StatusCode;
            overridesTitled = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync()).Contains("التجاوزات الطارئة", StringComparison.Ordinal);
        }

        recorder.WriteScenarioDbChecks(new { committees, committeesTitled, overrides, overridesTitled });
        Assert.Equal([200, 200], [committees, overrides]);
        Assert.True(committeesTitled && overridesTitled, "A page loaded without its title.");
        recorder.WriteResult("Pass");
    }
}
