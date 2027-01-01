using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-72 (AC-MOV-72a..f): a correct conflict gate for employee movements, on the production-like stack (the applications on their
/// <c>*_app</c> roles under enforced row security), through the gateway and the screens:
/// <list type="bullet">
/// <item>a: an employee is transferred twice, one transfer after the other (each approved and executed, each saga completed), then
/// seconded (approved, activated) — the old gate refused every movement after the first executed transfer (G-MOV-03);</item>
/// <item>b: a secondment ending on D and a transfer effective on D + 1 — approved; a transfer effective inside a secondment's period —
/// refused at its approval, the message naming the secondment and its reference;</item>
/// <item>c: a second transfer while the first is approved and not executed — refused at its approval, not only at an execution;</item>
/// <item>d: an employee whose service ended, and one with an open separation record (the leaver fixture) — refused with the reason;</item>
/// <item>e: a pending promotion and a secondment — both approved; a pending promotion and a transfer between two service regimes —
/// refused with the reason;</item>
/// <item>f: two approvals at once of conflicting transfers for one employee, by two approvers — one passes, the other gets the
/// conflict's message; the database holds one open transfer.</item>
/// </list>
/// <b>Isolation and dates.</b> Every scenario moves employees it hires itself (central-a, HR.Core's form, agency A's HQ), except d's
/// separated employee (a seeded one: no screen ends a service in one step; his transfer is refused and then cancelled, so nothing of
/// the class stays open on him). Every date is built from the system's today (UTC, as the product compares): no fixed calendar day.
/// The employee's form gives a hire his regime (PLAN-82): the transfer snapshots it, the promotion validates it. <b>Stated precondition
/// (SQL), scenario e alone:</b> an employee of the hire path, whose record may name none, is classified law50 as the seed classifies one
/// (<see cref="AcceptancePayrollRegime.ClassifyEmployeeRecordAsync"/>). Every other value is read, never written.
/// </summary>
[Trait("Plan", "72")]
[Trait("Wave", "2")]
[RequiredAcceptance]
public class AcMov72ConflictGateTests
{
    internal const string Ac = "AC-MOV-72";
    internal const string Central = "central-a";
    internal const string Movements = "a-movements";
    internal const string Approver = "a-management-approver";
    internal const string Approver2 = "a-management-approver-2";
    internal const string MovementsDb = "hr_movements_db";
    internal const string CoreDb = "hr_core_db";
    internal const string Marker = "AC-MOV-72";
    internal static readonly string TenantA = AcceptanceSeedIds.AgencyAId.ToString("D");
    private static readonly TimeSpan SagaWindow = TimeSpan.FromMinutes(3);

    // The texts the product shows (MovementConflictRules, EmployeeMovementEligibility): the assertions name them as the page does.
    internal const string TwoOpenTransfers = "للموظف نقل آخر معتمد لم يُنفّذ";
    internal const string TransferMeetsTemporary = "النقل المفتوح يقع ضمن فترة حركة مؤقتة للموظف أو قبل نهايتها";
    internal const string PromotionMeetsCrossRegime = "ترفيع قيد الاعتماد لا يجتمع مع نقل بين نظامي خدمة مختلفين";
    internal const string Separated = "الموظف منتهية خدمته";
    internal const string OpenSeparation = "للموظف قيد إنهاء خدمة مفتوح";
    internal const string Unreadable = "تعذّر التحقق من حالة الموظف";

    /// <summary>The product compares with the UTC date (MovementWorkflowRules.IsEffectiveDateReached).</summary>
    internal static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    internal static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static string Reference(Guid id) => id.ToString("N")[..8].ToUpperInvariant();

    internal static Task<string> Db(string database, string sql) => AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(database, sql);

    internal static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    /// <summary>An employee of agency A's HQ hired by HR.Core's form a month ago (the redirect names his id), his record classified law50.</summary>
    internal static async Task<Guid> HireAsync(Sep60Scenario s, string tag)
    {
        var suffix = string.Concat(Guid.NewGuid().ToString("N")[..8].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        using var central = await ScreenSession.OpenAsync(Central, s.Recorder);
        var created = await central.PostAsync($"hire-{tag}", "ui/hr-core/Employees/Create", "ui/hr-core/Employees/Create",
            new Dictionary<string, string>
            {
                ["NationalId"] = "96" + string.Concat(Enumerable.Range(0, 9).Select(_ => RandomNumberGenerator.GetInt32(0, 10).ToString(CultureInfo.InvariantCulture))),
                ["FirstName"] = "حركة",
                ["MiddleName"] = "اختبار",
                ["LastName"] = $"تعارض-{suffix}",
                ["BirthDate"] = "1988-05-20",
                ["Gender"] = "Male",
                ["MaritalStatus"] = "Single",
                ["PrimaryOrgUnitId"] = AcceptanceSeedIds.HqOrgUnitId.ToString("D"),
                ["HireDate"] = Iso(Today.AddDays(-30)),
                ["LegalRegimeId"] = "law50"
            });
        var id = Regex.Match(created.Location ?? "", @"/Employees/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"Employees/Create did not redirect to the new employee: {(int)created.Status} {created.Alerts}");
        var employee = Guid.Parse(id.Groups[1].Value);
        Assert.Equal("law50", await Db(CoreDb,
            $"SELECT COALESCE((SELECT \"LegalRegimeId\" FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{employee:D}' AND \"EndDate\" IS NULL LIMIT 1), '');"));
        return employee;
    }

    /// <summary>a-movements records a transfer; its id read back by its reason, which carries the run's marker.</summary>
    internal static async Task<Guid> TransferAsync(
        ScreenSession movements, string step, Guid employee, Guid from, Guid to, DateOnly effective, string? target = null, string? decision = null)
    {
        var reason = $"{Marker} {step} {Guid.NewGuid():N}"[..48];
        var fields = new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["FromOrgUnitId"] = from.ToString("D"),
            ["ToOrgUnitId"] = to.ToString("D"),
            ["RequestDate"] = Iso(Today),
            ["EffectiveDate"] = Iso(effective),
            ["Reason"] = reason
        };
        if (target is not null)
            fields["TargetLegalRegimeId"] = target;
        if (decision is not null)
            fields["TransitionDecisionRef"] = decision;
        var page = await movements.PostAsync(step, "ui/hr-movements/TransferRequests/Create", "ui/hr-movements/TransferRequests/Create", fields);
        var id = await Db(MovementsDb, $"SELECT COALESCE((SELECT \"Id\"::text FROM \"TransferRequests\" WHERE \"Reason\"='{reason}'), '');");
        Assert.True(Guid.TryParse(id, out var transfer), $"{step}: the transfer was not recorded: {(int)page.Status} {page.Alerts}");
        return transfer;
    }

    /// <summary>a-movements records a secondment (its terms carry the run's marker); its id read back by them.</summary>
    internal static async Task<Guid> SecondmentAsync(ScreenSession movements, string step, Guid employee, DateOnly start, DateOnly end)
    {
        var terms = $"{Marker} {step} {Guid.NewGuid():N}"[..48];
        var page = await movements.PostAsync(step, "ui/hr-movements/SecondmentRequests/Create", "ui/hr-movements/SecondmentRequests/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["HostOrg"] = "جهة مستضيفة لاختبار القبول",
                ["StartDate"] = Iso(start),
                ["EndDate"] = Iso(end),
                ["Terms"] = terms
            });
        var id = await Db(MovementsDb, $"SELECT COALESCE((SELECT \"Id\"::text FROM \"SecondmentRequests\" WHERE \"Terms\"='{terms}'), '');");
        Assert.True(Guid.TryParse(id, out var secondment), $"{step}: the secondment was not recorded: {(int)page.Status} {page.Alerts}");
        return secondment;
    }

    /// <summary>The approver's decision with the token the details page renders (the panel's digest is not posted: no «changed since the page» prefix).</summary>
    internal static Task<ScreenPage> ApproveAsync(ScreenSession approver, string step, string controller, Guid id) =>
        approver.PostAsync(step, $"ui/hr-movements/{controller}/Details/{id:D}", $"ui/hr-movements/{controller}/Approve/{id:D}");

    internal static Task<string> StatusAsync(string table, Guid id) =>
        Db(MovementsDb, $"SELECT COALESCE((SELECT \"Status\"::text || '|' || \"IsCancelled\"::text FROM \"{table}\" WHERE \"Id\"='{id:D}'), '');");

    internal static Task<string> OpenTransfersAsync(Guid employee) =>
        Db(MovementsDb, $"SELECT count(*)::text FROM \"TransferRequests\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\" = 1 AND NOT \"IsCancelled\";");

    internal static Task<string> ApprovalLinesAsync(Guid transfer) =>
        Db(MovementsDb, $"SELECT count(*)::text FROM \"TransferApprovals\" WHERE \"TransferRequestId\"='{transfer:D}';");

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

    /// <summary>The transfer's saga, read after the event that ends it (ITransferExecuted), within its window.</summary>
    private static Task<string> SagaEndAsync(Guid transfer) => UntilAsync(
        () => Db(MovementsDb, "SELECT COALESCE((SELECT \"CurrentState\" || '|' || COALESCE(\"LastFaultParty\",'') FROM \"TransferSagaStates\" " +
                              $"WHERE \"TransferRequestId\"='{transfer:D}' LIMIT 1), '');"),
        state => state.Split('|')[0] is "Completed" or "AwaitingIntervention" or "Cancelled", SagaWindow);

    /// <summary>PLAN-79: shared with AC-TBH-79b (a transfer executed, its saga ended).</summary>
    internal static async Task ExecuteTransferAsync(ScreenSession movements, string step, Guid transfer)
    {
        var page = await movements.PostAsync(step, $"ui/hr-movements/TransferRequests/Details/{transfer:D}", $"ui/hr-movements/TransferRequests/Execute/{transfer:D}");
        Assert.True(await StatusAsync("TransferRequests", transfer) == "4|false", $"{step}: the execution was refused: {page.Alerts}");
        var saga = await SagaEndAsync(transfer);
        Assert.True(saga.StartsWith("Completed", StringComparison.Ordinal), $"{step}: the transfer saga ended as {saga}");
    }

    [SkippableFact]
    public async Task AcMov72a_an_employee_is_transferred_twice_and_then_seconded()
    {
        var s = await StartAsync("72a", "Two transfers of one employee, one after the other, each approved and executed (each saga completed), then a secondment approved and activated", Central, Movements, Approver);
        s.Steps("""
            1. central-a hires an employee of agency A's HQ (HR.Core's form); his record classified law50 (stated precondition).
            2. a-movements records a transfer HQ -> BR1 effective today; a-management-approver approves it; a-movements executes it; its saga
               completes (ITransferExecuted).
            3. A second transfer BR1 -> BR2 effective today: approved and executed, its saga completed (the old gate refused it: an
               executed transfer counted as a concurrent movement forever).
            4. A secondment from today to today + 30: approved and activated (Active).
            5. hr_movements_db: both transfers Executed, the secondment Active, no open transfer of his left.
            """);
        var employee = await HireAsync(s, "72a");
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        s.Before(new { employee, today = Iso(Today) });

        var first = await TransferAsync(movements, "72a-transfer-1", employee, AcceptanceSeedIds.HqOrgUnitId, AcceptanceSeedIds.Br1OrgUnitId, Today);
        var firstApproval = await ApproveAsync(approver, "72a-approve-1", "TransferRequests", first);
        Assert.True(await StatusAsync("TransferRequests", first) == "1|false", $"72a: the first approval was refused: {firstApproval.Alerts}");
        await ExecuteTransferAsync(movements, "72a-execute-1", first);

        var second = await TransferAsync(movements, "72a-transfer-2", employee, AcceptanceSeedIds.Br1OrgUnitId, AcceptanceSeedIds.Br2OrgUnitId, Today);
        var secondApproval = await ApproveAsync(approver, "72a-approve-2", "TransferRequests", second);
        Assert.True(await StatusAsync("TransferRequests", second) == "1|false", $"72a: the second approval was refused: {secondApproval.Alerts}");
        await ExecuteTransferAsync(movements, "72a-execute-2", second);

        var secondment = await SecondmentAsync(movements, "72a-secondment", employee, Today, Today.AddDays(30));
        var secondmentApproval = await ApproveAsync(approver, "72a-approve-secondment", "SecondmentRequests", secondment);
        Assert.True(await StatusAsync("SecondmentRequests", secondment) == "1|false", $"72a: the secondment's approval was refused: {secondmentApproval.Alerts}");
        var activation = await movements.PostAsync("72a-activate", $"ui/hr-movements/SecondmentRequests/Details/{secondment:D}",
            $"ui/hr-movements/SecondmentRequests/Activate/{secondment:D}");

        var checks = new
        {
            employee,
            firstTransfer = await StatusAsync("TransferRequests", first),
            secondTransfer = await StatusAsync("TransferRequests", second),
            sagas = new { first = await SagaEndAsync(first), second = await SagaEndAsync(second) },
            secondment = await StatusAsync("SecondmentRequests", secondment),
            openTransfers = await OpenTransfersAsync(employee),
            unitInHrCore = await Db(CoreDb, $"SELECT COALESCE((SELECT \"PrimaryOrgUnitId\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}'), '');"),
            activationAlerts = activation.Alerts
        };
        s.Checks(checks);
        Assert.Equal(("4|false", "4|false", "2|false", "0"), (checks.firstTransfer, checks.secondTransfer, checks.secondment, checks.openTransfers));
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov72b_a_transfer_after_a_secondments_end_passes_and_one_inside_its_period_is_refused_naming_it()
    {
        var s = await StartAsync("72b", "A secondment ending on D and a transfer effective D + 1 are both approved; a transfer effective inside a secondment's period is refused at its approval, the message naming the secondment and its reference", Central, Movements, Approver);
        var d = Today.AddDays(20);
        s.Steps($"""
            1. Two hires of agency A's HQ (HR.Core's form), each record classified law50.
            2. First employee: a secondment from today to D = {Iso(d)} approved; a transfer effective D + 1 = {Iso(d.AddDays(1))} approved
               (the periods touch, they do not overlap).
            3. Second employee: a secondment from today to D approved; a transfer effective today + 10 = {Iso(Today.AddDays(10))} (inside it):
               its details page shows the conflict before the decision, and its approval is refused with «{TransferMeetsTemporary}» naming
               «طلب الانتداب» and the secondment's reference; it stays pending with no approval line.
            """);
        var free = await HireAsync(s, "72b-free");
        var blocked = await HireAsync(s, "72b-blocked");
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        s.Before(new { free, blocked, d = Iso(d) });

        var freeSecondment = await SecondmentAsync(movements, "72b-secondment-free", free, Today, d);
        await ApproveAsync(approver, "72b-approve-secondment-free", "SecondmentRequests", freeSecondment);
        var after = await TransferAsync(movements, "72b-transfer-after", free, AcceptanceSeedIds.HqOrgUnitId, AcceptanceSeedIds.Br1OrgUnitId, d.AddDays(1));
        var afterApproval = await ApproveAsync(approver, "72b-approve-after", "TransferRequests", after);

        var blockedSecondment = await SecondmentAsync(movements, "72b-secondment-blocked", blocked, Today, d);
        await ApproveAsync(approver, "72b-approve-secondment-blocked", "SecondmentRequests", blockedSecondment);
        var inside = await TransferAsync(movements, "72b-transfer-inside", blocked, AcceptanceSeedIds.HqOrgUnitId, AcceptanceSeedIds.Br1OrgUnitId, Today.AddDays(10));
        var panel = await approver.GetAsync("72b-details-inside", $"ui/hr-movements/TransferRequests/Details/{inside:D}");
        var refused = await ApproveAsync(approver, "72b-approve-inside", "TransferRequests", inside);

        var checks = new
        {
            free = new { secondment = await StatusAsync("SecondmentRequests", freeSecondment), transferAfter = await StatusAsync("TransferRequests", after), afterApproval.Alerts },
            blocked = new
            {
                secondment = await StatusAsync("SecondmentRequests", blockedSecondment),
                transferInside = await StatusAsync("TransferRequests", inside),
                approvalLines = await ApprovalLinesAsync(inside),
                panelShowsTheConflict = panel.Says("data-movement-conflict=\"in-scope\"") && panel.Says(Reference(blockedSecondment)),
                refusal = refused.Alerts,
                secondmentReference = Reference(blockedSecondment)
            }
        };
        s.Checks(checks);
        Assert.Equal(("1|false", "1|false"), (checks.free.secondment, checks.free.transferAfter));
        Assert.Equal(("1|false", "0|false", "0"), (checks.blocked.secondment, checks.blocked.transferInside, checks.blocked.approvalLines));
        Assert.True(checks.blocked.panelShowsTheConflict, "72b: the details page did not show the conflict before the decision.");
        Assert.Contains(TransferMeetsTemporary, refused.Alerts, StringComparison.Ordinal);
        Assert.Contains("طلب الانتداب", refused.Alerts, StringComparison.Ordinal);
        Assert.Contains(Reference(blockedSecondment), refused.Alerts, StringComparison.Ordinal);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov72c_a_second_transfer_while_the_first_is_open_is_refused_at_its_approval()
    {
        var s = await StartAsync("72c", "A first transfer approved and not executed; a second one for the same employee is refused at its approval", Central, Movements, Approver);
        s.Steps($"""
            1. A hire of agency A's HQ, his record classified law50.
            2. A transfer effective today + 5 approved (not executed).
            3. A second transfer effective today + 10: its approval is refused with «{TwoOpenTransfers}» naming the first's reference; it stays
               pending, no approval line; the database holds one open transfer of his.
            """);
        var employee = await HireAsync(s, "72c");
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        s.Before(new { employee });

        var first = await TransferAsync(movements, "72c-transfer-1", employee, AcceptanceSeedIds.HqOrgUnitId, AcceptanceSeedIds.Br1OrgUnitId, Today.AddDays(5));
        await ApproveAsync(approver, "72c-approve-1", "TransferRequests", first);
        var second = await TransferAsync(movements, "72c-transfer-2", employee, AcceptanceSeedIds.HqOrgUnitId, AcceptanceSeedIds.Br2OrgUnitId, Today.AddDays(10));
        var refused = await ApproveAsync(approver, "72c-approve-2", "TransferRequests", second);

        var checks = new
        {
            employee,
            first = await StatusAsync("TransferRequests", first),
            second = await StatusAsync("TransferRequests", second),
            secondApprovalLines = await ApprovalLinesAsync(second),
            openTransfers = await OpenTransfersAsync(employee),
            refusal = refused.Alerts,
            firstReference = Reference(first)
        };
        s.Checks(checks);
        Assert.Equal(("1|false", "0|false", "0", "1"), (checks.first, checks.second, checks.secondApprovalLines, checks.openTransfers));
        Assert.Contains(TwoOpenTransfers, refused.Alerts, StringComparison.Ordinal);
        Assert.Contains(Reference(first), refused.Alerts, StringComparison.Ordinal);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov72d_an_employee_whose_service_ended_or_with_an_open_separation_is_not_moved()
    {
        var s = await Sep60Scenario.StartForAsync(Ac, [AcceptanceLeaverFixture.TemplatePersona], "72d",
            "A seeded employee whose service ended, and a leaver copy with an open separation record: each transfer is refused at its approval with the reason",
            Central, Movements, Approver, SeparationJourney.Maker, SeparationJourney.Checker);
        s.Steps($"""
            1. A seeded employee of agency A whose service ended (HR.Core: Terminated), read: a-movements records a transfer for him;
               a-management-approver's approval is refused with «{Separated}»; the request stays pending; a-movements cancels it.
            2. A copy of the leaver template (the leaver fixture) and a resignation recorded for him by a-contracts-maker (Draft: an open
               separation record in HR.Contracts); a transfer for him is refused at its approval with «{OpenSeparation}»; a-movements
               cancels it, and the record is cancelled by a-contracts-checker (the fixture's clean-up).
            """);
        var terminated = await Db(CoreDb,
            $"SELECT COALESCE((SELECT \"Id\"::text FROM \"Employees\" WHERE \"TenantId\"='{TenantA}' AND \"CurrentStatus\" = 2 ORDER BY \"NationalId\", \"Id\" LIMIT 1), '');");
        AcceptanceGate.RequireData(s.Recorder, Guid.TryParse(terminated, out var ended), "لا يوجد في بذرة القبول موظف منتهية خدمته", "The acceptance seed holds no Terminated employee in agency A.");
        // PLAN-85 (P-10): a transfer starts from the employee's own unit.
        var unit = Guid.Parse(await Db(CoreDb, $"SELECT \"PrimaryOrgUnitId\"::text FROM \"Employees\" WHERE \"Id\"='{ended:D}';"));
        var target = unit == AcceptanceSeedIds.Br1OrgUnitId ? AcceptanceSeedIds.Br2OrgUnitId : AcceptanceSeedIds.Br1OrgUnitId;
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var records = new List<Guid>();
        Guid? leaverTransfer = null;
        Guid endedTransfer = Guid.Empty;
        try
        {
            endedTransfer = await TransferAsync(movements, "72d-transfer-ended", ended, unit, target, Today.AddDays(5));
            var endedRefusal = await ApproveAsync(approver, "72d-approve-ended", "TransferRequests", endedTransfer);

            var copy = await AcceptanceLeaverFixture.CreateAsync(AcceptanceLeaverFixture.TemplatePersona, s.Recorder, Marker);
            using var maker = await ScreenSession.OpenAsync(SeparationJourney.Maker, s.Recorder);
            var record = await SeparationJourney.CreateAsync(maker, copy, "Resignation", SeparationJourney.TodayInDamascus().AddDays(SeparationJourney.ResignationNoticeDays), "72d-resignation", records);
            leaverTransfer = await TransferAsync(movements, "72d-transfer-leaving", copy.EmployeeId, copy.OrgUnitId, AcceptanceSeedIds.Br1OrgUnitId, Today.AddDays(5));
            var openRefusal = await ApproveAsync(approver, "72d-approve-leaving", "TransferRequests", leaverTransfer.Value);

            var checks = new
            {
                ended = new
                {
                    employee = ended,
                    status = await Db(CoreDb, $"SELECT \"CurrentStatus\"::text FROM \"Employees\" WHERE \"Id\"='{ended:D}';"),
                    transfer = await StatusAsync("TransferRequests", endedTransfer),
                    approvalLines = await ApprovalLinesAsync(endedTransfer),
                    refusal = endedRefusal.Alerts
                },
                leaving = new
                {
                    employee = copy.EmployeeId,
                    separationRecord = await Db(SeparationJourney.Contracts, $"SELECT \"Status\" FROM \"SeparationRecords\" WHERE \"Id\"='{record:D}';"),
                    transfer = await StatusAsync("TransferRequests", leaverTransfer.Value),
                    approvalLines = await ApprovalLinesAsync(leaverTransfer.Value),
                    refusal = openRefusal.Alerts
                }
            };
            s.Checks(checks);
            Assert.Equal(("2", "0|false", "0"), (checks.ended.status, checks.ended.transfer, checks.ended.approvalLines));
            Assert.Contains(Separated, endedRefusal.Alerts, StringComparison.Ordinal);
            Assert.Equal(("Draft", "0|false", "0"), (checks.leaving.separationRecord, checks.leaving.transfer, checks.leaving.approvalLines));
            Assert.Contains(OpenSeparation, openRefusal.Alerts, StringComparison.Ordinal);
        }
        finally
        {
            foreach (var transfer in new[] { (Guid?)endedTransfer, leaverTransfer }.OfType<Guid>().Where(t => t != Guid.Empty))
                await movements.PostAsync("72d-cancel", $"ui/hr-movements/TransferRequests/Details/{transfer:D}", $"ui/hr-movements/TransferRequests/Cancel/{transfer:D}",
                    new Dictionary<string, string> { ["reason"] = "AC-MOV-72 clean-up" });
            var leftovers = await SeparationJourney.CancelLeftoversAsync(s.Recorder, records);
            Assert.Empty(leftovers);
        }

        Assert.Equal("true", (await StatusAsync("TransferRequests", endedTransfer)).Split('|')[1]);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov72e_a_pending_promotion_meets_a_transfer_between_two_regimes_and_never_a_secondment()
    {
        var s = await StartAsync("72e", "A promotion and a secondment are both approved; an open promotion and a transfer between two service regimes: the transfer is refused with the reason", Central, Movements, Approver);
        s.Steps($"""
            1. An employee of agency A made by the hire path 25 months ago (PLAN-74: eligible — the time in the grade measured to the
               decision's date), his record classified law50; central-a adds a vacant funded position of the lowest grade above his
               in Payroll's scale, in his unit, through the establishment's two-step approval.
            2. a-movements records a promotion to that grade, effective today (the grade read from Payroll, nothing typed): pending,
               an open movement (D-72-1).
            3. A secondment from today + 1 to today + 30: approved (a pending promotion does not stop a temporary movement); then the
               promotion's approval meets the approved secondment and passes (D-72-2 names no rule between them): approved, its
               position held.
            4. A transfer law50 -> law53 with its decision reference, effective today + 40 (after the secondment): its approval is refused
               with «{PromotionMeetsCrossRegime}» naming the promotion (approved, not executed: still open); it stays pending.
            5. The promotion stays approved with its position held at the end; a position left free by an early stop is frozen.
            """);
        // PLAN-74 (review M2): an employee the promotion's own rules admit, so its approval reaches the conflict table as before.
        var (copy, _, targets) = await AcMov74PromotionTests.EligibleEmployeeAsync(s.Recorder, "72e", Today);
        var employee = copy.EmployeeId;
        // Stated precondition (SQL), as this class's own hire: the record classified law50 (the cross-regime transfer's source).
        await AcceptancePayrollRegime.ClassifyEmployeeRecordAsync(TenantA, employee, "law50");
        var position = await AcMov74PromotionTests.PositionAsync(s.Recorder, "72e-position", copy.OrgUnitId, targets[0], Today.Year);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        s.Before(new { employee, target = targets[0].Code, position = position.Code });

        var promotion = await AcMov74PromotionTests.RecordedPromotionAsync(movements, "72e-promotion", employee, targets[0].Code, Today);
        try
        {
            var secondment = await SecondmentAsync(movements, "72e-secondment", employee, Today.AddDays(1), Today.AddDays(30));
            var secondmentApproval = await ApproveAsync(approver, "72e-approve-secondment", "SecondmentRequests", secondment);
            // Both approved: the promotion's approval meets the approved secondment and passes (D-72-2 names no rule between them).
            var (promotionApproval, held) = await AcMov74PromotionTests.ApproveAsync(approver, "72e-approve-promotion", promotion);
            var to = copy.OrgUnitId == AcceptanceSeedIds.Br1OrgUnitId ? AcceptanceSeedIds.Br2OrgUnitId : AcceptanceSeedIds.Br1OrgUnitId;
            var cross = await TransferAsync(movements, "72e-transfer-cross", employee, copy.OrgUnitId, to,
                Today.AddDays(40), target: "law53", decision: $"MOV72E-T-{Guid.NewGuid():N}"[..20]);
            var refused = await ApproveAsync(approver, "72e-approve-cross", "TransferRequests", cross);

            var checks = new
            {
                employee,
                promotion = await StatusAsync("PromotionRequests", promotion),
                held,
                secondment = await StatusAsync("SecondmentRequests", secondment),
                secondmentAlerts = secondmentApproval.Alerts,
                promotionAlerts = promotionApproval.Alerts,
                crossTransfer = await StatusAsync("TransferRequests", cross),
                crossRegimes = await Db(MovementsDb, $"SELECT COALESCE(\"SourceLegalRegimeId\",'') || '->' || COALESCE(\"TargetLegalRegimeId\",'') FROM \"TransferRequests\" WHERE \"Id\"='{cross:D}';"),
                refusal = refused.Alerts,
                promotionReference = Reference(promotion)
            };
            s.Checks(checks);
            Assert.Equal(("1|false", "1|false", "0|false", "law50->law53"), (checks.promotion, checks.secondment, checks.crossTransfer, checks.crossRegimes));
            Assert.Equal($"{AcMov74PromotionTests.ApprovedState}|{AcMov74PromotionTests.HoldHeld}|{position.Code}|false", held);
            Assert.DoesNotContain(Reference(secondment), promotionApproval.Alerts, StringComparison.Ordinal);
            Assert.Contains(PromotionMeetsCrossRegime, refused.Alerts, StringComparison.Ordinal);
            Assert.Contains(Reference(promotion), refused.Alerts, StringComparison.Ordinal);
        }
        finally
        {
            // The promotion stays approved with its position held (a held position is not free, so no class's targets change); a position
            // left free by an early stop is frozen through the establishment's flow.
            await AcMov74PromotionTests.RetireMadeAsync("AC-MOV-72");
        }

        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov72f_two_approvals_at_once_of_conflicting_transfers_one_passes()
    {
        var s = await StartAsync("72f", "Two approvals at once of two conflicting transfers of one employee by two approvers: one passes, the other gets the conflict's message; one open transfer", Central, Movements, Approver, Approver2);
        s.Steps($"""
            1. A hire of agency A's HQ, his record classified law50; a-movements records two transfers for him (effective today + 5 and
               today + 10), both pending.
            2. a-management-approver approves the first and a-management-approver-2 the second, at the same moment (two sessions, the posts
               started together).
            3. Exactly one is approved; the other stays pending with «{TwoOpenTransfers}» naming the approved one; hr_movements_db holds one
               open transfer of his (the lock per employee and the one-open-transfer index).
            """);
        var employee = await HireAsync(s, "72f");
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var first = await ScreenSession.OpenAsync(Approver, s.Recorder);
        using var second = await ScreenSession.OpenAsync(Approver2, s.Recorder);
        var a = await TransferAsync(movements, "72f-transfer-1", employee, AcceptanceSeedIds.HqOrgUnitId, AcceptanceSeedIds.Br1OrgUnitId, Today.AddDays(5));
        var b = await TransferAsync(movements, "72f-transfer-2", employee, AcceptanceSeedIds.HqOrgUnitId, AcceptanceSeedIds.Br2OrgUnitId, Today.AddDays(10));
        s.Before(new { employee, a, b });

        var started = DateTime.UtcNow;
        var pages = await Task.WhenAll(
            ApproveAsync(first, "72f-approve-1", "TransferRequests", a),
            ApproveAsync(second, "72f-approve-2", "TransferRequests", b));
        var took = DateTime.UtcNow - started;

        var statuses = new[] { await StatusAsync("TransferRequests", a), await StatusAsync("TransferRequests", b) };
        var approved = Array.IndexOf(statuses, "1|false");
        var checks = new
        {
            employee,
            statuses,
            openTransfers = await OpenTransfersAsync(employee),
            approvalLines = new[] { await ApprovalLinesAsync(a), await ApprovalLinesAsync(b) },
            alerts = pages.Select(p => p.Alerts).ToArray(),
            bothPostedWithinSeconds = Math.Round(took.TotalSeconds, 1)
        };
        s.Checks(checks);
        Assert.Equal("1", checks.openTransfers);
        Assert.Single(statuses, x => x == "1|false");
        Assert.Single(statuses, x => x == "0|false");
        var refusedPage = pages[1 - approved];
        Assert.Contains(TwoOpenTransfers, refusedPage.Alerts, StringComparison.Ordinal);
        Assert.Contains(Reference(approved == 0 ? a : b), refusedPage.Alerts, StringComparison.Ordinal);
        Assert.Equal("0", checks.approvalLines[1 - approved]);
        s.Recorder.WriteResult("Pass");
    }
}
