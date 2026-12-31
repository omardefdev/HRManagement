using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Seeding;
using HRManagement.SharedKernel.Imports;
using HRManagement.TestSupport.Imports;

namespace HRManagement.AcceptanceTests;

/// <summary>PLAN-82 (AC-OPS-82): how many of each thing agency A has, over the services an import reaches.</summary>
internal sealed record Ops82Counts(
    long Units, long UnitVersions, long Employees, long Profiles, long Accounts, long Snapshots, long Balances, long Contracts, long Transactions,
    long Logins, long Tickets, long Cards, long ArchiveItems);

/// <summary>What the class's one import gave: its files, its batches, what was there before it and after its checks, and how long each part took.</summary>
internal sealed record Ops82World(
    SyntheticTemplates Templates, SyntheticAgency Agency, SyntheticFile AgencyFile, SyntheticFile PayFile, byte[] BalancesFile, int Year,
    Guid Batch, Guid PayBatch, Guid SecondPayBatch,
    IReadOnlyDictionary<int, Guid> People, IReadOnlyDictionary<string, Guid> Units,
    Ops82Counts Before, Ops82Counts AfterCheck, Ops82Counts AfterPayCheck,
    IReadOnlyList<SyntheticFault> Refused, IReadOnlyList<SyntheticFault> PayRefused,
    HttpStatusCode UploadersApplication, string StatusAfterIt, HttpStatusCode PayUploadersApplication, string PayStatusAfterIt,
    IReadOnlyDictionary<string, double> Seconds)
{
    /// <summary>The employee's id, by his place in the files.</summary>
    public Guid Id(SyntheticEmployee employee) => People[employee.Index];
}

/// <summary>
/// PLAN-82 (P-15): the one import of AC-OPS-82, made for the first scenario that asks and shared by the others: the templates the system
/// issues, filled with an agency that does not exist (<see cref="SyntheticAgency"/>); its units and employees; its salaries and accounts,
/// then the lines that were wrong in them, put right; its opening balances. Each file is checked, then applied by a second person, by the
/// product's own pages. psql only reads. A value of a file is in no evidence and in no failure's text: a line is named by its row.
/// </summary>
public sealed class Ops82Import
{
    public const string Ac = "AC-OPS-82";
    public const string Core = "hr_core_db";
    public const string Payroll = "payroll_db";
    public const string Contracts = "hr_contracts_db";
    public const string Auth = "auth_directory_db";

    public const string Uploader = "central-a";
    public const string Applier = "a-management-approver";
    public const string Processor = "payroll-processor";
    public const string Approver = "payroll-approver";
    public const string Maker = "a-contracts-maker";
    public const string Checker = "a-contracts-checker";

    public const string AgencyPages = "ui/hr-core/DataImport";
    public const string PayPages = "ui/payroll/PayImports";
    public const string BankPages = "ui/payroll/BankConfirmations";

    private static readonly TimeSpan CheckWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ApplyWindow = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ArrivalWindow = TimeSpan.FromMinutes(20);

    private readonly Lock _gate = new();
    private Task<Ops82World>? _made;

    internal static string TenantA { get; } = AcceptanceSeedCatalog.GetAgency("AGENCY-A").Id.ToString("D");

    internal static DateOnly Today => AcceptancePayrollMonths.Today;

    internal Task<Ops82World> MadeAsync(Sep60Scenario s)
    {
        lock (_gate)
            return _made ??= MakeAsync(s.Recorder);
    }

