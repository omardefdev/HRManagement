using HRManagement.ServiceDefaults.Tenancy;
using MassTransit;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Seeding;
using HRManagement.SharedKernel.Tenancy;
using HR.Health.Infrastructure.Consumers;
using HR.Health.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("HR.Health.Web");
// PLAN-79 (P-9, D-TBH-4): the clinical fields are encrypted with this ring. The host does not start without the protector set, and
// refuses to run over protected clinical data its ring cannot read (after the ring's own guard, before the migrations and the seeds).
builder.Services.AddHrStartupCheck<ClinicalFieldProtectionStartupCheck>();
builder.Services.AddHrStartupCheck<ClinicalKeyRingCanary>();
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleHrHealth, HrManagementPolicies.HrHealthWrite)
    // PLAN-79 (P-5, G-TBH-03): every page of HR.Health passes the branch scope — a record of an employee is reached through his unit in
    // the service's snapshot (HealthOrgScopeKeys); outside a restricted user's branch it does not exist for him (404).
    .AddOrgScopeFilter<HealthDbContext>(HR.Health.Infrastructure.OrgScope.HealthOrgScopeKeys.Service, HR.Health.Infrastructure.OrgScope.HealthOrgScopeKeys.Configure);
builder.Services.AddSnapshotOrgScopeProvider<HealthDbContext>();
builder.Services.AddHrOpenApi("HR.Health API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
// PLAN-78 (P-4): a consent's signed document is registered with the file store before the consent is saved (svc-hr-health's one scope).
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var healthConn = builder.Configuration.GetConnectionString("HealthDb");
builder.Services.AddDbContext<HealthDbContext>((sp, options) =>
    options.UseNpgsql(healthConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(HealthDbContext).Assembly.GetName().Name))
           .UseClinicalFieldProtection()
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<HealthDbContext>());
// PLAN-78 (P-7): the director's approval stages the decision's message in its save (a service, not a controller).
builder.Services.AddScoped<HR.Health.Infrastructure.Services.MedicalCommitteeDecisionService>();
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<HealthDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(EmployeeCreatedConsumer).Assembly);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<HealthDbContext>(builder.Configuration);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<HealthDbContext>();

var app = builder.Build();
// PLAN-79 (P-9): the one protector of the clinical fields, from this host's key ring (ClinicalFieldProtection's holder).
ClinicalFieldProtection.Configure(app.Services.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>());
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<HealthDbContext>();
// PLAN-79 (P-9): the clinical values stored before the encryption are protected now — after the canary, before the seeds and before the
// host serves — in every known agency; a second start finds nothing to do. A failure stops the start.
await ClinicalValueProtectionPass.RunAsync(app.Services, app.Logger, CancellationToken.None);
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);

if (seedProfile != SeedProfile.None)
{
    try
    {
        using var demoScope = app.Services.CreateScope();
        TenantIdFlow.Set(TenantDefaults.DefaultTenantId);
        try
        {
            var db = demoScope.ServiceProvider.GetRequiredService<HealthDbContext>();
            if (seedProfile == SeedProfile.Acceptance)
                await AcceptanceHealthSeeder.SeedAsync(db);
            else
                await DemoHealthSeeder.SeedAsync(db);
        }
        finally
        {
            TenantIdFlow.Set(null);
        }
    }
    catch (Exception ex) when (seedProfile != SeedProfile.Acceptance)
    {
        app.Logger.LogWarning(ex, "HR.Health demo seed skipped.");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseHrOpenApi();

app.UseStaticFiles();
app.UseRouting();
app.UseHrOutboxFlushGuard();
app.UseHrLocalization();
app.UseHrCorrelationId();
app.UseAuthentication();
app.UseHrTenantId();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    // PLAN-78 (P-6): the module's root is the recommendations' list, as before, for whoever passes the clinical policy; any other user
    // of the module — the director, the non-clinical role — is sent to the dashboard (MedicalRecommendationsController.Index).
    pattern: "{controller=MedicalRecommendations}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
