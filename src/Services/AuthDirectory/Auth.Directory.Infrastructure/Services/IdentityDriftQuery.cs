using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Auth.Directory.Infrastructure.Services;

public sealed record IdentityDriftCounts(int Total, int Active, int Inactive, int WithEmployee, int WithoutEmployee);

public sealed record IdentityDriftLogin(Guid AuthUserId, string Username, Guid? EmployeeId, string? Detail);

/// <summary>
/// PLAN-68 (P-5): the realm's users without a <c>tenant_id</c> attribute. Service accounts have none by design and are only counted;
/// platform admins have none by design and are listed apart; anyone else is listed for the owner (nothing is changed).
/// </summary>
public sealed record RealmUsersWithoutTenant(
    bool Read,
    int Examined,
    int ServiceAccounts,
    IReadOnlyList<string> PlatformAdmins,
    int OthersCount,
    IReadOnlyList<string> Others,
    string? Detail);

/// <summary>What <c>GET api/auth-directory/admin/identity-drift</c> answers (read-only; printed by sep062-identity-drift-report.ps1).</summary>
public sealed record IdentityDriftReport(
    DateTime GeneratedAt,
    bool SyncEnabled,
    bool SyncRequired,
    IdentityDriftCounts WithoutKeycloakUser,
    IReadOnlyList<IdentityDriftLogin> LeaversEnabledInKeycloak,
    IReadOnlyList<IdentityDriftLogin> FailedProvisionings,
    IReadOnlyList<IdentityAttentionItem> NeedsAttention,
    RealmUsersWithoutTenant RealmUsersWithoutTenant,
    int DeferredLogins);

