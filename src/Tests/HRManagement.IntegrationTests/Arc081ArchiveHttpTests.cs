using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Exports;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.ExportJobs;
using Records.Archive.Infrastructure.OrgScope;
using Records.Archive.Infrastructure.Services;
using Xunit.Abstractions;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81 (P-10) over HTTP, on PostgreSQL: the twelve forms of the archive save what they offer, say what is missing beside its field, and take
/// nothing they do not offer — four of them had refused every post, silently, because the bound entity's own item was «required».
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081ArchiveHttpTests(PostgreSqlFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly string Clean = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("arc081"u8));

    private readonly FakeHrCoreLookupClient _lookup = new();
    private readonly ConcurrentQueue<Guid> _released = new();
    private readonly Arc081Artifacts _artifacts = new();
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

    /// <summary>The restricted user is acc-a-archive-br1 (P-11), the central one acc-a-archive.</summary>
    private Task<Iam052PgServiceHost<Records.Archive.Web.Controllers.ArchiveItemsController, ArchiveDbContext>> HostAsync() =>
        Iam052PgServiceHost<Records.Archive.Web.Controllers.ArchiveItemsController, ArchiveDbContext>.StartAsync(
            fixture, "ArchiveDb", ArchiveOrgScopeKeys.Registry,
            $"{HrManagementRoles.BranchManager},{HrManagementRoles.RecordsArchive},{HrManagementRoles.FileStorage}",
            $"{HrManagementRoles.RecordsArchive},{HrManagementRoles.FileStorage}",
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
                services.RemoveAll<IExportArtifactStore>();
                services.AddSingleton<IExportArtifactStore>(_artifacts);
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
    public async Task Another_branchs_record_is_404_on_every_action_and_no_list_shows_one()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        var outcome = await Iam052ScopeHttp.RunAsync(host);
        foreach (var line in outcome.Exercised)
            output.WriteLine("ok   " + line);
        foreach (var line in outcome.Skipped)
            output.WriteLine("skip " + line);
        Assert.Empty(host.Registry.Keys.Keys.Where(t => !host.Records.ContainsKey(t)).Select(t => t.Name));
        Assert.True(outcome.Offenders.Count == 0, string.Join("\n", outcome.Offenders));
        foreach (var controller in new[] { "ArchiveItemsController", "DigitalFileRecordsController", "PhysicalFileRecordsController", "LoanRecordsController", "ArchiveIndexEntriesController" })
            Assert.Contains(outcome.Exercised, line => line.StartsWith(controller + ".", StringComparison.Ordinal));
    }

    [SkippableFact]
    public async Task A_branch_clerk_archives_for_his_branch_only_and_the_central_items_and_classes_are_not_his()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        using var branch = host.Restricted();
        using var central = host.Central();
        Task<T> Db<T>(Func<ArchiveDbContext, Task<T>> read) => host.WithDbAsync(d => read((ArchiveDbContext)d));
        var recordClass = new DocumentClassification { TenantId = Tenant, Code = "PERS", NameAr = "ملفات", RetentionYears = 30 };
        var agencys = new ArchiveItem { TenantId = Tenant, Title = "ملف شكوى", ReferenceNumber = "ARC-CENTRAL-1" };
        var unplaced = new ArchiveItem { TenantId = Tenant, Title = "موظف بلا وحدة", ReferenceNumber = "ARC-CENTRAL-2", EmployeeId = Guid.NewGuid() };
        await Db(async db =>
        {
            db.AddRange(recordClass, agencys, unplaced);
            db.EmployeeOrgUnitSnapshots.Add(new EmployeeOrgUnitSnapshot { EmployeeId = unplaced.EmployeeId.Value, TenantId = Tenant });
            return await db.SaveChangesAsync();
        });

        // The classes are central: refused to him, and no link leads there. An item of nobody, or of an employee with no unit, is central too.
        Assert.Equal(HttpStatusCode.Forbidden, (await branch.GetAsync("/DocumentClassifications")).StatusCode);
        var his = await PageAsync(branch, "/ArchiveItems");
        Assert.DoesNotContain("/DocumentClassifications", his);
        var all = await PageAsync(central, "/ArchiveItems");
        Assert.Contains("/DocumentClassifications", all);
        foreach (var item in new[] { agencys, unplaced })
        {
            Assert.DoesNotContain(item.Id.ToString(), his);
            Assert.Contains(item.Id.ToString(), all);
            Assert.Equal(HttpStatusCode.NotFound, (await branch.GetAsync($"/ArchiveItems/Details/{item.Id}")).StatusCode);
        }

        // His new item names an employee of his branch: nobody is a message; another branch's, met or not yet met, or unknown is 404.
        (string, string?)[] Form(Guid? employee) => [("Title", "إضبارة فرع"), ("Format", "Physical"), ("ClassificationId", recordClass.Id.ToString()), ("EmployeeId", employee?.ToString())];
        await RefusedAsync(branch, "/ArchiveItems/Create", "EmployeeId", "اختر موظفاً من فرعك", Form(null));
        var (his1, foreign) = (Guid.NewGuid(), Guid.NewGuid());
        _lookup.Know(his1, "موظف", host.OwnUnit);
        _lookup.Know(foreign, "موظف", host.ForeignUnit);
        foreach (var outside in new[] { host.Records[typeof(EmployeeOrgUnitSnapshot)].Foreign, foreign, Guid.NewGuid(), unplaced.EmployeeId.Value })
            Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(branch, "/ArchiveItems/Create", Form(outside))).Status);
        Assert.Equal(0, _numbers);
        Assert.False(await Db(db => db.EmployeeOrgUnitSnapshots.AnyAsync(s => s.EmployeeId == foreign)));
        await SavedAsync(branch, "/ArchiveItems/Create", Form(his1));
        var made = await Db(db => db.ArchiveItems.AsNoTracking().SingleAsync(i => i.Title == "إضبارة فرع"));
        Assert.Equal((his1, host.OwnUnit), (made.EmployeeId!.Value, made.OrgUnitId!.Value));

        // The button marks the overdue loans he sees.
        var (ownLoan, foreignLoan) = host.Records[typeof(LoanRecord)];
        Task<LoanStatus> StateAsync(Guid loan) => Db(db => db.LoanRecords.Where(l => l.Id == loan).Select(l => l.Status).SingleAsync());
        var token = Regex.Match(await PageAsync(branch, "/LoanRecords"), "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        using (var marked = await branch.PostAsync("/LoanRecords/OverdueLoanCheck", new FormUrlEncodedContent([new("__RequestVerificationToken", token)])))
            Assert.Equal(HttpStatusCode.Redirect, marked.StatusCode);
        Assert.Equal((LoanStatus.Overdue, LoanStatus.OnLoan), (await StateAsync(ownLoan), await StateAsync(foreignLoan)));

        // A transfer moves the reach; the unit the item was archived under stays.
        await Db(db => db.EmployeeOrgUnitSnapshots.Where(s => s.EmployeeId == his1).ExecuteUpdateAsync(s => s.SetProperty(e => e.PrimaryOrgUnitId, host.ForeignUnit)));
        Assert.Equal(HttpStatusCode.NotFound, (await branch.GetAsync($"/ArchiveItems/Details/{made.Id}")).StatusCode);
        Assert.Equal(host.OwnUnit, await Db(db => db.ArchiveItems.Where(i => i.Id == made.Id).Select(i => i.OrgUnitId!.Value).SingleAsync()));
    }

    private static int Total(string html) => int.Parse(Regex.Match(html, "data-archive-total[^>]*>(\\d+)<").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

    private static List<string> Listed(string html) => Regex.Matches(html, "data-archive-item=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

    [SkippableFact]
    public async Task The_archive_is_searched_and_paged_without_a_ceiling_and_a_branch_clerk_counts_his_branch_alone()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        using var central = host.Central();
        using var branch = host.Restricted();
        var (own, foreign) = host.Records[typeof(EmployeeOrgUnitSnapshot)];
        var personnel = new DocumentClassification { TenantId = Tenant, Code = "PERS", NameAr = "ملفات الموظفين", RetentionYears = 30 };
        var start = new DateTime(2020, 1, 1, 9, 0, 0, DateTimeKind.Utc);
        var items = Enumerable.Range(1, 130).Select(n => new ArchiveItem
        {
            TenantId = Tenant,
            Title = $"قرار اعتماد إجازة — {n}",
            ReferenceNumber = $"ARC-LEAVE-2020-{n:D5}",
            EmployeeId = n % 2 == 0 ? own : foreign,
            ClassificationId = n % 4 == 0 ? personnel.Id : null,
            SourceType = "leave-approval",
            SourceId = Guid.NewGuid(),
            CreatedAt = start.AddDays(n)
        }).ToList();
        await host.WithDbAsync(async db =>
        {
            db.Add(personnel);
            db.AddRange(items);
            db.Add(new ArchiveIndexEntry { TenantId = Tenant, ArchiveItemId = items[1].Id, Keywords = "كلمة نادرة", Summary = "Rare Summary" });
            return await db.SaveChangesAsync();
        });
        string First(HttpClient _) => items[0].Id.ToString();

        // 132 items (two of the seed): the oldest is on the last page, and its reference finds it alone, in any letter case.
        var page = await PageAsync(central, "/ArchiveItems");
        Assert.Equal((132, 25), (Total(page), Listed(page).Count));
        Assert.DoesNotContain(First(central), page);
        Assert.Contains(First(central), await PageAsync(central, "/ArchiveItems?page=6"));
        Assert.Equal([First(central)], Listed(await PageAsync(central, "/ArchiveItems?SearchTerm=arc-leave-2020-00001")));
        Assert.Equal([items[1].Id.ToString()], Listed(await PageAsync(central, "/ArchiveItems?SearchTerm=" + Uri.EscapeDataString("نادرة"))));
        Assert.Equal([items[1].Id.ToString()], Listed(await PageAsync(central, "/ArchiveItems?SearchTerm=rare")));
        Assert.Equal(0, Total(await PageAsync(central, "/ArchiveItems?SearchTerm=%25")));

        // The filters stay in the pages' links.
        var filtered = WebUtility.HtmlDecode(await PageAsync(central, $"/ArchiveItems?SourceType=leave-approval&EmployeeId={own}&State=Kept"));
        Assert.Equal(65, Total(filtered));
        var next = Regex.Match(filtered, "hr-pagination-next\" href=\"([^\"]+)\"").Groups[1].Value;
        Assert.Contains("SourceType=leave-approval", next);
        Assert.Contains($"EmployeeId={own}", next);
        Assert.Equal((65, 25), (Total(await PageAsync(central, next)), Listed(await PageAsync(central, next)).Count));

        // The employee's file: all his items, newest first, with a count per class.
        var file = WebUtility.HtmlDecode(await PageAsync(central, $"/ArchiveItems/EmployeeFile?employeeId={own}"));
        Assert.Equal(66, Total(file));
        Assert.Contains(">ملفات الموظفين: 32<", file);
        Assert.Contains(">بلا تصنيف: 34<", file);
        Assert.Equal(items[129].Id.ToString(), Listed(file)[1]);

        // A branch clerk: his branch's items, totals, file and picker alone.
        var his = await PageAsync(branch, "/ArchiveItems");
        Assert.Equal(66, Total(his));
        Assert.Equal(0, Total(await PageAsync(branch, "/ArchiveItems?SearchTerm=ARC-LEAVE-2020-00001")));
        Assert.Equal(HttpStatusCode.NotFound, (await branch.GetAsync($"/ArchiveItems?EmployeeId={foreign}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await branch.GetAsync($"/ArchiveItems/EmployeeFile?employeeId={foreign}")).StatusCode);
        foreach (var (client, expected) in new[] { (central, 1), (branch, 0) })
        {
            using var found = System.Text.Json.JsonDocument.Parse(await PageAsync(client, "/api/lookup/archive-items?q=arc-leave-2020-00001"));
            Assert.Equal(expected, found.RootElement.GetProperty("items").GetArrayLength());
            Assert.False(found.RootElement.GetProperty("hasMore").GetBoolean());
            if (expected == 1)
                Assert.Equal((First(central), "ARC-LEAVE-2020-00001", items[0].Title), (found.RootElement.GetProperty("items")[0].GetProperty("id").GetString(),
                    found.RootElement.GetProperty("items")[0].GetProperty("label").GetString(), found.RootElement.GetProperty("items")[0].GetProperty("sublabel").GetString()));
        }

        using (var all = System.Text.Json.JsonDocument.Parse(await PageAsync(central, "/api/lookup/archive-items?pageSize=500")))
            Assert.Equal((50, true), (all.RootElement.GetProperty("items").GetArrayLength(), all.RootElement.GetProperty("hasMore").GetBoolean()));
    }

    [SkippableFact]
    public async Task An_items_page_shows_all_it_holds_and_its_four_buttons_return_to_it()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        using var client = host.Central();
        var item = host.Records[typeof(ArchiveItem)].Own;
        var employee = host.Records[typeof(EmployeeOrgUnitSnapshot)].Own;
        await host.WithDbAsync(async db =>
        {
            var kept = await db.Set<ArchiveItem>().SingleAsync(i => i.Id == item);
            var decisions = new DocumentClassification { TenantId = Tenant, Code = "ADM", NameAr = "قرارات إدارية", RetentionYears = 10 };
            db.Add(decisions);
            kept.ClassificationId = decisions.Id;
            kept.SourceType = "leave-approval";
            kept.SourceId = Guid.NewGuid();
            db.Add(new CustodyEvent { TenantId = Tenant, ArchiveItemId = item, Action = "SomethingNew", EvidenceRef = "raw:evidence", OccurredAt = DateTime.UtcNow });
            db.AddRange(ArchiveChecklistDefaults.CreateFor(item));
            return await db.SaveChangesAsync();
        });

        // Each button opens its form with the item fixed, and the saved form is back on the item's page.
        var details = $"/ArchiveItems/Details/{item}";
        var page = await PageAsync(client, details);
        async Task ByButtonAsync(string controller, params (string, string?)[] members)
        {
            var form = $"/{controller}/Create?archiveItemId={item}";
            Assert.Contains($"href=\"{form}\"", page);
            var html = await PageAsync(client, form);
            Assert.Contains("name=\"fromItem\" value=\"true\"", html);
            Assert.DoesNotContain("data-hr-picker=\"archive-item\"", html);
            var token = WebUtility.HtmlDecode(Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            var fields = members.Append(("ArchiveItemId", item.ToString())).Append(("fromItem", "true")).Append(("__RequestVerificationToken", token))
                .Select(m => new KeyValuePair<string, string>(m.Item1, m.Item2!));
            using var saved = await client.PostAsync($"/{controller}/Create", new FormUrlEncodedContent(fields));
            Assert.Equal((HttpStatusCode.Redirect, details), (saved.StatusCode, saved.Headers.Location?.ToString()));
        }

        await ByButtonAsync("DigitalFileRecords", ("FileId", Guid.NewGuid().ToString()));
        await ByButtonAsync("PhysicalFileRecords", ("BoxNumber", "صندوق 77"));
        await ByButtonAsync("ArchiveIndexEntries", ("Keywords", "كلمة جديدة"));
        await ByButtonAsync("LoanRecords", ("Borrower", "الشؤون القانونية"), ("LoanDate", "2027-01-02"), ("DueDate", "2099-01-02"));
        Assert.Contains("data-hr-picker=\"archive-item\"", await PageAsync(client, "/LoanRecords/Create"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/LoanRecords/Create?archiveItemId={Guid.NewGuid()}")).StatusCode);

        page = WebUtility.HtmlDecode(await PageAsync(client, details));
        foreach (var shown in new[]
                 {
                     "قرارات إدارية", "اعتماد إجازة", $"data-hr-employee-id=\"{employee}\"", "معار", Clean, "صندوق 77", "كلمة جديدة", "الشؤون القانونية",
                     "أُدخل إلى الأرشيف", "أُضيف ملف رقمي", ArchiveCustodyActions.OtherAr, "مُدخَل"
                 })
            Assert.Contains(shown, page);
        // An action this release does not know is named, not printed; nor is a technical evidence.
        Assert.DoesNotContain(">SomethingNew<", page);
        Assert.DoesNotContain("raw:evidence", page);
        // A reason longer than its evidence holds is refused with a message, and nothing is held; as long as it holds is kept.
        var csrf = WebUtility.HtmlDecode(Regex.Match(page, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        async Task<string> HoldAsync(int length)
        {
            using var answer = await client.PostAsync("/ArchiveItems/PlaceLegalHold",
                new FormUrlEncodedContent([new("id", item.ToString()), new("reason", new string('س', length)), new("__RequestVerificationToken", csrf)]));
            Assert.Equal((HttpStatusCode.Redirect, details), (answer.StatusCode, answer.Headers.Location?.ToString()));
            return WebUtility.HtmlDecode(await PageAsync(client, details));
        }

        Task<bool> HeldAsync() => host.WithDbAsync(db => db.Set<ArchiveItem>().Where(i => i.Id == item).Select(i => i.IsOnLegalHold).SingleAsync());
        Assert.Contains(ArchiveEvidenceRules.TooLongMessage, await HoldAsync(ArchiveEvidenceRules.EvidenceMaxLength + 1));
        Assert.False(await HeldAsync());
        Assert.DoesNotContain(ArchiveEvidenceRules.TooLongMessage, await HoldAsync(ArchiveEvidenceRules.EvidenceMaxLength));
        Assert.True(await HeldAsync());
        // A value the filter cannot read is said, not passed over.
        const string unread = "قيمة في التصفية غير صالحة";
        Assert.Contains(unread, WebUtility.HtmlDecode(await PageAsync(client, "/ArchiveItems?From=nonsense")));
        Assert.DoesNotContain(unread, WebUtility.HtmlDecode(await PageAsync(client, "/ArchiveItems?From=2020-01-01")));
        // Every list of the module opens, a page at a time.
        foreach (var list in new[] { "LoanRecords", "PhysicalFileRecords", "DigitalFileRecords", "ArchiveIndexEntries", "DocumentClassifications" })
            Assert.DoesNotContain("لا توجد", await PageAsync(client, "/" + list));
    }

    [SkippableFact]
    public async Task An_item_with_no_employee_is_linked_by_two_people_and_by_no_one_alone()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        var (maker, checker) = (Guid.NewGuid(), Guid.NewGuid());
        const string roles = HrManagementRoles.RecordsArchive;
        using var asks = host.CentralAs(maker, roles);
        using var decides = host.CentralAs(checker, roles);
        using var other = host.CentralAs(Guid.NewGuid(), roles);
        using var branch = host.Restricted();
        Task<T> Db<T>(Func<ArchiveDbContext, Task<T>> read) => host.WithDbAsync(d => read((ArchiveDbContext)d));
        var employee = Guid.NewGuid();
        _lookup.Know(employee, "موظف", host.OwnUnit);
        ArchiveItem Of(string reference, string? type, string? place) => new()
        {
            TenantId = Tenant,
            Title = "ملف " + reference,
            ReferenceNumber = reference,
            SourceType = type,
            SourceId = type is null ? null : Guid.NewGuid(),
            StorageLocation = place
        };
        var leave = Of("ARC-OLD-1", "leave-approval", "HRContracts/LeaveApprovals");
        var unknown = Of("ARC-OLD-2", null, "HRContracts/Separations");
        var complaint = Of("ARC-OLD-3", "complaint", "Compliance/Complaints");
        var shelf = Of("ARC-OLD-4", null, "رف 9");
        await Db(async db =>
        {
            db.AddRange(leave, unknown, complaint, shelf);
            return await db.SaveChangesAsync();
        });

        // The list: what an event's item lacks. A complaint names no employee, and a shelf's old file is nobody's question; the page of each takes a request.
        Assert.Equal(new[] { leave.Id, unknown.Id }.Select(i => i.ToString()).Order(), Listed(await PageAsync(asks, "/ArchiveEmployeeLinks")).Order());
        foreach (var page in new[] { "/ArchiveEmployeeLinks", "/ArchiveEmployeeLinks/Pending", $"/ArchiveEmployeeLinks/Create?archiveItemId={leave.Id}" })
            Assert.Equal(HttpStatusCode.Forbidden, (await branch.GetAsync(page)).StatusCode);
        Assert.DoesNotContain("/ArchiveEmployeeLinks", await PageAsync(branch, "/ArchiveItems"));
        Assert.Contains($"/ArchiveEmployeeLinks/Create?archiveItemId={shelf.Id}", await PageAsync(asks, $"/ArchiveItems/Details/{shelf.Id}"));

        // A request: the employee and the reason; one open at a time, whoever asks, and none for an item that has its employee.
        (string, string?)[] Form(Guid item, Guid? who, string? why) => [("ArchiveItemId", item.ToString()), ("EmployeeId", who?.ToString()), ("Reason", why)];
        string Page(Guid item) => $"/ArchiveEmployeeLinks/Create?archiveItemId={item}";
        await RefusedAsync(asks, Page(leave.Id), "EmployeeId", "الموظف مطلوب", Form(leave.Id, null, "السجل الورقي"));
        await RefusedAsync(asks, Page(leave.Id), "Reason", ArchiveEmployeeLinks.ReasonRequiredMessage, Form(leave.Id, employee, null));
        await RefusedAsync(asks, Page(leave.Id), "EmployeeId", ArchiveManualItems.EmployeeUnknownMessage, Form(leave.Id, Guid.NewGuid(), "السجل الورقي"));
        await SavedAsync(asks, Page(leave.Id), Form(leave.Id, employee, "السجل الورقي"));
        Assert.Contains(ArchiveEmployeeLinks.AlreadyAskedMessage, (await PostAsync(other, Page(leave.Id), Form(leave.Id, employee, "أنا أيضاً"))).Html);
        var linked = host.Records[typeof(ArchiveItem)].Own;
        Assert.Contains(ArchiveEmployeeLinks.HasEmployeeMessage, (await PostAsync(asks, Page(linked), Form(linked, employee, "خطأ"))).Html);
        Assert.Equal(1, await Db(db => db.ArchiveEmployeeLinkRequests.CountAsync()));
        var request = await Db(db => db.ArchiveEmployeeLinkRequests.Select(r => r.Id).SingleAsync());

        async Task DecideAsync(HttpClient who, bool approve, string? note = null)
        {
            var token = WebUtility.HtmlDecode(Regex.Match(await PageAsync(who, "/ArchiveItems/Create"), "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            using var answer = await who.PostAsync($"/ArchiveEmployeeLinks/Decide/{request}", new FormUrlEncodedContent(
                [new("approve", approve ? "true" : "false"), new("note", note ?? string.Empty), new("__RequestVerificationToken", token)]));
            Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        }

        Task<ArchiveEmployeeLinkStatus> StatusAsync() => Db(db => db.ArchiveEmployeeLinkRequests.Where(r => r.Id == request).Select(r => r.Status).SingleAsync());
        Task<ArchiveItem> ItemAsync(Guid id) => Db(db => db.ArchiveItems.AsNoTracking().SingleAsync(i => i.Id == id));

        // Who asked sees no button, and his post decides nothing; a refusal without a note neither.
        Assert.DoesNotContain("name=\"approve\"", await PageAsync(asks, "/ArchiveEmployeeLinks/Pending"));
        Assert.Contains("name=\"approve\"", await PageAsync(decides, "/ArchiveEmployeeLinks/Pending"));
        await DecideAsync(asks, approve: true);
        await DecideAsync(asks, approve: false, "أسحبه");
        await DecideAsync(decides, approve: false);
        Assert.Equal((ArchiveEmployeeLinkStatus.Pending, null), (await StatusAsync(), (await ItemAsync(leave.Id)).EmployeeId));

        // Refused with a note: the row stays, the item is unchanged, and it may be asked again.
        await DecideAsync(decides, approve: false, "السجل لموظف آخر");
        Assert.Equal((ArchiveEmployeeLinkStatus.Rejected, null), (await StatusAsync(), (await ItemAsync(leave.Id)).EmployeeId));
        await SavedAsync(asks, Page(leave.Id), Form(leave.Id, employee, "قرار الإجازة المرفق"));
        request = await Db(db => db.ArchiveEmployeeLinkRequests.Where(r => r.Status == ArchiveEmployeeLinkStatus.Pending).Select(r => r.Id).SingleAsync());

        // Two people decide at once, one yes and one no: one decision, and the item says the same as the request.
        await Task.WhenAll(DecideAsync(decides, approve: true), DecideAsync(other, approve: false, "لا"));
        var item = await ItemAsync(leave.Id);
        var custody = await Db(db => db.CustodyEvents.AsNoTracking().Where(c => c.ArchiveItemId == leave.Id).ToListAsync());
        if (await StatusAsync() == ArchiveEmployeeLinkStatus.Rejected)
        {
            Assert.Null(item.EmployeeId);
            Assert.Empty(custody);
            await SavedAsync(asks, Page(leave.Id), Form(leave.Id, employee, "مرة أخرى"));
            request = await Db(db => db.ArchiveEmployeeLinkRequests.Where(r => r.Status == ArchiveEmployeeLinkStatus.Pending).Select(r => r.Id).SingleAsync());
            await DecideAsync(decides, approve: true);
            item = await ItemAsync(leave.Id);
            custody = await Db(db => db.CustodyEvents.AsNoTracking().Where(c => c.ArchiveItemId == leave.Id).ToListAsync());
        }

        Assert.Equal((employee, host.OwnUnit), (item.EmployeeId!.Value, item.OrgUnitId!.Value));
        var written = Assert.Single(custody);
        Assert.Equal((ArchiveCustodyActions.EmployeeLinked, checker, maker), (written.Action, written.ActorUserId!.Value, ArchiveCustodyActions.RequesterOf(written)!.Value));
        var shown = WebUtility.HtmlDecode(await PageAsync(asks, $"/ArchiveItems/Details/{leave.Id}"));
        Assert.Contains("رُبط بموظف", shown);
        Assert.Contains($"data-hr-user-id=\"{maker}\"", shown);
        Assert.Contains($"data-hr-user-id=\"{checker}\"", shown);
        // It is his branch's from now on, and the list no longer names it.
        Assert.Equal(HttpStatusCode.OK, (await branch.GetAsync($"/ArchiveItems/Details/{leave.Id}")).StatusCode);
        Assert.Equal([unknown.Id.ToString()], Listed(await PageAsync(asks, "/ArchiveEmployeeLinks")));

        // An item that gained its employee while a request waited is not relinked.
        await SavedAsync(asks, Page(unknown.Id), Form(unknown.Id, employee, "السجل"));
        request = await Db(db => db.ArchiveEmployeeLinkRequests.Where(r => r.Status == ArchiveEmployeeLinkStatus.Pending).Select(r => r.Id).SingleAsync());
        var foreign = host.Records[typeof(EmployeeOrgUnitSnapshot)].Foreign;
        await Db(db => db.ArchiveItems.Where(i => i.Id == unknown.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.EmployeeId, foreign)));
        await DecideAsync(decides, approve: true);
        Assert.Equal((ArchiveEmployeeLinkStatus.Pending, foreign), (await StatusAsync(), (await ItemAsync(unknown.Id)).EmployeeId!.Value));
        await DecideAsync(decides, approve: false, "عُرف موظفه");
        Assert.Equal(ArchiveEmployeeLinkStatus.Rejected, await StatusAsync());
    }

    [SkippableFact]
    public async Task The_inventory_is_asked_for_on_the_page_or_by_a_call_and_is_the_requesters_alone()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await HostAsync();
        using var central = host.Central();
        using var branch = host.Restricted();
        using var colleague = host.CentralAs(Guid.NewGuid(), HrManagementRoles.RecordsArchive);
        var (own, foreign) = host.Records[typeof(EmployeeOrgUnitSnapshot)];
        _lookup.Know(own, "سعاد", host.OwnUnit, "فرع أول").Know(foreign, "زياد", host.ForeignUnit, "فرع ثانٍ");
        Task<T> Db<T>(Func<ArchiveDbContext, Task<T>> read) => host.WithDbAsync(d => read((ArchiveDbContext)d));
        var references = await Db(db => db.ArchiveItems.ToDictionaryAsync(i => i.EmployeeId!.Value, i => i.ReferenceNumber));

        // The button of a page posts the list's filters and lands on the user's jobs.
        async Task<HttpResponseMessage> SendAsync(HttpClient client, string page, string url, params (string Name, string Value)[] members)
        {
            var token = WebUtility.HtmlDecode(Regex.Match(await PageAsync(client, page), "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            return await client.PostAsync(url, new FormUrlEncodedContent(members.Append(("__RequestVerificationToken", token)).Select(m => new KeyValuePair<string, string>(m.Item1, m.Item2))));
        }

        async Task<Guid> ByButtonAsync(HttpClient client, string page)
        {
            var html = await PageAsync(client, page);
            var form = Regex.Match(html, "<form[^>]*action=\"/exports/inventory\".*?</form>", RegexOptions.Singleline).Value;
            static string Attribute(string tag, string name) => WebUtility.HtmlDecode(Regex.Match(tag, $" {name}=\"([^\"]*)\"").Groups[1].Value);
            var fields = Regex.Matches(form, "<input[^>]*>").Select(m => new KeyValuePair<string, string>(Attribute(m.Value, "name"), Attribute(m.Value, "value"))).ToList();
            using var answer = await client.PostAsync("/exports/inventory", new FormUrlEncodedContent(fields));
            Assert.Equal((HttpStatusCode.Redirect, "/export-jobs"), (answer.StatusCode, answer.Headers.Location?.ToString()));
            return await Db(db => db.ExportJobs.OrderByDescending(j => j.CreatedAt).Select(j => j.Id).FirstAsync());
        }

        // The bus runs a consumer inside its outbox's transaction; the job is seen by others all the same, before that transaction ends.
        async Task RunAsync(Guid job)
        {
            await using var scope = host.Host.Services.CreateAsyncScope();
            using var agency = TenantIdFlow.Enter(Tenant);
            await using var outbox = await scope.ServiceProvider.GetRequiredService<ArchiveDbContext>().Database.BeginTransactionAsync();
            var message = new Mock<IExportJobRequested>();
            message.SetupGet(m => m.JobId).Returns(job);
            message.SetupGet(m => m.ServiceKey).Returns(ArchiveExportJobService.ServiceKey);
            var context = new Mock<MassTransit.ConsumeContext<IExportJobRequested>>();
            context.SetupGet(c => c.Message).Returns(message.Object);
            await ActivatorUtilities.CreateInstance<ExportJobRequestedConsumer>(scope.ServiceProvider).Consume(context.Object);
            await outbox.RollbackAsync();
        }

        var filters = $"/ArchiveItems?SearchTerm=arc&EmployeeId={foreign}&From=2020-01-02&To=2099-12-31&State=OnLoan&Format=Digital";
        Assert.Equal(1, Total(await PageAsync(central, filters)));
        var asked = await ByButtonAsync(central, filters);
        var page = WebUtility.HtmlDecode(await PageAsync(central, "/export-jobs"));
        foreach (var shown in new[] { "قيد الانتظار", "النص: arc", $"data-hr-employee-id=\"{foreign}\"", "أُرشف من: 2020-01-02", "إلغاء الطلب" })
            Assert.Contains(shown, page);
        await RunAsync(asked);
        page = WebUtility.HtmlDecode(await PageAsync(central, "/export-jobs"));
        Assert.Contains($"href=\"/export-jobs/{asked}/download\"", page);
        using (var file = await central.GetAsync($"/export-jobs/{asked}/download"))
        {
            Assert.Equal((HttpStatusCode.OK, "text/csv"), (file.StatusCode, file.Content.Headers.ContentType?.MediaType));
            var lines = Arc081Artifacts.Lines(await file.Content.ReadAsByteArrayAsync());
            Assert.Equal((2, ArchiveInventoryCsv.Header), (lines.Length, lines[0]));
            Assert.StartsWith($"{references[foreign]},إجازة معتمدة,,زياد,فرع ثانٍ,", lines[1]);
        }

        // Another user: no such job, by its state, its file or a cancel, and an empty list.
        foreach (var url in new[] { $"/export-jobs/{asked}", $"/export-jobs/{asked}/download" })
            Assert.Equal(HttpStatusCode.NotFound, (await colleague.GetAsync(url)).StatusCode);
        using (var cancel = await SendAsync(colleague, "/ArchiveItems/Create", $"/export-jobs/{asked}/cancel"))
            Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal(0, Total(await PageAsync(colleague, "/export-jobs")));

        // A call: 202 and the job's id; a branch clerk's holds his branch, and another branch's employee does not exist for him.
        using (var refused = await SendAsync(branch, "/ArchiveItems/Create", "/exports/inventory", ("EmployeeId", foreign.ToString())))
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        using (var refused = await SendAsync(central, "/ArchiveItems/Create", "/exports/inventory", ("From", "غداً")))
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Guid his;
        using (var accepted = await SendAsync(branch, "/ArchiveItems/Create", "/exports/inventory"))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            using var body = System.Text.Json.JsonDocument.Parse(await accepted.Content.ReadAsStringAsync());
            his = body.RootElement.GetProperty("jobId").GetGuid();
        }

        using (var early = await branch.GetAsync($"/export-jobs/{his}/download"))
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        await RunAsync(his);
        using (var status = System.Text.Json.JsonDocument.Parse(await PageAsync(branch, $"/export-jobs/{his}")))
            Assert.Equal((1, true), (status.RootElement.GetProperty("processedCount").GetInt32(), status.RootElement.GetProperty("hasResult").GetBoolean()));
        Assert.Equal([references[own]], Arc081Artifacts.Lines(_artifacts.Files[$"{his:N}/archive-inventory.csv"]).Skip(1).Select(l => l.Split(',')[0]));

        // The employee's file has the button too; a job that waits is cancelled on the page; an expired file is refused and not offered.
        var third = await ByButtonAsync(branch, $"/ArchiveItems/EmployeeFile?employeeId={own}");
        using (var cancel = await SendAsync(branch, "/export-jobs", $"/export-jobs/{third}/cancel", ("fromPage", "true")))
            Assert.Equal(HttpStatusCode.Redirect, cancel.StatusCode);
        await RunAsync(third);
        Assert.Equal(ExportJobStatus.Cancelled, await Db(db => db.ExportJobs.Where(j => j.Id == third).Select(j => j.Status).SingleAsync()));
        var past = DateTime.UtcNow.AddMinutes(-1);
        await Db(db => db.ExportJobs.Where(j => j.Id == his).ExecuteUpdateAsync(s => s.SetProperty(j => j.ExpiresAt, past)));
        Assert.Equal(HttpStatusCode.Gone, (await branch.GetAsync($"/export-jobs/{his}/download")).StatusCode);
        page = WebUtility.HtmlDecode(await PageAsync(branch, "/export-jobs"));
        Assert.DoesNotContain($"/export-jobs/{his}/download", page);
        Assert.Contains("انتهت صلاحية الملف", page);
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
