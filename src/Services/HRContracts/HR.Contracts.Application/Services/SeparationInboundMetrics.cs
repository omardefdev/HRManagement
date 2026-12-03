using System.Diagnostics.Metrics;

namespace HR.Contracts.Application.Services;

/// <summary>
/// PLAN-61 (§4, P-7): the inbound separation requests refused for good — no employee, one HR.Core does not know, one whose service has
/// ended. They are logged and counted (<c>separation_inbound_rejected_total{source,reason}</c> on /metrics), never retried. A refusal a
/// person can fix (HR.Core silent, a legal hold, no classified regime, a type the regime refuses) is not counted here: it goes back to the
/// broker's retry and error path.
/// </summary>
public static class SeparationInboundMetrics
{
    public const string MeterName = "HRManagement.Separation";
    public const string RejectedCounterName = "separation_inbound_rejected";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Rejected = Meter.CreateCounter<long>(
        RejectedCounterName, description: "Inbound separation requests refused for good (no employee, unknown, service ended)");

    public static void CountRejected(string source, string reason) =>
        Rejected.Add(1, new KeyValuePair<string, object?>("source", source), new KeyValuePair<string, object?>("reason", reason));
}
