using System.Diagnostics.Metrics;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Tenancy;

namespace HRManagement.ServiceDefaults.Messaging;

/// <summary>
/// PLAN-69 (P-8, D-69-3): which consumers take messages with no agency. Every consumer is bound to an agency (its message carries
/// <c>X-Tenant-ID</c>, and it runs inside that agency) except the ones named here, which take national or platform messages and run
/// inside the national tenant on purpose. An agency-bound message that arrives without the header is refused by
/// <see cref="TenantIdConsumeFilter{T}"/> with the reason <see cref="MissingTenantHeaderReason"/> and goes to <c>_error</c>; it is
/// counted (<c>message_without_tenant_header_total{message}</c>). The architecture test Ops069ConsumerTenantBindingTests holds every
/// consumer of the code in exactly one of the two lists (the other one is its agency-bound list).
/// </summary>
public static class ConsumerTenantBinding
{
    public const string MissingTenantHeaderReason = "missing-tenant-header";

    public const string CounterName = "message_without_tenant_header_total";

    /// <summary>The consumers of national or platform messages (full type names).</summary>
    public static readonly IReadOnlyList<string> PlatformConsumers =
    [
        typeof(AgencyOnboardedKnownTenantConsumer).FullName!,
        "HR.Core.Infrastructure.Consumers.PolicyPublishedCacheInvalidationConsumer",
        "HR.Core.Infrastructure.Consumers.ReferenceDataChangedConsumer"
    ];

    /// <summary>The messages those consumers take: without the header they run inside the national tenant.</summary>
    public static readonly IReadOnlyList<Type> PlatformMessages =
    [
        typeof(IAgencyOnboarded),
        typeof(IPolicyPublished),
        typeof(IReferenceDataChanged)
    ];

    private static readonly Meter Meter = new(TenantResolution.MeterName);

    private static readonly Counter<long> Missing = Meter.CreateCounter<long>(
        CounterName,
        description: "PLAN-69: agency-bound messages refused because they carried no X-Tenant-ID header, by message type.");

    public static bool IsPlatformMessage(Type messageType) => PlatformMessages.Contains(messageType);

    internal static void CountMissing(string messageType) =>
        Missing.Add(1, new KeyValuePair<string, object?>("message", messageType));
}

/// <summary>An agency-bound message without its agency header (D-69-3): not retried, sent to <c>_error</c> with the reason.</summary>
public sealed class MissingTenantHeaderException(string messageType)
    : InvalidOperationException(
        $"{ConsumerTenantBinding.MissingTenantHeaderReason}: {messageType} is bound to an agency and arrived without the X-Tenant-ID header.")
{
    public string Reason => ConsumerTenantBinding.MissingTenantHeaderReason;

    public string MessageType { get; } = messageType;
}
