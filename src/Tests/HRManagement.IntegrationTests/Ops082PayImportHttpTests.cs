using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using HRManagement.Documents.Excel;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Tenancy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Payroll.Application.Features.InboundEvents;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Consumers;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Imports;
using Payroll.Infrastructure.OrgScope;
using PayColumns = HRManagement.Documents.Excel.AgencySheets.Pay;
using PayHost = HRManagement.IntegrationTests.Iam052PgServiceHost<PayrollWebProgram, Payroll.Infrastructure.Data.PayrollDbContext>;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-82 (P-7): a file of salaries and accounts and a bank's file, from the page to the ledger, on Payroll.Web itself and PostgreSQL. HR.Core's
/// list is answered here, and a test runs each step the way its message does.
/// </summary>
[Collection("PostgreSql")]
public sealed partial class Ops082PayImportHttpTests(PostgreSqlFixture postgres)
{
    private const string Letter = "كتاب المصرف 77";
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly Guid Uploader = Guid.Parse("82000000-0000-4000-8000-0000000000c1");
    private static readonly Guid Applier = Guid.Parse("82000000-0000-4000-8000-0000000000c2");
    private static readonly string Processor = $"{HrManagementRoles.Payroll},{HrManagementRoles.PayrollProcessor}";
    private static readonly string Approver = $"{HrManagementRoles.Payroll},{HrManagementRoles.PayrollApprover}";

    /// <summary>HR.Core's employees in service, as a test sets them, two on a page.</summary>
    private sealed class Core : IHrCoreServiceRecordClient
    {
        public List<InServiceEmployee> People { get; } = [];
        public bool Silent { get; set; }

        public Task<ServiceRecordLookup> GetAsync(Guid employeeId, DateOnly? asOf, CancellationToken ct = default) =>
            Task.FromResult(ServiceRecordLookup.Refused("silent"));

        public Task<InServiceLookup> ListInServiceAsync(int skip, int take, CancellationToken ct = default) => Task.FromResult(Silent
            ? InServiceLookup.Refused("silent")
            : new InServiceLookup(new InServiceEmployeesPage([.. People.Skip(skip).Take(take)], People.Count, skip, take), null));
    }

    private sealed class RecordingAudit : ISecurityAuditSink
    {
        public ConcurrentQueue<SecurityAuditPayload> Events { get; } = new();

        public bool TryPublish(SecurityAuditPayload payload)
        {
            Events.Enqueue(payload);
            return true;
        }
    }

    private readonly Core _core = new();
    private readonly RecordingAudit _audit = new();

    private Task<PayHost> StartAsync() => PayHost.StartAsync(
        postgres, "PayrollDb", PayrollOrgScopeKeys.Registry, $"{HrManagementRoles.BranchManager},{Approver}", Processor, "/PayImports", SeedAsync,
        services =>
        {
            services.RemoveAll<IHrCoreServiceRecordClient>();
            services.AddSingleton<IHrCoreServiceRecordClient>(_core);
            services.RemoveAll<ISecurityAuditSink>();
            services.AddSingleton<ISecurityAuditSink>(_audit);
        },
        new Dictionary<string, string?> { ["Seed:Profile"] = "None" });

