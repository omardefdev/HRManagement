using System.Globalization;
using System.Net;
using System.Text.Json;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using P73 = HRManagement.AcceptanceTests.AcMov73FinancialEffectTests;

namespace HRManagement.AcceptanceTests;

[Trait("Plan", "74")]
[Trait("Wave", "2")]
public partial class AcMov74PromotionTests
{
    /// <summary>
    /// The free positions of <paramref name="grade"/> for <paramref name="year"/> in <paramref name="unit"/> and its ancestors, by the one definition
    /// of «free» (vacant, no occupant, no blocking requisition, no promotion's hold) — read.
    /// </summary>
    internal static async Task<int> FreeInChainAsync(Guid unit, string grade, int year) => int.Parse(await Core(
        $"WITH RECURSIVE chain AS (SELECT \"Id\", \"ParentId\" FROM \"OrgUnits\" WHERE \"Id\"='{unit:D}' UNION ALL " +
        "SELECT o.\"Id\", o.\"ParentId\" FROM \"OrgUnits\" o JOIN chain c ON o.\"Id\" = c.\"ParentId\") " +
        $"SELECT count(*)::text FROM \"FundedPositions\" p WHERE p.\"OrgUnitId\" IN (SELECT \"Id\" FROM chain) AND p.\"GradeCode\"='{grade}' AND p.\"BudgetYear\"={year} " +
        "AND p.\"Status\"='Vacant' AND p.\"OccupantEmployeeId\" IS NULL " +
        "AND NOT EXISTS (SELECT 1 FROM \"RecruitmentRequisitions\" r WHERE r.\"FundedPositionId\" = p.\"Id\" AND r.\"Status\" IN ('Draft','PendingApproval','Approved','Published')) " +
        "AND NOT EXISTS (SELECT 1 FROM \"PromotionPositionHolds\" h WHERE h.\"FundedPositionId\" = p.\"Id\" AND h.\"State\" = 'Held');"), CultureInfo.InvariantCulture);

    /// <summary>
    /// The employee's higher grades that no free position of his chain holds yet: a position the scenario makes is then the only one a hold can
    /// take (no seed position is ever held), and a scenario that makes none meets «no vacancy».
    /// </summary>
    internal static async Task<IReadOnlyList<Target>> UnheldTargetsAsync(AcMov73FinancialEffectTests.Profile profile, Guid unit, int year)
    {
        var free = new List<Target>();
        foreach (var target in await TargetsAsync(profile))
        {
            if (await FreeInChainAsync(unit, target.Code, year) == 0)
                free.Add(target);
        }

        return free;
    }

    /// <summary>An employee hired 25 months before <paramref name="effective"/> and <paramref name="count"/> higher grades nobody's position of his chain holds.</summary>
    internal static async Task<(LeaverCopy Copy, P73.Profile Profile, IReadOnlyList<Target> Targets)> EligibleEmployeeAsync(
        EvidenceRecorder recorder, string tag, DateOnly effective, int count = 1, int monthsBack = 25)
    {
        var copy = await HireAsync(recorder, tag, new DateOnly(effective.Year, effective.Month, 1).AddMonths(-monthsBack));
        var profile = await P73.ActiveProfileAsync(copy.EmployeeId);
        var targets = await UnheldTargetsAsync(profile, copy.OrgUnitId, effective.Year);
        AcceptanceGate.RequireData(recorder, targets.Count >= count, "لا توجد درجات أعلى كافية بلا منصب شاغر في وحدة الموظف",
            $"74{tag}: {targets.Count} higher grade(s) of {profile.GradeCode} have no free position in the employee's chain; {count} needed.");
        return (copy, profile, targets.Take(count).ToList());
    }

