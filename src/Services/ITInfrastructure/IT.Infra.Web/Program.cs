using HRManagement.SharedKernel.Tenancy;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Seeding;
using IT.Infra.Infrastructure.Consumers;
using IT.Infra.Infrastructure.Data;
using IT.Infra.Infrastructure.Integration;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("IT.Infra.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleItInfra, HrManagementPolicies.ItInfraWrite);
// PLAN-85 (P-6): a picked person, unit or code is checked against what its list offers, asked of HR.Core (scope hr-core.lookup).
builder.Services.AddHrCorePickedValues(builder.Configuration);
builder.Services.AddHrOpenApi("IT.Infra API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var itConn = builder.Configuration.GetConnectionString("ITInfraDb");
builder.Services.AddDbContext<ITInfraDbContext>((sp, options) =>
    options.UseNpgsql(itConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(ITInfraDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddDirectorySyncClient(builder.Configuration);

builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<ITInfraDbContext>());
builder.Services.AddHrCodeGeneration(builder.Configuration);
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<ITInfraDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(EmployeeCreatedConsumer).Assembly);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<ITInfraDbContext>(builder.Configuration);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<ITInfraDbContext>();

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<ITInfraDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);
try
{
    if (seedProfile != SeedProfile.None)
    {
        using var scope = app.Services.CreateScope();
        var itDb = scope.ServiceProvider.GetRequiredService<ITInfraDbContext>();
        if (seedProfile == SeedProfile.Acceptance)
            await AcceptanceITSeeder.SeedAsync(itDb);
        else
        {
            // PLAN-69 (P-6): the demo profile's seeds write the national tenant's rows (AcceptanceSeedExecution.TenantId) inside it.
            using var national = TenantIdFlow.Enter(TenantDefaults.DefaultTenantId);
            await DemoITSeeder.SeedAsync(itDb);
        }
    }
}
catch (Exception ex) when (seedProfile != SeedProfile.Acceptance)
{
    app.Logger.LogWarning(ex, "IT.Infra demo seed skipped.");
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
    pattern: "{controller=UserDevices}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
