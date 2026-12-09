using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>PLAN-62 (AC-SEP-62): the databases and the marker the class reads.</summary>
internal static class Sep62Db
{
    public const string Marker = "AC-SEP-62";
    public const string Auth = "auth_directory_db";
    public const string Health = "hr_health_db";
    public const string Logistics = "admin_db";
    public const string It = "it_infra_db";
}

/// <summary>
/// PLAN-62 (AC-SEP-62): the acceptance Keycloak as the tests read it — the admin API through the <c>directory-sync</c> client and its
/// secret (<see cref="AcceptanceHarness.ResolveServiceClientSecret"/>, never printed), a copy's own sign-ins (the password grant, and a
/// cookie session through the gateway's code flow), and Keycloak's container stopped and started. Reads only, but for a copy's password
/// (set in memory) and h's re-enabling by hand, both on a copy's own user.
/// </summary>
internal static class Sep62Keycloak
{
    public const string Service = "keycloak";
    private const string Realm = "hrmanagement";
    private static readonly TimeSpan ReadyWindow = TimeSpan.FromMinutes(4);

    public static string BaseUrl => AcceptanceEnv.KeycloakBaseUrl.TrimEnd('/');

    /// <summary>An admin client of the realm, with a <c>directory-sync</c> token (its three realm-management roles).</summary>
    public static async Task<HttpClient> AdminAsync()
    {
        var secret = AcceptanceHarness.ResolveServiceClientSecret("directory-sync");
        Assert.False(string.IsNullOrWhiteSpace(secret), "The directory-sync secret is not available (ACCEPTANCE_SVC_CLIENT_SECRET).");
        using var response = await AcceptanceHarness.FetchServiceTokenResponseAsync("directory-sync", secret!, null);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"directory-sync token: {(int)response.StatusCode}");
        var token = JsonDocument.Parse(body).RootElement.GetProperty("access_token").GetString();
        var http = new HttpClient { BaseAddress = new Uri($"{BaseUrl}/admin/realms/{Realm}/"), Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static async Task<JsonElement> GetAsync(HttpClient admin, string path)
    {
        using var response = await admin.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"GET admin {path.Split('?')[0]}: {(int)response.StatusCode}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public static Task<JsonElement> UserAsync(HttpClient admin, string id) => GetAsync(admin, $"users/{id}");

    public static async Task<bool> EnabledAsync(HttpClient admin, string id) => (await UserAsync(admin, id)).GetProperty("enabled").GetBoolean();

    public static async Task<string?> AttributeAsync(HttpClient admin, string id, string name)
    {
        var user = await UserAsync(admin, id);
        return user.TryGetProperty("attributes", out var attributes) && attributes.TryGetProperty(name, out var values) && values.GetArrayLength() > 0
            ? values[0].GetString()
            : null;
    }

    public static async Task<string[]> RealmRolesAsync(HttpClient admin, string id) =>
        (await GetAsync(admin, $"users/{id}/role-mappings/realm")).EnumerateArray()
            .Select(r => r.GetProperty("name").GetString()!).OrderBy(r => r, StringComparer.Ordinal).ToArray();

    public static async Task<int> SessionsAsync(HttpClient admin, string id) => (await GetAsync(admin, $"users/{id}/sessions")).GetArrayLength();

    /// <summary>The clients that hold an offline token for the user (Keycloak lists them with the grants).</summary>
    public static async Task<int> OfflineGrantsAsync(HttpClient admin, string id) =>
        (await GetAsync(admin, $"users/{id}/consents")).EnumerateArray()
            .Count(c => c.TryGetProperty("additionalGrants", out var g) && g.GetArrayLength() > 0);

    public static async Task SetPasswordAsync(HttpClient admin, string id, string password)
    {
        using var response = await admin.PutAsync($"users/{id}/reset-password",
            new StringContent(JsonSerializer.Serialize(new { type = "password", value = password, temporary = false }), Encoding.UTF8, "application/json"));
        Assert.True(response.IsSuccessStatusCode, $"reset-password of a copy: {(int)response.StatusCode}");
    }

    /// <summary>h: the user enabled again by hand (a partial update, as an administrator's console would).</summary>
    public static async Task SetEnabledAsync(HttpClient admin, string id, bool enabled)
    {
        using var response = await admin.PutAsync($"users/{id}",
            new StringContent(JsonSerializer.Serialize(new { enabled }), Encoding.UTF8, "application/json"));
        Assert.True(response.IsSuccessStatusCode, $"set enabled={enabled}: {(int)response.StatusCode}");
    }

    private static string GatewaySecret()
    {
        var secret = Environment.GetEnvironmentVariable("KEYCLOAK_HR_GATEWAY_CLIENT_SECRET") ?? Environment.GetEnvironmentVariable("E2E_KEYCLOAK_CLIENT_SECRET");
        Assert.False(string.IsNullOrWhiteSpace(secret), "KEYCLOAK_HR_GATEWAY_CLIENT_SECRET is required.");
        return secret!;
    }

    /// <summary>The copy's own password grant on the gateway client (the acceptance realm keeps it open); status and the two tokens.</summary>
    public static async Task<(HttpStatusCode Status, string? AccessToken, string? RefreshToken, string Error)> PasswordGrantAsync(string username, string password)
    {
        using var http = new HttpClient();
        using var response = await http.PostAsync($"{BaseUrl}/realms/{Realm}/protocol/openid-connect/token", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "hr-gateway-client",
                ["client_secret"] = GatewaySecret(),
                ["username"] = username,
                ["password"] = password,
                ["scope"] = "openid"
            }));
        return await TokensAsync(response);
    }

