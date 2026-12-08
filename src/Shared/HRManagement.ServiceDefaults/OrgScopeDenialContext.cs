using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace HRManagement.ServiceDefaults;

/// <summary>IAM-002 org-scope denial captured for gateway audit (AC-03).</summary>
public sealed class OrgScopeDenialRecord
{
    public Guid? TenantId { get; init; }
    public Guid? ScopeOrgUnitId { get; init; }
    public string Reason { get; init; } = "org-scope-denied";
    public string? ResourceType { get; init; }
    public string? ResourceId { get; init; }
}

/// <summary>
/// The bridge from a module's org-scope denial to the gateway's audit row (AC-03). In the module the denial is kept in
/// <c>HttpContext.Items</c> and stated in three response headers; the gateway's response transform moves those headers into its own
/// request's items (<see cref="TakeFromProxiedResponse"/>) and strips them, so the audit middleware reads the reason, the resource type
/// and the resource id, and the client sees none of them. PLAN-65: before, the items of the module's process never reached the gateway,
/// and every proxied denial was audited without its reason.
/// </summary>
public static class OrgScopeDenialContext
{
    public const string ItemKey = "OrgScopeDenial";
    public const string ReasonHeader = "X-Hrm-OrgScope-Denial";
    public const string ResourceTypeHeader = "X-Hrm-OrgScope-Resource-Type";
    public const string ResourceIdHeader = "X-Hrm-OrgScope-Resource-Id";

    public static void Record(
        HttpContext? http,
        ClaimsPrincipal user,
        string reason = "org-scope-denied",
        string? resourceType = null,
        string? resourceId = null,
        Guid? scopeOrgUnitId = null)
    {
        if (http is null)
            return;

        Guid? tenantId = null;
        var claim = user.FindFirst(TenantContext.TenantClaimType)?.Value;
        if (Guid.TryParse(claim, out var parsed))
            tenantId = parsed;

        http.Items[ItemKey] = new OrgScopeDenialRecord
        {
            TenantId = tenantId,
            ScopeOrgUnitId = scopeOrgUnitId ?? TryParseScopeOrgUnit(user),
            Reason = reason,
            ResourceType = resourceType,
            ResourceId = resourceId
        };

        if (!http.Response.HasStarted)
        {
            http.Response.Headers[ReasonHeader] = reason;
            if (!string.IsNullOrEmpty(resourceType))
                http.Response.Headers[ResourceTypeHeader] = resourceType;
            if (!string.IsNullOrEmpty(resourceId))
                http.Response.Headers[ResourceIdHeader] = resourceId;
        }
    }

    /// <summary>
    /// Gateway: the denial a module stated in its response headers, kept in this request's items for the audit row (unless the gateway
    /// recorded its own), and the headers removed from the response the client receives.
    /// </summary>
    public static void TakeFromProxiedResponse(HttpContext http)
    {
        var headers = http.Response.Headers;
        var reason = headers[ReasonHeader].ToString();
        var resourceType = headers[ResourceTypeHeader].ToString();
        var resourceId = headers[ResourceIdHeader].ToString();
        headers.Remove(ReasonHeader);
        headers.Remove(ResourceTypeHeader);
        headers.Remove(ResourceIdHeader);
        if (reason.Length == 0 || Get(http) is not null)
            return;

        Guid? tenantId = Guid.TryParse(http.User.FindFirst(TenantContext.TenantClaimType)?.Value, out var parsed) ? parsed : null;
        http.Items[ItemKey] = new OrgScopeDenialRecord
        {
            TenantId = tenantId,
            ScopeOrgUnitId = TryParseScopeOrgUnit(http.User),
            Reason = reason,
            ResourceType = resourceType.Length > 0 ? resourceType : null,
            ResourceId = resourceId.Length > 0 ? resourceId : null
        };
    }

    /// <summary>PLAN-68 (D-68-2): the item that marks a request whose client-sent tenant header was not taken.</summary>
    public const string ClientTenantHeaderIgnoredItemKey = "ClientTenantHeaderIgnored";

    /// <summary>
    /// PLAN-68: marks the request so the gateway's audit row carries <see cref="TenantResolution.ClientHeaderIgnoredReason"/> when no
    /// org-scope denial gives another reason. Nothing of the header's value is kept, and no response header is written.
    /// </summary>
    public static void MarkClientTenantHeaderIgnored(HttpContext? http)
    {
        if (http is not null)
            http.Items[ClientTenantHeaderIgnoredItemKey] = true;
    }

    public static bool IsClientTenantHeaderIgnored(HttpContext? http) =>
        http?.Items.TryGetValue(ClientTenantHeaderIgnoredItemKey, out var value) == true && value is true;

    /// <summary>The reason of the audit row: an org-scope denial's reason first, then an ignored client tenant header, else none.</summary>
    public static string? AuditReason(HttpContext? http) =>
        Get(http)?.Reason ?? (IsClientTenantHeaderIgnored(http) ? TenantResolution.ClientHeaderIgnoredReason : null);

    public static OrgScopeDenialRecord? Get(HttpContext? http) =>
        http?.Items.TryGetValue(ItemKey, out var value) == true && value is OrgScopeDenialRecord record
            ? record
            : null;

    private static Guid? TryParseScopeOrgUnit(ClaimsPrincipal user)
    {
        var value = user.FindFirst(HrOrgScopeVisibility.ScopeOrgUnitClaimType)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
