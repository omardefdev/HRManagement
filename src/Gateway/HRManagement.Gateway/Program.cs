using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.NationalScope;
using HRManagement.ServiceDefaults.LegalControl;
using HRManagement.ServiceDefaults.ModuleCatalog;
using HRManagement.ServiceDefaults.NoFork;
using HRManagement.ServiceDefaults.ProgramGovernance;
using HRManagement.ServiceDefaults.Ownership;
using HRManagement.ServiceDefaults.ValueKpi;
using HRManagement.ServiceDefaults.MigInventory;
using HRManagement.ServiceDefaults.MigCanonical;
using HRManagement.ServiceDefaults.MigFactory;
using HRManagement.ServiceDefaults.MigMatch;
using HRManagement.ServiceDefaults.MigEvidence;
using HRManagement.ServiceDefaults.MigCutover;
using HRManagement.ServiceDefaults.MigOnboarding;
using HRManagement.ServiceDefaults.ExtFederation;
using HRManagement.ServiceDefaults.ExtCivil;
using HRManagement.ServiceDefaults.ExtTreasury;
using HRManagement.ServiceDefaults.ExtPki;
using HRManagement.ServiceDefaults.ExtApi;
using HRManagement.ServiceDefaults.ExtSandbox;
using HRManagement.ServiceDefaults.ExtSector;
using HRManagement.ServiceDefaults.ProdPolicy;
using HRManagement.ServiceDefaults.ProdAgency;
using HRManagement.ServiceDefaults.ProdEss;
using HRManagement.ServiceDefaults.ProdBranch;
using HRManagement.ServiceDefaults.ProdWorkbox;
using HRManagement.ServiceDefaults.ProdSemantic;
using HRManagement.ServiceDefaults.ProdExtensibility;
using HRManagement.ServiceDefaults.SovBaseline;
using HRManagement.ServiceDefaults.SovData;
using HRManagement.ServiceDefaults.SovKeys;
using HRManagement.ServiceDefaults.SovZt;
using HRManagement.ServiceDefaults.SovThreat;
using HRManagement.ServiceDefaults.SovPentest;
using HRManagement.ServiceDefaults.SovVendor;
using HRManagement.ServiceDefaults.ArcCriticality;
using HRManagement.ServiceDefaults.ArcReference;
using HRManagement.ServiceDefaults.Connectors;
using HRManagement.Web.Shared;
using HRManagement.Gateway.Services;
using HRManagement.Gateway.Middleware;
using HRManagement.Gateway.Data;
using HRManagement.ServiceDefaults.Evidence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
if (string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase))
{
    builder.Configuration.AddJsonFile("appsettings.Docker.json", optional: false, reloadOnChange: false);
}
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.Services.Configure<ProductionConfigurationGuardOptions>(options =>
{
    // PLAN-36: the gateway signs in browsers, so its public authority and client secret are critical too.
    // PLAN-42: and it alone makes the proof.
    options.UseGatewayProofSigner();
    options.CriticalKeys.Add("Keycloak:PublicAuthority");
    options.CriticalKeys.Add("Keycloak:ClientSecret");
    options.RequiredKeys.Add("Keycloak:PublicAuthority");
    options.RequiredKeys.Add("Keycloak:ClientSecret");
});
// Must precede authentication: cookie and OIDC correlation state is encrypted with this key ring.
builder.AddHrDataProtection("HRManagement.Gateway");
builder.AddHrOpenTelemetry();
builder.AddNationalScope();
builder.AddLegalControl();
builder.AddModuleCatalog();
builder.AddNoForkPolicy();
builder.AddProgramGovernance();
builder.AddOwnership();
builder.AddValueKpi();
builder.AddMigInventory();
builder.AddMigCanonical();
builder.AddMigFactory();
builder.AddMigMatch();
builder.AddMigEvidence();
builder.AddMigCutover();
builder.AddMigOnboarding();
builder.AddExtFederation();
builder.AddExtCivil();
builder.AddExtTreasury();
builder.AddExtPki();
builder.AddExtApi();
builder.AddExtSandbox();
builder.AddExtSector();
builder.AddProdPolicy();
builder.AddProdAgency();
builder.AddProdEss();
builder.AddProdBranch();
builder.AddProdWorkbox();
builder.AddProdSemantic();
builder.AddProdExtensibility();
builder.AddSovBaseline();
builder.AddSovData();
builder.AddSovKeys();
builder.AddSovZt();
builder.AddSovThreat();
builder.AddSovPentest();
builder.AddSovVendor();
builder.AddArcCriticality();
builder.AddArcReference();
builder.AddGovernmentConnectors();
builder.AddHrLocalization();
builder.Services.AddOrganizationBranding(builder.Configuration);
var rateLimits = GatewayRateLimiting.Settings(builder.Configuration);

