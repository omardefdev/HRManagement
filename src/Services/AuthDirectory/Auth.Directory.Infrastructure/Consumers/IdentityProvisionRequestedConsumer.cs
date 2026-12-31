using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using HRManagement.MessageContracts.Commands;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Auth.Directory.Infrastructure.Consumers;

/// <summary>
/// PLAN-82 (P-9): the Keycloak user of one login a batch asked for, made as a hire's is. A login that has one already is left alone; one that
/// was cut off meanwhile is refused by <see cref="IdentityProvisioningService.EnsureAsync"/> and says so.
/// </summary>
public sealed class IdentityProvisionRequestedConsumer(
    AuthDirectoryDbContext db,
    IdentityProvisioningService provisioning,
    ILogger<IdentityProvisionRequestedConsumer> logger) : IConsumer<IIdentityProvisionRequested>
{
    public const string WithoutEntryMessage = "لا مدخل لهذا الموظف في الدليل بعد، فلا يُعرف اسمه: أعد المحاولة بعد مزامنة الدليل";

    public async Task Consume(ConsumeContext<IIdentityProvisionRequested> context)
    {
        var ct = context.CancellationToken;
        var login = await db.AuthUsers.FirstOrDefaultAsync(u => u.Id == context.Message.LoginId, ct);
        if (login is null || login.IdpProvisioningStatus == IdpProvisioningStatuses.Succeeded)
            return;

        await IdentityProvisioningStep.RunAsync(context, db, logger, login.Id, async () =>
        {
            var name = await IdentityProvisioningService.TakeDirectoryRowAsync(db, login, ct)
                ?? throw new IdentityLifecycleException($"{IdentityLifecycleMessages.ProvisionPrefix}: {WithoutEntryMessage}");
            await provisioning.EnsureAsync(login, name, ct);
        });
    }
}

/// <summary>Four at a time: Keycloak is one container, and a batch may be a whole agency.</summary>
public sealed class IdentityProvisionRequestedConsumerDefinition : ConsumerDefinition<IdentityProvisionRequestedConsumer>
{
    public const int AtOnce = 4;

    public IdentityProvisionRequestedConsumerDefinition() => ConcurrentMessageLimit = AtOnce;
}
