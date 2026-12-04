using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>
/// PLAN-62 (§1, P-5): the separation's Auth.Directory party cuts the leaver's access off in Keycloak itself
/// (<see cref="IdentityLeaverService.CutOffAsync"/>) and acknowledges only what Keycloak confirmed: evidence <c>auth:idp-disabled:{n}</c>,
/// with the counts of <c>already-disabled</c>, <c>no-idp-user</c> and <c>unlinked</c> when there are any (<c>auth:no-account</c> when the
/// employee has none; <c>auth:local-only:{n}</c> where the sync is off and not required). A failure faults through <c>PartyAckFlow</c>,
/// transient ones retried first, and the record waits in an intervention. Its compensation gives back only the logins this separation took.
/// </summary>
public class SeparationPartyAckConsumer(IdentityLeaverService leaver) : SeparationPartyAckConsumerBase(ProcessParties.AuthDirectory)
{
    protected override async Task<string?> ExecuteAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var result = await leaver.CutOffAsync(m.EmployeeId, m.SeparationRecordId, context.CancellationToken);
        return result.Evidence;
    }

    protected override async Task<string?> CompensateAsync(ConsumeContext<IExecuteSeparationParty> context)
    {
        var m = context.Message;
        var restored = await leaver.RestoreAsync(m.EmployeeId, m.SeparationRecordId, context.CancellationToken);
        return restored > 0 ? $"auth:idp-restored:{restored}" : "auth:compensate-noop";
    }
}

public class TransferPartyAckConsumer() : TransferPartyAckConsumerBase(ProcessParties.AuthDirectory);

/// <summary>FUN-001-B: hire saga party — require AuthUser linked to EmployeeId.</summary>
public class HirePartyAckConsumer(AuthDirectoryDbContext db) : HirePartyAckConsumerBase(ProcessParties.AuthDirectory)
{
    protected override async Task ExecuteAsync(ConsumeContext<IExecuteHireParty> context)
    {
        var employeeId = context.Message.EmployeeId;
        var exists = await db.AuthUsers.AsNoTracking()
            .AnyAsync(u => u.EmployeeId == employeeId && u.IsActive, context.CancellationToken);
        if (!exists)
        {
            throw new InvalidOperationException(
                $"لا يوجد حساب دليل نشط مرتبط بالموظف {employeeId} — انتظر IEmployeeCreated أو أنشئ الحساب.");
        }
    }

    protected override async Task CompensateAsync(ConsumeContext<IExecuteHireParty> context)
    {
        var users = await db.AuthUsers
            .Where(u => u.EmployeeId == context.Message.EmployeeId && u.IsActive)
            .ToListAsync(context.CancellationToken);
        foreach (var u in users)
            u.IsActive = false;
        if (users.Count > 0)
            await db.SaveChangesAsync(context.CancellationToken);
    }
}

public class SecondmentPartyAckConsumer() : SecondmentPartyAckConsumerBase(ProcessParties.AuthDirectory);