    private static async Task<Ops82World> MakeAsync(EvidenceRecorder recorder)
    {
        var seconds = new ConcurrentDictionary<string, double>();
        AcceptanceGate.RequireData(recorder, await SeparationJourney.CountAsync(Core, $"SELECT count(*) FROM \"ImportBatches\" WHERE \"TenantId\"='{TenantA}';") == 0,
            "استُوردت ملفات في الجهة A من قبل على هذا المكدس؛ ابدأ مكدساً جديداً بـ scripts/acceptance-reset.ps1",
            "A file was already imported in agency A on this stack: start a fresh one (scripts/acceptance-reset.ps1).");

        using var uploader = await ScreenSession.OpenAsync(Uploader, recorder);
        var templates = await TemplatesAsync(uploader, recorder);
        var root = (await SeparationJourney.ReadAsync(Core,
            $"SELECT \"Code\" || '|' || (\"ParentId\" IS NULL)::text FROM \"OrgUnits\" WHERE \"Id\"='{AcceptanceSeedIds.HqOrgUnitId:D}';")).Split('|');
        Assert.True(root[1] == "true", "Agency A's headquarters is not its root.");
        var agency = SyntheticAgency.Create(templates, new SyntheticOptions
        {
            Today = Today,
            Under = root[0],
            WithFaults = true,
            FormerNationalId = AcceptanceSeedCatalog.GetAgency("AGENCY-A").Employees
                .First(e => e.State is AcceptanceEmployeeState.Terminated or AcceptanceEmployeeState.Retired).NationalId,
            AccountOfAnother = await RegisterAnotherAsync(templates, recorder)
        });

        // 1. The units and the employees.
        var before = await CountAsync();
        var file = agency.AgencyFile();
        var batch = await TimedAsync("check-units-and-employees", async () =>
        {
            var id = await UploadAsync(uploader, "82-agency-upload", AgencyPages, "AC-OPS-82 agency.xlsx", file.Content);
            await StatusAsync(Core, id, CheckWindow, ImportBatchStatus.Ready, ImportBatchStatus.Rejected);
            return id;
        });
        var afterCheck = await CountAsync();
        var refused = await RefusedAsync(uploader, "82-agency-refused", AgencyPages, batch);
        var own = await uploader.PostAsync("82-agency-apply-own", $"{AgencyPages}/Details/{batch:D}", $"{AgencyPages}/Apply/{batch:D}");
        var statusAfterOwn = (await StatusAsync(Core, batch)).ToString();
        await TimedAsync("apply-units-and-employees", async () =>
        {
            await ApplyAsync(recorder, Applier, "82-agency-apply", AgencyPages, "Apply", batch);
            await StatusAsync(Core, batch, ApplyWindow, ImportBatchStatus.Applied);
            return batch;
        });

        var made = Lines(await SeparationJourney.ReadAsync(Core,
            "SELECT string_agg(\"Part\" || '|' || \"Key\" || '|' || \"MadeId\", E'\\n') FROM \"ImportRows\" " +
            $"WHERE \"BatchId\"='{batch:D}' AND \"Result\"={(int)ImportRowResult.Made};"));
        var byHash = made.Where(r => r[0] == ((int)ImportRowPart.Employees).ToString(CultureInfo.InvariantCulture)).ToDictionary(r => r[1], r => Guid.Parse(r[2]));
        var units = made.Where(r => r[0] == ((int)ImportRowPart.Units).ToString(CultureInfo.InvariantCulture)).ToDictionary(r => r[1], r => Guid.Parse(r[2]));
        var missing = agency.Employees.Where(e => !byHash.ContainsKey(ImportNationalId.Hash(e.NationalId))).Select(e => e.Index).ToList();
        Assert.True(missing.Count == 0 && byHash.Count == agency.Employees.Count,
            $"{byHash.Count} of {agency.Employees.Count} employees were added; without a record: {string.Join(", ", missing.Take(20))} (places in the file).");
        var people = agency.Employees.ToDictionary(e => e.Index, e => byHash[ImportNationalId.Hash(e.NationalId)]);

        // 2. Every service has them. The logins marked in the file get their Keycloak users by themselves.
        var logins = agency.Employees.Where(e => e.Login).Select(e => people[e.Index]).ToHashSet();
        await Task.WhenAll(
            TimedAsync("arrival-payroll", () => ArrivedAsync(Payroll, "EmployeePayProfiles", "true", people.Values)),
            TimedAsync("arrival-contracts", () => ArrivedAsync(Contracts, "EmployeeOrgUnitSnapshots", "\"PrimaryOrgUnitId\" IS NOT NULL", people.Values)),
            TimedAsync("arrival-directory", () => ArrivedAsync(Auth, "AuthUsers", "true", people.Values)),
            TimedAsync("arrival-marked-logins", () => ArrivedAsync(Auth, "AuthUsers", "\"IdpProvisioningStatus\"='Succeeded'", logins)));

        // 3. The salaries and the accounts, with the wrong lines; then these alone, as they should have been.
        var payFile = agency.PayFile();
        Guid payBatch, secondPayBatch;
        IReadOnlyList<SyntheticFault> payRefused;
        Ops82Counts beforePay = await CountAsync(), afterPayCheck;
        HttpStatusCode ownPay;
        string payStatusAfterOwn;
        using (var processor = await ScreenSession.OpenAsync(Processor, recorder))
        {
            payBatch = await TimedAsync("check-pay", async () =>
            {
                var id = await UploadAsync(processor, "82-pay-upload", PayPages, "AC-OPS-82 pay.xlsx", payFile.Content);
                await StatusAsync(Payroll, id, CheckWindow, ImportBatchStatus.Ready, ImportBatchStatus.Rejected);
                return id;
            });
            afterPayCheck = await CountAsync();
            payRefused = await RefusedAsync(processor, "82-pay-refused", PayPages, payBatch);
            ownPay = (await processor.PostAsync("82-pay-apply-own", $"{PayPages}/Details/{payBatch:D}", $"{PayPages}/Apply/{payBatch:D}")).Status;
            payStatusAfterOwn = (await StatusAsync(Payroll, payBatch)).ToString();
        }

        Assert.True(beforePay with { Balances = afterPayCheck.Balances } == afterPayCheck, "The check of the salaries' file wrote something: a service has more than before it.");
        await TimedAsync("apply-pay", async () =>
        {
            await ApplyAsync(recorder, Approver, "82-pay-apply", PayPages, "Apply", payBatch);
            await StatusAsync(Payroll, payBatch, ApplyWindow, ImportBatchStatus.Applied);
            return payBatch;
        });
        using (var processor = await ScreenSession.OpenAsync(Processor, recorder))
        {
            secondPayBatch = await UploadAsync(processor, "82-pay-second-upload", PayPages, "AC-OPS-82 pay corrected.xlsx", agency.CorrectedPayFile());
            await StatusAsync(Payroll, secondPayBatch, CheckWindow, ImportBatchStatus.Ready, ImportBatchStatus.Rejected);
        }

        await ApplyAsync(recorder, Approver, "82-pay-second-apply", PayPages, "Apply", secondPayBatch);
        await StatusAsync(Payroll, secondPayBatch, CheckWindow, ImportBatchStatus.Applied);

        // 4. The opening balances of this leave year.
        var balances = agency.BalancesFile(Today.Year);
        await TimedAsync("balances", async () =>
        {
            var (dryStatus, dry) = await AcceptanceLeaveBalances.OpeningAsync(Maker, "dry-run", balances, fileName: "AC-OPS-82 balances.xlsx");
            var importId = dry.TryGetProperty("importId", out var id) && id.ValueKind == System.Text.Json.JsonValueKind.String ? id.GetGuid() : (Guid?)null;
            Assert.True(dryStatus == HttpStatusCode.OK && importId is not null, $"The balances' dry run answered {(int)dryStatus}: {ErrorsOf(dry)}");
            var (applyStatus, applied) = await AcceptanceLeaveBalances.OpeningAsync(Checker, "apply", balances, importId, "AC-OPS-82 balances.xlsx");
            Assert.True(applyStatus == HttpStatusCode.OK, $"The balances' application answered {(int)applyStatus}: {ErrorsOf(applied)}");
            return importId!.Value;
        });

        return new Ops82World(templates, agency, file, payFile, balances, Today.Year, batch, payBatch, secondPayBatch, people, units,
            before, afterCheck, afterPayCheck, refused, payRefused, own.Status, statusAfterOwn, ownPay, payStatusAfterOwn, seconds);

        async Task<T> TimedAsync<T>(string part, Func<Task<T>> work)
        {
            var clock = Stopwatch.StartNew();
            var result = await work();
            seconds[part] = Math.Round(clock.Elapsed.TotalSeconds, 1);
            recorder.RecordTiming($"82-{part}-seconds", seconds[part]);
            return result;
        }
    }

