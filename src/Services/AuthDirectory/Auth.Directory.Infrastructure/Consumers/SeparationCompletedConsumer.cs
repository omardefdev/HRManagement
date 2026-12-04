using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>
/// The separation's safety net (PLAN-62, P-5). The party cut the access off before this event exists; a login whose cut-off Keycloak has
/// not confirmed (<c>IdpDisabledAt</c> empty — not the local flag, which the party may have cleared) is cut off now, with the event's
/// separation. A failure is retried by the bus and, at its last attempt, left to the daily reconciliation (counted), never taken as done.
/// </summary>
public class SeparationCompletedConsumer(
    AuthDirectoryDbContext db,
    IdentityLeaverService leaver,
    ILogger<SeparationCompletedConsumer> logger) : IConsumer<ISeparationCompleted>
{
    public async Task Consume(ConsumeContext<ISeparationCompleted> context)
    {
        var m = context.Message;
        if (!EventSchemaVersion.Supports(m.SchemaVersion, supportedMax: 3, logger, nameof(ISeparationCompleted)))
            return;

        logger.LogInformation(
            "Auth.Directory: SeparationCompleted EmployeeId={EmployeeId}, EffectiveDate={EffectiveDate}", m.EmployeeId, m.EffectiveDate);

        var unconfirmed = await db.AuthUsers.AnyAsync(u => u.EmployeeId == m.EmployeeId && u.IdpDisabledAt == null, context.CancellationToken);
        if (!unconfirmed)
            return;

        await IdentitySafetyNet.RunAsync(
            context, db, logger, "separation-completed", m.EmployeeId, keepInactive: true,
            () => leaver.CutOffAsync(m.EmployeeId, m.SeparationRecordId, context.CancellationToken));
    }
}
