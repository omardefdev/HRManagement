using System.Diagnostics.Metrics;
using System.Security.Claims;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-68 (§2, D-68-2, P-5): the one resolver of a request's tenant, a test per row of its table. At the gateway
/// (<see cref="TenantHeaderSource.ServiceAccountsOnly"/>) only a service account names its tenant by header; in a service
/// (<see cref="TenantHeaderSource.Services"/>) the header the gateway wrote is read as before, and it is how a platform admin's
/// session tenant reaches a service. A header that was not taken from a non-service caller is marked for the audit row.
/// </summary>
public class TenantIdMiddlewareResolutionTests
{
    private static readonly Guid TenantA = Guid.Parse("a0000001-0000-4000-8000-000000000001");
    private static readonly Guid TenantB = Guid.Parse("b0000001-0000-4000-8000-000000000001");

    private static HttpContext Request(ClaimsPrincipal user, Guid? header = null, string? rawHeader = null, Guid? session = null)
    {
        var http = new DefaultHttpContext { User = user };
        if (header is Guid h)
            http.Request.Headers[TenantIdMiddleware.HeaderName] = h.ToString("D");
        if (rawHeader is not null)
            http.Request.Headers[TenantIdMiddleware.HeaderName] = rawHeader;
        if (session is Guid s)
            http.Items[PlatformTenantSessionMiddleware.ItemKey] = new PlatformTenantSessionEntry(s, "test", DateTimeOffset.UtcNow, null);
        return http;
    }

