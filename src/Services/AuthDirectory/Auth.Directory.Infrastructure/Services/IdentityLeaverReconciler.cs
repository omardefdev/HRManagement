using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>One run of the reconciliation for one agency.</summary>
public sealed record LeaverReconcileSummary(
    bool SyncEnabled,
    int Examined,
    int Drift,
    int Disabled,
    int WithoutKeycloakUser,
    int Failed,
    IReadOnlyList<IdentityAttentionItem> NeedsAttention);

/// <summary>A leaver's login the reconciliation could not settle: no Keycloak user, or a cut-off Keycloak did not confirm.</summary>
public sealed record IdentityAttentionItem(Guid AuthUserId, string Username, Guid? EmployeeId, string? KeycloakUserId, string Reason);

/// <summary>
/// PLAN-62 (§1, P-5): the daily reconciliation, for the current agency. It looks at the logins of an employee that are inactive with no
/// confirmed cut-off (<c>IsActive=false</c>, <c>IdpDisabledAt</c> empty), and at those with a confirmed cut-off whose Keycloak user is
/// enabled again; it disables them again (<see cref="IdentityLeaverService.CutOffLoginsAsync"/>, no separation). Never a login with no
/// employee, or a username of <c>Keycloak:DirectorySync:ReconcileExcludedUsernames</c>. A login with no Keycloak user is no drift: it is
/// listed, not counted, and never created. <c>identity_leaver_drift_total</c> counts each leaver's Keycloak user found enabled.
/// </summary>
public sealed class IdentityLeaverReconciler(
    AuthDirectoryDbContext db,
    IdentityLeaverService leaver,
    IKeycloakUserProvisioningService keycloak,
    IConfiguration configuration,
    ILogger<IdentityLeaverReconciler> logger)
{
    public const string AuditAction = "IdentityLeaverReconcile";
    public const string NoKeycloakUserReason = "لا مستخدم مرتبط في Keycloak";
    public const string UnconfirmedReason = "لم يؤكد Keycloak تعطيل الدخول بعد";

    public async Task<LeaverReconcileSummary> RunAsync(string? performedBy, CancellationToken ct = default)
    {
        if (!DirectorySyncSettings.Enabled(configuration))
            return new LeaverReconcileSummary(false, 0, 0, 0, 0, 0, await NeedsAttentionAsync(ct));

        var excluded = DirectorySyncSettings.ReconcileExcludedUsernames(configuration);
        var candidates = (await db.AuthUsers.AsNoTracking()
                .Where(u => u.EmployeeId != null && ((!u.IsActive && u.IdpDisabledAt == null) || u.IdpDisabledAt != null))
                .Select(u => new { u.Id, u.Username, u.EmployeeId, u.KeycloakUserId, u.IdpDisabledAt })
                .ToListAsync(ct))
            .Where(u => !excluded.Contains(u.Username))
            .ToList();

        // The confirmed ones are drift only when their Keycloak user is enabled again.
        var toCutOff = new List<(Guid LoginId, Guid EmployeeId)>();
        var failed = 0;
        foreach (var c in candidates)
        {
            if (c.IdpDisabledAt is null)
            {
                toCutOff.Add((c.Id, c.EmployeeId!.Value));
                continue;
            }

            if (string.IsNullOrWhiteSpace(c.KeycloakUserId))
                continue;
            var user = await keycloak.GetUserAsync(c.KeycloakUserId, ct);
            if (user.Result.Outcome == KeycloakOutcome.Succeeded && user.Value is { Enabled: true })
                toCutOff.Add((c.Id, c.EmployeeId!.Value));
            else if (user.Result.Outcome == KeycloakOutcome.Failed)
            {
                failed++;
                await RecordFailureAsync(c.Id, performedBy, IdentityLifecycleMessages.For(
                    IdentityLifecycleMessages.CutOffPrefix, "قراءة المستخدم", user.Result).Message, ct);
            }
        }

        var drift = 0;
        var disabled = 0;
        var withoutUser = 0;
        foreach (var group in toCutOff.GroupBy(x => x.EmployeeId))
        {
            try
            {
                var result = await leaver.CutOffLoginsAsync(group.Key, group.Select(x => x.LoginId).ToList(), ct);
                drift += result.FoundEnabled;
                disabled += result.IdpDisabled;
                withoutUser += result.NoIdpUser + result.Unlinked;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failed++;
                db.ChangeTracker.Clear();
                foreach (var (loginId, _) in group)
                    await RecordFailureAsync(loginId, performedBy, ex.Message, ct);
            }
        }

        IdentityLifecycleMetrics.RecordDrift(drift);
        logger.LogInformation(
            "Identity leaver reconciliation: {Examined} examined, {Drift} found enabled and disabled again, {Without} without a Keycloak user, {Failed} failed",
            candidates.Count, drift, withoutUser, failed);
        return new LeaverReconcileSummary(true, candidates.Count, drift, disabled, withoutUser, failed, await NeedsAttentionAsync(ct));
    }

    /// <summary>
    /// The list of the users' screen («حسابات منفصلين تحتاج معالجة»): inactive logins of an employee whose cut-off Keycloak has not confirmed
    /// — no Keycloak user, or what the last run could not fix (its reason from the audit log).
    /// </summary>
    public async Task<IReadOnlyList<IdentityAttentionItem>> NeedsAttentionAsync(CancellationToken ct = default)
    {
        var excluded = DirectorySyncSettings.ReconcileExcludedUsernames(configuration);
        var rows = (await db.AuthUsers.AsNoTracking()
                .Where(u => u.EmployeeId != null && !u.IsActive && u.IdpDisabledAt == null
                            // PLAN-82: a deferred login never had a Keycloak user, so his leaving left nothing open.
                            && (u.IdpProvisioningStatus != IdpProvisioningStatuses.Deferred || u.KeycloakUserId != null))
                .OrderBy(u => u.Username)
                .Take(SearchFilterBase.MaxPageSize)
                .Select(u => new { u.Id, u.Username, u.EmployeeId, u.KeycloakUserId })
                .ToListAsync(ct))
            .Where(u => !excluded.Contains(u.Username))
            .ToList();
        var ids = rows.Select(r => r.Id).ToList();
        var lastFailures = (await db.AuthAuditLogs.AsNoTracking()
                .Where(l => l.Action == AuditAction && ids.Contains(l.EntityId))
                .Select(l => new { l.EntityId, l.PerformedAt, l.Details })
                .ToListAsync(ct))
            .GroupBy(l => l.EntityId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.PerformedAt).First().Details);

        return rows.Select(r => new IdentityAttentionItem(
                r.Id,
                r.Username,
                r.EmployeeId,
                r.KeycloakUserId,
                lastFailures.TryGetValue(r.Id, out var reason) && !string.IsNullOrWhiteSpace(reason)
                    ? reason
                    : string.IsNullOrWhiteSpace(r.KeycloakUserId) ? NoKeycloakUserReason : UnconfirmedReason))
            .ToList();
    }

    private async Task RecordFailureAsync(Guid loginId, string? performedBy, string reason, CancellationToken ct)
    {
        db.AuthAuditLogs.Add(new AuthAuditLog
        {
            Action = AuditAction,
            EntityType = nameof(AuthUser),
            EntityId = loginId,
            PerformedBy = performedBy ?? "system",
            Details = reason.Length > 1000 ? reason[..1000] : reason
        });
        await db.SaveChangesAsync(ct);
    }
}
