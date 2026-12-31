using HRManagement.ServiceDefaults.Tenancy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Seeding;
using Auth.Directory.Infrastructure.Consumers;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using HRManagement.ServiceDefaults.Integration;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("Auth.Directory.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleAuthDirectory, HrManagementPolicies.AuthDirectoryWrite);
// PLAN-85 (P-6): a picked person, unit or code is checked against what its list offers, asked of HR.Core (scope hr-core.lookup).
builder.Services.AddHrCorePickedValues(builder.Configuration);
builder.Services.AddHrOpenApi("Auth.Directory API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var authConn = builder.Configuration.GetConnectionString("AuthDirectoryDb");
builder.Services.AddDbContext<AuthDirectoryDbContext>((sp, options) =>
    options.UseNpgsql(authConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(AuthDirectoryDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddHttpClient<IKeycloakUserProvisioningService, KeycloakUserProvisioningService>();
// PLAN-62 (SEP-C): the leaver's cut-off in Keycloak, its compensation, the daily reconciliation and the drift report.
builder.Services.AddScoped<IIdentitySnapshotStore, IdentitySnapshotStore>();
builder.Services.AddScoped<IdentityLeaverService>();
builder.Services.AddScoped<IdentityLeaverReconciler>();
builder.Services.AddScoped<IdentityDriftQuery>();
builder.Services.AddScoped<IdentityProvisioningService>();
// PLAN-82 (P-9): the logins in stages — the imported names, the list, the batches, the cards, the roles without a holder.
builder.Services.AddScoped<IImportedLoginNames, ImportedLoginNames>();
builder.Services.AddScoped<LoginDirectory>();
builder.Services.AddScoped<IdentityProvisioningBatches>();
builder.Services.AddScoped<LoginCards>();
builder.Services.AddScoped<RoleHolders>();
builder.Services.AddHostedService<IdentityLeaverReconciliationJob>();
// PLAN-62 (§2): a hire's default realm role is within the allowed list (hr-employee only, D-IDA-5), or the service does not start.
DirectorySyncSettings.ValidateDefaultRoles(builder.Configuration);
builder.Services.AddHrCoreLookupClient(builder.Configuration);
builder.Services.AddScoped<HRManagement.SharedKernel.Interfaces.IDirectoryEntrySyncService, Auth.Directory.Infrastructure.Services.DirectoryEntrySyncService>();
builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<AuthDirectoryDbContext>());
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<AuthDirectoryDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(EmployeeCreatedConsumer).Assembly);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<AuthDirectoryDbContext>(builder.Configuration);
// PLAN-62 (D-IDA-5): with Keycloak:DirectorySync:Required, readiness is red when the sync cannot work.
builder.Services.AddSingleton<Auth.Directory.Infrastructure.Health.KeycloakDirectorySyncHealthCheck>();
builder.Services.AddHealthChecks()
    .AddCheck<Auth.Directory.Infrastructure.Health.KeycloakDirectorySyncHealthCheck>(
        Auth.Directory.Infrastructure.Health.KeycloakDirectorySyncHealthCheck.Name, tags: ["ready"]);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<AuthDirectoryDbContext>();
// PLAN-69 (P-5): HR.Core's list of agencies at start and once a day (its service account already holds an HR.Core scope).
builder.Services.AddHrCoreAgencyDirectory(builder.Configuration);

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<AuthDirectoryDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);

if (seedProfile != SeedProfile.None)
{
    using var demoScope = app.Services.CreateScope();
    TenantIdFlow.Set(HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId);
    try
    {
        var db = demoScope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>();
        if (seedProfile == SeedProfile.Acceptance)
            await AcceptanceAuthSeeder.SeedAsync(db);
        else
            await DemoAuthSeeder.SeedAsync(db);
    }
    finally
    {
        TenantIdFlow.Set(null);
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
    pattern: "{controller=AuthUsers}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
