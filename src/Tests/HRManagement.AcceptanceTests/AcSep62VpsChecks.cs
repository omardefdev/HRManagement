using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-62 (P8, P-17, P-18) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. Evidence goes
/// under <c>artifacts/plan62/vps</c>, never committed, and holds ids, statuses and counts only — never a name, a username or a secret.
/// <para>
/// They read the release, the four SEP062 migrations, the directory sync's readiness, and the live realm (the sync client's three roles,
/// the profile's attributes) from Keycloak's own database, read-only. They run the leavers' reconciliation once as <c>hradmin</c>
/// (P-17: it disables nothing on the demo — no inactive login there has a Keycloak user) and read the drift report's counts; and they open
/// one separation record's page: its «براءة الذمة» shown, with no action on it. They add no user, write no Keycloak user, and execute, hire,
/// assign, return or report nothing.
/// </para>
/// The expectations from the picture before the deploy, in the environment: <c>SEP062_VPS_TAG</c> (the deployed tag) and
/// <c>SEP062_VPS_REALM_ENABLED</c> (the realm's enabled users: the reconciliation leaves them as they were).
/// </summary>
[Trait("Plan", "62")]
[Trait("Wave", "1")]
public partial class AcOps36VpsBootTests
{
    private const string Sep62Admin = "hradmin";
    private const string Sep62Maker = "e2e-maker-contracts";
    private const string Sep62Realm = "hrmanagement";

    private static readonly string Sep62Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan62", "vps");