    public static async Task<(HttpStatusCode Status, string? AccessToken, string? RefreshToken, string Error)> RefreshAsync(string refreshToken)
    {
        using var http = new HttpClient();
        using var response = await http.PostAsync($"{BaseUrl}/realms/{Realm}/protocol/openid-connect/token", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = "hr-gateway-client",
                ["client_secret"] = GatewaySecret(),
                ["refresh_token"] = refreshToken
            }));
        return await TokensAsync(response);
    }

    private static async Task<(HttpStatusCode, string?, string?, string)> TokensAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            var error = Regex.Match(body, "\"error\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            return (response.StatusCode, null, null, error);
        }

        using var doc = JsonDocument.Parse(body);
        return (response.StatusCode, doc.RootElement.GetProperty("access_token").GetString(),
            doc.RootElement.TryGetProperty("refresh_token", out var r) ? r.GetString() : null, "");
    }

    /// <summary>The claims of an access token (its payload; the signature is Keycloak's).</summary>
    public static JsonElement Claims(string accessToken)
    {
        var part = accessToken.Split('.')[1].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
        return JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(part))).RootElement.Clone();
    }

    public static async Task<bool> ReadyAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            using var response = await http.GetAsync($"{BaseUrl}/realms/{Realm}/.well-known/openid-configuration");
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>The acceptance stack's Keycloak stopped (its compose project's container, never the owner's dev container).</summary>
    public static async Task<TimeSpan> StopAsync()
    {
        var watch = Stopwatch.StartNew();
        await Sep62Stack.StopServiceAsync(Service);
        return watch.Elapsed;
    }

    /// <summary>Started again and answering its realm; idempotent (a running Keycloak is left as it is).</summary>
    public static async Task<TimeSpan> StartAsync()
    {
        var watch = Stopwatch.StartNew();
        await Sep62Stack.StartServiceAsync(Service);
        var deadline = DateTime.UtcNow + ReadyWindow;
        while (!await ReadyAsync())
        {
            Assert.True(DateTime.UtcNow < deadline, $"Keycloak is not ready {ReadyWindow.TotalMinutes:0} minutes after its start.");
            await Task.Delay(TimeSpan.FromSeconds(3));
        }

        return watch.Elapsed;
    }

    /// <summary>A password no seed holds, generated in memory (the realm's policy: 12 characters or more, not the username).</summary>
    public static string NewPassword() =>
        "Ac62-" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(15)).Replace('+', 'k').Replace('/', 'q').TrimEnd('=') + "-9z";
}

