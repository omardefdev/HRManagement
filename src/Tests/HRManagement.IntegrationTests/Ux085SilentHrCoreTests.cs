using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Admin.Logistics.Infrastructure.Data;
using Auth.Directory.Infrastructure.Data;
using Compliance.Infrastructure.Data;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Integration;
using IT.Infra.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Payroll.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-6): HR.Core does not answer. Every service that asks it about a picked value refuses to save, names the field and says to try
/// again; the same post is saved once HR.Core answers. Each service runs its own host with its own client; only the far end is the test's.
/// (HR.Movements': <c>Ux085MovementFormHttpTests</c>.)
/// </summary>
public sealed partial class Ux085SilentHrCoreTests
{
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly DateTime Day = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    // One internal EF provider for these hosts: EF throws past twenty in one process.
    private static readonly IServiceProvider InMemoryEf = new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();

    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();

    /// <summary>HR.Core's far end: nothing but 503, or an answer that knows every employee and unit it is asked about.</summary>
    private sealed class HrCore : HttpMessageHandler
    {
        public bool Answers { get; set; }

        /// <summary>The questions of picked values that reached it.</summary>
        public int Asked { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var byIds = request.RequestUri!.AbsolutePath.EndsWith("/by-ids", StringComparison.Ordinal);
            var body = byIds ? JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement : default;
            if (byIds && body.TryGetProperty("fresh", out var fresh) && fresh.GetBoolean())
                Asked++;
            if (!Answers)
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (!byIds)
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            var items = body.GetProperty("ids").EnumerateArray().Select(id => new { id = id.GetGuid(), label = "اسم", sublabel = (string?)null, inService = true });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { items, hasMore = false }), System.Text.Encoding.UTF8, "application/json")
            };
        }

        // The factory's clients share it.
        protected override void Dispose(bool disposing) { }
    }

    private sealed class NoToken : IServiceTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("none");
    }

    /// <summary>
    /// Posts the form while HR.Core is silent, then once it answers. <paramref name="stored"/> is what the post would change; the page that
    /// shows the refusal is the answer itself, or the one it leads to.
    /// </summary>
    private static async Task RefusedThenSavedAsync<TEntry, TContext>(
        string connection, string roles, object? row, string formPage, string action, Dictionary<string, string> fields, string fieldName,
        Func<TContext, Task<string>> stored)
        where TEntry : class
        where TContext : DbContext
    {
        var hrCore = new HrCore();
        var database = $"ux085-{typeof(TContext).Name}-{Guid.NewGuid():N}";
        var settings = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{connection}"] = "Host=127.0.0.1;Port=1;Database=x;Username=x",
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
                services.RemoveAll<DbContextOptions<TContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<TContext>>();
                services.AddDbContext<TContext>((sp, o) => o
                    .UseInMemoryDatabase(database)
                    .UseInternalServiceProvider(InMemoryEf)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                    .AddInterceptors(sp.GetRequiredService<HRManagement.ServiceDefaults.TenantIdStampInterceptor>()));
                services.RemoveAll<IServiceTokenProvider>();
                services.AddSingleton<IServiceTokenProvider, NoToken>();
                services.ConfigureHttpClientDefaults(c => c.ConfigurePrimaryHttpMessageHandler(() => hrCore));
            });
        });

        async Task<T> DbAsync<T>(Func<TContext, Task<T>> work)
        {
            using var inside = HRManagement.ServiceDefaults.TenantIdFlow.Enter(Tenant);
            await using var scope = host.Services.CreateAsyncScope();
            return await work(scope.ServiceProvider.GetRequiredService<TContext>());
        }

        if (row is not null)
            await DbAsync(db => { db.Add(row); return db.SaveChangesAsync(); });
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "test");
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, Tenant.ToString("D"));
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, Guid.NewGuid().ToString("D"));
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, roles);

        async Task<string> PostAsync()
        {
            fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(await client.GetStringAsync(formPage)).Groups[1].Value);
            using var answer = await client.PostAsync(action, new FormUrlEncodedContent(fields));
            var page = answer.StatusCode == HttpStatusCode.Redirect
                ? await client.GetStringAsync(answer.Headers.Location)
                : await answer.Content.ReadAsStringAsync();
            Assert.True(answer.StatusCode is HttpStatusCode.OK or HttpStatusCode.Redirect, $"{action}: {(int)answer.StatusCode}\n{page[..Math.Min(page.Length, 2_000)]}");
            return WebUtility.HtmlDecode(page);
        }

        var before = await DbAsync(stored);
        var refused = await PostAsync();
        Assert.Contains(PickedValueFilter.UnavailableMessage(fieldName), refused, StringComparison.Ordinal);
        Assert.Equal(before, await DbAsync(stored));
        Assert.Equal(1, hrCore.Asked);

        hrCore.Answers = true;
        var saved = await PostAsync();
        Assert.DoesNotContain(PickedValueFilter.UnavailableMessage(fieldName), saved, StringComparison.Ordinal);
        Assert.NotEqual(before, await DbAsync(stored));
        // The first silence was not remembered as an answer: HR.Core was asked again.
        Assert.Equal(2, hrCore.Asked);
    }

    private static Dictionary<string, string> Fields(params (string Name, object Value)[] fields) =>
        fields.ToDictionary(f => f.Name, f => f.Value.ToString()!);

    [Fact]
    public async Task Payroll_assigns_no_owner()
    {
        var alert = new Payroll.Domain.Entities.FraudAlert { TenantId = Tenant, EmployeeId = Guid.NewGuid(), RuleId = "R", Category = "C", Severity = "High", DetectedAtUtc = Day };
        await RefusedThenSavedAsync<Payroll.Web.Controllers.FraudAlertsController, PayrollDbContext>(
            "PayrollDb", $"{HrManagementRoles.Payroll},{HrManagementRoles.PayrollProcessor}", alert,
            $"/FraudAlerts/Details/{alert.Id:D}", $"/FraudAlerts/Assign/{alert.Id:D}", Fields(("ownerId", Guid.NewGuid())), "المسؤول عن المتابعة",
            async db => $"{(await db.FraudAlerts.AsNoTracking().SingleAsync()).OwnerId}");
    }

    [Fact]
    public async Task Logistics_changes_no_receipt()
    {
        var receipt = new Admin.Logistics.Domain.Entities.ReceiptRecord { TenantId = Tenant, ItemsReceived = "ورق" };
        await RefusedThenSavedAsync<Admin.Logistics.Web.Controllers.ReceiptRecordsController, AdminLogisticsDbContext>(
            "AdminDb", HrManagementRoles.AdminLogistics, receipt,
            $"/ReceiptRecords/Edit/{receipt.Id:D}", $"/ReceiptRecords/Edit/{receipt.Id:D}",
            Fields(("Id", receipt.Id), ("ReceivedBy", Guid.NewGuid()), ("ItemsReceived", "ورق")), "استلم بواسطة",
            async db => $"{(await db.ReceiptRecords.AsNoTracking().SingleAsync()).ReceivedBy}");
    }

    [Fact]
    public async Task It_assigns_no_ticket()
    {
        var ticket = new IT.Infrastructure.Domain.Entities.ITSupportTicket { TenantId = Tenant, IssueSummary = "عطل" };
        await RefusedThenSavedAsync<IT.Infra.Web.Controllers.SupportTicketsController, ITInfraDbContext>(
            "ITInfraDb", HrManagementRoles.ItInfra, ticket,
            $"/SupportTickets/Details/{ticket.Id:D}", $"/SupportTickets/Assign/{ticket.Id:D}", Fields(("assignedTo", Guid.NewGuid())), "المسند إليه",
            async db => $"{(await db.ITSupportTickets.AsNoTracking().SingleAsync()).AssignedTo}");
    }

    [Fact]
    public Task The_directory_adds_no_entry() =>
        RefusedThenSavedAsync<Auth.Directory.Web.Controllers.DirectoryEntriesController, AuthDirectoryDbContext>(
            "AuthDirectoryDb", HrManagementRoles.AuthDirectory, null,
            "/DirectoryEntries/Create", "/DirectoryEntries/Create", Fields(("EmployeeId", Guid.NewGuid()), ("DisplayName", "مدخل")), "الموظف",
            async db => $"{await db.DirectoryEntries.CountAsync()}");

    [Fact]
    public async Task Compliance_changes_no_legal_case()
    {
        var legalCase = new Compliance.Domain.Entities.LegalCase { TenantId = Tenant, CaseNumber = "L-85", Subject = "قضية" };
        await RefusedThenSavedAsync<Compliance.Web.Controllers.LegalCasesController, ComplianceDbContext>(
            "ComplianceDb", HrManagementRoles.Compliance, legalCase,
            $"/LegalCases/Edit/{legalCase.Id:D}", $"/LegalCases/Edit/{legalCase.Id:D}", Fields(("Subject", "قضية"), ("AssignedTo", Guid.NewGuid())), "مسند إلى",
            async db => $"{(await db.LegalCases.AsNoTracking().SingleAsync()).AssignedTo}");
    }

    [Fact]
    public Task Contracts_records_no_commencement() =>
        RefusedThenSavedAsync<HR.Contracts.Web.Controllers.CommencementRecordsController, ContractsDbContext>(
            "ContractsDb", HrManagementRoles.HrContracts, null,
            "/CommencementRecords/Create", "/CommencementRecords/Create", Fields(("EmployeeId", Guid.NewGuid()), ("StartDate", "2026-03-01")), "الموظف",
            async db => $"{await db.CommencementRecords.CountAsync()}");
}
