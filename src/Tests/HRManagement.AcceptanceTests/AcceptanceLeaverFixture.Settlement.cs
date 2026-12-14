using System.Globalization;

namespace HRManagement.AcceptanceTests;

/// <summary>An approved advance of a copy: its HR.Contracts id, its amount, and Payroll's installments (by their number).</summary>
internal sealed record LeaverAdvance(Guid AdvanceId, decimal Amount, IReadOnlyList<Guid> Installments);

/// <summary>
/// PLAN-64 (P-10): the leaver fixture's options for the final settlement, each made on the products' own screens by the people who own
/// them. The templates are never changed, and no SQL write lives here: the class's named allowances are the class's own.
/// <list type="bullet">
/// <item><b>A hired copy</b> (<see cref="HiredAsync"/>): AC-HCM-29's hire through its saga with an expected start the scenario gives — his
/// contract active with the offer's grade and salary, so his pay profile is priced and starts on the contract's date, not the hire's.</item>
/// <item><b>An earlier employment record</b> (<see cref="EmploymentRecordAsync"/>): HR.Core's own form (<c>central-a</c>), ended the day
/// before the next one starts, so his service is counted from it without an interruption.</item>
/// <item><b>An approved advance</b> (<see cref="AdvanceAsync"/>): HR.Contracts' advance path (the maker files, the checker approves), whose
/// installments Payroll makes.</item>
/// <item><b>A verified bank account</b> (<see cref="VerifiedAccountAsync"/>): payroll-processor registers, payroll-approver verifies.</item>
/// <item><b>The custody's return</b> (<see cref="ReturnCustodyAsync"/>): the logistics maker returns PLAN-62's custody with its evidence.</item>
/// </list>
/// </summary>
internal static partial class AcceptanceLeaverFixture
{
    public const string Marker64 = "AC-SEP-64";
    private static readonly TimeSpan HireWindow64 = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan InstallmentsWindow = TimeSpan.FromSeconds(90);

    /// <summary>
    /// A copy made by the hire path, starting on <paramref name="start"/> (HR.Core's hire date, the contract's start and the pay profile's
    /// date): Active once the hire saga completed, its contract active, its pay profile active and priced, HR.Contracts holding its unit.
    /// </summary>
    public static async Task<LeaverCopy> HiredAsync(string tag, DateOnly start, EvidenceRecorder recorder)
    {
        var (employeeText, transaction) = await AcHcm29HireContractTests.HireThroughTheSagaAsync(tag, expectedStart: start);
        var employee = Guid.Parse(employeeText);
        var status = await PollReadAsync(SeparationJourney.Core, $"SELECT \"CurrentStatus\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}';", "0", HireWindow64);
        Assert.True(status == "0", $"The hired employee {employee:D} is not Active after the hire saga ({status}).");
        var contractText = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT \"Id\" FROM \"Contracts\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\"='Active' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
        Assert.True(Guid.TryParse(contractText, out var contract), $"No active contract for the hired employee {employee:D}.");
        var unitText = await SeparationJourney.ReadAsync(SeparationJourney.Core, $"SELECT COALESCE(\"PrimaryOrgUnitId\"::text,'') FROM \"Employees\" WHERE \"Id\"='{employee:D}';");
        Assert.True(Guid.TryParse(unitText, out var unit), $"The hired employee {employee:D} has no unit.");
        var priced = await PollReadAsync(SeparationJourney.Payroll,
            $"SELECT count(*)::text FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}' AND \"IsActive\" AND \"BaseSalary\" > 0;", "1", HireWindow64);
        Assert.True(priced == "1", $"The hired employee {employee:D} has no active priced pay profile ({priced}).");
        var from = await SeparationJourney.ReadAsync(SeparationJourney.Payroll,
            $"SELECT to_char(\"EffectiveFrom\", 'YYYY-MM-DD') FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}' AND \"IsActive\" LIMIT 1;");

        var label = $"{Marker64}-{tag}";
        await AwaitUnitAsync(employee, unit, label);
        recorder.CaptureHttp($"copy-hired-{tag}", "FIXTURE", "/fixture/leaver-hired", 200,
            new { tag, employee, contract, unit, transaction, start = SeparationJourney.Iso(start), profileFrom = from });
        return new LeaverCopy(employee, contract, unit, label);
    }

