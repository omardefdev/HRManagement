using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81 (P-10) over HTTP, on PostgreSQL: the twelve forms of the archive save what they offer, say what is missing beside its field, and take
/// nothing they do not offer — four of them had refused every post, silently, because the bound entity's own item was «required».
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081ArchiveHttpTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly string Clean = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("arc081"u8));

    private readonly FakeHrCoreLookupClient _lookup = new();
    private readonly ConcurrentQueue<Guid> _released = new();
    private int _numbers;

    private static async Task<Dictionary<Type, Guid>> SeedAsync(ArchiveDbContext db, Guid unit)
    {
        var employee = new EmployeeOrgUnitSnapshot { EmployeeId = Guid.NewGuid(), TenantId = Tenant, PrimaryOrgUnitId = unit };
        var item = new ArchiveItem
        {
            TenantId = Tenant,
            Title = "إجازة معتمدة",
            ReferenceNumber = $"ARC-{Guid.NewGuid():N}"[..16],
            EmployeeId = employee.EmployeeId,
            OrgUnitId = unit,
            Format = ArchiveFormat.Digital
        };
        var records = new List<BaseEntity>
        {
            item,
            new PhysicalFileRecord { TenantId = Tenant, ArchiveItemId = item.Id, BoxNumber = "1" },
            new DigitalFileRecord { TenantId = Tenant, ArchiveItemId = item.Id, FileId = Guid.NewGuid() },
            new LoanRecord { TenantId = Tenant, ArchiveItemId = item.Id, Borrower = "قسم", LoanDate = DateTime.UtcNow.AddDays(-20), DueDate = DateTime.UtcNow.AddDays(-5), Status = LoanStatus.OnLoan },
            new ArchiveIndexEntry { TenantId = Tenant, ArchiveItemId = item.Id, Keywords = "إجازة" },
            new CustodyEvent { TenantId = Tenant, ArchiveItemId = item.Id, Action = "Ingested", EvidenceRef = item.ReferenceNumber, OccurredAt = DateTime.UtcNow },
        };
        db.EmployeeOrgUnitSnapshots.Add(employee);
        db.AddRange(records);
        await db.SaveChangesAsync();
        var result = records.ToDictionary(r => r.GetType(), r => r.Id);
        result[typeof(EmployeeOrgUnitSnapshot)] = employee.EmployeeId;
        return result;
    }

    private Task<Iam052PgServiceHost<Records.Archive.Web.Controllers.ArchiveItemsController, ArchiveDbContext>> HostAsync() =>
        Iam052PgServiceHost<Records.Archive.Web.Controllers.ArchiveItemsController, ArchiveDbContext>.StartAsync(
            fixture, "ArchiveDb", new OrgScopeKeyRegistry("records-archive"),
            HrManagementRoles.RecordsArchive, $"{HrManagementRoles.RecordsArchive},{HrManagementRoles.FileStorage}",
            "/ArchiveItems/Create", SeedAsync,
            services =>
            {
                services.RemoveAll<ICodeGenerationClient>();
                services.AddSingleton<ICodeGenerationClient>(new FakeCodeGenerationClient
                {
                    GenerateHandler = _ => new CodeGenerationResult { Code = $"ARC-GEN-2026-{Interlocked.Increment(ref _numbers):D5}" }
                });
                services.RemoveAll<IHrCoreLookupClient>();
                services.AddSingleton<IHrCoreLookupClient>(_lookup);
                var store = new Mock<IFileReferenceReader>();
                store.Setup(s => s.RegisterAndReadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new FileReferenceAnswer(4096, Clean, "Clean"));
                services.RemoveAll<IFileReferenceReader>();
                services.AddSingleton(store.Object);
                var references = new Mock<IFileReferenceClient>();
                references.Setup(r => r.ReleaseReferenceAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .Callback<Guid, string, CancellationToken>((file, _, _) => _released.Enqueue(file)).Returns(Task.CompletedTask);
                services.RemoveAll<IFileReferenceClient>();
                services.AddSingleton(references.Object);
            },
            new Dictionary<string, string?> { ["Seed:Profile"] = "None" });

    private static async Task<string> PageAsync(HttpClient client, string page)
    {
        using var response = await client.GetAsync(page);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{page}: {(int)response.StatusCode}");
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>The form's page, then a post of it with these members and no others; the answer's status and text.</summary>
    private static async Task<(HttpStatusCode Status, string Html)> PostAsync(HttpClient client, string page, params (string Name, string? Value)[] members)
    {
        var token = Regex.Match(await PageAsync(client, page), "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var fields = members.Where(m => m.Value is not null).Select(m => new KeyValuePair<string, string>(m.Name, m.Value!))
            .Append(new("__RequestVerificationToken", WebUtility.HtmlDecode(token)));
        using var response = await client.PostAsync(page, new FormUrlEncodedContent(fields));
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    private static async Task SavedAsync(HttpClient client, string page, params (string Name, string? Value)[] members)
    {
        var (status, html) = await PostAsync(client, page, members);
        Assert.True(status == HttpStatusCode.Redirect, $"{page}: {(int)status} " + string.Join(" | ", Regex.Matches(html, "field-validation-error[^>]*>([^<]*)<").Select(m => m.Groups[1].Value)));
    }

    /// <summary>The answer is the form again, with this message in the span of this field.</summary>
    private static async Task RefusedAsync(HttpClient client, string page, string field, string message, params (string Name, string? Value)[] members)
    {
        var (status, html) = await PostAsync(client, page, members);
        Assert.Equal(HttpStatusCode.OK, status);
        var span = Regex.Matches(html, "<span[^>]*field-validation-error[^>]*>[^<]*").Select(m => m.Value).Where(s => s.Contains($"data-valmsg-for=\"{field}\"")).ToList();
        Assert.True(span.Any(s => s.EndsWith(message, StringComparison.Ordinal)), $"{page} {field}: «{message}» is not beside its field: {string.Join(" | ", span)}");
    }

    [SkippableFact]
    public async Task Every_form_saves_what_it_offers_and_nothing_else()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        using var client = host.Central();
        Task<T> Db<T>(Func<ArchiveDbContext, Task<T>> read) => host.WithDbAsync(d => read((ArchiveDbContext)d));
        var employee = Guid.NewGuid();
        _lookup.Know(employee, "موظف", host.OwnUnit);
        var foreignItem = host.Records[typeof(ArchiveItem)].Foreign.ToString();
        var stranger = Guid.NewGuid().ToString();

        await SavedAsync(client, "/DocumentClassifications/Create", ("Code", "PERS"), ("NameAr", "ملفات"), ("RetentionYears", "30"), ("RetentionCode", "hand-made"), ("Id", stranger));
        var recordClass = await Db(db => db.DocumentClassifications.AsNoTracking().SingleAsync(c => c.Code == "PERS"));
        Assert.Null(recordClass.RetentionCode);
        Assert.NotEqual(stranger, recordClass.Id.ToString());
        await SavedAsync(client, $"/DocumentClassifications/Edit/{recordClass.Id}", ("Code", "PERS"), ("NameAr", "ملفات الموظفين"), ("RetentionYears", "35"));

        await SavedAsync(client, "/ArchiveItems/Create", ("Title", "إضبارة"), ("ClassificationId", recordClass.Id.ToString()), ("Format", "Physical"), ("EmployeeId", employee.ToString()),
            ("Id", stranger), ("RetentionPeriodYears", "1"), ("SourceType", "hire"), ("SourceId", stranger), ("IsOnLegalHold", "true"), ("CompletenessAttestation", "x"), ("DisposeApprovedAt", "2026-01-01"));
        var item = await Db(db => db.ArchiveItems.AsNoTracking().SingleAsync(i => i.Title == "إضبارة"));
        Assert.Equal(("ARC-GEN-2026-00001", 35, employee, host.OwnUnit), (item.ReferenceNumber, item.RetentionPeriodYears!.Value, item.EmployeeId!.Value, item.OrgUnitId!.Value));
        Assert.True(item is { SourceType: null, SourceId: null, IsOnLegalHold: false, CompletenessAttestation: null, DisposeApprovedAt: null });
        Assert.NotEqual(stranger, item.Id.ToString());
        await SavedAsync(client, "/ArchiveItems/Create", ("Title", "ملف قديم"), ("ReferenceNumber", "قديم/12"), ("ClassificationId", recordClass.Id.ToString()), ("Format", "Digital"));
        await SavedAsync(client, $"/ArchiveItems/Edit/{item.Id}", ("Title", "إضبارة موظف"), ("ReferenceNumber", item.ReferenceNumber), ("ClassificationId", recordClass.Id.ToString()), ("Format", "Digital"),
            ("EmployeeId", stranger), ("RetentionPeriodYears", "1"), ("IsOnLegalHold", "true"));
        var edited = await Db(db => db.ArchiveItems.AsNoTracking().SingleAsync(i => i.Id == item.Id));
        Assert.Equal(("إضبارة موظف", ArchiveFormat.Digital, employee, 35, false), (edited.Title, edited.Format, edited.EmployeeId!.Value, edited.RetentionPeriodYears!.Value, edited.IsOnLegalHold));

        var of = ("ArchiveItemId", (string?)item.Id.ToString());
        var elsewhere = ("ArchiveItemId", (string?)foreignItem);
        await SavedAsync(client, "/PhysicalFileRecords/Create", of, ("BoxNumber", "12"), ("PageCount", "40"));
        var paper = await Db(db => db.PhysicalFileRecords.AsNoTracking().SingleAsync(f => f.ArchiveItemId == item.Id));
        await SavedAsync(client, $"/PhysicalFileRecords/Edit/{paper.Id}", ("BoxNumber", "13"), elsewhere);
        Assert.Equal(("13", item.Id), await Db(async db => await db.PhysicalFileRecords.Where(f => f.Id == paper.Id).Select(f => new { f.BoxNumber, f.ArchiveItemId }).SingleAsync() is var f ? (f.BoxNumber!, f.ArchiveItemId) : default));

        await SavedAsync(client, "/LoanRecords/Create", of, ("Borrower", "القانونية"), ("LoanDate", "2027-03-01"), ("DueDate", "2099-03-10"), ("Status", "Returned"));
        var loan = await Db(db => db.LoanRecords.AsNoTracking().SingleAsync(l => l.ArchiveItemId == item.Id));
        Assert.Equal((LoanStatus.OnLoan, new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc)), (loan.Status, loan.LoanDate));
        await SavedAsync(client, $"/LoanRecords/Edit/{loan.Id}", ("Borrower", "الرقابة"), ("LoanDate", "2027-03-01"), ("DueDate", "2099-03-10"), ("ReturnedDate", "2027-03-05"), elsewhere);
        Assert.Equal(("الرقابة", LoanStatus.Returned, item.Id), await Db(async db => await db.LoanRecords.SingleAsync(l => l.Id == loan.Id) is var l ? (l.Borrower, l.Status, l.ArchiveItemId) : default));

        await SavedAsync(client, "/ArchiveIndexEntries/Create", of, ("Keywords", "تعيين 2026"));
        var entry = await Db(db => db.ArchiveIndexEntries.AsNoTracking().SingleAsync(e => e.ArchiveItemId == item.Id));
        await SavedAsync(client, $"/ArchiveIndexEntries/Edit/{entry.Id}", ("Keywords", "تعيين"), ("Summary", "ملخص"), elsewhere);
        Assert.Equal(("ملخص", item.Id), await Db(async db => await db.ArchiveIndexEntries.SingleAsync(e => e.Id == entry.Id) is var e ? (e.Summary!, e.ArchiveItemId) : default));

        var (firstFile, secondFile) = (Guid.NewGuid(), Guid.NewGuid());
        await SavedAsync(client, "/DigitalFileRecords/Create", of, ("FileId", firstFile.ToString()), ("FileSizeBytes", "1"), ("Checksum", "typed-by-hand"));
        var digital = await Db(db => db.DigitalFileRecords.AsNoTracking().SingleAsync(f => f.ArchiveItemId == item.Id));
        Assert.Equal((firstFile, 4096L, Clean), (digital.FileId!.Value, digital.FileSizeBytes!.Value, digital.Checksum!));
        await SavedAsync(client, $"/DigitalFileRecords/Edit/{digital.Id}", ("FileId", secondFile.ToString()), ("Checksum", "typed-by-hand"), elsewhere);
        Assert.Equal((secondFile, Clean, item.Id), await Db(async db => await db.DigitalFileRecords.SingleAsync(f => f.Id == digital.Id) is var f ? (f.FileId!.Value, f.Checksum!, f.ArchiveItemId) : default));
        Assert.Equal([firstFile], _released);
    }

    [SkippableFact]
    public async Task What_is_missing_is_said_beside_its_field_and_the_upload_box_is_for_who_may_upload()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        using var client = host.Central();
        var item = host.Records[typeof(ArchiveItem)].Own;
        await RefusedAsync(client, "/DocumentClassifications/Create", "Code", "الرمز مطلوب");
        await SavedAsync(client, "/DocumentClassifications/Create", ("Code", "BARE"), ("NameAr", "بلا مدة"));
        await RefusedAsync(client, "/DocumentClassifications/Create", "Code", "هذا الرمز مستعمل في تصنيف آخر.", ("Code", "BARE"), ("NameAr", "آخر"));
        var bare = await host.WithDbAsync(d => ((ArchiveDbContext)d).DocumentClassifications.Where(c => c.Code == "BARE").Select(c => c.Id).SingleAsync());
        var reference = await host.WithDbAsync(d => ((ArchiveDbContext)d).ArchiveItems.Where(i => i.Id == item).Select(i => i.ReferenceNumber).SingleAsync());

        await RefusedAsync(client, "/ArchiveItems/Create", "Title", "العنوان مطلوب", ("ClassificationId", bare.ToString()), ("Format", "Physical"));
        await RefusedAsync(client, "/ArchiveItems/Create", "ClassificationId", "التصنيف مطلوب", ("Title", "ع"), ("Format", "Physical"));
        await RefusedAsync(client, "/ArchiveItems/Create", "ClassificationId", ArchiveManualItems.ClassWithoutPlanMessage, ("Title", "ع"), ("Format", "Digital"), ("ClassificationId", bare.ToString()));
        await RefusedAsync(client, "/ArchiveItems/Create", "ReferenceNumber", ArchiveManualItems.ReferenceTakenMessage, ("Title", "ع"), ("Format", "Physical"), ("ClassificationId", bare.ToString()), ("ReferenceNumber", reference));
        await RefusedAsync(client, "/ArchiveItems/Create", "EmployeeId", ArchiveManualItems.EmployeeUnknownMessage, ("Title", "ع"), ("Format", "Physical"), ("ClassificationId", bare.ToString()), ("EmployeeId", Guid.NewGuid().ToString()));
        Assert.Equal(0, _numbers);
        foreach (var page in new[] { "/PhysicalFileRecords/Create", "/LoanRecords/Create", "/ArchiveIndexEntries/Create", "/DigitalFileRecords/Create" })
            await RefusedAsync(client, page, "ArchiveItemId", "عنصر الأرشيف مطلوب");
        await RefusedAsync(client, "/LoanRecords/Create", "Borrower", "المستعير مطلوب", ("ArchiveItemId", item.ToString()));
        await RefusedAsync(client, "/ArchiveIndexEntries/Create", "Keywords", "اكتب كلمات مفتاحية أو ملخصاً", ("ArchiveItemId", item.ToString()));
        await RefusedAsync(client, "/DigitalFileRecords/Create", "FileId", ArchiveDigitalFiles.FileRequiredMessage, ("ArchiveItemId", item.ToString()));

        // Without the file store's role there is no box, only whom to ask; a post without the box is refused.
        using var reader = host.CentralAs(HrManagementRoles.RecordsArchive);
        var html = WebUtility.HtmlDecode(await PageAsync(reader, $"/DigitalFileRecords/Create?archiveItemId={item}"));
        Assert.DoesNotContain("data-file-upload-widget", html);
        Assert.Contains("رفع الملفات لمن يحمل صلاحية «مخزن الملفات»", html);
        Assert.Contains("data-file-upload-widget", await PageAsync(client, "/DigitalFileRecords/Create"));
        await RefusedAsync(reader, "/DigitalFileRecords/Create", "FileId", "رفع الملفات لمن يحمل صلاحية «مخزن الملفات». اطلب الرفع من زميل يحملها أو من مدير النظام.",
            ("ArchiveItemId", item.ToString()), ("FileId", Guid.NewGuid().ToString()));
        Assert.Equal(2, await host.WithDbAsync(d => ((ArchiveDbContext)d).DigitalFileRecords.CountAsync()));
    }
}
