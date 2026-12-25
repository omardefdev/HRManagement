using System.Security.Claims;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace HRManagement.UnitTests;

public class GatewayUpstreamCookieForwardingTests
{
    private const string BrowserCookies =
        ".AspNetCore.Cookies=abc; .AspNetCore.Antiforgery.xyz=token1; careers_session=CfDJ8-session; KEYCLOAK_SESSION=xyz";

    // FIX-CAREERS-REF: a candidate's browser right after an apply — HR.Core's flash cookie (the reference number) beside the rest.
    private const string BrowserCookiesWithFlash =
        ".AspNetCore.Cookies=abc; .AspNetCore.Antiforgery.xyz=token1; .AspNetCore.Mvc.CookieTempDataProvider=CfDJ8-flash; "
        + "careers_session=CfDJ8-session; KEYCLOAK_SESSION=xyz";

    [Fact]
    public void The_flash_message_cookie_passes_under_its_exact_name_only()
    {
        var result = GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader(
            ".AspNetCore.Cookies=abc; .AspNetCore.Mvc.CookieTempDataProvider=flash; .AspNetCore.Mvc.CookieTempData=no; x.AspNetCore.Mvc.CookieTempDataProvider=no");

        Assert.Equal(".AspNetCore.Mvc.CookieTempDataProvider=flash", result);
    }

    [Fact]
    public void BuildAntiforgeryCookieHeader_returns_null_for_empty_input()
    {
        Assert.Null(GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader(null));
        Assert.Null(GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader(""));
        Assert.Null(GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader("   "));
    }

    [Fact]
    public void BuildAntiforgeryCookieHeader_keeps_only_antiforgery_cookies()
    {
        var input =
            ".AspNetCore.Cookies=abc; .AspNetCore.Antiforgery.xyz=token1; KEYCLOAK_SESSION=xyz; .AspNetCore.Antiforgery.abc=token2";

        var result = GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader(input);

        Assert.Equal(".AspNetCore.Antiforgery.xyz=token1; .AspNetCore.Antiforgery.abc=token2", result);
    }

    [Fact]
    public void BuildAntiforgeryCookieHeader_returns_null_when_no_antiforgery_cookies()
    {
        var input = ".AspNetCore.Cookies=abc; KEYCLOAK_SESSION=xyz";

        Assert.Null(GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader(input));
    }

    // HCM-030 (PLAN-30 H5): careers_session is forwarded on the careers route only.

    [Fact]
    public void BuildAntiforgeryCookieHeader_never_forwards_the_careers_session_cookie()
    {
        Assert.Equal(
            ".AspNetCore.Antiforgery.xyz=token1",
            GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader(BrowserCookies));
        Assert.Null(GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader("careers_session=abc"));
    }

    [Fact]
    public void BuildUpstreamCookieHeader_on_the_careers_route_keeps_antiforgery_and_the_careers_session()
    {
        var result = GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader(BrowserCookies, forwardCareersSession: true);

        Assert.Equal(".AspNetCore.Antiforgery.xyz=token1; careers_session=CfDJ8-session", result);
        Assert.Equal(
            "careers_session=abc",
            GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader("careers_session=abc", forwardCareersSession: true));
    }

    [Fact]
    public void BuildUpstreamCookieHeader_off_the_careers_route_is_the_antiforgery_filter()
    {
        Assert.Equal(
            GatewayUpstreamCookieForwarding.BuildAntiforgeryCookieHeader(BrowserCookies),
            GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader(BrowserCookies, forwardCareersSession: false));
        Assert.Null(GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader("careers_session=abc", forwardCareersSession: false));
        Assert.Null(GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader(null, forwardCareersSession: true));
        Assert.Null(GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader("  ", forwardCareersSession: true));
    }

    [Fact]
    public void BuildUpstreamCookieHeader_on_the_careers_route_still_drops_every_other_cookie_name()
    {
        // FIX-CAREERS-REF: the flash cookie's exact name left this list (it now crosses, see the next test); its near-names stay.
        var input =
            "careers_session2=a; xcareers_session=b; Careers_Session=c; careers_session_old=d; x.AspNetCore.Mvc.CookieTempDataProvider=e; "
            + ".AspNetCore.Mvc.CookieTempData=e2; .AspNetCore.Mvc.CookieTempDataProviderC1=e3; .aspnetcore.mvc.cookietempdataprovider=e4; "
            + ".AspNetCore.Cookies=f; .AspNetCore.Session=g; KEYCLOAK_SESSION=h; careers=i";

        Assert.Null(GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader(input, forwardCareersSession: true));
    }

