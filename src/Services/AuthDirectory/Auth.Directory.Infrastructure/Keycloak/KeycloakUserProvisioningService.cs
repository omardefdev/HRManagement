using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Keycloak;

/// <summary>
/// Keycloak Admin REST (service-account client in the same realm). Disabled unless Keycloak:DirectorySync:Enabled is true.
/// PLAN-62: every call names its outcome (<see cref="KeycloakOutcome"/>) and whether a failure is transient; the client token is kept for
/// the lifetime of this instance (one consumer or one request), so a cut-off of eight calls asks Keycloak for one token.
/// </summary>
public sealed class KeycloakUserProvisioningService : IKeycloakUserProvisioningService
{
    /// <summary>PLAN-50: the user attribute the realm's <c>employee_id</c> mapper reads (docker/keycloak/realm-manifest.json).</summary>
    public const string EmployeeIdAttribute = "employee_id";

    /// <summary>The user attribute the realm's <c>tenant_id</c> mapper reads.</summary>
    public const string TenantIdAttribute = "tenant_id";

    /// <summary>The user attribute the realm's <c>scope_org_unit_id</c> mapper reads (docker/keycloak/realm-manifest.json).</summary>
    public const string ScopeOrgUnitAttribute = "scope_org_unit_id";

    private readonly HttpClient _http;
    private readonly IConfiguration _configuration;
    private readonly ILogger<KeycloakUserProvisioningService> _logger;
    private string? _token;
    private DateTime _tokenExpiresAt;

    public KeycloakUserProvisioningService(
        HttpClient http,
        IConfiguration configuration,
        ILogger<KeycloakUserProvisioningService> logger)
    {
        _http = http;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<KeycloakProvisionResult> TryEnsureUserAsync(
        string username,
        string email,
        string displayName,
        Guid employeeId,
        Guid? scopeOrgUnitId = null,
        Guid? tenantId = null,
        CancellationToken cancellationToken = default)
    {
        // PLAN-50 (D-50-2): employee_id, the name the realm's user profile declares and its token mapper reads (it was employeeId, which
        // the profile does not declare, so Keycloak dropped it and the user's token carried no employee_id).
        var attributes = new Dictionary<string, string[]>
        {
            [EmployeeIdAttribute] = [employeeId.ToString("D")]
        };
        if (scopeOrgUnitId.HasValue)
            attributes[ScopeOrgUnitAttribute] = [scopeOrgUnitId.Value.ToString("D")];
        if (tenantId.HasValue)
            attributes[TenantIdAttribute] = [tenantId.Value.ToString("D")];

        // PLAN-62: Keycloak 24's user profile requires the first and last names of a user (role "user"); without them the account is
        // "not fully set up" and the person cannot sign in. The display name is split: its first word, then the rest (or the same word).
        var (firstName, lastName) = SplitName(displayName.Length > 0 ? displayName : username);
        var payload = new
        {
            username,
            email,
            enabled = true,
            emailVerified = false,
            firstName,
            lastName,
            attributes
        };

        var (result, response) = await SendAsync(HttpMethod.Post, "users", JsonContent.Create(payload), "create user", cancellationToken);
        using (response)
        {
            if (response is null)
                return result;

            if (response.IsSuccessStatusCode)
            {
                var id = response.Headers.Location?.Segments.LastOrDefault()?.Trim('/');
                return KeycloakProvisionResult.Succeeded(id);
            }

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                // The caller links the existing user by its username and checks its employee_id (PLAN-62 IdentityProvisioningService).
                _logger.LogInformation("Keycloak user already exists (409); the caller links it by its username.");
                return KeycloakProvisionResult.Succeeded(null);
            }

            return Fail("create user", response.StatusCode);
        }
    }

    public async Task<KeycloakProvisionResult> TryDisableUserAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var result = await SetUserEnabledAsync(keycloakUserId, false, ct);
        if (result.Outcome == KeycloakOutcome.Succeeded)
        {
            var logout = await LogoutAsync(keycloakUserId, ct);
            if (logout.Outcome == KeycloakOutcome.Failed)
                _logger.LogWarning("Keycloak DirectorySync: session revoke failed after disable: {Detail}", logout.Detail);
        }

