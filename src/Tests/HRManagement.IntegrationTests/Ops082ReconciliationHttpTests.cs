using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using HR.Core.Domain.Entities;
using HRManagement.SharedKernel.Enums;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Imports;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Seeding;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-82 (P-11, P-12): the reconciliation page, its document and the signature, on HR.Core.Web itself and PostgreSQL, for made-up batches; and
/// the default agency's name, which is the deployment's. The two services are answered here.
/// </summary>
[Collection("PostgreSql")]
public sealed partial class Ops082ReconciliationHttpTests(PostgreSqlFixture postgres)
{
    private const string AgencyName = "جهة الاختبار الثانية والثمانون";
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly Guid Uploader = Guid.Parse("82000000-0000-4000-8000-0000000000d1");
    private static readonly Guid Director = Guid.Parse("82000000-0000-4000-8000-0000000000d2");

    /// <summary>The two services: they hold everybody except whom a test names, and may keep silent.</summary>
    private sealed class Services : IAgencyPresenceClient
    {
        public HashSet<Guid> WithoutPay { get; } = [];
        public HashSet<Guid> WithoutBalance { get; } = [];
        public bool ContractsSilent { get; set; }
        public int LargestQuestion { get; private set; }

        public Task<PayrollPresence?> AskPayrollAsync(AgencyPresenceQuestion question, CancellationToken ct)
        {
            LargestQuestion = Math.Max(LargestQuestion, question.EmployeeIds.Count);
            return Task.FromResult<PayrollPresence?>(new PayrollPresence(
                [], [.. question.EmployeeIds.Where(WithoutPay.Contains)], question.EmployeeIds.Count, 0, question.UnitIds.Count, []));
        }

        public Task<ContractsPresence?> AskContractsAsync(AgencyPresenceQuestion question, CancellationToken ct) => Task.FromResult(ContractsSilent
            ? null
            : new ContractsPresence([], [.. question.EmployeeIds.Where(WithoutBalance.Contains)], question.UnitIds.Count, []));
    }

    private readonly Services _services = new();

