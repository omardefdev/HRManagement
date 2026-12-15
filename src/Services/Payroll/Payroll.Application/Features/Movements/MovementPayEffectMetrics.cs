using System.Diagnostics.Metrics;

namespace Payroll.Application.Features.Movements;

/// <summary>
/// PLAN-73 (P-4, P-5): what a movement's messages say about the one point of application, on Payroll's /metrics.
/// <list type="bullet">
/// <item><c>movement_pay_effect_missing_total{kind}</c>: a final event (<c>ITransferExecuted</c>, <c>ISecondmentExecuted</c>) whose
/// request has no effect row — the party step never ran, or the event carries no request id. The final event applies nothing.</item>
/// <item><c>movement_legacy_message_total{kind,reason}</c>: a message of an earlier version (no decision date): its date is the
/// execution's day and its amounts are not read; <c>reason</c> says <c>no-effective-date</c>, or <c>amount-ignored</c> when it carried a
/// non-zero amount (then logged by the request's id, for a manual request if one is needed).</item>
/// </list>
/// Counts and ids only: never an amount (CodeQL's cleartext rule, PLAN-73's own).
/// </summary>
public static class MovementPayEffectMetrics
{
    public const string MeterName = "HRManagement.PayrollMovements";
    public const string MissingCounterName = "movement_pay_effect_missing";
    public const string LegacyCounterName = "movement_legacy_message";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Missing = Meter.CreateCounter<long>(
        MissingCounterName, description: "Final movement events whose request has no pay effect row in Payroll");

    private static readonly Counter<long> Legacy = Meter.CreateCounter<long>(
        LegacyCounterName, description: "Movement messages of an earlier version: no decision date, amounts not read");

    public static void CountMissing(string kind) => Missing.Add(1, new KeyValuePair<string, object?>("kind", kind));

    public static void CountLegacy(string kind, string reason) =>
        Legacy.Add(1, new KeyValuePair<string, object?>("kind", kind), new KeyValuePair<string, object?>("reason", reason));
}