/// <summary>
/// PLAN-62 (P-5): the identity drift of the current agency — the logins with no <c>KeycloakUserId</c> by state, the local leavers whose
/// Keycloak user is enabled (read from Keycloak), the failed provisionings, and the reconciliation's list. It changes nothing. A deferred
/// login (PLAN-82) is no drift: it is only counted.
/// </summary>
public sealed class IdentityDriftQuery(
    AuthDirectoryDbContext db,
    IKeycloakUserProvisioningService keycloak,
    IdentityLeaverReconciler reconciler,
    IConfiguration configuration)
{
    public async Task<IdentityDriftReport> ReadAsync(CancellationToken ct = default)
    {
        var unlinked = await db.AuthUsers.AsNoTracking()
            .Where(u => (u.KeycloakUserId == null || u.KeycloakUserId == "") && u.IdpProvisioningStatus != IdpProvisioningStatuses.Deferred)
            .Select(u => new { u.IsActive, HasEmployee = u.EmployeeId != null })
            .ToListAsync(ct);
        var counts = new IdentityDriftCounts(
            unlinked.Count,
            unlinked.Count(u => u.IsActive),
            unlinked.Count(u => !u.IsActive),
            unlinked.Count(u => u.HasEmployee),
            unlinked.Count(u => !u.HasEmployee));

        var enabledLeavers = new List<IdentityDriftLogin>();
        if (DirectorySyncSettings.Enabled(configuration))
        {
            // The confirmed cut-offs, and (P-3's category, the independent review's L4) the inactive logins of an employee never cut off.
            var leavers = await db.AuthUsers.AsNoTracking()
                .Where(u => u.KeycloakUserId != null && u.KeycloakUserId != ""
                            && (u.IdpDisabledAt != null || (!u.IsActive && u.EmployeeId != null)))
                .OrderBy(u => u.Username)
                .Take(SearchFilterBase.MaxPageSize)
                .Select(u => new { u.Id, u.Username, u.EmployeeId, u.KeycloakUserId, Confirmed = u.IdpDisabledAt != null })
                .ToListAsync(ct);
            foreach (var c in leavers)
            {
                var user = await keycloak.GetUserAsync(c.KeycloakUserId!, ct);
                if (user.Result.Outcome == KeycloakOutcome.Succeeded && user.Value is { Enabled: true })
                    enabledLeavers.Add(new IdentityDriftLogin(c.Id, c.Username, c.EmployeeId,
                        c.Confirmed ? "مفعّل في Keycloak" : "مفعّل في Keycloak (حساب غير نشط لم يُقطع وصوله بعد)"));
                else if (user.Result.Outcome == KeycloakOutcome.Failed)
                    enabledLeavers.Add(new IdentityDriftLogin(c.Id, c.Username, c.EmployeeId, $"تعذّرت القراءة: {user.Result.Detail}"));
            }
        }

        var failed = await db.AuthUsers.AsNoTracking()
            .Where(u => u.IdpProvisioningStatus == IdpProvisioningStatuses.Failed)
            .OrderBy(u => u.Username)
            .Take(SearchFilterBase.MaxPageSize)
            .Select(u => new IdentityDriftLogin(u.Id, u.Username, u.EmployeeId, u.IdpProvisioningError))
            .ToListAsync(ct);

        return new IdentityDriftReport(
            DateTime.UtcNow,
            DirectorySyncSettings.Enabled(configuration),
            DirectorySyncSettings.Required(configuration),
            counts,
            enabledLeavers,
            failed,
            await reconciler.NeedsAttentionAsync(ct),
            await RealmUsersWithoutTenantAsync(ct),
            await db.AuthUsers.CountAsync(u => u.IdpProvisioningStatus == IdpProvisioningStatuses.Deferred, ct));
    }

    /// <summary>The page size and the bound of the realm read: 20 pages of 500 users.</summary>
    public const int RealmPageSize = 500;
    public const int RealmMaxPages = 20;

    /// <summary>PLAN-68 (P-5): the realm's users without <c>tenant_id</c>, read from Keycloak when the directory sync is on.</summary>
    public async Task<RealmUsersWithoutTenant> RealmUsersWithoutTenantAsync(CancellationToken ct = default)
    {
        if (!DirectorySyncSettings.Enabled(configuration))
            return new RealmUsersWithoutTenant(false, 0, 0, [], 0, [], "مزامنة الدليل معطلة: لا يُقرأ المجال");

        var admins = await keycloak.ListRealmRoleUserIdsAsync(HRManagement.ServiceDefaults.HrManagementRoles.PlatformAdmin, ct);
        if (admins.Result.Outcome != KeycloakOutcome.Succeeded)
            return new RealmUsersWithoutTenant(false, 0, 0, [], 0, [], $"تعذّرت قراءة مديري المنصة: {admins.Result.Detail}");
        var adminIds = (admins.Value ?? []).ToHashSet(StringComparer.Ordinal);

        // PLAN-68 (review): the admin API shows tenant_id only when the realm's user profile lets the admin see it; otherwise every
        // user would read as without it. Unreadable profile: a user who shows tenant_id proves it visible; none, and nothing is listed.
        var visibility = await keycloak.AttributeVisibleToAdminAsync(KeycloakUserProvisioningService.TenantIdAttribute, ct);
        bool? visible = visibility.Result.Outcome == KeycloakOutcome.Succeeded ? visibility.Value : null;
        if (visible == false)
            return new RealmUsersWithoutTenant(false, 0, 0, [], 0, [],
                "ملف المستخدم في المجال لا يُظهر tenant_id لواجهة الإدارة: لا يُعرف من بلا جهة (the realm's user profile hides tenant_id from the admin API)");
        var anyWithTenant = false;

        var examined = 0;
        var serviceAccounts = 0;
        var platformAdmins = new List<string>();
        var others = new List<string>();
        var othersCount = 0;
        for (var page = 0; page < RealmMaxPages; page++)
        {
            var users = await keycloak.ListUsersAsync(page * RealmPageSize, RealmPageSize, ct);
            if (users.Result.Outcome != KeycloakOutcome.Succeeded)
                return new RealmUsersWithoutTenant(false, examined, serviceAccounts, platformAdmins, othersCount, others,
                    $"تعذّرت قراءة مستخدمي المجال: {users.Result.Detail}");
            var batch = users.Value ?? [];
            foreach (var user in batch)
            {
                examined++;
                if (!string.IsNullOrWhiteSpace(user.Attribute(KeycloakUserProvisioningService.TenantIdAttribute)))
                {
                    anyWithTenant = true;
                    continue;
                }
                // A service account by Keycloak's own link: a person named service-account-* is listed like anyone else.
                if (user.IsServiceAccount)
                    serviceAccounts++;
                else if (adminIds.Contains(user.Id))
                    platformAdmins.Add(user.Username);
                else
                {
                    othersCount++;
                    if (others.Count < SearchFilterBase.MaxPageSize)
                        others.Add(user.Username);
                }
            }

            if (batch.Count < RealmPageSize)
                return Unproven()
                    ?? new RealmUsersWithoutTenant(true, examined, serviceAccounts, platformAdmins, othersCount, others, null);
        }

        RealmUsersWithoutTenant? Unproven() =>
            visible is null && !anyWithTenant && othersCount > 0
                ? new RealmUsersWithoutTenant(false, examined, serviceAccounts, platformAdmins, 0, [],
                    $"تعذّرت قراءة ملف المستخدم ولا يُظهر أي مستخدم tenant_id: لا يُعرف من بلا جهة ({visibility.Result.Detail})")
                : null;

        return Unproven() ?? new RealmUsersWithoutTenant(true, examined, serviceAccounts, platformAdmins, othersCount, others,
            $"قُرئ أول {RealmMaxPages * RealmPageSize} مستخدم فقط");
    }
}
