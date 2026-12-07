using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Http;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-65 (AC-05): the gateway forwards the tenant it resolved and drops the one a client wrote. Found by AC-05 on the prod-like
/// stack: after leaving agency A, the platform admin read an agency A employee (200) by sending <c>X-Tenant-ID</c>, because the
/// header was replaced only when the gateway had resolved a tenant of its own.
/// </summary>
public class GatewayTenantHeaderForwardingTests
{
    private static readonly Guid AgencyA = Guid.Parse("a0000001-0000-4000-8000-000000000001");
    private static readonly Guid AgencyB = Guid.Parse("b0000001-0000-4000-8000-000000000001");

    private static HttpRequestMessage ProxyRequestWithClientHeader(Guid clientTenant)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "http://hr-core-web/api/lookup/employees/x");
        request.Headers.TryAddWithoutValidation(TenantIdMiddleware.HeaderName, clientTenant.ToString("D"));
        return request;
    }

    [Fact]
    public void A_client_header_is_dropped_when_the_gateway_resolved_no_tenant()
    {
        // A platform admin outside a session: TenantIdMiddleware resolves nothing and sets no item.
        using var request = ProxyRequestWithClientHeader(AgencyA);
        var context = new DefaultHttpContext();

        GatewayAccessTokenTransformProvider.ForwardResolvedTenant(request, context);

        Assert.False(request.Headers.Contains(TenantIdMiddleware.HeaderName));
    }

    [Fact]
    public void The_resolved_tenant_replaces_the_client_header()
    {
        using var request = ProxyRequestWithClientHeader(AgencyB);
        var context = new DefaultHttpContext();
        context.Items[TenantIdMiddleware.ItemKey] = AgencyA;

        GatewayAccessTokenTransformProvider.ForwardResolvedTenant(request, context);

        Assert.Equal([AgencyA.ToString("D")], request.Headers.GetValues(TenantIdMiddleware.HeaderName));
    }

    [Fact]
    public void Without_a_client_header_the_resolved_tenant_is_written()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://hr-core-web/api/lookup/employees/x");
        var context = new DefaultHttpContext();
        context.Items[TenantIdMiddleware.ItemKey] = AgencyA;

        GatewayAccessTokenTransformProvider.ForwardResolvedTenant(request, context);

        Assert.Equal([AgencyA.ToString("D")], request.Headers.GetValues(TenantIdMiddleware.HeaderName));
    }
}
