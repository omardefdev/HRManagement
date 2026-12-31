using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.E2E;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-LVA-71a–h (PLAN-71, LVA-B) on the prod-like stack, through the gateway, in agency A (the one agency with two hr-contracts
/// personas): balances at an agency's scale.
/// <list type="bullet">
/// <item>a: a hire with a date inside the year gets an annual balance in proportion to it from the accrual — computed here from the policy's
/// value and the date — with one Accrual line, shown on the balances page; a redelivered <c>IEmployeeCreated</c> adds nothing.</item>
/// <item>b: the year's opening from its page — a dry run's count, then an apply; every employee in service has his balance; a second apply
/// makes nothing and the run's record says so.</item>
/// <item>c: an approved, then cancelled, annual leave is a Debit and a Credit line; the balance equals its lines.</item>
/// <item>d: an adjustment of +3 recorded by a-contracts-maker with a reason and approved by a-contracts-checker is an Adjustment line; the
/// maker's own approval, an adjustment without a reason and one past the ceiling are refused.</item>
/// <item>e: an opening file's dry run names its faulty row; the corrected file's dry run is clean and the second person's apply writes
/// Opening lines; the uploader's apply is refused, and a second apply of the agency's year adds nothing.</item>
/// <item>f: a sick leave with no balance row, within the policy's limits, is approved; one past the yearly limit is refused with it.</item>
/// <item>g: of 150 pending requests the oldest is on «بانتظار اعتمادي» and in the list filtered by its employee, all in their order; a
/// branch manager is refused every HR.Contracts list and report.</item>
/// <item>h: the integrity report lists an approved request without a transaction (the indexed fixture), two people repair it; a pending
/// request without one is refused at its approval before anything is claimed, and an advance's transaction is left as it was.</item>
/// </list>
/// <para>
/// <b>Test-only preconditions:</b> the employees are hired by HR.Core's form (central-a), each scenario its own; h's two requests without a
/// transaction are the indexed fixture AC-LVA-71-approved-without-transaction (no interface makes one any more); psql only reads. No
/// balance and no ledger line is written by SQL.
/// </para>
/// <para>
/// <b>Isolation.</b> The classes of the group run one at a time, in an order that changes. This class works on its own hires, except b
/// (which opens the year for the whole agency: the job does the same daily, so it changes nothing another class relies on) and g (150
/// pending requests of seeded employees, dated four months ahead, deleted through the product at its end). e's opening file is for the
/// previous year and names e's own hire only; once applied, the agency's previous year takes no second file — a second run of the class on
/// the same stack proves the refusal alone, and says so in its evidence.
/// </para>
/// </summary>
[RequiredAcceptance]
[TestCaseOrderer(ScenarioNameOrderer.TypeName, ScenarioNameOrderer.AssemblyName)]
[Trait("Plan", "71")]
[Trait("Wave", "2")]
public class AcLva71LeaveBalancesTests
{
    private const string Ac = "AC-LVA-71";
    private const string Maker = "a-contracts-maker";
    private const string Checker = "a-contracts-checker";
    private const string Central = "central-a";
    private const string BranchManager = "br1-mgr";
    private const string Contracts = "hr_contracts_db";
    private const string Core = "hr_core_db";
    private const string Marker = "AC-LVA-71";

    private static readonly string TenantA = AcceptanceSeedIds.AgencyAId.ToString("D");
    private static readonly Guid Hq = AcceptanceSeedIds.HqOrgUnitId;

    private static Task<string> Db(string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Contracts, sql);

    private static Task<string> CoreDb(string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Core, sql);

    private static DateOnly Today => SeparationJourney.TodayInDamascus();

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static DateOnly SundayOnOrAfter(DateOnly from)
    {
        var day = from;
        while (day.DayOfWeek != DayOfWeek.Sunday)
            day = day.AddDays(1);
        return day;
    }

    /// <summary>An employee of agency A's HQ, hired by HR.Core's form on <paramref name="hireDate"/> (the redirect names his id).</summary>
    private static async Task<Guid> HireAsync(Sep60Scenario s, string tag, DateOnly hireDate)
    {
        var suffix = string.Concat(Guid.NewGuid().ToString("N")[..8].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        using var central = await ScreenSession.OpenAsync(Central, s.Recorder);
        var created = await central.PostAsync($"hire-{tag}", "ui/hr-core/Employees/Create", "ui/hr-core/Employees/Create",
            new Dictionary<string, string>
            {
                ["NationalId"] = "97" + string.Concat(Enumerable.Range(0, 9).Select(_ => RandomNumberGenerator.GetInt32(0, 10).ToString(CultureInfo.InvariantCulture))),
                ["FirstName"] = "رصيد",
                ["MiddleName"] = "اختبار",
                ["LastName"] = $"{Marker}-{suffix}",
                ["BirthDate"] = "1990-03-15",
                ["Gender"] = "Male",
                ["MaritalStatus"] = "Single",
                ["PrimaryOrgUnitId"] = Hq.ToString("D"),
                ["HireDate"] = Iso(hireDate),
                ["LegalRegimeId"] = "law50"
            });
        var id = Regex.Match(created.Location ?? "", @"/Employees/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"Employees/Create did not redirect to the new employee: {(int)created.Status} {created.Alerts}");
        return Guid.Parse(id.Groups[1].Value);
    }

    private static async Task<int> PolicyAsync(string type, string column = "MaxDaysPerYear") =>
        int.Parse(await Db($"SELECT \"{column}\" FROM \"LeavePolicies\" WHERE \"TenantId\" = '{TenantA}' AND \"LeaveType\" = '{type}';"), CultureInfo.InvariantCulture);

    /// <summary>The entitlement of <paramref name="year"/> for a start date, computed here (not by the product): the yearly value × the
    /// days from the start to 31 December, both included, ÷ the year's days, rounded down (Leave:Accrual:Rounding's default).</summary>
    private static int Expected(int max, int year, DateOnly start)
    {
        if (start.Year < year) return max;
        if (start.Year > year) return 0;
        var days = new DateOnly(year, 12, 31).DayNumber - start.DayNumber + 1;
        return (int)Math.Floor((decimal)max * days / (DateTime.IsLeapYear(year) ? 366 : 365));
    }

    private static async Task<Guid> LeaveAsync(ScreenSession maker, Guid employee, string type, DateOnly start, DateOnly end, string notes, string step)
    {
        var days = 0;
        for (var d = start; d <= end; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday)) days++;
        var page = await maker.PostAsync(step, "ui/hr-contracts/LeaveRequests/Create", "ui/hr-contracts/LeaveRequests/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["LeaveType"] = type,
                ["StartDate"] = Iso(start),
                ["EndDate"] = Iso(end),
                ["DurationDays"] = N(days),
                ["Notes"] = notes
            });
        Assert.True((int)page.Status is >= 300 and < 400, $"LeaveRequests/Create: {(int)page.Status} {page.Alerts} {SeparationJourney.ValidationErrors(page.Html)}");
        var id = await Db($"SELECT \"Id\" FROM \"LeaveRequests\" WHERE \"EmployeeId\" = '{employee:D}' AND \"StartDate\" = '{Iso(start)}' AND \"LeaveType\" = '{type}' LIMIT 1;");
        Assert.True(Guid.TryParse(id, out var leave), $"No {type} leave of {Iso(start)} was created.");
        return leave;
    }

    private static Task<string> StatusAsync(Guid leave) => Db($"SELECT \"Status\" FROM \"LeaveRequests\" WHERE \"Id\" = '{leave:D}';");

    /// <summary>The persona's <c>employee_id</c> claim (empty when none).</summary>
    private static async Task<string> EmployeeClaimAsync(string persona)
    {
        var token = await AcceptanceHarness.FetchPasswordGrantTokenAsync(AcceptanceHarness.RequirePersona(persona), Guid.NewGuid().ToString("D"));
        return AcceptanceHarness.ParseJwt(token).Claims.FirstOrDefault(c => c.Type == "employee_id")?.Value ?? string.Empty;
    }

    /// <summary>The page of the integrity report (50 a page, oldest start first) that offers the request's repair; 0 when no page does.</summary>
    private static async Task<int> ReportPageOfAsync(ScreenSession session, Guid leave, string step)
    {
        for (var page = 1; page <= 200; page++)
        {
            var shown = await session.GetAsync($"{step}-{N(page)}", $"ui/hr-contracts/LeaveRequests/Integrity?page={N(page)}");
            Assert.True(shown.Status == HttpStatusCode.OK, $"LeaveRequests/Integrity?page={page}: {(int)shown.Status}");
            if (shown.Says($"LeaveRequests/RecordRepair/{leave:D}"))
                return page;
            var of = Regex.Match(shown.Html, @"الصفحة (\d+) من (\d+)");
            Assert.True(of.Success, $"LeaveRequests/Integrity?page={page} shows no «الصفحة … من …».");
            if (of.Groups[1].Value == of.Groups[2].Value)
                return 0;
        }

        return 0;
    }

    /// <summary>The integrity report's API read whole (100 a page): its total, and whether the request is in it.</summary>
    private static async Task<(int Total, bool Listed)> ReportApiListsAsync(Guid leave)
    {
        using var api = await AcS2s42TrustBoundaryTests.UiClientAsync(Maker);
        var total = 0;
        for (var page = 1; page <= 100; page++)
        {
            using var json = JsonDocument.Parse(await api.GetStringAsync($"ui/hr-contracts/api/leave-requests/integrity-report?page={N(page)}&pageSize=100"));
            total = json.RootElement.GetProperty("total").GetInt32();
            if (json.RootElement.GetProperty("items").EnumerateArray().Any(i => i.GetProperty("leaveRequestId").GetGuid() == leave))
                return (total, true);
            if (page * 100 >= total)
                break;
        }

        return (total, false);
    }

    // ------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac71a_A_hire_inside_the_year_gets_the_proportion_with_one_accrual_line_and_a_redelivery_adds_nothing()
    {
        var s = await StartAsync("71a", "A hire on 1 July of this year: an annual balance in proportion to the date, one Accrual line, on the balances page; IEmployeeCreated again adds nothing", Central, Maker);
        var year = Today.Year;
        var hireDate = new DateOnly(year, 7, 1);
        var max = await PolicyAsync("Annual");
        var expected = Expected(max, year, hireDate);
        s.Before(new { year, hireDate = Iso(hireDate), policyMaxDaysPerYear = max, expected });

        var employee = await HireAsync(s, "71a", hireDate);
        var balance = await AcceptanceLeaveBalances.WaitAsync(employee, year);
        Assert.True(balance is not null, $"No annual balance of {year} reached HR.Contracts within the window after the hire.");
        Assert.Equal((expected, 0, (DateOnly?)hireDate), (balance!.Total, balance.Used, balance.EntitlementFrom));
        var lines = await AcceptanceLeaveBalances.LinesAsync(balance.Id);
        Assert.Equal((expected, 0, 1), lines);
        Assert.Equal("Accrual|Hire", await Db($"SELECT \"Kind\" || '|' || \"Source\" FROM \"LeaveBalanceEntries\" WHERE \"LeaveBalanceId\" = '{balance.Id:D}';"));
        // Inside the opening window the next year is made too, whole (the service started before it).
        AnnualBalance? next = null;
        if (Today >= new DateOnly(year + 1, 1, 1).AddDays(-31))
        {
            next = await AcceptanceLeaveBalances.WaitAsync(employee, year + 1);
            Assert.Equal(max, next?.Total);
        }

        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        var page = await maker.GetAsync("balances-page", $"ui/hr-contracts/LeaveBalances?employeeId={employee:D}&year={N(year)}");
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.True(page.Says($"<td>{N(expected)}</td>") && page.Says($"LeaveBalances/Details/{balance.Id:D}"), "The balances page does not show the hire's balance.");

        // Negative: the event again — no second balance, no second line.
        var countBefore = await Db($"SELECT count(*) FROM \"LeaveBalances\" WHERE \"EmployeeId\" = '{employee:D}';");
        await AcceptanceMessagingHelper.PublishEmployeeCreatedAsync(employee, AcceptanceSeedIds.AgencyAId, $"{Marker}-71a-redelivery", primaryOrgUnitId: Hq);
        await Task.Delay(TimeSpan.FromSeconds(10));
        Assert.Equal(countBefore, await Db($"SELECT count(*) FROM \"LeaveBalances\" WHERE \"EmployeeId\" = '{employee:D}';"));
        Assert.Equal((expected, 0, 1), await AcceptanceLeaveBalances.LinesAsync(balance.Id));

        s.Steps($"""
            1. central-a hires an employee of agency A's HQ by HR.Core's form, hire date {Iso(hireDate)} → IEmployeeCreated (v7, its service start).
            2. HR.Contracts' accrual makes his annual {year} balance: {max} × {new DateOnly(year, 12, 31).DayNumber - hireDate.DayNumber + 1} ÷ {(DateTime.IsLeapYear(year) ? 366 : 365)} = {expected} (down), counted from {Iso(hireDate)}, one Accrual line (source Hire).{(next is null ? "" : $" Inside the opening window, {year + 1}: {next.Total}.")}
            3. The balances page (a-contracts-maker) shows it with its ledger link.
            4. Negative: IEmployeeCreated published again for him → still {countBefore} balance(s), still one line.
            """);
        await s.AuditAsync(balance.Id);
        s.Checks(new { employee, balance = balance.Id, total = balance.Total, lines, next = next?.Total, countBefore });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac71b_The_years_opening_from_its_page_gives_every_employee_in_service_a_balance_and_a_second_apply_makes_nothing()
    {
        var s = await StartAsync("71b", "The year's opening for agency A from its page: a dry run's count, then the apply; every employee in service has his balance; a second apply makes nothing", Maker);
        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        var open = Today >= new DateOnly(Today.Year + 1, 1, 1).AddDays(-31) ? Today.Year + 1 : Today.Year;
        var makerId = await SeparationJourney.PersonaIdAsync(Maker);

        var dry = await maker.GetAsync("dry-run", $"ui/hr-contracts/LeaveBalances/InitializeYear?year={N(open)}");
        Assert.Equal(HttpStatusCode.OK, dry.Status);
        var would = Regex.Match(dry.Html, @"الأرصدة التي ستُنشأ</dt>\s*<dd[^>]*>(\d+)</dd>");
        Assert.True(would.Success, "The dry run shows no count of the balances it would make.");
        var wouldMake = int.Parse(would.Groups[1].Value, CultureInfo.InvariantCulture);
        s.Before(new { year = open, wouldMake });

        var applied = await maker.PostAsync("apply", $"ui/hr-contracts/LeaveBalances/InitializeYear?year={N(open)}", "ui/hr-contracts/LeaveBalances/InitializeYear",
            new Dictionary<string, string> { ["year"] = N(open) });
        Assert.True((int)applied.Status is >= 300 and < 400, $"InitializeYear: {(int)applied.Status} {applied.Alerts}");
        string Run() => $"SELECT \"Made\" || '|' || \"Refused\" || '|' || coalesce(\"ActorId\"::text, '') || '|' || \"Outcome\" FROM \"LeaveYearRuns\" " +
                        $"WHERE \"TenantId\" = '{TenantA}' AND \"Year\" = {N(open)} AND \"Step\" = 'Opening' ORDER BY \"StartedAt\" DESC LIMIT 1;";
        var first = (await Db(Run())).Split('|');
        Assert.Equal((makerId.ToString("D"), "Completed"), (first[2], first[3]));
        Assert.True(int.Parse(first[0], CultureInfo.InvariantCulture) <= wouldMake, $"The apply made {first[0]}, the dry run said {wouldMake}.");

        // Every employee in service of agency A (HR.Core) has an annual balance of the year (HR.Contracts), but those the run refused.
        var inService = (await CoreDb($"SELECT coalesce(string_agg(\"Id\"::text, ','), '') FROM \"Employees\" WHERE \"TenantId\" = '{TenantA}' AND \"CurrentStatus\" IN (0, 1, 4, 5);"))
            .Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var withBalance = (await Db($"SELECT coalesce(string_agg(\"EmployeeId\"::text, ','), '') FROM \"LeaveBalances\" WHERE \"TenantId\" = '{TenantA}' AND \"LeaveType\" = 'Annual' AND \"Year\" = {N(open)};"))
            .Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var missing = inService.Except(withBalance).ToList();
        Assert.Equal(int.Parse(first[1], CultureInfo.InvariantCulture), missing.Count);

        // Negative: the apply again — nothing made, and the run's record says so.
        var again = await maker.PostAsync("apply-again", $"ui/hr-contracts/LeaveBalances/InitializeYear?year={N(open)}", "ui/hr-contracts/LeaveBalances/InitializeYear",
            new Dictionary<string, string> { ["year"] = N(open) });
        Assert.True((int)again.Status is >= 300 and < 400, $"InitializeYear again: {(int)again.Status}");
        var second = (await Db(Run())).Split('|');
        Assert.Equal("0", second[0]);
        var page = await maker.GetAsync("runs", $"ui/hr-contracts/LeaveBalances/InitializeYear?year={N(open)}");
        Assert.True(page.Says("سجل التشغيلات"), "The page shows no record of the runs.");

        s.Steps($"""
            1. a-contracts-maker opens «فتح سنة الإجازات» for {open}: the dry run says {wouldMake} balance(s) would be made.
            2. The apply: the run's record (Opening, Completed, by a-contracts-maker) made {first[0]}, refused {first[1]}.
            3. Every one of agency A's {inService.Count} employees in service (HR.Core: Active, Suspended, OnLeave, Seconded) has an annual {open} balance, but the {missing.Count} the run refused.
            4. Negative: the apply again → the newest run made 0.
            """);
        s.Checks(new { year = open, wouldMake, firstRun = first, secondRun = second, inService = inService.Count, missing = missing.Count });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac71c_An_approved_then_cancelled_leave_is_a_debit_and_a_credit_line_and_the_balance_equals_its_lines()
    {
        var s = await StartAsync("71c", "An annual leave approved, then cancelled: a Debit and a Credit line, and the balance equals its lines", Central, Maker, Checker);
        var employee = await HireAsync(s, "71c", new DateOnly(2020, 1, 1));
        var notice = await PolicyAsync("Annual", "MinNoticeDays");
        var start = SundayOnOrAfter(Today.AddDays(notice + 1));
        var balance = await AcceptanceLeaveBalances.WaitAsync(employee, start.Year);
        Assert.True(balance is not null, $"No annual balance of {start.Year} for the hire.");
        s.Before(new { employee, balance = balance!.Id, balance.Total, balance.Used });

        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
        var leave = await LeaveAsync(maker, employee, "Annual", start, start.AddDays(2), $"{Marker}c: إجازة سنوية", "leave");
        var approved = await checker.PostAsync("approve", "ui/hr-contracts/LeaveRequests/Pending", $"ui/hr-contracts/LeaveRequests/Approve/{leave:D}");
        Assert.True((int)approved.Status < 400, $"Approve: {(int)approved.Status}");
        Assert.Equal("Approved", await StatusAsync(leave));
        Assert.Equal((balance.Total, 3, 2), await AcceptanceLeaveBalances.LinesAsync(balance.Id));

        var cancelled = await checker.PostAsync("cancel", "ui/hr-contracts/LeaveRequests", $"ui/hr-contracts/LeaveRequests/Cancel/{leave:D}");
        Assert.True((int)cancelled.Status < 400, $"Cancel: {(int)cancelled.Status}");
        Assert.Equal("Cancelled", await StatusAsync(leave));
        var lines = await Db($"SELECT string_agg(\"Kind\" || ':' || \"Days\", '|' ORDER BY \"Kind\") FROM \"LeaveBalanceEntries\" WHERE \"LeaveBalanceId\" = '{balance.Id:D}' AND \"SourceRef\" = '{leave:D}';");
        Assert.Equal("Credit:-3|Debit:3", lines);
        var after = await AcceptanceLeaveBalances.ReadAsync(employee, start.Year);
        Assert.Equal((balance.Total, 0), (after!.Total, after.Used));
        Assert.Equal((after.Total, after.Used, 3), await AcceptanceLeaveBalances.LinesAsync(balance.Id));

        s.Steps($"""
            1. A hire (2020-01-01); his annual {start.Year} balance from the accrual: {balance.Total}.
            2. a-contracts-maker records an annual leave {Iso(start)}..{Iso(start.AddDays(2))} (3 working days); a-contracts-checker approves it → Used 3, a Debit line of 3.
            3. a-contracts-checker cancels it → Used 0, a Credit line of −3; the balance equals its three lines.
            """);
        await s.AuditAsync(balance.Id, leave);
        s.Checks(new { leave, lines, after = new { after.Total, after.Used } });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac71d_An_adjustment_takes_two_people_a_reason_and_stays_within_its_ceiling()
    {
        var s = await StartAsync("71d", "An adjustment of +3 with a reason by the maker, approved by the checker: an Adjustment line; the maker's own approval, no reason, and past the ceiling refused", Central, Maker, Checker);
        var employee = await HireAsync(s, "71d", new DateOnly(2020, 1, 1));
        var balance = await AcceptanceLeaveBalances.WaitAsync(employee, Today.Year);
        Assert.True(balance is not null, $"No annual balance of {Today.Year} for the hire.");
        s.Before(new { employee, balance = balance!.Id, balance.Total });
        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
        var adjustPage = $"ui/hr-contracts/LeaveBalances/Adjust/{balance.Id:D}";
        Task<string> Pending() => Db($"SELECT count(*) FROM \"LeaveBalanceAdjustments\" WHERE \"LeaveBalanceId\" = '{balance.Id:D}';");

        // Negatives at the record: no reason; past the ceiling (30 days).
        await maker.PostAsync("no-reason", adjustPage, adjustPage, new Dictionary<string, string> { ["days"] = "3", ["reason"] = "" });
        await maker.PostAsync("past-ceiling", adjustPage, adjustPage, new Dictionary<string, string> { ["days"] = "31", ["reason"] = $"{Marker}d: أكثر من الحد" });
        Assert.Equal("0", await Pending());

        await maker.PostAsync("record", adjustPage, adjustPage, new Dictionary<string, string> { ["days"] = "3", ["reason"] = $"{Marker}d: خطأ في الرصيد المنقول" });
        var adjustment = Guid.Parse(await Db($"SELECT \"Id\" FROM \"LeaveBalanceAdjustments\" WHERE \"LeaveBalanceId\" = '{balance.Id:D}' AND \"State\" = 'Pending';"));

        // Negative: the maker approves his own — refused by the server; nothing moves.
        await maker.PostAsync("maker-approves", "ui/hr-contracts/LeaveBalances/Adjustments", $"ui/hr-contracts/LeaveBalances/ApproveAdjustment/{adjustment:D}");
        Assert.Equal("Pending", await Db($"SELECT \"State\" FROM \"LeaveBalanceAdjustments\" WHERE \"Id\" = '{adjustment:D}';"));
        Assert.Equal(balance.Total, (await AcceptanceLeaveBalances.ReadAsync(employee, Today.Year))!.Total);
        // The maker's waiting list leaves out his own adjustment.
        var makersQueue = await maker.GetAsync("maker-queue", "ui/hr-contracts/LeaveBalances/Adjustments");
        Assert.False(makersQueue.Says($"ApproveAdjustment/{adjustment:D}"), "The maker's queue offers his own adjustment.");

        await checker.PostAsync("checker-approves", "ui/hr-contracts/LeaveBalances/Adjustments", $"ui/hr-contracts/LeaveBalances/ApproveAdjustment/{adjustment:D}");
        Assert.Equal("Approved", await Db($"SELECT \"State\" FROM \"LeaveBalanceAdjustments\" WHERE \"Id\" = '{adjustment:D}';"));
        var after = await AcceptanceLeaveBalances.ReadAsync(employee, Today.Year);
        Assert.Equal(balance.Total + 3, after!.Total);
        Assert.Equal("Adjustment|3|Adjustment", await Db($"SELECT \"Kind\" || '|' || \"Days\" || '|' || \"Source\" FROM \"LeaveBalanceEntries\" WHERE \"LeaveBalanceId\" = '{balance.Id:D}' AND \"SourceRef\" = '{adjustment:D}';"));
        Assert.Equal((after.Total, after.Used, 2), await AcceptanceLeaveBalances.LinesAsync(balance.Id));

        s.Steps($"""
            1. A hire (2020-01-01); his annual {Today.Year} balance: {balance.Total}.
            2. Negative: an adjustment without a reason, and one of 31 days (past Leave:Adjustments:MaxDays = 30) → none recorded.
            3. a-contracts-maker records +3 with a reason (Pending); his own approval is refused (still Pending, the balance unchanged); his queue does not offer it.
            4. a-contracts-checker approves → {after.Total}, one Adjustment line of 3; the balance equals its lines.
            """);
        await s.AuditAsync(balance.Id, adjustment);
        s.Checks(new { adjustment, before = balance.Total, after = after.Total });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ e

    private static Task<(HttpStatusCode Status, JsonElement Body)> OpeningAsync(string persona, string action, byte[] file, Guid? importId = null) =>
        AcceptanceLeaveBalances.OpeningAsync(persona, action, file, importId);

    [SkippableFact]
    public async Task Ac71e_An_opening_file_is_checked_in_a_dry_run_and_applied_by_a_second_person_once_per_agency_and_year()
    {
        var s = await StartAsync("71e", "An opening file for the previous year: the dry run names the faulty row; the corrected file applied by the second person writes Opening lines; the uploader refused; a second apply adds nothing", Central, Maker, Checker);
        var year = Today.Year - 1;
        var employee = await HireAsync(s, "71e", new DateOnly(2020, 1, 1));
        var alreadyApplied = await Db($"SELECT count(*) FROM \"LeaveOpeningImports\" WHERE \"TenantId\" = '{TenantA}' AND \"Year\" = {N(year)} AND \"State\" = 'Applied';") != "0";
        s.Before(new { employee, year, alreadyApplied });

        var faulty = Encoding.UTF8.GetBytes($"employee_id,leave_type,year,entitlement,used\n{employee:D},Annual,{year},30,4\n{Guid.NewGuid():D},Annual,{year},30,0\n");
        var good = Encoding.UTF8.GetBytes($"employee_id,leave_type,year,entitlement,used\n{employee:D},Annual,{year},30,4\n");

        var (dryStatus, dry) = await OpeningAsync(Maker, "dry-run", faulty);
        Assert.Equal(HttpStatusCode.OK, dryStatus);
        var errors = dry.GetProperty("errors").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Contains("السطر 3: الموظف غير معروف في هذه الجهة أو ليس في الخدمة.", errors);

        var (cleanStatus, clean) = await OpeningAsync(Maker, "dry-run", good);
        Assert.Equal(HttpStatusCode.OK, cleanStatus);
        var importId = Guid.Parse(clean.GetProperty("importId").GetString()!);
        var lineCount = await Db($"SELECT count(*) FROM \"LeaveBalanceEntries\" WHERE \"Source\" = 'OpeningImport' AND \"TenantId\" = '{TenantA}';");

        object result;
        if (!alreadyApplied)
        {
            Assert.Empty(clean.GetProperty("errors").EnumerateArray());
            // Negative: the uploader applies his own file — refused; nothing written.
            var (ownStatus, own) = await OpeningAsync(Maker, "apply", good, importId);
            Assert.Equal(HttpStatusCode.BadRequest, ownStatus);
            Assert.Equal("لا يطبّق الملفَّ من رفعه؛ يطبّقه موظف آخر.", own.GetProperty("refusal").GetString());
            Assert.Null(await AcceptanceLeaveBalances.ReadAsync(employee, year));

            var (appliedStatus, applied) = await OpeningAsync(Checker, "apply", good, importId);
            Assert.Equal(HttpStatusCode.OK, appliedStatus);
            var balance = await AcceptanceLeaveBalances.ReadAsync(employee, year);
            Assert.Equal((30, 4), (balance!.Total, balance.Used));
            Assert.Equal("Opening:Entitlement:30|Opening:Used:4", await Db($"SELECT string_agg(\"Kind\" || ':' || \"Side\" || ':' || \"Days\", '|' ORDER BY \"Side\") FROM \"LeaveBalanceEntries\" " +
                $"WHERE \"LeaveBalanceId\" = '{balance.Id:D}' AND \"Source\" = 'OpeningImport' AND \"SourceRef\" = '{importId:D}';"));
            lineCount = await Db($"SELECT count(*) FROM \"LeaveBalanceEntries\" WHERE \"Source\" = 'OpeningImport' AND \"TenantId\" = '{TenantA}';");
            result = new { applied = applied.GetProperty("made").GetInt32(), balance = balance.Id };
        }
        else
        {
            // A second run of the class on the same stack: the agency's previous year took its file in the first run.
            Assert.Contains(clean.GetProperty("errors").EnumerateArray(), e => e.GetString()!.Contains("لا يُطبّق ملف ثانٍ", StringComparison.Ordinal));
            result = new { rerun = "the year's file was applied by an earlier run of this class; the refusal alone is proved" };
        }

        // Negative: the agency's year applied again — refused by name, nothing added.
        var (againStatus, again) = await OpeningAsync(Checker, "apply", good, importId);
        Assert.Equal(HttpStatusCode.BadRequest, againStatus);
        Assert.Contains("لا يُطبّق ملف ثانٍ", again.GetProperty("refusal").GetString() ?? string.Join(" ", again.GetProperty("errors").EnumerateArray()), StringComparison.Ordinal);
        Assert.Equal(lineCount, await Db($"SELECT count(*) FROM \"LeaveBalanceEntries\" WHERE \"Source\" = 'OpeningImport' AND \"TenantId\" = '{TenantA}';"));

        s.Steps($"""
            1. A hire (2020-01-01); no balance of {year} (the accrual opens this year and the next).
            2. a-contracts-maker's dry run of a file with an unknown employee on line 3 → the error names line 3; nothing written but the import's record.
            3. The corrected file's dry run is clean{(alreadyApplied ? " of rows, and refused for the year applied before (a second run on the same stack)" : "")}.
            {(alreadyApplied ? "4. (A second run: the positive apply happened in the first run.)" : "4. Negative: the uploader applies it → refused («لا يطبّق الملفَّ من رفعه»). a-contracts-checker applies it → a {year} balance 30/4 with two Opening lines (source the import).")}
            5. Negative: the agency's {year} applied again → refused by name; no line added.
            """);
        await s.AuditAsync(importId);
        s.Checks(new { importId, year, faultyErrors = errors, result, openingLines = lineCount });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac71f_A_sick_leave_without_a_balance_is_approved_within_its_limits_and_refused_past_the_yearly_one()
    {
        var s = await StartAsync("71f", "A sick leave with no balance row within the policy's limits approved; one past the yearly limit refused with the limit's message", Central, Maker, Checker);
        var employee = await HireAsync(s, "71f", new DateOnly(2020, 1, 1));
        var yearly = await PolicyAsync("Sick");
        var first = SundayOnOrAfter(Today.AddDays(1));
        if (first.AddDays(40).Year != first.Year)
            first = SundayOnOrAfter(new DateOnly(first.Year + 1, 1, 1));
        var second = first.AddDays(14);
        s.Before(new { employee, yearly, first = Iso(first), second = Iso(second) });
        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);

        var five = await LeaveAsync(maker, employee, "Sick", first, first.AddDays(4), $"{Marker}f: إجازة مرضية", "sick-1");
        await checker.PostAsync("approve-1", "ui/hr-contracts/LeaveRequests/Pending", $"ui/hr-contracts/LeaveRequests/Approve/{five:D}");
        Assert.Equal("Approved", await StatusAsync(five));
        Assert.Equal("0", await Db($"SELECT count(*) FROM \"LeaveBalances\" WHERE \"EmployeeId\" = '{employee:D}' AND \"LeaveType\" = 'Sick';"));

        // Eleven working days: 5 + 11 = 16 past the yearly 15.
        var eleven = await LeaveAsync(maker, employee, "Sick", second, second.AddDays(14), $"{Marker}f: إجازة مرضية تتجاوز الحد", "sick-2");
        var shown = await checker.PostAsync("approve-2", "ui/hr-contracts/LeaveRequests/Pending", $"ui/hr-contracts/LeaveRequests/Approve/{eleven:D}");
        Assert.Equal("Pending", await StatusAsync(eleven));
        Assert.True(shown.Says($"الحد السنوي ({N(yearly)} يوم)"), $"The refusal does not name the yearly limit: {shown.Alerts}");

        s.Steps($"""
            1. A hire (2020-01-01); agency A's sick policy: {yearly} days a year, no balance.
            2. A sick leave {Iso(first)}..{Iso(first.AddDays(4))} (5 working days) recorded and approved; no sick balance row exists or is made.
            3. Negative: {Iso(second)}..{Iso(second.AddDays(14))} (11 working days, 16 in the year) → refused, still Pending; the page names the yearly limit.
            """);
        await s.AuditAsync(five, eleven);
        s.Checks(new { approved = five, refused = eleven });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ g

    [SkippableFact]
    public async Task Ac71g_Of_150_pending_requests_the_oldest_is_on_the_approvers_list_and_a_branch_manager_sees_no_list()
    {
        var s = await StartAsync("71g", "150 pending requests: the oldest on «بانتظار اعتمادي» and in the list by its employee, all in order; a branch manager refused every list", Maker, Checker, BranchManager);
        var day = SundayOnOrAfter(Today.AddDays(120));
        var employees = (await CoreDb($"SELECT string_agg(\"Id\"::text, ',' ORDER BY \"Id\") FROM (SELECT \"Id\" FROM \"Employees\" WHERE \"TenantId\" = '{TenantA}' AND \"CurrentStatus\" = 0 ORDER BY \"Id\" LIMIT 400) e;"))
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
        var busy = (await Db($"SELECT coalesce(string_agg(\"EmployeeId\"::text, ','), '') FROM \"LeaveRequests\" WHERE \"StartDate\" = '{Iso(day)}';"))
            .Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var own = new[] { await EmployeeClaimAsync(Maker), await EmployeeClaimAsync(Checker) };
        var chosen = employees.Where(e => !busy.Contains(e.ToString("D")) && !own.Contains(e.ToString("D"), StringComparer.OrdinalIgnoreCase)).Take(150).ToList();
        AcceptanceGate.RequireData(s.Recorder, chosen.Count == 150, "لا يوجد 150 موظفاً فاعلاً متاحاً", "Fewer than 150 active employees of agency A are free on the day.");
        s.Before(new { day = Iso(day), employees = chosen.Count });

        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
        var created = new List<Guid>();
        // This run's own tag: a run stopped before its cleanup leaves its requests, and the next run counts only its own.
        var run = Guid.NewGuid().ToString("N")[..8];
        try
        {
            foreach (var (employee, i) in chosen.Select((e, i) => (e, i)))
                created.Add(await LeaveAsync(maker, employee, "Annual", day, day, $"{Marker}g-{run}-{i:D3}", $"pending-{i:D3}"));

            // The approver's queue, oldest first: every one of the 150 is there, in the order they were recorded.
            var positions = new Dictionary<Guid, int>();
            var position = 0;
            for (var page = 1; page <= 40 && positions.Count < created.Count; page++)
            {
                var html = (await checker.GetAsync($"queue-{page}", $"ui/hr-contracts/LeaveRequests/Pending?page={N(page)}")).Html;
                foreach (Match m in Regex.Matches(html, @"LeaveRequests/Approve/([0-9a-fA-F-]{36})"))
                {
                    position++;
                    var id = Guid.Parse(m.Groups[1].Value);
                    if (created.Contains(id))
                        positions.TryAdd(id, position);
                }

                if (!html.Contains("التالي", StringComparison.Ordinal))
                    break;
            }

            Assert.Equal(created.Count, positions.Count);
            Assert.Equal(created, created.OrderBy(id => positions[id]).ToList());
            var oldest = created[0];
            var byEmployee = await checker.GetAsync("by-employee", $"ui/hr-contracts/LeaveRequests?employeeId={chosen[0]:D}&status=Pending");
            Assert.True(byEmployee.Says($"LeaveRequests/Approve/{oldest:D}"), "The oldest request is not in the list filtered by its employee.");

            // Negative: the branch manager (BR1's scope, no hr-contracts role) is refused every HR.Contracts list and report.
            using var branch = await ScreenSession.OpenAsync(BranchManager, s.Recorder);
            var refused = new Dictionary<string, int>();
            foreach (var path in new[] { "ui/hr-contracts/LeaveRequests", "ui/hr-contracts/LeaveRequests/Pending", "ui/hr-contracts/LeaveRequests/Integrity",
                         "ui/hr-contracts/LeaveBalances", "ui/hr-contracts/LeaveBalances/Adjustments", "ui/hr-contracts/LeaveBalances/Differences",
                         "ui/hr-contracts/api/leave-requests/integrity-report" })
            {
                var page = await branch.GetAsync($"branch-{path.Split('/')[^1]}", path);
                refused[path] = (int)page.Status;
                Assert.True(page.Status == HttpStatusCode.Forbidden, $"{path} answered {(int)page.Status} to br1-mgr.");
                Assert.DoesNotContain(created, id => page.Says(id.ToString("D")));
            }

            s.Steps($"""
                1. a-contracts-maker records 150 one-day annual leaves of 150 active employees of agency A for {Iso(day)} (pending).
                2. a-contracts-checker's «بانتظار اعتمادي» (oldest first, 50 a page): all 150 there, in the order recorded; the oldest also in the list filtered by its employee.
                3. Negative: br1-mgr is refused (403) every HR.Contracts list and the integrity report; none of the requests appears to him.
                4. The 150 pending requests are deleted again by a-contracts-maker (the product's Delete).
                """);
            s.Checks(new { created = created.Count, oldest, oldestPosition = positions[oldest], newestPosition = positions[created[^1]], refused });
        }
        finally
        {
            foreach (var id in created)
                await maker.PostAsync($"delete-{id:N}"[..15], "ui/hr-contracts/LeaveRequests", $"ui/hr-contracts/LeaveRequests/Delete/{id:D}");
        }

        Assert.Equal("0", await Db($"SELECT count(*) FROM \"LeaveRequests\" WHERE \"Notes\" LIKE '{Marker}g-{run}-%' AND \"Status\" = 'Pending';"));
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ h

    [SkippableFact]
    public async Task Ac71h_The_integrity_report_shows_a_request_without_a_transaction_two_people_repair_it_and_an_approval_without_one_is_refused()
    {
        var s = await StartAsync("71h", "The integrity report lists an approved request without a transaction (the indexed fixture) and two people repair it; a pending one without a transaction is refused before any claim, an advance's transaction untouched", Central, Maker, Checker);
        var employee = await HireAsync(s, "71h", new DateOnly(2020, 1, 1));
        var notice = await PolicyAsync("Annual", "MinNoticeDays");
        var approvedStart = SundayOnOrAfter(Today.AddDays(-30));
        var pendingStart = SundayOnOrAfter(Today.AddDays(notice + 1));
        var approvedId = Guid.NewGuid();
        var pendingId = Guid.NewGuid();
        var balance = await AcceptanceLeaveBalances.WaitAsync(employee, pendingStart.Year);
        Assert.True(balance is not null, $"No annual balance of {pendingStart.Year} for the hire.");

        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
        // The employee's advance: a LeaveAdvance transaction of his, pending, which the older approval would have completed.
        var advance = await maker.PostAsync("advance", "ui/hr-contracts/AdvanceRequests/Create", "ui/hr-contracts/AdvanceRequests/Create",
            new Dictionary<string, string> { ["EmployeeId"] = employee.ToString("D"), ["Amount"] = "25000", ["Reason"] = $"{Marker}h: سلفة" });
        Assert.True((int)advance.Status is >= 300 and < 400, $"AdvanceRequests/Create: {(int)advance.Status} {advance.Alerts}");
        var advanceTransaction = await Db($"SELECT t.\"Id\" || '|' || t.\"State\" || '|' || t.\"UpdatedAt\"::text FROM \"AdvanceRequests\" a JOIN \"ServiceTransactions\" t ON t.\"Id\" = a.\"ServiceTransactionId\" WHERE a.\"EmployeeId\" = '{employee:D}' LIMIT 1;");

        var (exit, output) = await AcceptanceMessagingHelper.RunScriptAsync("acceptance-lva071-integrity.ps1",
            ("TenantId", TenantA), ("EmployeeId", employee.ToString("D")), ("OrgUnitId", Hq.ToString("D")),
            ("ApprovedId", approvedId.ToString("D")), ("ApprovedStart", Iso(approvedStart)), ("PendingId", pendingId.ToString("D")),
            ("PendingStart", Iso(pendingStart)), ("EvidenceDir", s.Recorder.Folder));
        Assert.True(exit == 0, $"The fixture's script failed: {output}");
        using var fixtureReport = AcceptanceMessagingHelper.TryParseJson(output);
        Assert.NotNull(fixtureReport);
        var fixture = AcceptanceFixtureEvidence.Expect(fixtureReport.RootElement.GetProperty("fixture"), "AC-LVA-71-approved-without-transaction");
        s.Before(new { employee, approvedId, pendingId, advanceTransaction, fixture, balance = new { balance!.Total, balance.Used } });

        // Negative: the pending request without a transaction — refused at its approval before anything is claimed.
        var refusal = await checker.PostAsync("approve-without-transaction", "ui/hr-contracts/LeaveRequests/Pending", $"ui/hr-contracts/LeaveRequests/Approve/{pendingId:D}");
        Assert.Equal("Pending", await StatusAsync(pendingId));
        Assert.True(refusal.Says("الطلب بلا معاملة خدمة؛ راجع تقرير سلامة الطلبات"), $"The refusal is not named: {refusal.Alerts}");
        Assert.Equal(balance.Used, (await AcceptanceLeaveBalances.ReadAsync(employee, pendingStart.Year))!.Used);
        Assert.Equal(advanceTransaction, await Db($"SELECT t.\"Id\" || '|' || t.\"State\" || '|' || t.\"UpdatedAt\"::text FROM \"AdvanceRequests\" a JOIN \"ServiceTransactions\" t ON t.\"Id\" = a.\"ServiceTransactionId\" WHERE a.\"EmployeeId\" = '{employee:D}' LIMIT 1;"));

        // The report lists the approved one (page and API).
        var reportPage = await ReportPageOfAsync(maker, approvedId, "report");
        Assert.True(reportPage > 0, "The integrity report does not list the approved request without a transaction (every page read).");
        var (apiTotal, apiListed) = await ReportApiListsAsync(approvedId);
        Assert.True(apiListed, $"The integrity report's API does not list the approved request without a transaction ({apiTotal} rows read).");

        // The repair: the maker records it with a reason; his own approval is refused; the checker approves it.
        await maker.PostAsync("record-repair", "ui/hr-contracts/LeaveRequests/Integrity", $"ui/hr-contracts/LeaveRequests/RecordRepair/{approvedId:D}",
            new Dictionary<string, string> { ["kind"] = "NoTransaction", ["reason"] = $"{Marker}h: طلب من البيانات القديمة بلا معاملة" });
        var repair = Guid.Parse(await Db($"SELECT \"Id\" FROM \"LeaveRequestRepairs\" WHERE \"LeaveRequestId\" = '{approvedId:D}' AND \"State\" = 'Pending';"));
        await maker.PostAsync("maker-approves-repair", "ui/hr-contracts/LeaveRequests/Integrity", $"ui/hr-contracts/LeaveRequests/ApproveRepair/{repair:D}");
        Assert.Equal("Pending", await Db($"SELECT \"State\" FROM \"LeaveRequestRepairs\" WHERE \"Id\" = '{repair:D}';"));
        await checker.PostAsync("checker-approves-repair", "ui/hr-contracts/LeaveRequests/Repairs", $"ui/hr-contracts/LeaveRequests/ApproveRepair/{repair:D}");
        Assert.Equal("Approved", await Db($"SELECT \"State\" FROM \"LeaveRequestRepairs\" WHERE \"Id\" = '{repair:D}';"));
        var repaired = await Db($"SELECT t.\"State\" || '|' || (t.\"EmployeeId\" = l.\"EmployeeId\")::text FROM \"LeaveRequests\" l JOIN \"ServiceTransactions\" t ON t.\"Id\" = l.\"ServiceTransactionId\" WHERE l.\"Id\" = '{approvedId:D}';");
        Assert.Equal("Completed|true", repaired);
        Assert.Equal("1", await Db($"SELECT count(*) FROM \"ServiceTransactionStateHistories\" h JOIN \"LeaveRequests\" l ON l.\"ServiceTransactionId\" = h.\"TransactionId\" WHERE l.\"Id\" = '{approvedId:D}' AND h.\"Reason\" LIKE '%{repair:D}%' AND h.\"ToState\" = 'Completed';"));
        Assert.Equal(0, await ReportPageOfAsync(maker, approvedId, "report-after"));
        var (apiTotalAfter, apiListedAfter) = await ReportApiListsAsync(approvedId);
        Assert.False(apiListedAfter, "The repaired request is still in the report's API.");

        s.Steps($"""
            1. A hire (2020-01-01) with an advance (a-contracts-maker; its LeaveAdvance transaction pending).
            2. The indexed fixture AC-LVA-71-approved-without-transaction (scripts/acceptance-lva071-integrity.ps1, as hr_contracts_migrator): an approved «other» leave and a pending annual leave, neither with a transaction.
            3. Negative: a-contracts-checker approves the pending one → refused «الطلب بلا معاملة خدمة؛ راجع تقرير سلامة الطلبات», still Pending; the balance's used days and the advance's transaction unchanged.
            4. The integrity report (page and API, every page read; oldest start first) lists the approved one; a-contracts-maker records its repair with a reason; his own approval is refused; a-contracts-checker approves it → the request has its own Completed transaction, its history naming the repair; the report no longer lists it.
            """);
        await s.AuditAsync(approvedId, pendingId, repair);
        s.Checks(new { approvedId, pendingId, repair, repaired, advanceTransaction, reportPage, reportRowsBefore = apiTotal, reportRowsAfter = apiTotalAfter });
        s.Recorder.WriteResult("Pass");
    }
}
