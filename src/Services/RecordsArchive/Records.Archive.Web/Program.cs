using HRManagement.SharedKernel.Tenancy;
using HRManagement.ServiceDefaults.Tenancy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Seeding;
using Records.Archive.Infrastructure.Consumers;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.OrgScope;
using Records.Archive.Infrastructure.Services;
using HRManagement.ServiceDefaults.Integration;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("Records.Archive.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleRecordsArchive, HrManagementPolicies.RecordsArchiveWrite)
    // PLAN-81 (P-11): an item is its employee's, through his present unit in the service's snapshot (ArchiveOrgScopeKeys); outside a
    // restricted user's branch it does not exist for him (404).
    .AddOrgScopeFilter<ArchiveDbContext>(ArchiveOrgScopeKeys.Service, ArchiveOrgScopeKeys.Configure);
builder.Services.AddSnapshotOrgScopeProvider<ArchiveDbContext>();
builder.Services.AddHrOpenApi("Records.Archive API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var archiveConn = builder.Configuration.GetConnectionString("ArchiveDb");
builder.Services.AddDbContext<ArchiveDbContext>((sp, options) =>
    options.UseNpgsql(archiveConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(ArchiveDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<ArchiveDbContext>());
builder.Services.AddHrCodeGeneration(builder.Configuration);
// PLAN-81 (P-4 to P-6): the one service every event is archived by, its class table, and an employee's unit from HR.Core (hr-core.lookup).
builder.Services.AddHrCoreLookupClient(builder.Configuration);
builder.Services.AddArchiveIngestion(builder.Configuration);
builder.Services.AddArchiveForms();
builder.Services.AddExportJobInfrastructure(builder.Configuration);
builder.Services.AddScoped<Records.Archive.Infrastructure.ExportJobs.IArchiveExportJobService, Records.Archive.Infrastructure.ExportJobs.ArchiveExportJobService>();
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<ArchiveDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(SeparationCompletedConsumer).Assembly);
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<ArchiveDbContext>(builder.Configuration);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<ArchiveDbContext>();

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<ArchiveDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);
try
{
    if (seedProfile != SeedProfile.None)
    {
        using var scope = app.Services.CreateScope();
        var archiveDb = scope.ServiceProvider.GetRequiredService<ArchiveDbContext>();
        if (seedProfile == SeedProfile.Acceptance)
            await AcceptanceArchiveSeeder.SeedAsync(archiveDb);
        else
        {
            // PLAN-69 (P-6): the demo profile's seeds write the national tenant's rows (AcceptanceSeedExecution.TenantId) inside it.
            using var national = TenantIdFlow.Enter(TenantDefaults.DefaultTenantId);
            await DemoArchiveSeeder.SeedAsync(archiveDb);
        }
    }
}
catch (Exception ex) when (seedProfile != SeedProfile.Acceptance)
{
    app.Logger.LogWarning(ex, "Records.Archive demo seed skipped.");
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
    pattern: "{controller=ArchiveItems}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
