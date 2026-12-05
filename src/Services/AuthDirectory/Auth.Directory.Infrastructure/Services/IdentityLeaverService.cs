using System.Text.Json;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>What a cut-off did, per kind of local login of the employee.</summary>
public sealed class IdentityCutOffResult
{
    /// <summary>Logins whose Keycloak user is confirmed disabled with no session (now, or before for this same separation).</summary>
    public int IdpDisabled { get; internal set; }

    /// <summary>Keycloak users found enabled and disabled by this call (the reconciliation counts them as drift).</summary>
    public int FoundEnabled { get; internal set; }

    /// <summary>Keycloak users already disabled for another reason: left as they are, no role taken, not owned by this separation.</summary>
    public int AlreadyDisabled { get; internal set; }

    /// <summary>Local logins with no Keycloak user: deactivated locally, listed by the drift report.</summary>
    public int NoIdpUser { get; internal set; }

    /// <summary>A Keycloak user of the login's username whose employee_id is not the employee's (or absent): left and listed.</summary>
    public int Unlinked { get; internal set; }

    /// <summary>The sync is off where it is not required: the logins were deactivated locally only.</summary>
    public int LocalOnly { get; internal set; }

    /// <summary>No local login, and no Keycloak user <c>u_{employeeId:N}</c> with the employee's employee_id (rule 2).</summary>
    public bool NoAccount { get; internal set; }

    public string Evidence
    {
        get
        {
            if (NoAccount)
                return "auth:no-account";
            if (LocalOnly > 0)
                return $"auth:local-only:{LocalOnly}";
            var parts = new List<string> { $"auth:idp-disabled:{IdpDisabled}" };
            if (AlreadyDisabled > 0) parts.Add($"auth:already-disabled:{AlreadyDisabled}");
            if (NoIdpUser > 0) parts.Add($"auth:no-idp-user:{NoIdpUser}");
            if (Unlinked > 0) parts.Add($"auth:unlinked:{Unlinked}");
            return string.Join(';', parts);
        }
    }
}