    [SkippableFact]
    public async Task AcMov74a_an_eligible_promotion_changes_the_grade_and_the_base_once_and_moves_the_employee_to_the_held_position()
    {
        var s = await StartAsync("74a", "An eligible promotion: the grade from Payroll, the checks and the estimate before the approval, the position held, one version and HR.Core's record after the execution",
            Movements, Approver, Central);
        s.Steps("""
            1. The hire path makes an employee of agency A whose contract (and pay profile's first version, a decision's) started 25 months ago.
            2. central-a makes a funded position of a higher grade in his unit (the establishment change approved by central-a2 and
               a-management-approver).
            3. a-movements opens the creation page: it shows his grade read from Payroll; records the promotion to that grade, effective today.
            4. a-management-approver opens it: the panel shows every check (the time in the grade, the vacancy, the evaluation) with its
               source in the legal pack and Payroll's estimate — then approves; HR.Core holds the position (read after the message).
            5. a-movements executes; the saga completes when Payroll has applied.
            6. payroll_db: one change request with the source «ترفيع» (3) and the reference PromotionRequest:{id}; its version from the
               date's rule, the target grade, the base the larger of his base and the grade's value; no PayrollAdjustment of his.
            7. hr_core_db: the open record carries the grade and the decision's date and the same notes; the held position is occupied by
               him and the one he held is vacant; the hold is an occupancy.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var (copy, before, targets) = await EligibleEmployeeAsync(s.Recorder, "a", Today);
        var target = targets[0];
        var position = await PositionAsync(s.Recorder, "74a-position", copy.OrgUnitId, target, Today.Year);
        var heldBefore = await OccupiedAsync(copy.EmployeeId);
        var recordBefore = (await RecordAsync(copy.EmployeeId)).Split('|');
        var countsBefore = await P73.CountsAsync(copy.EmployeeId, "PromotionRequest:");
        s.Before(new { employee = copy.EmployeeId, before = new { before.GradeCode, before.Base, from = Iso(before.From) }, target = target.Code, position, heldBefore, countsBefore });

        var form = await movements.GetAsync("74a-form", $"ui/hr-movements/PromotionRequests/Create?employeeId={copy.EmployeeId:D}");
        var promotion = await RecordedPromotionAsync(movements, "74a-record", copy.EmployeeId, target.Code, Today);
        var panel = await approver.GetAsync("74a-panel", $"ui/hr-movements/PromotionRequests/Details/{promotion:D}");
        var (approval, held) = await ApproveAsync(approver, "74a-approve", promotion);
        var (execution, executed) = await ExecuteAsync(movements, "74a-execute", promotion);
        var effect = (await P73.EffectAsync(promotion)).Split('|');
        var version = effect.Length > 1 ? (await P73.VersionOfAsync(effect[1])).Split('|') : [];
        var expectedStart = await P73.ExpectedStartAsync(Today, copy.EmployeeId);
        var expectedBase = Math.Max(before.Base, target.Value);
        var after = await P73.ActiveProfileAsync(copy.EmployeeId);
        var countsAfter = await P73.CountsAsync(copy.EmployeeId, "PromotionRequest:");
        var record = await UntilAsync(() => RecordAsync(copy.EmployeeId), v => v.StartsWith(target.Code + "|", StringComparison.Ordinal));
        var occupied = await UntilAsync(() => OccupiedAsync(copy.EmployeeId), v => v == position.Code);
        var hold = await Core($"SELECT COALESCE((SELECT \"State\" FROM \"PromotionPositionHolds\" WHERE \"PromotionRequestId\"='{promotion:D}'), 'none');");

        var checks = new
        {
            employee = copy.EmployeeId,
            form = new { currentGrade = form.Says($"data-promotion-current-grade=\"{before.GradeCode}\""), offersTarget = form.Says($"value=\"{target.Code}\"") },
            panel = new
            {
                checks = panel.Says("data-promotion-checks"),
                tenureSource = panel.Says(TenureSource),
                failed = panel.Says("data-promotion-check=\"failed\""),
                estimate = panel.Says("data-movement-pay-estimate=\"rise\"") || panel.Says("data-movement-pay-estimate=\"no-base-change\""),
            },
            approval = approval.Alerts,
            held,
            execution = execution.Alerts,
            executed,
            effect = string.Join('|', effect),
            version = string.Join('|', version),
            expected = new { start = Iso(expectedStart), baseSalary = Money(expectedBase) },
            after = new { after.GradeCode, after.Base },
            countsBefore,
            countsAfter,
            record,
            occupied,
            previous = heldBefore == "none" ? "none" : await Core($"SELECT \"Status\" || '|' || COALESCE(\"OccupantEmployeeId\"::text, 'none') FROM \"FundedPositions\" WHERE \"PositionCode\"='{heldBefore}' ORDER BY \"BudgetYear\" DESC LIMIT 1;"),
            hold,
        };
        s.Checks(checks);
        Assert.True(checks.form.currentGrade && checks.form.offersTarget, "74a: the creation page does not show Payroll's grade and the target.");
        Assert.True(checks.panel.checks && checks.panel.tenureSource && !checks.panel.failed && checks.panel.estimate, "74a: the approver's panel lacks the checks, their source or the estimate.");
        Assert.Equal($"{ApprovedState}|{HoldHeld}|{position.Code}|false", held);
        Assert.StartsWith($"{Executed}|5|{position.Code}|false#Completed", executed, StringComparison.Ordinal);
        Assert.Equal(("1", Iso(expectedStart), KindPromotion.ToString(CultureInfo.InvariantCulture)), (effect[0], effect[2], effect[^1]));
        Assert.Equal((SourcePromotion.ToString(CultureInfo.InvariantCulture), $"PromotionRequest:{promotion:D}", Iso(expectedStart), Money(expectedBase)),
            (version[0], version[1], version[3], version[4]));
        Assert.Equal((target.Code, expectedBase), (after.GradeCode, after.Base));
        Assert.Equal((countsBefore.Versions + 1, 1L, countsBefore.Adjustments), (countsAfter.Versions, countsAfter.Requests, countsAfter.Adjustments));
        Assert.Equal($"{target.Code}|{Iso(Today)}|{recordBefore[2]}", record);
        Assert.Equal(position.Code, occupied);
        Assert.True(heldBefore == "none" || checks.previous == "Vacant|none", $"74a: the position he held ({heldBefore}) is not vacant: {checks.previous}");
        Assert.Equal("Occupied", hold);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov74b_a_promotion_dated_in_a_settled_month_applies_from_the_first_open_month_and_a_redelivery_changes_nothing()
    {
        var s = await StartAsync("74b", "A promotion dated in a month settled for the employee: the version from the first open month, the rest pending; the final event and the party's command again change nothing",
            Movements, Approver, Central, Processor);
        var month = AcceptancePayrollMonths.SeedSettledMonth();
        var effective = month.AddDays(9);
        s.Steps($"""
            The month: the seed's last posted regular month ({AcceptancePayrollMonths.Ym(month)}, the registry's seed-settled rule), settled for
            every employee of agency A; the class runs no payroll.
            1. An employee hired 25 months before {Iso(effective)}; a position of a higher grade made for {effective.Year}; a promotion effective
               {Iso(effective)} recorded, approved (the position held) and executed.
            2. payroll_db: the version starts on the first day of the first month after it that is not settled for him; the pending difference
               (the monthly difference for each settled month skipped whole, the rest of the month by its days) is in payroll-processor's
               report; no PayrollAdjustment of his.
            3. Negative: IPromotionExecuted delivered again (a new message id) and Payroll's party command sent again (as a resume sends it) →
               no second version, no second change request, the same single occupancy; movement_pay_effect_missing_total does not grow.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        Assert.True(await P73.SettledAsync(effective, Guid.NewGuid()), $"74b: the seed's month {AcceptancePayrollMonths.Ym(month)} is not settled on this stack.");
        var (copy, before, targets) = await EligibleEmployeeAsync(s.Recorder, "b", effective);
        var target = targets[0];
        var position = await PositionAsync(s.Recorder, "74b-position", copy.OrgUnitId, target, effective.Year);
        s.Before(new { employee = copy.EmployeeId, month = AcceptancePayrollMonths.Ym(month), effective = Iso(effective), before = new { before.GradeCode, before.Base }, target = target.Code, position });

        var promotion = await RecordedPromotionAsync(movements, "74b-record", copy.EmployeeId, target.Code, effective);
        var (_, held) = await ApproveAsync(approver, "74b-approve", promotion);
        var (_, executed) = await ExecuteAsync(movements, "74b-execute", promotion);
        var effect = (await P73.EffectAsync(promotion)).Split('|');
        var expectedStart = await P73.ExpectedStartAsync(effective, copy.EmployeeId);
        var expectedBase = Math.Max(before.Base, target.Value);
        var expectedPending = P73.ExpectedPending(expectedBase - before.Base, effective, expectedStart);
        var countsAfter = await P73.CountsAsync(copy.EmployeeId, "PromotionRequest:");
        var occupied = await UntilAsync(() => OccupiedAsync(copy.EmployeeId), v => v == position.Code);
        var report = await PendingReportAsync(s, copy.EmployeeId, promotion);

        // The redeliveries: the saga's own final event under a new message id, and Payroll's party command again.
        var missingBefore = await P73.MissingEffectsAsync();
        var final = await AcceptanceMessagingHelper.PublishMovementMessageAsync<IPromotionExecuted>(new
        {
            PromotionRequestId = promotion,
            copy.EmployeeId,
            SourceLegalRegimeId = "law50",
            FromGrade = 0,
            ToGrade = 0,
            FromStep = 0,
            ToStep = 1,
            TransitionDecisionRef = $"{Ac}b",
            EffectiveDate = effective.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            CorrelationId = promotion,
            SourceSystem = "PromotionSaga",
            TenantId = (Guid?)AgencyA,
            FromGradeCode = before.GradeCode,
            ToGradeCode = target.Code,
            GradeStep = (int?)1,
            HeldPositionId = (Guid?)position.Id,
            HeldPositionCode = position.Code,
            ExecutionId = (Guid?)promotion,
            SchemaVersion = 2,
        }, AgencyA);
        var party = await AcceptanceMessagingHelper.PublishMovementMessageAsync<IExecutePromotionParty>(new
        {
            PromotionRequestId = promotion,
            ExecutionId = promotion,
            copy.EmployeeId,
            Party = ProcessParties.Payroll,
            ExecutedAt = DateTime.UtcNow,
            EffectiveDate = effective,
            FromGradeCode = before.GradeCode,
            ToGradeCode = target.Code,
            ApprovedPayGradeCode = target.Code,
            ApprovedBaseSalary = (decimal?)expectedBase,
            ApprovedPayStartsFrom = (DateOnly?)expectedStart,
            CorrelationId = promotion.ToString("D"),
            TenantId = (Guid?)AgencyA,
            Compensate = false,
        }, AgencyA);
        var consumed = new { final = await P73.ConsumedAsync(final), party = await P73.ConsumedAsync(party) };
        var coreConsumed = await UntilAsync(() => Core($"SELECT count(*)::text FROM \"InboxState\" WHERE \"MessageId\"='{final:D}' AND \"Delivered\" IS NOT NULL;"), v => v != "0");
        var countsAgain = await P73.CountsAsync(copy.EmployeeId, "PromotionRequest:");
        var occupiedAgain = await OccupiedAsync(copy.EmployeeId);
        var records = await Mov($"SELECT count(*)::text FROM \"MovementExecutionRecords\" WHERE \"PromotionRequestId\"='{promotion:D}';");
        var missingAfter = await P73.MissingEffectsAsync();

        var checks = new
        {
            employee = copy.EmployeeId,
            held,
            executed,
            effect = string.Join('|', effect),
            expected = new { start = Iso(expectedStart), pending = Money(expectedPending) },
            report,
            countsAfter,
            occupied,
            consumed,
            coreConsumed,
            countsAgain,
            occupiedAgain,
            records,
            missing = new { before = missingBefore, after = missingAfter },
        };
        s.Checks(checks);
        Assert.StartsWith($"{Executed}|5|{position.Code}|false#Completed", executed, StringComparison.Ordinal);
        Assert.True(expectedStart > month, $"74b: the version would start in the settled month ({Iso(expectedStart)}).");
        Assert.Equal($"1|{effect[1]}|{Iso(expectedStart)}|{Money(expectedPending)}", string.Join('|', effect.Take(4)));
        Assert.Equal((AcMov72ConflictGateTests.Reference(promotion), expectedPending, Iso(effective), Iso(expectedStart.AddDays(-1))), report);
        Assert.Equal(position.Code, occupied);
        Assert.Equal(countsAfter, countsAgain);
        Assert.Equal((1L, position.Code, "1"), (countsAgain.Requests, occupiedAgain, records));
        Assert.Equal(missingBefore, missingAfter);
        s.Recorder.WriteResult("Pass");
    }

