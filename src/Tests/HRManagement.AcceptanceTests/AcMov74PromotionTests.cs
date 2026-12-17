using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-74 (AC-MOV-74a..f): a real promotion — the grade from Payroll, eligibility from the employee's service regime in the legal pack, the
/// position held at the approval, one effect in Payroll and in HR.Core through the promotion's saga — on the production-like stack (the
/// applications on their <c>*_app</c> roles under enforced row security), through the gateway and the screens:
/// <list type="bullet">
/// <item>a: an eligible promotion — the creation page shows the current grade from Payroll, the approver's panel the checks with their
/// source and Payroll's estimate; the approval holds a position; the execution makes one pay-profile version (source «ترفيع», the target grade,
/// D-74-4's base, from the date's rule), HR.Core's record keeps the grade and its date with no new note, the held position is occupied and
/// the old one vacant; no adjustment;</item>
/// <item>b: dated in a month settled for the employee (the registry's <c>seed-settled</c>) — the version from the first open month, the rest
/// pending; the final event and the party's command delivered again change nothing, and the missing-effect counter does not grow;</item>
/// <item>c: 12 months in the grade under law50 → the approval refuses with the rule, the months found and required and its source; no free
/// position of the target grade → refused; both together → both reasons;</item>
/// <item>d: a pending promotion rejected with a reason; an approved one cancelled with a reason releases its hold (a second request holds the
/// position); an empty reason is refused by the server for both;</item>
/// <item>e: the employee's grade changed after the request (another promotion of his, executed) → the approval refuses; changed between the
/// approval and the execution → the execution refuses, nothing applied;</item>
/// <item>f: an approved delegation cancelled with a reason → «ملغى»; an active one cancelled → HR.Core's record is closed;</item>
/// <item>g: a request for the employee's own grade is refused at the creation; two approvals for the last free position → one held, one
/// returned to «قيد الانتظار».</item>
/// </list>
/// <b>Its own data, through the product.</b> Every scenario promotes employees it hires itself (the hire saga, a contract from the start the
/// scenario gives, so the pay profile's version is a decision's) into funded positions it makes itself (HR.Core's form by central-a, the
/// establishment change approved by central-a2 and a-management-approver) in the target grade, fresh for every run. The class creates no
/// payroll run; b's month comes from the months' registry. No SQL write: every value is read; b's redeliveries are the saga's own messages.
/// </summary>
[Trait("Plan", "74")]
[Trait("Wave", "2")]
[RequiredAcceptance]
public partial class AcMov74PromotionTests : IAsyncLifetime
{
    /// <summary>Each scenario's own positions that are still free when it ends are retired (see <see cref="RetireMadeAsync"/>).</summary>
    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => RetireMadeAsync(Ac);

    internal const string Ac = "AC-MOV-74";
    internal const string Movements = "a-movements";
    internal const string Approver = "a-management-approver";
    internal const string Central = "central-a";
    internal const string Processor = "payroll-processor";
    internal static readonly Guid AgencyA = AcceptanceSeedIds.AgencyAId;
    internal static readonly string TenantA = AgencyA.ToString("D");
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(3);

    // The texts the product shows (PromotionGradeRules, PromotionEligibilityRules, PromotionPositionHoldService, MovementWorkflowRules).
    internal const string SameGrade = "الترفيع ينقل إلى درجة أعلى؛ زيادة ضمن الدرجة نفسها تُطلب بطلب تغيير راتب يدوي يعتمده شخص ثانٍ";
    internal const string GradeChanged = "تغيّرت درجة الموظف منذ تقديم الطلب";
    internal const string NoVacancy = "لا منصب ممولاً شاغراً في الدرجة المستهدفة ضمن وحدة الموظف أو ما فوقها";
    internal const string NoVacancyLeft = "لم يعد في الدرجة المستهدفة منصب شاغر";
    internal const string TenureSource = "promotion_rules.min_tenure_months";
    internal const string RejectionRequired = "سبب الرفض مطلوب";
    internal const string CancellationRequired = "سبب الإلغاء مطلوب";