/// <summary>
/// PLAN-62 (AC-SEP-62): the services of the prod-like stack stopped, started or recreated from its compose files, with a scenario's overlay,
/// and back as the files define them. The class leaves every service as it found it, whatever happened.
/// </summary>
internal static class Sep62Stack
{
    private const string Project = "hrm-acceptance";

    public static readonly string[] ComposeFiles =
    [
        "docker-compose.yml", "docker-compose.services.yml", "docker-compose.dev-profiles.yml",
        "docker-compose.full-stack-gateway.yml", "docker-compose.acceptance.yml", "docker-compose.acceptance-prodlike.yml"
    ];

    /// <summary>c: auth-directory-web with the sync disabled while the prod-like file requires it.</summary>
    public const string SyncOffOverlay = "docker-compose.acceptance-sep062-sync-off.yml";

    /// <summary>g: hr-contracts-web with a one-minute party timeout.</summary>
    public const string TimeoutOverlay = "docker-compose.acceptance-sep062-timeout.yml";

    public const string AuthDirectoryDirect = "http://localhost:6330/";
    public const string HrContractsDirect = "http://localhost:6220/";

    private static string Root => AcceptanceHarness.RepoRoot;

    public static async Task<(int Exit, string Output)> ComposeAsync(IEnumerable<string> overlays, params string[] args)
    {
        var all = new List<string> { "compose", "-p", Project, "--project-directory", Root };
        all.AddRange(AcceptanceHarness.StackEnvArgs);
        foreach (var file in ComposeFiles.Concat(overlays))
            all.AddRange(["-f", Path.Combine(Root, file)]);
        all.AddRange(["--profile", "full-stack"]);
        all.AddRange(args);
        return await AcceptanceMessagingHelper.RunProcessAsync("docker", [.. all]);
    }

    /// <summary>The service recreated from the compose files, with <paramref name="overlay"/> or as the files define it.</summary>
    public static async Task RecreateAsync(string service, string? overlay = null)
    {
        var (exit, output) = await ComposeAsync(overlay is null ? [] : [overlay], "up", "-d", "--no-deps", "--no-build", "--force-recreate", service);
        Assert.True(exit == 0, $"recreate {service}: {output}");
    }

    private static async Task<string> ContainerAsync(string service)
    {
        // ps -a: a stopped container is found too.
        var (_, names) = await AcceptanceMessagingHelper.RunProcessAsync(
            "docker", "ps", "-a",
            "--filter", $"label=com.docker.compose.project={Project}",
            "--filter", $"label=com.docker.compose.service={service}",
            "--format", "{{.Names}}");
        var container = names.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        Assert.False(string.IsNullOrWhiteSpace(container), $"No container of {service} in {Project}.");
        return container!;
    }

