using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (P-5): how the two safety nets end a cut-off that failed. A transient failure with retries left rethrows (the bus retries); the
/// last attempt, or a failure no retry cures, undoes the work back to a savepoint, keeps the directory's intent (the employee's logins
/// inactive), counts it and returns: the daily reconciliation disables the Keycloak user later. It is never taken as done —
/// <c>IdpDisabledAt</c> stays empty.
/// </summary>
internal static class IdentitySafetyNet
{
    private const string Savepoint = "identity_safety_net";

    public static async Task RunAsync(
        ConsumeContext context, AuthDirectoryDbContext db, ILogger logger, string source, Guid employeeId, bool keepInactive, Func<Task> work)
    {
        var transaction = db.Database.CurrentTransaction;
        var useSavepoint = transaction is { SupportsSavepoints: true };
        if (useSavepoint)
            await transaction!.CreateSavepointAsync(Savepoint, context.CancellationToken);

        try
        {
            await work();
        }
        catch (Exception ex) when (!MessagingFaults.ShouldRetry(ex, context))
        {
            if (useSavepoint)
                await transaction!.RollbackToSavepointAsync(Savepoint, context.CancellationToken);
            db.ChangeTracker.Clear();

            if (keepInactive)
            {
                var active = await db.AuthUsers.Where(u => u.EmployeeId == employeeId && u.IsActive).ToListAsync(context.CancellationToken);
                foreach (var login in active)
                    login.IsActive = false;
                if (active.Count > 0)
                    await db.SaveChangesAsync(context.CancellationToken);
            }

            IdentityLifecycleMetrics.RecordSafetyNetFailure(source);
            logger.LogWarning(
                ex, "Identity safety net {Source} failed for employee {EmployeeId}; left to the daily reconciliation.", source, employeeId);
        }
    }
}
