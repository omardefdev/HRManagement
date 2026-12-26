using HRManagement.Gateway.Services;
using HRManagement.ServiceDefaults;
using Microsoft.Extensions.Configuration;

namespace HRManagement.UnitTests;

public class GatewayRoutingConfigurationTests
{
    private static IConfiguration LoadGatewayConfiguration()
    {
        var gatewayDir = ResolveGatewayDirectory();
        return new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(gatewayDir, "appsettings.json"), optional: false)
            .Build();
    }

    private static string ResolveGatewayDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Gateway", "HRManagement.Gateway");
            if (System.IO.File.Exists(Path.Combine(candidate, "appsettings.json")))
                return candidate;

            var sibling = Path.Combine(dir.FullName, "Gateway", "HRManagement.Gateway");
            if (System.IO.File.Exists(Path.Combine(sibling, "appsettings.json")))
                return sibling;

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate HRManagement.Gateway/appsettings.json");
    }

    [Fact]
    public void All_routes_reference_existing_clusters()
    {
        var config = LoadGatewayConfiguration();
        var routes = config.GetSection("ReverseProxy:Routes").GetChildren();
        var clusterIds = config.GetSection("ReverseProxy:Clusters")
            .GetChildren()
            .Select(c => c.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var route in routes)
        {
            var clusterId = route["ClusterId"];
            Assert.False(string.IsNullOrWhiteSpace(clusterId), $"Route {route.Key} missing ClusterId");
            Assert.True(clusterIds.Contains(clusterId!), $"Route {route.Key} references unknown cluster {clusterId}");
        }
    }

    [Fact]
    public void Upstream_health_routes_are_not_anonymous()
    {
        // SEC-001 (PLAN-35): an "Anonymous" YARP policy adds AllowAnonymous metadata, and GatewayPathAuthorizationMiddleware
        // then skips its GatewayDashboard check, so /health/upstreams/* answered 200 to anyone (snapshot 544ba7a). Only two routes
        // may be anonymous: the public careers site (HCM-030, citizens apply with no account) and — PLAN-80 (P-9, D-TBH-10) — the
        // public verification of a training certificate by its code (a stranger checks a certificate with no account).
        var config = LoadGatewayConfiguration();
        var routes = config.GetSection("ReverseProxy:Routes").GetChildren().ToList();

        var health = routes.Where(r => (r["Match:Path"] ?? "").StartsWith("/health/upstreams/", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(health);
        foreach (var route in health)
            Assert.True(string.IsNullOrEmpty(route["AuthorizationPolicy"]), $"Route {route.Key} sets AuthorizationPolicy '{route["AuthorizationPolicy"]}'");

        var anonymous = routes
            .Where(r => string.Equals(r["AuthorizationPolicy"], "Anonymous", StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Key)
            .ToList();
        Assert.Equal(["careers-public", "training-certificate-verify"], anonymous);
    }

    [Fact]
    public void Module_catalog_slugs_match_api_route_prefixes()
    {
        var config = LoadGatewayConfiguration();
        var catalog = new GatewayModuleCatalog(config);
        var routes = config.GetSection("ReverseProxy:Routes").GetChildren();

        foreach (var module in catalog.Modules)
        {
            var apiRouteKey = $"{module.Slug}-route".Replace("records-archive", "records-archive")
                .Replace("admin-logistics", "admin-logistics")
                .Replace("auth-directory", "auth-directory");

            // Standard naming: hr-core-route, payroll-route, etc.
            var expectedKey = module.Slug switch
            {
                "records-archive" => "records-archive-route",
                "admin-logistics" => "admin-logistics-route",
                "auth-directory" => "auth-directory-route",
                "it-infra" => "it-infra-route",
                "dev-analytics" => "dev-analytics-route",
                "file-storage" => "files-route",
                _ => $"{module.Slug}-route"
            };

            var route = routes.FirstOrDefault(r =>
                string.Equals(r.Key, expectedKey, StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(route);

            var path = route!["Match:Path"];
            var expectedApiPrefix = module.Slug switch
            {
                "file-storage" => "/api/files",
                _ => $"/api/{module.Slug}"
            };
            Assert.Contains(expectedApiPrefix, path ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Ui_routes_have_path_remove_prefix_transform_or_use_catch_all()
    {
        var config = LoadGatewayConfiguration();
        var uiRoutes = config.GetSection("ReverseProxy:Routes")
            .GetChildren()
            .Where(r => r.Key.StartsWith("ui-", StringComparison.OrdinalIgnoreCase));

        foreach (var route in uiRoutes)
        {
            var path = route["Match:Path"] ?? string.Empty;
            Assert.Contains("{**catch-all}", path, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Gateway_module_catalog_has_fourteen_modules()
    {
        var config = LoadGatewayConfiguration();
        var catalog = new GatewayModuleCatalog(config);
        Assert.Equal(14, catalog.Modules.Count);
    }

    /// <summary>
    /// PLAN-80 (P-9): the public verification is one exact address — <c>/verify/training/{code}</c>, GET only, no catch-all — to HR.Training,
    /// anonymous, under its own rate limit per client address.
    /// </summary>
    [Fact]
    public void The_public_verification_route_is_anonymous_exact_get_only_and_limited()
    {
        var config = LoadGatewayConfiguration();
        var route = config.GetSection($"ReverseProxy:Routes:{GatewayUpstreamCookieForwarding.PublicVerifyRouteId}");
        Assert.True(route.Exists());
        Assert.Equal("Anonymous", route["AuthorizationPolicy"]);
        Assert.Equal("hr-training-cluster", route["ClusterId"]);
        Assert.Equal("/verify/training/{code}", route["Match:Path"]);
        Assert.Equal(["GET"], route.GetSection("Match:Methods").GetChildren().Select(m => m.Value));
        Assert.Equal(HRManagement.Gateway.Services.GatewayRateLimiting.PublicVerifyPolicyName, route["RateLimiterPolicy"]);
        Assert.False(route.GetSection("Transforms").Exists());
        var verifyRoutes = config.GetSection("ReverseProxy:Routes").GetChildren()
            .Where(r => (r["Match:Path"] ?? "").StartsWith("/verify", StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Key)
            .ToList();
        Assert.Equal([GatewayUpstreamCookieForwarding.PublicVerifyRouteId], verifyRoutes);
        Assert.DoesNotContain("catch-all", route["Match:Path"] ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void Careers_public_route_allows_anonymous_access()
    {
        var config = LoadGatewayConfiguration();
        var route = config.GetSection("ReverseProxy:Routes:careers-public");
        Assert.True(route.Exists());
        Assert.Equal("Anonymous", route["AuthorizationPolicy"]);
        Assert.Equal("hr-core-cluster", route["ClusterId"]);
        Assert.Contains("/careers/", route["Match:Path"] ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Careers_public_route_is_the_only_route_that_forwards_the_careers_session_cookie()
    {
        // HCM-030 (PLAN-30 H5): the gateway allow-list keys on this route id / path; it must stay in step with appsettings.
        var config = LoadGatewayConfiguration();
        var route = config.GetSection($"ReverseProxy:Routes:{GatewayUpstreamCookieForwarding.CareersRouteId}");
        Assert.True(route.Exists());
        Assert.Equal("/careers/{**catch-all}", route["Match:Path"]);
        Assert.False(route.GetSection("Transforms").Exists());

        var careersRoutes = config.GetSection("ReverseProxy:Routes").GetChildren()
            .Where(r => GatewayUpstreamCookieForwarding.IsCareersRoute(r.Key, r["Match:Path"]))
            .Select(r => r.Key)
            .ToList();
        Assert.Equal([GatewayUpstreamCookieForwarding.CareersRouteId], careersRoutes);
    }
}
