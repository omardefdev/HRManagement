using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (P-6), shared by the hire and the batch of PLAN-82: how a provisioning that failed ends. A transient failure with retries left
/// rethrows (the bus retries); the last attempt, or a failure no retry cures, undoes the work back to a savepoint and saves <c>Failed</c>
/// with its message, so the status commits with the inbox receipt.
/// </summary>
internal static class IdentityProvisioningStep
{
    private const string Savepoint = "identity_provisioning";

    public static async Task RunAsync(ConsumeContext context, AuthDirectoryDbContext db, ILogger logger, Guid loginId, Func<Task> provision)
    {
        var transaction = db.Database.CurrentTransaction;
        var useSavepoint = transaction is { SupportsSavepoints: true };
        if (useSavepoint)
            await transaction!.CreateSavepointAsync(Savepoint, context.CancellationToken);

        try
        {
            await provision();
            await db.SaveChangesAsync(context.CancellationToken);
        }
        catch (Exception ex) when (!MessagingFaults.ShouldRetry(ex, context))
        {
            if (useSavepoint)
                await transaction!.RollbackToSavepointAsync(Savepoint, context.CancellationToken);
            db.ChangeTracker.Clear();
            var saved = await db.AuthUsers.FirstAsync(u => u.Id == loginId, context.CancellationToken);
            IdentityProvisioningService.MarkFailed(saved, ex);
            await db.SaveChangesAsync(context.CancellationToken);
            logger.LogWarning(ex, "Keycloak provisioning failed for local login {LoginId}; saved as Failed for a retry.", loginId);
        }
    }
}
