using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-80 (P-11, P-14) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only, numbers
/// only</b>: no open enrollment lacks its first step and no employee holds two open ones in a course; every certificate of the register has a
/// code of the right shape and its row in the global index, and the index no row without its certificate; Payroll's container does not set
/// the mission allowance's switch and Payroll holds no adjustment with a mission's reference; an invented code's public page answers 404 from
/// outside with no session, and the certificates' register answers 200 to the demo's administrator. They decide nothing, change nothing,
/// and record no code and no name. Evidence under <c>artifacts/plan80/vps</c>, never committed.
/// </summary>
[Trait("Plan", "80")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Tbh80Admin = "hradmin";
    private static readonly string Tbh80Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan80", "vps");

    private static EvidenceRecorder StartTbh80(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"tbh80-{key}-{Guid.NewGuid():N}", Tbh80Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo server (read-only queries; the demo administrator with the password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_TBH_80_vps_every_open_enrollment_has_its_first_step_and_no_employee_two_open_ones_in_a_course()
    {
        var recorder = StartTbh80("enrollments", "Demo server, read: every open enrollment (Enrolled, Attended) has its first checklist step marked; no employee holds two open enrollments in one course; the partial unique index exists");
        var withoutFirstStep = Sql("hr_training_db",
            "select count(*) from \"TrainingEnrollments\" e where e.\"Status\" in (0, 1) and not exists (select 1 from \"TrainingChecklists\" c " +
            "where c.\"EnrollmentId\" = e.\"Id\" and c.\"Step\" = 0 and c.\"IsCompleted\" and coalesce(c.\"EvidenceRef\", '') <> '')").Single();
        var doubled = Sql("hr_training_db",
            "select count(*) from (select 1 from \"TrainingEnrollments\" where \"Status\" in (0, 1) " +
            "group by \"TenantId\", \"CourseId\", \"EmployeeId\" having count(*) > 1) d").Single();
        var index = Sql("hr_training_db",
            "select count(*) from pg_indexes where tablename = 'TrainingEnrollments' and indexname = 'IX_TrainingEnrollments_OpenPerEmployeeCourse'").Single();
        recorder.WriteScenarioDbChecks(new { withoutFirstStep, doubled, index });
        Assert.Equal(["0", "0", "1"], [withoutFirstStep, doubled, index]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_TBH_80_vps_every_certificate_has_a_code_of_the_right_shape_and_its_index_row()
    {
        var recorder = StartTbh80("register", "Demo server, read: every certificate of the register has a code of sixteen symbols of Crockford's alphabet and its row in the global index naming its agency; the index holds no row without its certificate");
        var certificates = Sql("hr_training_db", "select count(*) from \"TrainingCertificates\"").Single();
        var badShape = Sql("hr_training_db",
            "select count(*) from \"TrainingCertificates\" where \"Code\" !~ '^[0-9A-HJKMNP-TV-Z]{16}$'").Single();
        var withoutIndex = Sql("hr_training_db",
            "select count(*) from \"TrainingCertificates\" c where not exists (select 1 from \"TrainingCertificateCodes\" i " +
            "where i.\"Code\" = c.\"Code\" and i.\"AgencyId\" = c.\"TenantId\")").Single();
        var orphanIndex = Sql("hr_training_db",
            "select count(*) from \"TrainingCertificateCodes\" i where not exists (select 1 from \"TrainingCertificates\" c where c.\"Code\" = i.\"Code\")").Single();
        recorder.WriteScenarioDbChecks(new { certificates, badShape, withoutIndex, orphanIndex });
        Assert.Equal(["0", "0", "0"], [badShape, withoutIndex, orphanIndex]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_TBH_80_vps_payroll_does_not_set_the_allowance_switch_and_holds_no_mission_allowance()
    {
        var recorder = StartTbh80("allowance", "Demo server, read: payroll-web's environment does not set Training__Missions__AllowancesEnabled; Payroll holds no adjustment with a mission allowance's reference");
        var container = ContainerOf("payroll-web");
        Assert.False(string.IsNullOrEmpty(container), "payroll-web's container was not found.");
        var (code, value) = Sh($"docker exec {container} printenv Training__Missions__AllowancesEnabled");
        // printenv exits 1 with nothing when the variable is not set.
        var switchSet = code == 0 && value.Trim().Length > 0;
        var allowances = Sql("payroll_db",
            "select count(*) from \"PayrollAdjustments\" where \"SourceReference\" like 'mission-allowance:%'").Single();
        recorder.WriteScenarioDbChecks(new { switchSet, allowances });
        Assert.False(switchSet, "payroll-web sets the mission allowance's switch.");
        Assert.Equal("0", allowances);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_TBH_80_vps_an_invented_code_answers_404_from_outside_and_the_register_200_to_the_administrator()
    {
        var recorder = StartTbh80("public", $"Demo server: GET /verify/training/<an invented code> from outside with no session answers 404 with the page's one answer; the certificates' register answers 200 to {Tbh80Admin}");
        using var anonymous = NewClient();
        // An invented code of the right shape (made up here, held by no certificate); the address is recorded without it.
        var invented = string.Concat(Enumerable.Range(0, 16).Select(i => "0123456789ABCDEFGHJKMNPQRSTVWXYZ"[Random.Shared.Next(32)]));
        using var page = await anonymous.GetAsync($"https://{AppDomain}/verify/training/{invented}");
        var body = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        var publicPage = new
        {
            status = (int)page.StatusCode,
            oneAnswer = body.Contains("لا توجد شهادة بهذا الرمز", StringComparison.Ordinal),
            noStore = page.Headers.CacheControl?.NoStore == true,
            noIndex = page.Headers.TryGetValues("X-Robots-Tag", out var robots) && robots.Any(r => r.Contains("noindex", StringComparison.OrdinalIgnoreCase)),
        };

        var (client, _) = await SignInAsync(Tbh80Admin, DemoPassword(), "/ui/hr-training/TrainingEnrollments");
        int register;
        using (client)
        {
            using var list = await client.GetAsync($"https://{AppDomain}/ui/hr-training/TrainingCertificates");
            register = (int)list.StatusCode;
        }

        recorder.WriteScenarioDbChecks(new { publicPage, publicPath = "/verify/training/<invented code>", register });
        Assert.Equal((int)HttpStatusCode.NotFound, publicPage.status);
        Assert.True(publicPage.oneAnswer && publicPage.noStore && publicPage.noIndex, "The public page's 404 is not its one answer.");
        Assert.Equal((int)HttpStatusCode.OK, register);
        recorder.WriteResult("Pass");
    }
}