builder.Services.AddControllersWithViews(o =>
        o.Filters.Add(new AuthorizeFilter(HrManagementPolicies.GatewayDashboard)))
    .AddApplicationPart(typeof(HrWebSharedMarker).Assembly);
builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddHttpClient();
builder.Services.AddGatewayHealthProbeClient(builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IGatewayModuleCatalog, GatewayModuleCatalog>();
builder.Services.AddSingleton<IGatewayJourneyCatalog, GatewayJourneyCatalog>();
builder.Services.AddScoped<IGatewayHealthProbeService, GatewayHealthProbeService>();
builder.Services.AddScoped<IGatewayAuditQueryService, GatewayAuditQueryService>();
// PLAN-67 (D-67-3): the names of signed-in users, for the pages that show a person instead of an id.
builder.Services.AddSingleton<GatewayUserNameRegistry>();
builder.Services.AddHostedService<GatewayUserNameWriter>();
builder.Services.AddScoped<IJourneyRebuildService, JourneyRebuildService>();
// PLAN-37: required URLs (start-up error naming the key outside Development; no localhost fallback in a container).
var gatewayEndpoints = GatewayIntegrationEndpoints.Resolve(builder.Configuration, builder.Environment);
builder.Services.AddSingleton(gatewayEndpoints);
builder.Services.AddHttpClient("hr-core-journey", client =>
{
    client.BaseAddress = new Uri(gatewayEndpoints.HrCoreBaseUrl + "/");
    client.Timeout = TimeSpan.FromSeconds(30);
}).AddHttpMessageHandler<GatewayProofSigningHandler>();
builder.Services.AddTransient<GatewayProofSigningHandler>();
builder.Services.AddSingleton<GatewayRequestMetricsStore>();
// PLAN-68 (§3, D-68-3): GatewayAudit:RedactedPathSegments, default ["/api/files/links/"].
builder.Services.AddSingleton(sp => GatewayAuditPathRedactor.FromConfiguration(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<EvidenceImmutabilityInterceptor>();
builder.Services.AddDbContext<GatewayAuditDbContext>((sp, options) =>
{
    options.UseHrDatabaseProvider(
        builder.Configuration.GetConnectionString("GatewayAuditDb"),
        typeof(GatewayAuditDbContext).Assembly.FullName!);
    options.AddInterceptors(
        sp.GetRequiredService<EvidenceImmutabilityInterceptor>(),
        // PLAN-69 (P-5): the audit's agency on every command, from TenantIdFlow only (FlowTenantContext): the code that reads or writes an
        // agency's rows enters it; rows without an agency live under the platform tenant (GatewayAuditAgencies).
        sp.GetRequiredService<GatewayAuditTenantSession>().Interceptor);
});
builder.Services.AddSingleton(sp => new GatewayAuditTenantSession(new NpgsqlTenantSessionInterceptor(
    HRManagement.ServiceDefaults.Tenancy.FlowTenantContext.Instance,
    HRManagement.ServiceDefaults.Tenancy.TenantSession.ThrowOnMissingTenant(sp.GetRequiredService<IConfiguration>()),
    sp.GetService<ILogger<NpgsqlTenantSessionInterceptor>>())));
// PLAN-69 (P-5): the agencies the audit holds rows of (KnownTenants in gateway_audit_db), registered by the writers before they write.
builder.Services.AddKnownTenants<GatewayAuditDbContext>();
builder.Services.Configure<EvidenceRepositoryOptions>(
    builder.Configuration.GetSection(EvidenceRepositoryOptions.SectionName));
// PLAN-51 (§1, D-51-1): the self-service controllers per segment; /ui/ess exposes nothing else.
builder.Services.Configure<GatewayEssOptions>(builder.Configuration.GetSection(GatewayEssOptions.SectionName));
builder.Services.AddEvidenceRepository<GatewayAuditDbContext>();
builder.Services.Configure<AuditDurabilityOptions>(
    builder.Configuration.GetSection(AuditDurabilityOptions.SectionName));
builder.Services.Configure<AuditRetentionOptions>(
    builder.Configuration.GetSection(AuditRetentionOptions.SectionName));
builder.Services.Configure<SecurityAuditOptions>(
    builder.Configuration.GetSection(SecurityAuditOptions.SectionName));
builder.Services.AddSingleton<IGatewayAuditQueue, GatewayAuditQueue>();
builder.Services.AddHostedService(sp => (GatewayAuditQueue)sp.GetRequiredService<IGatewayAuditQueue>());
builder.Services.AddSingleton<SecurityAuditPublisher>();
builder.Services.AddSingleton<ISecurityAuditPublisher>(sp => sp.GetRequiredService<SecurityAuditPublisher>());
builder.Services.AddSingleton<ISecurityAuditSink>(sp => sp.GetRequiredService<SecurityAuditPublisher>());
builder.Services.AddSingleton<IAuditChainVerifier, AuditChainVerifier>();
builder.Services.AddSingleton<AuditWormExporter>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AuditWormExporter>());
builder.Services.AddHostedService<SiemDetectorService>();
builder.Services.AddHostedService<GatewayAuditRetentionService>();
builder.Services.AddSingleton<IDurableAuditSink, GatewayDurableAuditSink>();
builder.Services.AddHttpClient("alert-sink");

// Per user when signed in, per client IP otherwise, static assets exempt (PLAN-36); no queue: an over-limit request
// gets 429 with Retry-After at once (PLAN-35 defect 15).
builder.Services.AddRateLimiter(options => GatewayRateLimiting.Configure(options, rateLimits));

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddGatewayTokenForwarding()
    .ConfigureHttpClient((_, handler) =>
    {
        handler.AutomaticDecompression = System.Net.DecompressionMethods.All;
    });

builder.Services.AddGatewayKeycloakAuthentication(builder.Configuration);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<GatewayAuditDbContext>("gateway-audit-db", tags: ["db", "ready"])
    .AddCheck<GatewayAuditDlqHealthCheck>("gateway-audit-dlq", tags: ["audit", "ready"])
    .AddCheck<SecurityAuditSchemaHealthCheck>("security-audit-store", tags: ["audit", "siem", "ready"]);

var app = builder.Build();
await app.Services.TryMigrateAsync<GatewayAuditDbContext>();

app.UseHrProductionMiddleware(app.Configuration);
app.UseHrLicenseValidation();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    if (app.Configuration.GetValue("Security:EnableHsts", true))
        app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/ErrorStatus/{0}");
app.UseStaticFiles();
app.UseAgencyLogo();
app.UseRouting();
// PLAN-67: the gateway's own API ([ApiController], e.g. api/user-names) answers its status as it is. Re-executed as the GET-only
// error page, a refused POST answered 405 instead of 403. Proxied routes and pages keep the error pages.
app.Use(async (context, next) =>
{
    if (context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.ApiControllerAttribute>() is not null
        && context.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodePagesFeature>() is { } statusPages)
        statusPages.Enabled = false;
    await next();
});
app.UseHrLocalization();
app.UseHrCorrelationId();
app.Use(async (context, next) =>
{
    var metrics = context.RequestServices.GetRequiredService<GatewayRequestMetricsStore>();
    var pathValue = context.Request.Path.Value ?? string.Empty;
    var isModulePath = pathValue.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
        || pathValue.StartsWith("/ui/", StringComparison.OrdinalIgnoreCase);
    if (!isModulePath)
    {
        await next();
        return;
    }

    var sw = System.Diagnostics.Stopwatch.StartNew();
    await next();
    sw.Stop();
    // PLAN-68 (§3): a link's token is neither logged nor kept in the metrics' recent errors.
    var pathRedactor = context.RequestServices.GetRequiredService<GatewayAuditPathRedactor>();
    app.Logger.LogInformation(
        "Gateway routed {Method} {Path} -> {StatusCode} in {Elapsed}ms",
        pathRedactor.ForLog(context.Request.Method),
        pathRedactor.ForLog(pathValue),
        context.Response.StatusCode,
        sw.ElapsedMilliseconds);
    metrics.Record(pathRedactor.Redact(pathValue), context.Response.StatusCode, sw.ElapsedMilliseconds);
});
app.UseCookiePolicy(new CookiePolicyOptions
{
    MinimumSameSitePolicy = SameSiteMode.Lax,
    Secure = CookieSecurePolicy.SameAsRequest,
    HttpOnly = Microsoft.AspNetCore.CookiePolicy.HttpOnlyPolicy.Always
});
app.UseAuthentication();
// After authentication (PLAN-36): signed-in users are partitioned by their subject from the validated session, so a
// demo room behind one NAT does not share one window. Anonymous callers stay limited per IP.
app.UseRateLimiter();
app.UsePlatformTenantSession();
app.UseHrTenantId();
app.UseGatewayAccessTokenRefresh();
app.UseAuthorization();
app.UseMiddleware<GatewayUserNameRegistryMiddleware>();
app.UseGatewayAudit();
app.UseGatewayPathAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapHrHealthChecks();
// The "gateway-ui" named rate limiter is registered and available for per-route application
// via .RequireRateLimiting("gateway-ui"). The global limiter already covers all requests;
// the named policy is one window shared by all callers (GatewayRateLimiting), on top of the per-user/per-IP one.
app.MapReverseProxy();

app.MapHrOpenTelemetryEndpoints();

app.Run();

public partial class GatewayWebProgram { }

