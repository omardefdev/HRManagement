using System.Security.Claims;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-65 (AC-03): a module's org-scope denial reaches the gateway's audit row. Found on the prod-like stack: the gateway audited
/// br1-mgr's refused lookup of a BR2 employee (403) with no reason, resource type or id, because the module kept them in its own
/// process's <c>HttpContext.Items</c>. The module now states them in response headers; the gateway takes them into its items and strips
/// them from what the client receives.
/// </summary>
public class OrgScopeDenialHeadersTests
{
    private static readonly Guid Tenant = Guid.Parse("a0000001-0000-4000-8000-000000000001");
    private static readonly Guid Scope = Guid.Parse("a0000001-0000-4000-8000-000000000102");

    private static ClaimsPrincipal BranchManager() => new(new ClaimsIdentity(
    [
        new Claim(TenantContext.TenantClaimType, Tenant.ToString("D")),
        new Claim(HrOrgScopeVisibility.ScopeOrgUnitClaimType, Scope.ToString("D"))
    ], "test"));

    [Fact]
    public void The_module_states_the_denial_in_its_response_headers()
    {
        var module = new DefaultHttpContext { User = BranchManager() };
        var employee = Guid.NewGuid().ToString("D");

        OrgScopeDenialContext.Record(module, module.User, reason: "org-scope-denied", resourceType: "Employee", resourceId: employee);

        Assert.Equal("org-scope-denied", module.Response.Headers[OrgScopeDenialContext.ReasonHeader].ToString());
        Assert.Equal("Employee", module.Response.Headers[OrgScopeDenialContext.ResourceTypeHeader].ToString());
        Assert.Equal(employee, module.Response.Headers[OrgScopeDenialContext.ResourceIdHeader].ToString());
    }

    [Fact]
    public void The_gateway_takes_the_denial_for_its_audit_and_strips_the_headers()
    {
        var employee = Guid.NewGuid().ToString("D");
        var gateway = new DefaultHttpContext { User = BranchManager() };
        // What YARP copied from the module's 403 response.
        gateway.Response.Headers[OrgScopeDenialContext.ReasonHeader] = "org-scope-denied";
        gateway.Response.Headers[OrgScopeDenialContext.ResourceTypeHeader] = "Employee";
        gateway.Response.Headers[OrgScopeDenialContext.ResourceIdHeader] = employee;

        OrgScopeDenialContext.TakeFromProxiedResponse(gateway);

        var denial = OrgScopeDenialContext.Get(gateway);
        Assert.NotNull(denial);
        Assert.Equal("org-scope-denied", denial.Reason);
        Assert.Equal("Employee", denial.ResourceType);
        Assert.Equal(employee, denial.ResourceId);
        Assert.Equal(Tenant, denial.TenantId);
        Assert.Equal(Scope, denial.ScopeOrgUnitId);
        Assert.False(gateway.Response.Headers.ContainsKey(OrgScopeDenialContext.ReasonHeader));
        Assert.False(gateway.Response.Headers.ContainsKey(OrgScopeDenialContext.ResourceTypeHeader));
        Assert.False(gateway.Response.Headers.ContainsKey(OrgScopeDenialContext.ResourceIdHeader));
    }

    [Fact]
    public void A_response_without_a_denial_leaves_the_gateway_items_empty()
    {
        var gateway = new DefaultHttpContext { User = BranchManager() };

        OrgScopeDenialContext.TakeFromProxiedResponse(gateway);

        Assert.Null(OrgScopeDenialContext.Get(gateway));
    }
}
