using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (§2, P-6): a new employee's login, and its Keycloak user. The login is created <c>Pending</c>, then provisioned
/// (<see cref="IdentityProvisioningService.EnsureAsync"/>); a later delivery continues until <c>Succeeded</c> — no early exit.
/// It ends as a party does (PLAN-40): a transient failure with retries left rethrows; the last attempt, or a failure that is not transient,
/// saves <c>Failed</c> with its message and returns, so the status commits with the inbox receipt and «فشل التزويد» shows it. Where the
/// sync is off and not required, <c>Pending</c> stays and nothing is thrown.
/// </summary>
public class EmployeeCreatedConsumer(
    AuthDirectoryDbContext db,
    IdentityProvisioningService provisioning,
    ILogger<EmployeeCreatedConsumer> logger) : IConsumer<IEmployeeCreated>
{
    private const string Savepoint = "identity_provisioning";

    public async Task Consume(ConsumeContext<IEmployeeCreated> context)
    {
        var m = context.Message;
        var correlationId = context.Headers.Get<string>(CorrelationIdMiddleware.HeaderName) ?? context.CorrelationId?.ToString();
        logger.LogInformation("Auth.Directory: EmployeeCreated EmployeeId={EmployeeId}, CorrelationId={CorrelationId}", m.EmployeeId, correlationId);

        var login = await db.AuthUsers.FirstOrDefaultAsync(u => u.EmployeeId == m.EmployeeId, context.CancellationToken);
        if (login is null)
        {
            // Derived from the employee id, never the national identifier. Using the number as a username published it into Keycloak,
            // into every audit log that records a username, and onto any screen that shows who performed an action.
            login = new AuthUser
            {
                Username = IdentityLeaverService.ProvisionedUsername(m.EmployeeId),
                Email = $"{m.EmployeeId:N}@directory.local",
                EmployeeId = m.EmployeeId,
                ScopeOrgUnitId = m.PrimaryOrgUnitId,
                TenantId = m.TenantId ?? Guid.Empty,
                PasswordHash = "EXTERNAL_KEYCLOAK",
                IsActive = true,
                IdpProvisioningStatus = IdpProvisioningStatuses.Pending
            };
            db.AuthUsers.Add(login);
            await db.SaveChangesAsync(context.CancellationToken);
        }
        else if (login.IdpProvisioningStatus == IdpProvisioningStatuses.Succeeded)
        {
            return;
        }
        else if (IdentityProvisioningService.IsInactiveOrCutOff(login))
        {
            // A replayed event for a login that is inactive or cut off provisions nothing (and records no failure).
            logger.LogInformation("Auth.Directory: EmployeeCreated for inactive or cut-off login {LoginId}: nothing provisioned", login.Id);
            return;
        }

        var transaction = db.Database.CurrentTransaction;
        var useSavepoint = transaction is { SupportsSavepoints: true };
        if (useSavepoint)
            await transaction!.CreateSavepointAsync(Savepoint, context.CancellationToken);

        try
        {
            await provisioning.EnsureAsync(login, m.FullName, context.CancellationToken);
            await db.SaveChangesAsync(context.CancellationToken);
        }
        catch (Exception ex) when (!MessagingFaults.ShouldRetry(ex, context))
        {
            if (useSavepoint)
                await transaction!.RollbackToSavepointAsync(Savepoint, context.CancellationToken);
            var loginId = login.Id;
            db.ChangeTracker.Clear();
            var saved = await db.AuthUsers.FirstAsync(u => u.Id == loginId, context.CancellationToken);
            IdentityProvisioningService.MarkFailed(saved, ex);
            await db.SaveChangesAsync(context.CancellationToken);
            logger.LogWarning(ex, "Keycloak provisioning failed for local login {LoginId}; saved as Failed for a retry.", loginId);
        }
    }
}