    private static EvidenceRecorder StartSep62(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"sep62-{key}-{Guid.NewGuid():N}", Sep62Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "the demo's users (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    private static string Sep62Env(string name) => VpsPicture.Value($"SEP062_VPS_{name}") ?? "";

    /// <summary>
    /// The last migration of a DbContext in the tree (the newest file name, Designer and snapshot excluded). PLAN-64: a migration's id
    /// starts with its timestamp; a helper beside the migrations (<c>Sep064SettlementGovernanceData.cs</c>) is no migration.
    /// </summary>
    private static string Sep62LastMigration(params string[] folder) =>
        Directory.GetFiles(Path.Combine([AcceptanceHarness.RepoRoot, "src", "Services", .. folder, "Migrations"]), "*.cs")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => n is not null && n.Length > 0 && char.IsAsciiDigit(n[0])
                        && !n.EndsWith(".Designer", StringComparison.Ordinal) && !n.EndsWith("ModelSnapshot", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Last()!;

    /// <summary>One value of Keycloak's database, read-only (the realm's tables; never a credential).</summary>
    private static string Sep62Keycloak(string sql) => Sql("keycloak_db", sql).SingleOrDefault() ?? "";

    private const string Sep62RealmId = "(select id from realm where name = 'hrmanagement')";

    // ------------------------------------------------------------------------------------------------ the release

    [SkippableFact]
    public void AC_SEP_62_vps_the_release_runs_with_the_four_SEP062_migrations_applied()
    {
        var recorder = StartSep62("release",
            "Demo server: PLAN-62's tag runs, every container healthy, the four SEP062 migrations applied in their databases and none pending");
        var expectedTag = Sep62Env("TAG");
        var tags = Sh("docker ps --format '{{.Image}}' | grep -o ':[0-9a-f]\\{12\\}$' | sort | uniq -c").Output.Trim();
        var unhealthy = Sh("docker ps --format '{{.Names}} {{.Status}}' | grep -v '(healthy)' | grep -ci 'starting\\|unhealthy' || true").Output.Trim();
        var databases = new (string Database, string Migration, string Last)[]
        {
            ("auth_directory_db", "_SEP062_IdentityLifecycle", Sep62LastMigration("AuthDirectory", "Auth.Directory.Infrastructure")),
            ("hr_contracts_db", "_SEP062_ClearanceItems", Sep62LastMigration("HRContracts", "HR.Contracts.Infrastructure")),
            ("admin_db", "_SEP062_AssetPendingSeparation", Sep62LastMigration("AdminLogistics", "Admin.Logistics.Infrastructure")),
            ("it_infra_db", "_SEP062_DevicePendingSeparation", Sep62LastMigration("ITInfrastructure", "IT.Infra.Infrastructure"))
        };
        var applied = databases.Select(d => new
        {
            d.Database,
            Applied = Sep60One(d.Database, $"select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%{d.Migration}'"),
            Last = Sep60One(d.Database, "select \"MigrationId\" from \"__EFMigrationsHistory\" order by \"MigrationId\" desc limit 1"),
            InTheTree = d.Last
        }).ToList();
        recorder.WriteScenarioDbChecks(new { expectedTag, tags, unhealthy, applied });

        Assert.False(string.IsNullOrWhiteSpace(expectedTag), "Set SEP062_VPS_TAG to the deployed tag.");
        Assert.Contains(":" + expectedTag, tags, StringComparison.Ordinal);
        Assert.DoesNotMatch(@":(?!" + expectedTag + @")[0-9a-f]{12}", tags);
        Assert.Equal("0", unhealthy);
        Assert.All(applied, a => Assert.Equal("1", a.Applied));
        Assert.All(applied, a => Assert.Equal(a.InTheTree, a.Last));
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the sync

    [SkippableFact]
    public void AC_SEP_62_vps_the_directory_sync_is_required_by_the_release_and_auth_directory_is_ready()
    {
        var recorder = StartSep62("sync",
            "Demo server: auth-directory-web runs as Production with no override of the sync (the release's appsettings.Production.json requires " +
            "it), /health/ready answers 200 with the sync's check, and no «not ready» line since the container started");
        var container = ContainerOf("auth-directory-web");
        var environment = Sh($"docker exec {container} printenv ASPNETCORE_ENVIRONMENT").Output.Trim();
        var overrides = Sh($"docker exec {container} sh -c 'env | grep -c \"^Keycloak__DirectorySync__\\(Enabled\\|Required\\)=\" || true'").Output.Trim();
        var settings = Sh($"docker exec {container} cat /app/appsettings.Production.json").Output;
        var ready = Sh($"docker exec {container} curl -s -o /dev/null -w '%{{http_code}}' http://localhost:8080/health/ready").Output.Trim();
        var notReady = Sh($"docker logs {container} 2>&1 | grep -c 'Keycloak directory sync not ready' || true").Output.Trim();
        using var production = JsonDocument.Parse(settings);
        var sync = production.RootElement.GetProperty("Keycloak").GetProperty("DirectorySync");
        var (enabled, required, client) = (sync.GetProperty("Enabled").GetBoolean(), sync.GetProperty("Required").GetBoolean(),
            sync.GetProperty("AdminClientId").GetString());
        recorder.WriteScenarioDbChecks(new { environment, overrides, enabled, required, client, ready, notReady });

        Assert.Equal("Production", environment);
        Assert.Equal("0", overrides);
        Assert.True(enabled && required, "appsettings.Production.json does not require the directory sync");
        Assert.Equal("directory-sync", client);
        Assert.Equal("200", ready);
        Assert.Equal("0", notReady);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the realm

    [SkippableFact]
    public void AC_SEP_62_vps_the_live_realm_gives_directory_sync_its_three_roles_and_the_profile_its_attributes()
    {
        var recorder = StartSep62("realm",
            "Demo server, read-only from Keycloak's database: directory-sync's service account holds manage-users, view-users and query-users of " +
            "realm-management and nothing else of it, the client has the roles default scope, and the user profile declares employee_id, tenant_id " +
            "and scope_org_unit_id");
        var client = $"(select id from client where client_id = 'directory-sync' and realm_id = {Sep62RealmId})";
        var account = $"(select id from user_entity where service_account_client_link = {client})";
        var managementRoles = Sql("keycloak_db",
            "select r.name from user_role_mapping m join keycloak_role r on r.id = m.role_id join client c on c.id = r.client " +
            $"where m.user_id = {account} and c.client_id = 'realm-management' and c.realm_id = {Sep62RealmId} order by 1").ToList();
        var rolesScope = Sep62Keycloak(
            "select coalesce(string_agg(s.name || ':' || cs.default_scope::text, ','), '') from client_scope_client cs join client_scope s on s.id = cs.scope_id " +
            $"where cs.client_id = {client} and s.name = 'roles'");
        // Keycloak 24 keeps the profile's JSON in the declarative-user-profile component, in parts when it is long (config_0, config_1, …).
        var profile = Sep62Keycloak(
            "select coalesce(string_agg(cc.value, '' order by cc.name), '') from component_config cc join component c on c.id = cc.component_id " +
            $"where c.realm_id = {Sep62RealmId} and c.provider_id = 'declarative-user-profile' and cc.name like 'kc.user.profile.config%' " +
            "and cc.name <> 'kc.user.profile.config.parts'");
        var attributes = Regex.Matches(profile, "\"name\"\\s*:\\s*\"(?<n>[a-z_]+)\"").Select(m => m.Groups["n"].Value).Distinct().Order(StringComparer.Ordinal).ToList();
        var reconcileLog = Sh($"docker logs $(docker ps -aq --filter label=com.docker.compose.project={Project} --filter label=com.docker.compose.service=keycloak-reconcile | head -1) 2>&1 | grep -E 'reconcile: [0-9]+ changes|directory-sync|attribute' | tail -6").Output.Trim();
        recorder.WriteScenarioDbChecks(new { managementRoles, rolesScope, attributes, reconcileLog });

        Assert.Equal(["manage-users", "query-users", "view-users"], managementRoles);
        Assert.Equal("roles:true", rolesScope);
        Assert.Contains("employee_id", attributes);
        Assert.Contains("tenant_id", attributes);
        Assert.Contains("scope_org_unit_id", attributes);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the reconciliation

    [SkippableFact]
    [VpsWrites(VpsWriteKind.Data, "one reconciliation run; it writes only for a leaver found enabled (asserted none)", "auth_directory_db.AuthUsers", "auth_directory_db.AuthAuditLogs")]
    public async Task AC_SEP_62_vps_the_reconciliation_runs_once_disables_nothing_and_the_drift_is_read()
    {
        var recorder = StartSep62("reconcile",
            "Demo server: hradmin runs the leavers' reconciliation once (POST api/auth-directory/admin/leaver-reconcile with its antiforgery " +
            "token): nothing disabled, the realm's enabled users as in the picture; the drift report's counts read (GET …/identity-drift)");
        var enabledBefore = Sep62Keycloak($"select count(*) from user_entity where realm_id = {Sep62RealmId} and enabled and service_account_client_link is null");
        var (client, _) = await SignInAsync(Sep62Admin, DemoPassword(), "/ui/auth-directory/AuthUsers");
        using var _client = client;
        var antiforgery = await client.GetAsync($"https://{AppDomain}/ui/auth-directory/api/auth-directory/admin/antiforgery");
        Assert.True(antiforgery.IsSuccessStatusCode, $"GET antiforgery answered {(int)antiforgery.StatusCode}");
        using var issued = JsonDocument.Parse(await antiforgery.Content.ReadAsStringAsync());
        using var post = new HttpRequestMessage(HttpMethod.Post, $"https://{AppDomain}/ui/auth-directory/api/auth-directory/admin/leaver-reconcile");
        post.Headers.Add(issued.RootElement.GetProperty("headerName").GetString()!, issued.RootElement.GetProperty("requestToken").GetString());
        using var reconciled = await client.SendAsync(post);
        var body = await reconciled.Content.ReadAsStringAsync();
        Assert.True(reconciled.StatusCode == HttpStatusCode.OK, $"leaver-reconcile answered {(int)reconciled.StatusCode}");
        using var summary = JsonDocument.Parse(body);
        var root = summary.RootElement;
        var counts = new
        {
            syncEnabled = root.GetProperty("syncEnabled").GetBoolean(),
            examined = root.GetProperty("examined").GetInt32(),
            drift = root.GetProperty("drift").GetInt32(),
            disabled = root.GetProperty("disabled").GetInt32(),
            withoutKeycloakUser = root.GetProperty("withoutKeycloakUser").GetInt32(),
            failed = root.GetProperty("failed").GetInt32(),
            needsAttention = root.GetProperty("needsAttention").GetArrayLength()
        };
        var enabledAfter = Sep62Keycloak($"select count(*) from user_entity where realm_id = {Sep62RealmId} and enabled and service_account_client_link is null");
        using var drift = JsonDocument.Parse(await client.GetStringAsync($"https://{AppDomain}/ui/auth-directory/api/auth-directory/admin/identity-drift"));
        var without = drift.RootElement.GetProperty("withoutKeycloakUser");
        var report = new
        {
            withoutKeycloakUser = new
            {
                total = without.GetProperty("total").GetInt32(),
                active = without.GetProperty("active").GetInt32(),
                inactive = without.GetProperty("inactive").GetInt32(),
                withEmployee = without.GetProperty("withEmployee").GetInt32(),
                withoutEmployee = without.GetProperty("withoutEmployee").GetInt32()
            },
            leaversEnabledInKeycloak = drift.RootElement.GetProperty("leaversEnabledInKeycloak").GetArrayLength(),
            failedProvisionings = drift.RootElement.GetProperty("failedProvisionings").GetArrayLength(),
            needsAttention = drift.RootElement.GetProperty("needsAttention").GetArrayLength()
        };
        recorder.WriteScenarioDbChecks(new { counts, enabledBefore, enabledAfter, expectedEnabled = Sep62Env("REALM_ENABLED"), report });

        Assert.True(counts.syncEnabled);
        Assert.Equal(0, counts.disabled);
        Assert.Equal(0, counts.failed);
        Assert.Equal(enabledBefore, enabledAfter);
        if (!string.IsNullOrEmpty(Sep62Env("REALM_ENABLED")))
            Assert.Equal(Sep62Env("REALM_ENABLED"), enabledAfter);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the record's page

    [SkippableFact]
    public async Task AC_SEP_62_vps_a_records_page_shows_its_clearance_with_no_action()
    {
        var recorder = StartSep62("record",
            "Demo server: e2e-maker-contracts opens one separation record (executing if any, otherwise the newest): «براءة الذمة» is on the page, " +
            "with its status («لم تبدأ» for a record from before PLAN-62) and no form; nothing is posted");
        var record = Sep60One(Sep60Contracts,
            "select \"Id\" from \"SeparationRecords\" order by (\"Status\" = 'Executing') desc, \"CreatedAt\" desc limit 1");
        Assert.True(Guid.TryParse(record, out _), "no separation record on the demo");
        var (client, _) = await SignInAsync(Sep62Maker, DemoPassword(), "/ui/hr-contracts/SeparationRecords");
        using var _client = client;
        var page = await client.GetAsync($"https://{AppDomain}/ui/hr-contracts/SeparationRecords/Details/{record}");
        var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        var table = Regex.Match(html, "id=\"separation-clearance\".*?(?=<div class=\"card mt-3\"|</main>|$)", RegexOptions.Singleline).Value;
        var status = Sep60One(Sep60Contracts, $"select \"Status\" || '|' || \"ClearanceStatus\" from \"SeparationRecords\" where \"Id\" = '{record}'");
        recorder.WriteScenarioDbChecks(new { record, status, page = (int)page.StatusCode, clearanceShown = table.Length > 0, hasForm = table.Contains("<form", StringComparison.OrdinalIgnoreCase) });

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("براءة الذمة", table, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", table, StringComparison.OrdinalIgnoreCase);
        // A record from before PLAN-62 has no clearance report yet (P-17: «لم تبدأ»).
        if (status.EndsWith("|NotStarted", StringComparison.Ordinal))
            Assert.Contains("لم تبدأ", table, StringComparison.Ordinal);
        recorder.WriteResult("Pass");
    }
}
