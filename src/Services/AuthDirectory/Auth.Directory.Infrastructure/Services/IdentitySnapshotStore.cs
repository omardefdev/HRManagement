using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>
/// PLAN-62 (P-4): writes that must survive whatever happens to the caller's transaction. A consumer runs in its inbox's transaction, and a
/// party that faults rolls back to its savepoint; the role snapshot is taken before Keycloak is touched, so it is committed on its own —
/// a new scope, a new context, its own connection and transaction — before the first change.
/// </summary>
public interface IIdentitySnapshotStore
{
    /// <summary>
    /// Stores the snapshot of the roles the cut-off is about to remove, the user it links and the separation that takes the login,
    /// unless the login already holds a snapshot (a retry reuses it, never overwrites it). Committed when it returns.
    /// </summary>
    Task SaveSnapshotAsync(Guid authUserId, string keycloakUserId, string removedRolesJson, Guid? separationRecordId, CancellationToken ct);

    /// <summary>A local login for a Keycloak user that has none (created active, linked), committed; returns its id.</summary>
    Task<Guid> CreateLinkedLoginAsync(Guid employeeId, string username, string keycloakUserId, CancellationToken ct);
}

public sealed class IdentitySnapshotStore(IServiceScopeFactory scopes) : IIdentitySnapshotStore
{
    public async Task SaveSnapshotAsync(
        Guid authUserId, string keycloakUserId, string removedRolesJson, Guid? separationRecordId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>();
        var login = await db.AuthUsers.FirstOrDefaultAsync(u => u.Id == authUserId, ct)
            ?? throw new IdentityLifecycleException("تعذّر حفظ لقطة الأدوار: الحساب المحلي غير موجود");
        if (login.IdpRemovedRolesJson is not null)
            return;

        login.IdpRemovedRolesJson = removedRolesJson;
        login.KeycloakUserId = keycloakUserId;
        if (login.IdpDisabledBySeparationId is null && login.IsActive)
            login.IdpDisabledBySeparationId = separationRecordId;
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> CreateLinkedLoginAsync(Guid employeeId, string username, string keycloakUserId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>();
        var existing = await db.AuthUsers.FirstOrDefaultAsync(u => u.EmployeeId == employeeId && u.KeycloakUserId == keycloakUserId, ct);
        if (existing is not null)
            return existing.Id;

        var login = new AuthUser
        {
            Username = username,
            Email = $"{employeeId:N}@directory.local",
            EmployeeId = employeeId,
            PasswordHash = "EXTERNAL_KEYCLOAK",
            IsActive = true,
            KeycloakUserId = keycloakUserId,
            IdpProvisioningStatus = IdpProvisioningStatuses.Succeeded,
            IdpProvisionedAt = DateTime.UtcNow
        };
        db.AuthUsers.Add(login);
        await db.SaveChangesAsync(ct);
        return login.Id;
    }
}
