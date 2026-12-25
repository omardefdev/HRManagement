using HRManagement.SharedKernel.Tenancy;
using HRManagement.ServiceDefaults.Tenancy;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.ServiceDefaults.Seeding;
using HR.Training.Infrastructure.Consumers;
using HR.Training.Infrastructure.Data;
using HRManagement.ServiceDefaults.Integration;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseHrManagementSerilog();
builder.AddHrProductionNetworking();
builder.AddHrDataProtection("HR.Training.Web");
builder.AddHrOpenTelemetry();
builder.AddHrLocalization();

builder.Services.AddControllersWithViews()
    .AddHrModuleAuthorizeFilter(HrManagementPolicies.ModuleHrTraining, HrManagementPolicies.HrTrainingWrite);
builder.Services.AddHrOpenApi("HR.Training API");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTenantContext();
builder.Services.AddHrFileUrlProvider(builder.Configuration);
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddSignalR();

var trainingConn = builder.Configuration.GetConnectionString("TrainingDb");
builder.Services.AddDbContext<TrainingDbContext>((sp, options) =>
    options.UseNpgsql(trainingConn, npgsql =>
        npgsql.MigrationsAssembly(typeof(TrainingDbContext).Assembly.GetName().Name))
           .AddInterceptors(
               sp.GetRequiredService<AuditSaveChangesInterceptor>(),
               sp.GetRequiredService<TenantIdStampInterceptor>(),
               sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));

builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<TrainingDbContext>());
// PLAN-80 (P-5): the only code that adds a classroom enrollment.
builder.Services.AddScoped<HR.Training.Infrastructure.Services.TrainingEnrollmentService>();
// PLAN-80 (P-8, P-9): the one issuing code for both paths, the holder's name from HR.Core (hr-core.lookup), and the public lookup.
builder.Services.AddHrCoreLookupClient(builder.Configuration);
builder.Services.AddScoped<HR.Training.Infrastructure.Services.TrainingCertificateService>();
builder.Services.AddScoped<HR.Training.Infrastructure.Services.TrainingCertificatePublicLookup>();
builder.Services.AddServiceMassTransit(builder.Configuration,
    configureOutbox: x => x.AddPostgresOutbox<TrainingDbContext>(consumerOutbox: true),
    consumerAssembly: typeof(EmployeeCreatedConsumer).Assembly);
builder.Services.AddHrFileReferenceClient(builder.Configuration);
builder.Services.AddModuleAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddHrManagementAuthorizationPolicies();
builder.Services.AddHrServiceHealthChecks<TrainingDbContext>(builder.Configuration);

// PLAN-69 (P-5): the agencies this service knows (KnownTenants), the registry its system work loops over.
builder.Services.AddKnownTenants<TrainingDbContext>();

var app = builder.Build();
app.UseHrProductionMiddleware(app.Configuration);

await app.Services.TryMigrateAsync<TrainingDbContext>();
var seedProfile = SeedProfileResolver.Resolve(app.Configuration, app.Environment);
// PLAN-38 (D-38-6): HR.Training has no reference seed; the e-learning sample catalogue and the demo data are optional
// (warning, except in the Acceptance profile).
var seeds = new SeedRunner("HR.Training", seedProfile, app.Environment, app.Configuration, app.Logger);
if (seedProfile != SeedProfile.None)
{
    using var scope = app.Services.CreateScope();
    var trainingDb = scope.ServiceProvider.GetRequiredService<TrainingDbContext>();
    if (seedProfile == SeedProfile.Acceptance)
    {
        await seeds.RunOptionalAsync("acceptance", () => AcceptanceTrainingSeeder.SeedAsync(trainingDb));
    }
    else
    {
        await seeds.RunOptionalAsync("demo", async () =>
        {
            // PLAN-69 (P-6): the demo profile's seeds write the national tenant's rows (AcceptanceSeedExecution.TenantId) inside it.
            using var national = TenantIdFlow.Enter(TenantDefaults.DefaultTenantId);
            await ELearningSeeder.SeedAsync(trainingDb);
            await DemoTrainingSeeder.SeedAsync(trainingDb);
        });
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
    pattern: "{controller=TrainingEnrollments}/{action=Index}/{id?}");

app.MapHrHealthChecks();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapHrOpenTelemetryEndpoints();

app.Run();
