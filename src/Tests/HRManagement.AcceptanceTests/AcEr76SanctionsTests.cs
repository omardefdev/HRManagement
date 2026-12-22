using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.DisciplineJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-ER-76 (PLAN-76) on the production-like stack, the applications on their roles under forced RLS: the legal ladder of sanctions and its
/// effects. A catalogue published only after three different people and through the certification gate; a decision names a lab type of the
/// published catalogue and its effect happens once in each service — installments under the cap in Payroll, a suspension that starts and ends
/// by itself in HR.Core, a promotion refused while its block is in force, one archive record with no free text, the dismissal's draft at
/// finality — and an appeal that revokes an executed decision returns what a run applied, once. Every scenario makes its own employees,
/// inquiries and decisions and builds every date from today; time passes only by the indexed fixtures AC-ER-76-sanction-aged and
/// AC-ER-75-notification-aged on the class's own rows. The class's payroll month is the registry's «installment-month»: its run is
/// calculated to read the class's own lines, then cancelled through PLAN-56's API.
/// </summary>
[Trait("Plan", "76")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcEr76SanctionsTests
{
    private const string Ac = "AC-ER-76";
    private const string Movements = "a-movements";
    private const string ArchiveReader = "a-archive";
    private const string Processor = "payroll-processor";
    private const string ExpediteReason = "خطر جسيم على سلامة العمل أثناء التحقيق";
    private const string OtherRegime = "special_judiciary";

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(240);
    private static readonly Guid TenantA = AcceptanceSeedIds.AgencyAId;

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static Task<string> Pay(string sql) => ScalarAsync("payroll_db", sql);
    private static Task<string> Core(string sql) => ScalarAsync("hr_core_db", sql);
    private static Task<string> Comp(string sql) => ScalarAsync("compliance_db", sql);
    private static Task<string> Arc(string sql) => ScalarAsync("archive_db", sql);

    private static string N(Guid id) => id.ToString("N");

    /// <summary>An employee of agency A by the hire path (his contract active, his pay profile priced, his record law50), started 60 days ago.</summary>
    private static async Task<Guid> PaidHireAsync(Sep60Scenario s, string tag) =>
        (await AcceptanceLeaverFixture.HiredAsync($"76{tag}", Today().AddDays(-60), s.Recorder)).EmployeeId;

    private static string[] ChainOf(string code) => code switch
    {
        LabSuspension10 => [Reviewer, Approver, Authority],
        LabDismiss => [Reviewer, LegalReview, Approver, Authority],
        _ => [Reviewer, Approver]
    };

    private static Task<long> PublishedAsync(Guid action) =>
        CountAsync("compliance_db", $"SELECT CASE WHEN \"OutcomePublishedAt\" IS NULL THEN 0 ELSE 1 END FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';");

    /// <summary>A decision of <paramref name="code"/> on a closed inquiry, expedited with its reason, approved by its chain: its effect leaves now.</summary>
    private static async Task<Guid> ExecutedAsync(Sep60Scenario s, Guid employee, string code, string tag, string? notes = null)
    {
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, tag);
        var (action, instance) = await DecisionAsync(s.Recorder, inquiry, code, tag, expedited: true, reason: ExpediteReason, notes: notes);
        await ApproveChainAsync(s.Recorder, action, instance, ChainOf(code));
        Assert.Equal(1, await PollAsync(() => PublishedAsync(action), 1, Window));
        return action;
    }

    /// <summary>Polls until <paramref name="read"/> is at least <paramref name="minimum"/> (a suspension across a month's end writes a row a month).</summary>
    private static async Task<bool> AtLeastAsync(Func<Task<long>> read, long minimum, TimeSpan window)
    {
        var deadline = DateTime.UtcNow + window;
        while (await read() < minimum)
        {
            if (DateTime.UtcNow > deadline)
                return false;
            await Task.Delay(TimeSpan.FromSeconds(3));
        }

        return true;
    }

    private static Task<long> InstallmentsAsync(Guid action) =>
        CountAsync("payroll_db", $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SourceReference\" LIKE 'DISC:{N(action)}:I:%';");

    /// <summary>Installments in order: amount@yyyy-MM, comma-separated.</summary>
    private static async Task<IReadOnlyList<(decimal Amount, DateOnly Month)>> InstallmentRowsAsync(Guid action)
    {
        var text = await Pay("SELECT coalesce(string_agg(\"Amount\"::text || '@' || to_char(\"DueDate\", 'YYYY-MM'), ',' ORDER BY \"InstallmentNumber\"), 'none') " +
                             $"FROM \"DeductionRecords\" WHERE \"SourceReference\" LIKE 'DISC:{N(action)}:I:%';");
        if (text == "none")
            return [];
        return text.Split(',').Select(p => p.Split('@'))
            .Select(p => (decimal.Parse(p[0], CultureInfo.InvariantCulture), AcceptancePayrollMonths.Month(p[1])))
            .ToList();
    }

    private static Task<decimal> BaseAsync(Guid employee) => AcMov73FinancialEffectTests.ActiveProfileAsync(employee).ContinueWith(t => t.Result.Base);

    /// <summary>
    /// The working days of [from, to] by a configuration as Payroll counts them (<c>PayrollPeriodRules.CountWorkingDays</c>): its non-working
    /// weekdays (Friday and Saturday when none is given) and its holidays — the version's own, and the agency's general ones for a legacy version.
    /// </summary>
    private static async Task<Func<DateOnly, DateOnly, int>> WorkingDaysAsync(string configurationId, string nonWorkingDays, bool legacy)
    {
        var weekend = nonWorkingDays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => Enum.TryParse<DayOfWeek>(d, ignoreCase: true, out var day) ? day : (DayOfWeek?)null)
            .OfType<DayOfWeek>()
            .ToHashSet();
        if (weekend.Count == 0)
            weekend = [DayOfWeek.Friday, DayOfWeek.Saturday];
        var text = await Pay("SELECT coalesce(string_agg(\"Date\"::text || '#' || \"IsRecurring\"::text, '~'), '') FROM \"OfficialHolidays\" " +
                             $"WHERE \"TenantId\"='{TenantA:D}' AND (\"PayrollConfigurationId\"='{configurationId}'" +
                             (legacy ? " OR \"PayrollConfigurationId\" IS NULL);" : ");"));
        var holidays = text.Split('~', StringSplitOptions.RemoveEmptyEntries)
            .Select(h => h.Split('#'))
            .Select(h => (Day: DateOnly.Parse(h[0], CultureInfo.InvariantCulture), Recurring: h[1] == "true"))
            .ToList();
        bool Holiday(DateOnly d) => holidays.Any(h => h.Recurring ? h.Day.Month == d.Month && h.Day.Day == d.Day : h.Day == d);
        return (from, to) =>
        {
            var count = 0;
            for (var d = from; d <= to; d = d.AddDays(1))
            {
                if (!weekend.Contains(d.DayOfWeek) && !Holiday(d))
                    count++;
            }

            return count;
        };
    }

    private static void Near(decimal expected, decimal actual, string what) =>
        Assert.True(Math.Abs(expected - actual) <= 1m, $"{what}: {actual} is not {expected} (rounded by the configuration).");

    private static Task<HttpClient> ProcessorAsync() =>
        AcceptanceHarness.CreatePayrollClientAsync(AcceptanceHarness.RequirePersona(Processor), Guid.NewGuid().ToString("D"));

    private static async Task CalculateAsync(HttpClient processor, Sep60Scenario s, string run, string step)
    {
        using var calculated = await processor.PostAsync($"api/payroll/runs/{run}/calculate", JsonContent.Create(new { }));
        var body = await calculated.Content.ReadAsStringAsync();
        s.Recorder.CaptureHttp(step, "POST", $"/api/payroll/runs/{run}/calculate", (int)calculated.StatusCode, body.Length > 300 ? body[..300] : body);
        Assert.True(calculated.StatusCode == HttpStatusCode.OK, $"{step}: the calculation answered {(int)calculated.StatusCode}: {body}");
    }

    /// <summary>The employee's disciplinary lines in a run: amount|name, the largest first (a deduction line is stored negative).</summary>
    private static async Task<IReadOnlyList<string>> DisciplinaryLinesAsync(string run, Guid employee)
    {
        var text = await Pay(
            "SELECT coalesce(string_agg((-c.\"Amount\")::text || '|' || c.\"ComponentName\", '~' ORDER BY c.\"Amount\"), 'none') FROM \"SalaryLineComponents\" c " +
            $"JOIN \"SalaryLines\" l ON l.\"Id\" = c.\"SalaryLineId\" WHERE l.\"PayrollRunId\"='{run}' AND l.\"EmployeeId\"='{employee:D}' " +
            $"AND c.\"ReferenceId\" IN (SELECT d.\"Id\" FROM \"DeductionRecords\" d WHERE d.\"EmployeeId\"='{employee:D}' AND d.\"SourceReference\" LIKE 'DISC:%');");
        return text == "none" ? [] : text.Split('~');
    }

    private static async Task<object> AgeSanctionAsync(EvidenceRecorder recorder, Guid action, int days)
    {
        var (exit, output) = await AcceptanceMessagingHelper.RunScriptAsync("acceptance-er076-age-sanction.ps1",
            ("TenantId", TenantA.ToString("D")), ("ActionId", action.ToString("D")), ("Days", days.ToString(CultureInfo.InvariantCulture)),
            ("EvidenceDir", recorder.Folder));
        Assert.True(exit == 0, $"acceptance-er076-age-sanction.ps1 failed: {output}");
        using var report = AcceptanceMessagingHelper.TryParseJson(output);
        Assert.NotNull(report);
        return AcceptanceFixtureEvidence.Expect(report.RootElement.GetProperty("fixture"), "AC-ER-76-sanction-aged");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task AcEr76a_A_catalogue_is_published_only_after_three_people_and_a_type_with_an_effect_only_on_a_certified_source()
    {
        var s = await StartAsync("76a",
            "AC-ER-76a: a draft for a regime no decision of the class uses, with one type without an effect: reviewed by a-compliance-2, certified by " +
            "a-er-authority, published by a-compliance-2 — the lab version superseded; negative: the editor's own review and certification are " +
            "refused, a deduction type on Law 50's placeholder hash is refused at publishing, and a decision naming that draft's type is refused",
            Maker, Reviewer, Authority, Investigator, Custodian, Central);
        s.Steps($"""
            1. a-compliance creates a draft for {OtherRegime} (cap 20 %) and adds one type without an effect (SYR-LAW-50-2004, article 137).
            2. Negative: a-compliance reviews his own draft → refused («لا يراجع السلّم ولا يصادق عليه ولا ينشره من حرّره»); he certifies it → refused
               at the gateway (not his role); the draft stays a draft (psql).
            3. a-compliance-2 reviews it; a-er-authority certifies it from its details page; a-compliance-2 publishes it → published, and the
               regime's lab version superseded (psql).
            4. Negative: a second draft with a deduction type citing SYR-LAW-50-2004 (its hash a placeholder), reviewed and certified by the two
               others, is refused at publishing by the gate («لا يُنشر نوع ذو أثر قبل توثيق مرجعه القانوني أو استثناء نافذ»); it stays certified.
            5. Negative: a decision naming that draft's type on a closed inquiry is refused, and no decision exists for the employee (psql).
            """);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var labBefore = await Comp($"SELECT coalesce((SELECT \"Id\"::text FROM \"DisciplinaryCatalogVersions\" WHERE \"TenantId\"='{TenantA:D}' " +
                                   $"AND \"LegalRegimeId\"='{OtherRegime}' AND \"State\"=3 LIMIT 1), 'none');");
        string VersionState(Guid v) => Comp($"SELECT \"State\"::text FROM \"DisciplinaryCatalogVersions\" WHERE \"Id\"='{v:D}';").GetAwaiter().GetResult();

        async Task<Guid> DraftAsync(ScreenSession maker, string step, decimal cap)
        {
            var created = await maker.PostAsync(step, "ui/compliance/DisciplinaryCatalog", "ui/compliance/DisciplinaryCatalog/Create",
                new Dictionary<string, string> { ["LegalRegimeId"] = OtherRegime, ["MonthlyDeductionCapPercent"] = cap.ToString(CultureInfo.InvariantCulture) });
            var id = Regex.Match(created.Location ?? "", @"/DisciplinaryCatalog/Details/([0-9a-fA-F-]{36})");
            Assert.True(id.Success, $"{step}: no draft: {(int)created.Status} {created.Alerts}");
            return Guid.Parse(id.Groups[1].Value);
        }

        Dictionary<string, string> TypeFields(string code, int rank, string name, int category, string? deduction = null, string? months = null)
        {
            var fields = new Dictionary<string, string>
            {
                ["Code"] = code,
                ["Rank"] = rank.ToString(CultureInfo.InvariantCulture),
                ["NameAr"] = name,
                ["Category"] = category.ToString(CultureInfo.InvariantCulture),
                ["LegalSourceId"] = "SYR-LAW-50-2004",
                ["Article"] = "137"
            };
            if (deduction is not null)
                fields["DeductionPercent"] = deduction;
            if (months is not null)
                fields["DeductionMonths"] = months;
            return fields;
        }

        string Details(Guid v) => $"ui/compliance/DisciplinaryCatalog/Details/{v:D}";

        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        using var reviewer = await ScreenSession.OpenAsync(Reviewer, s.Recorder);
        using var authority = await ScreenSession.OpenAsync(Authority, s.Recorder);

        var draft = await DraftAsync(maker, "draft-1", 20m);
        await maker.PostAsync("type-1", Details(draft), $"ui/compliance/DisciplinaryCatalog/AddType/{draft:D}",
            TypeFields($"AC76-W-{suffix}", 1, "تنبيه خطي", 0));
        var ownReview = await maker.PostAsync("own-review", Details(draft), $"ui/compliance/DisciplinaryCatalog/Review/{draft:D}");
        var ownCertify = await maker.PostAsync("own-certify", Details(draft), $"ui/compliance/DisciplinaryCatalog/Certify/{draft:D}");
        var stateAfterOwn = VersionState(draft);
        Assert.True(ownReview.Says("لا يراجع السلّم ولا يصادق عليه ولا ينشره من حرّره"), $"No refusal of the editor's review: {ownReview.Alerts}");
        Assert.True((int)ownCertify.Status >= 400 || ownCertify.Says("لا يراجع السلّم"), $"The editor's certification was not refused: {(int)ownCertify.Status}");
        Assert.Equal("0", stateAfterOwn);

        await reviewer.PostAsync("review", Details(draft), $"ui/compliance/DisciplinaryCatalog/Review/{draft:D}");
        Assert.Equal("1", VersionState(draft));
        await authority.PostAsync("certify", Details(draft), $"ui/compliance/DisciplinaryCatalog/Certify/{draft:D}");
        Assert.Equal("2", VersionState(draft));
        await reviewer.PostAsync("publish", Details(draft), $"ui/compliance/DisciplinaryCatalog/Publish/{draft:D}");
        Assert.Equal("3", VersionState(draft));
        var superseded = Guid.TryParse(labBefore, out var lab) ? VersionState(lab) : "none";
        Assert.True(superseded is "4" or "none", $"The regime's earlier published version is {superseded}, not superseded.");
        Assert.Equal(1, await CountAsync("compliance_db", $"SELECT count(*) FROM \"DisciplinaryCatalogVersions\" WHERE \"TenantId\"='{TenantA:D}' " +
                                                          $"AND \"LegalRegimeId\"='{OtherRegime}' AND \"State\"=3;"));

        // The gate: a deduction on a placeholder hash, reviewed and certified by the two others, is refused at publishing.
        var second = await DraftAsync(maker, "draft-2", 20m);
        await maker.PostAsync("type-2", Details(second), $"ui/compliance/DisciplinaryCatalog/AddType/{second:D}",
            TypeFields($"AC76-D-{suffix}", 1, "حسم تجريبي", 0, "5", "2"));
        await reviewer.PostAsync("review-2", Details(second), $"ui/compliance/DisciplinaryCatalog/Review/{second:D}");
        await authority.PostAsync("certify-2", Details(second), $"ui/compliance/DisciplinaryCatalog/Certify/{second:D}");
        Assert.Equal("2", VersionState(second));
        var gated = await reviewer.PostAsync("publish-2", Details(second), $"ui/compliance/DisciplinaryCatalog/Publish/{second:D}");
        Assert.True(gated.Says("لا يُنشر نوع ذو أثر قبل توثيق مرجعه القانوني أو استثناء نافذ"), $"No refusal by the gate: {gated.Alerts}");
        Assert.Equal("2", VersionState(second));

        // A decision naming that draft's type is refused.
        var employee = await HireAsync(s.Recorder, "a");
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, "a");
        var draftType = await Comp($"SELECT \"Id\"::text FROM \"DisciplinarySanctionTypes\" WHERE \"CatalogVersionId\"='{second:D}' LIMIT 1;");
        var fields = DecisionFields(inquiry, LabWarn, "نوع من مسودة");
        fields["SanctionTypeId"] = draftType;
        var refused = await maker.PostAsync("decision-draft-type", "ui/compliance/DisciplinaryActions/Create", "ui/compliance/DisciplinaryActions/Create", fields);
        Assert.True(refused.Says("نوع العقوبة ليس من سلّم منشور نافذ لنظام خدمة الموظف"), $"No refusal of a draft's type: {refused.Alerts}");
        Assert.Equal(0, await CountAsync("compliance_db", $"SELECT count(*) FROM \"DisciplinaryActions\" WHERE \"EmployeeId\"='{employee:D}';"));

        s.Checks(new
        {
            draft,
            stateAfterOwn,
            ownCertify = (int)ownCertify.Status,
            published = VersionState(draft),
            labBefore,
            superseded,
            gated = new { second, state = VersionState(second) },
            decisionRefused = refused.Alerts
        });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task AcEr76b_A_deduction_becomes_three_installments_and_a_second_one_is_cut_to_the_cap()
    {
        var s = await StartAsync("76b",
            "AC-ER-76b: LAB-DED-10x3 approved → one schedule and three installments of 10 % of the base, one a month from the installment month; " +
            "a second decision LAB-DED-20x2 → two installments of 15 % (the cap is 25 %); the month's run holds the two disciplinary lines and " +
            "takes those two rows only, once: a second calculation of the frozen run is refused, and its cancellation frees them",
            Maker, Reviewer, Approver, Investigator, Custodian, Central, Processor);
        s.Steps("""
            1. An employee by the hire path (contract active, pay profile priced); an inquiry closed with its record; LAB-DED-10x3 expedited,
               approved by a-compliance-2 and a-management-approver.
            2. Within 240 s payroll_db holds one DisciplinaryDeductionSchedules row and three DeductionRecords DISC:{decision}:I:…, each 10 % of the
               base, due in three consecutive months from the installment month (the current month, or the next when it has a calculated run).
            3. A second decision LAB-DED-20x2 on the same employee → two installments of 15 % of the base in the same two first months.
            4. payroll-processor creates and calculates the regular run of the installment month: the employee's line has the two disciplinary
               lines (10 % and 15 %), named in Arabic; the month's two rows carry the run (AppliedInRunId), the later months' three are free.
            5. Negative: a second calculation of the run → refused (its results are frozen at the calculation), the lines unchanged.
            6. The run is cancelled through the API → the month's two rows are free again.
            """);
        var employee = await PaidHireAsync(s, "b");
        var baseSalary = await BaseAsync(employee);
        var first = await ExecutedAsync(s, employee, LabDeduction10x3, "b1");
        Assert.Equal(3, await PollAsync(() => InstallmentsAsync(first), 3, Window));
        Assert.Equal(1, await CountAsync("payroll_db", $"SELECT count(*) FROM \"DisciplinaryDeductionSchedules\" WHERE \"ActionId\"='{first:D}';"));
        var firstRows = await InstallmentRowsAsync(first);
        foreach (var row in firstRows)
            Near(baseSalary * 0.10m, row.Amount, "a 10 % installment");
        var month = firstRows[0].Month;
        Assert.Equal([month, month.AddMonths(1), month.AddMonths(2)], firstRows.Select(r => r.Month));
        Assert.True(month == AcceptancePayrollMonths.CurrentMonth || month == AcceptancePayrollMonths.CurrentMonth.AddMonths(1),
            $"The installment month {AcceptancePayrollMonths.Ym(month)} is neither the current month nor the next.");

        var second = await ExecutedAsync(s, employee, LabDeduction20x2, "b2");
        Assert.Equal(2, await PollAsync(() => InstallmentsAsync(second), 2, Window));
        var secondRows = await InstallmentRowsAsync(second);
        foreach (var row in secondRows)
            Near(baseSalary * 0.15m, row.Amount, "a 20 % installment cut to the cap's room");
        Assert.Equal([month, month.AddMonths(1)], secondRows.Select(r => r.Month));

        using var processor = await ProcessorAsync();
        string? run = null;
        IReadOnlyList<string> lines, again;
        long taken, free, refusedStatus;
        var rowsOf = $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"EmployeeId\"='{employee:D}' AND \"SourceReference\" LIKE 'DISC:%:I:%' ";
        try
        {
            await AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(TenantA.ToString("D"));
            (_, run, _) = await AcceptancePayrollMonths.CreateRunAsync(processor, s.Recorder, "76b", [month]);
            await CalculateAsync(processor, s, run, "calculate");
            lines = await DisciplinaryLinesAsync(run, employee);
            taken = await CountAsync("payroll_db", rowsOf + $"AND \"AppliedInRunId\"='{run}';");
            free = await CountAsync("payroll_db", rowsOf + "AND \"AppliedInRunId\" IS NULL;");

            // Negative: the calculation froze the results, so the run is never calculated again (a row is taken once).
            using (var refused = await processor.PostAsync($"api/payroll/runs/{run}/calculate", JsonContent.Create(new { })))
            {
                var body = await refused.Content.ReadAsStringAsync();
                s.Recorder.CaptureHttp("calculate-again-refused", "POST", $"/api/payroll/runs/{run}/calculate", (int)refused.StatusCode,
                    body.Length > 300 ? body[..300] : body);
                refusedStatus = (long)refused.StatusCode;
                Assert.True(refused.StatusCode == HttpStatusCode.BadRequest && body.Contains("تجميد النتائج", StringComparison.Ordinal),
                    $"A second calculation of the frozen run was not refused: {(int)refused.StatusCode} {body}");
            }

            again = await DisciplinaryLinesAsync(run, employee);
        }
        finally
        {
            if (run is not null)
                await AcceptancePayrollMonths.CancelRunAsync(processor, s.Recorder, "76b-cleanup", run, "AC-ER-76b: a calculation to read the employee's lines");
        }

        Assert.Equal(2, lines.Count);
        Assert.Equal(lines, again);
        Assert.Equal(2, taken);
        Assert.Equal(3, free);
        var released = await CountAsync("payroll_db", rowsOf + $"AND \"AppliedInRunId\"='{run}';");
        Assert.Equal(0, released);
        Assert.Equal(5, await CountAsync("payroll_db", rowsOf + $"AND split_part(\"SourceReference\", ':', 2) IN ('{N(first)}','{N(second)}');"));
        Near(baseSalary * 0.15m, decimal.Parse(lines[0].Split('|')[0], CultureInfo.InvariantCulture), "the 15 % line");
        Near(baseSalary * 0.10m, decimal.Parse(lines[1].Split('|')[0], CultureInfo.InvariantCulture), "the 10 % line");
        Assert.Contains(lines, l => l.Contains("القسط 1 من 3", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("DisciplinaryDeduction", StringComparison.Ordinal));
        s.Checks(new { employee, baseSalary, first, second, month = AcceptancePayrollMonths.Ym(month), firstRows, secondRows, run, lines, again, taken, free, refusedStatus, released });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task AcEr76c_A_suspension_starts_with_the_effect_its_days_are_priced_and_it_ends_by_itself_once()
    {
        var s = await StartAsync("76c",
            "AC-ER-76c: LAB-SUSP-10 approved by the major chain → Suspended in HR.Core with one sanction row and its history row, and Payroll's " +
            "unpaid days adding up to the suspension's days and their wage; negative: a manual lift is refused; the fixture moves the row back eleven " +
            "days → the return job makes him Active once, still so after two more passes",
            Maker, Reviewer, Approver, Authority, Investigator, Custodian, Central);
        s.Steps("""
            1. An employee by the hire path; LAB-SUSP-10 expedited, approved by a-compliance-2, a-management-approver and a-er-authority.
            2. Within 240 s hr_core_db: CurrentStatus 1 (Suspended), one ActiveSanctions row (last day = effect's day + 9), one history row
               «وقف عن العمل بقرار تأديبي: …»; payroll_db: the rows DISC:{decision}:S:… whose days add up to the suspension's days on the stack's
               basis and whose amounts are those days' wage.
            3. Negative: central-a posts his Employees/Edit form with CurrentStatus=Active → refused («الموظف موقوف بقرار تأديبي حتى …»), still
               Suspended, no new history row.
            4. The indexed fixture AC-ER-76-sanction-aged moves the row back eleven days; within 240 s (the job runs every minute) he is Active
               with one more history row, and after two more passes still Active with no further row.
            """);
        var employee = await PaidHireAsync(s, "c");
        var baseSalary = await BaseAsync(employee);
        var action = await ExecutedAsync(s, employee, LabSuspension10, "c");
        Task<long> Status() => CountAsync("hr_core_db", $"SELECT \"CurrentStatus\" FROM \"Employees\" WHERE \"Id\"='{employee:D}';");
        Assert.Equal(1, await PollAsync(Status, 1, Window));
        Assert.Equal(1, await CountAsync("hr_core_db", $"SELECT count(*) FROM \"ActiveSanctions\" WHERE \"ActionId\"='{action:D}' AND \"SuspensionApplied\";"));
        var history = $"SELECT count(*) FROM \"EmploymentStatusHistories\" WHERE \"EmployeeId\"='{employee:D}'";
        Assert.Equal(1, await CountAsync("hr_core_db", history + " AND \"NewStatus\"='Suspended' AND \"Reason\" LIKE 'وقف عن العمل بقرار تأديبي%';"));
        var dates = (await Core($"SELECT \"EffectFrom\"::text || '|' || \"SuspensionLastDay\"::text FROM \"ActiveSanctions\" WHERE \"ActionId\"='{action:D}';")).Split('|');
        Assert.Equal(DateOnly.Parse(dates[0], CultureInfo.InvariantCulture).AddDays(9), DateOnly.Parse(dates[1], CultureInfo.InvariantCulture));

        Assert.True(await AtLeastAsync(() => CountAsync("payroll_db", $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SourceReference\" LIKE 'DISC:{N(action)}:S:%';"), 1, Window),
            "Payroll wrote no unpaid days for the suspension.");
        var unpaid = (await Pay("SELECT string_agg(\"Amount\"::text || '#' || \"Reason\" || '#' || \"SourceReference\", '~' ORDER BY \"SourceReference\") " +
                                $"FROM \"DeductionRecords\" WHERE \"SourceReference\" LIKE 'DISC:{N(action)}:S:%';")).Split('~');
        var days = unpaid.Sum(r => int.Parse(Regex.Match(r, @"\((\d+) يوم\)").Groups[1].Value, CultureInfo.InvariantCulture));
        var total = unpaid.Sum(r => decimal.Parse(r.Split('#')[0], CultureInfo.InvariantCulture));
        var basis = (await Pay("SELECT coalesce((SELECT \"ProrationDaysBasis\" || '|' || \"DailyRateDivisor\"::text || '|' || \"Id\"::text || '|' || " +
                               "coalesce(\"NonWorkingDays\", '') || '|' || \"HashSchemaVersion\"::text FROM \"PayrollConfigurations\" " +
                               $"WHERE \"TenantId\"='{TenantA:D}' AND \"IsActive\" AND \"PublicationStatus\"='Published' ORDER BY \"EffectiveFrom\" DESC LIMIT 1), 'none');")).Split('|');
        if (basis[0] == "Calendar30")
        {
            Assert.Equal(10, days);
            Assert.True(Math.Abs(baseSalary / int.Parse(basis[1], CultureInfo.InvariantCulture) * 10 - total) <= unpaid.Length,
                $"The ten days' wage is {total}, not the base ÷ {basis[1]} × 10.");
        }
        else
        {
            // The working-days basis: each month's row prices the suspension's working days in it at the base ÷ that month's working days,
            // by the configuration's non-working days and holidays — as an absent day is priced.
            Assert.True(basis.Length == 5, $"No published configuration of agency A to read the basis from: {string.Join('|', basis)}");
            var working = await WorkingDaysAsync(basis[2], basis[3], int.Parse(basis[4], CultureInfo.InvariantCulture) < 2);
            var start = DateOnly.Parse(dates[0], CultureInfo.InvariantCulture);
            var end = DateOnly.Parse(dates[1], CultureInfo.InvariantCulture);
            Assert.Equal(working(start, end), days);
            foreach (var row in unpaid)
            {
                var parts = row.Split('#');
                var amount = decimal.Parse(parts[0], CultureInfo.InvariantCulture);
                var rowDays = int.Parse(Regex.Match(parts[1], @"\((\d+) يوم\)").Groups[1].Value, CultureInfo.InvariantCulture);
                var ym = Regex.Match(parts[2], @":S:(\d{4})(\d{2})$");
                var month = new DateOnly(int.Parse(ym.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(ym.Groups[2].Value, CultureInfo.InvariantCulture), 1);
                var last = month.AddMonths(1).AddDays(-1);
                var priced = working(start > month ? start : month, end < last ? end : last);
                var inMonth = working(month, last);
                Assert.Equal(priced, rowDays);
                Assert.True(inMonth > 0 && Math.Abs(baseSalary / inMonth * priced - amount) <= 1m,
                    $"The row of {month:yyyy-MM} is {amount}, not the base {baseSalary} ÷ {inMonth} working days × {priced}.");
            }
        }

        // Negative: nobody lifts it by hand.
        var historyBefore = await CountAsync("hr_core_db", history + ";");
        using (var central = await ScreenSession.OpenAsync(Central, s.Recorder))
        {
            var editPage = $"ui/hr-core/Employees/Edit/{employee:D}";
            var page = await central.GetAsync("open-edit", editPage);
            var fields = AcSep61LegalTypesSingleEntryTests.RenderedFields(page.Html, $"/Employees/Edit/{employee:D}");
            fields["CurrentStatus"] = "Active";
            var posted = await central.PostAsync("manual-lift", editPage, editPage, fields);
            Assert.True(posted.Says("الموظف موقوف بقرار تأديبي حتى"), $"No refusal of the manual lift: {(int)posted.Status} {posted.Alerts}");
        }

        Assert.Equal(1, await Status());
        Assert.Equal(historyBefore, await CountAsync("hr_core_db", history + ";"));

        var fixture = await AgeSanctionAsync(s.Recorder, action, 11);
        Assert.Equal(0, await PollAsync(Status, 0, Window));
        var returned = await CountAsync("hr_core_db", history + " AND \"NewStatus\"='Active' AND \"Reason\"='انتهاء الوقف عن العمل بقرار تأديبي';");
        Assert.Equal(1, returned);
        var historyAfterReturn = await CountAsync("hr_core_db", history + ";");
        await Task.Delay(TimeSpan.FromSeconds(130));
        Assert.Equal(0, await Status());
        Assert.Equal(historyAfterReturn, await CountAsync("hr_core_db", history + ";"));

        s.Checks(new { employee, action, baseSalary, dates, unpaid, days, total, basis, historyBefore, fixture, returned, historyAfterReturn });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task AcEr76d_A_promotion_block_in_force_refuses_the_promotion_by_name_and_not_after_it()
    {
        var s = await StartAsync("76d",
            "AC-ER-76d: LAB-PROMO-12 approved → a-movements records his promotion; the panel and the approval refuse it, naming the sanction and " +
            "the block's last day; the fixture moves the row back a year and a day → the same request is no longer refused for a sanction",
            Maker, Reviewer, Approver, Investigator, Custodian, Central, Movements);
        s.Steps("""
            1. A promotable employee as AC-MOV-74 makes one (the hire path, his contract 25 months back, a higher grade of the agency).
            2. LAB-PROMO-12 expedited, approved by a-compliance-2 and a-management-approver; within 240 s hr_core_db holds his sanction row with
               its block's last day (effect's day + 12 months − 1 day).
            3. a-movements records the promotion to the higher grade, effective today; a-management-approver opens its panel: the check
               «العقوبات التأديبية النافذة» fails with «محجوب عن الترفيع بعقوبة «حجب الترفيع سنة» الصادرة في … حتى …»; his approval is refused
               with that text, the request still pending.
            4. The indexed fixture AC-ER-76-sanction-aged moves the row back 366 days: the panel no longer names a block.
            """);
        var (copy, _, targets) = await AcMov74PromotionTests.EligibleEmployeeAsync(s.Recorder, "76d", Today());
        var employee = copy.EmployeeId;
        var action = await ExecutedAsync(s, employee, LabPromotion12, "d");
        Assert.Equal(1, await PollAsync(() => CountAsync("hr_core_db", $"SELECT count(*) FROM \"ActiveSanctions\" WHERE \"ActionId\"='{action:D}';"), 1, Window));
        var row = (await Core($"SELECT \"EffectFrom\"::text || '|' || \"PromotionBlockedUntil\"::text FROM \"ActiveSanctions\" WHERE \"ActionId\"='{action:D}';")).Split('|');
        var effectFrom = DateOnly.Parse(row[0], CultureInfo.InvariantCulture);
        var until = DateOnly.Parse(row[1], CultureInfo.InvariantCulture);
        Assert.Equal(effectFrom.AddMonths(12).AddDays(-1), until);
        var refusal = $"محجوب عن الترفيع بعقوبة «حجب الترفيع سنة» الصادرة في {Iso(effectFrom)} حتى {Iso(until)}";

        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var promotion = await AcMov74PromotionTests.RecordedPromotionAsync(movements, "76d-record", employee, targets[0].Code, Today());
        var panel = await approver.GetAsync("76d-panel", $"ui/hr-movements/PromotionRequests/Details/{promotion:D}");
        Assert.True(panel.Says(refusal), "The panel does not name the block.");
        var approval = await AcMov72ConflictGateTests.ApproveAsync(approver, "76d-approve", "PromotionRequests", promotion);
        Assert.True(approval.Says(refusal), $"The approval was not refused by the block: {approval.Alerts}");
        var stateAfter = await AcMov74PromotionTests.StateAsync(promotion);
        Assert.StartsWith("0|", stateAfter, StringComparison.Ordinal);

        var fixture = await AgeSanctionAsync(s.Recorder, action, 366);
        var later = await approver.GetAsync("76d-panel-after", $"ui/hr-movements/PromotionRequests/Details/{promotion:D}");
        var blockedAfter = later.Says("محجوب عن الترفيع بعقوبة");
        Assert.False(blockedAfter, "The panel still names a block after it ended.");

        s.Checks(new { employee, action, effectFrom = Iso(effectFrom), until = Iso(until), promotion, refusal, stateAfter, fixture, blockedAfter });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task AcEr76e_Every_executed_decision_has_one_archive_record_with_no_free_text()
    {
        var s = await StartAsync("76e",
            "AC-ER-76e: a LAB-WARN decision with a marker word in its notes → within 240 s exactly one archive item for it, investigation-case with " +
            "20 years, tied to the employee, titled by the sanction and the day; 60 s later still one; negative: no archive item, sanction row or " +
            "schedule holds the marker",
            Maker, Reviewer, Approver, Investigator, Custodian, Central, ArchiveReader);
        s.Steps("""
            1. An employee of the class; LAB-WARN expedited with a marker word in its notes, approved by a-compliance-2 and a-management-approver.
            2. Within 240 s archive_db holds one ArchiveItems row with SourceType disciplinary-decision and the decision as its source, its
               EmployeeId the employee's, its classification investigation-case with 20 years, its title «قرار تأديبي — تنبيه — <the day>»;
               a-archive opens it.
            3. 60 s later still one. Negative: the marker is in no archive item or index entry, no ActiveSanctions row and no schedule (psql).
            """);
        var employee = await HireAsync(s.Recorder, "e");
        var marker = "علامة" + string.Concat(Guid.NewGuid().ToString("N")[..8].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        var action = await ExecutedAsync(s, employee, LabWarn, "e", notes: $"قرار تأديبي — {marker}");
        var item = $"FROM \"ArchiveItems\" i WHERE i.\"SourceType\"='disciplinary-decision' AND i.\"SourceId\"='{action:D}'";
        Assert.Equal(1, await PollAsync(() => CountAsync("archive_db", $"SELECT count(*) {item};"), 1, Window));
        var row = (await Arc("SELECT i.\"Id\"::text || '|' || i.\"Title\" || '|' || coalesce(i.\"EmployeeId\"::text, '') || '|' || coalesce(c.\"Code\", '') || '|' || " +
                             "coalesce(i.\"RetentionPeriodYears\"::text, '') || '|' || coalesce(c.\"RetentionYears\"::text, '') " +
                             $"FROM \"ArchiveItems\" i LEFT JOIN \"DocumentClassifications\" c ON c.\"Id\" = i.\"ClassificationId\" WHERE i.\"SourceType\"='disciplinary-decision' AND i.\"SourceId\"='{action:D}';")).Split('|');
        var effectFrom = await Comp($"SELECT \"EffectFrom\"::text FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';");
        Assert.Equal($"قرار تأديبي — تنبيه — {effectFrom}", row[1]);
        Assert.Equal((employee.ToString("D"), "investigation-case", "20", "20"), (row[2], row[3], row[4], row[5]));
        using (var archive = await ScreenSession.OpenAsync(ArchiveReader, s.Recorder))
        {
            var page = await archive.GetAsync("archive-item", $"ui/records-archive/ArchiveItems/Details/{row[0]}");
            Assert.True(page.Says($"قرار تأديبي — تنبيه — {effectFrom}"), $"a-archive does not see the item: {(int)page.Status}");
        }

        await Task.Delay(TimeSpan.FromSeconds(60));
        Assert.Equal(1, await CountAsync("archive_db", $"SELECT count(*) {item};"));
        var leaks = new
        {
            archive = await CountAsync("archive_db", $"SELECT count(*) FROM \"ArchiveItems\" WHERE \"Title\" LIKE '%{marker}%';"),
            index = await CountAsync("archive_db", $"SELECT count(*) FROM \"ArchiveIndexEntries\" WHERE coalesce(\"Summary\", '') || coalesce(\"Keywords\", '') LIKE '%{marker}%';"),
            sanction = await CountAsync("hr_core_db", $"SELECT count(*) FROM \"ActiveSanctions\" WHERE \"SanctionName\" || \"LegalReference\" || coalesce(\"Note\", '') LIKE '%{marker}%';"),
            schedule = await CountAsync("payroll_db", $"SELECT count(*) FROM \"DisciplinaryDeductionSchedules\" WHERE \"EffectJson\" || \"SanctionName\" || coalesce(\"Notes\", '') LIKE '%{marker}%';")
        };
        Assert.Equal((0L, 0L, 0L, 0L), (leaks.archive, leaks.index, leaks.sanction, leaks.schedule));
        s.Checks(new { employee, action, item = row, effectFrom, leaks });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task AcEr76f_An_appeal_that_revokes_an_executed_deduction_returns_the_applied_installment_once()
    {
        var s = await StartAsync("76f",
            "AC-ER-76f: LAB-DED-10x3 executed, its first installment applied by the month's calculated run; notified and appealed; a-er-authority " +
            "revokes it → one positive adjustment equal to that installment, no installment that no run applied, HR.Core's row ended; negative: 60 s " +
            "later still one adjustment, and a second decision of the appeal is refused",
            Maker, Reviewer, Approver, Authority, Investigator, Custodian, Central, Processor);
        s.Steps("""
            1. An employee by the hire path; LAB-DED-10x3 expedited, approved by a-compliance-2 and a-management-approver: three installments.
            2. payroll-processor creates and calculates the regular run of the installment month: the first installment is applied in it.
            3. The decision notified (its document uploaded) and appealed by a-compliance; a-er-authority, who took no part in this minor decision,
               revokes it.
            4. Within 240 s payroll_db holds one positive PayrollAdjustment DISC:{decision}:R:{appeal} equal to the first installment and no
               installment of the decision that no run applied; hr_core_db's sanction row has its end.
            5. Negative: 60 s later still one adjustment; the authority decides the appeal again → refused («لا استئناف قائماً على هذا القرار.»).
            6. Cleanup: the run cancelled through the API (the installment is free again beside its refund: their sum is zero).
            """);
        var employee = await PaidHireAsync(s, "f");
        var action = await ExecutedAsync(s, employee, LabDeduction10x3, "f");
        Assert.Equal(3, await PollAsync(() => InstallmentsAsync(action), 3, Window));
        var rows = await InstallmentRowsAsync(action);
        var month = rows[0].Month;

        using var processor = await ProcessorAsync();
        string? run = null;
        object checks;
        try
        {
            await AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(TenantA.ToString("D"));
            (_, run, _) = await AcceptancePayrollMonths.CreateRunAsync(processor, s.Recorder, "76f", [month]);
            await CalculateAsync(processor, s, run, "calculate");
            var applied = await Pay($"SELECT coalesce((SELECT \"Amount\"::text FROM \"DeductionRecords\" WHERE \"SourceReference\" LIKE 'DISC:{N(action)}:I:%' " +
                                    $"AND \"AppliedInRunId\"='{run}'), 'none');");
            Assert.NotEqual("none", applied);

            await NotifyAsync(s.Recorder, action, await UploadAsync(s.Recorder, "notification-f"), "f");
            await AppealAsync(s.Recorder, action, "f");
            Assert.Equal(StateAppealed, await StateAsync(action));
            var revoked = await DecideAppealAsync(s.Recorder, Authority, action, Revoked, "f");
            Assert.Equal(StateAnnulled, await PollAsync(() => StateAsync(action), StateAnnulled, TimeSpan.FromSeconds(30)));
            var appeal = await Comp($"SELECT \"Id\"::text FROM \"DisciplinaryAppeals\" WHERE \"DisciplinaryActionId\"='{action:D}';");
            var refund = $"FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}' AND \"AdjustmentReason\" LIKE '%DISC:{N(action)}:R:{Guid.Parse(appeal):N}%'";
            Assert.Equal(1, await PollAsync(() => CountAsync("payroll_db", $"SELECT count(*) {refund};"), 1, Window));
            var refundAmount = await Pay($"SELECT \"Amount\"::text {refund};");
            Assert.Equal(decimal.Parse(applied, CultureInfo.InvariantCulture), decimal.Parse(refundAmount, CultureInfo.InvariantCulture));
            var free = await CountAsync("payroll_db", $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SourceReference\" LIKE 'DISC:{N(action)}:I:%' AND \"AppliedInRunId\" IS NULL;");
            Assert.Equal(0, free);
            Assert.Equal(1, await PollAsync(() => CountAsync("hr_core_db",
                $"SELECT count(*) FROM \"ActiveSanctions\" WHERE \"ActionId\"='{action:D}' AND \"EndedOn\" IS NOT NULL AND \"RevisedByAppealId\"='{appeal}';"), 1, Window));

            await Task.Delay(TimeSpan.FromSeconds(60));
            Assert.Equal(1, await CountAsync("payroll_db", $"SELECT count(*) {refund};"));
            var second = await DecideAppealAsync(s.Recorder, Authority, action, Upheld, "f-again");
            Assert.True(second.Says("لا استئناف قائماً على هذا القرار."), $"A second decision of the appeal was not refused: {second.Alerts}");
            checks = new { employee, action, month = AcceptancePayrollMonths.Ym(month), run, applied, appeal, refundAmount, free, revoked = (int)revoked.Status };
        }
        finally
        {
            if (run is not null)
                await AcceptancePayrollMonths.CancelRunAsync(processor, s.Recorder, "76f-cleanup", run, "AC-ER-76f: a calculation to apply the first installment");
        }

        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ g

    [SkippableFact]
    public async Task AcEr76g_A_dismissal_opens_its_draft_separation_at_finality_only()
    {
        var s = await StartAsync("76g",
            "AC-ER-76g: LAB-DISMISS by the dismissal's chain, not expedited: approved and notified → no separation; PLAN-75's fixture then the " +
            "finality job's pass → final, and within 240 s exactly one draft separation of the disciplinary type whose source is the decision",
            Maker, Reviewer, LegalReview, Approver, Authority, Investigator, Custodian, Central);
        s.Steps("""
            1. An employee by the hire path; LAB-DISMISS on a closed inquiry, not expedited, approved by a-compliance-2, a-directory-checker,
               a-management-approver and a-er-authority; notified with its document: no SeparationRecords row names the decision (psql).
            2. The indexed fixture AC-ER-75-notification-aged moves the notification back past the window; the finality job's next pass makes it
               final (DecisionState 4), and within 240 s hr_contracts_db holds exactly one Draft of type Disciplinary from Compliance with the
               decision as its source.
            3. Cleanup: the draft cancelled with a reason.
            """);
        var employee = await PaidHireAsync(s, "g");
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, "g");
        var (action, instance) = await DecisionAsync(s.Recorder, inquiry, LabDismiss, "g");
        await ApproveChainAsync(s.Recorder, action, instance, ChainOf(LabDismiss));
        Assert.Equal(StateAwaitingNotification, await PollAsync(() => StateAsync(action), StateAwaitingNotification, Window));
        await NotifyAsync(s.Recorder, action, await UploadAsync(s.Recorder, "notification-g"), "g");
        var drafts = $"SELECT count(*) FROM \"SeparationRecords\" WHERE \"SourceKind\"='Compliance' AND \"SourceEntityId\"='{action:D}'";
        await Task.Delay(TimeSpan.FromSeconds(15));
        Assert.Equal(0, await CountAsync("hr_contracts_db", drafts + ";"));

        var fixture = await AgeNotificationAsync(s.Recorder, action);
        Assert.Equal(StateFinal, await PollAsync(() => StateAsync(action), StateFinal, Window));
        Assert.Equal(1, await PollAsync(() => CountAsync("hr_contracts_db", drafts + " AND \"SeparationType\"='Disciplinary' AND \"Status\"='Draft';"), 1, Window));
        await Task.Delay(TimeSpan.FromSeconds(15));
        Assert.Equal(1, await CountAsync("hr_contracts_db", drafts + ";"));
        var record = Guid.Parse(await ScalarAsync("hr_contracts_db",
            $"SELECT \"Id\"::text FROM \"SeparationRecords\" WHERE \"SourceKind\"='Compliance' AND \"SourceEntityId\"='{action:D}';"));
        var leftovers = await SeparationJourney.CancelLeftoversAsync(s.Recorder, record);
        Assert.Empty(leftovers);
        s.Checks(new { employee, action, instance, fixture, record, drafts = 1 });
        s.Recorder.WriteResult("Pass");
    }
}
