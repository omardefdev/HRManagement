using HRManagement.ServiceDefaults.Messaging;
using HRManagement.SharedKernel.Tenancy;
using MassTransit;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// Sets <see cref="TenantIdFlow"/> from inbound message headers before consumer execution.
/// <para>
/// PLAN-69 (P-8, D-69-3): a message without the header (or with an empty or unreadable one) is refused with the reason
/// <c>missing-tenant-header</c> — it goes to <c>_error</c> and is counted — unless it is one of the national or platform messages of
/// <see cref="ConsumerTenantBinding"/>, which run inside the national tenant on purpose. Before PLAN-69 such a message ran with no
/// agency, and under row-level security its consumer saw and wrote nothing.
/// </para>
/// </summary>
public sealed class TenantIdConsumeFilter<T> : IFilter<ConsumeContext<T>>
    where T : class
{
    public void Probe(ProbeContext context) => context.CreateFilterScope("tenantId");

    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        var header = context.Headers.Get<string>(TenantIdMiddleware.HeaderName);
        if (Guid.TryParse(header, out var id) && id != Guid.Empty)
        {
            TenantIdFlow.Set(id);
        }
        else if (ConsumerTenantBinding.IsPlatformMessage(typeof(T)))
        {
            TenantIdFlow.Set(NationalTenant.Id);
        }
        else
        {
            ConsumerTenantBinding.CountMissing(typeof(T).Name);
            var refused = new MissingTenantHeaderException(typeof(T).Name);
            // The refusal comes before any consumer. Thrown alone, the transport took it for a receive fault and published
            // MassTransit:ReceiveFault, which no service's broker user may declare (deploy/bootstrap/rabbitmq-users.json): the
            // channel closed and the message came back every 30 s instead of reaching _error (AC-OPS-69f on the prod-like stack).
            // Notified as ConsumerMessageFilter notifies a consumer's fault: Fault<T> is published (MassTransit:Fault.* is allowed),
            // the receive context is marked faulted, and the message moves to _error once.
            await context.NotifyFaulted(context, TimeSpan.Zero, ConsumerTenantBinding.MissingTenantHeaderReason, refused);
            throw refused;
        }

        try
        {
            await next.Send(context);
        }
        finally
        {
            TenantIdFlow.Set(null);
        }
    }
}