/// <summary>
/// PLAN-62 (§1, P-4): a leaver's access cut off in Keycloak itself, for every local login of the employee, in this order: link the
/// Keycloak user (by the login's own username, only when its employee_id is the employee's) → the realm roles read and their snapshot
/// committed on its own → every realm role removed but <c>default-roles-*</c> → <c>enabled=false</c> (a partial update: the attributes
/// stay) → the online sessions ended → the offline sessions revoked → confirmed (rule 1: the user reads disabled and has no session,
/// online or offline). Only then are <see cref="AuthUser.IdpDisabledAt"/> and <c>IsActive=false</c> saved, in the caller's transaction.
/// A failure throws (rule 3): <see cref="IdentityProviderUnavailableException"/> when a retry may cure it, otherwise
/// <see cref="IdentityLifecycleException"/>; nothing is ever acknowledged that Keycloak did not confirm.
/// Rule 4: nothing reads <see cref="AuthUser.IsActive"/> to let anyone in; Keycloak is the source.
/// </summary>
public sealed class IdentityLeaverService(
    AuthDirectoryDbContext db,
    IKeycloakUserProvisioningService keycloak,
    IIdentitySnapshotStore snapshots,
    IConfiguration configuration,
    ILogger<IdentityLeaverService> logger)
{
    private const string DefaultRolesPrefix = "default-roles-";

    public static string ProvisionedUsername(Guid employeeId) => $"u_{employeeId:N}";

    /// <summary>
    /// Cuts the employee's access off. <paramref name="separationRecordId"/> is the separation that takes the logins it finds active (its
    /// compensation alone gives them back); none for a status change or the reconciliation. Idempotent: a login confirmed before and still
    /// disabled in Keycloak is left as it is.
    /// </summary>
    public Task<IdentityCutOffResult> CutOffAsync(Guid employeeId, Guid? separationRecordId, CancellationToken ct = default) =>
        CutOffCoreAsync(employeeId, separationRecordId, null, ct);

    /// <summary>The reconciliation's cut-off: only the named logins of the employee (the ones it found drifting), no separation.</summary>
    public Task<IdentityCutOffResult> CutOffLoginsAsync(Guid employeeId, IReadOnlyCollection<Guid> loginIds, CancellationToken ct = default) =>
        CutOffCoreAsync(employeeId, null, loginIds, ct);

    private async Task<IdentityCutOffResult> CutOffCoreAsync(
        Guid employeeId, Guid? separationRecordId, IReadOnlyCollection<Guid>? loginIds, CancellationToken ct)
    {
        var result = new IdentityCutOffResult();
        var query = db.AuthUsers.Where(u => u.EmployeeId == employeeId);
        if (loginIds is not null)
            query = query.Where(u => loginIds.Contains(u.Id));
        var logins = await query.OrderBy(u => u.CreatedAt).ToListAsync(ct);

        if (!DirectorySyncSettings.Enabled(configuration))
        {
            if (DirectorySyncSettings.Required(configuration))
                throw new IdentityLifecycleException($"{IdentityLifecycleMessages.CutOffPrefix}: {IdentityLifecycleMessages.SyncDisabledRequired}");

            // Development, the lab stack, the E2E job: the local logins only, with an evidence that says so.
            if (logins.Count == 0)
            {
                result.NoAccount = loginIds is null;
                return result;
            }

            // A login active now is taken by this separation (its compensation gives it back); one already inactive stays as it is.
            foreach (var login in logins.Where(l => l.IsActive))
            {
                login.IdpDisabledBySeparationId ??= separationRecordId;
                login.IsActive = false;
            }

            result.LocalOnly = logins.Count;
            await db.SaveChangesAsync(ct);
            return result;
        }

        if (logins.Count == 0 && loginIds is null)
        {
            // Rule 2: no local login. A Keycloak user of the provisioned name with this employee's employee_id is still his access.
            var orphan = await FindProvisionedUserAsync(employeeId, ct);
            if (orphan is null)
            {
                result.NoAccount = true;
                return result;
            }

            var id = await snapshots.CreateLinkedLoginAsync(employeeId, ProvisionedUsername(employeeId), orphan.Id, ct);
            logins = await db.AuthUsers.Where(u => u.Id == id).ToListAsync(ct);
        }

        foreach (var login in logins)
            await CutOffLoginAsync(login, employeeId, separationRecordId, result, ct);

        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Identity cut-off for employee {EmployeeId}: {Disabled} disabled ({FoundEnabled} found enabled), {Already} already disabled, " +
            "{NoIdp} without a Keycloak user, {Unlinked} unlinked",
            employeeId, result.IdpDisabled, result.FoundEnabled, result.AlreadyDisabled, result.NoIdpUser, result.Unlinked);
        return result;
    }

    private async Task CutOffLoginAsync(
        AuthUser login, Guid employeeId, Guid? separationRecordId, IdentityCutOffResult result, CancellationToken ct)
    {
        var user = await ResolveUserAsync(login, employeeId, result, ct);
        if (user is null)
        {
            // No Keycloak user (or one that is not this employee's): deactivated locally, listed; nothing in Keycloak is touched.
            if (login.IsActive)
            {
                login.IdpDisabledBySeparationId ??= separationRecordId;
                login.IsActive = false;
            }

            return;
        }

        if (!user.Enabled && login.IdpRemovedRolesJson is null)
        {
            // Disabled for another reason (security, an administrator): left as it is in Keycloak — no role taken, no id of this
            // separation, so no compensation ever enables it. Locally the cut-off is confirmed (inactive, IdpDisabledAt), so the daily
            // reconciliation watches the user and the leavers' list does not keep it as unconfirmed.
            login.KeycloakUserId ??= user.Id;
            login.IsActive = false;
            login.IdpDisabledAt ??= DateTime.UtcNow;
            result.AlreadyDisabled++;
            return;
        }

        if (!user.Enabled && login.IdpDisabledAt is not null)
        {
            // Confirmed before (idempotent): nothing to do.
            if (separationRecordId is not null && login.IdpDisabledBySeparationId == separationRecordId)
                result.IdpDisabled++;
            else
                result.AlreadyDisabled++;
            return;
        }

        var wasEnabled = user.Enabled;

        // The snapshot first, committed on its own: a retry, or the party's rollback to its savepoint, never loses the roles it took.
        if (login.IdpRemovedRolesJson is null)
        {
            var roles = await keycloak.GetRealmRolesAsync(user.Id, ct);
            if (roles.Result.Outcome != KeycloakOutcome.Succeeded)
                throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "قراءة الأدوار", roles.Result);
            var taken = (roles.Value ?? []).Where(r => !IsDefaultRole(r)).OrderBy(r => r, StringComparer.Ordinal).ToArray();
            await snapshots.SaveSnapshotAsync(login.Id, user.Id, JsonSerializer.Serialize(taken), separationRecordId, ct);
            await db.Entry(login).ReloadAsync(ct);
        }

        // Every realm role but the realm's default one, including a role given after the snapshot (it is not given back).
        var current = await keycloak.GetRealmRolesAsync(user.Id, ct);
        if (current.Result.Outcome != KeycloakOutcome.Succeeded)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "قراءة الأدوار", current.Result);
        var toRemove = (current.Value ?? []).Where(r => !IsDefaultRole(r)).ToArray();
        if (toRemove.Length > 0)
            Ensure(await keycloak.RemoveRealmRolesAsync(user.Id, toRemove, ct), "سحب الأدوار");

        Ensure(await keycloak.TryDisableUserAsync(user.Id, ct), "تعطيل المستخدم");
        Ensure(await keycloak.LogoutAsync(user.Id, ct), "إنهاء الجلسات");
        Ensure(await keycloak.RevokeOfflineSessionsAsync(user.Id, ct), "إلغاء الجلسات غير المتصلة");

        // Rule 1: confirmed by Keycloak before anything is acknowledged.
        var after = await keycloak.GetUserAsync(user.Id, ct);
        if (after.Result.Outcome != KeycloakOutcome.Succeeded || after.Value is null)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "التحقق من التعطيل", after.Result);
        if (after.Value.Enabled)
            throw new IdentityLifecycleException($"{IdentityLifecycleMessages.CutOffPrefix}: بقي المستخدم مفعّلاً بعد التعطيل");

        var sessions = await keycloak.CountSessionsAsync(user.Id, ct);
        if (sessions.Result.Outcome != KeycloakOutcome.Succeeded || sessions.Value is null)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "عدّ الجلسات", sessions.Result);
        if (!sessions.Value.None)
        {
            throw new IdentityProviderUnavailableException(
                $"{IdentityLifecycleMessages.CutOffPrefix}: بقيت للمستخدم جلسات بعد إنهائها ({sessions.Value.Online} متصلة، " +
                $"{sessions.Value.OfflineClients} غير متصلة)");
        }

        login.KeycloakUserId = user.Id;
        login.IdpDisabledAt = DateTime.UtcNow;
        login.IsActive = false;
        result.IdpDisabled++;
        if (wasEnabled)
            result.FoundEnabled++;
    }

    /// <summary>
    /// The login's Keycloak user: its linked id, or the user of its own username (exact) whose employee_id is the employee's. A user of
    /// that name without the attribute, or with another, is never taken (counted as unlinked).
    /// </summary>
    private async Task<KeycloakUserInfo?> ResolveUserAsync(AuthUser login, Guid employeeId, IdentityCutOffResult result, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(login.KeycloakUserId))
        {
            var linked = await keycloak.GetUserAsync(login.KeycloakUserId, ct);
            if (linked.Result.Outcome == KeycloakOutcome.Succeeded && linked.Value is not null)
                return linked.Value;
            if (linked.Result.Outcome != KeycloakOutcome.NotFound)
                throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "قراءة المستخدم", linked.Result);
        }

        var found = await keycloak.FindUserIdByUsernameAsync(login.Username, ct);
        if (found.Outcome == KeycloakOutcome.NotFound)
        {
            result.NoIdpUser++;
            return null;
        }

        if (found.Outcome != KeycloakOutcome.Succeeded || string.IsNullOrEmpty(found.Detail))
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "البحث عن المستخدم", found);

        var user = await keycloak.GetUserAsync(found.Detail, ct);
        if (user.Result.Outcome == KeycloakOutcome.NotFound)
        {
            result.NoIdpUser++;
            return null;
        }

        if (user.Result.Outcome != KeycloakOutcome.Succeeded || user.Value is null)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "قراءة المستخدم", user.Result);

        if (!IsEmployee(user.Value, employeeId))
        {
            logger.LogWarning(
                "Identity cut-off: the Keycloak user of local login {LoginId} does not carry employee {EmployeeId}; left and listed.",
                login.Id, employeeId);
            result.Unlinked++;
            return null;
        }

        return user.Value;
    }

    private async Task<KeycloakUserInfo?> FindProvisionedUserAsync(Guid employeeId, CancellationToken ct)
    {
        var found = await keycloak.FindUserIdByUsernameAsync(ProvisionedUsername(employeeId), ct);
        if (found.Outcome == KeycloakOutcome.NotFound)
            return null;
        if (found.Outcome != KeycloakOutcome.Succeeded || string.IsNullOrEmpty(found.Detail))
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "البحث عن المستخدم", found);
        var user = await keycloak.GetUserAsync(found.Detail, ct);
        if (user.Result.Outcome == KeycloakOutcome.NotFound)
            return null;
        if (user.Result.Outcome != KeycloakOutcome.Succeeded || user.Value is null)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, "قراءة المستخدم", user.Result);
        return IsEmployee(user.Value, employeeId) ? user.Value : null;
    }

    /// <summary>
    /// PLAN-62 (P-5): the compensation of <paramref name="separationRecordId"/> gives back only what its cut-off took — the logins whose
    /// <see cref="AuthUser.IdpDisabledBySeparationId"/> is this separation: enabled again, the snapshot's roles given back exactly, active,
    /// the fields cleared. Any other disabled login stays disabled. Returns how many were given back.
    /// </summary>
    public async Task<int> RestoreAsync(Guid employeeId, Guid separationRecordId, CancellationToken ct = default)
    {
        var logins = await db.AuthUsers
            .Where(u => u.EmployeeId == employeeId && u.IdpDisabledBySeparationId == separationRecordId)
            .ToListAsync(ct);
        foreach (var login in logins)
            await GiveBackAsync(login, ct);
        if (logins.Count > 0)
            await db.SaveChangesAsync(ct);
        return logins.Count;
    }

    /// <summary>
    /// A status change back to an active status (a suspension ends): the logins no separation took come back, as before PLAN-62 — a login
    /// a separation disabled is never re-enabled here (PLAN-63's rehire owns it).
    /// </summary>
    public async Task<int> ReturnAfterStatusAsync(Guid employeeId, CancellationToken ct = default)
    {
        var logins = await db.AuthUsers
            .Where(u => u.EmployeeId == employeeId && u.IdpDisabledBySeparationId == null && (!u.IsActive || u.IdpDisabledAt != null))
            .ToListAsync(ct);
        foreach (var login in logins)
            await GiveBackAsync(login, ct);
        if (logins.Count > 0)
            await db.SaveChangesAsync(ct);
        return logins.Count;
    }

    /// <summary>
    /// PLAN-63 (§4, G-SEP-14): a rehire (a terminal status back to PendingActivation) enables again only the logins a separation disabled
    /// (<see cref="AuthUser.IdpDisabledBySeparationId"/> set) — with the realm's default roles for a new employee
    /// (<c>Keycloak:DirectorySync:DefaultRealmRoles</c>, hr-employee) and nothing else: the old roles are never given back, the snapshot is
    /// not read, and any other non-default role is removed. A login disabled for another reason (security, an administrator) stays
    /// disabled. The disable fields and the snapshot are cleared, the login active. Returns how many it enabled and how many it kept.
    /// </summary>
    public async Task<(int Reactivated, int KeptDisabled)> ReactivateForRehireAsync(Guid employeeId, CancellationToken ct = default)
    {
        var logins = await db.AuthUsers.Where(u => u.EmployeeId == employeeId).ToListAsync(ct);
        var defaults = DirectorySyncSettings.DefaultRealmRoles(configuration);
        var reactivated = 0;
        foreach (var login in logins.Where(l => l.IdpDisabledBySeparationId is not null))
        {
            var touchedKeycloak = login.IdpDisabledAt is not null || login.IdpRemovedRolesJson is not null;
            if (!string.IsNullOrWhiteSpace(login.KeycloakUserId) && (touchedKeycloak || DirectorySyncSettings.Enabled(configuration)))
            {
                var enabled = await keycloak.TryEnableUserAsync(login.KeycloakUserId, ct);
                if (enabled.Outcome == KeycloakOutcome.Disabled && touchedKeycloak)
                    throw new IdentityLifecycleException($"{RehirePrefix}: {IdentityLifecycleMessages.SyncDisabledRequired}");
                if (enabled.Outcome == KeycloakOutcome.Failed)
                    throw IdentityLifecycleMessages.For(RehirePrefix, "تفعيل المستخدم", enabled);

                if (enabled.Outcome == KeycloakOutcome.Succeeded)
                {
                    var held = await keycloak.GetRealmRolesAsync(login.KeycloakUserId, ct);
                    if (held.Result.Outcome != KeycloakOutcome.Succeeded)
                        throw IdentityLifecycleMessages.For(RehirePrefix, "قراءة الأدوار", held.Result);
                    var extra = (held.Value ?? []).Where(r => !IsDefaultRole(r) && !defaults.Contains(r, StringComparer.OrdinalIgnoreCase)).ToArray();
                    if (extra.Length > 0)
                    {
                        var removed = await keycloak.RemoveRealmRolesAsync(login.KeycloakUserId, extra, ct);
                        if (removed.Outcome != KeycloakOutcome.Succeeded)
                            throw IdentityLifecycleMessages.For(RehirePrefix, "سحب الأدوار القديمة", removed);
                    }

                    var missing = defaults.Except(held.Value ?? [], StringComparer.OrdinalIgnoreCase).ToArray();
                    if (missing.Length > 0)
                    {
                        var assigned = await keycloak.TryAssignRealmRolesAsync(login.KeycloakUserId, missing, ct);
                        if (assigned.Outcome != KeycloakOutcome.Succeeded)
                            throw IdentityLifecycleMessages.For(RehirePrefix, "منح الدور الافتراضي", assigned);
                    }

                    var user = await keycloak.GetUserAsync(login.KeycloakUserId, ct);
                    if (user.Result.Outcome != KeycloakOutcome.Succeeded || user.Value is null)
                        throw IdentityLifecycleMessages.For(RehirePrefix, "التحقق من التفعيل", user.Result);
                    if (!user.Value.Enabled)
                        throw new IdentityLifecycleException($"{RehirePrefix}: بقي المستخدم معطّلاً بعد التفعيل");
                }
            }

            // The directory's own role rows follow: the old ones go (AuthUsers/Edit would otherwise sync them back to Keycloak at its next
            // save), the default ones are there.
            var local = await db.UserRoles.Where(ur => ur.AuthUserId == login.Id)
                .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { Row = ur, r.Name })
                .ToListAsync(ct);
            var dropped = local.Where(l => !defaults.Contains(l.Name, StringComparer.OrdinalIgnoreCase)).ToList();
            db.UserRoles.RemoveRange(dropped.Select(l => l.Row));
            foreach (var name in defaults.Where(d => !local.Any(l => string.Equals(l.Name, d, StringComparison.OrdinalIgnoreCase))))
            {
                var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == name, ct);
                if (role is not null)
                    db.UserRoles.Add(new UserRole { AuthUserId = login.Id, RoleId = role.Id, AssignedAt = DateTime.UtcNow, AssignedBy = "system:rehire" });
            }

            login.IsActive = true;
            login.IdpDisabledAt = null;
            login.IdpDisabledBySeparationId = null;
            login.IdpRemovedRolesJson = null;
            db.AuthAuditLogs.Add(new AuthAuditLog
            {
                Action = "RehireReactivated",
                EntityType = nameof(AuthUser),
                EntityId = login.Id,
                PerformedBy = "system:rehire",
                Details = $"employee={employeeId:D} roles={string.Join(",", defaults)} dropped={string.Join(",", dropped.Select(l => l.Name))}"
            });
            reactivated++;
        }

        var kept = logins.Count(l => l.IdpDisabledBySeparationId is null && (!l.IsActive || l.IdpDisabledAt is not null));
        if (reactivated > 0)
            await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Identity rehire for employee {EmployeeId}: {Reactivated} login(s) enabled with the default roles, {Kept} disabled for another reason kept.",
            employeeId, reactivated, kept);
        return (reactivated, kept);
    }

    public const string RehirePrefix = "تعذّر إعادة تفعيل حساب الموظف المعاد تعيينه";

    private async Task GiveBackAsync(AuthUser login, CancellationToken ct)
    {
        var touchedKeycloak = login.IdpDisabledAt is not null || login.IdpRemovedRolesJson is not null;
        if (!string.IsNullOrWhiteSpace(login.KeycloakUserId) && (touchedKeycloak || DirectorySyncSettings.Enabled(configuration)))
        {
            var enabled = await keycloak.TryEnableUserAsync(login.KeycloakUserId, ct);
            if (enabled.Outcome == KeycloakOutcome.Disabled && touchedKeycloak)
                throw new IdentityLifecycleException($"{IdentityLifecycleMessages.RestorePrefix}: {IdentityLifecycleMessages.SyncDisabledRequired}");
            if (enabled.Outcome == KeycloakOutcome.Failed)
                throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.RestorePrefix, "تفعيل المستخدم", enabled);

            if (enabled.Outcome == KeycloakOutcome.Succeeded)
            {
                var snapshot = Snapshot(login);
                if (snapshot.Length > 0)
                {
                    var assigned = await keycloak.TryAssignRealmRolesAsync(login.KeycloakUserId, snapshot, ct);
                    if (assigned.Outcome != KeycloakOutcome.Succeeded)
                        throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.RestorePrefix, "إعادة الأدوار", assigned);
                }

                var user = await keycloak.GetUserAsync(login.KeycloakUserId, ct);
                if (user.Result.Outcome != KeycloakOutcome.Succeeded || user.Value is null)
                    throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.RestorePrefix, "التحقق من التفعيل", user.Result);
                if (!user.Value.Enabled)
                    throw new IdentityLifecycleException($"{IdentityLifecycleMessages.RestorePrefix}: بقي المستخدم معطّلاً بعد التفعيل");

                if (snapshot.Length > 0)
                {
                    var held = await keycloak.GetRealmRolesAsync(login.KeycloakUserId, ct);
                    if (held.Result.Outcome != KeycloakOutcome.Succeeded)
                        throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.RestorePrefix, "قراءة الأدوار", held.Result);
                    var missing = snapshot.Except(held.Value ?? [], StringComparer.OrdinalIgnoreCase).ToArray();
                    if (missing.Length > 0)
                    {
                        throw new IdentityLifecycleException(
                            $"{IdentityLifecycleMessages.RestorePrefix}: لم تُعَد أدوار من اللقطة: {string.Join("، ", missing)}");
                    }
                }
            }
        }

        login.IsActive = true;
        login.IdpDisabledAt = null;
        login.IdpDisabledBySeparationId = null;
        login.IdpRemovedRolesJson = null;
    }

    public static string[] Snapshot(AuthUser login)
    {
        if (string.IsNullOrWhiteSpace(login.IdpRemovedRolesJson))
            return [];
        try
        {
            return JsonSerializer.Deserialize<string[]>(login.IdpRemovedRolesJson) ?? [];
        }
        catch (JsonException)
        {
            throw new IdentityLifecycleException($"{IdentityLifecycleMessages.RestorePrefix}: لقطة الأدوار غير مقروءة");
        }
    }

    private static bool IsDefaultRole(string role) => role.StartsWith(DefaultRolesPrefix, StringComparison.OrdinalIgnoreCase);

    private static bool IsEmployee(KeycloakUserInfo user, Guid employeeId) =>
        Guid.TryParse(user.Attribute(KeycloakUserProvisioningService.EmployeeIdAttribute), out var id) && id == employeeId;

    private static void Ensure(KeycloakProvisionResult result, string step)
    {
        if (result.Outcome != KeycloakOutcome.Succeeded)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.CutOffPrefix, step, result);
    }
}
