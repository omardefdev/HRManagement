using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-77 (P-9, P-12) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only</b>: the
/// IDA077 migration is recorded and its two unique indexes exist; no employee holds two active cards and no serial repeats in an agency; no
/// card lacks an expiry and no active card expired more than two days ago (the expiry job runs daily); the card office's home page loads. No
/// check issues, revokes, delivers or replaces anything, and none decides. Evidence under <c>artifacts/plan77/vps</c>, never committed.
/// </summary>
[Trait("Plan", "77")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Ida77CardOfficer = "e2e-idcard-maker";
    private static readonly string Ida77Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan77", "vps");

    private static EvidenceRecorder StartIda77(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"ida77-{key}-{Guid.NewGuid():N}", Ida77Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_IDA_77_vps_the_migration_is_recorded_and_the_two_unique_indexes_exist()
    {
        var recorder = StartIda77("migration", "Demo server: IDA077_CardUniqueness is recorded in idcard_db; UX_IssuedCards_OneActivePerEmployee (partial, Status = 0) and UX_IssuedCards_Serial are unique indexes of IssuedCards; the table keeps forced row security");
        var migration = Sql("idcard_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%IDA077_CardUniqueness'").Single();
        var indexes = Sql("idcard_db",
            "select coalesce(string_agg(i.relname || ':' || x.indisunique::text || ':' || (x.indpred is not null)::text, ',' order by i.relname), 'none') " +
            "from pg_index x join pg_class i on i.oid = x.indexrelid join pg_class t on t.oid = x.indrelid " +
            "where t.relname = 'IssuedCards' and i.relname in ('UX_IssuedCards_OneActivePerEmployee', 'UX_IssuedCards_Serial')").Single();
        var forced = Sql("idcard_db", "select (relrowsecurity and relforcerowsecurity)::text from pg_class where relname = 'IssuedCards'").Single();
        recorder.WriteScenarioDbChecks(new { migration, indexes, forced });
        Assert.Equal("1", migration);
        Assert.Equal("UX_IssuedCards_OneActivePerEmployee:true:true,UX_IssuedCards_Serial:true:false", indexes);
        Assert.Equal("true", forced);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_IDA_77_vps_no_employee_holds_two_active_cards_and_no_serial_repeats_in_an_agency()
    {
        var recorder = StartIda77("uniqueness", "Demo server, read: no employee holds more than one active card in an agency, and no serial repeats in an agency");
        var doubled = Sql("idcard_db",
            "select count(*) from (select 1 from \"IssuedCards\" where \"Status\" = 0 group by \"TenantId\", \"EmployeeId\" having count(*) > 1) d").Single();
        var serials = Sql("idcard_db",
            "select count(*) from (select 1 from \"IssuedCards\" group by \"TenantId\", \"SerialNumber\" having count(*) > 1) d").Single();
        var revokedAsDuplicates = Sql("idcard_db", "select count(*) from \"IssuedCards\" where \"RevocationReasonCode\" = 'duplicate-active'").Single();
        recorder.WriteScenarioDbChecks(new { doubled, serials, revokedAsDuplicates });
        Assert.Equal(["0", "0"], [doubled, serials]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_IDA_77_vps_every_card_has_an_expiry_and_no_active_card_is_long_past_it()
    {
        var recorder = StartIda77("expiry", "Demo server, read: no card lacks an expiry, and no active card's last day passed more than two days ago (Damascus's day; the expiry job runs daily)");
        var missing = Sql("idcard_db", "select count(*) from \"IssuedCards\" where \"ExpiresAt\" is null").Single();
        var stale = Sql("idcard_db",
            "select count(*) from \"IssuedCards\" where \"Status\" = 0 and \"ExpiresAt\" < (now() at time zone 'Asia/Damascus')::date - 2").Single();
        recorder.WriteScenarioDbChecks(new { missing, stale });
        Assert.Equal(["0", "0"], [missing, stale]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_IDA_77_vps_the_card_offices_home_page_loads()
    {
        var recorder = StartIda77("home", $"Demo server: {Ida77CardOfficer} opens the card office's home page; it lists the open urgent reports");
        var (client, _) = await SignInAsync(Ida77CardOfficer, DemoPassword(), "/ui/idcard/Home/Index");
        int status;
        bool listed;
        using (client)
        {
            using var page = await client.GetAsync($"https://{AppDomain}/ui/idcard/Home/Index");
            var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
            status = (int)page.StatusCode;
            listed = html.Contains("بلاغات الإبطال العاجل المفتوحة", StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        }

        recorder.WriteScenarioDbChecks(new { status, listed });
        Assert.True(listed, "The card office's home page does not show the urgent reports' list.");
        recorder.WriteResult("Pass");
    }
}
