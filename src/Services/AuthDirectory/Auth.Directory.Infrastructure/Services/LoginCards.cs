using System.Security.Cryptography;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>One printed card. A class, not a record: its text form never holds the password.</summary>
public sealed class LoginCard(string? personName, string? unitName, string username, string password)
{
    public string? PersonName { get; } = personName;
    public string? UnitName { get; } = unitName;
    public string Username { get; } = username;
    public string Password { get; } = password;

    public override string ToString() => Username;
}

/// <summary>A login that gets no card, and why.</summary>
public sealed record LoginCardRefusal(string Who, string Reason);

public sealed record LoginCardsIssued(IReadOnlyList<LoginCard> Cards, IReadOnlyList<LoginCardRefusal> Refused);

/// <summary>
/// PLAN-82 (P-9): «بطاقات الدخول» — a first password for a login that never had one of its own. A card must never take over an account in
/// use: a login whose person chose his password is refused by name, and resetting it stays with the realm's administrator. The password is
/// in what this returns and nowhere else; whoever closes the page issues new cards.
/// </summary>
public sealed class LoginCards(AuthDirectoryDbContext db, IKeycloakUserProvisioningService keycloak, IConfiguration configuration)
{
    public const string AuditAction = "LoginCardIssued";
    public const int MaxAtOnce = SearchFilterBase.MaxPageSize;
    public const int PasswordLength = 14;

    public static readonly string TooManyMessage = $"تُصدر البطاقات لما لا يزيد على {MaxAtOnce} حساب في المرة الواحدة.";
    public const string NotProvisionedReason = "الحساب غير مزوَّد، أو غير نشط، أو قُطع وصوله.";
    public const string OwnPasswordReason = "اختار صاحب الحساب كلمة مروره: تعيدها إدارة Keycloak وحدها.";
    public const string NotHisUserReason = "مستخدم Keycloak المرتبط معطّل أو لا يحمل معرّف هذا الموظف.";

    /// <summary>Letters and digits nobody confuses on paper: no O or 0, no I, l or 1.</summary>
    private const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    public static string NewPassword() => RandomNumberGenerator.GetString(Letters, PasswordLength);

    public async Task<(LoginCardsIssued? Issued, string? Refusal)> IssueAsync(IReadOnlyCollection<Guid> loginIds, string issuedBy, CancellationToken ct)
    {
        var ids = loginIds.Distinct().ToArray();
        if (ids.Length > MaxAtOnce)
            return (null, TooManyMessage);
        if (!DirectorySyncSettings.Enabled(configuration))
            return (null, IdentityProvisioningBatches.SyncOffMessage);

        var logins = await db.AuthUsers.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.Username).ToListAsync(ct);
        var cards = new List<LoginCard>();
        var refused = new List<LoginCardRefusal>();
        foreach (var line in await new LoginDirectory(db).DescribeAsync(logins, ct))
        {
            if (await RefusalAsync(line.Login, ct) is { } reason)
            {
                refused.Add(new LoginCardRefusal(Who(line), reason));
                continue;
            }

            var password = NewPassword();
            // From here the caller's leaving stops nothing: a password that was set is in the audit.
            var set = await keycloak.SetTemporaryPasswordAsync(line.Login.KeycloakUserId!, password, CancellationToken.None);
            if (set.Outcome != KeycloakOutcome.Succeeded)
            {
                refused.Add(new LoginCardRefusal(Who(line), $"لم يقبل Keycloak كلمة المرور: {set.Detail}"));
                continue;
            }

            db.AuthAuditLogs.Add(new AuthAuditLog
            {
                Action = AuditAction,
                EntityType = nameof(AuthUser),
                EntityId = line.Login.Id,
                PerformedBy = issuedBy,
                PerformedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(CancellationToken.None);
            cards.Add(new LoginCard(line.PersonName, line.UnitName, line.Login.Username, password));
        }

        return (new LoginCardsIssued(cards, refused), null);
    }

    private async Task<string?> RefusalAsync(AuthUser login, CancellationToken ct)
    {
        if (login.IdpProvisioningStatus != IdpProvisioningStatuses.Succeeded || string.IsNullOrWhiteSpace(login.KeycloakUserId)
            || login.EmployeeId is not Guid employee || IdentityProvisioningService.IsInactiveOrCutOff(login))
            return NotProvisionedReason;

        var user = await keycloak.GetUserAsync(login.KeycloakUserId, ct);
        if (user.Result.Outcome != KeycloakOutcome.Succeeded || user.Value is null)
            return $"تعذّرت قراءة المستخدم من Keycloak: {user.Result.Detail}";
        if (!user.Value.Enabled || !Guid.TryParse(user.Value.Attribute(KeycloakUserProvisioningService.EmployeeIdAttribute), out var his) || his != employee)
            return NotHisUserReason;
        if (user.Value.MustChoosePassword)
            return null;

        var held = await keycloak.HasPasswordAsync(login.KeycloakUserId, ct);
        if (held.Result.Outcome != KeycloakOutcome.Succeeded)
            return $"تعذّرت قراءة المستخدم من Keycloak: {held.Result.Detail}";
        return held.Value ? OwnPasswordReason : null;
    }

    private static string Who(LoginLine line) => line.PersonName is null ? line.Login.Username : $"{line.PersonName} ({line.Login.Username})";
}
