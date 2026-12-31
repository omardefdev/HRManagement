using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Auth.Directory.Infrastructure.Keycloak;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-62: a Keycloak 24 admin API in memory, at the HTTP level, for the real <see cref="KeycloakUserProvisioningService"/>: the token
/// endpoint, users (search, read, create, partial update), realm role mappings, sessions, logout and grants (consents and offline tokens).
/// A failure is planted per call (<see cref="FailWith"/>, <see cref="Down"/>); every call is recorded.
/// </summary>
public sealed class Sep062FakeKeycloak : HttpMessageHandler
{
    public const string Realm = "hrmanagement";
    public const string Authority = "http://keycloak.test/realms/" + Realm;

    public sealed class User
    {
        public string Id { get; init; } = Guid.NewGuid().ToString();
        public string Username { get; init; } = "";
        public bool Enabled { get; set; } = true;
        public Dictionary<string, string[]> Attributes { get; } = new();
        public List<string> Roles { get; } = new();
        public int Sessions { get; set; }
        public HashSet<string> OfflineClients { get; } = new();
        public HashSet<string> Consents { get; } = new();

        /// <summary>PLAN-82: the password Keycloak holds; none for a user who never had one. The API answers its kind only, never it.</summary>
        public string? Password { get; set; }

        public List<string> RequiredActions { get; } = new();

        /// <summary>PLAN-68: the client whose service account this user is (Keycloak's serviceAccountClientLink); null for a person.</summary>
        public string? ServiceAccountClient { get; init; }
    }

    /// <summary>PLAN-68: GET users/profile answers this status and body (by default: tenant_id declared, the admin sees it).</summary>
    public HttpStatusCode UserProfileStatus { get; set; } = HttpStatusCode.OK;

    public string UserProfileJson { get; set; } =
        """{"attributes":[{"name":"username"},{"name":"tenant_id","permissions":{"view":["admin","user"],"edit":["admin"]}}]}""";

    public List<User> Users { get; } = new();
    public HashSet<string> RealmRoles { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "default-roles-hrmanagement", "offline_access", "hr-employee", "hr-core", "hr-admin", "auth-directory", "payroll"
    };

    /// <summary>Every call, as "METHOD path".</summary>
    public List<string> Calls { get; } = new();

    /// <summary>A status for the calls whose "METHOD path" contains the key (first match wins).</summary>
    public Dictionary<string, HttpStatusCode> FailWith { get; } = new();

    /// <summary>Keycloak does not answer at all (an HTTP failure on the wire).</summary>
    public bool Down { get; set; }

    /// <summary>The user ignores a disable (a Keycloak that answers 204 and keeps the user enabled).</summary>
    public bool IgnoreDisable { get; set; }

    /// <summary>A user that was created but drops attributes the live profile does not declare.</summary>
    public HashSet<string> DroppedAttributes { get; } = new();

    public User Add(string username, Guid? employeeId = null, bool enabled = true, params string[] roles)
    {
        var user = new User { Username = username.ToLowerInvariant(), Enabled = enabled };
        if (employeeId is Guid e)
            user.Attributes["employee_id"] = [e.ToString("D")];
        user.Roles.Add("default-roles-hrmanagement");
        user.Roles.AddRange(roles);
        Users.Add(user);
        return user;
    }

    public User? Find(string id) => Users.FirstOrDefault(u => u.Id == id);

    public KeycloakUserProvisioningService Client(IConfiguration configuration) =>
        new(new HttpClient(this, disposeHandler: false), configuration, NullLogger<KeycloakUserProvisioningService>.Instance);

    public static IConfiguration Configuration(bool enabled = true, bool required = true, IDictionary<string, string?>? extra = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Keycloak:Authority"] = Authority,
            ["Keycloak:DirectorySync:Enabled"] = enabled ? "true" : "false",
            ["Keycloak:DirectorySync:Required"] = required ? "true" : "false",
            ["Keycloak:DirectorySync:AdminClientId"] = "directory-sync",
            ["Keycloak:DirectorySync:AdminClientSecret"] = "unit-" + Guid.NewGuid().ToString("N"),
            ["Keycloak:DirectorySync:DefaultRealmRoles:0"] = "hr-employee"
        };
        if (extra is not null)
            foreach (var (k, v) in extra)
                values[k] = v;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var call = $"{request.Method} {path}{request.RequestUri.Query}";
        Calls.Add(call);
        if (Down)
            throw new HttpRequestException("connection refused (fake)");
        foreach (var (key, status) in FailWith)
            if (call.Contains(key, StringComparison.Ordinal))
                return new HttpResponseMessage(status);

        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        if (path.EndsWith("/protocol/openid-connect/token", StringComparison.Ordinal))
            return Json(new { access_token = "fake-access", expires_in = 300 });