    /// <summary>One scale of two grades for the agency (the host seeds each branch once).</summary>
    private static async Task<Dictionary<Type, Guid>> SeedAsync(PayrollDbContext db, Guid unit)
    {
        if (!await db.SalaryScales.AnyAsync(s => s.Code == "OPS082"))
        {
            var scale = new SalaryScale { TenantId = Tenant, Code = "OPS082", NameAr = "سلم الاختبار", EffectiveFrom = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
            db.AddRange(scale,
                new PayGrade { TenantId = Tenant, SalaryScale = scale, GradeCode = "Q1", GradeNameAr = "الأولى", BaseSalary = 4500, MinSalary = 4000, MaxSalary = 6000 },
                new PayGrade { TenantId = Tenant, SalaryScale = scale, GradeCode = "Q2", GradeNameAr = "الثانية", BaseSalary = 7000, MinSalary = 6000, MaxSalary = 9000 });
            await db.SaveChangesAsync();
        }

        return [];
    }

    private static string NationalId(int number) => $"0{number:D10}";

    private static string Iban(int number)
    {
        var bban = $"{number:D4}00000000000000OPS082";
        return "SY" + BankAccountNumberValidator.ComputeIbanCheckDigits("SY", bban) + bban;
    }

    private static async Task<T> InHostAsync<T>(PayHost host, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = host.Host.Services.CreateAsyncScope();
        using (TenantIdFlow.Enter(Tenant))
            return await work(scope.ServiceProvider);
    }

    /// <summary>An employee HR.Core has in service. <paramref name="arrived"/>: his creation has reached Payroll, with his unit and his regime.</summary>
    private async Task<Guid> HireAsync(PayHost host, int number, string grade, DateOnly gradeStart, bool arrived = true)
    {
        var id = Guid.NewGuid();
        _core.People.Add(new InServiceEmployee(id, new DateOnly(2015, 1, 1), "Active", ImportNationalId.Hash(NationalId(number)), grade, gradeStart));
        if (arrived)
            await InHostAsync(host, async sp =>
            {
                await sp.GetRequiredService<MediatR.IMediator>().Send(new HandleEmployeeCreatedCommand(id, host.OwnUnit, "LAW_50_2004"));
                return 0;
            });
        return id;
    }

    /// <summary>The template the page gives, with the rows written under its headings.</summary>
    private static async Task<byte[]> FilledAsync(HttpClient client, string page, string sheetName, params string?[][] rows)
    {
        using var template = new MemoryStream(await client.GetByteArrayAsync($"{page}/Template"));
        using var workbook = new XLWorkbook(template);
        var sheet = workbook.Worksheet(sheetName);
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] is { } value)
                    sheet.Cell(r + 2, c + 1).Value = value;
        using var filled = new MemoryStream();
        workbook.SaveAs(filled);
        return filled.ToArray();
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string page, string path, byte[]? file = null, params (string Key, string Value)[] fields)
    {
        var token = WebUtility.HtmlDecode(TokenPattern().Match(await client.GetStringAsync(page)).Groups[1].Value);
        var form = new MultipartFormDataContent { { new StringContent(token), "__RequestVerificationToken" } };
        foreach (var (key, value) in fields)
            form.Add(new StringContent(value), key);
        if (file is not null)
        {
            var content = new ByteArrayContent(file);
            content.Headers.ContentType = new MediaTypeHeaderValue(ExcelTemplateBuilder.ContentType);
            form.Add(content, "file", "file.xlsx");
        }

        return await client.PostAsync(path, form);
    }

    private static async Task<Guid> UploadAsync(HttpClient client, string page, byte[] file, params (string Key, string Value)[] fields)
    {
        using var answer = await PostAsync(client, page, $"{page}/Upload", file, fields);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        var id = answer.Headers.Location!.OriginalString.Split('/')[^1];
        Assert.True(Guid.TryParse(id, out var batch), WebUtility.HtmlDecode(await client.GetStringAsync(page)));
        return batch;
    }

    private static async Task<string> PageAsync(HttpClient client, string path) => WebUtility.HtmlDecode(await client.GetStringAsync(path));

    private static ConsumeContext<IImportStepRequested> Step(string service, Guid batch) => Mock.Of<ConsumeContext<IImportStepRequested>>(
        c => c.Message == Mock.Of<IImportStepRequested>(m => m.ServiceKey == service && m.BatchId == batch));

    /// <summary>The steps of a batch until it waits for a person or has ended.</summary>
    private static async Task<ImportBatch> RunAsync(PayHost host, Guid batch)
    {
        for (var step = 0; step < 20; step++)
        {
            var now = await InHostAsync(host, async sp =>
            {
                // HR.Core's messages reach Payroll's consumer too: it passes over them.
                var consumer = ActivatorUtilities.CreateInstance<ImportStepConsumer>(sp);
                await consumer.Consume(Step("hr-core", batch));
                Assert.Empty(sp.GetRequiredService<PayrollDbContext>().ChangeTracker.Entries());
                await consumer.Consume(Step(ImportStepConsumer.ServiceKey, batch));
                Assert.Empty(sp.GetRequiredService<PayrollDbContext>().ChangeTracker.Entries());
                return await sp.GetRequiredService<PayrollDbContext>().ImportBatches.AsNoTracking().SingleAsync(b => b.Id == batch);
            });
            if (!now.IsMoving || now.Halt is not null)
                return now;
        }

        throw new InvalidOperationException("The steps do not end.");
    }

    private static Task<Dictionary<(int, ImportRowPart), ImportRow>> RowsAsync(PayHost host, Guid batch) => host.WithDbAsync(db =>
        db.Set<ImportRow>().AsNoTracking().Where(r => r.BatchId == batch).ToDictionaryAsync(r => (r.Number, r.Part)));

    private static Task<List<EmployeeBankAccount>> AccountsAsync(PayHost host) => host.WithDbAsync(db =>
        db.Set<EmployeeBankAccount>().AsNoTracking().OrderBy(a => a.AccountNumber).ToListAsync());

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Salaries_and_accounts_come_in_by_two_people_and_a_banks_file_verifies_them_in_one_act()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await StartAsync();
        using var processor = host.CentralAs(Uploader, Processor);
        using var approver = host.CentralAs(Applier, Approver);
        using var uploaderAsApprover = host.CentralAs(Uploader, Approver);
        var first = await HireAsync(host, 1, "Q1", new DateOnly(2021, 5, 12));
        var second = await HireAsync(host, 2, "Q2", new DateOnly(2019, 7, 1));
        var third = await HireAsync(host, 3, "Q1", new DateOnly(2023, 2, 1));

        var file = await FilledAsync(processor, "/PayImports", PayColumns.Sheet.Name,
            [NationalId(1), "Q1", "4500", Iban(1), "مصرف الاختبار", "سامر الأحمد"],
            [NationalId(2), "Q2", "7000.50", Iban(2), "مصرف الاختبار", "ليلى الحسن"],
            // A salary outside its grade, beside an account that is sound: the account still comes in.
            [NationalId(3), "Q1", "9000", Iban(3), "مصرف الاختبار", "رامي العلي"],
            // Nobody of this number is in service yet; and an account an earlier line has.
            [NationalId(4), "Q1", "4600", Iban(1), "مصرف الاختبار", null]);

        // HR.Core silent: the check stops with its sentence, and «متابعة» asks again.
        _core.Silent = true;
        var id = await UploadAsync(processor, "/PayImports", file);
        Assert.Equal(PayImport.HrCoreSilent, (await RunAsync(host, id)).Halt);
        Assert.Contains(PayImport.HrCoreSilent, await PageAsync(processor, $"/PayImports/Details/{id}"), StringComparison.Ordinal);
        _core.Silent = false;
        (await PostAsync(processor, "/PayImports", $"/PayImports/Continue/{id}")).Dispose();
        Assert.Equal(ImportBatchStatus.Ready, (await RunAsync(host, id)).Status);

        var rows = await RowsAsync(host, id);
        Assert.Equal(
            [ImportRowResult.New, ImportRowResult.New, ImportRowResult.Refused, ImportRowResult.Waiting],
            Enumerable.Range(2, 4).Select(n => rows[(n, ImportRowPart.Pay)].Result));
        Assert.Equal(
            [ImportRowResult.New, ImportRowResult.New, ImportRowResult.New, ImportRowResult.Refused],
            Enumerable.Range(2, 4).Select(n => rows[(n, ImportRowPart.Account)].Result));
        Assert.All(rows.Values, r => Assert.DoesNotContain("4500", r.Content!, StringComparison.Ordinal));

        // The page names what the second person approves, and no whole number of the file.
        var page = await PageAsync(approver, $"/PayImports/Details/{id}");
        Assert.Matches(Amount("7", "000", "50"), page);
        Assert.Contains("تطبيق الدفعة", page, StringComparison.Ordinal);
        foreach (var number in new[] { NationalId(1), NationalId(3), Iban(1), Iban(3) })
            Assert.DoesNotContain(number, page, StringComparison.Ordinal);
        Assert.DoesNotMatch(Amount("9", "000", "00"), page);

        // The uploader does not apply it: neither with the processor's role nor, the same person, with the approver's.
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(processor, "/PayImports", $"/PayImports/Apply/{id}")).StatusCode);
        (await PostAsync(uploaderAsApprover, "/BankConfirmations", $"/PayImports/Apply/{id}")).Dispose();
        Assert.Contains(ImportBatches.OwnFileMessage, await PageAsync(uploaderAsApprover, $"/PayImports/Details/{id}"), StringComparison.Ordinal);
        Assert.Equal(0, await host.WithDbAsync(db => db.Set<EmployeePayProfile>().CountAsync(p => p.IsActive)));

        (await PostAsync(approver, "/BankConfirmations", $"/PayImports/Apply/{id}")).Dispose();
        var applied = await RunAsync(host, id);
        Assert.Equal((ImportBatchStatus.Applied, Uploader, (Guid?)Applier), (applied.Status, applied.UploadedBy, applied.AppliedBy));
        rows = await RowsAsync(host, id);
        Assert.All(rows.Values, r => Assert.Null(r.Content));
        Assert.Equal(5, rows.Values.Count(r => r.Result == ImportRowResult.Made && r.MadeId is not null));

        await host.WithDbAsync(async db =>
        {
            var profiles = await db.Set<EmployeePayProfile>().AsNoTracking().Include(p => p.PayGrade).Where(p => p.IsActive).ToDictionaryAsync(p => p.EmployeeId);
            Assert.Equal([first, second], profiles.Keys.OrderBy(k => k == second));
            // From the day of his grade, in the unit and under the regime his creation brought.
            Assert.Equal((4500m, "Q1", new DateTime(2021, 5, 12, 0, 0, 0, DateTimeKind.Utc), (Guid?)host.OwnUnit, "LAW_50_2004"),
                (profiles[first].BaseSalary, profiles[first].PayGrade!.GradeCode, profiles[first].EffectiveFrom, profiles[first].OrgUnitId, profiles[first].RegimeCode));
            Assert.Equal((7000.50m, new DateTime(2019, 7, 1, 0, 0, 0, DateTimeKind.Utc)), (profiles[second].BaseSalary, profiles[second].EffectiveFrom));
            var requests = await db.Set<PayProfileChangeRequest>().AsNoTracking().ToListAsync();
            Assert.Equal(2, requests.Count);
            Assert.All(requests, r => Assert.Equal((PayProfileChangeSource.Migration, PayProfileChangeState.Applied, "استيراد الجهة — الدفعة 1"), (r.Source, r.State, r.SourceReference)));
            // No audit row holds an account's number.
            var written = await db.Set<EntityAuditLog>().AsNoTracking().Where(a => a.ChangedFields != null).Select(a => a.ChangedFields!).ToListAsync();
            Assert.DoesNotContain(written, w => w.Contains(Iban(1), StringComparison.Ordinal) || w.Contains(NationalId(1), StringComparison.Ordinal));
            return 0;
        });
        var accounts = await AccountsAsync(host);
        Assert.Equal([Iban(1), Iban(2), Iban(3)], accounts.Select(a => a.AccountNumber).OrderBy(n => n[4..], StringComparer.Ordinal));
        Assert.All(accounts, a => Assert.Equal((BankAccountStatus.PendingVerification, (Guid?)Uploader, (Guid?)null), (a.Status, a.CreatedBy, a.VerifiedBy)));

        await TheBankConfirmsAsync(host, approver, uploaderAsApprover);

        // The same file again: what is there is «موجود», and the fourth waits until he is added and his creation has arrived.
        var again = await UploadAsync(processor, "/PayImports", file);
        Assert.Equal(ImportBatchStatus.Ready, (await RunAsync(host, again)).Status);
        rows = await RowsAsync(host, again);
        Assert.Equal((ImportRowResult.Existing, ImportRowResult.Existing, ImportRowResult.Waiting),
            (rows[(2, ImportRowPart.Pay)].Result, rows[(3, ImportRowPart.Account)].Result, rows[(5, ImportRowPart.Pay)].Result));
        (await PostAsync(approver, "/BankConfirmations", $"/PayImports/Apply/{again}")).Dispose();
        Assert.Contains(Payroll.Web.Controllers.PayImportsController.NothingReady, await PageAsync(approver, $"/PayImports/Details/{again}"), StringComparison.Ordinal);
        var fourth = await HireAsync(host, 4, "Q1", new DateOnly(2024, 1, 1));
        (await PostAsync(processor, "/PayImports", $"/PayImports/Recheck/{again}")).Dispose();
        await RunAsync(host, again);
        (await PostAsync(approver, "/BankConfirmations", $"/PayImports/Apply/{again}")).Dispose();
        Assert.Equal(ImportBatchStatus.Applied, (await RunAsync(host, again)).Status);
        Assert.Equal(new HashSet<Guid> { first, second, fourth }, await host.WithDbAsync(async db =>
            (await db.Set<EmployeePayProfile>().Where(p => p.IsActive).Select(p => p.EmployeeId).ToListAsync()).ToHashSet()));
        Assert.Equal(3, (await AccountsAsync(host)).Count);
        Assert.NotEqual(Guid.Empty, third);
    }

    private async Task TheBankConfirmsAsync(PayHost host, HttpClient approver, HttpClient registrar)
    {
        Task<byte[]> BankFileAsync(params string?[][] rows) => FilledAsync(approver, "/BankConfirmations", AgencySheets.BankConfirmation.Sheet.Name, rows);
        var file = await BankFileAsync(
            [Iban(1), "سامر الاحمد", "نعم"], [Iban(2), "اسم آخر", "نعم"], [Iban(9), null, "نعم"], [Iban(3), null, "لا"]);

        // Without the letter's reference nothing is taken.
        (await PostAsync(approver, "/BankConfirmations", "/BankConfirmations/Upload", file, ("reference", " "))).Dispose();
        Assert.Equal(0, await host.WithDbAsync(db => db.Set<ImportBatch>().CountAsync(b => b.Kind == ImportBatchKind.BankConfirmation)));

        // Whoever registered the accounts confirms none of them.
        var own = await UploadAsync(registrar, "/BankConfirmations", file, ("reference", Letter));
        Assert.Equal(ImportBatchStatus.Rejected, (await RunAsync(host, own)).Status);
        Assert.All(await AccountsAsync(host), a => Assert.Equal(BankAccountStatus.PendingVerification, a.Status));

        var id = await UploadAsync(approver, "/BankConfirmations", file, ("reference", Letter));
        Assert.Equal(ImportBatchStatus.Ready, (await RunAsync(host, id)).Status);
        var rows = await RowsAsync(host, id);
        Assert.Equal(
            [ImportRowResult.New, ImportRowResult.Refused, ImportRowResult.Refused, ImportRowResult.Refused],
            Enumerable.Range(2, 4).Select(n => rows[(n, ImportRowPart.BankConfirmation)].Result));
        Assert.Equal([BankFileImport.OtherHolder, BankFileImport.NotHere, BankFileImport.NotConfirmed],
            Enumerable.Range(3, 3).Select(n => Assert.Single(rows[(n, ImportRowPart.BankConfirmation)].GetNotes()).Text));

        (await PostAsync(approver, "/BankConfirmations", $"/BankConfirmations/Confirm/{id}")).Dispose();
        Assert.Equal(ImportBatchStatus.Applied, (await RunAsync(host, id)).Status);
        var accounts = (await AccountsAsync(host)).ToDictionary(a => a.AccountNumber);
        Assert.Equal((BankAccountStatus.Active, (Guid?)Uploader, (Guid?)Applier, Letter),
            (accounts[Iban(1)].Status, accounts[Iban(1)].CreatedBy, accounts[Iban(1)].VerifiedBy, accounts[Iban(1)].VerificationReference));
        Assert.Equal(BankAccountStatus.PendingVerification, accounts[Iban(2)].Status);
        Assert.Equal(BankAccountStatus.PendingVerification, accounts[Iban(3)].Status);
        var confirmed = Assert.Single(_audit.Events, e => e.Resource == $"ImportBatch:{id:D}");
        Assert.Equal((SecurityAudit.EventTypes.PayrollOverride, "BankFileConfirm"),
            (confirmed.EventType, JsonDocument.Parse(confirmed.DetailJson!).RootElement.GetProperty("action").GetString()));

        // The refused rows come back as a file with their reasons and without what they held.
        using var refused = new XLWorkbook(new MemoryStream(await approver.GetByteArrayAsync($"/BankConfirmations/Refused/{id}")));
        var text = string.Join('\n', refused.Worksheets.SelectMany(s => s.CellsUsed()).Select(c => c.GetString()));
        Assert.Contains(BankFileImport.OtherHolder, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Iban(2), text, StringComparison.Ordinal);
        Assert.DoesNotContain("اسم آخر", text, StringComparison.Ordinal);
    }

    /// <summary>The file may wait for days between the two people. Payroll's own settlements say who left meanwhile.</summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Whoever_left_after_the_check_is_put_on_no_payroll_by_the_application()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await StartAsync();
        using var processor = host.CentralAs(Uploader, Processor);
        using var approver = host.CentralAs(Applier, Approver);
        var cameBack = await HireAsync(host, 1, "Q1", new DateOnly(2021, 5, 12));
        var left = await HireAsync(host, 2, "Q1", new DateOnly(2021, 5, 12));
        var leftAndCancelled = await HireAsync(host, 3, "Q1", new DateOnly(2021, 5, 12));

        // The first left once and came back before the file.
        await SettleAsync(host, cameBack, EosStatus.Paid);
        var id = await UploadAsync(processor, "/PayImports", await FilledAsync(processor, "/PayImports", PayColumns.Sheet.Name,
            [NationalId(1), "Q1", "4500", Iban(1), "مصرف الاختبار", "سامر الأحمد"],
            [NationalId(2), "Q1", "4500", Iban(2), "مصرف الاختبار", "ليلى الحسن"],
            [NationalId(3), "Q1", "4500", Iban(3), "مصرف الاختبار", "رامي العلي"]));
        Assert.Equal(ImportBatchStatus.Ready, (await RunAsync(host, id)).Status);
        Assert.All((await RowsAsync(host, id)).Values, r => Assert.Equal(ImportRowResult.New, r.Result));

        await SettleAsync(host, left, EosStatus.Draft);
        await SettleAsync(host, leftAndCancelled, EosStatus.Cancelled);
        (await PostAsync(approver, "/BankConfirmations", $"/PayImports/Apply/{id}")).Dispose();
        Assert.Equal(ImportBatchStatus.Applied, (await RunAsync(host, id)).Status);

        var rows = await RowsAsync(host, id);
        foreach (var part in new[] { ImportRowPart.Pay, ImportRowPart.Account })
            Assert.Equal([ImportRowResult.Made, ImportRowResult.Refused, ImportRowResult.Made], Enumerable.Range(2, 3).Select(n => rows[(n, part)].Result));
        Assert.Contains(PayImportRules.LeftSinceTheCheck, await PageAsync(approver, $"/PayImports/Details/{id}"), StringComparison.Ordinal);
        Assert.Equal(new HashSet<Guid> { cameBack, leftAndCancelled }, await host.WithDbAsync(async db =>
            (await db.Set<EmployeePayProfile>().Where(p => p.IsActive).Select(p => p.EmployeeId).ToListAsync()).ToHashSet()));
        Assert.DoesNotContain(await AccountsAsync(host), a => a.EmployeeId == left);
    }

    private static Task<int> SettleAsync(PayHost host, Guid employee, EosStatus status) => host.WithDbAsync(db =>
    {
        db.Add(new EndOfServiceSettlement { TenantId = Tenant, EmployeeId = employee, SeparationRecordId = Guid.NewGuid(), Status = status });
        return db.SaveChangesAsync();
    });

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_files_are_the_central_officers_and_the_waiting_accounts_are_searched_by_four_characters()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await StartAsync();
        using var approver = host.CentralAs(Applier, Approver);
        using var restricted = host.Restricted();
        using var reader = host.CentralAs(Applier, HrManagementRoles.Payroll);
        foreach (var page in new[] { "/PayImports", "/BankConfirmations" })
        {
            Assert.Equal(HttpStatusCode.OK, (await approver.GetAsync(page)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await restricted.GetAsync(page)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(page)).StatusCode);
        }

        // Thirty accounts wait: twenty-nine of the uploader, one of the approver.
        var employees = Enumerable.Range(0, 30).Select(_ => Guid.NewGuid()).ToList();
        await host.WithDbAsync(async db =>
        {
            db.AddRange(employees.Select((e, i) => new EmployeeBankAccount
            {
                TenantId = Tenant,
                EmployeeId = e,
                AccountKind = BankAccountKind.Iban,
                AccountNumber = Pay055TestAccounts.Iban(e),
                BankNameAr = i == 0 ? "مصرف أول" : "مصرف ثانٍ",
                Status = BankAccountStatus.PendingVerification,
                CreatedBy = i == 1 ? Applier : Uploader,
            }));
            return await db.SaveChangesAsync();
        });

        async Task<(int Total, string Page)> SearchAsync(string query)
        {
            var html = await PageAsync(approver, $"/EmployeeBankAccounts/Pending{query}");
            return (int.Parse(TotalPattern().Match(html).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), html);
        }

        var all = await SearchAsync(string.Empty);
        Assert.Equal(30, all.Total);
        Assert.Equal(25, employees.Count(e => all.Page.Contains($"/Verify/", StringComparison.Ordinal) && all.Page.Contains(e.ToString("D"), StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(1, (await SearchAsync("?Registrar=Me")).Total);
        Assert.Equal(29, (await SearchAsync("?Registrar=Others")).Total);
        Assert.Equal(1, (await SearchAsync($"?Bank={Uri.EscapeDataString("مصرف أول")}")).Total);
        Assert.Equal(1, (await SearchAsync($"?EmployeeId={employees[7]}")).Total);
        var lastFour = Pay055TestAccounts.Iban(employees[7])[^4..];
        Assert.Contains(employees[7].ToString("D"), (await SearchAsync($"?LastFour={lastFour.ToLowerInvariant()}")).Page, StringComparison.OrdinalIgnoreCase);

        // A whole number is not taken, and the page says so instead of answering with an empty list.
        var whole = await SearchAsync("?LastFour=12345");
        Assert.Equal(30, whole.Total);
        Assert.Contains("قيمة في التصفية غير صالحة", whole.Page, StringComparison.Ordinal);
    }

    /// <summary>An amount as a page prints it ("N2"), whatever separators the page's culture uses.</summary>
    private static string Amount(string thousands, string rest, string cents) => $@"\b{thousands}\D{rest}\D{cents}\b";

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    [GeneratedRegex("data-hr-total>(\\d+)<")]
    private static partial Regex TotalPattern();
}
