using HRManagement.ServiceDefaults.Tenancy;
using MassTransit;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Policy;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Seeding;
using IDCard.Infrastructure.Consumers;
using IDCard.Infrastructure.Data;
using IDCard.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("IDCard.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleIdCard, HrManagementPolicies.IdCardWrite);
builder.Services.AddHrOpenApi("IDCard API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var idCardConn = builder.Configuration.GetConnectionString("IDCardDb");
builder.Services.AddDbContext<IDCardDbContext>((sp, options) =>
    options.UseNpgsql(idCardConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(IDCardDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<IDCardDbContext>());
builder.Services.AddHrPolicyEnforceClient(builder.Configuration);
builder.Services.AddHrCodeGeneration(builder.Configuration);
// PLAN-77 (P-6): whether an employee is in service, asked of HR.Core before a card is issued or replaced.
builder.Services.AddHrCoreEmployeeStatusClient(builder.Configuration);
// PLAN-46: the cross-service approval contract (start, withdraw, status) with HR.Core.
builder.Services.AddWorkflowApprovalClient(builder.Configuration);
builder.Services.AddScoped<IDCard.Infrastructure.Services.CardRequestApprovalService>();
// PLAN-77 (P-4): the one place that makes a card, with its settings (D-77-3's default validity, D-77-4's urgent deadline).
builder.Services.AddOptions<CardIssuanceOptions>().Bind(builder.Configuration.GetSection(CardIssuanceOptions.SectionName));
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<CardIssuanceService>();
// PLAN-77 (P-7): every step of a card after its issue, and the daily expiry of the cards past their last day.
builder.Services.AddScoped<CardLifecycleService>();
builder.Services.Configure<CardExpiryOptions>(builder.Configuration.GetSection(CardExpiryOptions.SectionName));
builder.Services.AddHostedService<CardExpiryJob>();
builder.Services.AddWorkflowApprovalSweep<IDCard.Infrastructure.Services.CardRequestApprovalStore>(builder.Configuration);
builder.Services.AddOptions<IDCard.Infrastructure.Services.CardApprovalOptions>()
    .Bind(builder.Configuration.GetSection(IDCard.Infrastructure.Services.CardApprovalOptions.SectionName))
    .Validate(o => !o.AutoSubmitOnHire, "IdCard:Approval:AutoSubmitOnHire must stay false: a request made on hire has no requester to vouch for it (D-WF-1).")
    .ValidateOnStart();
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<IDCardDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(EmployeeCreatedConsumer).Assembly);
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<IDCardDbContext>(builder.Configuration);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<IDCardDbContext>();

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<IDCardDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);

if (seedProfile != SeedProfile.None)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IDCardDbContext>();
        if (seedProfile == SeedProfile.Acceptance)
            await AcceptanceIdCardSeeder.SeedAsync(db);
        else
            await DemoIDCardSeeder.SeedAsync(db);
    }
    catch (Exception ex) when (seedProfile != SeedProfile.Acceptance)
    {
        app.Logger.LogWarning(ex, "IDCard demo seed skipped.");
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
    pattern: "{controller=CardRequests}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
