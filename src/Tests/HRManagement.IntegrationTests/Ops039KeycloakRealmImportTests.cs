using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Wiring;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-39 (sections 1-2, P-2, P-4): Keycloak 24 in production mode (<c>start</c>, PostgreSQL) imports the realm rendered
/// for the <b>Production</b> profile from an empty database, resolves its ${NAME} placeholders from its own environment,
/// and deploy/keycloak/reconcile.sh (run from the Keycloak image, as the keycloak-reconcile one-shot) keeps it in step:
/// AC-OPS-39a's Production assertions (sslRequired, brute force, password policy, password grant refused, the bootstrap
/// administrator's UPDATE_PASSWORD), a token per matrix client with its scopes and audiences (39b), reconcile twice ->
/// "0 changes", and a secret rotation through reconcile (39d).
/// </summary>
public sealed class Ops039KeycloakFixture : IAsyncLifetime
{
    public const string AppDomain = "hr.ops039.test";
    public const string BootstrapAdmin = "agency-admin-ops039";

    private INetwork? _network;
    private PostgreSqlContainer? _pg;
    private IContainer? _keycloak;
    private string? _importDir;

    public string RepoRoot => RepoPaths.Root;
    public ServiceWiringMatrix Matrix { get; } = ServiceWiringMatrix.Load();
    public Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);
    public string AdminPassword { get; } = "kc-admin-" + Hex(12);

    public string BaseUrl => $"http://{_keycloak!.Hostname}:{_keycloak.GetMappedPublicPort(8080)}";
    public string ImportLog { get; private set; } = "";

    public async Task InitializeAsync()
    {
        if (!RealInfra.IsEnabled) return;

        _importDir = Path.Combine(Path.GetTempPath(), "ops039-kc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_importDir);
        var (exitCode, stdout, stderr) = RepoScriptRunner.RunScript(
            Path.Combine(RepoRoot, "scripts", "keycloak", "render-realm.ps1"),
            $"-Profile Production -AppDomain {AppDomain} -OutFile \"{Path.Combine(_importDir, "realm-hrmanagement.json")}\"");
        if (exitCode != 0) throw new InvalidOperationException("render-realm.ps1 failed: " + stdout + stderr);

        Secrets["KEYCLOAK_HR_GATEWAY_CLIENT_SECRET"] = "gw-" + Hex(16);
        Secrets["KEYCLOAK_DIRECTORY_SYNC_SECRET"] = "ds-" + Hex(16);
        Secrets["HRM_BOOTSTRAP_ADMIN_PASSWORD"] = "Tmp-" + Hex(16);
        foreach (var service in Matrix.Services.Where(s => s.ServiceIdentity))
            Secrets[service.SecretEnv!] = "svc-" + Hex(16);

        _network = new NetworkBuilder().WithName("ops039-" + Guid.NewGuid().ToString("N")[..12]).Build();
        await _network.CreateAsync();

        var dbPassword = Hex(16);
        _pg = new PostgreSqlBuilder(RealInfra.PostgresImage)
            .WithNetwork(_network).WithNetworkAliases("postgresql")
            .WithDatabase("keycloak_db").WithUsername("keycloak").WithPassword(dbPassword)
            .Build();
        await _pg.StartAsync();

        var builder = new ContainerBuilder(RealInfra.KeycloakImage)
            .WithNetwork(_network).WithNetworkAliases("keycloak")
            .WithEnvironment("KEYCLOAK_ADMIN", "admin")
            .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", AdminPassword)
            .WithEnvironment("KC_DB", "postgres")
            .WithEnvironment("KC_DB_URL", "jdbc:postgresql://postgresql:5432/keycloak_db")
            .WithEnvironment("KC_DB_USERNAME", "keycloak")
            .WithEnvironment("KC_DB_PASSWORD", dbPassword)
            .WithEnvironment("KC_HTTP_ENABLED", "true")
            .WithEnvironment("KC_HOSTNAME_STRICT", "false")
            .WithEnvironment("KC_HEALTH_ENABLED", "true")
            .WithEnvironment("HRM_BOOTSTRAP_ADMIN_USER", BootstrapAdmin)
            .WithResourceMapping(new DirectoryInfo(_importDir), "/opt/keycloak/data/import")
            .WithPortBinding(8080, true)
            .WithCommand("start", "--import-realm")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(8080).ForPath("/realms/hrmanagement")));
        foreach (var (key, value) in Secrets) builder = builder.WithEnvironment(key, value);
        _keycloak = builder.Build();
        await _keycloak.StartAsync();
        ImportLog = (await _keycloak.GetLogsAsync()).Stdout;
    }

    public async Task DisposeAsync()
    {
        if (_keycloak is not null) await _keycloak.DisposeAsync();
        if (_pg is not null) await _pg.DisposeAsync();
        if (_network is not null) await _network.DeleteAsync();
        if (_importDir is not null && Directory.Exists(_importDir)) Directory.Delete(_importDir, recursive: true);
    }

    /// <summary>deploy/keycloak/reconcile.sh in a Keycloak-image container on the same network, as the compose one-shot.</summary>
    public async Task<(long ExitCode, string Output)> ReconcileAsync(IReadOnlyDictionary<string, string>? overrides = null, bool check = false)
    {
        var builder = new ContainerBuilder(RealInfra.KeycloakImage)
            .WithNetwork(_network!)
            .WithEntrypoint("bash")
            .WithCommand(check ? ["/opt/hrm/reconcile/reconcile.sh", "--check"] : ["/opt/hrm/reconcile/reconcile.sh"])
            .WithEnvironment("KEYCLOAK_ADMIN", "admin")
            .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", AdminPassword)
            .WithEnvironment("HRM_KEYCLOAK_URL", "http://keycloak:8080")
            .WithResourceMapping(new DirectoryInfo(Path.Combine(RepoRoot, "deploy", "keycloak")), "/opt/hrm/reconcile")
            .WithResourceMapping(new DirectoryInfo(_importDir!), "/opt/keycloak/data/import")
            .WithWaitStrategy(Wait.ForUnixContainer());
        foreach (var (key, value) in Secrets)
            builder = builder.WithEnvironment(key, overrides is not null && overrides.TryGetValue(key, out var v) ? v : value);
        await using var container = builder.Build();
        await container.StartAsync();
        var exit = await container.GetExitCodeAsync();
        var logs = await container.GetLogsAsync();
        return (exit, logs.Stdout + logs.Stderr);
    }

    public async Task<HttpResponseMessage> TokenAsync(params (string Key, string Value)[] form)
    {
        using var http = new HttpClient();
        return await http.PostAsync($"{BaseUrl}/realms/hrmanagement/protocol/openid-connect/token",
            new FormUrlEncodedContent(form.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))));
    }

    public async Task<JsonElement> AdminGetAsync(string path)
    {
        using var tokenResponse = await PostFormAsync($"{BaseUrl}/realms/master/protocol/openid-connect/token",
            ("grant_type", "password"), ("client_id", "admin-cli"), ("username", "admin"), ("password", AdminPassword));
        tokenResponse.EnsureSuccessStatusCode();
        var token = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString();
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var body = await http.GetStringAsync($"{BaseUrl}/admin/realms/hrmanagement{path}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public async Task AdminPutAsync(string path, string json)
    {
        using var tokenResponse = await PostFormAsync($"{BaseUrl}/realms/master/protocol/openid-connect/token",
            ("grant_type", "password"), ("client_id", "admin-cli"), ("username", "admin"), ("password", AdminPassword));
        var token = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString();
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.PutAsync($"{BaseUrl}/admin/realms/hrmanagement{path}", new StringContent(json, Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();
    }

    /// <summary>PLAN-62: an admin call with any method (DELETE with a body included); returns the status.</summary>
    public async Task<HttpStatusCode> AdminSendAsync(HttpMethod method, string path, string? json = null)
    {
        using var tokenResponse = await PostFormAsync($"{BaseUrl}/realms/master/protocol/openid-connect/token",
            ("grant_type", "password"), ("client_id", "admin-cli"), ("username", "admin"), ("password", AdminPassword));
        var token = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString();
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var request = new HttpRequestMessage(method, $"{BaseUrl}/admin/realms/hrmanagement{path}");
        if (json is not null)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> PostFormAsync(string url, params (string Key, string Value)[] form)
    {
        using var http = new HttpClient();
        return await http.PostAsync(url, new FormUrlEncodedContent(form.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))));
    }

    public static JsonElement Payload(string jwt)
    {
        var part = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
        return JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(part))).RootElement.Clone();
    }

    private static string Hex(int bytes) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes)).ToLowerInvariant();
}

