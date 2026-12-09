using HRManagement.ServiceDefaults;

namespace HRManagement.Gateway.Middleware;

/// <summary>
/// PLAN-68 (§3, D-68-3): the gateway's view of <see cref="PathSegmentRedactor"/>, from <c>GatewayAudit:RedactedPathSegments</c>
/// (default <c>["/api/files/links/"]</c>). Every place the gateway keeps a request path uses it: the audit row and its security
/// events, the "Gateway routed" and "GatewayAudit" log lines, and <see cref="Services.GatewayRequestMetricsStore"/>.
/// </summary>
public sealed class GatewayAuditPathRedactor(PathSegmentRedactor inner)
{
    public static GatewayAuditPathRedactor Default { get; } = new(PathSegmentRedactor.Default);

    public static GatewayAuditPathRedactor FromConfiguration(IConfiguration configuration) =>
        new(PathSegmentRedactor.FromConfiguration(configuration));

    public IReadOnlyList<string> Prefixes => inner.Prefixes;

    /// <summary>The path to store: the segment after each prefix replaced by <c>[redacted]</c>.</summary>
    public string Redact(string? path) => inner.Redact(path);

    /// <summary>A request text for a log line: redacted, and without line breaks.</summary>
    public string ForLog(string? text) => inner.ForLog(text);
}
