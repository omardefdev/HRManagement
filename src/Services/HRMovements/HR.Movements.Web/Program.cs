using Microsoft.Extensions.DependencyInjection.Extensions;
using HR.Movements.Infrastructure.Services;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Delegation;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Seeding;
using HR.Movements.Infrastructure.Data;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("HR.Movements.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleHrMovements, HrManagementPolicies.HrMovementsWrite)
    // PLAN-52 (P-9): the approval screens a delegation opens to a restricted user stay inside his scope (both units of a transfer or a loan).
    .AddOrgScopeFilter<HR.Movements.Infrastructure.Data.MovementsDbContext>(
        HR.Movements.Infrastructure.OrgScope.MovementsOrgScopeKeys.Service, HR.Movements.Infrastructure.OrgScope.MovementsOrgScopeKeys.Configure);
builder.Services.AddSnapshotOrgScopeProvider<HR.Movements.Infrastructure.Data.MovementsDbContext>();
// PLAN-85 (P-6): a picked person, unit or code is checked against what its list offers, asked of HR.Core (scope hr-core.lookup).
builder.Services.AddHrCorePickedValues(builder.Configuration);
builder.Services.AddHrOpenApi("HR.Movements API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddScoped<HR.Movements.Infrastructure.Messaging.MovementsMessagingRepair>();
builder.Services.AddSignalR();

var movementsConn = builder.Configuration.GetConnectionString("MovementsDb");
builder.Services.AddDbContext<MovementsDbContext>((sp, options) =>
    options.UseNpgsql(movementsConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(MovementsDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<MovementsDbContext>());
// PLAN-78 (P-8): the medical assignment requests' decision time.
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddHrCoreActiveRegimeClient(builder.Configuration);
// PLAN-50 (P-7, D-50-3): the movement approvals honour HR.Core's approval delegations (asked with this service's token, cached).
builder.Services.AddHrCoreApprovalDelegationClient(builder.Configuration);
// PLAN-72 (P-5): one guard for every change of a movement's state (a lock per employee, the conflict table, the eligibility).
builder.Services.AddHrCoreMovementEligibilityClient(builder.Configuration);
builder.Services.AddHrContractsOpenSeparationClient(builder.Configuration);
// PLAN-73 (P-8): Payroll's estimate of a transfer's pay effect, before the approval (its own scope and policy).
builder.Services.AddPayrollMovementPayPreviewClient(builder.Configuration);
// PLAN-74 (P-5): a promotion's eligibility from the employee's regime in the legal pack (the checks, their service, Promotion:RequireEvaluation).
builder.Services.AddPromotionEligibility(builder.Configuration);
builder.Services.AddMovementConflictGuard(builder.Configuration);

builder.Services.Configure<HR.Movements.Infrastructure.Sagas.TransferSagaOptions>(
    builder.Configuration.GetSection(HR.Movements.Infrastructure.Sagas.TransferSagaOptions.SectionName));
builder.Services.Configure<HR.Movements.Infrastructure.Sagas.SecondmentSagaOptions>(
    builder.Configuration.GetSection(HR.Movements.Infrastructure.Sagas.SecondmentSagaOptions.SectionName));
builder.Services.Configure<HR.Movements.Infrastructure.Sagas.PromotionSagaOptions>(
    builder.Configuration.GetSection(HR.Movements.Infrastructure.Sagas.PromotionSagaOptions.SectionName));
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureConsumers: x =>
    {
        x.AddConsumers(typeof(HR.Movements.Web.Consumers.OrgUnitChangedConsumer).Assembly);
        x.AddConsumers(typeof(HR.Movements.Infrastructure.Consumers.InternalPlacementCompletedConsumer).Assembly);
        x.AddSagaStateMachine<HR.Movements.Infrastructure.Sagas.TransferStateMachine, HR.Movements.Infrastructure.Sagas.TransferSagaState>()
            .EntityFrameworkRepository(r =>
            {
                r.ConcurrencyMode = ConcurrencyMode.Pessimistic;
                r.ExistingDbContext<MovementsDbContext>();
                r.UsePostgres();
            });
        x.AddSagaStateMachine<HR.Movements.Infrastructure.Sagas.SecondmentStateMachine, HR.Movements.Infrastructure.Sagas.SecondmentSagaState>()
            .EntityFrameworkRepository(r =>
            {
                r.ConcurrencyMode = ConcurrencyMode.Pessimistic;
                r.ExistingDbContext<MovementsDbContext>();
                r.UsePostgres();
            });
        // PLAN-74 (P-7): a promotion's execution, with Payroll as its party.
        x.AddSagaStateMachine<HR.Movements.Infrastructure.Sagas.PromotionStateMachine, HR.Movements.Infrastructure.Sagas.PromotionSagaState>()
            .EntityFrameworkRepository(r =>
            {
                r.ConcurrencyMode = ConcurrencyMode.Pessimistic;
                r.ExistingDbContext<MovementsDbContext>();
                r.UsePostgres();
            });
    },
    configureOutbox: x => x.AddPostgresOutbox<MovementsDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(HR.Movements.Infrastructure.Consumers.TransferExecutedConsumer).Assembly);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<MovementsDbContext>(builder.Configuration);
// PLAN-37 (§6): the SYR-003 legal pack: readiness fails without it, one start-up fingerprint line.
builder.Services.AddServiceRegimePackCheck(builder.Configuration, builder.Environment);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<MovementsDbContext>();
// PLAN-69 (P-5): HR.Core's list of agencies at start and once a day (its service account already holds an HR.Core scope).
builder.Services.AddHrCoreAgencyDirectory(builder.Configuration);

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<MovementsDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);

if (seedProfile != SeedProfile.None)
{
    try
    {
        using var demoScope = app.Services.CreateScope();
        var db = demoScope.ServiceProvider.GetRequiredService<MovementsDbContext>();
        if (seedProfile == SeedProfile.Acceptance)
            await AcceptanceMovementsSeeder.SeedAsync(db);
        else
            await DemoMovementsSeeder.SeedAsync(db);
    }
    catch (Exception ex) when (seedProfile != SeedProfile.Acceptance)
    {
        app.Logger.LogWarning(ex, "HR.Movements demo seed skipped.");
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
    pattern: "{controller=TransferRequests}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