    [Fact]
    public void BuildUpstreamCookieHeader_on_the_careers_route_keeps_the_flash_message_cookie_under_its_exact_name_only()
    {
        // FIX-CAREERS-REF: HR.Core's flash cookie (scoped to /careers, no identity) carries the reference number to the
        // confirmation page and the portal's refusals to the page they land on.
        Assert.Equal(
            ".AspNetCore.Antiforgery.xyz=token1; .AspNetCore.Mvc.CookieTempDataProvider=CfDJ8-flash; careers_session=CfDJ8-session",
            GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader(BrowserCookiesWithFlash, forwardCareersSession: true));
        Assert.Equal(
            ".AspNetCore.Mvc.CookieTempDataProvider=flash",
            GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader(
                ".AspNetCore.Cookies=abc; .AspNetCore.Mvc.CookieTempDataProvider=flash; .AspNetCore.Mvc.CookieTempData=no; "
                + "x.AspNetCore.Mvc.CookieTempDataProvider=no; KEYCLOAK_SESSION=no",
                forwardCareersSession: true));
    }

    [Fact]
    public void BuildUpstreamCookieHeader_off_the_careers_route_forwards_what_it_did_before_the_fix()
    {
        // FIX-CAREERS-REF (F-6): the staff routes keep antiforgery and the flash cookie, and never the candidate portal session.
        Assert.Equal(
            ".AspNetCore.Antiforgery.xyz=token1; .AspNetCore.Mvc.CookieTempDataProvider=CfDJ8-flash",
            GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader(BrowserCookiesWithFlash, forwardCareersSession: false));
    }

    [Theory]
    [InlineData("careers-public", "/careers/{**catch-all}", true)]
    [InlineData("careers-public", null, true)]
    [InlineData("other-id", "/careers/{**catch-all}", true)]
    [InlineData(null, "/careers", true)]
    [InlineData(null, "/Careers/my/{**catch-all}", true)]
    [InlineData("hr-core-ui", "/ui/hr-core/{**catch-all}", false)]
    [InlineData("hr-core-api", "/api/hr-core/{**catch-all}", false)]
    [InlineData("careers-public-x", "/careersx/{**catch-all}", false)]
    [InlineData("Careers-Public", "/ui/careers/{**catch-all}", false)]
    [InlineData(null, null, false)]
    public void IsCareersRoute_matches_the_route_id_or_the_careers_path_segment(string? routeId, string? pathPattern, bool expected)
    {
        Assert.Equal(expected, GatewayUpstreamCookieForwarding.IsCareersRoute(routeId, pathPattern));
    }

    [Fact]
    public async Task Transform_forwards_careers_session_upstream_on_the_careers_route()
    {
        var upstreamCookie = await RunRequestTransformAsync("careers-public", "/careers/{**catch-all}", "/careers/my", BrowserCookies);

        Assert.Equal(".AspNetCore.Antiforgery.xyz=token1; careers_session=CfDJ8-session", upstreamCookie);
    }

    [Theory]
    [InlineData("hr-core-ui", "/ui/hr-core/{**catch-all}", "/ui/hr-core/Employees")]
    [InlineData("hr-core-api", "/api/hr-core/{**catch-all}", "/api/hr-core/employees")]
    [InlineData("ess-ui", "/ui/ess/{**catch-all}", "/ui/ess/")]
    public async Task Transform_drops_careers_session_on_every_other_route_and_keeps_antiforgery(
        string routeId,
        string pathPattern,
        string requestPath)
    {
        var upstreamCookie = await RunRequestTransformAsync(routeId, pathPattern, requestPath, BrowserCookies);

        Assert.Equal(".AspNetCore.Antiforgery.xyz=token1", upstreamCookie);
    }

    [Fact]
    public async Task Transform_sends_no_cookie_header_when_nothing_is_forwardable()
    {
        Assert.Null(await RunRequestTransformAsync(
            "careers-public", "/careers/{**catch-all}", "/careers/", ".AspNetCore.Cookies=abc; careers_session2=x"));
        Assert.Null(await RunRequestTransformAsync(
            "hr-core-ui", "/ui/hr-core/{**catch-all}", "/ui/hr-core/", "careers_session=abc"));
    }

    [Fact]
    public async Task Transform_never_forwards_staff_credentials_on_the_careers_route()
    {
        // HCM-030 (H5): a signed-in staff browser (gateway token) or a client Bearer header must not authenticate the
        // anonymous portal upstream, or HR.Core's tenant_id claim would win over the portal session tenant.
        var signedIn = await RunTransformAsync(
            "careers-public", "/careers/{**catch-all}", "/careers/my/login", BrowserCookies, accessToken: "staff-token");
        var clientBearer = await RunTransformAsync(
            "careers-public", "/careers/{**catch-all}", "/careers/my", BrowserCookies, incomingAuthorization: "Bearer client-token");

        Assert.Null(signedIn.Authorization);
        Assert.Null(clientBearer.Authorization);
        Assert.Equal(".AspNetCore.Antiforgery.xyz=token1; careers_session=CfDJ8-session", signedIn.Cookie);
    }