    /// <summary>payroll-processor reads Payroll's pending report for the employee: the promotion's reference, amount and stretch.</summary>
    private static async Task<(string Reference, decimal Amount, string From, string To)> PendingReportAsync(Sep60Scenario s, Guid employee, Guid promotion)
    {
        using var http = await AcceptanceHarness.CreatePayrollClientAsync(AcceptanceHarness.RequirePersona(Processor), Guid.NewGuid().ToString("D"));
        using var response = await http.GetAsync($"api/payroll/movement-retro-pending?employeeId={employee:D}");
        var body = await response.Content.ReadAsStringAsync();
        s.Recorder.CaptureHttp("74b-report-payroll-processor", "GET", "/api/payroll/movement-retro-pending", (int)response.StatusCode, body.Length > 600 ? body[..600] : body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(body);
        var item = doc.RootElement.GetProperty("items").EnumerateArray().FirstOrDefault(i => i.GetProperty("movementRequestId").GetGuid() == promotion);
        Assert.True(item.ValueKind == JsonValueKind.Object, $"74b: the pending report holds no item of {promotion:D}: {body}");
        return (item.GetProperty("reference").GetString()!, item.GetProperty("pendingAmount").GetDecimal(),
            item.GetProperty("pendingFrom").GetString()!, item.GetProperty("pendingTo").GetString()!);
    }

    [SkippableFact]
    public async Task AcMov74c_too_little_time_in_the_grade_or_no_free_position_refuses_the_approval_with_every_reason_and_its_source()
    {
        var s = await StartAsync("74c", "Negative: 12 months in the grade under law50, no free position of the target grade, and both — the approval refuses with every reason, its measure and its source",
            Movements, Approver, Central);
        s.Steps("""
            1. An employee hired 12 months ago, a position of a higher grade made in his unit: the approval refuses with the time in the grade
               (12 months found, 24 required, law50's entry of the pack); the request stays «قيد الانتظار»; nothing is held.
            2. An employee hired 25 months ago, a higher grade with no free position in his unit or above it: the approval refuses with «no
               vacancy».
            3. The first employee, a second promotion to a higher grade with no free position: both reasons together.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var (young, youngProfile, youngTargets) = await EligibleEmployeeAsync(s.Recorder, "c1", Today, count: 2, monthsBack: 12);
        _ = youngProfile;
        await PositionAsync(s.Recorder, "74c-position", young.OrgUnitId, youngTargets[0], Today.Year);
        var (old, _, oldTargets) = await EligibleEmployeeAsync(s.Recorder, "c2", Today);
        s.Before(new { young = young.EmployeeId, old = old.EmployeeId, youngTargets = youngTargets.Select(t => t.Code), oldTarget = oldTargets[0].Code });

        var tenureOnly = await RecordedPromotionAsync(movements, "74c-tenure", young.EmployeeId, youngTargets[0].Code, Today);
        var panel = await approver.GetAsync("74c-panel", $"ui/hr-movements/PromotionRequests/Details/{tenureOnly:D}");
        var (tenureRefusal, tenureState) = await ApproveAsync(approver, "74c-approve-tenure", tenureOnly);
        var vacancyOnly = await RecordedPromotionAsync(movements, "74c-vacancy", old.EmployeeId, oldTargets[0].Code, Today);
        var (vacancyRefusal, vacancyState) = await ApproveAsync(approver, "74c-approve-vacancy", vacancyOnly);
        var both = await RecordedPromotionAsync(movements, "74c-both", young.EmployeeId, youngTargets[1].Code, Today);
        var (bothRefusal, bothState) = await ApproveAsync(approver, "74c-approve-both", both);
        var holds = await Core($"SELECT count(*)::text FROM \"PromotionPositionHolds\" WHERE \"PromotionRequestId\" IN ('{tenureOnly:D}','{vacancyOnly:D}','{both:D}');");

        var checks = new
        {
            panel = new { failed = panel.Says("data-promotion-check=\"failed\""), source = panel.Says(TenureSource) },
            tenure = new { tenureRefusal.Alerts, tenureState },
            vacancy = new { vacancyRefusal.Alerts, vacancyState },
            both = new { bothRefusal.Alerts, bothState },
            holds,
        };
        s.Checks(checks);
        Assert.True(checks.panel.failed && checks.panel.source, "74c: the panel does not show the failed check with its source.");
        Assert.Contains("مدة الإشغال في الدرجة 12 شهراً، وأقل من 24 شهراً التي يطلبها نظام الخدمة law50", tenureRefusal.Alerts, StringComparison.Ordinal);
        Assert.DoesNotContain(NoVacancy, tenureRefusal.Alerts, StringComparison.Ordinal);
        Assert.Contains(NoVacancy, vacancyRefusal.Alerts, StringComparison.Ordinal);
        Assert.DoesNotContain("مدة الإشغال", vacancyRefusal.Alerts, StringComparison.Ordinal);
        Assert.Contains("مدة الإشغال في الدرجة 12 شهراً", bothRefusal.Alerts, StringComparison.Ordinal);
        Assert.Contains(NoVacancy, bothRefusal.Alerts, StringComparison.Ordinal);
        Assert.All(new[] { tenureState, vacancyState, bothState }, state => Assert.StartsWith($"{Pending}|0||false", state, StringComparison.Ordinal));
        Assert.Equal("0", holds);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov74d_a_rejection_and_a_cancellation_store_their_reasons_and_the_cancellation_frees_the_held_position()
    {
        var s = await StartAsync("74d", "A pending promotion rejected with a reason; an approved one cancelled with a reason releases its position, which a second request then holds; an empty reason is refused by the server",
            Movements, Approver, Central);
        s.Steps("""
            1. An eligible employee and a position of a higher grade made in his unit.
            2. Request 1 (pending): a-management-approver rejects with an empty reason → «سبب الرفض مطلوب», nothing changes; with a reason →
               «مرفوض», the reason on its page.
            3. Request 2: approved (the position held); a-movements cancels with an empty reason → «سبب الإلغاء مطلوب»; with a reason →
               cancelled, the hold released, the position free again.
            4. Request 3 of the same employee: approved → the same position is held again.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var (copy, _, targets) = await EligibleEmployeeAsync(s.Recorder, "d", Today);
        var position = await PositionAsync(s.Recorder, "74d-position", copy.OrgUnitId, targets[0], Today.Year);
        s.Before(new { employee = copy.EmployeeId, target = targets[0].Code, position });

        var first = await RecordedPromotionAsync(movements, "74d-first", copy.EmployeeId, targets[0].Code, Today);
        var emptyReject = await DecideAsync(approver, "74d-reject-empty", "PromotionRequests", "Reject", first, "   ");
        var afterEmptyReject = await StateAsync(first);
        var reason = $"{Ac}d: لا تتوفر شروط القرار";
        await DecideAsync(approver, "74d-reject", "PromotionRequests", "Reject", first, reason);
        var rejectedPage = await approver.GetAsync("74d-rejected-page", $"ui/hr-movements/PromotionRequests/Details/{first:D}");

        var second = await RecordedPromotionAsync(movements, "74d-second", copy.EmployeeId, targets[0].Code, Today);
        var (_, secondHeld) = await ApproveAsync(approver, "74d-approve-second", second);
        var emptyCancel = await DecideAsync(movements, "74d-cancel-empty", "PromotionRequests", "Cancel", second, "");
        var afterEmptyCancel = await StateAsync(second);
        await DecideAsync(movements, "74d-cancel", "PromotionRequests", "Cancel", second, $"{Ac}d: عُدل عن الترفيع");
        var released = await UntilAsync(() => Core($"SELECT COALESCE((SELECT \"State\" FROM \"PromotionPositionHolds\" WHERE \"PromotionRequestId\"='{second:D}'), 'none');"),
            v => v == "Released");
        var freeAgain = await FreeInChainAsync(copy.OrgUnitId, targets[0].Code, Today.Year);

        var third = await RecordedPromotionAsync(movements, "74d-third", copy.EmployeeId, targets[0].Code, Today);
        var (_, thirdHeld) = await ApproveAsync(approver, "74d-approve-third", third);

        var checks = new
        {
            emptyReject = emptyReject.Alerts,
            afterEmptyReject,
            rejected = await Mov($"SELECT \"Status\"::text || '|' || COALESCE(\"RejectionReason\", '') FROM \"PromotionRequests\" WHERE \"Id\"='{first:D}';"),
            rejectedPageSaysReason = rejectedPage.Says(reason),
            secondHeld,
            emptyCancel = emptyCancel.Alerts,
            afterEmptyCancel,
            cancelled = await StateAsync(second),
            released,
            freeAgain,
            thirdHeld,
        };
        s.Checks(checks);
        Assert.Contains(RejectionRequired, emptyReject.Alerts, StringComparison.Ordinal);
        Assert.StartsWith($"{Pending}|", afterEmptyReject, StringComparison.Ordinal);
        Assert.Equal($"{Rejected}|{reason}", checks.rejected);
        Assert.True(checks.rejectedPageSaysReason, "74d: the rejected request's page does not show its reason.");
        Assert.Equal($"{ApprovedState}|{HoldHeld}|{position.Code}|false", secondHeld);
        Assert.Contains(CancellationRequired, emptyCancel.Alerts, StringComparison.Ordinal);
        Assert.Equal(secondHeld, afterEmptyCancel);
        Assert.Equal($"3|{HoldReleased}|{position.Code}|true", checks.cancelled);
        Assert.Equal(("Released", 1), (released, freeAgain));
        Assert.Equal($"{ApprovedState}|{HoldHeld}|{position.Code}|false", thirdHeld);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov74e_a_grade_that_changed_since_the_request_refuses_the_approval_and_the_execution_and_nothing_is_applied()
    {
        var s = await StartAsync("74e", "Negative: the employee's grade changed after the request (another promotion of his, executed) — the approval refuses; changed between the approval and the execution — the execution refuses, nothing applied",
            Movements, Approver, Central);
        s.Steps("""
            The grade changes in force by another promotion of the same employee, executed through the product (a manual change of the current
            month is refused once another class froze the month, and one of a later month is only scheduled, not in force).
            1. Employee 1, the lowest higher grade with no free position in his unit chain, one position of it added: request 1 to it
               recorded (pending); request 2 to it approved and executed — his grade in Payroll is now that grade, not request 1's «from»;
               a-management-approver approves request 1 → «تغيّرت درجة الموظف منذ تقديم الطلب», request 1 stays pending.
            2. Employee 2, the same: request 3 approved (the first position held); request 4 approved (the second held) and executed;
               a-movements executes request 3 → refused with the same text; request 3 stays approved, no change request of it in Payroll,
               no effect row. (One target grade is enough: the refusal is the «from» grade that changed, not the target.)
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var (one, _, oneTargets) = await EligibleEmployeeAsync(s.Recorder, "e1", Today);
        // Request 1's approval is refused before any hold: one position for request 2 is all employee 1 needs.
        var onePositions = new[] { await PositionAsync(s.Recorder, "74e-p1", one.OrgUnitId, oneTargets[0], Today.Year) };
        var (two, _, twoTargets) = await EligibleEmployeeAsync(s.Recorder, "e2", Today);
        var twoPositions = new[] { await PositionAsync(s.Recorder, "74e-p3", two.OrgUnitId, twoTargets[0], Today.Year), await PositionAsync(s.Recorder, "74e-p4", two.OrgUnitId, twoTargets[0], Today.Year) };
        s.Before(new { one = one.EmployeeId, oneTargets = oneTargets.Select(t => t.Code), two = two.EmployeeId, twoTargets = twoTargets.Select(t => t.Code) });

        var request1 = await RecordedPromotionAsync(movements, "74e-r1", one.EmployeeId, oneTargets[0].Code, Today);
        var request2 = await RecordedPromotionAsync(movements, "74e-r2", one.EmployeeId, oneTargets[0].Code, Today);
        await ApproveAsync(approver, "74e-approve-r2", request2);
        var (_, executed2) = await ExecuteAsync(movements, "74e-execute-r2", request2);
        var (refusal1, state1) = await ApproveAsync(approver, "74e-approve-r1", request1);

        var request3 = await RecordedPromotionAsync(movements, "74e-r3", two.EmployeeId, twoTargets[0].Code, Today);
        var (_, held3) = await ApproveAsync(approver, "74e-approve-r3", request3);
        var request4 = await RecordedPromotionAsync(movements, "74e-r4", two.EmployeeId, twoTargets[0].Code, Today);
        await ApproveAsync(approver, "74e-approve-r4", request4);
        var (_, executed4) = await ExecuteAsync(movements, "74e-execute-r4", request4);
        var execute3 = await movements.PostAsync("74e-execute-r3", $"ui/hr-movements/PromotionRequests/Details/{request3:D}", $"ui/hr-movements/PromotionRequests/Execute/{request3:D}");
        var state3 = await StateAsync(request3);
        var applied3 = await Pay($"SELECT count(*)::text FROM \"PayProfileChangeRequests\" WHERE \"SourceReference\" = 'PromotionRequest:{request3:D}';");
        var effects3 = await Pay($"SELECT count(*)::text FROM \"MovementPayEffects\" WHERE \"MovementRequestId\"='{request3:D}';");

        var checks = new { executed2, refusal1 = refusal1.Alerts, state1, held3, executed4, execute3 = execute3.Alerts, state3, applied3, effects3 };
        s.Checks(checks);
        Assert.StartsWith($"{Executed}|", executed2, StringComparison.Ordinal);
        Assert.Contains(GradeChanged, refusal1.Alerts, StringComparison.Ordinal);
        Assert.StartsWith($"{Pending}|", state1, StringComparison.Ordinal);
        Assert.Equal($"{ApprovedState}|{HoldHeld}|{twoPositions[0].Code}|false", held3);
        Assert.StartsWith($"{Executed}|", executed4, StringComparison.Ordinal);
        Assert.Contains(GradeChanged, execute3.Alerts, StringComparison.Ordinal);
        Assert.Equal($"{ApprovedState}|{HoldHeld}|{twoPositions[0].Code}|false", state3);
        Assert.Equal(("0", "0"), (applied3, effects3));
        _ = onePositions;
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov74f_a_delegation_is_cancelled_with_a_reason_and_an_active_ones_cancellation_closes_HR_Cores_record()
    {
        var s = await StartAsync("74f", "An approved delegation cancelled with a reason → «ملغى»; an active one cancelled → HR.Core's delegation record is closed", Movements, Approver);
        s.Steps("""
            1. The hire path makes an employee; a-movements records a delegation (today, three months), a-management-approver approves it;
               a-movements cancels it with a reason → «ملغى» (5), the reason on its page.
            2. A second delegation of his, approved and executed (active): HR.Core keeps an active record of it (no line of notes); a-movements
               cancels it with a reason → «ملغى», and HR.Core's record is cancelled (read after IDelegationEnded).
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var copy = await HireAsync(s.Recorder, "f", Today.AddDays(-30));
        var notesBefore = (await RecordAsync(copy.EmployeeId)).Split('|')[2];
        s.Before(new { employee = copy.EmployeeId });

        var first = await DelegationAsync(movements, "74f-first", copy.EmployeeId);
        await AcMov72ConflictGateTests.ApproveAsync(approver, "74f-approve-first", "DelegationRequests", first);
        var reason = $"{Ac}f: انتهت الحاجة إلى الندب";
        await DecideAsync(movements, "74f-cancel-first", "DelegationRequests", "Cancel", first, reason);
        var firstPage = await movements.GetAsync("74f-first-page", $"ui/hr-movements/DelegationRequests/Details/{first:D}");

        var second = await DelegationAsync(movements, "74f-second", copy.EmployeeId);
        await AcMov72ConflictGateTests.ApproveAsync(approver, "74f-approve-second", "DelegationRequests", second);
        await movements.PostAsync("74f-execute-second", $"ui/hr-movements/DelegationRequests/Details/{second:D}", $"ui/hr-movements/DelegationRequests/Execute/{second:D}");
        var active = await UntilAsync(() => Core($"SELECT COALESCE((SELECT \"State\" FROM \"DelegationRecords\" WHERE \"DelegationRequestId\"='{second:D}'), 'none');"), v => v == "Active");
        var notesActive = (await RecordAsync(copy.EmployeeId)).Split('|')[2];
        await DecideAsync(movements, "74f-cancel-second", "DelegationRequests", "Cancel", second, reason);
        var closed = await UntilAsync(() => Core($"SELECT COALESCE((SELECT \"State\" FROM \"DelegationRecords\" WHERE \"DelegationRequestId\"='{second:D}'), 'none');"), v => v == "Cancelled");

        var checks = new
        {
            first = await Mov($"SELECT \"Status\"::text || '|' || \"IsCancelled\"::text || '|' || COALESCE(\"CancellationReason\", '') FROM \"DelegationRequests\" WHERE \"Id\"='{first:D}';"),
            firstPage = new { cancelled = firstPage.Says("ملغى"), reason = firstPage.Says(reason) },
            active,
            notesUnchanged = notesBefore == notesActive,
            second = await Mov($"SELECT \"Status\"::text || '|' || \"IsCancelled\"::text FROM \"DelegationRequests\" WHERE \"Id\"='{second:D}';"),
            closed,
        };
        s.Checks(checks);
        Assert.Equal($"5|true|{reason}", checks.first);
        Assert.True(checks.firstPage.cancelled && checks.firstPage.reason, "74f: the cancelled delegation's page does not show «ملغى» and its reason.");
        Assert.Equal("Active", active);
        Assert.True(checks.notesUnchanged, "74f: the executed delegation still wrote a line of notes.");
        Assert.Equal(("5|true", "Cancelled"), (checks.second, closed));
        s.Recorder.WriteResult("Pass");
    }

    private static async Task<Guid> DelegationAsync(ScreenSession movements, string step, Guid employee)
    {
        var terms = $"{Ac} {step} {Guid.NewGuid():N}"[..36];
        var page = await movements.PostAsync(step, "ui/hr-movements/DelegationRequests/Create", "ui/hr-movements/DelegationRequests/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["HostOrg"] = "جهة مستضيفة للاختبار",
                ["StartDate"] = Iso(Today),
                ["EndDate"] = Iso(Today.AddMonths(3)),
                ["Terms"] = terms,
            });
        var id = await Mov($"SELECT COALESCE((SELECT \"Id\"::text FROM \"DelegationRequests\" WHERE \"Terms\"='{terms}'), '');");
        Assert.True(Guid.TryParse(id, out var delegation), $"{step}: the delegation was not recorded: {(int)page.Status} {page.Alerts}");
        return delegation;
    }

    [SkippableFact]
    public async Task AcMov74g_the_employees_own_grade_is_refused_at_the_creation_and_two_approvals_for_the_last_position_hold_it_once()
    {
        var s = await StartAsync("74g", "Negative: a promotion to the employee's own grade is refused at its creation; two approvals for the last free position: one held, one returned to «قيد الانتظار»",
            Movements, Approver, AcMov72ConflictGateTests.Approver2, Central);
        s.Steps("""
            1. An eligible employee: a-movements records a promotion to his own grade → refused with «الترفيع ينقل إلى درجة أعلى؛ …»
               (a raise inside the grade is a manual request of two people); nothing recorded.
            2. One position of a higher grade made in his unit (the only free one of that grade there); two requests of his to that grade,
               approved at the same moment by a-management-approver and a-management-approver-2, each in their own session (one session's
               two pages at once would race on its antiforgery cookie): HR.Core holds the position for one; the other stays or returns to
               «قيد الانتظار» — refused at its own check, or by HR.Core's «لم يعد في الدرجة المستهدفة منصب شاغر».
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        using var approver2 = await ScreenSession.OpenAsync(AcMov72ConflictGateTests.Approver2, s.Recorder);
        var (copy, before, targets) = await EligibleEmployeeAsync(s.Recorder, "g", Today);
        var position = await PositionAsync(s.Recorder, "74g-position", copy.OrgUnitId, targets[0], Today.Year);
        s.Before(new { employee = copy.EmployeeId, grade = before.GradeCode, target = targets[0].Code, position });

        var (own, ownPage) = await RecordPromotionAsync(movements, "74g-own", copy.EmployeeId, before.GradeCode, Today);
        var first = await RecordedPromotionAsync(movements, "74g-first", copy.EmployeeId, targets[0].Code, Today);
        var second = await RecordedPromotionAsync(movements, "74g-second", copy.EmployeeId, targets[0].Code, Today);
        // Both decided under the employee's lock, one after the other: the second either meets the held position at its own check (refused,
        // pending) or passes it before HR.Core held the first and is returned by HR.Core's refusal (pending, «لم يعد … منصب شاغر»).
        var approvals = await Task.WhenAll(
            AcMov72ConflictGateTests.ApproveAsync(approver, "74g-approve-first", "PromotionRequests", first),
            AcMov72ConflictGateTests.ApproveAsync(approver2, "74g-approve-second", "PromotionRequests", second));
        var states = new[]
        {
            await UntilAsync(() => StateAsync(first), v => v.Split('|') is [var st, var h, ..] && (st == "0" || h is "2" or "3")),
            await UntilAsync(() => StateAsync(second), v => v.Split('|') is [var st, var h, ..] && (st == "0" || h is "2" or "3")),
        };
        var refusals = await Mov($"SELECT COALESCE(string_agg(\"HoldRefusal\", '|'), '') FROM \"PromotionRequests\" WHERE \"Id\" IN ('{first:D}','{second:D}') AND \"HoldState\" = {HoldRefused};");
        var heldRows = await Core($"SELECT count(*)::text FROM \"PromotionPositionHolds\" WHERE \"FundedPositionId\"='{position.Id:D}' AND \"State\"='Held';");

        var checks = new { own = own == Guid.Empty, ownAlerts = ownPage.Alerts, states, approvals = approvals.Select(a => a.Alerts), refusals, heldRows };
        s.Checks(checks);
        // Both approvals reached the decision (a 4xx page is the transport's, never the decision's refusal).
        Assert.All(approvals, a => Assert.True((int)a.Status < 400, $"74g: an approval answered {(int)a.Status}."));
        Assert.True(checks.own, "74g: a promotion to the employee's own grade was recorded.");
        Assert.Contains(SameGrade, ownPage.Alerts + ownPage.Html, StringComparison.Ordinal);
        Assert.Single(states, v => v == $"{ApprovedState}|{HoldHeld}|{position.Code}|false");
        var other = Assert.Single(states, v => v.StartsWith($"{Pending}|", StringComparison.Ordinal));
        if (other.StartsWith($"{Pending}|{HoldRefused}|", StringComparison.Ordinal))
            Assert.Equal(NoVacancyLeft, refusals);
        else
            Assert.Contains(approvals, a => a.Alerts.Contains(NoVacancy, StringComparison.Ordinal));
        Assert.Equal("1", heldRows);
        s.Recorder.WriteResult("Pass");
    }
}
