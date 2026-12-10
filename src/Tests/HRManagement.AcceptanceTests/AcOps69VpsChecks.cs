using System.Net;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-OPS-69h on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>), with the AC-OPS-36 helpers, read-only (no [VpsWrites]): after the
/// switch to <c>HRM_DB_POSTURE=least-privilege</c> the applications' connections are <c>*_app</c> roles (pg_stat_activity, read as the
/// server's operator through SSH), each service runs with <c>Deployment__DbPosture=least-privilege</c> and its start-up guard accepted
/// it (it is running), the readiness script says ready, <c>/careers</c> lists the published postings, no service logged a command
/// without an agency since it started, and no file waits in PendingScan longer than a scan cycle. The demo user's lists are the
/// picture's counts (<c>scripts/vps/refresh-picture.ps1 -Compare</c>, run after each step). Evidence holds counts and names, never a
/// value of the server's .env.
/// </summary>
[Trait("Plan", "69")]
public partial class AcOps36VpsBootTests
{
    private static readonly string[] Ops069Services =
    [
        "hr-gateway", "hr-core-web", "hr-contracts-web", "hr-health-web", "hr-movements-web", "hr-training-web", "payroll-web",
        "idcard-web", "records-archive-web", "admin-logistics-web", "it-infra-web", "dev-analytics-web", "compliance-web",
        "auth-directory-web", "file-storage-web"
    ];

    private static EvidenceRecorder Ops069Recorder(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"ops069-{key}-{Guid.NewGuid():N}",
            Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan69", "vps"))
        {
            ScenarioKey = key
        };
        recorder.WriteMetadata(scenario, "the server's operator (SSH, read-only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check runs against the demo server only.");
        return recorder;
    }

    [SkippableFact]
    public void AC_OPS_69_vps_the_applications_connect_as_their_app_roles_under_the_least_privilege_posture()
    {
        var r = Ops069Recorder("roles", "Demo server: HRM_DB_POSTURE=least-privilege, every service with it and running, application connections of *_app roles only");
        Assert.Equal("least-privilege", EnvValue("HRM_DB_POSTURE"));
        var postures = new Dictionary<string, string>();
        foreach (var service in Ops069Services.Where(s => s != "hr-gateway"))
        {
            var container = ContainerOf(service);
            Assert.False(string.IsNullOrEmpty(container), $"{service} is not running");
            postures[service] = Sh($"docker exec {container} printenv Deployment__DbPosture").Output.Trim();
        }

        var users = Sql("postgres",
            "select coalesce(string_agg(distinct usename || '@' || datname, ',' order by usename || '@' || datname), '') from pg_stat_activity " +
            "where backend_type = 'client backend' and datname not in ('postgres', 'keycloak_db') and datname is not null and usename is not null and application_name <> 'psql'")
            .SingleOrDefault() ?? "";
        var pairs = users.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var foreign = pairs.Where(p => !p.Split('@')[0].EndsWith("_app", StringComparison.Ordinal) && !p.StartsWith("hrm_backup@", StringComparison.Ordinal)).ToList();
        r.WriteScenarioDbChecks(new { postures, connections = pairs, foreign });
        Assert.All(postures, p => Assert.Equal("least-privilege", p.Value));
        Assert.NotEmpty(pairs);
        Assert.True(foreign.Count == 0, "application connections not of a *_app role: " + string.Join(", ", foreign));
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_OPS_69_vps_the_readiness_script_says_ready()
    {
        var r = Ops069Recorder("readiness", "Demo server: scripts/ops069-rls-readiness.ps1 -Target hrm-vps -> READY");
        var report = Path.Combine(r.Folder, "readiness-demo.json");
        var (exit, stdout, stderr) = HRManagement.TestSupport.RepoScriptRunner.RunScript(
            Path.Combine(AcceptanceHarness.RepoRoot, "scripts", "ops069-rls-readiness.ps1"), $"-Target {SshHost} -OutFile \"{report}\"", 600_000);
        var output = stdout + stderr;
        var verdict = Regex.Matches(output, "^(READY|NOT READY)[^\r\n]*", RegexOptions.Multiline).Select(m => m.Value).ToList();
        r.WriteScenarioDbChecks(new { exit, verdict });
        Assert.True(exit == 0, string.Join('\n', verdict));
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_OPS_69_vps_careers_lists_the_published_postings()
    {
        var r = Ops069Recorder("careers", "Demo server: /careers lists the published postings (the public read under row-level security)");
        var published = Sql("hr_core_db",
            "select p.\"Id\"::text from \"PublicJobPostings\" p left join \"RecruitmentRequisitions\" q on q.\"Id\" = p.\"RequisitionId\" " +
            "where p.\"IsPublished\" and (p.\"ClosingDate\" is null or p.\"ClosingDate\" >= (now() at time zone 'UTC')::date) " +
            "and (p.\"RequisitionId\" is null or (q.\"Status\" = 'Published' and q.\"PublishingChannel\" in ('PublicOnly', 'Both'))) " +
            "order by p.\"CreatedAt\" desc limit 20");
        using var client = NewClient(new CookieContainer());
        using var page = await client.GetAsync($"https://{AppDomain}/careers");
        var html = await page.Content.ReadAsStringAsync();
        var listed = published.Where(id => html.Contains(id, StringComparison.OrdinalIgnoreCase)).ToList();
        r.WriteScenarioDbChecks(new { status = (int)page.StatusCode, published = published.Length, listed = listed.Count });
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal(published.Length, listed.Count);
        r.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_OPS_69_vps_no_command_without_an_agency_and_no_file_waiting_for_its_scan()
    {
        var r = Ops069Recorder("counter", "Demo server: no service logged a command without an agency since it started; no file in PendingScan longer than a cycle");
        const string Marker = "ran with no agency and outside the public scope";
        var bySevice = new Dictionary<string, int>();
        foreach (var service in Ops069Services)
        {
            var container = ContainerOf(service);
            var count = Sh($"docker logs {container} 2>&1 | grep -c '{Marker}' || true").Output.Trim();
            bySevice[service] = int.TryParse(count, out var n) ? n : -1;
        }

        var pending = Sql("file_storage_db",
            "select count(*) from \"Files\" where \"ScanStatus\" = 'PendingScan' and \"UploadedAt\" < now() - interval '15 minutes'").SingleOrDefault() ?? "";
        r.WriteScenarioDbChecks(new { missingAgencyLines = bySevice, pendingScanOlderThan15Minutes = pending });
        Assert.All(bySevice, s => Assert.True(s.Value == 0, $"{s.Key}: {s.Value} command(s) without an agency"));
        Assert.Equal("0", pending);
        r.WriteResult("Pass");
    }
}
