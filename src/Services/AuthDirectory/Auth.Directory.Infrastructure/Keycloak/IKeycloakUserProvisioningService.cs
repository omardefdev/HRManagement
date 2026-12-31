namespace Auth.Directory.Infrastructure.Keycloak;

public interface IKeycloakUserProvisioningService
{
    /// <summary>Creates or reconciles a Keycloak user when directory sync is enabled.</summary>
    Task<KeycloakProvisionResult> TryEnsureUserAsync(
        string username,
        string email,
        string displayName,
        Guid employeeId,
        Guid? scopeOrgUnitId = null,
        Guid? tenantId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Disables a Keycloak user account (a partial update: the user's attributes stay) and ends its sessions.</summary>
    Task<KeycloakProvisionResult> TryDisableUserAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>Enables a Keycloak user account.</summary>
    Task<KeycloakProvisionResult> TryEnableUserAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>Assigns realm-level roles to a Keycloak user.</summary>
    Task<KeycloakProvisionResult> TryAssignRealmRolesAsync(string keycloakUserId, string[] roleNames, CancellationToken ct = default);

    /// <summary>Synchronises display name and email on the Keycloak user.</summary>
    Task<KeycloakProvisionResult> TrySyncUserInfoAsync(string keycloakUserId, string displayName, string email, CancellationToken ct = default);

    /// <summary>PLAN-52 (D-52-4): removes the <c>scope_org_unit_id</c> attribute of a transferred restricted user; his other attributes stay.</summary>
    Task<KeycloakProvisionResult> TryClearScopeAttributeAsync(string keycloakUserId, CancellationToken ct = default);

    // ── PLAN-62 (SEP-C): the calls of the cut-off, the compensation, the provisioning and the readiness check. Each names its outcome.

    /// <summary>The id of the user whose username is exactly <paramref name="username"/>: Succeeded (Detail = id), NotFound, Disabled or Failed.</summary>
    Task<KeycloakProvisionResult> FindUserIdByUsernameAsync(string username, CancellationToken ct = default);

    /// <summary>The user's enabled flag and attributes.</summary>
    Task<KeycloakCall<KeycloakUserInfo>> GetUserAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>The user's direct realm role mappings (names).</summary>
    Task<KeycloakCall<IReadOnlyList<string>>> GetRealmRolesAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>Removes the named realm role mappings of the user (a name it does not hold is ignored).</summary>
    Task<KeycloakProvisionResult> RemoveRealmRolesAsync(string keycloakUserId, IReadOnlyCollection<string> roleNames, CancellationToken ct = default);

    /// <summary>Ends every online session of the user (Keycloak also refuses the refresh tokens issued before it).</summary>
    Task<KeycloakProvisionResult> LogoutAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>Revokes the user's offline sessions: each client's grant (consent and offline tokens) is removed.</summary>
    Task<KeycloakProvisionResult> RevokeOfflineSessionsAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>How many sessions the user still has: online, and the clients that hold an offline token for him.</summary>
    Task<KeycloakCall<KeycloakSessionCount>> CountSessionsAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>
    /// Sets the named attributes on the user, keeping every other field and attribute (the whole representation is read and written back,
    /// as PLAN-52's scope removal does).
    /// </summary>
    Task<KeycloakProvisionResult> MergeAttributesAsync(string keycloakUserId, IReadOnlyDictionary<string, string> attributes, CancellationToken ct = default);

    /// <summary>The readiness check's probe: a client token, then a users query (it needs <c>query-users</c>).</summary>
    Task<KeycloakProvisionResult> ProbeAdminAccessAsync(CancellationToken ct = default);

    /// <summary>PLAN-68 (P-5): one page of the realm's users with their attributes.</summary>
    Task<KeycloakCall<IReadOnlyList<KeycloakUserInfo>>> ListUsersAsync(int first, int max, CancellationToken ct = default);

    /// <summary>PLAN-68 (P-5): the ids of the users who hold a realm role directly.</summary>
    Task<KeycloakCall<IReadOnlyList<string>>> ListRealmRoleUserIdsAsync(string role, CancellationToken ct = default);

    /// <summary>
    /// PLAN-68 (review): whether the admin API shows a user's <paramref name="attribute"/>: the realm's user profile declares it with an
    /// admin permission, or lets the admin see unmanaged attributes. When it does not, the attribute is stored but every user reads
    /// as without it.
    /// </summary>
    Task<KeycloakCall<bool>> AttributeVisibleToAdminAsync(string attribute, CancellationToken ct = default);

    /// <summary>PLAN-82 (P-9): whether Keycloak holds a password for the user (its credentials' kinds are read, never a value).</summary>
    Task<KeycloakCall<bool>> HasPasswordAsync(string keycloakUserId, CancellationToken ct = default);

    /// <summary>PLAN-82 (P-9): sets a password that Keycloak asks the user to replace at his next sign-in. Written to no log.</summary>
    Task<KeycloakProvisionResult> SetTemporaryPasswordAsync(string keycloakUserId, string password, CancellationToken ct = default);
}

/// <summary>PLAN-62: what a Keycloak call came to.</summary>
public enum KeycloakOutcome
{
    Succeeded,

    /// <summary>The directory sync is off (<c>Keycloak:DirectorySync:Enabled</c> false): nothing was sent.</summary>
    Disabled,

    /// <summary>Keycloak answered 404, or the search found nobody.</summary>
    NotFound,

    Failed
}

/// <summary>
/// The result of a call. PLAN-62 names the outcome instead of two flags; <see cref="Attempted"/> and <see cref="Success"/> keep the meaning
/// today's callers read (a disabled sync is "not attempted" and "successful"). <see cref="IsTransient"/> is true for a failure that a retry
/// may cure (an HTTP error, a timeout, a 5xx); a 401 or a 403 of the admin client is not.
/// </summary>
public sealed record KeycloakProvisionResult(KeycloakOutcome Outcome, string? Detail, int? StatusCode = null, bool IsTransient = false)
{
    public bool Attempted => Outcome != KeycloakOutcome.Disabled;

    public bool Success => Outcome is KeycloakOutcome.Succeeded or KeycloakOutcome.Disabled;

    public static KeycloakProvisionResult Disabled() => new(KeycloakOutcome.Disabled, "sync disabled");
    public static KeycloakProvisionResult Succeeded(string? id) => new(KeycloakOutcome.Succeeded, id);
    public static KeycloakProvisionResult NotFound(string? detail = null) => new(KeycloakOutcome.NotFound, detail ?? "not found", 404);

    /// <summary>PLAN-52: <see cref="IKeycloakUserProvisioningService.TryClearScopeAttributeAsync"/> removed the attribute (the user had one).</summary>
    public const string ScopeRemoved = "scope removed";

    /// <summary>PLAN-52: the user had no scope attribute; nothing was written.</summary>
    public const string ScopeAbsent = "no scope";

    public bool RemovedScope => Success && Detail == ScopeRemoved;

    /// <summary>A failure; a <paramref name="statusCode"/> of 5xx (or none, with <paramref name="transient"/>) is transient.</summary>
    public static KeycloakProvisionResult Failed(string error, int? statusCode = null, bool transient = false) =>
        new(KeycloakOutcome.Failed, error, statusCode, transient || statusCode is >= 500);

    /// <summary>The admin client was refused (401 or 403): a missing secret or a missing realm-management role. Never transient.</summary>
    public bool IsAdminRefused => Outcome == KeycloakOutcome.Failed && StatusCode is 401 or 403;
}

/// <summary>A result with a value (set when the outcome is <see cref="KeycloakOutcome.Succeeded"/>).</summary>
public sealed record KeycloakCall<T>(KeycloakProvisionResult Result, T? Value)
{
    public static KeycloakCall<T> Of(T value) => new(KeycloakProvisionResult.Succeeded(null), value);
    public static KeycloakCall<T> From(KeycloakProvisionResult result) => new(result, default);
}

/// <summary>The part of a Keycloak user the lifecycle reads.</summary>
/// <summary>A realm user; <paramref name="ServiceAccountClientId"/> is Keycloak's <c>serviceAccountClientLink</c> (set for a client's service account only).</summary>
public sealed record KeycloakUserInfo(
    string Id, string Username, bool Enabled, IReadOnlyDictionary<string, string[]> Attributes, string? ServiceAccountClientId = null,
    IReadOnlyList<string>? RequiredActions = null)
{
    /// <summary>Keycloak still waits for the user to choose a password of his own.</summary>
    public bool MustChoosePassword => RequiredActions?.Contains("UPDATE_PASSWORD", StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>The service account of a client, by Keycloak's own link, never by the user's name.</summary>
    public bool IsServiceAccount => !string.IsNullOrEmpty(ServiceAccountClientId);

    public string? Attribute(string name) =>
        Attributes.TryGetValue(name, out var values) && values.Length > 0 ? values[0] : null;
}

/// <summary>Online sessions, and the clients that hold an offline token for the user.</summary>
public sealed record KeycloakSessionCount(int Online, int OfflineClients)
{
    public bool None => Online == 0 && OfflineClients == 0;
}