    public static async Task StopServiceAsync(string service)
    {
        var (exit, output) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "stop", await ContainerAsync(service));
        Assert.True(exit == 0, output);
    }

    public static async Task StartServiceAsync(string service)
    {
        var (exit, output) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "start", await ContainerAsync(service));
        Assert.True(exit == 0, output);
    }

    public static async Task<bool> RunningAsync(string service)
    {
        var (_, state) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "inspect", "-f", "{{.State.Running}}", await ContainerAsync(service));
        return state.Trim() == "true";
    }

    /// <summary>The value of an environment variable in the service's container (the stack's current definition).</summary>
    public static async Task<string?> EnvironmentAsync(string service, string name)
    {
        var (_, environment) = await AcceptanceMessagingHelper.RunProcessAsync(
            "docker", "inspect", "-f", "{{range .Config.Env}}{{println .}}{{end}}", await ContainerAsync(service));
        var match = Regex.Match(environment, $"(?m)^{Regex.Escape(name)}=(.*)$");
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    public static async Task<int> ReadyStatusAsync(string baseUrl)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            using var response = await http.GetAsync(baseUrl + "health/ready");
            return (int)response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return 0;
        }
    }

    /// <summary>The service answers /health/ready with <paramref name="expected"/> within the window (200: ready; 503: up, not ready).</summary>
    public static async Task<int> AwaitReadyStatusAsync(string baseUrl, int expected, TimeSpan? window = null)
    {
        var deadline = DateTime.UtcNow + (window ?? TimeSpan.FromMinutes(4));
        var status = await ReadyStatusAsync(baseUrl);
        while (status != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            status = await ReadyStatusAsync(baseUrl);
        }

        return status;
    }

    /// <summary>The service's log since <paramref name="since"/>.</summary>
    public static async Task<string> LogsAsync(string service, DateTime since)
    {
        var (_, logs) = await AcceptanceMessagingHelper.RunProcessAsync(
            "docker", "logs", "--since", since.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture), await ContainerAsync(service));
        return logs;
    }

    /// <summary>A Prometheus counter's total as the service exports it (read inside its container, as AcWf46VpsChecks reads one).</summary>
    public static async Task<double> CounterAsync(string service, string metric)
    {
        var (_, output) = await AcceptanceMessagingHelper.RunProcessAsync(
            "docker", "exec", await ContainerAsync(service), "sh", "-c", $"curl -s http://localhost:8080/metrics | grep -E '^{metric}' || true");
        // A sample is "name{labels} value [timestamp]": the value follows the name and its labels; the exporter may append a timestamp.
        var sample = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(metric) + @"(?:\{[^}]*\})?\s+(\S+)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => sample.Match(line.Trim()))
            .Where(match => match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
            .Sum(match => double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>PLAN-62 (AC-SEP-62): the API calls the scenarios make as a person, through the gateway's UI paths, each with its antiforgery token.</summary>
internal static class Sep62Api
{
    /// <summary>A bearer client of <paramref name="persona"/> that holds the antiforgery cookie of <paramref name="tokenPath"/> and sends its token.</summary>
    public static async Task<HttpClient> AntiforgeryClientAsync(string persona, string tokenPath)
    {
        var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        using var issued = await http.GetAsync(tokenPath);
        var body = await issued.Content.ReadAsStringAsync();
        if (!issued.IsSuccessStatusCode)
            return http;
        using var doc = JsonDocument.Parse(body);
        http.DefaultRequestHeaders.Add(doc.RootElement.GetProperty("headerName").GetString()!, doc.RootElement.GetProperty("requestToken").GetString());
        return http;
    }

    public const string InterventionsAntiforgery = "ui/hr-contracts/api/process-interventions/antiforgery";

    /// <summary>The open intervention of a saga (its correlation), polled.</summary>
    public static async Task<Guid?> OpenInterventionAsync(string sagaType, Guid correlation, TimeSpan window)
    {
        var deadline = DateTime.UtcNow + window;
        do
        {
            var id = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
                $"SELECT \"Id\" FROM \"ProcessInterventions\" WHERE \"SagaType\"='{sagaType}' AND \"CorrelationId\"='{correlation:D}' AND \"Status\"='Open' LIMIT 1;");
            if (Guid.TryParse(id, out var intervention))
                return intervention;
            await Task.Delay(TimeSpan.FromSeconds(2));
        } while (DateTime.UtcNow < deadline);

        return null;
    }

    /// <summary><c>POST api/process-interventions/{id}/resume</c> (or <c>cancel</c>, with a reason), as <paramref name="persona"/>.</summary>
    public static async Task<HttpStatusCode> InterventionAsync(string persona, Guid intervention, string action, string? reason = null)
    {
        using var http = await AntiforgeryClientAsync(persona, InterventionsAntiforgery);
        var path = $"ui/hr-contracts/api/process-interventions/{intervention:D}/{action}";
        using var response = reason is null
            ? await http.PostAsync(path, null)
            : await http.PostAsync(path, new StringContent(JsonSerializer.Serialize(new { reason }), Encoding.UTF8, "application/json"));
        return response.StatusCode;
    }
}