    private WebApplicationFactory<HRCoreWebProgram> Host(string connection, string? agencyName) =>
        new WebApplicationFactory<HRCoreWebProgram>().WithWebHostBuilder(builder =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["Database:RunMigrationsAtStartup"] = "false",
                ["ConnectionStrings:HRCoreDb"] = connection,
                ["Seed:Profile"] = "None",
                ["HrAuth:BehindGateway"] = "true",
                ["Keycloak:Authority"] = "http://localhost:8080/realms/hrmanagement",
                ["HrGateway:InternalBaseUrl"] = "http://localhost:5200",
                ["Integration:FileStorageBaseUrl"] = "http://localhost:56129",
                ["Organization:Name"] = agencyName
            };
            builder.UseEnvironment(Environments.Development);
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddIntegrationTestAuthentication();
                services.RemoveAll<IAgencyPresenceClient>();
                services.AddSingleton<IAgencyPresenceClient>(_services);
            });
        });

    private static async Task<T> WithDbAsync<T>(WebApplicationFactory<HRCoreWebProgram> host, Func<HRCoreDbContext, Task<T>> work)
    {
        using (TenantIdFlow.Enter(Tenant))
        {
            await using var scope = host.Services.CreateAsyncScope();
            return await work(scope.ServiceProvider.GetRequiredService<HRCoreDbContext>());
        }
    }

    private static HttpClient As(WebApplicationFactory<HRCoreWebProgram> host, Guid user, params string[] roles)
    {
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "test");
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, Tenant.ToString("D"));
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, user.ToString("D"));
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, string.Join(',', roles));
        return client;
    }

    /// <summary>A batch a day old: one new unit, <paramref name="people"/> new employees and one refused row.</summary>
    private static Task<(Guid Batch, Guid First)> BatchAsync(
        WebApplicationFactory<HRCoreWebProgram> host, int number, ImportBatchStatus status = ImportBatchStatus.Applied, int people = 2) =>
        WithDbAsync(host, async db =>
        {
            var batch = new ImportBatch
            {
                TenantId = Tenant,
                Kind = ImportBatchKind.UnitsAndEmployees,
                Number = number,
                FileName = "agency.xlsx",
                FileSize = 1,
                FileSha256 = $"{number:D4}" + new string('c', 60),
                Status = status,
                UploadedBy = Uploader,
                UploadedByName = "رافع الاختبار",
                AppliedBy = Director,
                AppliedByName = "مطبّق الاختبار",
                ApplyStartedAt = DateTime.UtcNow.AddDays(-1),
                EndedAt = DateTime.UtcNow.AddDays(-1),
                LastMovedAt = DateTime.UtcNow
            };
            var first = new Employee
            {
                TenantId = Tenant,
                FirstName = "سامر",
                LastName = $"المطابقة {number}",
                FullName = $"سامر المطابقة {number}",
                NationalId = $"0{number:D10}",
                BirthDate = new DateTime(1980, 3, 15, 0, 0, 0, DateTimeKind.Utc),
                HireDate = new DateTime(2010, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                Gender = Gender.Male
            };
            db.AddRange(batch, first);
            db.Add(new ImportRow { TenantId = Tenant, BatchId = batch.Id, Part = ImportRowPart.Units, Number = 2, Result = ImportRowResult.Made, SubjectId = Guid.NewGuid() });
            db.AddRange(Enumerable.Range(0, people).Select(i => new ImportRow
            {
                TenantId = Tenant,
                BatchId = batch.Id,
                Part = ImportRowPart.Employees,
                Number = i + 2,
                Result = ImportRowResult.Made,
                SubjectId = i == 0 ? first.Id : Guid.NewGuid()
            }));
            db.Add(new ImportRow { TenantId = Tenant, BatchId = batch.Id, Part = ImportRowPart.Employees, Number = people + 2, Result = ImportRowResult.Refused });
            await db.SaveChangesAsync();
            return (batch.Id, first.Id);
        });

    private static async Task<string> PageAsync(HttpClient client, Guid batch) =>
        WebUtility.HtmlDecode(await client.GetStringAsync($"/DataImport/Reconciliation/{batch:D}"));

    /// <summary>The signature as the page's form sends it; <paramref name="mark"/> replaces the page's own mark.</summary>
    private static async Task<(HttpStatusCode Status, string Body)> SignAsync(HttpClient client, Guid batch, string? note, string? mark = null, string? page = null)
    {
        page ??= await PageAsync(client, batch);
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await TokenAsync(client, page),
            ["mark"] = mark ?? MarkPattern().Match(page).Groups[1].Value,
            ["note"] = note ?? string.Empty
        };
        using var answer = await client.PostAsync($"/DataImport/Sign/{batch:D}", new FormUrlEncodedContent(form));
        return (answer.StatusCode, WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync()));
    }

    /// <summary>The page's own token, or the upload page's for a page that offers no form.</summary>
    private static async Task<string> TokenAsync(HttpClient client, string page) =>
        TokenPattern().Match(page) is { Success: true } own
            ? own.Groups[1].Value
            : WebUtility.HtmlDecode(TokenPattern().Match(await client.GetStringAsync("/DataImport")).Groups[1].Value);

    private static Task<List<AgencyImportSignature>> SignaturesAsync(WebApplicationFactory<HRCoreWebProgram> host, Guid batch) =>
        WithDbAsync(host, db => db.AgencyImportSignatures.AsNoTracking().Where(s => s.BatchId == batch).ToListAsync());

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_director_signs_once_what_the_page_shows_and_the_page_keeps_those_numbers()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Pol047Pg.MigratedAsync(postgres, "ops082sign");
        var app = await Pol047Pg.ForcedAppAsync(postgres, admin);
        await Pol047Pg.ApplyNationalSharedReadAsync(admin);
        await using var host = Host(app, AgencyName);
        using var director = As(host, Director, HrManagementRoles.HrManagementApprover);
        using var uploader = As(host, Uploader, HrManagementRoles.HrManagementApprover);
        using var clerk = As(host, Guid.NewGuid(), HrManagementRoles.HrCore);

        // ---- An applied batch with a new employee who has no pay: the number is a link, the person is named, the note is due.
        var (batch, first) = await BatchAsync(host, 1);
        _services.WithoutPay.Add(first);
        var page = await PageAsync(director, batch);
        Assert.Contains("data-reconciliation=\"unmatched\"", page);
        Assert.Contains("سامر المطابقة 1", page);
        Assert.Contains($"/DataImport/Details/{batch:D}?Part=Employees&Result=Refused", page);
        Assert.Contains("أوقّع المطابقة", page);
        Assert.Contains(AgencyName, page);

        // Nobody but the director signs: not the uploader, though he holds the role, and not a clerk.
        Assert.Contains(AgencyReconciliations.OwnFile, await PageAsync(uploader, batch));
        var (ownStatus, own) = await SignAsync(uploader, batch, "ملاحظة", MarkPattern().Match(page).Groups[1].Value);
        Assert.Equal(HttpStatusCode.OK, ownStatus);
        Assert.Contains(AgencyReconciliations.OwnFile, own);
        using (var refused = await clerk.PostAsync($"/DataImport/Sign/{batch:D}", new FormUrlEncodedContent([])))
            Assert.Contains(refused.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.Redirect, HttpStatusCode.BadRequest });

        // Without the note, with a note too long, and on numbers that have changed: refused, and what was typed stays.
        Assert.Contains(AgencyReconciliations.NoteNeeded, (await SignAsync(director, batch, " ")).Body);
        var tooLong = new string('ن', AgencyImportSignature.NoteMaxLength + 1);
        Assert.Contains(AgencyReconciliations.NoteTooLong, (await SignAsync(director, batch, tooLong)).Body);
        _services.WithoutBalance.Add(first);
        var changed = (await SignAsync(director, batch, "راتبه في ملف لاحق", page: page)).Body;
        Assert.Contains(AgencyReconciliations.Changed, changed);
        Assert.Contains("راتبه في ملف لاحق", changed);
        _services.WithoutBalance.Clear();

        // A silent service: no judgement and no signature.
        _services.ContractsSilent = true;
        var silent = await PageAsync(director, batch);
        Assert.Contains("لم تُجب: عقود الموارد البشرية", silent);
        Assert.DoesNotContain("أوقّع المطابقة", silent);
        Assert.Contains("لم تُجب عقود الموارد البشرية", (await SignAsync(director, batch, "ملاحظة", page: page)).Body);
        _services.ContractsSilent = false;
        Assert.Empty(await SignaturesAsync(host, batch));

        // Two signatures of one moment: one is taken.
        var both = await Task.WhenAll(SignAsync(director, batch, "راتبه في ملف لاحق", page: page), SignAsync(director, batch, "راتبه في ملف لاحق", page: page));
        Assert.Single(both, b => b.Status == HttpStatusCode.Redirect);
        var signature = Assert.Single(await SignaturesAsync(host, batch));
        Assert.Equal((Director, "مدير الموارد البشرية", false, "راتبه في ملف لاحق"), (signature.SignedBy, signature.SignerRole, signature.Matched, signature.Note));
        Assert.DoesNotContain("0000000001", signature.Numbers);

        // From then on the page shows what was signed, whatever the services receive, and offers no second signature.
        _services.WithoutPay.Clear();
        var signed = await PageAsync(director, batch);
        Assert.Contains("data-reconciliation=\"unmatched\" data-reconciliation-signed=\"true\"", signed);
        Assert.DoesNotContain("أوقّع المطابقة", signed);
        Assert.Contains(AgencyReconciliations.SignedBefore, (await SignAsync(director, batch, "ثانية", page: page)).Body);
        Assert.Single(await SignaturesAsync(host, batch));

        // ---- Everybody received: a match needs no note, and more than five hundred are asked about in parts.
        var (large, _) = await BatchAsync(host, 2, people: 620);
        Assert.Contains("data-reconciliation=\"matched\"", await PageAsync(director, large));
        Assert.Equal(AgencyPresenceQuestion.MaxIds, _services.LargestQuestion);
        Assert.Equal(HttpStatusCode.Redirect, (await SignAsync(director, large, null)).Status);
        Assert.True(Assert.Single(await SignaturesAsync(host, large)).Matched);
        foreach (var id in new[] { batch, large })
        {
            using var pdf = await director.GetAsync($"/DataImport/ReconciliationPdf/{id:D}");
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            Assert.Equal("%PDF", Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(), 0, 4));
        }

        // ---- A batch that was not applied has no reconciliation.
        var (cancelled, _) = await BatchAsync(host, 3, ImportBatchStatus.Cancelled);
        using (var none = await director.GetAsync($"/DataImport/Reconciliation/{cancelled:D}"))
            Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        Assert.Contains(AgencyReconciliations.NotApplied, await SignDirectlyAsync(host, cancelled));

        // ---- The default agency carries the deployment's name at every start, and keeps it when the deployment names none.
        Task<string> NameAsync(WebApplicationFactory<HRCoreWebProgram> of) => WithDbAsync(of, db => db.Tenants.Where(t => t.Id == Tenant).Select(t => t.NameAr).SingleAsync());
        Assert.Equal(AgencyName, await NameAsync(host));
        await using (var renamed = Host(app, "اسم جديد للجهة"))
            Assert.Equal("اسم جديد للجهة", await NameAsync(renamed));
        await using (var unnamed = Host(app, null))
            Assert.Equal("اسم جديد للجهة", await NameAsync(unnamed));
    }

    /// <summary>The refusal of the service itself, for a batch whose page does not open.</summary>
    private static async Task<string> SignDirectlyAsync(WebApplicationFactory<HRCoreWebProgram> host, Guid id)
    {
        using (TenantIdFlow.Enter(Tenant))
        {
            await using var scope = host.Services.CreateAsyncScope();
            var batch = await scope.ServiceProvider.GetRequiredService<HRCoreDbContext>().ImportBatches.AsNoTracking().SingleAsync(b => b.Id == id);
            return (await scope.ServiceProvider.GetRequiredService<AgencyReconciliations>()
                .SignAsync(batch, new ImportActor(Director, null), "مدير الموارد البشرية", null, null, default))!.Text;
        }
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    [GeneratedRegex("name=\"mark\" value=\"([^\"]+)\"")]
    private static partial Regex MarkPattern();
}
