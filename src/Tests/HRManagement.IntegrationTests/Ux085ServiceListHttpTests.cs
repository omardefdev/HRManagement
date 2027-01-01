using System.Net;
using System.Net.Http.Headers;
using Compliance.Domain.Entities;
using Compliance.Infrastructure.Data;
using Dev.Analytics.Domain.Entities;
using Dev.Analytics.Infrastructure.Data;
using HR.Training.Domain.Entities;
using HR.Training.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Integration;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace HRManagement.IntegrationTests;

/// <summary>PLAN-85 (P-11): the forms of four services whose drop-downs are read whole now, opened on PostgreSQL: each list names its rows.</summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Ux085ServiceListHttpTests(PostgreSqlFixture postgres)
{
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly DateTime Today = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Opens each page as the role and checks that it names what it must.</summary>
    private async Task OpenAsync<TEntry, TContext>(string connection, string roles, object[] rows, params (string Url, string[] Names)[] pages)
        where TEntry : class
        where TContext : DbContext
    {
        var cs = await postgres.CreateDatabaseAsync(TestDatabaseNames.Unique($"ux085_{typeof(TContext).Name.ToLowerInvariant()}_", 50));
        var options = ((DbContextOptionsBuilder)new DbContextOptionsBuilder<TContext>())
            .UseNpgsql(cs, n => n.MigrationsAssembly(typeof(TContext).Assembly.GetName().Name)).Options;
        TenantIdFlow.Set(Tenant);
        try
        {
            await using var db = (TContext)Activator.CreateInstance(typeof(TContext), options, null)!;
            await db.Database.MigrateAsync();
            db.AddRange(rows);
            await db.SaveChangesAsync();
        }
        finally
        {
            TenantIdFlow.Set(null);
        }

        var settings = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{connection}"] = cs,
            ["Database:RunMigrationsAtStartup"] = "false",
            ["Seed:Profile"] = "None",
            ["HrAuth:BehindGateway"] = "true",
            ["Keycloak:Authority"] = "http://localhost:8080/realms/hrmanagement",
            ["HrGateway:InternalBaseUrl"] = "http://localhost:5200",
            ["Integration:FileStorageBaseUrl"] = "http://localhost:56129",
            ["Integration:HrCoreBaseUrl"] = "http://localhost:5101"
        };
        await using var host = new WebApplicationFactory<TEntry>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Development);
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddIntegrationTestAuthentication();
            });
        });
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "test");
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, Tenant.ToString("D"));
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, Guid.NewGuid().ToString("D"));
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, roles);

        foreach (var (url, names) in pages)
        {
            using var answer = await client.GetAsync(url);
            var page = WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync());
            Assert.True(answer.StatusCode == HttpStatusCode.OK, $"{url}: {(int)answer.StatusCode}\n{page[..Math.Min(page.Length, 2_000)]}");
            foreach (var name in names)
                Assert.True(page.Contains($">{name}</option>", StringComparison.Ordinal), $"{url} does not offer «{name}»");
        }
    }

    [SkippableFact]
    public async Task Compliance_offers_its_findings_complaints_and_inquiries()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var open = new Complaint { TenantId = Tenant, FiledBy = "x", Subject = "شكوى قائمة", FiledAt = Today };
        var cancelled = new Complaint { TenantId = Tenant, FiledBy = "x", Subject = "شكوى ملغاة", FiledAt = Today, IsCancelled = true };
        var finding = new AuditFinding { TenantId = Tenant, Description = "ملاحظة 85" };
        var recommendation = new ComplianceRecommendation { TenantId = Tenant, Finding = finding, RecommendedAction = "x" };
        var action = new DisciplinaryAction { TenantId = Tenant, EmployeeId = Guid.NewGuid(), ComplaintId = cancelled.Id };
        await OpenAsync<global::Compliance.Web.Controllers.DisciplinaryInquiriesController, ComplianceDbContext>(
            "ComplianceDb", $"{HrManagementRoles.Admin},{HrManagementRoles.Compliance},{HrManagementRoles.ErInvestigator}",
            [open, cancelled, finding, recommendation, action],
            ("/ComplianceRecommendations/Create", ["ملاحظة 85"]),
            ($"/ComplianceRecommendations/Edit/{recommendation.Id:D}", ["ملاحظة 85"]),
            ("/DisciplinaryInquiries/Create", ["شكوى قائمة"]),
            ("/DisciplinaryActions/Create", ["شكوى قائمة"]),
            // The complaint the record names stays in its list though it was cancelled.
            ($"/DisciplinaryActions/Edit/{action.Id:D}", ["شكوى قائمة", "شكوى ملغاة"]));
    }

    [SkippableFact]
    public async Task Training_offers_its_providers_courses_and_plans()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var archived = new TrainingProvider { TenantId = Tenant, Name = "جهة مؤرشفة", ArchivedAt = Today };
        var course = new TrainingCourse { TenantId = Tenant, Code = "C85", TitleAr = "دورة 85", ProviderId = archived.Id };
        await OpenAsync<global::HR.Training.Web.Controllers.TrainingCoursesController, TrainingDbContext>(
            "TrainingDb", $"{HrManagementRoles.Admin},{HrManagementRoles.HrTraining}",
            [new TrainingProvider { TenantId = Tenant, Name = "جهة قائمة" }, archived, course, new TrainingPlan { TenantId = Tenant, Year = 2031 }],
            ("/TrainingCourses/Create", ["جهة قائمة"]),
            ($"/TrainingCourses/Edit/{course.Id:D}", ["جهة قائمة", "جهة مؤرشفة"]),
            ("/TrainingEnrollments/Create", ["دورة 85"]),
            ("/TrainingNominations/Create", ["دورة 85", "2031"]));
    }

    [SkippableFact]
    public async Task Cards_offer_their_designs_and_analytics_its_models()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var design = new CardDesign { TenantId = Tenant, Name = "تصميم 85" };
        var request = new CardRequest { TenantId = Tenant, EmployeeId = Guid.NewGuid(), Status = CardRequestStatus.Approved };
        var card = new IssuedCard { TenantId = Tenant, EmployeeId = Guid.NewGuid(), CardDesign = design, SerialNumber = "N-85", IssuedAt = Today };
        await OpenAsync<IDCard.Web.Controllers.CardRequestsController, IDCardDbContext>(
            "IDCardDb", $"{HrManagementRoles.Admin},{HrManagementRoles.IdCard}", [design, request, card],
            ($"/CardRequests/Details/{request.Id:D}", ["تصميم 85"]),
            ($"/IssuedCards/Edit/{card.Id:D}", ["تصميم 85"]),
            ("/AccessPermissions/Create", []));

        var model = new ReadModel { TenantId = Tenant, Name = "نموذج 85" };
        var schedule = new DataRefreshSchedule { TenantId = Tenant, TargetReadModelId = model.Id };
        await OpenAsync<DevAnalyticsWebProgram, AnalyticsDbContext>(
            "AnalyticsDb", $"{HrManagementRoles.Admin},{HrManagementRoles.DevAnalytics}", [model, schedule],
            ("/DataRefreshSchedules/Create", ["نموذج 85"]),
            ($"/DataRefreshSchedules/Edit/{schedule.Id:D}", ["نموذج 85"]),
            ("/Dashboards", []));
    }
}