    // ---------------------------------------------------------------- the pages

    private static async Task<SyntheticTemplates> TemplatesAsync(ScreenSession uploader, EvidenceRecorder recorder)
    {
        using var processor = await ScreenSession.OpenAsync(Processor, recorder);
        using var maker = await ScreenSession.OpenAsync(Maker, recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, recorder);
        return new SyntheticTemplates(
            await TemplateAsync(uploader, $"{AgencyPages}/Template"), await TemplateAsync(processor, $"{PayPages}/Template"),
            await TemplateAsync(maker, "ui/hr-contracts/LeaveBalances/OpeningTemplate"), await TemplateAsync(approver, $"{BankPages}/Template"));

        static async Task<byte[]> TemplateAsync(ScreenSession session, string path)
        {
            var (status, _, content) = await session.DownloadAsync("82-template", path);
            Assert.True(status == HttpStatusCode.OK, $"{path} as {session.Persona}: {(int)status}");
            return content;
        }
    }

    /// <summary>An account of an employee the seed made: a line of the file will claim it for somebody else.</summary>
    private static async Task<string> RegisterAnotherAsync(SyntheticTemplates templates, EvidenceRecorder recorder)
    {
        var number = SyntheticAgency.Create(templates, new SyntheticOptions { Today = Today, Series = 9, Prefix = "OTH", Employees = 1, Units = 1 }).Employees[0].Account!;
        var employee = await SeparationJourney.ReadAsync(Payroll,
            $"SELECT p.\"EmployeeId\" FROM \"EmployeePayProfiles\" p WHERE p.\"TenantId\"='{TenantA}' AND p.\"IsActive\" " +
            "AND NOT EXISTS (SELECT 1 FROM \"EmployeeBankAccounts\" a WHERE a.\"EmployeeId\"=p.\"EmployeeId\") ORDER BY p.\"EmployeeId\" LIMIT 1;");
        AcceptanceGate.RequireData(recorder, employee.Length > 0, "لا موظف مبذوراً بلا حساب مصرفي", "No seeded employee of agency A is without a bank account.");
        using var api = await PayrollApi.PayrollAsync(recorder, Processor, "82");
        var (status, body, _) = await api.PostAsync("register-another", $"api/payroll/employees/{employee}/bank-accounts",
            new { accountKind = "Iban", accountNumber = number, bankNameAr = SyntheticAgency.BankName, holderNameAr = (string?)null }, capture: false);
        Assert.True(status == HttpStatusCode.Created, $"The seeded employee's account was not registered ({(int)status}): {PayrollApi.Error(body)}");
        return number;
    }