    private static ClaimsPrincipal Human(Guid? tenantClaim)
    {
        var claims = new List<Claim> { new("preferred_username", "a-person"), new("azp", "hr-gateway-client") };
        if (tenantClaim is Guid t)
            claims.Add(new Claim(TenantContext.TenantClaimType, t.ToString("D")));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static ClaimsPrincipal PlatformAdmin() =>
        new(new ClaimsIdentity(
            [new Claim("preferred_username", "platform"), new Claim("azp", "hr-gateway-client"), new Claim(ClaimTypes.Role, HrManagementRoles.PlatformAdmin)],
            "test"));

    private static ClaimsPrincipal ServiceAccount(Guid? tenantClaim = null)
    {
        var claims = new List<Claim> { new("azp", "svc-payroll"), new("preferred_username", "service-account-svc-payroll") };
        if (tenantClaim is Guid t)
            claims.Add(new Claim(TenantContext.TenantClaimType, t.ToString("D")));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());

    private static TenantResolutionResult Gateway(HttpContext http) => TenantResolution.Resolve(http, TenantHeaderSource.ServiceAccountsOnly);

    private static TenantResolutionResult Service(HttpContext http) => TenantResolution.Resolve(http, TenantHeaderSource.Services);

    // ------------------------------------------------------------------------- PLAN-69: a platform admin outside an agency

    /// <summary>
    /// PLAN-69 (D-68-2, AC-05a): a request that ends in <see cref="HRManagement.ServiceDefaults.Tenancy.AgencyNotEnteredException"/>
    /// (a platform operator's command on a tenant table with no agency entered) is answered 404 with no body; any other exception
    /// still propagates to the host's error handling.
    /// </summary>
    [Fact]
    public async Task A_platform_operators_request_with_no_agency_entered_is_answered_404()
    {
        var middleware = new TenantIdMiddleware(_ => throw new HRManagement.ServiceDefaults.Tenancy.AgencyNotEnteredException("Employees"));
        var http = Request(PlatformAdmin());
        await middleware.InvokeAsync(http);
        Assert.Equal(StatusCodes.Status404NotFound, http.Response.StatusCode);
        Assert.Null(TenantIdFlow.Get());

        var other = new TenantIdMiddleware(_ => throw new InvalidOperationException("another fault"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => other.InvokeAsync(Request(PlatformAdmin())));
    }

    // ---------------------------------------------------------------------------------------------- the gateway

    [Fact]
    public void Gateway_a_human_with_a_claim_keeps_his_claim_whatever_header_he_sent()
    {
        var r = Gateway(Request(Human(TenantA), header: TenantB));
        Assert.Equal(TenantA, r.TenantId);
        Assert.False(r.FromHeader);
        Assert.Equal(TenantCallerKind.User, r.Caller);
        Assert.True(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_human_with_a_claim_and_the_same_header_is_not_an_ignored_header()
    {
        var r = Gateway(Request(Human(TenantA), header: TenantA));
        Assert.Equal(TenantA, r.TenantId);
        Assert.False(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_human_without_a_claim_gets_no_tenant_from_a_header()
    {
        var r = Gateway(Request(Human(null), header: TenantA));
        Assert.Null(r.TenantId);
        Assert.False(r.FromHeader);
        Assert.True(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_human_without_a_claim_and_without_a_header_has_no_tenant()
    {
        var r = Gateway(Request(Human(null)));
        Assert.Null(r.TenantId);
        Assert.False(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_an_anonymous_caller_gets_no_tenant_from_a_header()
    {
        var r = Gateway(Request(Anonymous(), header: TenantA));
        Assert.Null(r.TenantId);
        Assert.Equal(TenantCallerKind.Anonymous, r.Caller);
        Assert.True(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_header_that_is_not_a_guid_is_ignored_too()
    {
        var r = Gateway(Request(Human(null), rawHeader: "not-a-tenant"));
        Assert.Null(r.TenantId);
        Assert.True(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_platform_admin_with_a_session_gets_the_sessions_tenant()
    {
        var r = Gateway(Request(PlatformAdmin(), session: TenantA));
        Assert.Equal(TenantA, r.TenantId);
        Assert.Equal(TenantCallerKind.PlatformAdmin, r.Caller);
        Assert.False(r.FromHeader);
    }

    [Fact]
    public void Gateway_a_platform_admin_without_a_session_gets_no_tenant_from_a_header()
    {
        var r = Gateway(Request(PlatformAdmin(), header: TenantA));
        Assert.Null(r.TenantId);
        Assert.True(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_service_account_names_its_tenant_by_header()
    {
        var r = Gateway(Request(ServiceAccount(), header: TenantB));
        Assert.Equal(TenantB, r.TenantId);
        Assert.True(r.FromHeader);
        Assert.Equal(TenantCallerKind.ServiceAccount, r.Caller);
        Assert.False(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_service_account_without_a_header_has_its_claim_or_none()
    {
        Assert.Null(Gateway(Request(ServiceAccount())).TenantId);
        var withClaim = Gateway(Request(ServiceAccount(TenantA)));
        Assert.Equal(TenantA, withClaim.TenantId);
        Assert.False(withClaim.FromHeader);
    }

    [Fact]
    public void Gateway_a_user_named_like_a_service_account_is_still_a_user()
    {
        // PLAN-42: azp decides; a signed-in user carries azp=hr-gateway-client whatever his username.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("azp", "hr-gateway-client"), new Claim("preferred_username", "service-account-svc-payroll")], "test"));
        var r = Gateway(Request(user, header: TenantA));
        Assert.Null(r.TenantId);
        Assert.Equal(TenantCallerKind.User, r.Caller);
    }

    [Fact]
    public void Gateway_a_cookie_session_named_like_a_service_account_without_azp_is_still_a_user()
    {
        // PLAN-68 review: the OIDC cookie keeps no azp, so a name would decide in ServiceCallerPrincipal.IsServiceAccount; here it never does.
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("preferred_username", "service-account-svc-payroll")], "Cookies"));
        var r = Gateway(Request(user, header: TenantA));
        Assert.Null(r.TenantId);
        Assert.False(r.FromHeader);
        Assert.Equal(TenantCallerKind.User, r.Caller);
        Assert.True(r.HeaderIgnored);
    }

    [Fact]
    public void Gateway_a_token_of_an_unknown_client_is_not_a_service_account()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("azp", "svc-unknown"), new Claim("preferred_username", "service-account-svc-unknown")], "test"));
        var r = Gateway(Request(user, header: TenantA));
        Assert.Null(r.TenantId);
        Assert.Equal(TenantCallerKind.User, r.Caller);
    }

    // ---------------------------------------------------------------------------------------------- a service

    [Fact]
    public void Service_a_caller_with_a_claim_keeps_his_claim()
    {
        var r = Service(Request(Human(TenantA), header: TenantA));
        Assert.Equal(TenantA, r.TenantId);
        Assert.False(r.FromHeader);
    }

    [Fact]
    public void Service_a_platform_admin_gets_the_tenant_the_gateway_forwarded()
    {
        var r = Service(Request(PlatformAdmin(), header: TenantB));
        Assert.Equal(TenantB, r.TenantId);
        Assert.True(r.FromHeader);
        Assert.Equal(TenantCallerKind.PlatformAdmin, r.Caller);
    }

    [Fact]
    public void Service_a_platform_admin_without_a_forwarded_tenant_has_none()
    {
        Assert.Null(Service(Request(PlatformAdmin())).TenantId);
    }

    [Fact]
    public void Service_a_service_account_names_its_tenant_by_header()
    {
        var r = Service(Request(ServiceAccount(), header: TenantA));
        Assert.Equal(TenantA, r.TenantId);
        Assert.True(r.FromHeader);
    }

    [Fact]
    public void Service_a_caller_without_a_claim_reads_the_header_as_before()
    {
        var r = Service(Request(Human(null), header: TenantA));
        Assert.Equal(TenantA, r.TenantId);
        Assert.True(r.FromHeader);
    }

    // ---------------------------------------------------------------------------------------------- the setting

    [Theory]
    [InlineData(null, TenantHeaderSource.ServiceAccountsOnly)]
    [InlineData("", TenantHeaderSource.ServiceAccountsOnly)]
    [InlineData("ServiceAccountsOnly", TenantHeaderSource.ServiceAccountsOnly)]
    [InlineData("Services", TenantHeaderSource.Services)]
    [InlineData("services", TenantHeaderSource.Services)]
    public void The_setting_reads_its_two_values_and_a_missing_one_is_the_closed_one(string? value, TenantHeaderSource expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [TenantResolution.AcceptHeaderFromKey] = value })
            .Build();
        Assert.Equal(expected, TenantResolution.Read(configuration));
    }

    [Fact]
    public void A_value_that_is_neither_stops_the_host_naming_the_key()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [TenantResolution.AcceptHeaderFromKey] = "Everyone" })
            .Build();
        var error = Assert.Throws<InvalidOperationException>(() => new TenantIdMiddleware(_ => Task.CompletedTask, configuration));
        Assert.Contains(TenantResolution.AcceptHeaderFromKey, error.Message, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------------------------------------- the middleware

    [Fact]
    public async Task The_middleware_counts_a_tenant_from_the_header_by_caller_and_marks_an_ignored_one()
    {
        var counted = new List<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == TenantResolution.MeterName && instrument.Name == TenantResolution.CounterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            foreach (var tag in tags)
                if (tag.Key == "caller")
                    lock (counted)
                        counted.Add($"{tag.Value}:{value}");
        });
        listener.Start();

        var gateway = new TenantIdMiddleware(_ => Task.CompletedTask);
        var service = new TenantIdMiddleware(_ => Task.CompletedTask, new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [TenantResolution.AcceptHeaderFromKey] = "Services" })
            .Build());

        var fromServiceAccount = Request(ServiceAccount(), header: TenantA);
        await gateway.InvokeAsync(fromServiceAccount);
        var ignored = Request(Human(null), header: TenantA);
        await gateway.InvokeAsync(ignored);
        await service.InvokeAsync(Request(PlatformAdmin(), header: TenantB));

        listener.RecordObservableInstruments();
        lock (counted)
        {
            Assert.Contains($"{TenantCallerKind.ServiceAccount}:1", counted);
            Assert.Contains($"{TenantCallerKind.PlatformAdmin}:1", counted);
            Assert.DoesNotContain(counted, c => c.StartsWith(TenantCallerKind.User, StringComparison.Ordinal));
        }

        Assert.Equal(TenantA, fromServiceAccount.Items[TenantIdMiddleware.ItemKey]);
        Assert.False(OrgScopeDenialContext.IsClientTenantHeaderIgnored(fromServiceAccount));
        Assert.False(ignored.Items.ContainsKey(TenantIdMiddleware.ItemKey));
        Assert.True(OrgScopeDenialContext.IsClientTenantHeaderIgnored(ignored));
        Assert.Equal(TenantResolution.ClientHeaderIgnoredReason, OrgScopeDenialContext.AuditReason(ignored));
    }

    [Fact]
    public void An_org_scope_denial_keeps_its_own_reason_over_an_ignored_header()
    {
        var http = Request(Human(TenantA), header: TenantB);
        OrgScopeDenialContext.MarkClientTenantHeaderIgnored(http);
        OrgScopeDenialContext.Record(http, http.User, "org-scope-denied", "Employee", Guid.NewGuid().ToString("D"));
        Assert.Equal("org-scope-denied", OrgScopeDenialContext.AuditReason(http));
        Assert.Null(OrgScopeDenialContext.AuditReason(new DefaultHttpContext()));
    }

    // ---------------------------------------------------------------------------------------------- TenantContext

    [Fact]
    public void TenantContext_reads_what_the_middleware_resolved_never_the_header()
    {
        var http = Request(PlatformAdmin(), header: TenantB);
        var accessor = new HttpContextAccessor { HttpContext = http };
        var context = new TenantContext(accessor);

        TenantIdFlow.Set(null);
        Assert.Null(context.TenantId);

        TenantIdFlow.Set(TenantA);
        try
        {
            Assert.Equal(TenantA, context.TenantId);
        }
        finally
        {
            TenantIdFlow.Set(null);
        }
    }
}
