using HRManagement.SharedKernel.Tenancy;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.Documents.QuestPdf;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Seeding;
using Admin.Logistics.Infrastructure;
using Admin.Logistics.Infrastructure.Abstractions;
using Admin.Logistics.Infrastructure.Consumers;
using Admin.Logistics.Infrastructure.Data;
using Admin.Logistics.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("Admin.Logistics.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddHrQuestPdfDocuments(builder.Configuration["Organization:Name"]);
builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleAdminLogistics, HrManagementPolicies.AdminLogisticsWrite)
    // PLAN-52 (§4, P-8): every controller declares its scope stance; the one filter resolves the ids of a restricted user's request.
    .AddOrgScopeFilter<Admin.Logistics.Infrastructure.Data.AdminLogisticsDbContext>(
        Admin.Logistics.Infrastructure.OrgScope.AdminLogisticsOrgScopeKeys.Service, Admin.Logistics.Infrastructure.OrgScope.AdminLogisticsOrgScopeKeys.Configure);
builder.Services.AddSnapshotOrgScopeProvider<Admin.Logistics.Infrastructure.Data.AdminLogisticsDbContext>();
// PLAN-85 (P-6): a picked person, unit or code is checked against what its list offers, asked of HR.Core (scope hr-core.lookup).
builder.Services.AddHrCorePickedValues(builder.Configuration);
builder.Services.AddHrOpenApi("Admin.Logistics API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.AddAdminLogisticsInfrastructure(builder.Configuration);
builder.Services.AddHostedService<AssetApprovalStartRetryJob>();
builder.Services.AddHrCodeGeneration(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var adminConn = builder.Configuration.GetConnectionString("AdminDb");
builder.Services.AddDbContext<AdminLogisticsDbContext>((sp, options) =>
    options.UseNpgsql(adminConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(AdminLogisticsDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<AdminLogisticsDbContext>());
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<AdminLogisticsDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(SeparationCompletedConsumer).Assembly);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<AdminLogisticsDbContext>(builder.Configuration);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<AdminLogisticsDbContext>();
// PLAN-69 (P-5): HR.Core's list of agencies at start and once a day (its service account already holds an HR.Core scope).
builder.Services.AddHrCoreAgencyDirectory(builder.Configuration);

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<AdminLogisticsDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);
try
{
    using var scope = app.Services.CreateScope();
    var logisticsDb = scope.ServiceProvider.GetRequiredService<AdminLogisticsDbContext>();

    if (seedProfile == SeedProfile.Acceptance)
        await AcceptanceLogisticsSeeder.SeedAsync(logisticsDb);
    else if (seedProfile == SeedProfile.Demo)
    {
        // PLAN-69 (P-6): the demo profile's seeds write the national tenant's rows (AcceptanceSeedExecution.TenantId) inside it.
        using var national = TenantIdFlow.Enter(TenantDefaults.DefaultTenantId);
        await DemoLogisticsSeeder.SeedAsync(logisticsDb);
    }

    if (app.Environment.IsDevelopment())
    {
        var reclassifyOnStartup = app.Configuration.GetValue("Assets:ReclassifyOnStartup", true);
        if (reclassifyOnStartup)
        {
            // PLAN-69 (P-5): the development reclassification runs inside each known agency (one scope each).
            var count = 0;
            await TenantScope.RunForEachAsync(app.Services, "asset-reclassify-on-startup", async (services, _, ct) =>
                count += await services.GetRequiredService<IAssetClassifier>().ReclassifyAllAsync(ct), CancellationToken.None, app.Logger);
            app.Logger.LogInformation("Asset policy reclassification applied to {Count} assets.", count);
        }
    }
}
catch (Exception ex) when (seedProfile != SeedProfile.Acceptance)
{
    app.Logger.LogWarning(ex, "Admin.Logistics demo seed skipped.");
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
    pattern: "{controller=Assets}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();

public partial class AdminLogisticsWebProgram { }
