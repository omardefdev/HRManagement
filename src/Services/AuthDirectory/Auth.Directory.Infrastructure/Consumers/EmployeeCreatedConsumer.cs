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
/// <para>
/// PLAN-82 (P-9): an imported employee's login has a name a person can type (<see cref="IImportedLoginNames"/>), and is made
/// <c>Deferred</c> when his file asked for no account: Keycloak is not called, a batch of the directory does it later. A hire's event for such
/// a login (he left and is hired again) provisions it.
/// </para>
/// </summary>
public class EmployeeCreatedConsumer(
    AuthDirectoryDbContext db,
    IdentityProvisioningService provisioning,
    IImportedLoginNames importedNames,
    ILogger<EmployeeCreatedConsumer> logger) : IConsumer<IEmployeeCreated>
{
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
                Username = m.ImportId is null
                    ? IdentityLeaverService.ProvisionedUsername(m.EmployeeId)
                    : await importedNames.NextAsync(context.CancellationToken),
                Email = $"{m.EmployeeId:N}@directory.local",
                EmployeeId = m.EmployeeId,
                ScopeOrgUnitId = m.PrimaryOrgUnitId,
                TenantId = m.TenantId ?? Guid.Empty,
                PasswordHash = "EXTERNAL_KEYCLOAK",
                IsActive = true,
                IdpProvisioningStatus = m.ProvisionIdentity == false ? IdpProvisioningStatuses.Deferred : IdpProvisioningStatuses.Pending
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

        if (m.ProvisionIdentity == false)
            return;
        // A login deferred until now never reached Keycloak: it takes the unit he is hired to, as a new one does.
        if (login.IdpProvisioningStatus == IdpProvisioningStatuses.Deferred && string.IsNullOrWhiteSpace(login.KeycloakUserId))
            login.ScopeOrgUnitId = m.PrimaryOrgUnitId ?? login.ScopeOrgUnitId;

        await IdentityProvisioningStep.RunAsync(context, db, logger, login.Id,
            () => provisioning.EnsureAsync(login, m.FullName, context.CancellationToken));
    }
}
