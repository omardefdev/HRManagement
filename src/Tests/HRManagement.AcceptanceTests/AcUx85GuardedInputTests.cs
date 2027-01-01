using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using HRManagement.E2E;
using HRManagement.ServiceDefaults.Seeding;
using Microsoft.Playwright;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-UX-85 (PLAN-85, G-UX-14..G-UX-17) on the production-like stack, the applications on their roles: no id and no code that a list holds is
/// typed; a list offers what the server accepts; what follows another field follows it; every refusal is shown in Arabic by the field's name.
/// One table (<see cref="Forms"/>) names every converted field that is posted, and the first two scenarios walk it. Every scenario makes its own
/// records through the pages and puts back what it changed; no payroll run, no hire, and no service stopped (an HR.Core that does not answer is
/// the integration tests'). What stays, because no page takes it away: a visit, drafts of a plan, a competition, a sanctions list and a payroll
/// framework, cases, tickets, courses, a directory entry and a refused deduction. The evidence holds the fields' names, statuses, counts and the
/// ids of records the class made; never what was picked, nor a person.
/// </summary>
[Trait("Plan", "85")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public partial class AcUx85GuardedInputTests
{
    private const string Ac = "AC-UX-85";
    private const string Central = "central-a";
    private const string ContractsMaker = "a-contracts-maker";
    private const string Movements = "a-movements";
    private const string ComplianceUser = "a-compliance";
    private const string PayrollProcessor = "payroll-processor";
    private const string PayrollApprover = "payroll-approver";
    private const string It = "a-it";
    private const string Logistics = "a-logistics-maker";
    private const string LogisticsChecker = "a-logistics-checker";
    private const string Training = "a-training";
    private const string CardOfficer = "a-idcard";
    private const string Directory = "a-directory-maker";
    /// <summary>Deletes a record a scenario made: nobody else may.</summary>
    private const string Administrator = "a-directory-checker";
    private const string BranchManager = "a-homs-mgr";
    private const string BranchStore = "br1-mgr";
    private const string ManagementApprover = "a-management-approver";

    private const string TenantA = "a0000001-0000-4000-8000-000000000001";
    private const string CoreDb = "hr_core_db";
    private const string PayrollDb = "payroll_db";
    private const string Contracts = "hr_contracts_db";
    private const string MovementsDb = "hr_movements_db";
    private const string ComplianceDb = "compliance_db";
    private const string ItDb = "it_infra_db";
    private const string LogisticsDb = "admin_db";
    private const string Cards = "idcard_db";
    private const string TrainingDb = "hr_training_db";
    private const string DirectoryDb = "auth_directory_db";

    /// <summary>RecruitmentApplicationStatus.Ranked and DeviceStatus.Retired, stored as numbers.</summary>
    private const int RankedApplication = 7;
    private const string ReturnedDevice = "2";

    /// <summary>What the framework says when nobody gave a field a sentence: no page of this class says it.</summary>
    private static readonly string[] English = ["field is required", "is not valid", "must be a", "The value '"];

    private static readonly string BaseUrl = (Environment.GetEnvironmentVariable("GATEWAY_BASE_URL") ?? "http://localhost:6200").TrimEnd('/');

    private static Task<string> Db(string database, string sql) => CustodyJourney.ScalarAsync(database, sql);

    private static Task<string> Core(string sql) => Db(CoreDb, sql);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    /// <summary>An address asked as the page's script asks it. Nothing of it is recorded: an answer of the lookup holds names.</summary>
    private static async Task<(HttpStatusCode Status, string Body)> AskAsync(string persona, string path)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        using var response = await http.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<(HttpStatusCode Status, string Body)> JsonAsync(ScreenSession session, string step, string path)
    {
        var page = await session.GetAsync(step, path);
        return (page.Status, page.Html);
    }

    /// <summary>Whether the picker's address offers the value: an employee is searched by the name his own record has.</summary>
    private static async Task<bool> OffersAsync(string persona, string path, string value)
    {
        var (status, body) = await AskAsync(persona, path);
        if (status != HttpStatusCode.OK)
            return false;
        if (!path.Contains("lookup/employees/", StringComparison.Ordinal))
            return body.Contains($"\"{value}\"", StringComparison.OrdinalIgnoreCase);
        var label = System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("label").GetString()!;
        var inService = path.EndsWith("inService=true", StringComparison.Ordinal) ? "&inService=true" : "";
        (_, body) = await AskAsync(persona, $"ui/hr-core/api/lookup/employees?q={Uri.EscapeDataString(label)}&pageSize=50{inService}");
        return body.Contains($"\"{value}\"", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The refusals a page shows: its alert boxes, its summary and what stands under each field.</summary>
    private static string Refusals(string html) =>
        string.Join(" | ", Regex.Matches(html, @"<(?<tag>div|span)\b[^>]*class=""[^""]*(?:alert-danger|validation-summary-errors|field-validation-error|text-danger)[^""]*""[^>]*>(?<text>.*?)</\k<tag>>", RegexOptions.Singleline)
            .Select(m => Regex.Replace(Regex.Replace(m.Groups["text"].Value, "<[^>]+>", " "), @"\s+", " ").Trim())
            .Where(t => t.Length > 0)
            .Distinct());

    /// <summary>The control of a field on a page, its opening tag; null when the page has none.</summary>
    private static string? Control(string html, string field) =>
        Regex.Matches(html, $@"<(?:select|input|textarea)\b[^>]*\bname=""{Regex.Escape(field)}""[^>]*>", RegexOptions.IgnoreCase).Select(m => m.Value)
            .FirstOrDefault(t => Attribute(t, "type") != "hidden");

    private static void NoEnglish(string where, string html)
    {
        foreach (var words in English)
            Assert.False(Refusals(html).Contains(words, StringComparison.OrdinalIgnoreCase), $"{where}: a refusal is in English: {Refusals(html)}");
    }

    private static Dictionary<string, string> With(IReadOnlyDictionary<string, string> fields, string name, string value) =>
        new(fields, StringComparer.Ordinal) { [name] = value };

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac85a_Every_converted_field_is_picked_saved_and_shown_by_its_name()
    {
        var s = await StartAsync("85a", "Every converted form: the field is a picker, its own address offers the value, the form saves it, the row holds it and the page shows its name; one form of each kind of picker by the keyboard in Chromium",
            Central, ContractsMaker, Movements, ComplianceUser, PayrollProcessor, PayrollApprover, It, Logistics, LogisticsChecker, Training, CardOfficer, Directory, Administrator, BranchStore, ManagementApprover);
        using var stage = await Stage.OpenAsync(s);
        s.Before(new { forms = Forms.Count });

        var walked = new List<object>();
        foreach (var form in Forms)
        {
            var session = await stage.As(form.Persona);
            var open = await form.Make(stage);
            var page = await session.GetAsync($"85a-{form.Key}-open", open.Page);
            Assert.True(page.Status == HttpStatusCode.OK, $"{form.Key}: {open.Page} answered {(int)page.Status}");
            var control = Control(page.Html, form.Field);
            Assert.True(control is not null && control.StartsWith("<select", StringComparison.OrdinalIgnoreCase), $"{form.Key}: {form.Field} is not a list: {control}");
            foreach (var declared in form.Control)
                Assert.True(control!.Contains(declared, StringComparison.Ordinal), $"{form.Key}: the picker does not carry {declared}: {control}");
            var offered = open.Offer is { } offer
                ? await OffersAsync(form.Persona, offer, open.Chosen)
                : Regex.IsMatch(page.Html, $@"<option\b[^>]*value=""{Regex.Escape(open.Chosen)}""");
            Assert.True(offered, $"{form.Key}: the picker does not offer {open.Chosen}.");

            var saved = await session.PostAsync($"85a-{form.Key}", open.Page, open.Action, With(open.Fields, form.Field, open.Chosen));
            NoEnglish(form.Key, saved.Html);
            var stored = await open.Stored();
            Assert.True(stored.Contains(open.Chosen, StringComparison.OrdinalIgnoreCase), $"{form.Key}: the row holds «{stored}», not {open.Chosen}: {(int)saved.Status} {Refusals(saved.Html)}");

            var (shownPage, mark) = await open.Shown!();
            var shown = await session.GetAsync($"85a-{form.Key}-shown", shownPage);
            Assert.True(shown.Status == HttpStatusCode.OK && shown.Says(mark), $"{form.Key}: {shownPage} ({(int)shown.Status}) does not show {mark}.");
            if (open.PutBack is not null)
                await open.PutBack();
            if (open.After is not null)
                await open.After();
            walked.Add(new { form.Key, form.Persona, form.Field, form.Arabic, page = open.Page.Split('?')[0], offered, saved = (int)saved.Status, putBack = open.PutBack is not null });
        }

        // The fields that left their forms, and the lists and filters that are not a posted field of the table.
        async Task<string> Page(string persona, string path)
        {
            var page = await (await stage.As(persona)).GetAsync("85a-page", path);
            Assert.True(page.Status == HttpStatusCode.OK, $"{persona}: {path} answered {(int)page.Status}");
            return page.Html;
        }

        foreach (var (persona, path, field) in new[]
                 {
                     (ComplianceUser, "ui/compliance/AuditFindings/Create", "AuditId"),
                     (Movements, "ui/hr-movements/TransferRequests/Create", "ConditionCode"),
                     (Movements, "ui/hr-movements/TransferRequests/Create", "SourceLegalRegimeId"),
                     (Directory, "ui/auth-directory/DirectoryEntries/Create", "Status"),
                     (Directory, "ui/auth-directory/DirectoryEntries/Create", "LastSyncedAt"),
                 })
            Assert.True(Control(await Page(persona, path), field) is null, $"{path} still asks for {field}.");
        // Without a record of its own here: the two uploads and the owner of a dashboard (the guard of AC-UX-85g finds a typed id in any form).
        var framework = await Id(PayrollDb, $"SELECT \"Id\" FROM \"PayrollConfigurations\" WHERE \"TenantId\"='{TenantA}' ORDER BY \"IsActive\" DESC, \"VersionNumber\" DESC, \"Id\" LIMIT 1;", "a payroll framework");
        var weekend = await Page(PayrollProcessor, $"ui/payroll/PayrollConfigurations/Edit/{framework:D}");
        Assert.Equal(7, Regex.Count(weekend, @"<input\b(?=[^>]*\bname=""NonWorkingDays"")(?=[^>]*\btype=""checkbox"")[^>]*>"));
        var sanctions = await Db(ComplianceDb, $"SELECT COALESCE((SELECT \"Id\"::text FROM \"DisciplinaryCatalogVersions\" WHERE \"TenantId\"='{TenantA}' AND \"LegalRegimeId\"='special_judiciary' ORDER BY \"CreatedAt\" DESC LIMIT 1), '');");
        var sanctionsPage = await Page(ComplianceUser, $"ui/compliance/DisciplinaryCatalog/Details/{sanctions}");
        Assert.True(Control(sanctionsPage, "Str002ExceptionId")?.StartsWith("<select", StringComparison.OrdinalIgnoreCase) ?? sanctionsPage.Contains("لا استثناء نافذ للانضباط", StringComparison.Ordinal),
            "The exception of a sanction is neither a list nor said to be none.");
        foreach (var (persona, path, field) in new[]
                 {
                     (Administrator, "ui/hr-core/Delegations", "principalEmployeeId"), (Administrator, "ui/hr-core/Delegations", "delegateEmployeeId"),
                     (Central, "ui/hr-core/Delegations", "entityTypeScope"), (ContractsMaker, "ui/hr-contracts/CommencementRecords", "contractId"),
                     (PayrollProcessor, "ui/payroll/DeductionRecords", "deductionType"), (Central, "ui/hr-core/StatusHistory", "status"),
                     (Central, "ui/hr-core/WorkInbox", "entityType"), (Central, $"ui/hr-core/EmploymentRecords/Create?employeeId={stage.Worker:D}", "Status"),
                 })
            Assert.True(Control(await Page(persona, path), field)?.StartsWith("<select", StringComparison.OrdinalIgnoreCase) == true, $"{path}: {field} is not a list.");

        var browser = await KeyboardKindsAsync(stage);
        s.Checks(new { walked, browser });
        s.Steps($"""
            1. For each of the {Forms.Count} rows of the class's table: the page carries the picker with its declaration and no text field; the picker's own address offers the value;
               the form is posted; the row holds it (psql); the page shows it by its name's mark; what can be taken away is taken away through its page.
            2. Five fields are no longer asked for, eight filters and lists are lists, the seven days of the week are boxes, and the exception of a sanction is a list (or said to be none).
            3. Chromium: {browser.Count} kinds of picker, each typed into, chosen with the arrow and Enter, and saved; no violation of the content security policy.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac85b_A_value_that_is_not_on_the_list_is_refused_by_the_fields_name_and_nothing_is_written()
    {
        var s = await StartAsync("85b", "Every converted form refuses a value of nobody by the field's Arabic name and writes nothing; the system's own deduction words, a foreign source unit, another's contract, a grade of no scale in force and the employee form's refusals",
            Central, ContractsMaker, Movements, ComplianceUser, PayrollProcessor, PayrollApprover, It, Logistics, LogisticsChecker, Training, CardOfficer, Directory, BranchStore, ManagementApprover);
        using var stage = await Stage.OpenAsync(s);
        s.Before(new { forms = Forms.Count });

        var refused = new List<object>();
        foreach (var form in Forms)
        {
            var open = await form.Make(stage);
            var answer = await (await stage.As(form.Persona)).PostAsync($"85b-{form.Key}", open.Page, open.Action, With(open.Fields, form.Field, open.Nobody));
            var sentence = Refusals(answer.Html);
            Assert.True(sentence.Contains(form.Arabic, StringComparison.Ordinal), $"{form.Key}: the answer ({(int)answer.Status}) does not name «{form.Arabic}»: {sentence}");
            NoEnglish(form.Key, answer.Html);
            Assert.Equal(open.Before, await open.Stored());
            if (open.After is not null)
                await open.After();
            refused.Add(new { form.Key, form.Arabic, status = (int)answer.Status });
        }

        async Task<string> RefusedAsync(string what, string persona, OpenForm open, string field, string value, string says)
        {
            var answer = await (await stage.As(persona)).PostAsync($"85b-{what}", open.Page, open.Action, With(open.Fields, field, value));
            Assert.True(Refusals(answer.Html).Contains(says, StringComparison.Ordinal), $"{what} ({(int)answer.Status}): «{says}» is not among: {Refusals(answer.Html)}");
            NoEnglish(what, answer.Html);
            Assert.Equal(open.Before, await open.Stored());
            return what;
        }

        PickedForm Row(string key) => Forms.Single(f => f.Key == key);
        var besides = new List<string>();

        // An assignee that cannot be read leaves the one the case has.
        var assigned = await Row("case-assign").Make(stage);
        await stage.MakeAsync(ComplianceUser, "assign", assigned.Page, assigned.Action, ("assignedTo", $"{stage.Worker:D}"));
        besides.Add(await RefusedAsync("unreadable-assignee", ComplianceUser, assigned with { Before = $"{stage.Worker:D}" }, "assignedTo", "ليس معرّفاً", "المسند إليه"));

        foreach (var word in new[] { "AdvanceRecovery", "AdvanceFinalRecovery", "CorrectionRecovery", "DisciplinaryDeduction", "UnpaidLeave" })
            besides.Add(await RefusedAsync($"deduction-{word}", PayrollProcessor, await Row("deduction-type").Make(stage), "DeductionType", word, "نوع الخصم"));

        besides.Add(await RefusedAsync("transfer-from-another-unit", Movements, await Row("transfer-source").Make(stage), "FromOrgUnitId", $"{stage.OtherUnit:D}", "الوحدة المصدر: ليست هذه وحدة الموظف الحالية."));
        besides.Add(await RefusedAsync("transfer-to-itself", Movements, await Row("transfer-target").Make(stage), "ToOrgUnitId", $"{stage.WorkerUnit:D}", "الوحدة المقصد: اختر غير الوحدة المصدر."));
        besides.Add(await RefusedAsync("loan-to-itself", Movements, await Row("loan-borrower").Make(stage), "BorrowingOrgUnitId", $"{stage.WorkerUnit:D}", "الوحدة المستفيدة: اختر غير الوحدة المُعيرة."));
        var another = $"{await ContractOfAsync(stage.Colleague):D}";
        besides.Add(await RefusedAsync("commencement-of-another", ContractsMaker, await Row("commencement-contract").Make(stage), "ContractId", another, "العقد"));
        besides.Add(await RefusedAsync("probation-of-another", ContractsMaker, await Row("probation-contract").Make(stage), "ContractId", another, "العقد"));
        var future = await GradeOfNoScaleInForceAsync(stage, async grade =>
            besides.Add(await RefusedAsync("grade-of-a-future-scale", PayrollProcessor, await Row("pay-change-grade").Make(stage), "ProposedPayGradeId", grade, "الدرجة المقترحة: ليست من سلّم")));

        var employee = await EmployeeFormAsync(stage);
        s.Checks(new { refused, besides, futureScale = future, employee });
        s.Steps($"""
            1. Each of the {Forms.Count} rows of the class's table with a value nobody has: the answer names the field in Arabic and the row is not written (or keeps what it held).
            2. Besides: an unreadable assignee leaves the old one; the system's own words for a deduction; a transfer whose source is not the employee's unit, and one from a unit to itself;
               a loan to the lender; a commencement and a probation on another's contract; a grade of a salary scale that starts in 2031 (made and removed by two people).
            3. The employee's form: ten digits, a number somebody has, a hire at fourteen, an empty first name: each refused by its field, nobody written.
            4. No refusal of the class is in English.
            """);
        s.Recorder.WriteResult("Pass");
    }

    /// <summary>A salary scale that starts in 2031 and its one grade, by two people; both are removed the same way after <paramref name="use"/>.</summary>
    private static async Task<object> GradeOfNoScaleInForceAsync(Stage s, Func<string, Task> use)
    {
        const string changes = "ui/payroll/PayrollReferenceChanges";
        var code = $"AC85-{s.Tag}";
        async Task DecidedAsync(string step, string page, string action, params (string Name, string Value)[] fields)
        {
            var asked = await s.MakeAsync(PayrollProcessor, step, page, action, [.. fields, ("Reason", $"{Ac} {step}"), ("LegalReference", Ac)]);
            var request = IdOf(asked);
            await s.MakeAsync(PayrollApprover, $"{step}-approve", $"{changes}/Details/{request:D}", $"{changes}/Approve/{request:D}", ("note", Ac));
        }

        await DecidedAsync("scale", "ui/payroll/SalaryScales/Create", "ui/payroll/SalaryScales/Create", ("Code", code), ("NameAr", "سلّم قبول يبدأ لاحقاً"), ("EffectiveFrom", "2031-01-01"), ("IsActive", "true"));
        var scale = await Id(PayrollDb, $"SELECT \"Id\" FROM \"SalaryScales\" WHERE \"Code\"='{code}';", "the future scale");
        await DecidedAsync("grade", $"ui/payroll/PayGrades/Create?scaleId={scale:D}", "ui/payroll/PayGrades/Create", ("SalaryScaleId", $"{scale:D}"), ("GradeCode", await GradeInForceAsync()),
            ("GradeNameAr", "درجة قبول"), ("BaseSalary", "2000000"), ("MinSalary", "1000000"), ("MaxSalary", "3000000"));
        var grade = await Id(PayrollDb, $"SELECT \"Id\" FROM \"PayGrades\" WHERE \"SalaryScaleId\"='{scale:D}';", "the future grade");
        try
        {
            await use($"{grade:D}");
        }
        finally
        {
            await DecidedAsync("grade-delete", $"ui/payroll/PayGrades/Delete/{grade:D}", $"ui/payroll/PayGrades/Delete/{grade:D}", ("Id", $"{grade:D}"));
            await DecidedAsync("scale-delete", $"ui/payroll/SalaryScales/Delete/{scale:D}", $"ui/payroll/SalaryScales/Delete/{scale:D}", ("Id", $"{scale:D}"));
        }

        var left = await Db(PayrollDb, $"SELECT count(*) FROM \"SalaryScales\" WHERE \"Id\"='{scale:D}';");
        Assert.Equal("0", left);
        return new { scale, left };
    }

    private static async Task<object> EmployeeFormAsync(Stage s)
    {
        const string page = "ui/hr-core/Employees/Create";
        var suffix = $"قبول-{s.Tag}";
        var somebody = AcceptanceSeedCatalog.GetEmployee(s.Worker).NationalId;
        var free = $"97{Random.Shared.NextInt64(100_000_000, 999_999_999)}";
        var good = Fields(("NationalId", free), ("FirstName", "حقل"), ("MiddleName", "اختبار"), ("LastName", suffix), ("BirthDate", "1990-05-20"), ("Gender", "Male"),
            ("MaritalStatus", "Single"), ("PrimaryOrgUnitId", $"{s.WorkerUnit:D}"), ("HireDate", Day(-30)), ("LegalRegimeId", "law50"));
        var central = await s.As(Central);
        var said = new List<object>();
        foreach (var (what, field, value, says) in new[]
                 {
                     ("ten-digits", "NationalId", "1234567890", "الرقم الوطني"), ("somebody-has-it", "NationalId", somebody, "يوجد موظف بهذا الرقم الوطني"),
                     ("hired-at-fourteen", "HireDate", "2004-05-21", "تاريخ التعيين"), ("no-first-name", "FirstName", "", "الاسم الأول"),
                 })
        {
            var answer = await central.PostAsync($"85b-employee-{what}", page, page, With(good, field, value));
            Assert.True(answer.Status == HttpStatusCode.OK && Refusals(answer.Html).Contains(says, StringComparison.Ordinal), $"{what} ({(int)answer.Status}): «{says}» is not among: {Refusals(answer.Html)}");
            NoEnglish(what, answer.Html);
            said.Add(new { what, field, status = (int)answer.Status });
        }

        Assert.Equal("0", await Core($"SELECT count(*) FROM \"Employees\" WHERE \"LastName\"='{suffix}';"));
        return said;
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    private const string Reference85 = "ui/hr-core/ReferenceCatalog";

    private static async Task<Guid> AddQualificationAsync(Stage s, string step, string code, params (string Name, string Value)[] dates) =>
        IdOf(await s.MakeAsync(Central, step, $"{Reference85}/Create?kind=Qualification&code={Uri.EscapeDataString(code)}", $"{Reference85}/Create",
            [("Kind", "Qualification"), ("Code", code), ("NameAr", $"مؤهل قبول {code}"), .. dates]));

    private static Task<ScreenPage> StopAsync(Stage s, string step, Guid entry) =>
        s.MakeAsync(Central, step, $"{Reference85}/Details/{entry:D}", $"{Reference85}/Deactivate/{entry:D}");

    /// <summary>A code somebody carries is ended by its last day, on its own page.</summary>
    private static Task<ScreenPage> EndAsync(Stage s, string step, Guid entry, string code) =>
        s.MakeAsync(Central, step, $"{Reference85}/Edit/{entry:D}", $"{Reference85}/Edit/{entry:D}",
            ("Id", $"{entry:D}"), ("Kind", "Qualification"), ("Code", code), ("NameAr", $"مؤهل قبول {code}"), ("ValidTo", Day(-1)));

    [SkippableFact]
    public async Task Ac85c_A_code_that_ended_is_neither_offered_nor_accepted_and_the_agencys_first_code_takes_nothing_away()
    {
        var s = await StartAsync("85c", "Three qualification codes: one stopped, one whose last day was yesterday, one in force; BACH is still offered; the stopped one brought back; a person whose service ended is not offered a device and is refused",
            Central, It);
        using var stage = await Stage.OpenAsync(s);
        var (stoppedCode, endedCode, liveCode) = ($"Q85S{stage.Tag}", $"Q85E{stage.Tag}", $"Q85L{stage.Tag}");
        s.Before(new { bach = await OffersAsync(Central, Reference("Qualification", "BACH"), "BACH") });

        var stopped = await AddQualificationAsync(stage, "stopped", stoppedCode);
        var ended = await AddQualificationAsync(stage, "ended", endedCode);
        var live = await AddQualificationAsync(stage, "live", liveCode);
        await StopAsync(stage, "stop", stopped);
        await EndAsync(stage, "end", ended, endedCode);
        object checks;
        try
        {
            Task<bool> Offered(string code) => OffersAsync(Central, Reference("Qualification", code), code);
            async Task<bool> Accepted(string what, string code)
            {
                var open = await Forms.Single(f => f.Key == "qualification-code").Make(stage);
                var answer = await (await stage.As(Central)).PostAsync($"85c-{what}", open.Page, open.Action, With(open.Fields, "QualificationCode", code));
                if (await open.Stored() == code)
                {
                    await open.PutBack!();
                    return true;
                }

                Assert.True(Refusals(answer.Html).Contains("رمز المؤهل: ", StringComparison.Ordinal), $"{code}: refused without its field's name: {Refusals(answer.Html)}");
                return false;
            }

            var offers = new { stopped = await Offered(stoppedCode), ended = await Offered(endedCode), live = await Offered(liveCode), bach = await Offered("BACH") };
            var accepts = new { stopped = await Accepted("stopped", stoppedCode), ended = await Accepted("ended", endedCode), live = await Accepted("live", liveCode) };
            Assert.Equal(new { stopped = false, ended = false, live = true, bach = true }, offers);
            Assert.Equal(new { stopped = false, ended = false, live = true }, accepts);

            await stage.MakeAsync(Central, "back", $"{Reference85}/Details/{stopped:D}", $"{Reference85}/Reactivate/{stopped:D}");
            var back = await Offered(stoppedCode);
            await StopAsync(stage, "stop-again", stopped);
            Assert.True(back, "The code brought back is not offered again.");

            // A person whose service ended: not in the list of a device's holder, and refused when posted.
            var leaverOffered = await OffersAsync(It, Employees(stage.Leaver), $"{stage.Leaver:D}");
            var device = await Forms.Single(f => f.Key == "device-holder").Make(stage);
            var refused = await (await stage.As(It)).PostAsync("85c-leaver", device.Page, device.Action, With(device.Fields, "AssignedTo", $"{stage.Leaver:D}"));
            Assert.False(leaverOffered, "A person whose service ended is offered as a device's holder.");
            Assert.True(Refusals(refused.Html).Contains("مخصص لـ: انتهت خدمة الموظف المختار", StringComparison.Ordinal), $"The leaver was not refused: {Refusals(refused.Html)}");
            Assert.Equal("", await device.Stored());
            checks = new { offers, accepts, broughtBackOffered = back, leaver = new { offered = leaverOffered, refused = (int)refused.Status } };
        }
        finally
        {
            await StopAsync(stage, "live-stop", live);
        }

        s.Checks(checks);
        s.Steps("""
            1. central-a adds three codes of qualifications: one is stopped before anybody carries it, one is ended by yesterday as its last day, one is in force.
            2. The picker's address offers the third and BACH, not the first two; a qualification is saved with the third only, and the two others are refused by the field's name.
            3. The stopped code is brought back and offered again, then stopped.
            4. A person whose service ended is not offered as a device's holder and is refused; no device is written.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac85e_A_branchs_user_neither_finds_nor_posts_a_person_of_another_branch()
    {
        var s = await StartAsync("85e", "a-homs-mgr does not find an employee of another branch as the leader of an inspection, and his id is refused; br1-mgr the same on a receipt's receiver",
            BranchManager, BranchStore, LogisticsChecker);
        using var stage = await Stage.OpenAsync(s);
        s.Before(new { persons = 2 });

        async Task<object> ReachAsync(string persona, Guid own, OpenForm open, string field)
        {
            Assert.True(await OffersAsync(persona, Employees(own, inService: false), $"{own:D}"), $"{persona} does not find an employee of the own branch.");
            var foreign = await OfBranchAsync(persona, outside: true);
            var (single, _) = await AskAsync(persona, Employees(foreign, inService: false));
            var found = await OffersByNameOfAsync(Central, persona, foreign);
            Assert.False(found, $"{persona} finds an employee of another branch.");
            var answer = await (await stage.As(persona)).PostAsync($"85e-{persona}", open.Page, open.Action, With(open.Fields, field, $"{foreign:D}"));
            // An id outside the reach is «not found», as every key of the scope's filter.
            Assert.True(answer.Status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound || Refusals(answer.Html).Length > 0, $"{persona}: the post answered {(int)answer.Status} without a refusal.");
            Assert.Equal(open.Before, await open.Stored());
            return new { persona, field, foundByName = found, single = (int)single, posted = (int)answer.Status };
        }

        static Task<Guid> OfBranchAsync(string persona, bool outside = false) => Id(CoreDb,
            $"SELECT e.\"Id\" FROM \"Employees\" e WHERE e.\"TenantId\"='{TenantA}' AND e.\"CurrentStatus\"=0 AND e.\"PrimaryOrgUnitId\" {(outside ? "NOT IN" : "IN")} (SELECT \"Id\" FROM \"OrgUnits\" WHERE \"MaterializedPath\" LIKE '%/{AcceptanceHarness.RequirePersona(persona).ScopeOrgUnitId}/%') ORDER BY e.\"NationalId\", e.\"Id\" LIMIT 1;",
            $"an employee {(outside ? "outside" : "of")} {persona}'s branch");

        var visit = await Forms.Single(f => f.Key == "inspection-leader").Make(stage);
        var inspection = await ReachAsync(BranchManager, await OfBranchAsync(BranchManager), visit, "LeadInspectorId");

        var receipt = await ReceiptAsync(stage, BranchStore, AcceptanceHarness.RequirePersona(BranchStore).ScopeOrgUnitId);
        var edit = new OpenForm($"ui/admin-logistics/ReceiptRecords/Edit/{receipt.Id:D}", $"ui/admin-logistics/ReceiptRecords/Edit/{receipt.Id:D}",
            Fields(("Id", $"{receipt.Id:D}"), ("SupplyOrderId", $"{receipt.Order:D}"), ("ReceivedAt", $"{Day(0)}T08:00"), ("ItemsReceived", receipt.Items)), $"{stage.Worker:D}", null, NewId(),
            Reads(LogisticsDb, $"SELECT \"ReceivedBy\"::text FROM \"ReceiptRecords\" WHERE \"Id\"='{receipt.Id:D}'"))
        {
            Before = await Db(LogisticsDb, $"SELECT COALESCE(\"ReceivedBy\"::text, '') FROM \"ReceiptRecords\" WHERE \"Id\"='{receipt.Id:D}';"),
        };
        var receiving = await ReachAsync(BranchStore, await OfBranchAsync(BranchStore), edit, "ReceivedBy");

        s.Checks(new { inspection, receiving });
        s.Steps("""
            1. Each of the two branch managers finds an employee of his own branch in the picker and not an employee of another branch, by that one's name.
            2. The id of that employee of another branch, posted as the inspection's leader and as the receipt's receiver, is refused; no visit is written and the receipt keeps its receiver.
            """);
        s.Recorder.WriteResult("Pass");
    }

    /// <summary>Whether <paramref name="persona"/> finds the employee by the name <paramref name="reader"/> reads (the name is never recorded).</summary>
    private static async Task<bool> OffersByNameOfAsync(string reader, string persona, Guid employee)
    {
        var (status, body) = await AskAsync(reader, $"ui/hr-core/api/lookup/employees/{employee:D}");
        Assert.Equal(HttpStatusCode.OK, status);
        var label = System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("label").GetString()!;
        var (_, found) = await AskAsync(persona, $"ui/hr-core/api/lookup/employees?q={Uri.EscapeDataString(label)}&pageSize=50");
        return found.Contains($"\"{employee:D}\"", StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac85f_An_old_value_is_marked_and_what_ended_after_it_was_chosen_is_kept()
    {
        var s = await StartAsync("85f", "Q-01 of the seed reads «قيمة قديمة», is refused as it is and saved with a choice; a code ended after it was chosen is kept; the device of a person who left keeps its holder; Q-02 is listed as unknown and, once added, saved unchanged",
            Central, It);
        using var stage = await Stage.OpenAsync(s);
        var central = await stage.As(Central);

        async Task<(Guid Id, Guid Employee, string Title)> CarrierAsync(string code)
        {
            var row = (await Core($"SELECT COALESCE((SELECT \"Id\"::text || '|' || \"EmployeeId\"::text || '|' || \"Title\" FROM \"Qualifications\" WHERE \"TenantId\"='{TenantA}' AND \"QualificationCode\"='{code}' ORDER BY \"Id\" LIMIT 1), '');")).Split('|');
            AcceptanceGate.RequireData(s.Recorder, row.Length == 3, $"لا مؤهل برمز {code}", $"The seed holds no qualification of the code {code}.");
            return (Guid.Parse(row[0]), Guid.Parse(row[1]), row[2]);
        }

        Task<ScreenPage> SaveAsync(string step, Guid id, Guid employee, string title, string code) =>
            central.PostAsync(step, $"ui/hr-core/Qualifications/Edit/{id:D}", $"ui/hr-core/Qualifications/Edit/{id:D}",
                Fields(("Id", $"{id:D}"), ("EmployeeId", $"{employee:D}"), ("Title", title), ("QualificationCode", code)));
        Task<string> CodeOf(Guid id) => Core($"SELECT \"QualificationCode\" FROM \"Qualifications\" WHERE \"Id\"='{id:D}';");

        // 1. A code nobody defined.
        var old = await CarrierAsync("Q-01");
        var list = await central.GetAsync("85f-list", $"ui/hr-core/Qualifications?employeeId={old.Employee:D}");
        var form = await central.GetAsync("85f-form", $"ui/hr-core/Qualifications/Edit/{old.Id:D}");
        var onForm = await OldValueInBrowserAsync(stage, $"/ui/hr-core/Qualifications/Edit/{old.Id:D}", "QualificationCode");
        var asItIs = await SaveAsync("85f-as-it-is", old.Id, old.Employee, old.Title, "Q-01");
        var afterRefusal = await CodeOf(old.Id);
        await SaveAsync("85f-chosen", old.Id, old.Employee, old.Title, "BACH");
        Assert.True(list.Says("قيمة قديمة (Q-01)"), "The list does not mark Q-01 as an old value.");
        Assert.True(form.Status == HttpStatusCode.OK && onForm.Contains("قيمة قديمة", StringComparison.Ordinal), $"The form does not mark Q-01 as an old value: {onForm}");
        Assert.True(Refusals(asItIs.Html).Contains("رمز المؤهل: ", StringComparison.Ordinal) && afterRefusal == "Q-01", $"Q-01 was not refused as it is: {Refusals(asItIs.Html)}");
        Assert.Equal("BACH", await CodeOf(old.Id));

        // 2. A code that ended after it was chosen.
        var code = $"Q85K{stage.Tag}";
        var entry = await AddQualificationAsync(stage, "kept", code);
        var kept = await Forms.Single(f => f.Key == "qualification-code").Make(stage);
        await stage.MakeAsync(Central, "kept-save", kept.Page, kept.Action, [.. kept.Fields.Select(f => (f.Key, f.Value)), ("QualificationCode", code)]);
        var keptId = await Id(CoreDb, $"SELECT \"Id\" FROM \"Qualifications\" WHERE \"Title\"='{kept.Fields["Title"]}';", "the qualification");
        await EndAsync(stage, "kept-end", entry, code);
        var unchanged = await SaveAsync("85f-unchanged", keptId, stage.Worker, kept.Fields["Title"], code);
        Assert.True(unchanged.Status is HttpStatusCode.Redirect or HttpStatusCode.Found && await CodeOf(keptId) == code, $"The code that ended was not kept: {Refusals(unchanged.Html)}");
        await kept.PutBack!();
        await StopAsync(stage, "kept-stop", entry);

        // 3. The device of a person who has left.
        var leavers = (await Core($"SELECT string_agg(\"Id\"::text, ''',''') FROM \"Employees\" WHERE \"TenantId\"='{TenantA}' AND \"CurrentStatus\" IN (2, 3);")).Trim('\'');
        var device = (await Db(ItDb, "SELECT COALESCE((SELECT \"Id\"::text || '|' || \"AssignedTo\"::text || '|' || \"DeviceType\"::text || '|' || \"Status\"::text || '|' || COALESCE(\"SerialNumber\", '') FROM \"UserDevices\" " +
                                     $"WHERE \"PendingSeparationRecordId\" IS NULL AND \"AssignedTo\" IN ('{leavers}') ORDER BY \"AssetTag\" LIMIT 1), '');")).Split('|');
        AcceptanceGate.RequireData(s.Recorder, device.Length == 5, "لا جهاز بيد موظف انتهت خدمته", "The seed holds no device of a person whose service ended.");
        async Task<ScreenPage> DeviceAsync(string step, string serial) => await (await stage.As(It)).PostAsync(step, $"ui/it-infra/UserDevices/Edit/{device[0]}", $"ui/it-infra/UserDevices/Edit/{device[0]}",
            Fields(("AssignedTo", device[1]), ("DeviceType", device[2]), ("SerialNumber", serial), ("Status", device[3])));
        var edited = await DeviceAsync("85f-device", $"{device[4]}-85");
        var held = await Db(ItDb, $"SELECT \"AssignedTo\"::text || '|' || \"SerialNumber\" FROM \"UserDevices\" WHERE \"Id\"='{device[0]}';");
        await DeviceAsync("85f-device-back", device[4]);
        Assert.True(held == $"{device[1]}|{device[4]}-85", $"The leaver's device was not edited, or changed hands ({(int)edited.Status}): {Refusals(edited.Html)}");

        // 4. A code many carry and nobody defined: one act for them all.
        var used = await CarrierAsync("Q-02");
        var page = await central.GetAsync("85f-unknown", $"{Reference85}?Kind=Qualification");
        Assert.True(page.Says("رموز مستعملة غير معرّفة في المرجع") && page.Says("Q-02"), "The reference's page does not list Q-02 as used and unknown.");
        var added = await AddQualificationAsync(stage, "q02", "Q-02");
        var carried = await SaveAsync("85f-q02", used.Id, used.Employee, used.Title, "Q-02");
        var carriedCode = await CodeOf(used.Id);
        var carriedStop = await central.PostAsync("85f-q02-stop", $"{Reference85}/Details/{added:D}", $"{Reference85}/Deactivate/{added:D}");
        await EndAsync(stage, "q02-end", added, "Q-02");
        Assert.True(carried.Status is HttpStatusCode.Redirect or HttpStatusCode.Found && carriedCode == "Q-02", $"Q-02 was refused after it was added: {Refusals(carried.Html)}");
        Assert.True(carriedStop.Location?.Contains("/Details/", StringComparison.OrdinalIgnoreCase) == true, "A code that is carried was stopped.");

        s.Checks(new
        {
            unknown = new { listed = list.Says("قيمة قديمة (Q-01)"), form = onForm.Contains("قيمة قديمة", StringComparison.Ordinal), asItIs = (int)asItIs.Status, kept = afterRefusal, chosen = await CodeOf(old.Id) },
            ended = new { kept = (int)unchanged.Status },
            leaversDevice = new { edited = (int)edited.Status, holderKept = held.StartsWith(device[1], StringComparison.OrdinalIgnoreCase) },
            added = new { code = carriedCode, saved = (int)carried.Status, stopped = await Core($"SELECT (NOT \"IsActive\")::text FROM \"ReferenceCatalogEntries\" WHERE \"Id\"='{added:D}';") },
        });
        s.Steps("""
            1. A qualification of the seed with Q-01: its list and its form say «قيمة قديمة»; saved as it is, it is refused by the field's name; with BACH chosen it is saved.
            2. A qualification recorded with a code in force, which is then ended by its last day: saved unchanged, it keeps the code. The qualification is deleted and the code stopped.
            3. The device of a person whose service ended is edited and he stays its holder; its number is put back.
            4. The reference's page lists Q-02 among the codes used and not defined; central-a adds it; a qualification that carries it is saved unchanged; it cannot be stopped while carried, and is ended by its last day.
            """);
        s.Recorder.WriteResult("Pass");
    }
}