    [Theory]
    [InlineData("/careers/submitted")]
    [InlineData("/careers/")]
    [InlineData("/careers/a0000001-0000-4000-8000-000000000513")]
    public async Task Transform_carries_the_flash_message_cookie_to_hr_core_on_the_careers_route_without_staff_credentials(string requestPath)
    {
        // FIX-CAREERS-REF: the request for the confirmation page (or the page a refusal lands on) reaches HR.Core with its flash
        // cookie, even from a signed-in staff browser or with a client Bearer header, and with no Authorization header.
        var signedIn = await RunTransformAsync(
            "careers-public", "/careers/{**catch-all}", requestPath, BrowserCookiesWithFlash, accessToken: "staff-token");
        var clientBearer = await RunTransformAsync(
            "careers-public", "/careers/{**catch-all}", requestPath, BrowserCookiesWithFlash, incomingAuthorization: "Bearer client-token");

        const string expected =
            ".AspNetCore.Antiforgery.xyz=token1; .AspNetCore.Mvc.CookieTempDataProvider=CfDJ8-flash; careers_session=CfDJ8-session";
        Assert.Equal(expected, signedIn.Cookie);
        Assert.Equal(expected, clientBearer.Cookie);
        Assert.Null(signedIn.Authorization);
        Assert.Null(clientBearer.Authorization);
    }

    [Theory]
    [InlineData("hr-core-ui", "/ui/hr-core/{**catch-all}", "/ui/hr-core/Employees")]
    [InlineData("hr-core-api", "/api/hr-core/{**catch-all}", "/api/hr-core/employees")]
    [InlineData("ess-ui", "/ui/ess/{**catch-all}", "/ui/ess/")]
    public async Task Transform_on_the_staff_routes_forwards_exactly_what_it_did_before_the_fix(
        string routeId,
        string pathPattern,
        string requestPath)
    {
        // FIX-CAREERS-REF (F-6): antiforgery and the flash cookie, never careers_session, and the staff token as before.
        var signedIn = await RunTransformAsync(routeId, pathPattern, requestPath, BrowserCookiesWithFlash, accessToken: "staff-token");

        Assert.Equal(".AspNetCore.Antiforgery.xyz=token1; .AspNetCore.Mvc.CookieTempDataProvider=CfDJ8-flash", signedIn.Cookie);
        Assert.Equal("Bearer staff-token", signedIn.Authorization);
    }

    [Theory]
    [InlineData("hr-core-ui", "/ui/hr-core/{**catch-all}", "/ui/hr-core/Employees")]
    [InlineData("hr-core-api", "/api/hr-core/{**catch-all}", "/api/hr-core/employees")]
    public async Task Transform_still_forwards_the_access_token_on_every_other_route(
        string routeId,
        string pathPattern,
        string requestPath)
    {
        var signedIn = await RunTransformAsync(routeId, pathPattern, requestPath, BrowserCookies, accessToken: "staff-token");
        var clientBearer = await RunTransformAsync(
            routeId, pathPattern, requestPath, BrowserCookies, incomingAuthorization: "Bearer client-token");

        Assert.Equal("Bearer staff-token", signedIn.Authorization);
        Assert.Equal("Bearer client-token", clientBearer.Authorization);
    }

    /// <summary>
    /// PLAN-80 (P-9): on the public verification route nothing of the visitor goes upstream — no Authorization (a signed-in visitor's token
    /// or a client's Bearer), no cookie at all (not even antiforgery, the flash cookie or the careers session), and no agency header (the
    /// one the gateway resolved for a signed-in visitor would make HR.Training read in his agency).
    /// </summary>
    [Theory]
    [InlineData("training-certificate-verify", "/verify/training/{code}")]
    [InlineData(null, "/verify/training/{code}")]
    public async Task Transform_sends_no_credential_cookie_or_agency_upstream_on_the_public_verification_route(string? routeId, string pathPattern)
    {
        var id = routeId ?? "some-verify-route";
        var signedIn = await RunTransformAsync(id, pathPattern, "/verify/training/ABCD-EFGH-JKMN-PQRS", BrowserCookiesWithFlash,
            accessToken: "staff-token", resolvedTenant: Guid.NewGuid());
        var clientBearer = await RunTransformAsync(id, pathPattern, "/verify/training/ABCD-EFGH-JKMN-PQRS", BrowserCookiesWithFlash,
            incomingAuthorization: "Bearer client-token", resolvedTenant: Guid.NewGuid());

        Assert.Equal((null, null, null), (signedIn.Cookie, signedIn.Authorization, signedIn.Tenant));
        Assert.Equal((null, null, null), (clientBearer.Cookie, clientBearer.Authorization, clientBearer.Tenant));
        Assert.True(GatewayUpstreamCookieForwarding.IsPublicVerifyRoute(id, pathPattern));
        Assert.False(GatewayUpstreamCookieForwarding.IsCareersRoute(id, pathPattern));
    }

