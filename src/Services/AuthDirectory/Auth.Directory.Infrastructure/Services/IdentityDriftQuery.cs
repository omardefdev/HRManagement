using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Auth.Directory.Infrastructure.Services;

public sealed record IdentityDriftCounts(int Total, int Active, int Inactive, int WithEmployee, int WithoutEmployee);

public sealed record IdentityDriftLogin(Guid AuthUserId, string Username, Guid? EmployeeId, string? Detail);

/// <summary>What <c>GET api/auth-directory/admin/identity-drift</c> answers (read-only; printed by sep062-identity-drift-report.ps1).</summary>
public sealed record IdentityDriftReport(
    DateTime GeneratedAt,
    bool SyncEnabled,
    bool SyncRequired,
    IdentityDriftCounts WithoutKeycloakUser,
    IReadOnlyList<IdentityDriftLogin> LeaversEnabledInKeycloak,
    IReadOnlyList<IdentityDriftLogin> FailedProvisionings,
    IReadOnlyList<IdentityAttentionItem> NeedsAttention);

/// <summary>
/// PLAN-62 (P-5): the identity drift of the current agency — the logins with no <c>KeycloakUserId</c> by state, the local leavers whose
/// Keycloak user is enabled (read from Keycloak), the failed provisionings, and the reconciliation's list. It changes nothing.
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
            .Where(u => u.KeycloakUserId == null || u.KeycloakUserId == "")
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
            await reconciler.NeedsAttentionAsync(ct));
    }
}
