using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// Puts the request's tenant into <see cref="TenantIdFlow"/> and <c>HttpContext.Items</c>, as <see cref="TenantResolution.Resolve"/>
/// decides it under <c>TenantResolution:AcceptHeaderFrom</c> (PLAN-68, D-68-2): <see cref="TenantHeaderSource.ServiceAccountsOnly"/>
/// at the gateway, <see cref="TenantHeaderSource.Services"/> in each service. A tenant taken from the header is counted by caller kind
/// (<c>tenant_header_resolution_total{caller}</c>); a header that was not taken from a non-service caller is marked for the gateway's
/// audit row (<see cref="OrgScopeDenialContext.MarkClientTenantHeaderIgnored"/>), without its value.
/// </summary>
public sealed class TenantIdMiddleware(RequestDelegate next, IConfiguration? configuration = null)
{
    public const string HeaderName = "X-Tenant-ID";
    public const string ItemKey = "TenantId";

    private readonly TenantHeaderSource _source = TenantResolution.Read(configuration);

    public async Task InvokeAsync(HttpContext context)
    {
        var resolution = TenantResolution.Resolve(context, _source);
        var tenantId = resolution.TenantId;
        TenantIdFlow.Set(tenantId);

        if (tenantId.HasValue)
            context.Items[ItemKey] = tenantId.Value;
        if (resolution.FromHeader)
            TenantResolution.CountFromHeader(resolution.Caller);
        if (resolution.HeaderIgnored)
            OrgScopeDenialContext.MarkClientTenantHeaderIgnored(context);

        try
        {
            await next(context);
        }
        catch (AgencyNotEnteredException) when (!context.Response.HasStarted)
        {
            // PLAN-69 (D-68-2): a platform admin outside an entered agency reads nothing of any agency (AC-05a: 404).
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
        finally
        {
            TenantIdFlow.Set(null);
        }
    }

    /// <summary>The tenant this middleware resolves for <paramref name="context"/> under <paramref name="source"/>.</summary>
    internal static Guid? ResolveTenantId(HttpContext context, TenantHeaderSource source = TenantHeaderSource.ServiceAccountsOnly) =>
        TenantResolution.Resolve(context, source).TenantId;
}

public static class TenantIdMiddlewareExtensions
{
    public static IApplicationBuilder UseHrTenantId(this IApplicationBuilder app)
        => app.UseMiddleware<TenantIdMiddleware>();
}