        const string admin = "/admin/realms/" + Realm + "/";
        if (!path.StartsWith(admin, StringComparison.Ordinal))
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        var segments = path[admin.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();

        if (segments is ["roles"])
            return Json(RealmRoles.Select(r => new { id = "role-" + r, name = r }));

        if (segments is ["users"] && request.Method == HttpMethod.Get)
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            var username = query["username"];
            var found = username is null ? Users : Users.Where(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase)).ToList();
            // PLAN-68: a page of the realm (first/max), each user with its attributes, as briefRepresentation=false answers.
            var first = int.TryParse(query["first"], out var f) ? f : 0;
            var max = int.TryParse(query["max"], out var m) ? m : 100;
            return Json(found.Skip(first).Take(max).Select(u => new
            {
                id = u.Id,
                username = u.Username,
                enabled = u.Enabled,
                attributes = u.Attributes,
                serviceAccountClientLink = u.ServiceAccountClient
            }));
        }

        if (segments is ["users", "profile"] && request.Method == HttpMethod.Get)
            return new HttpResponseMessage(UserProfileStatus)
            {
                Content = new StringContent(UserProfileJson, System.Text.Encoding.UTF8, "application/json")
            };

        if (segments is ["roles", var roleName, "users"] && request.Method == HttpMethod.Get)
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            return Json(Users.Where(u => u.Roles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
                .Skip(int.TryParse(query["first"], out var from) ? from : 0).Take(int.TryParse(query["max"], out var most) ? most : 100)
                .Select(u => new { id = u.Id, username = u.Username }));
        }

        if (segments is ["users"] && request.Method == HttpMethod.Post)
        {
            var node = JsonNode.Parse(body!)!.AsObject();
            var username = node["username"]!.GetValue<string>().ToLowerInvariant();
            if (Users.Any(u => u.Username == username))
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            var user = new User { Username = username, Enabled = node["enabled"]?.GetValue<bool>() ?? true };
            user.Roles.Add("default-roles-hrmanagement");
            if (node["attributes"] is JsonObject attrs)
                foreach (var (name, value) in attrs)
                    if (!DroppedAttributes.Contains(name))
                        user.Attributes[name] = value!.AsArray().Select(v => v!.GetValue<string>()).ToArray();
            Users.Add(user);
            var created = new HttpResponseMessage(HttpStatusCode.Created);
            created.Headers.Location = new Uri($"http://keycloak.test{admin}users/{user.Id}");
            return created;
        }

        if (segments.Length < 2 || segments[0] != "users")
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        var target = Find(segments[1]);
        if (target is null)
            return new HttpResponseMessage(HttpStatusCode.NotFound);

        switch (segments.Length, request.Method.Method)
        {
            case (2, "GET"):
                return Json(new
                {
                    id = target.Id,
                    username = target.Username,
                    enabled = target.Enabled,
                    attributes = target.Attributes,
                    requiredActions = target.RequiredActions
                });
            case (2, "PUT"):
                {
                    var node = JsonNode.Parse(body!)!.AsObject();
                    if (node["enabled"] is JsonNode enabled && !(IgnoreDisable && !enabled.GetValue<bool>()))
                        target.Enabled = enabled.GetValue<bool>();
                    if (node["attributes"] is JsonObject attrs)
                    {
                        target.Attributes.Clear();
                        foreach (var (name, value) in attrs)
                            target.Attributes[name] = value!.AsArray().Select(v => v!.GetValue<string>()).ToArray();
                    }

                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }
        }

        var rest = string.Join('/', segments.Skip(2));
        switch (rest, request.Method.Method)
        {
            case ("role-mappings/realm", "GET"):
                return Json(target.Roles.Select(r => new { id = "role-" + r, name = r }));
            case ("role-mappings/realm", "DELETE"):
                foreach (var name in JsonNode.Parse(body!)!.AsArray().Select(n => n!["name"]!.GetValue<string>()))
                    target.Roles.RemoveAll(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("role-mappings/realm", "POST"):
                foreach (var name in JsonNode.Parse(body!)!.AsArray().Select(n => n!["name"]!.GetValue<string>()))
                    if (!target.Roles.Contains(name, StringComparer.OrdinalIgnoreCase))
                        target.Roles.Add(name);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("credentials", "GET"):
                return Json(target.Password is null ? [] : new[] { new { id = "c1", type = "password" } });
            case ("reset-password", "PUT"):
                {
                    var password = JsonNode.Parse(body!)!;
                    target.Password = password["value"]!.GetValue<string>();
                    if (password["temporary"]!.GetValue<bool>() && !target.RequiredActions.Contains("UPDATE_PASSWORD"))
                        target.RequiredActions.Add("UPDATE_PASSWORD");
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }
            case ("logout", "POST"):
                target.Sessions = 0;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("sessions", "GET"):
                return Json(Enumerable.Range(0, target.Sessions).Select(i => new { id = $"s{i}" }));
            case ("consents", "GET"):
                return Json(target.OfflineClients.Union(target.Consents).Select(c => new
                {
                    clientId = c,
                    additionalGrants = target.OfflineClients.Contains(c) ? new object[] { new { key = "Offline Token" } } : Array.Empty<object>()
                }));
        }

        if (segments.Length == 4 && segments[2] == "consents" && request.Method == HttpMethod.Delete)
        {
            target.OfflineClients.Remove(segments[3]);
            target.Consents.Remove(segments[3]);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(object value) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
}