    [Fact]
    public async Task Transform_on_a_staff_route_still_forwards_the_resolved_agency()
    {
        var tenant = Guid.NewGuid();
        var staff = await RunTransformAsync("hr-training-ui", "/ui/hr-training/{**catch-all}", "/ui/hr-training/TrainingCertificates",
            BrowserCookies, accessToken: "staff-token", resolvedTenant: tenant);
        Assert.Equal(tenant.ToString("D"), staff.Tenant);
        Assert.False(GatewayUpstreamCookieForwarding.IsPublicVerifyRoute("hr-training-ui", "/ui/hr-training/{**catch-all}"));
        Assert.False(GatewayUpstreamCookieForwarding.IsPublicVerifyRoute("x", "/verifyx/training/{code}"));
    }

    /// <summary>Builds the provider's transforms for a route and runs them on one request; returns the upstream Cookie header.</summary>
    private static async Task<string?> RunRequestTransformAsync(
        string routeId,
        string pathPattern,
        string requestPath,
        string cookieHeader) =>
        (await RunTransformAsync(routeId, pathPattern, requestPath, cookieHeader)).Cookie;

    /// <summary>
    /// Builds the provider's transforms for a route and runs them on one request; returns the upstream Cookie and
    /// Authorization headers. <paramref name="accessToken"/> simulates a signed-in gateway user (saved OIDC token).
    /// </summary>
    private static async Task<(string? Cookie, string? Authorization, string? Tenant)> RunTransformAsync(
        string routeId,
        string pathPattern,
        string requestPath,
        string cookieHeader,
        string? accessToken = null,
        string? incomingAuthorization = null,
        Guid? resolvedTenant = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IAuthenticationService>(new TokenAuthenticationService(accessToken))
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton(new GatewayProofKeys(Microsoft.Extensions.Options.Options.Create(new GatewayCallerProofOptions())))
            .AddSingleton(Moq.Mock.Of<Microsoft.Extensions.Hosting.IHostEnvironment>(e => e.EnvironmentName == "Development"))
            .BuildServiceProvider();

        var builderContext = new TransformBuilderContext
        {
            Services = services,
            Route = new RouteConfig { RouteId = routeId, ClusterId = "hr-core-cluster", Match = new RouteMatch { Path = pathPattern } },
        };
        new GatewayAccessTokenTransformProvider().Apply(builderContext);

        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Request.Path = requestPath;
        httpContext.Request.Headers.Cookie = cookieHeader;
        if (incomingAuthorization is not null)
            httpContext.Request.Headers.Authorization = incomingAuthorization;
        if (resolvedTenant is Guid tenant)
            httpContext.Items[TenantIdMiddleware.ItemKey] = tenant;

        using var proxyRequest = new HttpRequestMessage(HttpMethod.Get, "http://upstream" + requestPath);
        // As YARP copies request headers before transforms run, the browser Cookie (and Authorization) headers start on
        // the proxy request.
        proxyRequest.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        if (incomingAuthorization is not null)
            proxyRequest.Headers.TryAddWithoutValidation("Authorization", incomingAuthorization);
        // A client's own agency header, as YARP copies it; the transform drops it (PLAN-65) and writes back the resolved one, if any.
        proxyRequest.Headers.TryAddWithoutValidation(TenantIdMiddleware.HeaderName, Guid.NewGuid().ToString("D"));
        var transformContext = new RequestTransformContext
        {
            HttpContext = httpContext,
            ProxyRequest = proxyRequest,
            Path = httpContext.Request.Path,
            DestinationPrefix = "http://upstream",
        };

        foreach (var transform in builderContext.RequestTransforms)
            await transform.ApplyAsync(transformContext);

        return (
            proxyRequest.Headers.TryGetValues("Cookie", out var values) ? string.Join("; ", values) : null,
            proxyRequest.Headers.Authorization?.ToString(),
            proxyRequest.Headers.TryGetValues(TenantIdMiddleware.HeaderName, out var tenants) ? string.Join(",", tenants) : null);
    }

    /// <summary>No gateway session, or (with a token) a signed-in gateway user whose OIDC tokens were saved.</summary>
    private sealed class TokenAuthenticationService(string? accessToken) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            if (accessToken is null)
                return Task.FromResult(AuthenticateResult.NoResult());
            var properties = new AuthenticationProperties();
            properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = accessToken }]);
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", Guid.NewGuid().ToString("D"))], "Cookies"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, properties, "Cookies")));
        }

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }
}
