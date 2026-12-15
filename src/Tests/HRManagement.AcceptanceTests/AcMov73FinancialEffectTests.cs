using System.Globalization;
using HRManagement.ServiceDefaults;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-73 (AC-MOV-73a..f): a movement's pay effect, applied once and correctly — one point of application in Payroll (the saga's
/// party step), through the salary-change applier — on the production-like stack (the applications on their <c>*_app</c> roles under
/// enforced row security), through the gateway and the screens:
/// <list type="bullet">
/// <item>a: a transfer to a higher grade — the approver's page shows Payroll's estimate; after the execution one version of the pay
/// profile with the source «نقل» and the request as its reference, from the date's rule; the base rose by the difference once; no
/// one-off payment; the read model shows what Payroll applied;</item>
/// <item>b: the final event again, the party step resent as a resume sends it, and a late acknowledgement — nothing more;
/// <c>movement_pay_effect_missing_total</c> does not grow;</item>
/// <item>c: a transfer inside the grade moves the unit alone, in one version; a target grade whose bounds the result leaves is refused in
/// the estimate and at the approval; an estimate made stale between the approval and the execution (a two-person change of the class's
/// own grade) faults Payroll's party by name and nothing is applied;</item>
/// <item>d: a transfer dated inside a month settled for the employee (the seed's last posted regular month, the registry's
/// <c>seed-settled</c> rule) applies from the first open month; the rest is in the pending report and paid by no adjustment or run
/// line;</item>
/// <item>e: the free financial impact's page and POST answer 404; amount fields forged into the execution's POST change nothing;</item>
/// <item>f: the saga's compensation command restores the values before by one reverse change; delivered again, nothing;</item>
/// <item>and a secondment activated pays nothing (Payroll's «no change»).</item>
/// </list>
/// <b>Isolation and dates.</b> Every scenario moves employees it hires itself through the hire saga (their contracts active, their pay
/// profiles priced: <see cref="AcceptanceLeaverFixture.HiredAsync"/>); every date is built from today, and the one past month (d) comes from
/// the months' registry. The class creates no payroll run. <b>No SQL write:</b> every value is read; the messages of b and f are the saga's
/// own messages, published on the broker as the saga publishes them (a transfer cannot be compensated from a page after its execution).
/// </summary>
[Trait("Plan", "73")]
[Trait("Wave", "2")]
[RequiredAcceptance]
public partial class AcMov73FinancialEffectTests
{
    internal const string Ac = "AC-MOV-73";
    internal const string Movements = "a-movements";
    internal const string Approver = "a-management-approver";
    internal const string Processor = "payroll-processor";
    internal const string PayrollApprover = "payroll-approver";
    internal const string MovementsDb = "hr_movements_db";
    internal const string PayrollDb = "payroll_db";
    internal static readonly Guid AgencyA = AcceptanceSeedIds.AgencyAId;
    internal static readonly string TenantA = AgencyA.ToString("D");
    private static readonly TimeSpan SagaWindow = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan MessageWindow = TimeSpan.FromSeconds(90);

    // The texts the product shows (MovementPayMessages, TransferPayEstimateView, PayProfileChangeMessages).
    internal const string StaleEstimate = "التقدير المعتمد لم يعد صحيحاً؛ يلزم اعتماد جديد";
    internal const string OutOfBounds = "الراتب المقترح خارج حدود الدرجة";
    internal const string SecondmentNoEffect = "لا أثر مالي حتى يُعتمد قانونياً";
    internal const string ManualException = "فرق لا تبرره الدرجة يُطلب بطلب تغيير راتب يدوي في الرواتب، ويعتمده شخص ثانٍ";
    internal const string LegalReference = "القرار 73 لعام 2026";

    // Payroll's enums as stored.
    private const int Applied = 1;
    private const int NoChange = 2;
    private const int Compensated = 2;
    private const int NothingToUndo = 3;
    private const int SourceTransfer = 4;
    private const int SourceCorrection = 5;

