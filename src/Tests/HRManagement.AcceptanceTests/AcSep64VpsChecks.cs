using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-64 (P8, P-16, P-17) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. Evidence goes
/// under <c>artifacts/plan64/vps</c>, never committed, and holds ids, statuses, counts and amounts only — never a name or a secret.
/// <para>
/// They read the release (the two SEP064 migrations), what the migrations' data steps changed against P0's prediction (the legacy v1
/// versions' interim rules, the seeded settlements made legacy, the older AdvanceFinalRecovery deductions marked or left) and FORCE back
/// on; each governing version and the rule each regime and type would use; the legacy settlements' pages as e2e-payroll-processor
/// («قديمة», no act offered) and <c>EndOfService/Create</c> and <c>MarkPaid</c> answering 404; and the legacy report, read-only, for the
/// owner. They add no user, and execute, approve, recalculate, request, pay, import, publish or change nothing.
/// </para>
/// The predictions, in the environment: <c>SEP064_VPS_TAG</c> (the deployed tag), <c>SEP064_VPS_RULES</c> (code:count of each legacy
/// version, P0: <c>LAW_50_2004:6,LAW_53_2021:2</c>), <c>SEP064_VPS_LEGACY</c> (the settlements made legacy, P0: 10) and
/// <c>SEP064_VPS_AFR</c> (the AdvanceFinalRecovery deductions, P0: 0).
/// </summary>
[Trait("Plan", "64")]
[Trait("Wave", "1")]
public partial class AcOps36VpsBootTests
{
    private const string Sep64Processor = "e2e-payroll-processor";
    private static readonly string Sep64Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan64", "vps");
    private static readonly string[] Sep64ForcedTables =
        ["PayrollConfigurations", "EndOfServiceSettlements", "DeductionRecords", "EosRules", "EndOfServiceSettlementLines", "EmployeeReceivables", "SeparationClearanceStates"];