    /// <summary>
    /// An earlier employment record on HR.Core's form (<c>central-a</c>), from <paramref name="start"/> to <paramref name="end"/>. Ended, it
    /// blocks no run (an open record with no regime would); ended the day before the next record starts, it adds no interruption.
    /// </summary>
    public static async Task<Guid> EmploymentRecordAsync(LeaverCopy copy, DateOnly start, DateOnly end, EvidenceRecorder recorder)
    {
        using (var central = await ScreenSession.OpenAsync("central-a", recorder))
        {
            var page = await central.PostAsync($"copy-record-{copy.Label}", $"ui/hr-core/EmploymentRecords/Create?employeeId={copy.EmployeeId:D}",
                "ui/hr-core/EmploymentRecords/Create",
                new Dictionary<string, string>
                {
                    ["EmployeeId"] = copy.EmployeeId.ToString("D"),
                    ["PositionTitle"] = "وظيفة سابقة لنسخة المغادر",
                    ["StartDate"] = SeparationJourney.Iso(start),
                    ["EndDate"] = SeparationJourney.Iso(end),
                    ["EmploymentType"] = "Permanent",
                    ["Status"] = "active",
                    ["Notes"] = $"{Marker64}: سجل خدمة سابق"
                });
            Assert.True((int)page.Status < 400, $"EmploymentRecords/Create: {(int)page.Status} {page.Alerts} {SeparationJourney.ValidationErrors(page.Html)}");
        }

        var id = await SeparationJourney.ReadAsync(SeparationJourney.Core,
            $"SELECT \"Id\" FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND \"StartDate\"::date='{SeparationJourney.Iso(start)}' LIMIT 1;");
        Assert.True(Guid.TryParse(id, out var record), $"No employment record from {SeparationJourney.Iso(start)} for {copy.Label}.");
        recorder.CaptureHttp($"copy-record-{copy.Label}", "FIXTURE", "/fixture/leaver-employment-record", 200,
            new { copy = copy.Label, record, start = SeparationJourney.Iso(start), end = SeparationJourney.Iso(end) });
        return record;
    }

