using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-68 (§2, §3, §6, P-9, AC-V1T-68h) on the demo server, after its deploy. Four read-only checks — a signed-in demo user who names
/// another agency in <c>X-Tenant-ID</c> sees his own agency only and his audit row says why; no audit row holds a link's token; the
/// gateway's and File.Storage's logs since the deploy hold no link path with a token; the gateway takes the header from service
/// accounts only — and the picture tool's step (<c>scripts/vps/refresh-picture.ps1</c>), which writes nothing on the server. They add no
/// user and write nothing but the audit rows any request leaves. Evidence goes under <c>artifacts/plan68/vps</c>, never committed.
/// </summary>
[Trait("Plan", "68")]
public partial class AcOps36VpsBootTests
{
    private const string V1T68User = "e2e-hr-admin";
    private static readonly Guid V1T68OtherAgency = Guid.Parse("b0000001-0000-4000-8000-000000000001");

    private static EvidenceRecorder StartV1T68(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"v1t68-{key}-{Guid.NewGuid():N}", Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan68", "vps"))
        {
            ScenarioKey = key
        };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    /// <summary>The tag the demo runs, read from the gateway's image.</summary>
    private static string V1T68RunningTag()
    {
        var (_, image) = Sh($"docker inspect -f '{{{{.Config.Image}}}}' {ContainerOf("hr-gateway")}");
        return image.Trim().Split(':')[^1];
    }

    /// <summary>When the running gateway started: the logs read "since the deploy" from it.</summary>
    private static string V1T68GatewayStartedAt()
    {
        var (_, started) = Sh($"docker inspect -f '{{{{.State.StartedAt}}}}' {ContainerOf("hr-gateway")}");
        return started.Trim();
    }

    [SkippableFact]
    public async Task AC_V1T_68_vps_a_user_who_names_another_agency_in_the_header_sees_his_own_and_the_audit_says_why()
    {
        var recorder = StartV1T68("tenant-header",
            "Demo server: e2e-hr-admin sends X-Tenant-ID of another agency on the employees lookup API; he sees his own agency only, and the gateway's " +
            "audit row of the request carries client-tenant-header-ignored (the header's value is not stored)");
        var own = Sql("keycloak_db",
            "select a.value from user_attribute a join user_entity u on u.id = a.user_id join realm r on r.id = u.realm_id " +
            $"where r.name = 'hrmanagement' and u.username = '{V1T68User}' and a.name = 'tenant_id'").Single();
        var (client, _) = await SignInAsync(V1T68User, DemoPassword(), "/ui/hr-core/");
        using var _client = client;
        var correlation = "v1t68-" + Guid.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{AppDomain}/api/hr-core/api/lookup/employees?page=1&pageSize=50");
        request.Headers.TryAddWithoutValidation(TenantIdMiddleware.HeaderName, V1T68OtherAgency.ToString("D"));
        request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, correlation);
        using var answer = await client.SendAsync(request);
        var body = await answer.Content.ReadAsStringAsync();
        recorder.CaptureHttp("employees-with-another-agency", "GET", "/api/hr-core/api/lookup/employees?page=1&pageSize=50", (int)answer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        // Every employee the answer names is of his own agency (the lookup's items carry no tenant: read them back by id).
        var ids = System.Text.RegularExpressions.Regex.Matches(body, "\"id\"\\s*:\\s*\"(?<id>[0-9a-fA-F-]{36})\"").Select(m => m.Groups["id"].Value).Distinct().Take(50).ToList();
        var tenants = ids.Count == 0 ? [] : Sql("hr_core_db",
            $"select distinct \"TenantId\"::text from \"Employees\" where \"Id\" in ({string.Join(",", ids.Select(i => $"'{i}'"))})").ToList();

        // The gateway writes its audit row after the answer: read it again within a window.
        string[] audit = [];
        for (var attempt = 0; attempt < 12 && audit.Length == 0; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            audit = Sql("gateway_audit_db",
                $"select coalesce(\"Reason\", '') || '|' || coalesce(\"TenantId\"::text, '') || '|' || \"Path\" from gateway_audit_entries where \"CorrelationId\" = '{correlation}'");
        }
        var stored = Sql("gateway_audit_db",
            $"select count(*) from gateway_audit_entries where \"CorrelationId\" = '{correlation}' and (\"QueryString\" like '%{V1T68OtherAgency:D}%' or \"Path\" like '%{V1T68OtherAgency:D}%')").Single();
        recorder.WriteScenarioDbChecks(new { own, employeesListed = ids.Count, tenants, audit, headerValueStored = stored });

        Assert.NotEmpty(ids);
        Assert.Equal([own], tenants);
        var row = Assert.Single(audit).Split('|');
        Assert.Equal(TenantResolution.ClientHeaderIgnoredReason, row[0]);
        Assert.Equal(own, row[1]);
        Assert.Equal("0", stored);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_V1T_68_vps_no_audit_row_and_no_log_since_the_deploy_holds_a_link_token()
    {
        var recorder = StartV1T68("link-token",
            "Demo server: no row of gateway_audit_entries or security_audit_events holds a File.Storage link's token (the migration scrubbed " +
            "the old ones); the gateway's and File.Storage's logs since the gateway started hold no link path with a token");
        const string withToken = "'/api/files/links(/|%2[fF])[^/?#[:space:]]+'";
        var auditRows = Sql("gateway_audit_db",
            $"select count(*) from gateway_audit_entries where \"Path\" ~* {withToken} and \"Path\" !~* '/api/files/links(/|%2[fF])\\[redacted\\]'").Single();
        var redactedRows = Sql("gateway_audit_db",
            "select count(*) from gateway_audit_entries where \"Path\" ~* '/api/files/links(/|%2[fF])\\[redacted\\]'").Single();
        var securityRows = Sql("gateway_audit_db",
            $"select count(*) from security_audit_events where \"Resource\" ~* {withToken} and \"Resource\" !~* '/api/files/links(/|%2[fF])\\[redacted\\]'").Single();
        var migration = Sql("gateway_audit_db",
            "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" = '20261208130000_PLAN68_RedactLinkTokensInAuditPaths'").Single();
        var since = V1T68GatewayStartedAt();
        var logs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var service in new[] { "hr-gateway", "file-storage-web", "edge" })
        {
            var (_, count) = Sh($"docker logs --since {Q(since)} {ContainerOf(service)} 2>&1 | grep -ciE '/api/files/links(/|%2f)[^[/?# \"]' || true");
            logs[service] = count.Trim();
        }
        recorder.WriteScenarioDbChecks(new { since, migration, auditRowsWithAToken = auditRows, redactedRows, securityRowsWithAToken = securityRows, logLinesWithAToken = logs });

        Assert.Equal("1", migration);
        Assert.Equal("0", auditRows);
        Assert.Equal("0", securityRows);
        Assert.All(logs, l => Assert.True(l.Value == "0", $"{l.Key}: {l.Value} log line(s) since {since} hold a link path with a token"));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_V1T_68_vps_the_gateway_takes_the_tenant_header_from_service_accounts_only()
    {
        var recorder = StartV1T68("gateway-setting",
            "Demo server: the gateway's settings say TenantResolution:AcceptHeaderFrom = ServiceAccountsOnly and nothing overrides it; its " +
            "start-up guard (Production) holds it");
        var gateway = ContainerOf("hr-gateway");
        var (_, environment) = Sh($"docker exec {gateway} printenv TenantResolution__AcceptHeaderFrom || true");
        var (_, settings) = Sh($"docker exec {gateway} sh -c 'grep -o \"\\\"AcceptHeaderFrom\\\": *\\\"[A-Za-z]*\\\"\" /app/appsettings.json' || true");
        var (_, aspnet) = Sh($"docker exec {gateway} printenv ASPNETCORE_ENVIRONMENT || true");
        recorder.WriteScenarioDbChecks(new { environmentOverride = environment.Trim(), settings = settings.Trim(), aspnetEnvironment = aspnet.Trim() });

        Assert.True(string.IsNullOrWhiteSpace(environment) || environment.Trim() == "ServiceAccountsOnly", $"overridden: {environment.Trim()}");
        Assert.Contains("ServiceAccountsOnly", settings, StringComparison.Ordinal);
        Assert.Equal("Production", aspnet.Trim());
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the picture tool's step

    /// <summary>The tables of the picture, per database: "name|count|md5 of the rows".</summary>
    private static readonly string[] V1T68PictureDatabases =
    [
        "hr_core_db", "hr_contracts_db", "hr_movements_db", "payroll_db", "idcard_db", "admin_db", "compliance_db", "file_storage_db",
        "auth_directory_db", "hr_health_db", "hr_training_db", "records_archive_db", "it_infra_db", "analytics_db", "gateway_audit_db", "keycloak_db"
    ];

    /// <summary>
    /// PLAN-68 (P-9): the step of <c>scripts/vps/refresh-picture.ps1</c>, run only by it (<c>VPS_PICTURE_DIR</c> set): it reads the demo,
    /// read-only, and writes there <c>picture.env</c> (every stored value the server checks compare with, by the checks' own
    /// expressions), <c>tables.json</c> (each table's count and checksum) and <c>declared.json</c> (what each check declares it writes).
    /// </summary>
    [SkippableFact]
    public async Task Picture_tool_reads_the_demo_for_the_server_checks()
    {
        var recorder = StartV1T68("picture", "The picture tool's step: the demo's stored values, tables and declarations, read-only");
        var dir = Environment.GetEnvironmentVariable("VPS_PICTURE_DIR");
        AcceptanceGate.RequireData(recorder, !string.IsNullOrWhiteSpace(dir), "يشغّلها أداة الصورة",
            "Run by scripts/vps/refresh-picture.ps1 (VPS_PICTURE_DIR): the picture tool's step, not a check of its own.");
        Directory.CreateDirectory(dir!);

        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        // The *_VPS_TAG values are the tag the checks expect of the server: the one about to be deployed when the baseline is taken
        // before a deploy (refresh-picture.ps1 -Baseline -DeployTag), the running one for a later reading.
        var runningTag = V1T68RunningTag();
        var tag = Environment.GetEnvironmentVariable("VPS_PICTURE_DEPLOY_TAG") is { Length: > 0 } deploying ? deploying : runningTag;
        foreach (var plan in new[] { "PAY059", "SEP060", "SEP061", "SEP062", "SEP063", "SEP064" })
            values[$"{plan}_VPS_TAG"] = tag;
        values["PAY054_VPS_VERSIONS_MD5"] = Pay54Versions().Split('|')[^1];
        values["PAY054_VPS_DECISIONS"] = Pay54Decisions();
        values["PAY054_VPS_INPUTS"] = string.Join("|", Pay54Inputs().Split('|').Select(kind => kind.Split(':')[0]));
        var profiles = Pay55Profiles().Split('~');
        values["PAY055_VPS_PROFILES_MD5"] = profiles[1];
        values["PAY055_VPS_PROFILES_AMOUNTS_MD5"] = profiles[2];
        values["PAY056_VPS_LINES_MD5"] = Pay56One("select " + Pay56DemoLinesSql()).Split(':')[1];
        values["PAY056_VPS_RUNS"] = Pay56RunsPicture(Pay56DemoRuns());
        foreach (var (key, value) in Pay58Picture())
        {
            values[$"PAY058_VPS_{key}"] = value;
            values[$"PAY059_VPS_{key}"] = value;
        }
        values["LVA057_VPS_LEAVE_MADE"] = Lva57LeaveMade();
        var (attendance, runs, lines) = Lva57DemoData();
        values["LVA057_VPS_ATTENDANCE_MD5"] = attendance.Split(':')[^1];
        values["LVA057_VPS_RUNS_MD5"] = runs.Split(':')[^1];
        values["LVA057_VPS_LINES_MD5"] = lines.Split(':')[^1];
        values["SEP060_VPS_STATUSES"] = string.Join(";", Sep60Statuses());
        values["SEP060_VPS_LINKED"] = Sep60Linked();
        values["SEP060_VPS_CONTRACTS"] = string.Join(";", Sep60ContractsByStatus());
        values["SEP060_VPS_EMPLOYEES"] = string.Join(";", Sep60EmployeesByStatus());
        foreach (var (key, value) in Sep60Payroll())
            values[$"SEP060_VPS_{key}"] = value;
        values["SEP061_VPS_EMPTY"] = Sep61CancelledEmpty();
        values["SEP061_VPS_DEACTIVATIONS"] = (await V1T68DeactivationsAsync()).ToString(System.Globalization.CultureInfo.InvariantCulture);
        values["SEP062_VPS_REALM_ENABLED"] = Sep62Keycloak($"select count(*) from user_entity where realm_id = {Sep62RealmId} and enabled and service_account_client_link is null");

        var takenAt = DateTime.UtcNow.ToString("o");
        var env = new StringBuilder($"# PLAN-68 picture of the demo server, {takenAt}, running {runningTag}, expected tag {tag} (scripts/vps/refresh-picture.ps1; read-only)\n");
        foreach (var (key, value) in values)
            env.Append(key).Append('=').Append(value).Append('\n');
        await File.WriteAllTextAsync(Path.Combine(dir!, "picture.env"), env.ToString());

        var tables = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var database in V1T68PictureDatabases)
            foreach (var line in V1T68Tables(database))
            {
                var cells = line.Split('|');
                if (cells.Length == 3)
                    tables[$"{database}.{cells[0]}"] = $"{cells[1]}|{cells[2]}";
            }
        await File.WriteAllTextAsync(Path.Combine(dir!, "tables.json"),
            JsonSerializer.Serialize(new { takenAtUtc = takenAt, runningTag, expectedTag = tag, tables }, new JsonSerializerOptions { WriteIndented = true }));

        var declared = typeof(AcOps36VpsBootTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Select(m => (Method: m, Writes: m.GetCustomAttribute<VpsWritesAttribute>()))
            .Where(x => x.Writes is not null)
            .Select(x => new { check = x.Method.Name, kind = x.Writes!.Kind.ToString(), scope = x.Writes.Scope, tables = x.Writes.Tables })
            .OrderBy(x => x.check, StringComparer.Ordinal)
            .ToList();
        await File.WriteAllTextAsync(Path.Combine(dir!, "declared.json"), JsonSerializer.Serialize(declared, new JsonSerializerOptions { WriteIndented = true }));

        Assert.True(tables.Count > 100, $"only {tables.Count} tables read");
        Assert.NotEmpty(declared);
        Assert.All(values, v => Assert.False(string.IsNullOrWhiteSpace(v.Value), $"{v.Key} has no value"));
        recorder.WriteScenarioDbChecks(new { runningTag, expectedTag = tag, values = values.Count, tables = tables.Count, declarations = declared.Count });
        recorder.WriteResult("Pass");
    }

    /// <summary>Each public table of a database: its name, its row count and the md5 of its rows (as text, ordered), read-only.</summary>
    private static IEnumerable<string> V1T68Tables(string database)
    {
        var pg = ContainerOf("postgresql");
        const string script = """
            select format('select %L, count(*), md5(coalesce(string_agg(t::text, %L order by t::text), %L)) from %I.%I t', tablename, '|', '', schemaname, tablename)
            from pg_tables where schemaname = 'public' order by tablename \gexec
            """;
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(script));
        var (code, output) = Sh($"echo {encoded} | base64 -d | docker exec -i {pg} sh -c {Q($"psql -U \"$POSTGRES_USER\" -d {database} -tA -F '|' -f -")}", 600_000);
        return code == 0 ? output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
    }

    /// <summary>The profiles a dismissal closed, as AC-SEP-61's listing counts them (a GET, read-only).</summary>
    private static async Task<int> V1T68DeactivationsAsync()
    {
        var (approver, _) = await SignInAsync(Sep61PayrollApprover, DemoPassword(), "/ui/payroll/");
        using var _approver = approver;
        using var answer = await approver.GetAsync($"https://{AppDomain}/ui/payroll/api/payroll/disciplinary-deactivations");
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        return doc.RootElement.GetArrayLength();
    }
}
