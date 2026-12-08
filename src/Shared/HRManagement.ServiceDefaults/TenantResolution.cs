using System.Diagnostics.Metrics;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// PLAN-68 (§2, D-68-2): who may name the tenant of a request with <see cref="TenantIdMiddleware.HeaderName"/>.
/// </summary>
public enum TenantHeaderSource
{
    /// <summary>
    /// The gateway: only a service account (client credentials) names its tenant by header. A human or anonymous caller gets the
    /// tenant of his claim or of his platform session, or none; a header he sent is ignored and recorded.
    /// </summary>
    ServiceAccountsOnly,

    /// <summary>
    /// A service behind the gateway: every caller that reaches it is gateway-proven or a service account (PLAN-42), and the gateway
    /// writes the tenant it resolved into the header, so the service reads the header for a caller without a claim and for a
    /// platform admin (his session's tenant, which only the gateway knows).
    /// </summary>
    Services
}

/// <summary>The caller kinds of the resolution table and of <c>tenant_header_resolution_total{caller}</c>.</summary>
public static class TenantCallerKind
{
    public const string PlatformAdmin = "platform-admin";
    public const string ServiceAccount = "service-account";
    public const string User = "user";
    public const string Anonymous = "anonymous";

    public static string Of(System.Security.Claims.ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
            return Anonymous;
        if (user.IsInRole(HrManagementRoles.PlatformAdmin))
            return PlatformAdmin;
        return IsServiceClient(user) ? ServiceAccount : User;
    }

    /// <summary>
    /// PLAN-68 (review): a service account here is a token whose <c>azp</c> (or <c>client_id</c>) names one of the platform's service
    /// clients. Unlike <see cref="ServiceCallerPrincipal.IsServiceAccount"/>, a user's name never decides: a cookie session carries no
    /// <c>azp</c>, so a person named <c>service-account-x</c> would otherwise choose a tenant by header at the gateway.
    /// </summary>
    public static bool IsServiceClient(System.Security.Claims.ClaimsPrincipal user)
    {
        var client = user.FindFirst("azp")?.Value ?? user.FindFirst("client_id")?.Value;
        return !string.IsNullOrWhiteSpace(client) && ServiceClientIds.All.Contains(client, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>What <see cref="TenantIdMiddleware"/> resolved: the tenant, whether it came from the header, and whether a header was ignored.</summary>
public sealed record TenantResolutionResult(Guid? TenantId, bool FromHeader, string Caller, bool HeaderIgnored);

/// <summary>PLAN-68 (D-68-2): the setting, its reading, and the counter of the tenants that came from the header.</summary>
public static class TenantResolution
{
    public const string AcceptHeaderFromKey = "TenantResolution:AcceptHeaderFrom";

    /// <summary>The reason of the gateway's audit row when a non-service caller's header named a tenant the gateway did not take.</summary>
    public const string ClientHeaderIgnoredReason = "client-tenant-header-ignored";

    public const string MeterName = "HRManagement.Tenancy";
    public const string CounterName = "tenant_header_resolution_total";

    private static readonly Meter Meter = new(MeterName);

    /// <summary>One count for every request whose tenant came from the header, by caller kind.</summary>
    private static readonly Counter<long> FromHeader = Meter.CreateCounter<long>(
        CounterName,
        description: "PLAN-68: requests whose tenant came from the X-Tenant-ID header, by caller kind (platform-admin, service-account, user, anonymous).");

    internal static void CountFromHeader(string caller) =>
        FromHeader.Add(1, new KeyValuePair<string, object?>("caller", caller));

    /// <summary>
    /// The configured source. A missing value is <see cref="TenantHeaderSource.ServiceAccountsOnly"/>, the closed one; a value that is
    /// neither name stops the host, naming the key, rather than falling back to either.
    /// </summary>
    public static TenantHeaderSource Read(IConfiguration? configuration)
    {
        var value = configuration?[AcceptHeaderFromKey];
        if (string.IsNullOrWhiteSpace(value))
            return TenantHeaderSource.ServiceAccountsOnly;
        if (TryParse(value, out var source))
            return source;
        throw new InvalidOperationException(
            $"{AcceptHeaderFromKey} is '{value}'; it must be {nameof(TenantHeaderSource.ServiceAccountsOnly)} or {nameof(TenantHeaderSource.Services)}.");
    }

    public static bool TryParse(string? value, out TenantHeaderSource source)
    {
        source = TenantHeaderSource.ServiceAccountsOnly;
        if (string.Equals(value?.Trim(), nameof(TenantHeaderSource.ServiceAccountsOnly), StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.Equals(value?.Trim(), nameof(TenantHeaderSource.Services), StringComparison.OrdinalIgnoreCase))
        {
            source = TenantHeaderSource.Services;
            return true;
        }
        return false;
    }

    /// <summary>
    /// The one resolver of a request's tenant (D-68-2). A platform admin: his session's tenant; in a service, the tenant the gateway
    /// forwarded for him. Anyone else: his tenant claim. The header names the tenant only for a service account, or, in a service, for
    /// a caller without a claim. A header that named another tenant than the one resolved, or none, is reported as ignored, unless
    /// the caller is a service account.
    /// </summary>
    public static TenantResolutionResult Resolve(HttpContext context, TenantHeaderSource source)
    {
        var caller = TenantCallerKind.Of(context.User);
        var sent = context.Request.Headers.TryGetValue(TenantIdMiddleware.HeaderName, out var values)
            && !string.IsNullOrWhiteSpace(values.FirstOrDefault());
        Guid? header = sent && Guid.TryParse(values.FirstOrDefault(), out var parsed) ? parsed : null;

        TenantResolutionResult Result(Guid? tenant, bool fromHeader) =>
            new(tenant, fromHeader, caller,
                sent && !fromHeader && caller != TenantCallerKind.ServiceAccount && (header is null || tenant != header));

        if (caller == TenantCallerKind.PlatformAdmin)
        {
            if (context.Items.TryGetValue(PlatformTenantSessionMiddleware.ItemKey, out var sessionItem)
                && sessionItem is PlatformTenantSessionEntry session)
                return Result(session.TenantId, fromHeader: false);
            return source == TenantHeaderSource.Services && header is not null
                ? Result(header, fromHeader: true)
                : Result(null, fromHeader: false);
        }

        if (Guid.TryParse(context.User.FindFirst(TenantContext.TenantClaimType)?.Value, out var claim))
            return Result(claim, fromHeader: false);

        if (header is not null && (source == TenantHeaderSource.Services || caller == TenantCallerKind.ServiceAccount))
            return Result(header, fromHeader: true);

        return Result(null, fromHeader: false);
    }
}