public sealed class Ops039KeycloakRealmImportTests : IClassFixture<Ops039KeycloakFixture>
{
    private const string Skip = "Set RUN_TESTCONTAINERS=true and start Docker to run this test.";
    private readonly Ops039KeycloakFixture _f;

    public Ops039KeycloakRealmImportTests(Ops039KeycloakFixture fixture) => _f = fixture;

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Production_import_has_the_production_security_settings_and_every_client_and_scope()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        Assert.Contains("Realm 'hrmanagement' imported", _f.ImportLog);
        var realm = await _f.AdminGetAsync("");
        Assert.Equal("external", realm.GetProperty("sslRequired").GetString());
        Assert.True(realm.GetProperty("bruteForceProtected").GetBoolean());
        Assert.Equal(5, realm.GetProperty("failureFactor").GetInt32());
        Assert.Equal(900, realm.GetProperty("waitIncrementSeconds").GetInt32());
        Assert.Equal("length(12) and notUsername and passwordHistory(3)", realm.GetProperty("passwordPolicy").GetString());

        var clients = (await _f.AdminGetAsync("/clients")).EnumerateArray().ToDictionary(c => c.GetProperty("clientId").GetString()!, c => c);
        Assert.Contains("hr-gateway-client", clients.Keys);
        Assert.Contains("directory-sync", clients.Keys);
        Assert.False(clients["hr-gateway-client"].GetProperty("directAccessGrantsEnabled").GetBoolean());
        foreach (var service in _f.Matrix.Services.Where(s => s.ServiceIdentity))
        {
            Assert.True(clients.TryGetValue(service.ClientId!, out var client), $"{service.ClientId} missing");
            Assert.False(client.GetProperty("standardFlowEnabled").GetBoolean(), service.ClientId);
            Assert.False(client.GetProperty("directAccessGrantsEnabled").GetBoolean(), service.ClientId);
        }

