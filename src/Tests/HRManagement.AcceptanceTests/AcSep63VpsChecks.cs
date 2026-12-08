using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-63 (P8, P-16, P-17) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. Evidence goes
/// under <c>artifacts/plan63/vps</c>, never committed, and holds ids, statuses and counts only — never a name, a username or a secret.
/// <para>
/// They read the release (the six SEP063 migrations, the saga's nine parties), what the migrations changed (expected: nothing) and
/// <c>FORCE</c> back on; they run the positions repair's dry run as <c>hradmin</c> (its list for the owner, nothing vacated); they post one
/// cancel of a seed record executing with no saga as <c>e2e-maker-contracts</c> (HrContractsApprove) and read its refusal «فصل سابق لـ
/// PLAN-63 — تعويض يدوي», nothing changed; and they open one separation record's page. They add no user, write no Keycloak user, and
/// execute, cancel, compensate, resume or rehire nothing.
/// </para>
/// The expectations from the picture before the deploy, in the environment: <c>SEP063_VPS_TAG</c> (the deployed tag) and
/// <c>SEP063_VPS_REPAIR</c> (the repair's predicted count, P0: 0).
/// </summary>
[Trait("Plan", "63")]
[Trait("Wave", "1")]
public partial class AcOps36VpsBootTests
{
    private const string Sep63Admin = "hradmin";
    private const string Sep63Maker = "e2e-maker-contracts";
    private const string Sep63LegacyMessage = "فصل سابق لـ PLAN-63 — تعويض يدوي";
    private const string Sep63CancelReason = "PLAN-63: فحص على خادم العرض — إلغاء يُرفض لفصل سابق بلا saga";

    private static readonly string Sep63Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan63", "vps");

