using HRManagement.ServiceDefaults.Tenancy;
using MassTransit;
using HR.Contracts.Application;
using HR.Contracts.Infrastructure;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Seeding;
using HR.Contracts.Infrastructure.Consumers;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults.Integration;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("HR.Contracts.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleHrContracts, HrManagementPolicies.HrContractsWrite)
    // PLAN-52 (§3, P-7): every controller declares its scope stance; the one filter resolves the ids of a restricted user's request.
    .AddOrgScopeFilter<HR.Contracts.Infrastructure.Data.ContractsDbContext>(
        HR.Contracts.Infrastructure.OrgScope.ContractsOrgScopeKeys.Service, HR.Contracts.Infrastructure.OrgScope.ContractsOrgScopeKeys.Configure);
builder.Services.AddSnapshotOrgScopeProvider<HR.Contracts.Infrastructure.Data.ContractsDbContext>();
// PLAN-85 (P-6): a picked person, unit or code is checked against what its list offers, asked of HR.Core (scope hr-core.lookup).
builder.Services.AddHrCorePickedValues(builder.Configuration);
builder.Services.AddHrOpenApi("HR.Contracts API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var contractsConn = builder.Configuration.GetConnectionString("ContractsDb");
builder.Services.AddDbContext<ContractsDbContext>((sp, options) =>
    options.UseNpgsql(contractsConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(ContractsDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<ContractsDbContext>());
builder.Services.AddHrContractsApplication();
builder.Services.AddHrContractsInfrastructure(builder.Configuration);
builder.Services.AddHrCodeGeneration(builder.Configuration);
// PLAN-46: the cross-service approval contract (start, withdraw, status) with HR.Core.
builder.Services.AddWorkflowApprovalClient(builder.Configuration);
builder.Services.AddScoped<HR.Contracts.Web.ViewModels.SeparationPanelBuilder>();
// PLAN-60 (P-7): the owner-side sweep of separation approvals, on PLAN-46's shared WorkflowApproval:Sweep keys.
builder.Services.AddWorkflowApprovalSweep<HR.Contracts.Infrastructure.Workflow.SeparationApprovalOwnerStore>(builder.Configuration);
builder.Services.Configure<HR.Contracts.Application.Features.SeparationRecords.SeparationOptions>(
    builder.Configuration.GetSection(HR.Contracts.Application.Features.SeparationRecords.SeparationOptions.SectionName));
// PLAN-64 (§1, D-SEP-3): the settlement's leave carry-over (Separation:Settlement:LeaveCarryOverYears).
builder.Services.Configure<HR.Contracts.Application.Services.SeparationSettlementOptions>(
    builder.Configuration.GetSection(HR.Contracts.Application.Services.SeparationSettlementOptions.SectionName));
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.AddHrCoreLookupClient(builder.Configuration);
builder.Services.AddHrCoreActiveRegimeClient(builder.Configuration);

builder.Services.Configure<HR.Contracts.Infrastructure.Sagas.SeparationSagaOptions>(
    builder.Configuration.GetSection(HR.Contracts.Infrastructure.Sagas.SeparationSagaOptions.SectionName));
builder.Services.Configure<HR.Contracts.Infrastructure.Sagas.HireSagaOptions>(
    builder.Configuration.GetSection(HR.Contracts.Infrastructure.Sagas.HireSagaOptions.SectionName));
// FUN-029 (I): optional hire checklist steps.
builder.Services.Configure<HR.Contracts.Domain.Services.HireChecklistOptions>(
    builder.Configuration.GetSection(HR.Contracts.Domain.Services.HireChecklistOptions.SectionName));
// FUN-029 (J): commencement watch (detection + intervention only).
builder.Services.Configure<HR.Contracts.Infrastructure.Services.HireCommencementOptions>(
    builder.Configuration.GetSection(HR.Contracts.Infrastructure.Services.HireCommencementOptions.SectionName));
builder.Services.AddScoped<HR.Contracts.Infrastructure.Services.HireCommencementWatcher>();
builder.Services.AddHostedService<HR.Contracts.Infrastructure.Services.HireCommencementWatchJob>();
// PLAN-71 (P-4): the daily count of leave balances that differ from their ledger lines (reads only).
builder.Services.Configure<HR.Contracts.Infrastructure.Services.LeaveReconciliationOptions>(
    builder.Configuration.GetSection(HR.Contracts.Infrastructure.Services.LeaveReconciliationOptions.SectionName));
builder.Services.AddHostedService<HR.Contracts.Infrastructure.Services.LeaveBalanceReconciliationJob>();
// PLAN-71 (P-5, P-6): the accrual's rounding, and the daily opening (and closing) of the leave year for every employee in service.
builder.Services.Configure<HR.Contracts.Application.Services.LeaveAccrualOptions>(
    builder.Configuration.GetSection(HR.Contracts.Application.Services.LeaveAccrualOptions.SectionName));
builder.Services.Configure<HR.Contracts.Application.Services.LeaveYearOpeningOptions>(
    builder.Configuration.GetSection(HR.Contracts.Application.Services.LeaveYearOpeningOptions.SectionName));
builder.Services.AddHostedService<HR.Contracts.Infrastructure.Services.LeaveYearOpeningJob>();
// PLAN-71 (P-7, D-71-4): the adjustments' ceiling, and the opening file's limits.
builder.Services.Configure<HR.Contracts.Application.Services.LeaveAdjustmentOptions>(
    builder.Configuration.GetSection(HR.Contracts.Application.Services.LeaveAdjustmentOptions.SectionName));
builder.Services.Configure<HR.Contracts.Application.Services.LeaveOpeningImportOptions>(
    builder.Configuration.GetSection(HR.Contracts.Application.Services.LeaveOpeningImportOptions.SectionName));
// FUN-029 (F): contract-type fallback switch.
builder.Services.Configure<HR.Contracts.Application.Features.HireCases.HireContractOptions>(
    builder.Configuration.GetSection(HR.Contracts.Application.Features.HireCases.HireContractOptions.SectionName));
builder.Services.AddServiceMassTransit(
    builder.Configuration,
    configureConsumers: x =>
    {
        x.AddSagaStateMachine<HR.Contracts.Infrastructure.Sagas.SeparationStateMachine, HR.Contracts.Infrastructure.Sagas.SeparationSagaState>()
            .EntityFrameworkRepository(r =>
            {
                r.ConcurrencyMode = ConcurrencyMode.Pessimistic;
                r.ExistingDbContext<ContractsDbContext>();
                r.UsePostgres();
            });
        x.AddSagaStateMachine<HR.Contracts.Infrastructure.Sagas.HireCaseStateMachine, HR.Contracts.Infrastructure.Sagas.HireCaseSagaState>()
            .EntityFrameworkRepository(r =>
            {
                r.ConcurrencyMode = ConcurrencyMode.Pessimistic;
                r.ExistingDbContext<ContractsDbContext>();
                r.UsePostgres();
            });
    },
    configureOutbox: x => x.AddPostgresOutbox<ContractsDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(EmployeeCreatedConsumer).Assembly);

builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<ContractsDbContext>(builder.Configuration);
// PLAN-37 (§6): the SYR-003 legal pack: readiness fails without it, one start-up fingerprint line.
builder.Services.AddServiceRegimePackCheck(builder.Configuration, builder.Environment);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<ContractsDbContext>();
// PLAN-69 (P-5): HR.Core's list of agencies at start and once a day (its service account already holds an HR.Core scope).
builder.Services.AddHrCoreAgencyDirectory(builder.Configuration);

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<ContractsDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);
// PLAN-38 (D-38-6): the DEFAULT contract type (ContractsDataSeeder, reference data that ContractTypeResolver falls back to)
// is mandatory in every profile but Acceptance, whose seeder creates one per agency; demo data stays optional.
var seeds = new SeedRunner("HR.Contracts", seedProfile, app.Environment, app.Configuration, app.Logger);
using (var scope = app.Services.CreateScope())
{
    HRManagement.ServiceDefaults.TenantIdFlow.Set(HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId);
    try
    {
        var contractsDb = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
        if (seedProfile == SeedProfile.Acceptance)
        {
            await seeds.RunOptionalAsync("acceptance", () => AcceptanceContractsSeeder.SeedAsync(contractsDb));
        }
        else
        {
            await seeds.RunMandatoryAsync("default-contract-type", () => ContractsDataSeeder.SeedAsync(contractsDb));
            if (seedProfile == SeedProfile.Demo)
                await seeds.RunOptionalAsync("demo", () => DemoContractsSeeder.SeedAsync(contractsDb));
        }
    }
    finally
    {
        HRManagement.ServiceDefaults.TenantIdFlow.Set(null);
    }
}

// PLAN-60 (P-5): after a rollback to PLAN-59's tag and back, the records it wrote are put back in line with their status.
await HR.Contracts.Infrastructure.Services.SeparationStatusReconciler.RunAsync(app.Services, app.Logger);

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
    pattern: "{controller=Contracts}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
