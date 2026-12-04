using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>
/// The status change's safety net (PLAN-62, P-5). A status that ends or suspends the access cuts it off in Keycloak when a login's cut-off
/// is not confirmed (<c>IdpDisabledAt</c> empty); an active status gives back the logins no separation took (a suspension that ends), as
/// before. A login a separation disabled is never re-enabled here: PLAN-63's rehire owns it.
/// </summary>
public class EmployeeStatusChangedConsumer(
    AuthDirectoryDbContext db,
    IdentityLeaverService leaver,
    ILogger<EmployeeStatusChangedConsumer> logger) : IConsumer<IEmployeeStatusChanged>
{
    public async Task Consume(ConsumeContext<IEmployeeStatusChanged> context)
    {
        var m = context.Message;
        logger.LogInformation("Auth.Directory: EmployeeStatusChanged EmployeeId={EmployeeId}", m.EmployeeId);

        var logins = await db.AuthUsers.AsNoTracking()
            .Where(u => u.EmployeeId == m.EmployeeId)
            .Select(u => new { u.IsActive, u.IdpDisabledAt, u.IdpDisabledBySeparationId })
            .ToListAsync(context.CancellationToken);
        if (logins.Count == 0)
            return;

        if (EndsAccess(m.NewStatus))
        {
            if (!logins.Any(l => l.IdpDisabledAt == null))
                return;
            await IdentitySafetyNet.RunAsync(
                context, db, logger, "status-changed", m.EmployeeId, keepInactive: true,
                () => leaver.CutOffAsync(m.EmployeeId, null, context.CancellationToken));
            return;
        }

        if (!logins.Any(l => l.IdpDisabledBySeparationId == null && (!l.IsActive || l.IdpDisabledAt != null)))
            return;
        await IdentitySafetyNet.RunAsync(
            context, db, logger, "status-returned", m.EmployeeId, keepInactive: false,
            () => leaver.ReturnAfterStatusAsync(m.EmployeeId, context.CancellationToken));
    }

    /// <summary>The statuses that end or suspend the access (unchanged since before PLAN-62).</summary>
    public static bool EndsAccess(string? status)
    {
        if (string.IsNullOrEmpty(status))
            return false;
        return status.Contains("Term", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Inactive", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Suspended", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Resign", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Retir", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Deceas", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Anonym", StringComparison.OrdinalIgnoreCase)
            || status.Contains("Merg", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "0", StringComparison.Ordinal);
    }
}