    internal static async Task<Guid> UploadAsync(
        ScreenSession session, string step, string pages, string fileName, byte[] file, IReadOnlyDictionary<string, string>? fields = null)
    {
        var posted = await session.PostFileAsync(step, pages, $"{pages}/Upload", fileName, file, fields);
        var id = Regex.Match(posted.Location ?? string.Empty, "/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"{step}: the file was not taken ({(int)posted.Status}): {posted.Alerts}");
        return Guid.Parse(id.Groups[1].Value);
    }

    internal static async Task ApplyAsync(EvidenceRecorder recorder, string persona, string step, string pages, string action, Guid batch)
    {
        using var session = await ScreenSession.OpenAsync(persona, recorder);
        var page = await session.PostAsync(step, $"{pages}/Details/{batch:D}", $"{pages}/{action}/{batch:D}");
        Assert.True((int)page.Status is >= 300 and < 400 && page.Says("بدأ "), $"{step}: {persona} did not start it ({(int)page.Status}): {page.Alerts}");
    }

    /// <summary>«تنزيل المرفوض»: what the report says of each refused row. No cell of it is a whole number of a person or of an account.</summary>
    internal static async Task<IReadOnlyList<SyntheticFault>> RefusedAsync(ScreenSession session, string step, string pages, Guid batch)
    {
        var (status, _, content) = await session.DownloadAsync(step, $"{pages}/Refused/{batch:D}");
        Assert.True(status == HttpStatusCode.OK, $"{step}: {(int)status}");
        return Report(content);
    }

    internal static IReadOnlyList<SyntheticFault> Report(byte[] content)
    {
        using var workbook = new XLWorkbook(new MemoryStream(content, writable: false));
        var sheet = workbook.Worksheet("المرفوض");
        Assert.Equal(["الورقة", "السطر", "الرمز أو آخر الرقم", "العمود", "السبب"], sheet.Row(1).CellsUsed().Select(c => c.GetText()));
        Assert.DoesNotContain(sheet.CellsUsed(), c => PersonalNumber.IsMatch(c.GetFormattedString(CultureInfo.InvariantCulture)));
        return [.. sheet.RowsUsed().Skip(1).Select(r => new SyntheticFault(
            r.Cell(1).GetText(), int.Parse(r.Cell(2).GetFormattedString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture), r.Cell(4).GetText(), r.Cell(5).GetText()))];
    }

    /// <summary>A cell of the file as a text.</summary>
    internal static byte[] Spoiled(byte[] file, string sheet, int row, string heading, string text)
    {
        using var workbook = new XLWorkbook(new MemoryStream(file, writable: false));
        var table = workbook.Worksheet(sheet);
        var column = table.Row(1).CellsUsed().First(c => c.GetText().TrimEnd('*', ' ') == heading).Address.ColumnNumber;
        table.Cell(row, column).SetValue(text);
        using var saved = new MemoryStream();
        workbook.SaveAs(saved);
        return saved.ToArray();
    }

    /// <summary>A national number or an account of the made-up people, whole.</summary>
    internal static Regex PersonalNumber { get; } = new(@"(?<![0-9A-Za-z-])(?:0820[0-9]{7}|SY[0-9]{2}8200[0-9]{16})(?![0-9A-Za-z-])", RegexOptions.CultureInvariant);

    internal static string ErrorsOf(System.Text.Json.JsonElement answer)
    {
        var said = new List<string>();
        if (answer.TryGetProperty("refusal", out var refusal) && refusal.ValueKind == System.Text.Json.JsonValueKind.String)
            said.Add(refusal.GetString()!);
        if (answer.TryGetProperty("errors", out var errors) && errors.ValueKind == System.Text.Json.JsonValueKind.Array)
            said.AddRange(errors.EnumerateArray().Take(5).Select(e => e.ToString()));
        return string.Join(" ", said);
    }

    // ---------------------------------------------------------------- the databases, read

    internal static List<string[]> Lines(string rows) => [.. rows.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('|'))];

