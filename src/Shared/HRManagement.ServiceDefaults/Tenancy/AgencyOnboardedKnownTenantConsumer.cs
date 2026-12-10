using HRManagement.MessageContracts.Events;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.ServiceDefaults.Tenancy;

/// <summary>
/// PLAN-69 (P-5): every service with consumers learns a new agency from HR.Core's <c>IAgencyOnboarded</c> and registers it in its
/// <c>KnownTenants</c>. A platform message (no agency header): it runs inside the national tenant on purpose
/// (<see cref="ConsumerTenantBinding"/>). HR.Core, whose registry is its <c>Tenants</c> table, has no
/// <see cref="IKnownTenantRegistry"/> and does nothing.
/// </summary>
public sealed class AgencyOnboardedKnownTenantConsumer : IConsumer<IAgencyOnboarded>
{
    public async Task Consume(ConsumeContext<IAgencyOnboarded> context)
    {
        var registry = context.GetPayload<IServiceProvider>().GetService<IKnownTenantRegistry>();
        if (registry is null || context.Message.TenantId == Guid.Empty)
            return;
        await registry.RegisterAsync(context.Message.TenantId, KnownTenantSources.AgencyOnboarded, isActive: true, context.CancellationToken);
    }
}