    private static EvidenceRecorder StartSep64(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"sep64-{key}-{Guid.NewGuid():N}", Sep64Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "the demo's users (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    private static string Sep64Env(string name, string fallback) =>
        VpsPicture.Value($"SEP064_VPS_{name}") is { Length: > 0 } value ? value : fallback;

    private static string Sep64Payroll(string sql) => Sep60One("payroll_db", sql);

    /// <summary>The settlements' rows, as JSON in id order: «nothing moved» on the pages is this checksum before and after.</summary>
    private static string Sep64SettlementsChecksum() =>
        Sep64Payroll("select count(*) || ':' || md5(coalesce(string_agg(to_jsonb(t)::text, '|' order by t.\"Id\"), '')) from \"EndOfServiceSettlements\" t");

    // ------------------------------------------------------------------------------------------------ the release

    [SkippableFact]
    public void AC_SEP_64_vps_the_release_runs_with_the_two_SEP064_migrations()
    {
        var recorder = StartSep64("release",
            "Demo server: PLAN-64's tag runs, every container healthy, SEP064_SettlementGovernance in payroll_db and " +
            "SEP064_SeparationServiceSnapshot in hr_contracts_db applied, none pending");
        var expectedTag = Sep64Env("TAG", "");
        var tags = Sh("docker ps --format '{{.Image}}' | grep -o ':[0-9a-f]\\{12\\}$' | sort | uniq -c").Output.Trim();
        var unhealthy = Sh("docker ps --format '{{.Names}} {{.Status}}' | grep -v '(healthy)' | grep -ci 'starting\\|unhealthy' || true").Output.Trim();
        var databases = new (string Database, string Migration, string InTheTree)[]
        {
            ("payroll_db", "_SEP064_SettlementGovernance", Sep62LastMigration("Payroll", "Payroll.Infrastructure")),
            ("hr_contracts_db", "_SEP064_SeparationServiceSnapshot", Sep62LastMigration("HRContracts", "HR.Contracts.Infrastructure"))
        };
        var applied = databases.Select(d => new
        {
            d.Database,
            d.Migration,
            Applied = Sep60One(d.Database, $"select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%{d.Migration}'"),
            Last = Sep60One(d.Database, "select \"MigrationId\" from \"__EFMigrationsHistory\" order by \"MigrationId\" desc limit 1"),
            d.InTheTree
        }).ToList();
        recorder.WriteScenarioDbChecks(new { expectedTag, tags, unhealthy, applied });

        Assert.False(string.IsNullOrWhiteSpace(expectedTag), "Set SEP064_VPS_TAG to the deployed tag.");
        Assert.Contains(":" + expectedTag, tags, StringComparison.Ordinal);
        Assert.DoesNotMatch(@":(?!" + expectedTag + @")[0-9a-f]{12}", tags);
        Assert.Equal("0", unhealthy);
        Assert.All(applied, a => Assert.Equal("1", a.Applied));
        Assert.All(applied, a => Assert.Equal(a.InTheTree, a.Last));
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the migrations' data

    [SkippableFact]
    public void AC_SEP_64_vps_the_migrations_data_steps_changed_what_P0_predicted_and_FORCE_is_back()
    {
        var recorder = StartSep64("migrations-data",
            "Demo server: the legacy (v1) versions of LAW_50_2004 and LAW_53_2021 hold the packs' interim rules, no other version holds one; " +
            "every settlement older than PLAN-64 is legacy; the older AdvanceFinalRecovery deductions as P0 counted; FORCE back on");
        var rules = Sql("payroll_db",
                "select c.\"Code\" || ':' || c.\"VersionNumber\" || ':' || c.\"HashSchemaVersion\" || ':' || count(r.\"Id\") from \"PayrollConfigurations\" c " +
                "left join \"EosRules\" r on r.\"PayrollConfigurationId\" = c.\"Id\" group by c.\"Id\", c.\"Code\", c.\"VersionNumber\", c.\"HashSchemaVersion\" order by 1")
            .ToList();
        var interim = Sep64Payroll("select count(*) from \"EosRules\" where \"LegalStatus\" <> 'Interim' or \"InterimExceptionId\" is null");
        var settlements = Sep64Payroll("select count(*) || ':' || count(*) filter (where \"IsLegacy\") || ':' || count(*) filter (where \"InputsHash\" is null) from \"EndOfServiceSettlements\"");
        var afr = Sep64Payroll("select count(*) || ':' || count(\"SettledBySettlementId\") from \"DeductionRecords\" where \"DeductionType\" = 'AdvanceFinalRecovery'");
        var forced = Sep64ForcedTables.Select(t => $"{t}:{Sep64Payroll($"select relforcerowsecurity from pg_class where oid = '\"{t}\"'::regclass")}").ToList();
        var predictedRules = Sep64Env("RULES", "LAW_50_2004:6,LAW_53_2021:2").Split(',').Select(p => p.Split(':')).ToDictionary(p => p[0], p => p[1]);
        recorder.WriteScenarioDbChecks(new { rules, interim, settlements, afr, forced, predictedRules, predictedLegacy = Sep64Env("LEGACY", "10"), predictedAfr = Sep64Env("AFR", "0") });

        foreach (var row in rules)
        {
            var p = row.Split(':');
            // The migrations' data step: the legacy (schema 1) versions of the two laws hold their pack's interim rules, every other
            // version that existed then (schema 2) none. PLAN-65: a version imported after PLAN-64 (schema 3, fingerprint v3, e.g. the
            // CHK54 import an older server check makes on each run) carries its pack's rules by the import itself: exactly those of
            // the law its code starts with.
            var expected = p[2] == "1" && predictedRules.TryGetValue(p[0], out var n) ? n
                : p[2] == "3" ? predictedRules.Where(kv => p[0].StartsWith(kv.Key, StringComparison.Ordinal)).Select(kv => kv.Value).FirstOrDefault() ?? "0"
                : "0";
            Assert.True(p[3] == expected, $"{p[0]} v{p[1]} (schema {p[2]}) holds {p[3]} rules, not {expected}.");
        }

        Assert.Equal("0", interim);
        var s = settlements.Split(':');
        Assert.Equal((Sep64Env("LEGACY", "10"), s[0], s[0]), (s[1], s[1], s[2]));
        Assert.Equal(Sep64Env("AFR", "0"), afr.Split(':')[0]);
        Assert.All(forced, f => Assert.EndsWith(":t", f, StringComparison.Ordinal));
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the rules

    [SkippableFact]
    public void AC_SEP_64_vps_each_regime_and_type_finds_its_rule_in_the_version_governing_today()
    {
        var recorder = StartSep64("rules",
            "Demo server: the version governing today for LAW_50_2004 and LAW_53_2021 (PLAN-54's order) and the rule each service regime and " +
            "separation type would use (its own, else «*»): interim, with its exception and reference");
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var cases = new (string Payroll, string Regime, string Type)[]
        {
            ("LAW_50_2004", "law50", "Resignation"), ("LAW_50_2004", "law50", "Termination"), ("LAW_50_2004", "law50", "Death"),
            ("LAW_50_2004", "special_banking", "Retirement"), ("LAW_50_2004", "special_judiciary", "Death"),
            ("LAW_53_2021", "law53", "EndOfContract"), ("LAW_53_2021", "law53", "Death")
        };
        var found = new List<object>();
        foreach (var (payroll, regime, type) in cases)
        {
            var version = Sep64Payroll(
                "select c.\"Id\" || ':' || c.\"Code\" || ':' || c.\"VersionNumber\" from \"PayrollConfigurations\" c " +
                $"where c.\"PublicationStatus\" in ('Published','Superseded') and (c.\"RegimeCode\" = '{payroll}' or c.\"Code\" = '{payroll}') " +
                $"and c.\"EffectiveFrom\"::date <= '{today}' and (c.\"EffectiveTo\" is null or c.\"EffectiveTo\"::date >= '{today}') " +
                "order by (c.\"Code\" in (select a.\"Code\" from \"PayrollConfigurations\" a where a.\"TenantId\" = c.\"TenantId\" and a.\"IsActive\" and a.\"PublicationStatus\" = 'Published')) desc, " +
                "c.\"EffectiveFrom\" desc, c.\"VersionNumber\" desc, c.\"Code\", c.\"Id\" limit 1");
            Assert.False(string.IsNullOrEmpty(version), $"No version governs {payroll} today.");
            var versionId = version.Split(':')[0];
            var rule = Sep64Payroll(
                "select \"SeparationTypeCode\" || ':' || \"GratuityMode\" || ':' || \"PayeeKind\" || ':' || \"LegalStatus\" || ':' || coalesce(\"InterimExceptionId\",'') || ':' || coalesce(\"LegalSourceId\",'') " +
                $"from \"EosRules\" where \"PayrollConfigurationId\" = '{versionId}' and \"RegimeCode\" = '{regime}' and \"SeparationTypeCode\" in ('{type}','*') " +
                $"order by (\"SeparationTypeCode\" = '{type}') desc limit 1");
            found.Add(new { payroll, regime, type, version, rule });
            Assert.False(string.IsNullOrEmpty(rule), $"No rule for {regime}/{type} in {version}.");
            var r = rule.Split(':');
            Assert.Equal("Interim", r[3]);
            Assert.StartsWith("EX-STR2-", r[4], StringComparison.Ordinal);
            Assert.False(string.IsNullOrEmpty(r[5]));
            Assert.Equal(type == "Death" ? "1" : "0", r[2]);
        }

        recorder.WriteScenarioDbChecks(new { today, found });
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the pages

    [SkippableFact]
    [VpsWrites(VpsWriteKind.AuditOnly, "settlement writes refused (404)", "gateway_audit_db.gateway_audit_entries")]
    public async Task AC_SEP_64_vps_the_legacy_settlements_are_read_only_and_no_settlement_is_typed_or_marked_paid()
    {
        var recorder = StartSep64("pages",
            "Demo server: e2e-payroll-processor reads the settlements' list and one legacy settlement («قديمة», no approve, recalculate or " +
            "payment request offered); GET and POST EndOfService/Create and POST EndOfService/MarkPaid/{id} answer 404; nothing changes");
        var settlement = Sep64Payroll("select \"Id\" from \"EndOfServiceSettlements\" where \"IsLegacy\" order by \"CreatedAt\" limit 1");
        AcceptanceGate.RequireData(recorder, Guid.TryParse(settlement, out _), "لا تسوية قديمة على خادم العرض", "No legacy settlement on the demo (P0 counted 10).");
        var before = Sep64SettlementsChecksum();
        var (client, _) = await SignInAsync(Sep64Processor, DemoPassword(), "/ui/payroll/EndOfService");
        using var _client = client;
        var list = await client.GetAsync($"https://{AppDomain}/ui/payroll/EndOfService");
        var listHtml = WebUtility.HtmlDecode(await list.Content.ReadAsStringAsync());
        var details = await client.GetAsync($"https://{AppDomain}/ui/payroll/EndOfService/Details/{settlement}");
        var detailsHtml = WebUtility.HtmlDecode(await details.Content.ReadAsStringAsync());
        var createGet = await client.GetAsync($"https://{AppDomain}/ui/payroll/EndOfService/Create");
        var token = await TokenAsync(client, $"/ui/payroll/EndOfService/Details/{settlement}");
        var (createPost, _, _) = await PostFormAsync(client, "/ui/payroll/EndOfService/Create",
            new Dictionary<string, string> { ["NetSettlement"] = "1", ["__RequestVerificationToken"] = token });
        var (markPaid, _, _) = await PostFormAsync(client, $"/ui/payroll/EndOfService/MarkPaid/{settlement}",
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        var after = Sep64SettlementsChecksum();
        var offered = new[] { "eos-approve", "eos-recalculate", "eos-request-payment" }.Where(t => detailsHtml.Contains($"data-testid=\"{t}\"", StringComparison.Ordinal)).ToList();
        recorder.WriteScenarioDbChecks(new
        {
            settlement,
            list = (int)list.StatusCode,
            listShowsLegacy = listHtml.Contains("قديمة", StringComparison.Ordinal),
            details = (int)details.StatusCode,
            legacyBanner = detailsHtml.Contains("data-testid=\"eos-legacy\"", StringComparison.Ordinal),
            offered,
            createGet = (int)createGet.StatusCode,
            createPost,
            markPaid,
            before,
            after
        });

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (list.StatusCode, details.StatusCode));
        Assert.Contains("قديمة", listHtml, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"eos-legacy\"", detailsHtml, StringComparison.Ordinal);
        Assert.Empty(offered);
        Assert.Equal((404, 404, 404), ((int)createGet.StatusCode, createPost, markPaid));
        Assert.Equal(before, after);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the legacy report

    [SkippableFact]
    public async Task AC_SEP_64_vps_the_legacy_report_lists_the_older_settlements_for_the_owner()
    {
        var recorder = StartSep64("legacy-report",
            "Demo server: GET api/payroll/end-of-service/legacy-report as e2e-payroll-processor, and scripts/sep064-legacy-settlements-report.ps1 " +
            "with the session's cookie (by variable, never printed): the legacy settlements, the older AdvanceFinalRecovery deductions and " +
            "the open installments of employees with a legacy settlement, for the owner; nothing changes");
        var before = Sep64SettlementsChecksum();
        var (client, cookies) = await SignInAsync(Sep64Processor, DemoPassword(), "/ui/payroll/EndOfService");
        using var _client = client;
        var answer = await client.GetAsync($"https://{AppDomain}/ui/payroll/api/payroll/end-of-service/legacy-report");
        var body = await answer.Content.ReadAsStringAsync();
        Assert.True(answer.StatusCode == HttpStatusCode.OK, $"legacy-report answered {(int)answer.StatusCode}");
        using var report = JsonDocument.Parse(body);
        var counts = report.RootElement.GetProperty("counts");

        // The script, as the owner runs it: the cookie header in a variable of the child process only.
        Directory.CreateDirectory(Sep64Out);
        var start = new ProcessStartInfo("pwsh", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(AcceptanceHarness.RepoRoot, "scripts", "sep064-legacy-settlements-report.ps1"),
            "-BaseUrl", $"https://{AppDomain}", "-OutDir", Sep64Out])
        { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = AcceptanceHarness.RepoRoot };
        start.Environment["HRM_SESSION_COOKIE"] = cookies.GetCookieHeader(new Uri($"https://{AppDomain}/ui/payroll/"));
        using var script = Process.Start(start)!;
        var output = await script.StandardOutput.ReadToEndAsync();
        await script.WaitForExitAsync();
        var after = Sep64SettlementsChecksum();
        recorder.WriteScenarioDbChecks(new
        {
            counts = JsonSerializer.Deserialize<object>(counts.GetRawText()),
            legacySettlements = report.RootElement.GetProperty("legacySettlements").EnumerateArray()
                .Select(s => new { id = s.GetProperty("id").GetGuid(), status = s.GetProperty("status").GetString(), net = s.GetProperty("netSettlement").GetDecimal() }).ToList(),
            openInstallments = report.RootElement.GetProperty("openInstallments").GetArrayLength(),
            scriptExit = script.ExitCode,
            scriptOutput = output.Split('\n').Where(l => !l.StartsWith("CSV:", StringComparison.Ordinal)).ToList(),
            before,
            after
        });

        Assert.Equal(0, script.ExitCode);
        Assert.Equal(Sep64Env("LEGACY", "10"), counts.GetProperty("legacy").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(Sep64Env("AFR", "0"), counts.GetProperty("finalRecoveries").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(before, after);
        recorder.WriteResult("Pass");
    }
}