    internal static async Task<ImportBatchStatus> StatusAsync(string database, Guid batch) =>
        (ImportBatchStatus)await SeparationJourney.CountAsync(database, $"SELECT \"Status\" FROM \"ImportBatches\" WHERE \"Id\"='{batch:D}';");

    /// <summary>Waits until the batch has one of the statuses. A batch that stands still says why, and the wait ends there.</summary>
    internal static async Task<ImportBatchStatus> StatusAsync(string database, Guid batch, TimeSpan window, params ImportBatchStatus[] until)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var status = await StatusAsync(database, batch);
            if (until.Contains(status))
                return status;
            var halt = await SeparationJourney.ReadAsync(database, $"SELECT COALESCE(\"Halt\", '') FROM \"ImportBatches\" WHERE \"Id\"='{batch:D}';");
            Assert.True(halt.Length == 0, $"The batch stands still at {status}: {halt}");
            Assert.True(clock.Elapsed < window, $"The batch is {status} after {window.TotalMinutes:0} minutes, not {string.Join(" or ", until)}.");
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>Waits until every one of these employees has a row in the table under the condition; answers how many rows there were.</summary>
    private static async Task<int> ArrivedAsync(string database, string table, string condition, IEnumerable<Guid> employees)
    {
        var due = employees.ToHashSet();
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var here = await EmployeesInAsync(database, table, condition);
            var lacking = due.Count(id => !here.Contains(id));
            if (lacking == 0)
                return here.Count;
            Assert.True(clock.Elapsed < ArrivalWindow, $"{lacking} of {due.Count} imported employees are not in {database}.{table} ({condition}) after {ArrivalWindow.TotalMinutes:0} minutes.");
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>The employees of agency A that have a row in the table.</summary>
    internal static async Task<HashSet<Guid>> EmployeesInAsync(string database, string table, string condition = "true") =>
        [.. (await SeparationJourney.ReadAsync(database,
            $"SELECT string_agg(DISTINCT \"EmployeeId\"::text, E'\\n') FROM \"{table}\" WHERE \"TenantId\"='{TenantA}' AND \"EmployeeId\" IS NOT NULL AND {condition};"))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse)];

    internal static async Task<Ops82Counts> CountAsync()
    {
        var read = await Task.WhenAll(
            Of(Core, "OrgUnits", "OrgUnitVersions", "Employees"), Of(Payroll, "EmployeePayProfiles", "EmployeeBankAccounts"),
            Of(Contracts, "EmployeeOrgUnitSnapshots", "LeaveBalances", "Contracts", "ServiceTransactions"), Of(Auth, "AuthUsers"),
            Of("it_infra_db", "ITSupportTickets"), Of("idcard_db", "CardRequests"), Of("archive_db", "ArchiveItems"));
        return new Ops82Counts(read[0][0], read[0][1], read[0][2], read[1][0], read[1][1], read[2][0], read[2][1], read[2][2], read[2][3],
            read[3][0], read[4][0], read[5][0], read[6][0]);

        static async Task<long[]> Of(string database, params string[] tables) =>
            [.. (await SeparationJourney.ReadAsync(database,
                "SELECT " + string.Join(" || '|' || ", tables.Select(t => $"(SELECT count(*) FROM \"{t}\" WHERE \"TenantId\"='{TenantA}')")) + ";"))
                .Split('|').Select(n => long.Parse(n, CultureInfo.InvariantCulture))];
    }
}