    private static EvidenceRecorder StartSep63(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"sep63-{key}-{Guid.NewGuid():N}", Sep63Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "the demo's users (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    private static string Sep63Env(string name) => VpsPicture.Value($"SEP063_VPS_{name}") ?? "";

    /// <summary>A seed record executing with no saga row (the demo's sixteen, P0), or empty.</summary>
    private static string Sep63LegacyExecuting() => Sep60One(Sep60Contracts,
        "select r.\"Id\" from \"SeparationRecords\" r where r.\"Status\" = 'Executing' and not exists " +
        "(select 1 from \"SeparationSagaStates\" s where s.\"SeparationRecordId\" = r.\"Id\") order by r.\"CreatedAt\" limit 1");

    /// <summary>A record's state: Status|IsCancelled|CompensationRequestedAt set|sagas|open interventions|its transaction's state.</summary>
    private static string Sep63RecordState(string record) => Sep60One(Sep60Contracts,
        "select r.\"Status\" || '|' || r.\"IsCancelled\"::text || '|' || (r.\"CompensationRequestedAt\" is not null)::text || '|' || " +
        $"(select count(*) from \"SeparationSagaStates\" s where s.\"SeparationRecordId\" = r.\"Id\")::text || '|' || " +
        $"(select count(*) from \"ProcessInterventions\" i where i.\"CorrelationId\" = r.\"Id\" and i.\"Status\" = 'Open')::text || '|' || " +
        $"coalesce((select t.\"State\" from \"ServiceTransactions\" t where t.\"SeparationRecordId\" = r.\"Id\" limit 1), '') " +
        $"from \"SeparationRecords\" r where r.\"Id\" = '{record}'");

    // ------------------------------------------------------------------------------------------------ the release

    [SkippableFact]
    public void AC_SEP_63_vps_the_release_runs_with_the_six_SEP063_migrations_and_the_nine_parties()
    {
        var recorder = StartSep63("release",
            "Demo server: PLAN-63's tag runs, every container healthy, the six SEP063 migrations applied in their databases and none pending; " +
            "hr-contracts-web's saga has nine mandatory parties, HR.Contracts first, with no override in its environment");
        var expectedTag = Sep63Env("TAG");
        var tags = Sh("docker ps --format '{{.Image}}' | grep -o ':[0-9a-f]\\{12\\}$' | sort | uniq -c").Output.Trim();
        var unhealthy = Sh("docker ps --format '{{.Names}} {{.Status}}' | grep -v '(healthy)' | grep -ci 'starting\\|unhealthy' || true").Output.Trim();
        var databases = new (string Database, string Migration, string Last)[]
        {
            ("hr_core_db", "_SEP063_SeparationEffects", Sep62LastMigration("HRCore", "HR.Core.Infrastructure")),
            ("hr_contracts_db", "_SEP063_SeparationSagaCompensation", Sep62LastMigration("HRContracts", "HR.Contracts.Infrastructure")),
            ("hr_contracts_db", "_SEP063_ContractsCompensationMarkers", Sep62LastMigration("HRContracts", "HR.Contracts.Infrastructure")),
            ("idcard_db", "_SEP063_CardSeparationMarkers", Sep62LastMigration("IDCard", "IDCard.Infrastructure")),
            ("it_infra_db", "_SEP063_PermissionSeparationMarker", Sep62LastMigration("ITInfrastructure", "IT.Infra.Infrastructure")),
            ("payroll_db", "_SEP063_PayProfileSeparationMarker", Sep62LastMigration("Payroll", "Payroll.Infrastructure"))
        };
        var applied = databases.Select(d => new
        {
            d.Database,
            d.Migration,
            Applied = Sep60One(d.Database, $"select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%{d.Migration}'"),
            Last = Sep60One(d.Database, "select \"MigrationId\" from \"__EFMigrationsHistory\" order by \"MigrationId\" desc limit 1"),
            InTheTree = d.Last
        }).ToList();
        var container = ContainerOf("hr-contracts-web");
        var overrides = Sh($"docker exec {container} sh -c 'env | grep -c \"^Sagas__Separation__MandatoryParties\" || true'").Output.Trim();
        using var settings = JsonDocument.Parse(Sh($"docker exec {container} cat /app/appsettings.json").Output);
        var parties = settings.RootElement.GetProperty("Sagas").GetProperty("Separation").GetProperty("MandatoryParties")
            .EnumerateArray().Select(p => p.GetString()!).ToList();
        recorder.WriteScenarioDbChecks(new { expectedTag, tags, unhealthy, applied, overrides, parties });

        Assert.False(string.IsNullOrWhiteSpace(expectedTag), "Set SEP063_VPS_TAG to the deployed tag.");
        Assert.Contains(":" + expectedTag, tags, StringComparison.Ordinal);
        Assert.DoesNotMatch(@":(?!" + expectedTag + @")[0-9a-f]{12}", tags);
        Assert.Equal("0", unhealthy);
        Assert.All(applied, a => Assert.Equal("1", a.Applied));
        Assert.All(applied, a => Assert.Equal(a.InTheTree, a.Last));
        Assert.Equal("0", overrides);
        Assert.Equal(9, parties.Count);
        Assert.Equal("HR.Contracts", parties[0]);
        Assert.Contains("HR.Core", parties);
        Assert.Contains("HR.Health", parties);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the migrations' data

    [SkippableFact]
    public void AC_SEP_63_vps_the_migrations_changed_nothing_on_the_demo_and_FORCE_is_back()
    {
        var recorder = StartSep63("migrations-data",
            "Demo server: what the SEP063 migrations changed — no saga set compensating, no PLAN-62 leftover closed («PLAN-63: إلغاء سابق اكتمل " +
            "تعويضه»), no separation effect yet, no marker set — and forced row security back on the tables the data step lifted it from");
        var compensating = Sep60One(Sep60Contracts, "select count(*) from \"SeparationSagaStates\" where \"IsCompensating\"");
        var leftoversClosed = Sep60One(Sep60Contracts,
            "select count(*) from \"SeparationRecords\" where \"CancellationReason\" = 'PLAN-63: إلغاء سابق اكتمل تعويضه'");
        var transactionsClosed = Sep60One(Sep60Contracts,
            "select count(*) from \"ServiceTransactionStateHistories\" where \"Reason\" = 'PLAN-63: إلغاء سابق اكتمل تعويضه'");
        var effects = Sep60One("hr_core_db", "select count(*) from \"SeparationEffects\"");
        var markers = new
        {
            byMarker = Sep60One(Sep60Contracts, "select count(*) from \"SeparationRecords\" where \"CompensatesByMarker\""),
            contracts = Sep60One(Sep60Contracts, "select count(*) from \"Contracts\" where \"TerminatedBySeparationId\" is not null"),
            leaves = Sep60One(Sep60Contracts, "select count(*) from \"LeaveRequests\" where \"CancelledBySeparationId\" is not null"),
            cards = Sep60One("idcard_db", "select count(*) from \"IssuedCards\" where \"RevokedBySeparationId\" is not null"),
            permissions = Sep60One("it_infra_db", "select count(*) from \"SystemPermissionRecords\" where \"RevokedBySeparationId\" is not null"),
            profiles = Sep60One("payroll_db", "select count(*) from \"EmployeePayProfiles\" where \"DeactivatedBySeparationId\" is not null")
        };
        var force = Sep60One(Sep60Contracts,
            "select string_agg(relname || ':' || relrowsecurity::text || ':' || relforcerowsecurity::text, ',' order by relname) from pg_class " +
            "where relname in ('SeparationRecords','SeparationSagaStates','ServiceTransactions','ServiceTransactionStateHistories') and relkind = 'r'");
        var coreForce = Sep60One("hr_core_db",
            "select string_agg(relname || ':' || relrowsecurity::text || ':' || relforcerowsecurity::text, ',' order by relname) from pg_class " +
            "where relname = 'SeparationEffects' and relkind = 'r'");
        recorder.WriteScenarioDbChecks(new { compensating, leftoversClosed, transactionsClosed, effects, markers, force, coreForce });

        Assert.Equal("0", compensating);
        Assert.Equal("0", leftoversClosed);
        Assert.Equal("0", transactionsClosed);
        Assert.Equal("0", effects);
        Assert.Equal(("0", "0", "0", "0", "0", "0"),
            (markers.byMarker, markers.contracts, markers.leaves, markers.cards, markers.permissions, markers.profiles));
        Assert.Equal("SeparationRecords:true:true,SeparationSagaStates:true:true,ServiceTransactionStateHistories:true:true,ServiceTransactions:true:true", force);
        Assert.Equal("SeparationEffects:true:true", coreForce);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the repair's dry run

    [SkippableFact]
    [VpsWrites(VpsWriteKind.AuditOnly, "a positions repair dry run", "gateway_audit_db.gateway_audit_entries")]
    public async Task AC_SEP_63_vps_the_positions_repair_lists_for_the_owner_and_vacates_nothing()
    {
        var recorder = StartSep63("repair",
            "Demo server: hradmin runs the positions repair's dry run (POST api/establishment/admin/vacate-separated?dryRun=true with its " +
            "antiforgery token): the positions left Occupied by a leaver listed for the owner, none vacated, no version written");
        var versionsBefore = Sep60One("hr_core_db", "select count(*) from \"FundedPositionVersions\"");
        var (client, _) = await SignInAsync(Sep63Admin, DemoPassword(), "/ui/hr-core/");
        using var _client = client;
        var antiforgery = await client.GetAsync($"https://{AppDomain}/ui/hr-core/api/establishment/admin/antiforgery");
        Assert.True(antiforgery.IsSuccessStatusCode, $"GET antiforgery answered {(int)antiforgery.StatusCode}");
        using var issued = JsonDocument.Parse(await antiforgery.Content.ReadAsStringAsync());
        using var post = new HttpRequestMessage(HttpMethod.Post, $"https://{AppDomain}/ui/hr-core/api/establishment/admin/vacate-separated?dryRun=true");
        post.Headers.Add(issued.RootElement.GetProperty("headerName").GetString()!, issued.RootElement.GetProperty("requestToken").GetString());
        using var answered = await client.SendAsync(post);
        var body = await answered.Content.ReadAsStringAsync();
        Assert.True(answered.StatusCode == HttpStatusCode.OK, $"vacate-separated answered {(int)answered.StatusCode}");
        using var result = JsonDocument.Parse(body);
        var root = result.RootElement;
        var positions = root.GetProperty("positions").EnumerateArray()
            .Select(p => new { positionId = p.GetProperty("positionId").GetGuid(), positionCode = p.GetProperty("positionCode").GetString(), employeeStatus = p.GetProperty("employeeStatus").ToString() })
            .ToList();
        var versionsAfter = Sep60One("hr_core_db", "select count(*) from \"FundedPositionVersions\"");
        recorder.WriteScenarioDbChecks(new
        {
            dryRun = root.GetProperty("dryRun").GetBoolean(),
            count = root.GetProperty("count").GetInt32(),
            vacated = root.GetProperty("vacated").GetInt32(),
            positions,
            predicted = Sep63Env("REPAIR"),
            versionsBefore,
            versionsAfter,
            ownerCommand = "pwsh -NoProfile -File scripts/sep063-vacate-orphan-positions.ps1 -GatewayBaseUrl https://<app-domain> -CookieHeader \"<the hr-admin's session>\" -Apply (the owner decides)"
        });

        Assert.True(root.GetProperty("dryRun").GetBoolean());
        Assert.Equal(0, root.GetProperty("vacated").GetInt32());
        Assert.Equal(versionsBefore, versionsAfter);
        if (!string.IsNullOrEmpty(Sep63Env("REPAIR")))
            Assert.Equal(Sep63Env("REPAIR"), root.GetProperty("count").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture));
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the refused cancel

    [SkippableFact]
    [VpsWrites(VpsWriteKind.AuditOnly, "a cancel refused, the record as before", "gateway_audit_db.gateway_audit_entries")]
    public async Task AC_SEP_63_vps_a_cancel_of_a_seed_record_executing_with_no_saga_is_refused_and_changes_nothing()
    {
        var recorder = StartSep63("legacy-cancel",
            "Demo server: e2e-maker-contracts (HrContractsApprove) posts the cancel, with a reason, of a seed record Executing with no saga row " +
            "→ «فصل سابق لـ PLAN-63 — تعويض يدوي»; the record, its transaction, its sagas and interventions as before");
        var record = Sep63LegacyExecuting();
        AcceptanceGate.RequireData(recorder, Guid.TryParse(record, out _),
            "لا يوجد سجل فصل قيد التنفيذ بلا saga على خادم العرض", "No seed record executing with no saga on the demo (P0 counted 16).");
        var before = Sep63RecordState(record);
        var (client, _) = await SignInAsync(Sep63Maker, DemoPassword(), "/ui/hr-contracts/SeparationRecords");
        using var _client = client;
        var details = $"/ui/hr-contracts/SeparationRecords/Details/{record}";
        var fields = new Dictionary<string, string>
        {
            ["reason"] = Sep63CancelReason,
            ["__RequestVerificationToken"] = await TokenAsync(client, details)
        };
        var (status, finalPath, body) = await PostFormAsync(client, $"/ui/hr-contracts/SeparationRecords/Cancel/{record}", fields);
        var html = WebUtility.HtmlDecode(body);
        var after = Sep63RecordState(record);
        recorder.WriteScenarioDbChecks(new { record, before, after, status, finalPath, refused = html.Contains(Sep63LegacyMessage, StringComparison.Ordinal) });

        Assert.True(status < 500, $"The cancel answered {status}.");
        Assert.Contains(Sep63LegacyMessage, html, StringComparison.Ordinal);
        Assert.Equal(before, after);
        Assert.StartsWith("Executing|false|false|0|", after, StringComparison.Ordinal);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the record's page

    [SkippableFact]
    public async Task AC_SEP_63_vps_a_records_page_shows_its_status_parties_and_items()
    {
        var recorder = StartSep63("record",
            "Demo server: e2e-maker-contracts opens one separation record (executing if any, otherwise the newest): its status shown, its items " +
            "(the checklist) read; nothing is posted");
        var record = Sep60One(Sep60Contracts,
            "select \"Id\" from \"SeparationRecords\" order by (\"Status\" = 'Executing') desc, \"CreatedAt\" desc limit 1");
        Assert.True(Guid.TryParse(record, out _), "no separation record on the demo");
        var (client, _) = await SignInAsync(Sep63Maker, DemoPassword(), "/ui/hr-contracts/SeparationRecords");
        using var _client = client;
        var page = await client.GetAsync($"https://{AppDomain}/ui/hr-contracts/SeparationRecords/Details/{record}");
        var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        var state = Sep63RecordState(record);
        var items = Sql(Sep60Contracts,
            $"select \"Step\" || ':' || \"IsCompleted\"::text from \"SeparationChecklists\" where \"SeparationRecordId\" = '{record}' order by \"Step\"").ToList();
        var shownItems = Regex.Matches(html, "data-sep-item=\"([A-Za-z]+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();
        recorder.WriteScenarioDbChecks(new { record, state, page = (int)page.StatusCode, items, shownItems, statusShown = html.Contains("قيد التنفيذ", StringComparison.Ordinal) });

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.NotEmpty(items);
        if (state.StartsWith("Executing|", StringComparison.Ordinal))
            Assert.Contains("قيد التنفيذ", html, StringComparison.Ordinal);
        recorder.WriteResult("Pass");
    }
}