        var scopes = (await _f.AdminGetAsync("/client-scopes")).EnumerateArray().Select(s => s.GetProperty("name").GetString()).ToHashSet();
        Assert.All(_f.Matrix.Scopes.Keys, s => Assert.Contains(s, scopes));
        // PLAN-72 (D-72-4) added hr-contracts.lookup (HR.Movements reads an open separation from HR.Contracts); PLAN-73 added
        // payroll.movement-preview (HR.Movements asks Payroll for a transfer's pay estimate); PLAN-82 added payroll.agency-import.read
        // (HR.Core asks Payroll what reached it of an import): twelve scopes.
        Assert.Equal(12, _f.Matrix.Scopes.Count);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Password_grant_on_the_gateway_client_is_refused_in_production()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        using var response = await _f.TokenAsync(("grant_type", "password"), ("client_id", "hr-gateway-client"),
            ("client_secret", _f.Secrets["KEYCLOAK_HR_GATEWAY_CLIENT_SECRET"]),
            ("username", Ops039KeycloakFixture.BootstrapAdmin), ("password", _f.Secrets["HRM_BOOTSTRAP_ADMIN_PASSWORD"]));
        Assert.False(response.IsSuccessStatusCode);
        Assert.Contains("unauthorized_client", await response.Content.ReadAsStringAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Bootstrap_administrator_must_change_the_temporary_password_at_first_login()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        var users = await _f.AdminGetAsync("/users?briefRepresentation=false");
        var admin = Assert.Single(users.EnumerateArray());
        Assert.Equal(Ops039KeycloakFixture.BootstrapAdmin, admin.GetProperty("username").GetString());
        Assert.Equal(["UPDATE_PASSWORD"], admin.GetProperty("requiredActions").EnumerateArray().Select(a => a.GetString()));

        // The browser login with the temporary password lands on Keycloak's "update password" form, not on the application.
        var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false };
        using var http = new HttpClient(handler);
        var authorize = $"{_f.BaseUrl}/realms/hrmanagement/protocol/openid-connect/auth?client_id=hr-gateway-client&response_type=code&scope=openid" +
                        $"&redirect_uri={Uri.EscapeDataString($"https://{Ops039KeycloakFixture.AppDomain}/signin-oidc")}";
        var loginPage = await http.GetStringAsync(authorize);
        var action = WebUtility.HtmlDecode(Regex.Match(loginPage, "action=\"([^\"]+)\"").Groups[1].Value);
        Assert.False(string.IsNullOrEmpty(action), "no login form");
        using var posted = await http.PostAsync(action, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = Ops039KeycloakFixture.BootstrapAdmin,
            ["password"] = _f.Secrets["HRM_BOOTSTRAP_ADMIN_PASSWORD"],
        }));
        var page = await posted.Content.ReadAsStringAsync();
        if (posted.StatusCode == HttpStatusCode.Found)
        {
            // Keycloak sends the browser to its required-action page; it must not send it to the application yet.
            var location = posted.Headers.Location!;
            Assert.DoesNotContain(Ops039KeycloakFixture.AppDomain, location.ToString());
            page = await http.GetStringAsync(location.IsAbsoluteUri ? location : new Uri(new Uri(_f.BaseUrl), location));
        }

        Assert.Contains("password-new", page);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Every_service_client_gets_a_token_with_its_scopes_and_audiences()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        foreach (var service in _f.Matrix.Services.Where(s => s.ServiceIdentity))
        {
            var form = new List<(string, string)> { ("grant_type", "client_credentials"), ("client_id", service.ClientId!), ("client_secret", _f.Secrets[service.SecretEnv!]) };
            if (service.Scopes.Count > 0) form.Add(("scope", string.Join(' ', service.Scopes)));
            using var response = await _f.TokenAsync(form.ToArray());
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{service.ClientId}: {body}");
            var payload = Ops039KeycloakFixture.Payload(JsonDocument.Parse(body).RootElement.GetProperty("access_token").GetString()!);
            var aud = payload.TryGetProperty("aud", out var a)
                ? (a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetString()!).ToHashSet() : [a.GetString()!])
                : [];
            foreach (var scope in service.Scopes)
                foreach (var audience in _f.Matrix.Scopes[scope].Audiences)
                    Assert.True(aud.Contains(audience), $"{service.ClientId}: aud lacks {audience} for {scope}");
        }

        using var refused = await _f.TokenAsync(("grant_type", "client_credentials"), ("client_id", "svc-payroll"),
            ("client_secret", _f.Secrets["SVC_PAYROLL_CLIENT_SECRET"]), ("scope", "dsar.subject.read"));
        Assert.Contains("invalid_scope", await refused.Content.ReadAsStringAsync());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Reconcile_on_the_imported_realm_changes_nothing_and_prints_no_secret()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        var (exit1, out1) = await _f.ReconcileAsync();
        Assert.True(exit1 == 0, out1);
        var (exit2, out2) = await _f.ReconcileAsync();
        Assert.True(exit2 == 0, out2);
        Assert.Contains("reconcile: 0 changes", out2);
        var (check, outCheck) = await _f.ReconcileAsync(check: true);
        Assert.True(check == 0, outCheck);
        foreach (var value in _f.Secrets.Values.Append(_f.AdminPassword))
        {
            Assert.DoesNotContain(value, out1, StringComparison.Ordinal);
            Assert.DoesNotContain(value, out2, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Review F4: with KEYCLOAK_DIRECTORY_SYNC_SECRET empty (directory sync disabled), a directory-sync secret that is
    /// empty or the unresolved placeholder of a first import is replaced by a Keycloak-generated one, which is then
    /// left alone; with the variable set again, reconcile sets it from the variable.
    /// </summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_unresolved_directory_sync_secret_is_replaced_by_a_generated_one()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        var id = (await _f.AdminGetAsync("/clients?clientId=directory-sync")).EnumerateArray().Single().GetProperty("id").GetString();
        await _f.AdminPutAsync($"/clients/{id}", "{\"secret\":\"${KEYCLOAK_DIRECTORY_SYNC_SECRET}\"}");
        var empty = new Dictionary<string, string> { ["KEYCLOAK_DIRECTORY_SYNC_SECRET"] = "" };
        try
        {
            var (exit, output) = await _f.ReconcileAsync(empty);
            Assert.True(exit == 0, output);
            Assert.Contains("client directory-sync: secret generated by Keycloak", output);
            var generated = (await _f.AdminGetAsync($"/clients/{id}/client-secret")).GetProperty("value").GetString();
            Assert.False(string.IsNullOrEmpty(generated));
            Assert.DoesNotContain("${", generated, StringComparison.Ordinal);
            Assert.DoesNotContain(generated!, output, StringComparison.Ordinal);

            var (again, againOutput) = await _f.ReconcileAsync(empty);
            Assert.True(again == 0, againOutput);
            Assert.Contains("reconcile: 0 changes", againOutput);
            Assert.Equal(generated, (await _f.AdminGetAsync($"/clients/{id}/client-secret")).GetProperty("value").GetString());
        }
        finally
        {
            var (restore, restoreOutput) = await _f.ReconcileAsync();
            Assert.True(restore == 0, restoreOutput);
        }

        Assert.Equal(_f.Secrets["KEYCLOAK_DIRECTORY_SYNC_SECRET"], (await _f.AdminGetAsync($"/clients/{id}/client-secret")).GetProperty("value").GetString());
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Rotating_a_client_secret_through_reconcile_refuses_the_old_one_and_accepts_the_new_one()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        var old = _f.Secrets["SVC_PAYROLL_CLIENT_SECRET"];
        var rotated = "svc-rotated-" + Guid.NewGuid().ToString("N");
        try
        {
            var (exit, output) = await _f.ReconcileAsync(new Dictionary<string, string> { ["SVC_PAYROLL_CLIENT_SECRET"] = rotated });
            Assert.True(exit == 0, output);
            Assert.Contains("client svc-payroll: secret set from SVC_PAYROLL_CLIENT_SECRET", output);
            Assert.DoesNotContain(rotated, output, StringComparison.Ordinal);

            using var refused = await _f.TokenAsync(("grant_type", "client_credentials"), ("client_id", "svc-payroll"), ("client_secret", old));
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.Contains("unauthorized_client", await refused.Content.ReadAsStringAsync());
            using var accepted = await _f.TokenAsync(("grant_type", "client_credentials"), ("client_id", "svc-payroll"), ("client_secret", rotated), ("scope", "hr-core.lookup"));
            Assert.True(accepted.IsSuccessStatusCode, await accepted.Content.ReadAsStringAsync());

            var (again, againOutput) = await _f.ReconcileAsync(new Dictionary<string, string> { ["SVC_PAYROLL_CLIENT_SECRET"] = rotated });
            Assert.True(again == 0, againOutput);
            Assert.Contains("reconcile: 0 changes", againOutput);
        }
        finally
        {
            var (restore, restoreOutput) = await _f.ReconcileAsync();
            Assert.True(restore == 0, restoreOutput);
        }

        using var back = await _f.TokenAsync(("grant_type", "client_credentials"), ("client_id", "svc-payroll"), ("client_secret", old));
        Assert.True(back.IsSuccessStatusCode, "the original secret is restored");
    }

    // ── PLAN-62 (P-7): the sync client's three admin roles, reconcile's two narrow changes, and a provisioned user's attributes.

    private static readonly string[] SyncRoles = ["manage-users", "query-users", "view-users"];

    private async Task<(string ServiceAccountId, string RealmManagementId)> ServiceAccountAsync()
    {
        var cid = (await _f.AdminGetAsync("/clients?clientId=directory-sync")).EnumerateArray().Single().GetProperty("id").GetString();
        var said = (await _f.AdminGetAsync($"/clients/{cid}/service-account-user")).GetProperty("id").GetString()!;
        var rmid = (await _f.AdminGetAsync("/clients?clientId=realm-management")).EnumerateArray().Single().GetProperty("id").GetString()!;
        return (said, rmid);
    }

    private async Task<string[]> ServiceAccountRolesAsync()
    {
        var (said, rmid) = await ServiceAccountAsync();
        return (await _f.AdminGetAsync($"/users/{said}/role-mappings/clients/{rmid}")).EnumerateArray()
            .Select(r => r.GetProperty("name").GetString()!).OrderBy(r => r, StringComparer.Ordinal).ToArray();
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_import_gives_the_directory_sync_service_account_exactly_its_three_admin_roles_and_a_users_query_answers()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        Assert.Equal(SyncRoles, await ServiceAccountRolesAsync());
        using var token = await _f.TokenAsync(("grant_type", "client_credentials"), ("client_id", "directory-sync"),
            ("client_secret", _f.Secrets["KEYCLOAK_DIRECTORY_SYNC_SECRET"]));
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        var access = JsonDocument.Parse(await token.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString();
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var users = await http.GetAsync($"{_f.BaseUrl}/admin/realms/hrmanagement/users?max=1");
        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Reconcile_grants_the_missing_roles_and_declares_the_missing_attributes_of_a_live_realm_then_changes_nothing()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        // A live realm as the demo's: the service account without its roles, the client without the roles scope, the profile without
        // tenant_id.
        var (said, rmid) = await ServiceAccountAsync();
        var cid = (await _f.AdminGetAsync("/clients?clientId=directory-sync")).EnumerateArray().Single().GetProperty("id").GetString();
        var rolesScope = (await _f.AdminGetAsync($"/clients/{cid}/default-client-scopes")).EnumerateArray()
            .Single(c => c.GetProperty("name").GetString() == "roles").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.NoContent, await _f.AdminSendAsync(HttpMethod.Delete, $"/clients/{cid}/default-client-scopes/{rolesScope}"));
        var held = (await _f.AdminGetAsync($"/users/{said}/role-mappings/clients/{rmid}")).GetRawText();
        Assert.Equal(HttpStatusCode.NoContent, await _f.AdminSendAsync(HttpMethod.Delete, $"/users/{said}/role-mappings/clients/{rmid}", held));
        var profile = System.Text.Json.Nodes.JsonNode.Parse((await _f.AdminGetAsync("/users/profile")).GetRawText())!.AsObject();
        var attributes = profile["attributes"]!.AsArray();
        attributes.Remove(attributes.Single(a => (string?)a!["name"] == "tenant_id"));
        Assert.Equal(HttpStatusCode.OK, await _f.AdminSendAsync(HttpMethod.Put, "/users/profile", profile.ToJsonString()));
        Assert.Empty(await ServiceAccountRolesAsync());

        var (check, checkOutput) = await _f.ReconcileAsync(check: true);
        Assert.True(check == 1, checkOutput);
        Assert.Contains("would: client directory-sync: service account granted realm-management roles", checkOutput);
        Assert.Contains("would: user profile: declared attributes added: tenant_id", checkOutput);

        var (exit, output) = await _f.ReconcileAsync();
        Assert.True(exit == 0, output);
        Assert.Contains("client directory-sync: service account granted realm-management roles", output);
        Assert.Contains("user profile: declared attributes added: tenant_id", output);
        Assert.Equal(SyncRoles, await ServiceAccountRolesAsync());
        var restored = (await _f.AdminGetAsync("/users/profile")).GetProperty("attributes").EnumerateArray()
            .Single(a => a.GetProperty("name").GetString() == "tenant_id");
        Assert.Equal(["admin"], restored.GetProperty("permissions").GetProperty("edit").EnumerateArray().Select(e => e.GetString()));

        Assert.Contains("client directory-sync: default scope roles linked", output);

        var (again, againOutput) = await _f.ReconcileAsync();
        Assert.True(again == 0, againOutput);
        Assert.Contains("reconcile: 0 changes", againOutput);
        foreach (var value in _f.Secrets.Values.Append(_f.AdminPassword))
        {
            Assert.DoesNotContain(value, output, StringComparison.Ordinal);
            Assert.DoesNotContain(value, againOutput, StringComparison.Ordinal);
        }

        // The sync works on the repaired realm: a users query with the client's own token.
        using var token = await _f.TokenAsync(("grant_type", "client_credentials"), ("client_id", "directory-sync"),
            ("client_secret", _f.Secrets["KEYCLOAK_DIRECTORY_SYNC_SECRET"]));
        var access = JsonDocument.Parse(await token.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString();
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var users = await http.GetAsync($"{_f.BaseUrl}/admin/realms/hrmanagement/users?max=1");
        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_user_provisioned_by_the_service_keeps_its_three_attributes_and_its_cut_off_is_confirmed_by_Keycloak()
    {
        Xunit.Skip.IfNot(RealInfra.IsEnabled, Skip);

        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Keycloak:Authority"] = $"{_f.BaseUrl}/realms/hrmanagement",
                ["Keycloak:DirectorySync:Enabled"] = "true",
                ["Keycloak:DirectorySync:Required"] = "true",
                ["Keycloak:DirectorySync:AdminClientId"] = "directory-sync",
                ["Keycloak:DirectorySync:AdminClientSecret"] = _f.Secrets["KEYCLOAK_DIRECTORY_SYNC_SECRET"],
                ["Keycloak:DirectorySync:DefaultRealmRoles:0"] = "hr-employee"
            })
            .Build();
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        connection.Open();
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddLogging()
            .AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(configuration);
        IntegrationTestHelpers.AddSqliteDbContext<Auth.Directory.Infrastructure.Data.AuthDirectoryDbContext>(services, connection);
        services.AddHttpClient<Auth.Directory.Infrastructure.Keycloak.IKeycloakUserProvisioningService,
            Auth.Directory.Infrastructure.Keycloak.KeycloakUserProvisioningService>();
        services.AddScoped<Auth.Directory.Infrastructure.Services.IIdentitySnapshotStore, Auth.Directory.Infrastructure.Services.IdentitySnapshotStore>();
        services.AddScoped<Auth.Directory.Infrastructure.Services.IdentityLeaverService>();
        services.AddScoped<Auth.Directory.Infrastructure.Services.IdentityProvisioningService>();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Auth.Directory.Infrastructure.Data.AuthDirectoryDbContext>();
        await db.Database.EnsureCreatedAsync();

        var employee = Guid.NewGuid();
        var orgUnit = Guid.NewGuid();
        var login = new Auth.Directory.Domain.Entities.AuthUser
        {
            Username = Auth.Directory.Infrastructure.Services.IdentityLeaverService.ProvisionedUsername(employee),
            Email = $"{employee:N}@directory.local",
            PasswordHash = "EXTERNAL_KEYCLOAK",
            EmployeeId = employee,
            ScopeOrgUnitId = orgUnit,
            TenantId = HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId,
            IsActive = true
        };
        db.AuthUsers.Add(login);
        await db.SaveChangesAsync();

        var provisioning = scope.ServiceProvider.GetRequiredService<Auth.Directory.Infrastructure.Services.IdentityProvisioningService>();
        Assert.True(await provisioning.EnsureAsync(login, "موظف تجريبي"));
        await db.SaveChangesAsync();
        Assert.Equal("Succeeded", login.IdpProvisioningStatus);
        var user = await _f.AdminGetAsync($"/users/{login.KeycloakUserId}");
        var attrs = user.GetProperty("attributes");
        Assert.Equal(employee.ToString("D"), attrs.GetProperty("employee_id")[0].GetString());
        Assert.Equal(HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId.ToString("D"), attrs.GetProperty("tenant_id")[0].GetString());
        Assert.Equal(orgUnit.ToString("D"), attrs.GetProperty("scope_org_unit_id")[0].GetString());
        var roles = (await _f.AdminGetAsync($"/users/{login.KeycloakUserId}/role-mappings/realm")).EnumerateArray()
            .Select(r => r.GetProperty("name").GetString()).ToList();
        Assert.Contains("hr-employee", roles);

        // A second login of the same name meets a 409 and is linked by its name and its employee_id.
        var twin = new Auth.Directory.Domain.Entities.AuthUser
        {
            Username = login.Username,
            Email = login.Email,
            PasswordHash = "EXTERNAL_KEYCLOAK",
            EmployeeId = employee,
            TenantId = login.TenantId,
            IsActive = true
        };
        Assert.True(await provisioning.EnsureAsync(twin));
        Assert.Equal(login.KeycloakUserId, twin.KeycloakUserId);

        // A session online and offline (admin-cli's password grant with offline_access), then the cut-off: confirmed by Keycloak.
        var password = "Pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        Assert.Equal(HttpStatusCode.NoContent, await _f.AdminSendAsync(HttpMethod.Put, $"/users/{login.KeycloakUserId}/reset-password",
            JsonSerializer.Serialize(new { type = "password", value = password, temporary = false })));
        // Test-only: admin-cli of this realm gets offline_access as an optional scope, so its password grant opens an offline session.
        var adminCli = (await _f.AdminGetAsync("/clients?clientId=admin-cli")).EnumerateArray().Single().GetProperty("id").GetString();
        var offlineScope = (await _f.AdminGetAsync("/client-scopes")).EnumerateArray()
            .Single(c => c.GetProperty("name").GetString() == "offline_access").GetProperty("id").GetString();
        await _f.AdminSendAsync(HttpMethod.Put, $"/clients/{adminCli}/optional-client-scopes/{offlineScope}");
        // Test-only: a hire holds hr-employee only (no offline_access); this one is given it, so an offline session exists to revoke.
        var offlineRole = await _f.AdminGetAsync("/roles/offline_access");
        Assert.Equal(HttpStatusCode.NoContent, await _f.AdminSendAsync(HttpMethod.Post, $"/users/{login.KeycloakUserId}/role-mappings/realm",
            $"[{offlineRole.GetRawText()}]"));
        await _f.AdminSendAsync(HttpMethod.Post, $"/clients/{adminCli}/scope-mappings/realm", $"[{offlineRole.GetRawText()}]");
        using (var grant = await _f.TokenAsync(("grant_type", "password"), ("client_id", "admin-cli"), ("username", login.Username),
                   ("password", password), ("scope", "openid offline_access")))
            Assert.True(grant.StatusCode == HttpStatusCode.OK, await grant.Content.ReadAsStringAsync());
        Assert.NotEmpty((await _f.AdminGetAsync($"/users/{login.KeycloakUserId}/sessions")).EnumerateArray());
        Assert.Contains((await _f.AdminGetAsync($"/users/{login.KeycloakUserId}/consents")).EnumerateArray(),
            c => c.TryGetProperty("additionalGrants", out var g) && g.GetArrayLength() > 0);

        var leaver = scope.ServiceProvider.GetRequiredService<Auth.Directory.Infrastructure.Services.IdentityLeaverService>();
        var separation = Guid.NewGuid();
        var result = await leaver.CutOffAsync(employee, separation);
        Assert.Equal("auth:idp-disabled:1", result.Evidence.Split(';')[0]);
        var after = await _f.AdminGetAsync($"/users/{login.KeycloakUserId}");
        Assert.False(after.GetProperty("enabled").GetBoolean());
        Assert.Equal(employee.ToString("D"), after.GetProperty("attributes").GetProperty("employee_id")[0].GetString());
        Assert.Empty((await _f.AdminGetAsync($"/users/{login.KeycloakUserId}/sessions")).EnumerateArray());
        Assert.DoesNotContain((await _f.AdminGetAsync($"/users/{login.KeycloakUserId}/consents")).EnumerateArray(),
            c => c.TryGetProperty("additionalGrants", out var g) && g.GetArrayLength() > 0);
        using (var refused = await _f.TokenAsync(("grant_type", "password"), ("client_id", "admin-cli"), ("username", login.Username),
                   ("password", password)))
            Assert.NotEqual(HttpStatusCode.OK, refused.StatusCode);

        // Its compensation gives the user back with its roles and attributes.
        Assert.Equal(1, await leaver.RestoreAsync(employee, separation));
        var back = await _f.AdminGetAsync($"/users/{login.KeycloakUserId}");
        Assert.True(back.GetProperty("enabled").GetBoolean());
        var restored = (await _f.AdminGetAsync($"/users/{login.KeycloakUserId}/role-mappings/realm")).EnumerateArray()
            .Select(r => r.GetProperty("name").GetString()).ToList();
        Assert.Contains("hr-employee", restored);
        Assert.Contains("offline_access", restored);
        Assert.Equal(employee.ToString("D"), back.GetProperty("attributes").GetProperty("employee_id")[0].GetString());
        Assert.Equal(HttpStatusCode.NoContent, await _f.AdminSendAsync(HttpMethod.Delete, $"/users/{login.KeycloakUserId}"));
    }
}