    /// <summary>
    /// An advance of <paramref name="amount"/>: filed by <c>a-contracts-maker</c>, approved by <c>a-contracts-checker</c>; HR.Contracts plans
    /// its installments and Payroll makes one deduction per installment (<c>AdvanceRequestId={id}</c>), waited for here.
    /// </summary>
    public static async Task<LeaverAdvance> AdvanceAsync(LeaverCopy copy, decimal amount, EvidenceRecorder recorder)
    {
        using (var maker = await ScreenSession.OpenAsync("a-contracts-maker", recorder))
        {
            var filed = await maker.PostAsync($"advance-{copy.Label}", "ui/hr-contracts/AdvanceRequests/Create", "ui/hr-contracts/AdvanceRequests/Create",
                new Dictionary<string, string>
                {
                    ["EmployeeId"] = copy.EmployeeId.ToString("D"),
                    ["Amount"] = amount.ToString("0", CultureInfo.InvariantCulture),
                    ["Reason"] = $"{Marker64}: سلفة نسخة المغادر"
                });
            Assert.True((int)filed.Status is >= 300 and < 400, $"AdvanceRequests/Create: {(int)filed.Status} {filed.Alerts} {SeparationJourney.ValidationErrors(filed.Html)}");
        }

        var idText = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT \"Id\" FROM \"AdvanceRequests\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND \"Status\"='Pending' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
        Assert.True(Guid.TryParse(idText, out var advance), $"No pending advance for {copy.Label}.");
        using (var checker = await ScreenSession.OpenAsync("a-contracts-checker", recorder))
        {
            var approved = await checker.PostAsync($"advance-approve-{copy.Label}", "ui/hr-contracts/AdvanceRequests/Index", $"ui/hr-contracts/AdvanceRequests/Approve/{advance:D}");
            Assert.True((int)approved.Status < 400, $"AdvanceRequests/Approve: {(int)approved.Status} {approved.Alerts}");
        }

        Assert.Equal("Approved", await SeparationJourney.ReadAsync(SeparationJourney.Contracts, $"SELECT \"Status\" FROM \"AdvanceRequests\" WHERE \"Id\"='{advance:D}';"));
        var planned = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
            $"SELECT \"NumberOfInstallments\"::text FROM \"AdvanceInstallmentPlans\" WHERE \"AdvanceRequestId\"='{advance:D}';");
        var expected = int.Parse(planned, CultureInfo.InvariantCulture);
        var made = await PollReadAsync(SeparationJourney.Payroll,
            $"SELECT count(*)::text FROM \"DeductionRecords\" WHERE \"SourceReference\"='AdvanceRequestId={advance:D}';", planned, InstallmentsWindow);
        Assert.True(made == planned, $"Payroll made {made} installments of {copy.Label}'s advance, not {expected}.");
        var installments = (await SeparationJourney.ReadAsync(SeparationJourney.Payroll,
                "SELECT string_agg(\"Id\"::text, ',' ORDER BY \"InstallmentNumber\") FROM \"DeductionRecords\" " +
                $"WHERE \"SourceReference\"='AdvanceRequestId={advance:D}';"))
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
        recorder.CaptureHttp($"advance-{copy.Label}", "FIXTURE", "/fixture/leaver-advance", 200,
            new { copy = copy.Label, advance, amount, installments = installments.Count });
        return new LeaverAdvance(advance, amount, installments);
    }

    /// <summary>
    /// An annual leave entitlement of <paramref name="days"/> for <paramref name="year"/>: the balance the execution prorates (the effective
    /// year) or carries over (the year before), PLAN-64's D-SEP-3. PLAN-71 (P-13): the year's balance is the accrual's (waited for) or made on
    /// HR.Contracts' Create page (the policy's entitlement for the copy's service start: no number typed), then brought to
    /// <paramref name="days"/> by an adjustment that a-contracts-maker records and a-contracts-checker approves. False, with nothing made, for
    /// a year the copy was not in service in (hired after it): no balance of that year can exist.
    /// </summary>
    public static async Task<bool> LeaveBalanceAsync(LeaverCopy copy, int year, int days, EvidenceRecorder recorder)
    {
        using var maker = await ScreenSession.OpenAsync("a-contracts-maker", recorder);
        using var checker = await ScreenSession.OpenAsync("a-contracts-checker", recorder);
        var balance = await AcceptanceLeaveBalances.WaitAsync(copy.EmployeeId, year, seconds: 60)
                      ?? await AcceptanceLeaveBalances.CreateAsync(maker, copy.EmployeeId, year, $"balance-{copy.Label}-{year}");
        if (balance is null)
            return false;
        await AcceptanceLeaveBalances.AdjustToAsync(maker, checker, copy.EmployeeId, year, days, $"{Marker64}: رصيد سنة {year} لنسخة التسوية",
            $"balance-{copy.Label}-{year}");
        return true;
    }

    /// <summary>A verified account (AC-PAY-59's step 2): registered by payroll-processor, verified by payroll-approver. Answers its id.</summary>
    public static async Task<string> VerifiedAccountAsync(LeaverCopy copy, PayrollApi processor, PayrollApi approver, string mark, EvidenceRecorder recorder)
    {
        var employee = copy.EmployeeId.ToString("D");
        return await AcceptancePayrollAccounts.GiveVerifiedAccountAsync(recorder, processor.Http, approver.Http, employee,
            AcceptancePayrollAccounts.Iban(employee, mark), $"كتاب المصرف — {Marker64} {copy.Label}", $"account-{copy.Label}");
    }

    /// <summary>The custody returned by the logistics maker on the asset's page, with its evidence reference (PLAN-62's return).</summary>
    public static async Task ReturnCustodyAsync(LeaverCopy copy, LeaverCustody custody, EvidenceRecorder recorder)
    {
        using var logistics = await ScreenSession.OpenAsync("a-logistics-maker", recorder);
        var page = await logistics.PostAsync($"custody-return-{copy.Label}", CustodyJourney.AssetPage(custody.AssetId), "ui/admin-logistics/Assets/ReturnAssignment",
            new Dictionary<string, string>
            {
                ["assignmentId"] = custody.AssignmentId.ToString("D"),
                ["assetId"] = custody.AssetId.ToString("D"),
                ["evidenceRef"] = $"{Marker64}-RETURN-{copy.Label}"
            });
        Assert.True((int)page.Status < 400, $"Assets/ReturnAssignment: {(int)page.Status} {page.Alerts}");
        // A refused return redirects too: the assignment itself says whether it was returned.
        Assert.True(await CustodyJourney.AssignmentStatusAsync(custody.AssignmentId) != CustodyJourney.Active,
            $"The custody of {copy.Label} is still active after its return: {page.Alerts}");
    }
}