        return result;
    }

    public Task<KeycloakProvisionResult> TryEnableUserAsync(string keycloakUserId, CancellationToken ct = default)
        => SetUserEnabledAsync(keycloakUserId, true, ct);

    public async Task<KeycloakProvisionResult> TryAssignRealmRolesAsync(string keycloakUserId, string[] roleNames, CancellationToken ct = default)
    {
        var (listResult, listResponse) = await SendAsync(HttpMethod.Get, "roles?briefRepresentation=true&max=500", null, "list roles", ct);
        using (listResponse)
        {
            if (listResponse is null)
                return listResult;
            if (!listResponse.IsSuccessStatusCode)
                return Fail("list roles", listResponse.StatusCode);

            var roleMappings = new List<object>();
            using var doc = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync(ct));
            foreach (var role in doc.RootElement.EnumerateArray())
            {
                var name = role.GetProperty("name").GetString();
                if (roleNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                    roleMappings.Add(new { id = role.GetProperty("id").GetString(), name });
            }

            if (roleMappings.Count == 0)
                return KeycloakProvisionResult.Succeeded("no matching roles found");

            var (assignResult, assignResponse) = await SendAsync(
                HttpMethod.Post, $"users/{Escape(keycloakUserId)}/role-mappings/realm", JsonContent.Create(roleMappings), "assign roles", ct);
            using (assignResponse)
            {
                if (assignResponse is null)
                    return assignResult;
                return assignResponse.IsSuccessStatusCode
                    ? KeycloakProvisionResult.Succeeded($"assigned {roleMappings.Count} roles")
                    : Fail("assign roles", assignResponse.StatusCode);
            }
        }
    }

    public async Task<KeycloakProvisionResult> TrySyncUserInfoAsync(string keycloakUserId, string displayName, string email, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(
            HttpMethod.Put, $"users/{Escape(keycloakUserId)}", JsonContent.Create(new { firstName = displayName, email }), "sync user info", ct);
        using (response)
        {
            if (response is null)
                return result;
            return response.IsSuccessStatusCode
                ? KeycloakProvisionResult.Succeeded(keycloakUserId)
                : Fail("sync user info", response.StatusCode);
        }
    }

    /// <summary>
    /// A partial update (<c>{"enabled": …}</c>): Keycloak 24 keeps every attribute of a user whose update carries no attribute map, so the
    /// user's employee_id, tenant_id and scope stay, even an attribute the live profile does not declare.
    /// </summary>
    private async Task<KeycloakProvisionResult> SetUserEnabledAsync(string keycloakUserId, bool enabled, CancellationToken ct)
    {
        var (result, response) = await SendAsync(
            HttpMethod.Put, $"users/{Escape(keycloakUserId)}", JsonContent.Create(new { enabled }), $"set enabled={enabled}", ct);
        using (response)
        {
            if (response is null)
                return result;
            if (response.StatusCode == HttpStatusCode.NotFound)
                return KeycloakProvisionResult.NotFound("user not found");
            return response.IsSuccessStatusCode
                ? KeycloakProvisionResult.Succeeded(keycloakUserId)
                : Fail($"set enabled={enabled}", response.StatusCode);
        }
    }

    /// <summary>
    /// PLAN-52 (D-52-4, review 5): reads the user, drops <see cref="ScopeOrgUnitAttribute"/> from his attributes and writes the whole
    /// representation it read back (an admin update replaces the attribute map, and a realm with a user profile validates the whole user, so
    /// every other field and attribute goes back as it was). A user without the attribute is left alone (<see cref="KeycloakProvisionResult.ScopeAbsent"/>).
    /// </summary>
    public async Task<KeycloakProvisionResult> TryClearScopeAttributeAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var path = $"users/{Escape(keycloakUserId)}";
        var (readResult, current) = await SendAsync(HttpMethod.Get, path, null, "read user", ct);
        using (current)
        {
            if (current is null)
                return readResult;
            if (!current.IsSuccessStatusCode)
                return Fail("read user", current.StatusCode);

            var user = JsonNode.Parse(await current.Content.ReadAsStringAsync(ct))?.AsObject();
            var attributes = user?["attributes"]?.AsObject();
            if (user is null || attributes is null || !attributes.ContainsKey(ScopeOrgUnitAttribute))
                return KeycloakProvisionResult.Succeeded(KeycloakProvisionResult.ScopeAbsent);

            attributes.Remove(ScopeOrgUnitAttribute);
            var (writeResult, response) = await SendAsync(
                HttpMethod.Put, path, new StringContent(user.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), "clear scope", ct);
            using (response)
            {
                if (response is null)
                    return writeResult;
                return response.IsSuccessStatusCode
                    ? KeycloakProvisionResult.Succeeded(KeycloakProvisionResult.ScopeRemoved)
                    : Fail("clear scope", response.StatusCode);
            }
        }
    }

    public async Task<KeycloakProvisionResult> MergeAttributesAsync(
        string keycloakUserId, IReadOnlyDictionary<string, string> attributes, CancellationToken ct = default)
    {
        var path = $"users/{Escape(keycloakUserId)}";
        var (readResult, current) = await SendAsync(HttpMethod.Get, path, null, "read user", ct);
        using (current)
        {
            if (current is null)
                return readResult;
            if (current.StatusCode == HttpStatusCode.NotFound)
                return KeycloakProvisionResult.NotFound("user not found");
            if (!current.IsSuccessStatusCode)
                return Fail("read user", current.StatusCode);

            var user = JsonNode.Parse(await current.Content.ReadAsStringAsync(ct))?.AsObject()
                ?? throw new InvalidOperationException("empty user representation");
            if (user["attributes"] is not JsonObject map)
            {
                map = new JsonObject();
                user["attributes"] = map;
            }

            foreach (var (name, value) in attributes)
                map[name] = new JsonArray(value);

            var (writeResult, response) = await SendAsync(
                HttpMethod.Put, path, new StringContent(user.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), "write attributes", ct);
            using (response)
            {
                if (response is null)
                    return writeResult;
                return response.IsSuccessStatusCode
                    ? KeycloakProvisionResult.Succeeded(keycloakUserId)
                    : Fail("write attributes", response.StatusCode);
            }
        }
    }

    public async Task<KeycloakProvisionResult> FindUserIdByUsernameAsync(string username, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(
            HttpMethod.Get, $"users?username={Uri.EscapeDataString(username)}&exact=true&briefRepresentation=true", null, "find user", ct);
        using (response)
        {
            if (response is null)
                return result;
            if (!response.IsSuccessStatusCode)
                return Fail("find user", response.StatusCode);

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            foreach (var user in doc.RootElement.EnumerateArray())
            {
                // exact=true matches the whole username; compared again, case-insensitively (Keycloak stores usernames in lower case).
                if (string.Equals(user.GetProperty("username").GetString(), username, StringComparison.OrdinalIgnoreCase))
                    return KeycloakProvisionResult.Succeeded(user.GetProperty("id").GetString());
            }

            return KeycloakProvisionResult.NotFound("no user of that username");
        }
    }

    public async Task<KeycloakCall<KeycloakUserInfo>> GetUserAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(HttpMethod.Get, $"users/{Escape(keycloakUserId)}", null, "read user", ct);
        using (response)
        {
            if (response is null)
                return KeycloakCall<KeycloakUserInfo>.From(result);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return KeycloakCall<KeycloakUserInfo>.From(KeycloakProvisionResult.NotFound("user not found"));
            if (!response.IsSuccessStatusCode)
                return KeycloakCall<KeycloakUserInfo>.From(Fail("read user", response.StatusCode));

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return KeycloakCall<KeycloakUserInfo>.Of(ParseUser(doc.RootElement, keycloakUserId));
        }
    }

    /// <summary>PLAN-68 (P-5): one page of the realm's users with their attributes (the full representation).</summary>
    public async Task<KeycloakCall<IReadOnlyList<KeycloakUserInfo>>> ListUsersAsync(int first, int max, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(HttpMethod.Get,
            $"users?briefRepresentation=false&first={Math.Max(0, first)}&max={Math.Clamp(max, 1, 500)}", null, "list users", ct);
        using (response)
        {
            if (response is null)
                return KeycloakCall<IReadOnlyList<KeycloakUserInfo>>.From(result);
            if (!response.IsSuccessStatusCode)
                return KeycloakCall<IReadOnlyList<KeycloakUserInfo>>.From(Fail("list users", response.StatusCode));
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return KeycloakCall<IReadOnlyList<KeycloakUserInfo>>.Of(
                doc.RootElement.EnumerateArray().Select(u => ParseUser(u, string.Empty)).ToList());
        }
    }

    private const int RoleHoldersPage = 1000;
    private const int RoleHoldersPages = 20;

    /// <summary>PLAN-68 (P-5): the ids of the users who hold a realm role directly. PLAN-82: read page by page, for a role a whole agency holds.</summary>
    public async Task<KeycloakCall<IReadOnlyList<string>>> ListRealmRoleUserIdsAsync(string role, CancellationToken ct = default)
    {
        var holders = new List<string>();
        for (var page = 0; page < RoleHoldersPages; page++)
        {
            var (result, response) = await SendAsync(HttpMethod.Get,
                $"roles/{Escape(role)}/users?briefRepresentation=true&first={page * RoleHoldersPage}&max={RoleHoldersPage}", null, "list role users", ct);
            using (response)
            {
                if (response is null)
                    return KeycloakCall<IReadOnlyList<string>>.From(result);
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return KeycloakCall<IReadOnlyList<string>>.Of([]);
                if (!response.IsSuccessStatusCode)
                    return KeycloakCall<IReadOnlyList<string>>.From(Fail("list role users", response.StatusCode));
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                holders.AddRange(doc.RootElement.EnumerateArray()
                    .Select(u => u.TryGetProperty("id", out var id) ? id.GetString() ?? string.Empty : string.Empty)
                    .Where(id => id.Length > 0));
                if (doc.RootElement.GetArrayLength() < RoleHoldersPage)
                    break;
            }
        }

        return KeycloakCall<IReadOnlyList<string>>.Of(holders);
    }

    private static KeycloakUserInfo ParseUser(JsonElement root, string fallbackId)
    {
        var attributes = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (root.TryGetProperty("attributes", out var attrs) && attrs.ValueKind == JsonValueKind.Object)
        {
            foreach (var attr in attrs.EnumerateObject())
            {
                attributes[attr.Name] = attr.Value.ValueKind == JsonValueKind.Array
                    ? attr.Value.EnumerateArray().Select(v => v.GetString() ?? string.Empty).ToArray()
                    : [attr.Value.ToString()];
            }
        }

        return new KeycloakUserInfo(
            root.TryGetProperty("id", out var id) ? id.GetString() ?? fallbackId : fallbackId,
            root.TryGetProperty("username", out var u) ? u.GetString() ?? string.Empty : string.Empty,
            root.TryGetProperty("enabled", out var e) && e.ValueKind == JsonValueKind.True,
            attributes,
            root.TryGetProperty("serviceAccountClientLink", out var link) && link.ValueKind == JsonValueKind.String ? link.GetString() : null,
            root.TryGetProperty("requiredActions", out var actions) && actions.ValueKind == JsonValueKind.Array
                ? actions.EnumerateArray().Select(a => a.GetString() ?? string.Empty).ToArray()
                : []);
    }

    /// <summary>PLAN-68 (review): the realm's user profile, read for whether the admin API shows <paramref name="attribute"/>.</summary>
    public async Task<KeycloakCall<bool>> AttributeVisibleToAdminAsync(string attribute, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(HttpMethod.Get, "users/profile", null, "read user profile", ct);
        using (response)
        {
            if (response is null)
                return KeycloakCall<bool>.From(result);
            if (!response.IsSuccessStatusCode)
                return KeycloakCall<bool>.From(Fail("read user profile", response.StatusCode));
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return KeycloakCall<bool>.Of(AdminSees(doc.RootElement, attribute));
        }
    }

    /// <summary>
    /// The profile shows <paramref name="attribute"/> to the admin API: declared with <c>admin</c> in its view or edit permission, or the
    /// unmanaged attributes are visible to the admin (ENABLED, ADMIN_VIEW, ADMIN_EDIT).
    /// </summary>
    public static bool AdminSees(JsonElement profile, string attribute)
    {
        if (profile.TryGetProperty("unmanagedAttributePolicy", out var policy)
            && policy.GetString() is "ENABLED" or "ADMIN_VIEW" or "ADMIN_EDIT")
            return true;
        if (!profile.TryGetProperty("attributes", out var attributes) || attributes.ValueKind != JsonValueKind.Array)
            return false;
        foreach (var declared in attributes.EnumerateArray())
        {
            if (!declared.TryGetProperty("name", out var name) || name.GetString() != attribute)
                continue;
            if (!declared.TryGetProperty("permissions", out var permissions) || permissions.ValueKind != JsonValueKind.Object)
                return false;
            foreach (var kind in new[] { "view", "edit" })
            {
                if (permissions.TryGetProperty(kind, out var roles) && roles.ValueKind == JsonValueKind.Array
                    && roles.EnumerateArray().Any(r => r.GetString() == "admin"))
                    return true;
            }
            return false;
        }
        return false;
    }

    public async Task<KeycloakCall<IReadOnlyList<string>>> GetRealmRolesAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var (result, mappings) = await ReadRealmRoleMappingsAsync(keycloakUserId, ct);
        return mappings is null
            ? KeycloakCall<IReadOnlyList<string>>.From(result)
            : KeycloakCall<IReadOnlyList<string>>.Of(mappings.Select(m => m.Name).ToList());
    }

    public async Task<KeycloakProvisionResult> RemoveRealmRolesAsync(
        string keycloakUserId, IReadOnlyCollection<string> roleNames, CancellationToken ct = default)
    {
        if (roleNames.Count == 0)
            return KeycloakProvisionResult.Succeeded("no role to remove");

        var (result, mappings) = await ReadRealmRoleMappingsAsync(keycloakUserId, ct);
        if (mappings is null)
            return result;

        var toRemove = mappings.Where(m => roleNames.Contains(m.Name, StringComparer.OrdinalIgnoreCase))
            .Select(m => new { id = m.Id, name = m.Name })
            .ToList();
        if (toRemove.Count == 0)
            return KeycloakProvisionResult.Succeeded("no role to remove");

        var (deleteResult, response) = await SendAsync(
            HttpMethod.Delete, $"users/{Escape(keycloakUserId)}/role-mappings/realm", JsonContent.Create(toRemove), "remove roles", ct);
        using (response)
        {
            if (response is null)
                return deleteResult;
            return response.IsSuccessStatusCode
                ? KeycloakProvisionResult.Succeeded($"removed {toRemove.Count} roles")
                : Fail("remove roles", response.StatusCode);
        }
    }

    public async Task<KeycloakProvisionResult> LogoutAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(HttpMethod.Post, $"users/{Escape(keycloakUserId)}/logout", null, "logout", ct);
        using (response)
        {
            if (response is null)
                return result;
            if (response.StatusCode == HttpStatusCode.NotFound)
                return KeycloakProvisionResult.NotFound("user not found");
            return response.IsSuccessStatusCode ? KeycloakProvisionResult.Succeeded(keycloakUserId) : Fail("logout", response.StatusCode);
        }
    }

    public async Task<KeycloakProvisionResult> RevokeOfflineSessionsAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var (result, grants) = await ReadGrantsAsync(keycloakUserId, ct);
        if (grants is null)
            return result;

        // Every grant goes: Keycloak lists a client here when the user consented to it or holds an offline token for it, and removing the
        // grant revokes both.
        var revoked = 0;
        foreach (var grant in grants)
        {
            var (deleteResult, response) = await SendAsync(
                HttpMethod.Delete, $"users/{Escape(keycloakUserId)}/consents/{Uri.EscapeDataString(grant.ClientId)}", null, "revoke grant", ct);
            using (response)
            {
                if (response is null)
                    return deleteResult;
                if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
                    return Fail("revoke grant", response.StatusCode);
            }

            revoked++;
        }

        return KeycloakProvisionResult.Succeeded($"revoked {revoked} grants");
    }

    public async Task<KeycloakCall<KeycloakSessionCount>> CountSessionsAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var (sessionsResult, response) = await SendAsync(HttpMethod.Get, $"users/{Escape(keycloakUserId)}/sessions", null, "read sessions", ct);
        int online;
        using (response)
        {
            if (response is null)
                return KeycloakCall<KeycloakSessionCount>.From(sessionsResult);
            if (!response.IsSuccessStatusCode)
                return KeycloakCall<KeycloakSessionCount>.From(Fail("read sessions", response.StatusCode));
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            online = doc.RootElement.GetArrayLength();
        }

        var (grantsResult, grants) = await ReadGrantsAsync(keycloakUserId, ct);
        if (grants is null)
            return KeycloakCall<KeycloakSessionCount>.From(grantsResult);

        return KeycloakCall<KeycloakSessionCount>.Of(new KeycloakSessionCount(online, grants.Count(g => g.HasOfflineToken)));
    }

    public async Task<KeycloakCall<bool>> HasPasswordAsync(string keycloakUserId, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(HttpMethod.Get, $"users/{Escape(keycloakUserId)}/credentials", null, "read credentials", ct);
        using (response)
        {
            if (response is null)
                return KeycloakCall<bool>.From(result);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return KeycloakCall<bool>.From(KeycloakProvisionResult.NotFound("user not found"));
            if (!response.IsSuccessStatusCode)
                return KeycloakCall<bool>.From(Fail("read credentials", response.StatusCode));
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return KeycloakCall<bool>.Of(doc.RootElement.EnumerateArray()
                .Any(c => c.TryGetProperty("type", out var type) && type.GetString() == "password"));
        }
    }

    public async Task<KeycloakProvisionResult> SetTemporaryPasswordAsync(string keycloakUserId, string password, CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(
            HttpMethod.Put, $"users/{Escape(keycloakUserId)}/reset-password",
            JsonContent.Create(new { type = "password", value = password, temporary = true }), "set temporary password", ct);
        using (response)
        {
            if (response is null)
                return result;
            return response.IsSuccessStatusCode
                ? KeycloakProvisionResult.Succeeded(keycloakUserId)
                : Fail("set temporary password", response.StatusCode);
        }
    }

    public async Task<KeycloakProvisionResult> ProbeAdminAccessAsync(CancellationToken ct = default)
    {
        var (result, response) = await SendAsync(HttpMethod.Get, "users?max=1&briefRepresentation=true", null, "users query", ct);
        using (response)
        {
            if (response is null)
                return result;
            return response.IsSuccessStatusCode ? KeycloakProvisionResult.Succeeded("users query answered") : Fail("users query", response.StatusCode);
        }
    }

    private sealed record RoleMapping(string Id, string Name);

    private sealed record Grant(string ClientId, bool HasOfflineToken);

    private async Task<(KeycloakProvisionResult Result, List<RoleMapping>? Mappings)> ReadRealmRoleMappingsAsync(string keycloakUserId, CancellationToken ct)
    {
        var (result, response) = await SendAsync(HttpMethod.Get, $"users/{Escape(keycloakUserId)}/role-mappings/realm", null, "read roles", ct);
        using (response)
        {
            if (response is null)
                return (result, null);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (KeycloakProvisionResult.NotFound("user not found"), null);
            if (!response.IsSuccessStatusCode)
                return (Fail("read roles", response.StatusCode), null);

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var list = doc.RootElement.EnumerateArray()
                .Select(r => new RoleMapping(r.GetProperty("id").GetString() ?? string.Empty, r.GetProperty("name").GetString() ?? string.Empty))
                .ToList();
            return (KeycloakProvisionResult.Succeeded(null), list);
        }
    }

    private async Task<(KeycloakProvisionResult Result, List<Grant>? Grants)> ReadGrantsAsync(string keycloakUserId, CancellationToken ct)
    {
        var (result, response) = await SendAsync(HttpMethod.Get, $"users/{Escape(keycloakUserId)}/consents", null, "read grants", ct);
        using (response)
        {
            if (response is null)
                return (result, null);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (KeycloakProvisionResult.NotFound("user not found"), null);
            if (!response.IsSuccessStatusCode)
                return (Fail("read grants", response.StatusCode), null);

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var grants = new List<Grant>();
            foreach (var grant in doc.RootElement.EnumerateArray())
            {
                var clientId = grant.TryGetProperty("clientId", out var c) ? c.GetString() : null;
                if (string.IsNullOrEmpty(clientId))
                    continue;
                var offline = grant.TryGetProperty("additionalGrants", out var extra)
                    && extra.ValueKind == JsonValueKind.Array
                    && extra.EnumerateArray().Any(g => g.ValueKind == JsonValueKind.Object
                        && g.TryGetProperty("key", out var k)
                        && (k.GetString() ?? string.Empty).Contains("offline", StringComparison.OrdinalIgnoreCase));
                grants.Add(new Grant(clientId, offline));
            }

            return (KeycloakProvisionResult.Succeeded(null), grants);
        }
    }

    /// <summary>
    /// Sends one admin call. Returns a response to read (the caller disposes it), or no response and the result that explains why: the sync
    /// is off, the configuration is incomplete, the token was refused, or the request failed on the wire (transient).
    /// </summary>
    private async Task<(KeycloakProvisionResult Result, HttpResponseMessage? Response)> SendAsync(
        HttpMethod method, string relativePath, HttpContent? content, string what, CancellationToken ct)
    {
        var sync = _configuration.GetSection("Keycloak:DirectorySync");
        if (!sync.GetValue("Enabled", false))
            return (KeycloakProvisionResult.Disabled(), null);

        if (!TryParseAuthority(_configuration["Keycloak:Authority"], out var baseUrl, out var realm))
        {
            _logger.LogWarning("Keycloak DirectorySync: invalid Keycloak:Authority");
            return (KeycloakProvisionResult.Failed("invalid authority"), null);
        }

        var token = await GetTokenAsync(baseUrl, realm, sync, ct);
        if (token.Result is not null)
            return (token.Result, null);

        using var request = new HttpRequestMessage(method, $"{baseUrl}/admin/realms/{realm}/{relativePath}") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        try
        {
            return (KeycloakProvisionResult.Succeeded(null), await _http.SendAsync(request, ct));
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _logger.LogWarning(ex, "Keycloak DirectorySync: {What} HTTP failed", what);
            return (KeycloakProvisionResult.Failed($"{what}: Keycloak did not answer", transient: true), null);
        }
    }

    private async Task<(KeycloakProvisionResult? Result, string? Value)> GetTokenAsync(
        string baseUrl, string realm, IConfigurationSection sync, CancellationToken ct)
    {
        if (_token is not null && DateTime.UtcNow < _tokenExpiresAt)
            return (null, _token);

        var clientId = sync["AdminClientId"];
        var clientSecret = sync["AdminClientSecret"];
        if (string.IsNullOrWhiteSpace(clientSecret))
            clientSecret = Environment.GetEnvironmentVariable("Keycloak__DirectorySync__AdminClientSecret");
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            _logger.LogWarning("Keycloak DirectorySync: missing AdminClientId or AdminClientSecret");
            return (KeycloakProvisionResult.Failed("missing admin client credentials", 401), null);
        }

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret
        });
        try
        {
            using var response = await _http.PostAsync($"{baseUrl}/realms/{realm}/protocol/openid-connect/token", form, ct);
            if (!response.IsSuccessStatusCode)
            {
                // 400/401 (invalid_client) is a wrong secret or a disabled client: no retry cures it.
                var status = (int)response.StatusCode;
                return (KeycloakProvisionResult.Failed("token request refused", status is 400 ? 401 : status), null);
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var value = doc.RootElement.TryGetProperty("access_token", out var t) ? t.GetString() : null;
            if (string.IsNullOrEmpty(value))
                return (KeycloakProvisionResult.Failed("empty access token", transient: true), null);
            var lifetime = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var seconds) ? seconds : 60;
            _token = value;
            _tokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(5, lifetime - 10));
            return (null, value);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _logger.LogWarning(ex, "Keycloak DirectorySync: token request failed");
            return (KeycloakProvisionResult.Failed("token request: Keycloak did not answer", transient: true), null);
        }
    }

    private KeycloakProvisionResult Fail(string what, HttpStatusCode status)
    {
        _logger.LogWarning("Keycloak DirectorySync: {What} answered {Status}", what, (int)status);
        return KeycloakProvisionResult.Failed($"{what}: status {(int)status}", (int)status);
    }

    /// <summary>The first word, and the rest of the name (the same word when the name has one).</summary>
    public static (string FirstName, string LastName) SplitName(string name)
    {
        var parts = name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => ("-", "-"),
            1 => (parts[0], parts[0]),
            _ => (parts[0], parts[1])
        };
    }

    private static string Escape(string keycloakUserId) => Uri.EscapeDataString(keycloakUserId);

    private static bool TryParseAuthority(string? authority, out string baseUrl, out string realm)
    {
        baseUrl = "";
        realm = "";
        if (string.IsNullOrWhiteSpace(authority))
            return false;

        var a = authority.TrimEnd('/');
        const string marker = "/realms/";
        var i = a.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return false;

        baseUrl = a[..i];
        realm = a[(i + marker.Length)..];
        return realm.Length > 0;
    }
}