    /// <summary>The product compares the execution with the UTC date (MovementWorkflowRules.IsEffectiveDateReached).</summary>
    internal static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    internal static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    internal static Task<string> Pay(string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(PayrollDb, sql);

    internal static Task<string> Mov(string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(MovementsDb, sql);

    internal static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    // ---------------------------------------------------------------- the employee and his pay

    /// <summary>An employee of agency A made by the hire path, his contract active and his pay profile priced, from <paramref name="start"/>.</summary>
    internal static Task<LeaverCopy> HireAsync(Sep60Scenario s, string tag, DateOnly start) =>
        AcceptanceLeaverFixture.HiredAsync($"73{tag}", start, s.Recorder);

    internal sealed record Profile(Guid Id, Guid? Grade, string GradeCode, decimal Base, Guid? Unit, string Regime, DateOnly From);

    internal static async Task<Profile> ActiveProfileAsync(Guid employee)
    {
        var row = await Pay(
            "SELECT p.\"Id\"::text || '|' || COALESCE(p.\"PayGradeId\"::text,'') || '|' || COALESCE(g.\"GradeCode\",'') || '|' || " +
            "(CASE WHEN p.\"BaseSalary\" > 0 THEN p.\"BaseSalary\" ELSE COALESCE(g.\"BaseSalary\", 0) END)::text || '|' || " +
            "COALESCE(p.\"OrgUnitId\"::text,'') || '|' || COALESCE(p.\"RegimeCode\",'') || '|' || to_char(p.\"EffectiveFrom\", 'YYYY-MM-DD') " +
            $"FROM \"EmployeePayProfiles\" p LEFT JOIN \"PayGrades\" g ON g.\"Id\" = p.\"PayGradeId\" WHERE p.\"EmployeeId\"='{employee:D}' AND p.\"IsActive\" LIMIT 1;");
        var p = row.Split('|');
        Assert.True(p.Length == 7, $"No active pay profile for {employee:D}: «{row}».");
        return new Profile(Guid.Parse(p[0]), Guid.TryParse(p[1], out var g) ? g : null, p[2], decimal.Parse(p[3], CultureInfo.InvariantCulture),
            Guid.TryParse(p[4], out var u) ? u : null, p[5], DateOnly.ParseExact(p[6], "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    /// <summary>The employee's pay as the database holds it: the versions, the change requests of a reference, the adjustments.</summary>
    internal static async Task<(long Versions, long Requests, long Adjustments)> CountsAsync(Guid employee, string reference) =>
        (long.Parse(await Pay($"SELECT count(*)::text FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{employee:D}';"), CultureInfo.InvariantCulture),
         long.Parse(await Pay($"SELECT count(*)::text FROM \"PayProfileChangeRequests\" WHERE \"EmployeeId\"='{employee:D}' AND \"SourceReference\" LIKE '{reference}%';"), CultureInfo.InvariantCulture),
         long.Parse(await Pay($"SELECT count(*)::text FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}';"), CultureInfo.InvariantCulture));

    internal sealed record Grade(Guid Id, string Code, decimal Base, decimal Min, decimal Max);

    /// <summary>Agency A's grades in the active scale in force today (the class's own grades left out).</summary>
    internal static async Task<IReadOnlyList<Grade>> GradesAsync()
    {
        var rows = await Pay(
            "SELECT COALESCE(string_agg(g.\"Id\"::text || '|' || g.\"GradeCode\" || '|' || g.\"BaseSalary\"::text || '|' || g.\"MinSalary\"::text || '|' || " +
            "g.\"MaxSalary\"::text, E'\\n'), '') FROM \"PayGrades\" g JOIN \"SalaryScales\" s ON s.\"Id\" = g.\"SalaryScaleId\" " +
            $"WHERE g.\"TenantId\"='{TenantA}' AND s.\"IsActive\" AND s.\"EffectiveFrom\" <= now() AND (s.\"EffectiveTo\" IS NULL OR s.\"EffectiveTo\" >= now()) " +
            "AND g.\"GradeCode\" NOT LIKE 'M73-%';");
        return rows.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('|')).Select(p => new Grade(
            Guid.Parse(p[0]), p[1], decimal.Parse(p[2], CultureInfo.InvariantCulture), decimal.Parse(p[3], CultureInfo.InvariantCulture),
            decimal.Parse(p[4], CultureInfo.InvariantCulture))).ToList();
    }

    /// <summary>A grade whose scale value is above the employee's base and inside its own bounds: the transfer raises the base to it.</summary>
    internal static async Task<Grade> HigherGradeAsync(Sep60Scenario s, Profile profile)
    {
        var grade = (await GradesAsync())
            .Where(g => !string.Equals(g.Code, profile.GradeCode, StringComparison.OrdinalIgnoreCase) && g.Base > profile.Base
                        && (g.Min == 0 || g.Min <= g.Base) && (g.Max == 0 || g.Base <= g.Max))
            .OrderBy(g => g.Base).FirstOrDefault();
        AcceptanceGate.RequireData(s.Recorder, grade is not null, "لا توجد درجة أعلى من راتب الموظف في سلّم الجهة A", "Agency A's scale has no grade above the hire's base.");
        return grade!;
    }

    // ---------------------------------------------------------------- the date's rule, as the applier defines a settled month

    /// <summary>A run whose period holds the day, live, frozen or approved or posted (or a regular one being calculated), that covers the
    /// employee (a regular run covers everyone; another type by its lines) — PayProfileChangeRules.FindBlockingRunAsync, read here.</summary>
    internal static async Task<bool> SettledAsync(DateOnly day, Guid employee) => await Pay(
        $"SELECT EXISTS (SELECT 1 FROM \"PayrollRuns\" r WHERE r.\"TenantId\"='{TenantA}' AND r.\"PeriodStart\" <= '{Iso(day)}' AND r.\"PeriodEnd\" >= '{Iso(day)}' " +
        "AND r.\"Status\" NOT IN (5, 8) AND (r.\"ResultsFrozen\" OR r.\"Status\" IN (2, 4) OR (r.\"RunType\" = 'Regular' AND r.\"Status\" IN (6, 7))) " +
        $"AND (r.\"RunType\" = 'Regular' OR EXISTS (SELECT 1 FROM \"SalaryLines\" l WHERE l.\"PayrollRunId\" = r.\"Id\" AND l.\"EmployeeId\" = '{employee:D}')))::text;") == "true";

    /// <summary>P-6: a month's first day — the decision's date when it is one, else the next month's — after every month settled for him.</summary>
    internal static async Task<DateOnly> ExpectedStartAsync(DateOnly effective, Guid employee)
    {
        var start = effective.Day == 1 ? effective : new DateOnly(effective.Year, effective.Month, 1).AddMonths(1);
        while (await SettledAsync(start, employee))
            start = start.AddMonths(1);
        return start;
    }

    /// <summary>D-MOV-8: whole months at the monthly difference, a part of a month by its days over the month's (2 decimals, away from zero).</summary>
    internal static decimal ExpectedPending(decimal monthly, DateOnly from, DateOnly start)
    {
        if (start <= from || monthly == 0)
            return 0m;
        decimal total = 0;
        for (var cursor = from; cursor < start;)
        {
            var days = DateTime.DaysInMonth(cursor.Year, cursor.Month);
            var monthEnd = new DateOnly(cursor.Year, cursor.Month, days);
            var end = monthEnd < start.AddDays(-1) ? monthEnd : start.AddDays(-1);
            var count = end.DayNumber - cursor.DayNumber + 1;
            total += count == days ? monthly : decimal.Round(monthly * count / days, 2, MidpointRounding.AwayFromZero);
            cursor = end.AddDays(1);
        }

        return total;
    }

    // ---------------------------------------------------------------- the transfer on the screens

    internal static async Task<Guid> TransferAsync(ScreenSession movements, string step, Guid employee, Guid from, Guid to, DateOnly effective, string? grade)
    {
        var reason = $"{Ac} {step} {Guid.NewGuid():N}"[..48];
        var fields = new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["FromOrgUnitId"] = from.ToString("D"),
            ["ToOrgUnitId"] = to.ToString("D"),
            ["RequestDate"] = Iso(Today),
            ["EffectiveDate"] = Iso(effective),
            ["Reason"] = reason,
        };
        if (grade is not null)
            fields["TargetPayGradeCode"] = grade;
        var page = await movements.PostAsync(step, "ui/hr-movements/TransferRequests/Create", "ui/hr-movements/TransferRequests/Create", fields);
        var id = await Mov($"SELECT COALESCE((SELECT \"Id\"::text FROM \"TransferRequests\" WHERE \"Reason\"='{reason}'), '');");
        Assert.True(Guid.TryParse(id, out var transfer), $"{step}: the transfer was not recorded: {(int)page.Status} {page.Alerts}");
        return transfer;
    }

    internal static Guid OtherUnit(Guid unit) =>
        unit == AcceptanceSeedIds.Br1OrgUnitId ? AcceptanceSeedIds.Br2OrgUnitId : AcceptanceSeedIds.Br1OrgUnitId;

    internal static Task<string> StatusAsync(Guid transfer) =>
        Mov($"SELECT COALESCE((SELECT \"Status\"::text || '|' || \"IsCancelled\"::text FROM \"TransferRequests\" WHERE \"Id\"='{transfer:D}'), '');");

    /// <summary>The estimate stored with the approval: the new grade, the new base and the start.</summary>
    internal static Task<string> StoredEstimateAsync(Guid transfer) => Mov(
        "SELECT COALESCE((SELECT COALESCE(\"PayEstimateNewGradeCode\",'') || '|' || COALESCE(\"PayEstimateNewBase\"::text,'') || '|' || " +
        $"COALESCE(to_char(\"PayEstimateStartsFrom\", 'YYYY-MM-DD'),'') FROM \"TransferRequests\" WHERE \"Id\"='{transfer:D}'), '');");

    private static async Task<string> UntilAsync(Func<Task<string>> read, Func<string, bool> done, TimeSpan window)
    {
        var started = DateTime.UtcNow;
        while (true)
        {
            var value = await read();
            if (done(value) || DateTime.UtcNow - started > window)
                return value;
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }

    /// <summary>The transfer's saga, read after the event that ends it: its state, the faulted party and its reason.</summary>
    internal static Task<string> SagaEndAsync(Guid transfer) => UntilAsync(
        () => Mov("SELECT COALESCE((SELECT \"CurrentState\" || '|' || COALESCE(\"LastFaultParty\",'') || '|' || COALESCE(\"LastFaultReason\",'') " +
                  $"FROM \"TransferSagaStates\" WHERE \"TransferRequestId\"='{transfer:D}' LIMIT 1), '');"),
        state => state.Split('|')[0] is "Completed" or "AwaitingIntervention" or "Cancelled", SagaWindow);

    /// <summary>a-movements executes from the details page's token (with <paramref name="forged"/> fields, if any), and the saga ends.</summary>
    internal static async Task<string> ExecuteAsync(ScreenSession movements, string step, Guid transfer, IReadOnlyDictionary<string, string>? forged = null)
    {
        var page = await movements.PostAsync(step, $"ui/hr-movements/TransferRequests/Details/{transfer:D}", $"ui/hr-movements/TransferRequests/Execute/{transfer:D}", forged);
        Assert.True(await StatusAsync(transfer) == "4|false", $"{step}: the execution was refused: {page.Alerts}");
        return await SagaEndAsync(transfer);
    }

    /// <summary>Payroll's effect row of the request: outcome | change request | applied from | pending | compensation | kind.</summary>
    internal static Task<string> EffectAsync(Guid request) => UntilAsync(
        () => Pay("SELECT COALESCE((SELECT \"Outcome\"::text || '|' || COALESCE(\"ChangeRequestId\"::text,'') || '|' || " +
                  "COALESCE(to_char(\"AppliedFrom\", 'YYYY-MM-DD'),'') || '|' || COALESCE(\"PendingRetroAmount\"::text,'') || '|' || \"Compensation\"::text || '|' || " +
                  $"\"MovementType\"::text FROM \"MovementPayEffects\" WHERE \"TenantId\"='{TenantA}' AND \"MovementRequestId\"='{request:D}'), '');"),
        value => value.Length > 0 && !value.StartsWith("0|", StringComparison.Ordinal), MessageWindow);

    /// <summary>The read model's row of what Payroll applied (HR.Movements' consumer of IMovementPayEffectApplied), read after the event.</summary>
    internal static Task<string> ReadModelAsync(Guid transfer, string outcome) => UntilAsync(
        () => Mov("SELECT COALESCE((SELECT COALESCE(\"PayrollOutcome\",'') || '|' || COALESCE(\"NewBaseSalary\"::text,'') || '|' || \"SalaryChange\"::text || '|' || " +
                  $"COALESCE(\"ChangeRequestId\"::text,'') FROM \"TransferFinancialImpacts\" WHERE \"TransferRequestId\"='{transfer:D}' AND \"Origin\" = 1), '');"),
        value => value.StartsWith(outcome + "|", StringComparison.Ordinal), MessageWindow);

    /// <summary>The version the change request made: its source, reference, kind, start, base, grade and unit.</summary>
    internal static Task<string> VersionOfAsync(string changeRequest) => Pay(
        "SELECT COALESCE((SELECT r.\"Source\"::text || '|' || COALESCE(r.\"SourceReference\",'') || '|' || r.\"ChangeKind\"::text || '|' || " +
        "to_char(p.\"EffectiveFrom\", 'YYYY-MM-DD') || '|' || p.\"BaseSalary\"::text || '|' || COALESCE(p.\"PayGradeId\"::text,'') || '|' || COALESCE(p.\"OrgUnitId\"::text,'') " +
        $"FROM \"PayProfileChangeRequests\" r JOIN \"EmployeePayProfiles\" p ON p.\"Id\" = r.\"AppliedProfileId\" WHERE r.\"Id\"='{changeRequest}'), '');");

    /// <summary>A message reached Payroll's consumers (the consumer outbox's inbox row), read after it.</summary>
    internal static Task<string> ConsumedAsync(Guid messageId, int endpoints = 1) => UntilAsync(
        () => Pay($"SELECT count(*)::text FROM \"InboxState\" WHERE \"MessageId\"='{messageId:D}' AND \"Delivered\" IS NOT NULL;"),
        value => int.TryParse(value, out var n) && n >= endpoints, MessageWindow);

    /// <summary>The party command the saga sends Payroll (a resume resends it under a new message id; a compensation sets Compensate).</summary>
    internal static async Task<Guid> PartyCommandAsync(Guid transfer, bool compensate)
    {
        var row = (await Mov(
            "SELECT \"EmployeeId\"::text || '|' || \"FromOrgUnitId\"::text || '|' || \"ToOrgUnitId\"::text || '|' || to_char(\"EffectiveDate\", 'YYYY-MM-DD') || '|' || " +
            "COALESCE(\"TargetPayGradeCode\",'') || '|' || COALESCE(\"PayEstimateNewGradeCode\",'') || '|' || COALESCE(\"PayEstimateNewBase\"::text,'') || '|' || " +
            $"COALESCE(to_char(\"PayEstimateStartsFrom\", 'YYYY-MM-DD'),'') FROM \"TransferRequests\" WHERE \"Id\"='{transfer:D}';")).Split('|');
        DateOnly? Date(string v) => v.Length == 0 ? null : DateOnly.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return await AcceptanceMessagingHelper.PublishMovementMessageAsync<IExecuteTransferParty>(new
        {
            TransferRequestId = transfer,
            EmployeeId = Guid.Parse(row[0]),
            FromOrgUnitId = Guid.Parse(row[1]),
            ToOrgUnitId = Guid.Parse(row[2]),
            Party = ProcessParties.Payroll,
            ExecutedAt = DateTime.UtcNow,
            SalaryChange = (decimal?)null,
            AllowanceChange = (decimal?)null,
            CorrelationId = transfer.ToString("D"),
            TenantId = (Guid?)AgencyA,
            Compensate = compensate,
            EffectiveDate = Date(row[3]),
            TargetPayGradeCode = row[4].Length == 0 ? null : row[4],
            ApprovedPayGradeCode = row[5].Length == 0 ? null : row[5],
            ApprovedBaseSalary = row[6].Length == 0 ? (decimal?)null : decimal.Parse(row[6], CultureInfo.InvariantCulture),
            ApprovedPayStartsFrom = Date(row[7]),
        }, AgencyA);
    }

    /// <summary>Payroll's counter of final events whose request has no effect row.</summary>
    internal static Task<double> MissingEffectsAsync() => Sep62Stack.CounterAsync("payroll-web", "movement_pay_effect_missing_total");
}
