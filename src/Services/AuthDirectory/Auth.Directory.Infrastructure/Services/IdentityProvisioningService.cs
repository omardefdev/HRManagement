using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>
/// PLAN-62 (§2, P-6): a hire's Keycloak user. <see cref="EnsureAsync"/> creates the user, or links the existing one (a 409: the user of
/// the login's username, only when its <c>employee_id</c> is the employee's), gives it <c>Keycloak:DirectorySync:DefaultRealmRoles</c>,
/// then <b>reads it back</b> and confirms <c>employee_id</c> and <c>tenant_id</c> (and <c>scope_org_unit_id</c> when given): Keycloak drops
/// an attribute its profile does not declare, silently, and a lost attribute is a failed provisioning, never a success. Only then are
/// <see cref="AuthUser.KeycloakUserId"/> and <c>IdpProvisioningStatus=Succeeded</c> set (the caller saves). The attributes keep the token
/// mapper's names (PLAN-50). A failure throws, as the cut-off does: transient (<see cref="IdentityProviderUnavailableException"/>) or not
/// (<see cref="IdentityLifecycleException"/>); <see cref="MarkFailed"/> records it.
/// </summary>
public sealed class IdentityProvisioningService(
    IKeycloakUserProvisioningService keycloak,
    IConfiguration configuration,
    ILogger<IdentityProvisioningService> logger)
{
    /// <summary>
    /// Provisions <paramref name="login"/>. Returns false (and leaves it <c>Pending</c>) when the sync is off where it is not required;
    /// throws when it is required, or on any failure.
    /// </summary>
    public async Task<bool> EnsureAsync(AuthUser login, string? displayName = null, CancellationToken ct = default)
    {
        if (!DirectorySyncSettings.Enabled(configuration))
        {
            if (DirectorySyncSettings.Required(configuration))
                throw new IdentityLifecycleException($"{IdentityLifecycleMessages.ProvisionPrefix}: {IdentityLifecycleMessages.SyncDisabledRequired}");
            login.IdpProvisioningStatus ??= IdpProvisioningStatuses.Pending;
            return false;
        }

        if (login.EmployeeId is not Guid employeeId)
            throw new IdentityLifecycleException($"{IdentityLifecycleMessages.ProvisionPrefix}: الحساب غير مرتبط بموظف");
        // PLAN-62 (the independent review's L2): provisioning never creates, enables or gives hr-employee to the user of a login that is
        // inactive or cut off — a leaver's access comes back only by its compensation, the status's return or a rehire.
        if (IsInactiveOrCutOff(login))
            throw new IdentityLifecycleException($"{IdentityLifecycleMessages.ProvisionPrefix}: {InactiveOrCutOffMessage}");

        // PLAN-68 (P-5, D-68-2): no Keycloak user without a tenant. Such a user's token carries no tenant_id, and since the gateway no
        // longer takes the tenant from a header he sent, he would reach nothing; better refused here, by name, than created half-made.
        if (login.TenantId == Guid.Empty)
            throw new IdentityLifecycleException($"{IdentityLifecycleMessages.ProvisionPrefix}: {WithoutTenantMessage}");
        Guid? tenantId = login.TenantId;
        var userId = await ResolveOrCreateAsync(login, employeeId, tenantId, displayName, ct);

        var roles = DirectorySyncSettings.DefaultRealmRoles(configuration);
        var assigned = await keycloak.TryAssignRealmRolesAsync(userId, roles, ct);
        if (assigned.Outcome != KeycloakOutcome.Succeeded)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "إسناد الدور الافتراضي", assigned);

        // The read-back: the user, its attributes and its roles as Keycloak keeps them.
        var expected = new Dictionary<string, string> { [KeycloakUserProvisioningService.EmployeeIdAttribute] = employeeId.ToString("D") };
        if (tenantId is Guid tenant)
            expected[KeycloakUserProvisioningService.TenantIdAttribute] = tenant.ToString("D");
        if (login.ScopeOrgUnitId is Guid scope)
            expected[KeycloakUserProvisioningService.ScopeOrgUnitAttribute] = scope.ToString("D");
        var user = await ReadBackAsync(userId, ct);
        if (Lost(user, expected).Length > 0 && IsProvisionedName(user, login))
        {
            // A user of this employee's own provisioned name that lost its attributes (a profile that did not declare them then): written
            // once more, keeping its other fields, and read back again.
            var merged = await keycloak.MergeAttributesAsync(userId, expected, ct);
            if (merged.Outcome != KeycloakOutcome.Succeeded)
                throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "كتابة الخصائص", merged);
            user = await ReadBackAsync(userId, ct);
        }

        var lost = Lost(user, expected);
        if (lost.Length > 0)
        {
            throw new IdentityLifecycleException(
                $"{IdentityLifecycleMessages.ProvisionPrefix}: لم يحفظ Keycloak الخاصية {string.Join("، ", lost)} (لا يصرّح بها ملف المستخدم في المجال)");
        }

        var held = await keycloak.GetRealmRolesAsync(userId, ct);
        if (held.Result.Outcome != KeycloakOutcome.Succeeded)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "قراءة الأدوار", held.Result);
        var missing = roles.Except(held.Value ?? [], StringComparer.OrdinalIgnoreCase).ToArray();
        if (missing.Length > 0)
        {
            throw new IdentityLifecycleException(
                $"{IdentityLifecycleMessages.ProvisionPrefix}: الدور الافتراضي غير موجود في Keycloak: {string.Join("، ", missing)}");
        }

        login.KeycloakUserId = userId;
        login.IdpProvisioningStatus = IdpProvisioningStatuses.Succeeded;
        login.IdpProvisioningError = null;
        login.IdpProvisionedAt = DateTime.UtcNow;
        logger.LogInformation("Keycloak user provisioned and read back for local login {LoginId}", login.Id);
        return true;
    }

    /// <summary>
    /// PLAN-82 (P-9): what the directory's own row says of the login's person. Returns his name (none without a row), and gives a login that
    /// never had a Keycloak user his present unit: a transfer keeps the row right and empties the login's own unit (PLAN-52), while a login
    /// that is linked keeps what it has — its emptied scope is the administrator's to give back.
    /// </summary>
    public static async Task<string?> TakeDirectoryRowAsync(AuthDirectoryDbContext db, AuthUser login, CancellationToken ct)
    {
        var row = await db.DirectoryEntries.AsNoTracking().Where(e => e.EmployeeId == login.EmployeeId)
            .OrderBy(e => e.CreatedAt).Select(e => new { e.DisplayName, e.PrimaryOrgUnitId }).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(login.KeycloakUserId))
            login.ScopeOrgUnitId = row?.PrimaryOrgUnitId ?? login.ScopeOrgUnitId;
        return row?.DisplayName;
    }

    public const string WithoutTenantMessage = "الحساب بلا جهة (tenant_id): لا يُنشأ مستخدم Keycloak لموظف بلا جهة";

    public const string InactiveOrCutOffMessage = "الحساب غير نشط أو قُطع وصوله: لا يُزوَّد، ويعود بتعويض الفصل أو بانتهاء الحالة أو بإعادة التعيين";

    /// <summary>A login provisioning must leave alone: inactive, or with a cut-off (confirmed, or owned by a separation).</summary>
    public static bool IsInactiveOrCutOff(AuthUser login) =>
        !login.IsActive || login.IdpDisabledAt is not null || login.IdpDisabledBySeparationId is not null;

    /// <summary>Records a failed provisioning on the login (the caller saves).</summary>
    public static void MarkFailed(AuthUser login, Exception failure)
    {
        login.IdpProvisioningStatus = IdpProvisioningStatuses.Failed;
        var message = failure.Message;
        login.IdpProvisioningError = message.Length > 1000 ? message[..1000] : message;
        IdentityLifecycleMetrics.RecordProvisioningFailure();
    }

    private async Task<string> ResolveOrCreateAsync(AuthUser login, Guid employeeId, Guid? tenantId, string? displayName, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(login.KeycloakUserId))
        {
            var linked = await keycloak.GetUserAsync(login.KeycloakUserId, ct);
            if (linked.Result.Outcome == KeycloakOutcome.Succeeded && linked.Value is not null)
            {
                if (!IsEmployee(linked.Value, employeeId))
                {
                    throw new IdentityLifecycleException(
                        $"{IdentityLifecycleMessages.ProvisionPrefix}: المستخدم المرتبط لا يحمل معرّف هذا الموظف (employee_id)");
                }

                return linked.Value.Id;
            }

            if (linked.Result.Outcome != KeycloakOutcome.NotFound)
                throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "قراءة المستخدم", linked.Result);
        }

        var created = await keycloak.TryEnsureUserAsync(
            login.Username,
            login.Email,
            string.IsNullOrWhiteSpace(displayName) ? login.Username : displayName,
            employeeId,
            login.ScopeOrgUnitId,
            tenantId,
            ct);
        if (created.Outcome != KeycloakOutcome.Succeeded)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "إنشاء المستخدم", created);
        if (!string.IsNullOrEmpty(created.Detail))
            return created.Detail;

        // 409: the user of this username exists. It is linked only when it carries this employee.
        var found = await keycloak.FindUserIdByUsernameAsync(login.Username, ct);
        if (found.Outcome != KeycloakOutcome.Succeeded || string.IsNullOrEmpty(found.Detail))
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "البحث عن المستخدم الموجود", found);
        var existing = await keycloak.GetUserAsync(found.Detail, ct);
        if (existing.Result.Outcome != KeycloakOutcome.Succeeded || existing.Value is null)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "قراءة المستخدم الموجود", existing.Result);
        if (!IsEmployee(existing.Value, employeeId) && !(existing.Value.Attribute(KeycloakUserProvisioningService.EmployeeIdAttribute) is null
                && IsProvisionedName(existing.Value, login)))
        {
            throw new IdentityLifecycleException(
                $"{IdentityLifecycleMessages.ProvisionPrefix}: يوجد في Keycloak مستخدم بالاسم نفسه لا يحمل معرّف هذا الموظف (employee_id)");
        }

        return existing.Value.Id;
    }

    private async Task<KeycloakUserInfo> ReadBackAsync(string userId, CancellationToken ct)
    {
        var user = await keycloak.GetUserAsync(userId, ct);
        if (user.Result.Outcome != KeycloakOutcome.Succeeded || user.Value is null)
            throw IdentityLifecycleMessages.For(IdentityLifecycleMessages.ProvisionPrefix, "قراءة المستخدم بعد كتابته", user.Result);
        return user.Value;
    }

    /// <summary>The expected attributes the user does not carry with their value.</summary>
    private static string[] Lost(KeycloakUserInfo user, IReadOnlyDictionary<string, string> expected) =>
        expected.Where(e => !string.Equals(user.Attribute(e.Key), e.Value, StringComparison.OrdinalIgnoreCase)).Select(e => e.Key).ToArray();

    /// <summary>
    /// The login's own name, when the directory made it: <c>u_{employeeId:N}</c> of a hire, <c>e1000001</c> of an import (PLAN-82). Each names
    /// one person; any other username may be somebody else's.
    /// </summary>
    private static bool IsProvisionedName(KeycloakUserInfo user, AuthUser login) =>
        string.Equals(user.Username, login.Username, StringComparison.OrdinalIgnoreCase)
        && (ImportedLoginNames.IsOne(login.Username)
            || (login.EmployeeId is Guid employeeId
                && string.Equals(login.Username, IdentityLeaverService.ProvisionedUsername(employeeId), StringComparison.OrdinalIgnoreCase)));

    private static bool IsEmployee(KeycloakUserInfo user, Guid employeeId) =>
        Guid.TryParse(user.Attribute(KeycloakUserProvisioningService.EmployeeIdAttribute), out var id) && id == employeeId;
}
