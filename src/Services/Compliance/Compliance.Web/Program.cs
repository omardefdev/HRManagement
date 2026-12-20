using HRManagement.ServiceDefaults.Tenancy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Privacy;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Seeding;
using HRManagement.ServiceDefaults.Integration;
using Compliance.Infrastructure.Consumers;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Privacy;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("Compliance.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();
builder.Services.AddHrDsarDeletion(builder.Configuration);
builder.Services.AddComplianceDsarCollector(builder.Configuration);

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleCompliance, HrManagementPolicies.ComplianceWrite);
builder.Services.AddHrOpenApi("Compliance API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var complianceConn = builder.Configuration.GetConnectionString("ComplianceDb");
builder.Services.AddDbContext<ComplianceDbContext>((sp, options) =>
    options.UseNpgsql(complianceConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(ComplianceDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<ComplianceDbContext>());
builder.Services.AddHrCodeGeneration(builder.Configuration);
// PLAN-46: the cross-service approval contract (start, withdraw, status) with HR.Core.
builder.Services.AddWorkflowApprovalClient(builder.Configuration);
builder.Services.AddScoped<Compliance.Infrastructure.Services.DisciplinaryApprovalService>();
// PLAN-75 (P-7, P-8): the decision's cycle after its approval — notification, the appeal's window, finality, the appeal — on an injected
// clock (the system's; tests inject theirs), and the finality job (Discipline:Finality:IntervalMinutes, 60; 1 on the acceptance stacks).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.Configure<Compliance.Infrastructure.Services.DisciplineOptions>(
    builder.Configuration.GetSection(Compliance.Infrastructure.Services.DisciplineOptions.SectionName));
builder.Services.AddScoped<Compliance.Infrastructure.Services.DisciplinaryDecisionService>();
builder.Services.AddHostedService<Compliance.Infrastructure.Services.DisciplinaryFinalityJob>();
builder.Services.AddWorkflowApprovalSweep<Compliance.Infrastructure.Services.DisciplinaryApprovalStore>(builder.Configuration);
builder.Services.AddHrCoreLookupClient(builder.Configuration);
builder.Services.AddExportJobInfrastructure(builder.Configuration);
builder.Services.AddScoped<Compliance.Infrastructure.ExportJobs.IComplianceExportJobService, Compliance.Infrastructure.ExportJobs.ComplianceExportJobService>();
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<ComplianceDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(MedicalRecommendationIssuedConsumer).Assembly);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<ComplianceDbContext>(builder.Configuration);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<ComplianceDbContext>();
// PLAN-69 (P-5): HR.Core's list of agencies at start and once a day (its service account already holds an HR.Core scope).
builder.Services.AddHrCoreAgencyDirectory(builder.Configuration);

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<ComplianceDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);

if (seedProfile != SeedProfile.None)
{
    using var demoScope = app.Services.CreateScope();
    TenantIdFlow.Set(HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId);
    try
    {
        var db = demoScope.ServiceProvider.GetRequiredService<ComplianceDbContext>();
        if (seedProfile == SeedProfile.Acceptance)
            await AcceptanceComplianceSeeder.SeedAsync(db);
        else
            await DemoComplianceSeeder.SeedAsync(db);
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
    pattern: "{controller=Complaints}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