    // The stored values (enums as ints in HR.Movements and Payroll, text in HR.Core).
    internal const int Pending = 0;
    internal const int ApprovedState = 1;
    internal const int Executed = 2;
    internal const int Rejected = 4;
    internal const int HoldRequested = 1;
    internal const int HoldHeld = 2;
    internal const int HoldRefused = 3;
    internal const int HoldReleased = 4;
    internal const int SourcePromotion = 3;
    internal const int KindPromotion = 2;

    /// <summary>The product compares the execution with the UTC date (MovementWorkflowRules.IsEffectiveDateReached).</summary>
    internal static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    internal static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    internal static Task<string> Core(string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync("hr_core_db", sql);

    internal static Task<string> Mov(string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync("hr_movements_db", sql);

    internal static Task<string> Pay(string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync("payroll_db", sql);

    internal static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    internal static async Task<string> UntilAsync(Func<Task<string>> read, Func<string, bool> done, TimeSpan? window = null)
    {
        var started = DateTime.UtcNow;
        while (true)
        {
            var value = await read();
            if (done(value) || DateTime.UtcNow - started > (window ?? Window))
                return value;
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    // ---------------------------------------------------------------- the employee, his grade and the target

    /// <summary>An employee of agency A made by the hire path; his contract (and his pay profile's first version) starts on <paramref name="start"/>.</summary>
    internal static Task<LeaverCopy> HireAsync(EvidenceRecorder recorder, string tag, DateOnly start) =>
        AcceptanceLeaverFixture.HiredAsync($"74{tag}", start, recorder);

    internal sealed record Target(string Code, decimal Value, decimal Min, decimal Max, Guid Catalog);

    /// <summary>
    /// The grades of agency A's scale in force today whose scale value is above the employee's grade's, whose result (D-74-4: the larger of
    /// his base and the grade's value) sits inside the grade's bounds, and that an active job of HR.Core's catalogue carries (a position is
    /// made from a job) — the lowest first.
    /// </summary>
    internal static async Task<IReadOnlyList<Target>> TargetsAsync(AcMov73FinancialEffectTests.Profile profile)
    {
        var grades = await AcMov73FinancialEffectTests.GradesAsync();
        var current = grades.FirstOrDefault(g => string.Equals(g.Code, profile.GradeCode, StringComparison.OrdinalIgnoreCase));
        if (current is null)
            return [];
        var jobs = (await Core("SELECT COALESCE(string_agg(t.\"GradeCode\" || '|' || t.\"Id\"::text, E'\\n'), '') FROM (SELECT DISTINCT ON (\"GradeCode\") " +
                               $"\"GradeCode\", \"Id\" FROM \"JobCatalogEntries\" WHERE \"TenantId\"='{TenantA}' AND \"IsActive\" ORDER BY \"GradeCode\", \"Id\") t;"))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('|'))
            .ToDictionary(p => p[0], p => Guid.Parse(p[1]), StringComparer.OrdinalIgnoreCase);
        return grades
            .Where(g => g.Base > current.Base && jobs.ContainsKey(g.Code))
            .Where(g => Math.Max(profile.Base, g.Base) >= g.Min && (g.Max == 0 || Math.Max(profile.Base, g.Base) <= g.Max))
            .OrderBy(g => g.Base)
            .Select(g => new Target(g.Code, g.Base, g.Min, g.Max, jobs[g.Code]))
            .ToList();
    }

    internal static async Task<Target> TargetAsync(EvidenceRecorder recorder, AcMov73FinancialEffectTests.Profile profile, int index = 0)
    {
        var targets = await TargetsAsync(profile);
        AcceptanceGate.RequireData(recorder, targets.Count > index, "لا توجد درجة أعلى من درجة الموظف لها وظيفة في الدليل",
            $"Agency A has no {index + 1} grade(s) above {profile.GradeCode} carried by an active job of the catalogue.");
        return targets[index];
    }

    /// <summary>The funded positions the employee occupies (by code), as HR.Core holds them.</summary>
    internal static Task<string> OccupiedAsync(Guid employee) =>
        Core($"SELECT COALESCE(string_agg(\"PositionCode\", ',' ORDER BY \"PositionCode\"), 'none') FROM \"FundedPositions\" WHERE \"OccupantEmployeeId\"='{employee:D}' AND \"Status\"='Occupied';");

    internal static Task<string> PositionStateAsync(Guid position) =>
        Core($"SELECT \"Status\" || '|' || COALESCE(\"OccupantEmployeeId\"::text, 'none') FROM \"FundedPositions\" WHERE \"Id\"='{position:D}';");

    /// <summary>HR.Core's open employment record: the recorded grade, its date and a digest of its notes (never their text).</summary>
    internal static Task<string> RecordAsync(Guid employee) =>
        Core("SELECT COALESCE(\"PayGradeCode\", 'none') || '|' || COALESCE(\"GradeEffectiveFrom\"::text, 'none') || '|' || COALESCE(md5(\"Notes\"), 'none') " +
             $"FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{employee:D}' AND \"EndDate\" IS NULL ORDER BY \"StartDate\" DESC LIMIT 1;");

    // ---------------------------------------------------------------- the position, through the product

    /// <summary>
    /// A funded position of <paramref name="target"/> in <paramref name="unit"/> for <paramref name="year"/>, made through the product: central-a's
    /// form (a draft establishment change from the job that carries the grade), submitted with law50 as its source, approved by central-a2 and
    /// a-management-approver, and applied. Fresh for every run.
    /// </summary>
    internal static async Task<(Guid Id, string Code)> PositionAsync(EvidenceRecorder recorder, string step, Guid unit, Target target, int year)
    {
        using (var central = await ScreenSession.OpenAsync(Central, recorder))
        {
            var page = await central.PostAsync($"{step}-form", $"ui/hr-core/FundedPositions/Create?budgetYear={year}", "ui/hr-core/FundedPositions/Create",
                new Dictionary<string, string>
                {
                    ["ScopeOrgUnitId"] = AcceptanceSeedIds.HqOrgUnitId.ToString("D"),
                    ["BudgetYear"] = year.ToString(CultureInfo.InvariantCulture),
                    ["OrgUnitId"] = unit.ToString("D"),
                    ["JobCatalogEntryId"] = target.Catalog.ToString("D"),
                    ["GradeCode"] = target.Code,
                    ["FTE"] = "1",
                });
            _ = page;
        }

        var change = await Core("SELECT COALESCE((SELECT \"Id\"::text FROM \"EstablishmentChangeRequests\" WHERE " +
                                $"\"TenantId\"='{TenantA}' AND \"Status\"='Draft' AND \"PayloadJson\" ILIKE '%{unit:D}%' AND \"PayloadJson\" ILIKE '%\"{target.Code}\"%' " +
                                "ORDER BY \"CreatedAt\" DESC LIMIT 1), '');");
        Assert.True(Guid.TryParse(change, out var changeId), $"{step}: central-a's form made no draft change for a {target.Code} position in {unit:D}.");
        using (var http = await AcceptanceHarness.CreateAuthorizedClientAsync(AcceptanceHarness.RequirePersona(Central), Guid.NewGuid().ToString("D")))
        {
            var url = $"api/hr-core/api/establishment/changes/{changeId:D}/submit";
            using var submit = await http.PostAsJsonAsync(url, new { legalSourceId = Syr001LegislationIds.Law50_2004, decisionReference = $"{Ac} {step}" });
            var body = await submit.Content.ReadAsStringAsync();
            recorder.CaptureHttp($"{step}-submit", "POST", $"/{url}", (int)submit.StatusCode, body.Length > 300 ? body[..300] : body);
            Assert.True(submit.IsSuccessStatusCode, $"{step}: the change was not submitted: {body}");
        }

        await EstablishmentChangeFlow.ApproveBothStepsAsync(changeId, Guid.NewGuid().ToString("D"), recorder);
        var row = await Core("SELECT COALESCE((SELECT \"Id\"::text || '|' || \"PositionCode\" FROM \"FundedPositions\" WHERE " +
                             $"\"TenantId\"='{TenantA}' AND \"OrgUnitId\"='{unit:D}' AND \"GradeCode\"='{target.Code}' AND \"BudgetYear\"={year} AND \"Status\"='Vacant' " +
                             "ORDER BY \"CreatedAt\" DESC LIMIT 1), '');");
        var parts = row.Split('|');
        Assert.True(parts.Length == 2 && Guid.TryParse(parts[0], out _), $"{step}: the applied change made no vacant {target.Code} position in {unit:D}.");
        Made[Guid.Parse(parts[0])] = (Path.GetFileName(recorder.Folder), recorder);
        return (Guid.Parse(parts[0]), parts[1]);
    }

    /// <summary>The positions <see cref="PositionAsync"/> made, with the AC (evidence folder) and the recorder of the scenario that made them.</summary>
    private static readonly ConcurrentDictionary<Guid, (string Ac, EvidenceRecorder Recorder)> Made = new();

    /// <summary>
    /// A position an AC made that is still free when its scenario ends (vacant, no occupant, no hold — an approval was refused, or the
    /// scenario stopped early) is frozen through the establishment's own flow: central-a's freeze from the position's page, submitted
    /// with law50 as its source, approved in two steps. So no grade keeps a free position an AC left behind, and a later run on the same
    /// stack still finds its targets (grades with no free position in the employee's chain). A held or occupied position is left alone.
    /// </summary>
    internal static async Task RetireMadeAsync(string ac)
    {
        foreach (var (id, made) in Made.Where(m => m.Value.Ac == ac).ToList())
        {
            Made.TryRemove(id, out _);
            var free = await Core($"SELECT count(*)::text FROM \"FundedPositions\" p WHERE p.\"Id\"='{id:D}' AND p.\"Status\"='Vacant' AND p.\"OccupantEmployeeId\" IS NULL " +
                                  "AND NOT EXISTS (SELECT 1 FROM \"PromotionPositionHolds\" h WHERE h.\"FundedPositionId\" = p.\"Id\" AND h.\"State\" = 'Held');");
            if (free != "1")
                continue;
            var step = $"retire-{id:N}"[..15];
            using (var central = await ScreenSession.OpenAsync(Central, made.Recorder))
            {
                await central.PostAsync($"{step}-freeze", $"ui/hr-core/FundedPositions/Details/{id:D}", $"ui/hr-core/FundedPositions/Freeze/{id:D}",
                    new Dictionary<string, string> { ["FreezeReason"] = $"{ac}: منصب أنشأه سيناريو القبول ولم يعد لازماً" });
            }

            var change = await Core("SELECT COALESCE((SELECT \"Id\"::text FROM \"EstablishmentChangeRequests\" WHERE " +
                                    $"\"TenantId\"='{TenantA}' AND \"Status\"='Draft' AND \"TargetEntityId\"='{id:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1), '');");
            Assert.True(Guid.TryParse(change, out var changeId), $"{step}: central-a's freeze made no draft change for position {id:D}.");
            using (var http = await AcceptanceHarness.CreateAuthorizedClientAsync(AcceptanceHarness.RequirePersona(Central), Guid.NewGuid().ToString("D")))
            {
                var url = $"api/hr-core/api/establishment/changes/{changeId:D}/submit";
                using var submit = await http.PostAsJsonAsync(url, new { legalSourceId = Syr001LegislationIds.Law50_2004, decisionReference = $"{ac} {step}" });
                Assert.True(submit.IsSuccessStatusCode, $"{step}: the freeze was not submitted: {await submit.Content.ReadAsStringAsync()}");
            }

            await EstablishmentChangeFlow.ApproveBothStepsAsync(changeId, Guid.NewGuid().ToString("D"), made.Recorder);
            Assert.Equal("Frozen", await Core($"SELECT \"Status\" FROM \"FundedPositions\" WHERE \"Id\"='{id:D}';"));
        }
    }

    // ---------------------------------------------------------------- the promotion, on the screens

    /// <summary>a-movements records a promotion of <paramref name="employee"/> to <paramref name="toGrade"/> (the form reads his grade from Payroll).</summary>
    internal static async Task<(Guid Id, ScreenPage Page)> RecordPromotionAsync(
        ScreenSession movements, string step, Guid employee, string toGrade, DateOnly effective)
    {
        var decision = $"AC74-{step}-{Guid.NewGuid():N}"[..28];
        var page = await movements.PostAsync(step, $"ui/hr-movements/PromotionRequests/Create?employeeId={employee:D}", "ui/hr-movements/PromotionRequests/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["ToGradeCode"] = toGrade,
                ["ToStep"] = "1",
                ["TransitionDecisionRef"] = decision,
                ["EffectiveDate"] = Iso(effective),
            });
        var id = await Mov($"SELECT COALESCE((SELECT \"Id\"::text FROM \"PromotionRequests\" WHERE \"TransitionDecisionRef\"='{decision}'), '');");
        return (Guid.TryParse(id, out var promotion) ? promotion : Guid.Empty, page);
    }

    internal static async Task<Guid> RecordedPromotionAsync(ScreenSession movements, string step, Guid employee, string toGrade, DateOnly effective)
    {
        var (id, page) = await RecordPromotionAsync(movements, step, employee, toGrade, effective);
        Assert.True(id != Guid.Empty, $"{step}: the promotion was not recorded: {(int)page.Status} {page.Alerts}");
        return id;
    }

    /// <summary>The request: status | hold state | held position's code | cancelled.</summary>
    internal static Task<string> StateAsync(Guid promotion) => Mov(
        "SELECT COALESCE((SELECT \"Status\"::text || '|' || \"HoldState\"::text || '|' || COALESCE(\"HeldPositionCode\", '') || '|' || \"IsCancelled\"::text " +
        $"FROM \"PromotionRequests\" WHERE \"Id\"='{promotion:D}'), '');");

    /// <summary>The approval, then HR.Core's answer about the hold (read after the messages that make it).</summary>
    internal static async Task<(ScreenPage Page, string State)> ApproveAsync(ScreenSession approver, string step, Guid promotion)
    {
        var page = await AcMov72ConflictGateTests.ApproveAsync(approver, step, "PromotionRequests", promotion);
        var state = await UntilAsync(() => StateAsync(promotion),
            v => v.Split('|') is [var status, var hold, ..] && (status != ApprovedState.ToString(CultureInfo.InvariantCulture)
                                                               || hold is "2" or "3" or "0"));
        return (page, state);
    }

    /// <summary>
    /// a-movements executes from the details page's token; the request is executed when Payroll has applied (read after it). An execution
    /// that was refused leaves no attempt (returned at once, «none»); a started one stages the saga's start through the outbox, so its row
    /// may not exist yet: the wait is for a final state of the saga, and after «Completed» for the request marked executed by its own
    /// consumer of the final event.
    /// </summary>
    internal static async Task<(ScreenPage Page, string State)> ExecuteAsync(ScreenSession movements, string step, Guid promotion)
    {
        var page = await movements.PostAsync(step, $"ui/hr-movements/PromotionRequests/Details/{promotion:D}", $"ui/hr-movements/PromotionRequests/Execute/{promotion:D}");
        var attempt = await Mov($"SELECT COALESCE((SELECT \"ExecutionId\"::text FROM \"PromotionRequests\" WHERE \"Id\"='{promotion:D}'), 'none');");
        if (attempt == "none")
            return (page, $"{await StateAsync(promotion)}#none");
        var saga = await UntilAsync(() => SagaAsync(promotion),
            v => v.Split('|')[0] is "Completed" or "AwaitingIntervention" or "Cancelled");
        var request = saga.StartsWith("Completed|", StringComparison.Ordinal)
            ? await UntilAsync(() => StateAsync(promotion), v => v.StartsWith($"{Executed}|", StringComparison.Ordinal))
            : await StateAsync(promotion);
        return (page, $"{request}#{saga}");
    }

    /// <summary>The request's running or last attempt: its saga's state and the reason it stopped, or «none».</summary>
    internal static Task<string> SagaAsync(Guid promotion) => Mov(
        "SELECT COALESCE((SELECT s.\"CurrentState\" || '|' || COALESCE(s.\"LastFaultReason\", '') FROM \"PromotionSagaStates\" s JOIN \"PromotionRequests\" p " +
        $"ON p.\"ExecutionId\" = s.\"CorrelationId\" WHERE p.\"Id\"='{promotion:D}'), 'none');");

    /// <summary>The reason posted with a rejection or a cancellation, read back from its page.</summary>
    internal static Task<ScreenPage> DecideAsync(ScreenSession session, string step, string controller, string action, Guid id, string reason) =>
        session.PostAsync(step, $"ui/hr-movements/{controller}/Details/{id:D}", $"ui/hr-movements/{controller}/{action}/{id:D}",
            new Dictionary<string, string> { ["reason"] = reason });
}
