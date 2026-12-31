using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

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

/// <summary>
/// PLAN-62 (§2, P-6): the hire's Auth.Directory party waits for the Keycloak account. <c>IdpProvisioningStatus=Succeeded</c> with a
/// <c>KeycloakUserId</c> → evidence <c>auth:kc:{KeycloakUserId}</c>; <c>Pending</c>, or no login yet, is transient (the party's retries
/// wait for <c>IEmployeeCreated</c>); <c>Failed</c> faults. <c>Deferred</c> (PLAN-82: he was imported, left and is hired again) is transient
/// too: the hire's event provisions it. Where the sync is off and not required: the local login, evidence
/// <c>auth:sync-off</c>.
/// </summary>
public class HirePartyAckConsumer(AuthDirectoryDbContext db, IConfiguration configuration) : HirePartyAckConsumerBase(ProcessParties.AuthDirectory)
{
    protected override async Task<string?> ExecuteWithEvidenceAsync(ConsumeContext<IExecuteHireParty> context)
    {
        var employeeId = context.Message.EmployeeId;
        var logins = await db.AuthUsers.AsNoTracking()
            .Where(u => u.EmployeeId == employeeId)
            .Select(u => new { u.Id, u.IsActive, u.KeycloakUserId, u.IdpProvisioningStatus, u.IdpProvisioningError })
            .ToListAsync(context.CancellationToken);

        if (!DirectorySyncSettings.Enabled(configuration))
        {
            if (DirectorySyncSettings.Required(configuration))
                throw new IdentityLifecycleException("تعذّر تزويد حساب الدخول في Keycloak: المزامنة مع Keycloak معطّلة والإعداد يشترطها (Keycloak:DirectorySync:Required)");
            var local = logins.FirstOrDefault(l => l.IsActive)
                ?? throw new IdentityProvisioningPendingException("لا يوجد بعد حساب دليل نشط مرتبط بالموظف — بانتظار IEmployeeCreated.");
            return await AcknowledgedAsync(local.Id, "auth:sync-off", context);
        }

        var provisioned = logins.FirstOrDefault(l =>
            l.IsActive && l.IdpProvisioningStatus == IdpProvisioningStatuses.Succeeded && !string.IsNullOrWhiteSpace(l.KeycloakUserId));
        if (provisioned is not null)
            return await AcknowledgedAsync(provisioned.Id, $"auth:kc:{provisioned.KeycloakUserId}", context);

        var failed = logins.FirstOrDefault(l => l.IdpProvisioningStatus == IdpProvisioningStatuses.Failed);
        if (failed is not null)
            throw new IdentityLifecycleException(failed.IdpProvisioningError ?? "تعذّر تزويد حساب الدخول في Keycloak");

        throw new IdentityProvisioningPendingException("حساب الدخول في Keycloak لم يُزوَّد بعد — بانتظار تزويد الحساب.");
    }

    /// <summary>The acknowledgement's evidence, kept in the audit log beside the login (the hire saga keeps only the party's name).</summary>
    private async Task<string> AcknowledgedAsync(Guid loginId, string evidence, ConsumeContext<IExecuteHireParty> context)
    {
        db.AuthAuditLogs.Add(new AuthAuditLog
        {
            Action = "HirePartyAcknowledged",
            EntityType = nameof(AuthUser),
            EntityId = loginId,
            PerformedBy = "system:hire-saga",
            Details = $"{evidence} transaction={context.Message.ServiceTransactionId:D}"
        });
        await db.SaveChangesAsync(context.CancellationToken);
        return evidence;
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

