using System.Diagnostics.Metrics;

namespace Auth.Directory.Infrastructure.Services;

/// <summary>
/// PLAN-62: the identity lifecycle's counters, on a meter <c>OpenTelemetryExtensions</c> exports (<c>/metrics</c>).
/// <list type="bullet">
/// <item><c>identity_leaver_drift_total</c>: a leaver's Keycloak user found enabled by the reconciliation, and disabled again.</item>
/// <item><c>identity_leaver_safety_net_failed_total</c>: a safety net's cut-off that failed on its last attempt, left to the reconciliation.</item>
/// <item><c>identity_provisioning_failed_total</c>: a hire's provisioning saved as Failed.</item>
/// </list>
/// </summary>
public static class IdentityLifecycleMetrics
{
    public const string MeterName = "HRManagement.IdentityLifecycle";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Drift = Meter.CreateCounter<long>(
        "identity_leaver_drift_total", description: "Leavers whose Keycloak user the reconciliation found enabled and disabled again");

    private static readonly Counter<long> SafetyNetFailed = Meter.CreateCounter<long>(
        "identity_leaver_safety_net_failed_total", description: "Safety-net cut-offs that failed on their last attempt (left to the reconciliation)");

    private static readonly Counter<long> ProvisioningFailed = Meter.CreateCounter<long>(
        "identity_provisioning_failed_total", description: "Hire provisionings saved as Failed");

    public static void RecordDrift(int count)
    {
        if (count > 0)
            Drift.Add(count);
    }

    public static void RecordSafetyNetFailure(string source) =>
        SafetyNetFailed.Add(1, new KeyValuePair<string, object?>("source", source));

    public static void RecordProvisioningFailure() => ProvisioningFailed.Add(1);
}
