using System.Globalization;
using HRManagement.ServiceDefaults;
using System.Net;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;

namespace HRManagement.AcceptanceTests;

[Trait("Plan", "73")]
[Trait("Wave", "2")]
public partial class AcMov73FinancialEffectTests
{
    /// <summary>One transfer applied through the screens: hired, recorded with <paramref name="grade"/>, approved, executed.</summary>
    private static async Task<(LeaverCopy Copy, Profile Before, Guid Transfer, string Saga)> AppliedTransferAsync(
        Sep60Scenario s, string tag, ScreenSession movements, ScreenSession approver, Func<Profile, Task<string?>> grade)
    {
        var copy = await HireAsync(s, tag, Today.AddDays(-45));
        var before = await ActiveProfileAsync(copy.EmployeeId);
        var target = await grade(before);
        var transfer = await TransferAsync(movements, $"73{tag}-transfer", copy.EmployeeId, before.Unit ?? copy.OrgUnitId, OtherUnit(before.Unit ?? copy.OrgUnitId), Today, target);
        var approval = await AcMov72ConflictGateTests.ApproveAsync(approver, $"73{tag}-approve", "TransferRequests", transfer);
        Assert.True(await StatusAsync(transfer) == "1|false", $"73{tag}: the approval was refused: {approval.Alerts}");
        var saga = await ExecuteAsync(movements, $"73{tag}-execute", transfer);
        return (copy, before, transfer, saga);
    }

    [SkippableFact]
    public async Task AcMov73a_a_transfer_to_a_higher_grade_is_one_dated_version_through_the_applier_and_no_one_off_payment()
    {
        var s = await StartAsync("73a", "A transfer to a higher grade: the approver sees Payroll's estimate; one dated version through the applier, the base raised once, no one-off payment", Movements, Approver);
        s.Steps("""
            1. The hire path makes an employee of agency A (contract active, pay profile priced, 45 days ago).
            2. a-movements records a transfer to another unit, effective today, naming the lowest grade of agency A's scale above his base.
            3. a-management-approver opens the request: the panel shows Payroll's estimate (a rise, the new grade, the manual exception's
               path with the reference) — then approves; the estimate is stored with the approval.
            4. a-movements executes (no amount field); the saga completes.
            5. payroll_db: one change request with the source «نقل» (4) and the reference TransferRequest:{id}; its version starts on the
               date's rule (the first day of the next open month, or today if it is a first); its base is the larger of the old base and
               the grade's scale value — raised by the difference once; the grade and the unit are the new ones; no PayrollAdjustment was
               added for him; the effect row is Applied with that change request.
            6. hr_movements_db: the read model shows what Payroll applied (Applied, the new base, the difference).
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var copy = await HireAsync(s, "a", Today.AddDays(-45));
        var before = await ActiveProfileAsync(copy.EmployeeId);
        var grade = await HigherGradeAsync(s, before);
        var from = before.Unit ?? copy.OrgUnitId;
        var to = OtherUnit(from);
        var countsBefore = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        s.Before(new { employee = copy.EmployeeId, before = new { before.GradeCode, before.Base, before.Unit, from = Iso(before.From) }, target = grade.Code, today = Iso(Today), countsBefore });

        var transfer = await TransferAsync(movements, "73a-transfer", copy.EmployeeId, from, to, Today, grade.Code);
        var page = await approver.GetAsync("73a-approver-details", $"ui/hr-movements/TransferRequests/Details/{transfer:D}");
        var approval = await AcMov72ConflictGateTests.ApproveAsync(approver, "73a-approve", "TransferRequests", transfer);
        Assert.True(await StatusAsync(transfer) == "1|false", $"73a: the approval was refused: {approval.Alerts}");
        var stored = await StoredEstimateAsync(transfer);
        var saga = await ExecuteAsync(movements, "73a-execute", transfer);
        var effect = (await EffectAsync(transfer)).Split('|');
        var expectedBase = Math.Max(before.Base, grade.Base);
        var expectedStart = await ExpectedStartAsync(Today, copy.EmployeeId);
        var version = effect.Length > 1 ? await VersionOfAsync(effect[1]) : "";
        var after = await ActiveProfileAsync(copy.EmployeeId);
        var countsAfter = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        var readModel = await ReadModelAsync(transfer, "Applied");

        var checks = new
        {
            employee = copy.EmployeeId,
            panel = new
            {
                rise = page.Says("data-movement-pay-estimate=\"rise\""),
                namesTheGrade = page.Says(grade.Code),
                manualException = page.Says(ManualException),
                reference = page.Says(AcMov72ConflictGateTests.Reference(transfer)),
            },
            storedEstimate = stored,
            saga,
            effect = string.Join('|', effect),
            version,
            expected = new { start = Iso(expectedStart), baseSalary = Money(expectedBase), grade = grade.Id, unit = to },
            after = new { after.GradeCode, after.Base, after.Unit, from = Iso(after.From) },
            countsBefore,
            countsAfter,
            readModel,
        };
        s.Checks(checks);
        Assert.True(checks.panel.rise && checks.panel.namesTheGrade && checks.panel.manualException && checks.panel.reference, $"73a: the approver's panel: {checks.panel}");
        Assert.Equal($"{grade.Code}|{Money(expectedBase)}|{Iso(expectedStart)}", stored);
        Assert.StartsWith("Completed", saga, StringComparison.Ordinal);
        Assert.Equal((Applied.ToString(CultureInfo.InvariantCulture), Iso(expectedStart)), (effect[0], effect[2]));
        Assert.Equal($"{SourceTransfer}|TransferRequest:{transfer:D}|2|{Iso(expectedStart)}|{Money(expectedBase)}|{grade.Id:D}|{to:D}", version);
        Assert.Equal((grade.Code, expectedBase, to), (after.GradeCode, after.Base, after.Unit!.Value));
        Assert.Equal((countsBefore.Versions + 1, countsBefore.Requests + 1, countsBefore.Adjustments), countsAfter);
        Assert.Equal($"Applied|{Money(expectedBase)}|{Money(expectedBase - before.Base)}|{effect[1]}", readModel);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov73b_the_final_event_again_a_resumed_party_step_and_a_late_acknowledgement_change_nothing()
    {
        var s = await StartAsync("73b", "Negative: ITransferExecuted delivered again, the party step resent as a resume sends it, and a late acknowledgement — no second version, no change", Movements, Approver);
        s.Steps("""
            1. A transfer applied as in 73a (its own hire, a higher grade, approved and executed, the saga completed).
            2. On the broker, as the saga publishes them: ITransferExecuted again (a new message id); IExecuteTransferParty for Payroll again
               (a resume after a timeout resends it under a new message id: the inbox does not stop it); a late ITransferPartyCompleted of
               Payroll to the completed saga.
            3. payroll_db, after Payroll consumed them: the versions, the change requests and the adjustments as before; the effect row as
               before; the saga still Completed; Payroll's movement_pay_effect_missing_total did not grow.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var (copy, before, transfer, saga) = await AppliedTransferAsync(s, "b", movements, approver, async p => (await HigherGradeAsync(s, p)).Code);
        Assert.StartsWith("Completed", saga, StringComparison.Ordinal);
        var effectBefore = await EffectAsync(transfer);
        var countsBefore = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        var profileBefore = await ActiveProfileAsync(copy.EmployeeId);
        // The counter is the process's since its start: other classes on the stack may have moved it, so this scenario reads its delta.
        var missingBefore = await MissingEffectsAsync();
        s.Before(new { employee = copy.EmployeeId, transfer, effectBefore, countsBefore, profile = new { profileBefore.GradeCode, profileBefore.Base }, missingBefore });

        var final = await AcceptanceMessagingHelper.PublishMovementMessageAsync<ITransferExecuted>(new
        {
            EmployeeId = copy.EmployeeId,
            FromOrgUnitId = before.Unit ?? copy.OrgUnitId,
            ToOrgUnitId = profileBefore.Unit ?? copy.OrgUnitId,
            ExecutedAt = DateTime.UtcNow,
            TransferRequestId = (Guid?)transfer,
            SourceSystem = "TransferSaga",
            TenantId = (Guid?)AgencyA,
            EffectiveDate = (DateOnly?)Today,
        }, AgencyA);
        var resend = await PartyCommandAsync(transfer, compensate: false);
        await AcceptanceMessagingHelper.PublishMovementMessageAsync<ITransferPartyCompleted>(new
        {
            TransferRequestId = transfer,
            EmployeeId = copy.EmployeeId,
            Party = ProcessParties.Payroll,
            EvidenceRef = "payroll:transfer:late",
            CorrelationId = transfer.ToString("D"),
            TenantId = (Guid?)AgencyA,
        }, AgencyA);

        var checks = new
        {
            finalConsumed = await ConsumedAsync(final),
            resendConsumed = await ConsumedAsync(resend),
            effectAfter = await EffectAsync(transfer),
            countsAfter = await CountsAsync(copy.EmployeeId, "TransferRequest:"),
            profileAfter = (await ActiveProfileAsync(copy.EmployeeId)).Base,
            sagaAfter = await SagaEndAsync(transfer),
            missingEffectsAdded = await MissingEffectsAsync() - missingBefore,
        };
        s.Checks(checks);
        Assert.Equal((effectBefore, countsBefore, profileBefore.Base), (checks.effectAfter, checks.countsAfter, checks.profileAfter));
        Assert.StartsWith("Completed", checks.sagaAfter, StringComparison.Ordinal);
        Assert.Equal(0d, checks.missingEffectsAdded);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov73c_inside_one_grade_the_unit_alone_and_a_result_outside_the_bounds_or_a_stale_estimate_is_refused()
    {
        var s = await StartAsync("73c", "A transfer inside the grade moves the unit alone; a result outside the target grade's bounds is refused at the estimate and the approval; a stale estimate faults Payroll's party by name",
            Movements, Approver, Processor, PayrollApprover);
        s.Steps("""
            1. Inside the grade: a transfer with no target grade, approved without an estimate, executed → one version (the kind
               «الوحدة أو النظام», 3) with the new unit, the base and the grade as they were; no adjustment.
            2. Negative, the bounds (the same employee, after the first transfer): a transfer naming a grade whose maximum is below his base →
               the panel shows Payroll's refusal;
               the approval is refused with «الراتب المقترح خارج حدود الدرجة»; the request stays pending, and is cancelled.
            3. Negative, a stale estimate (the same employee): payroll-processor requests a grade of the class's own (code M73-…) and
               payroll-approver approves it;
               a transfer to it is approved (the estimate stored); the grade's scale value is then raised by a second two-person change; the
               execution's saga stops at Payroll's party with «التقدير المعتمد لم يعد صحيحاً؛ يلزم اعتماد جديد», and nothing is applied (no
               version, no change request). The intervention is cancelled and the grade deleted by two people.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);

        // 1. Inside the grade.
        var (inside, insideBefore, sameGrade, insideSaga) = await AppliedTransferAsync(s, "c1", movements, approver, _ => Task.FromResult<string?>(null));
        var insideEffect = (await EffectAsync(sameGrade)).Split('|');
        var insideVersion = await VersionOfAsync(insideEffect[1]);
        var insideAfter = await ActiveProfileAsync(inside.EmployeeId);
        var insideExpectedStart = await ExpectedStartAsync(Today, inside.EmployeeId);
        var insideUnit = OtherUnit(insideBefore.Unit ?? inside.OrgUnitId);

        // 2. The bounds (the same employee: a transfer after an executed one is allowed, PLAN-72).
        var bounds = inside;
        var boundsProfile = insideAfter;
        var lower = (await GradesAsync()).Where(g => g.Max > 0 && g.Max < boundsProfile.Base).OrderByDescending(g => g.Max).FirstOrDefault();
        AcceptanceGate.RequireData(s.Recorder, lower is not null, "لا توجد درجة حدّها الأعلى دون راتب الموظف", "Agency A's scale has no grade whose maximum is below the hire's base.");
        var outOfBounds = await TransferAsync(movements, "73c2-transfer", bounds.EmployeeId, boundsProfile.Unit ?? bounds.OrgUnitId, OtherUnit(boundsProfile.Unit ?? bounds.OrgUnitId), Today, lower!.Code);
        var boundsPage = await approver.GetAsync("73c2-approver-details", $"ui/hr-movements/TransferRequests/Details/{outOfBounds:D}");
        var boundsApproval = await AcMov72ConflictGateTests.ApproveAsync(approver, "73c2-approve", "TransferRequests", outOfBounds);
        var boundsStatus = await StatusAsync(outOfBounds);
        await movements.PostAsync("73c2-cancel", $"ui/hr-movements/TransferRequests/Details/{outOfBounds:D}", $"ui/hr-movements/TransferRequests/Cancel/{outOfBounds:D}",
            new Dictionary<string, string> { ["reason"] = $"{Ac}c: انتهى السيناريو" });

        // 3. A stale estimate.
        using var processor = await ScreenSession.OpenAsync(Processor, s.Recorder);
        using var payrollApprover = await ScreenSession.OpenAsync(PayrollApprover, s.Recorder);
        var stale = inside;
        var staleProfile = await ActiveProfileAsync(stale.EmployeeId);
        var staleCountsBefore = await CountsAsync(stale.EmployeeId, "TransferRequest:");
        using var central = await ScreenSession.OpenAsync("central-a", s.Recorder);
        var own = await OwnGradeAsync(central, processor, payrollApprover, "73c3", 2_000_000m);
        var staleTransfer = await TransferAsync(movements, "73c3-transfer", stale.EmployeeId, staleProfile.Unit ?? stale.OrgUnitId, OtherUnit(staleProfile.Unit ?? stale.OrgUnitId), Today, own.Code);
        var staleApproval = await AcMov72ConflictGateTests.ApproveAsync(approver, "73c3-approve", "TransferRequests", staleTransfer);
        Assert.True(await StatusAsync(staleTransfer) == "1|false", $"73c3: the approval was refused: {staleApproval.Alerts}");
        var staleStored = await StoredEstimateAsync(staleTransfer);
        await ChangeOwnGradeAsync(processor, payrollApprover, "73c3-raise", own, 2_050_000m);
        var staleSaga = await ExecuteAsync(movements, "73c3-execute", staleTransfer);
        var staleCounts = await CountsAsync(stale.EmployeeId, "TransferRequest:");
        var staleAfter = await ActiveProfileAsync(stale.EmployeeId);
        var staleEffect = await Pay($"SELECT count(*)::text FROM \"MovementPayEffects\" WHERE \"MovementRequestId\"='{staleTransfer:D}';");
        var cancelled = await CancelInterventionAsync(movements, staleTransfer);
        // The cancel compensates Payroll too (its step was sent): it records that nothing was applied, so a late command applies nothing.
        var staleEffectAfterCancel = await EffectAsync(staleTransfer);
        var deleted = await DeleteOwnGradeAsync(processor, payrollApprover, "73c3-delete", own);

        var checks = new
        {
            inside = new { saga = insideSaga, effect = string.Join('|', insideEffect), version = insideVersion, before = new { insideBefore.GradeCode, insideBefore.Base }, after = new { insideAfter.GradeCode, insideAfter.Base, insideAfter.Unit } },
            bounds = new { lower = lower.Code, refusedOnPanel = boundsPage.Says("data-movement-pay-estimate=\"refused\""), approvalAlerts = boundsApproval.Alerts, status = boundsStatus },
            stale = new { grade = own.Code, stored = staleStored, saga = staleSaga, counts = staleCounts, baseAfter = staleAfter.Base, effectRows = staleEffect, interventionCancelled = cancelled, effectAfterCancel = staleEffectAfterCancel, gradeDeleted = deleted },
        };
        s.Checks(checks);
        Assert.StartsWith("Completed", insideSaga, StringComparison.Ordinal);
        Assert.Equal($"{SourceTransfer}|TransferRequest:{sameGrade:D}|3|{Iso(insideExpectedStart)}|{Money(insideBefore.Base)}|{insideBefore.Grade:D}|{insideUnit:D}", insideVersion);
        Assert.Equal((insideBefore.GradeCode, insideBefore.Base, insideUnit), (insideAfter.GradeCode, insideAfter.Base, insideAfter.Unit!.Value));
        Assert.True(checks.bounds.refusedOnPanel, "73c2: the panel does not show Payroll's refusal.");
        Assert.Contains(OutOfBounds, boundsApproval.Alerts, StringComparison.Ordinal);
        Assert.Equal("0|false", boundsStatus);
        Assert.Equal($"{own.Code}|{Money(Math.Max(staleProfile.Base, 2_000_000m))}|{Iso(await ExpectedStartAsync(Today, stale.EmployeeId))}", staleStored);
        Assert.Equal($"AwaitingIntervention|{ProcessParties.Payroll}|{StaleEstimate}", staleSaga);
        Assert.Equal(staleCountsBefore, staleCounts);
        Assert.Equal((staleProfile.Base, "0"), (staleAfter.Base, staleEffect));
        Assert.True(cancelled && deleted, $"73c3: the clean-up: intervention {cancelled}, grade {deleted}");
        Assert.Equal($"{NoChange}||||{NothingToUndo}|0", staleEffectAfterCancel);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov73d_a_transfer_dated_in_a_settled_month_applies_from_the_first_open_month_and_the_rest_is_pending_never_paid()
    {
        var s = await StartAsync("73d", "A transfer dated inside a month settled for the employee: the version starts on the first open month's first day; the difference is in the pending report and paid by nothing",
            Movements, Approver, Processor);
        var month = AcceptancePayrollMonths.SeedSettledMonth();
        var effective = month.AddDays(9);
        s.Steps($"""
            The month: the seed's last posted regular month ({AcceptancePayrollMonths.Ym(month)}, the registry's seed-settled rule) — settled for
            every employee of agency A (a regular run covers everyone); the class runs no payroll.
            1. The hire path makes an employee whose contract starts on the first day of the month before.
            2. a-movements records a transfer effective {Iso(effective)} naming a higher grade; a-management-approver approves (the estimate
               says the change starts on the first open month); a-movements executes.
            3. payroll_db: the version starts on the first day of the first month after it that is not settled for him; the pending difference
               is the monthly difference for each settled month skipped whole and the month's rest by its days; no PayrollAdjustment of his,
               and no salary line of his in a run of the pending stretch.
            4. payroll-processor reads GET api/payroll/movement-retro-pending?employeeId=…: the difference, its stretch and the request.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        Assert.True(await SettledAsync(effective, Guid.NewGuid()), $"73d: the seed's month {AcceptancePayrollMonths.Ym(month)} is not settled on this stack.");
        var copy = await HireAsync(s, "d", month.AddMonths(-1));
        var before = await ActiveProfileAsync(copy.EmployeeId);
        var grade = await HigherGradeAsync(s, before);
        var countsBefore = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        s.Before(new { employee = copy.EmployeeId, month = AcceptancePayrollMonths.Ym(month), effective = Iso(effective), before = new { before.GradeCode, before.Base }, target = grade.Code });

        var transfer = await TransferAsync(movements, "73d-transfer", copy.EmployeeId, before.Unit ?? copy.OrgUnitId, OtherUnit(before.Unit ?? copy.OrgUnitId), effective, grade.Code);
        var approval = await AcMov72ConflictGateTests.ApproveAsync(approver, "73d-approve", "TransferRequests", transfer);
        Assert.True(await StatusAsync(transfer) == "1|false", $"73d: the approval was refused: {approval.Alerts}");
        var saga = await ExecuteAsync(movements, "73d-execute", transfer);
        var effect = (await EffectAsync(transfer)).Split('|');
        var expectedStart = await ExpectedStartAsync(effective, copy.EmployeeId);
        var expectedBase = Math.Max(before.Base, grade.Base);
        var expectedPending = ExpectedPending(expectedBase - before.Base, effective, expectedStart);
        var version = await VersionOfAsync(effect[1]);
        var countsAfter = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        var linesInStretch = await Pay(
            "SELECT count(*)::text FROM \"SalaryLines\" l JOIN \"PayrollRuns\" r ON r.\"Id\" = l.\"PayrollRunId\" " +
            $"WHERE l.\"EmployeeId\"='{copy.EmployeeId:D}' AND r.\"PeriodStart\" <= '{Iso(expectedStart.AddDays(-1))}' AND r.\"PeriodEnd\" >= '{Iso(effective)}';");
        var report = await PayrollReportAsync(s, copy.EmployeeId);
        var reported = ReportedPending(report.Body, transfer);

        var checks = new
        {
            employee = copy.EmployeeId,
            saga,
            effect = string.Join('|', effect),
            version,
            expected = new { start = Iso(expectedStart), pending = Money(expectedPending), baseSalary = Money(expectedBase) },
            countsBefore,
            countsAfter,
            linesInStretch,
            report = report.Body,
            reported,
        };
        s.Checks(checks);
        Assert.StartsWith("Completed", saga, StringComparison.Ordinal);
        Assert.True(expectedStart > month, $"73d: the version would start in the settled month ({Iso(expectedStart)}).");
        Assert.Equal($"{Applied}|{effect[1]}|{Iso(expectedStart)}|{Money(expectedPending)}", string.Join('|', effect.Take(4)));
        Assert.StartsWith($"{SourceTransfer}|TransferRequest:{transfer:D}|2|{Iso(expectedStart)}|{Money(expectedBase)}|", version, StringComparison.Ordinal);
        Assert.Equal(countsBefore.Adjustments, countsAfter.Adjustments);
        Assert.Equal("0", linesInStretch);
        Assert.Equal(HttpStatusCode.OK, report.Status);
        Assert.Equal((AcMov72ConflictGateTests.Reference(transfer), expectedPending, Iso(effective), Iso(expectedStart.AddDays(-1))), reported);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov73e_the_free_financial_impact_is_gone_and_a_forged_amount_at_the_execution_changes_nothing()
    {
        var s = await StartAsync("73e", "Negative: the free financial impact's page and POST answer 404; amount fields forged into the execution change nothing", Movements, Approver);
        s.Steps("""
            1. a-movements: GET ui/hr-movements/TransferFinancialImpacts/Create → 404; POST to it (with the token of the impacts' read page)
               → 404; no row is added.
            2. A transfer of the class's hire with no target grade, approved; a-movements posts the execution with salaryChange=999999,
               allowanceChange=5000 and financialNotes added → the saga completes; the base and the grade are as they were (the rule's),
               no adjustment, and no financial impact row carries the forged amount (Payroll's row: the difference 0).
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        // Rows typed by hand (Origin 0), the only kind the free page wrote: Payroll's rows of the other scenarios may land meanwhile.
        var impactsBefore = await Mov("SELECT count(*)::text FROM \"TransferFinancialImpacts\" WHERE \"Origin\" = 0;");
        var getCreate = await movements.GetAsync("73e-get-create", "ui/hr-movements/TransferFinancialImpacts/Create");
        var postCreate = await movements.PostAsync("73e-post-create", "ui/hr-movements/TransferFinancialImpacts", "ui/hr-movements/TransferFinancialImpacts/Create",
            new Dictionary<string, string> { ["TransferRequestId"] = Guid.NewGuid().ToString("D"), ["EmployeeId"] = Guid.NewGuid().ToString("D"), ["SalaryChange"] = "999999" });
        var impactsAfterPost = await Mov("SELECT count(*)::text FROM \"TransferFinancialImpacts\" WHERE \"Origin\" = 0;");

        var copy = await HireAsync(s, "e", Today.AddDays(-45));
        var before = await ActiveProfileAsync(copy.EmployeeId);
        var countsBefore = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        var transfer = await TransferAsync(movements, "73e-transfer", copy.EmployeeId, before.Unit ?? copy.OrgUnitId, OtherUnit(before.Unit ?? copy.OrgUnitId), Today, null);
        var approval = await AcMov72ConflictGateTests.ApproveAsync(approver, "73e-approve", "TransferRequests", transfer);
        Assert.True(await StatusAsync(transfer) == "1|false", $"73e: the approval was refused: {approval.Alerts}");
        var saga = await ExecuteAsync(movements, "73e-execute-forged", transfer, new Dictionary<string, string>
        {
            ["salaryChange"] = "999999",
            ["allowanceChange"] = "5000",
            ["financialNotes"] = $"{Ac}e: مبلغ مزوّر",
        });
        var after = await ActiveProfileAsync(copy.EmployeeId);
        var countsAfter = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        var readModel = await ReadModelAsync(transfer, "Applied");
        var forged = await Mov($"SELECT count(*)::text FROM \"TransferFinancialImpacts\" WHERE \"TransferRequestId\"='{transfer:D}' AND (\"SalaryChange\" = 999999 OR \"AllowanceChange\" <> 0);");

        var checks = new
        {
            getCreate = (int)getCreate.Status,
            postCreate = (int)postCreate.Status,
            impactsBefore,
            impactsAfterPost,
            saga,
            before = new { before.GradeCode, before.Base },
            after = new { after.GradeCode, after.Base, after.Unit },
            countsBefore,
            countsAfter,
            readModel,
            forgedRows = forged,
        };
        s.Checks(checks);
        Assert.Equal((404, 404), (checks.getCreate, checks.postCreate));
        Assert.Equal(impactsBefore, impactsAfterPost);
        Assert.StartsWith("Completed", saga, StringComparison.Ordinal);
        Assert.Equal((before.GradeCode, before.Base), (after.GradeCode, after.Base));
        Assert.Equal(countsBefore.Adjustments, countsAfter.Adjustments);
        Assert.StartsWith($"Applied|{Money(before.Base)}|0.00|", readModel, StringComparison.Ordinal);
        Assert.Equal("0", forged);
        s.Recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AcMov73f_a_compensation_restores_the_pay_once_and_a_secondment_pays_nothing()
    {
        var s = await StartAsync("73f", "A compensation of an applied transfer restores the values before by one reverse change, once; a secondment activated pays nothing", Movements, Approver);
        s.Steps("""
            1. A transfer applied as in 73a (its own hire, a higher grade).
            2. On the broker, as the saga's compensation sends it: IExecuteTransferParty for Payroll with Compensate=true (a transfer cannot be
               cancelled from a page after its execution) → one change request with the source «تصحيح» (5) and the reference
               TransferRequest:{id}:compensate; the profile's grade, base and unit as before the transfer; the effect row compensated.
            3. Negative: the same compensation delivered again → no further version or change request.
            4. A secondment of the same employee, approved and activated → Payroll's effect row is «no change» with
               «لا أثر مالي حتى يُعتمد قانونياً», and no PayrollAdjustment of his.
            """);
        using var movements = await ScreenSession.OpenAsync(Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(Approver, s.Recorder);
        var (copy, before, transfer, saga) = await AppliedTransferAsync(s, "f", movements, approver, async p => (await HigherGradeAsync(s, p)).Code);
        Assert.StartsWith("Completed", saga, StringComparison.Ordinal);
        var applied = await ActiveProfileAsync(copy.EmployeeId);
        var countsApplied = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        s.Before(new { employee = copy.EmployeeId, before = new { before.GradeCode, before.Base, before.Unit }, applied = new { applied.GradeCode, applied.Base, applied.Unit }, countsApplied });

        var first = await PartyCommandAsync(transfer, compensate: true);
        await ConsumedAsync(first);
        var effect = await UntilAsync(() => EffectAsync(transfer), v => v.Split('|').ElementAtOrDefault(4) == Compensated.ToString(CultureInfo.InvariantCulture), MessageWindow);
        var reverse = await Pay(
            "SELECT COALESCE((SELECT r.\"Source\"::text || '|' || r.\"SourceReference\" FROM \"PayProfileChangeRequests\" r " +
            $"WHERE r.\"EmployeeId\"='{copy.EmployeeId:D}' AND r.\"SourceReference\" = 'TransferRequest:{transfer:D}:compensate'), '');");
        var restored = await ActiveProfileAsync(copy.EmployeeId);
        var countsCompensated = await CountsAsync(copy.EmployeeId, "TransferRequest:");
        var second = await PartyCommandAsync(transfer, compensate: true);
        await ConsumedAsync(second);
        var countsAgain = await CountsAsync(copy.EmployeeId, "TransferRequest:");

        // The same employee: a secondment after an executed transfer is allowed (PLAN-72).
        var seconded = copy;
        var secondmentAdjustments = (await CountsAsync(seconded.EmployeeId, "SecondmentRequest:")).Adjustments;
        var secondment = await AcMov72ConflictGateTests.SecondmentAsync(movements, "73f-secondment", seconded.EmployeeId, Today, Today.AddDays(30));
        await AcMov72ConflictGateTests.ApproveAsync(approver, "73f-approve-secondment", "SecondmentRequests", secondment);
        await movements.PostAsync("73f-activate", $"ui/hr-movements/SecondmentRequests/Details/{secondment:D}", $"ui/hr-movements/SecondmentRequests/Activate/{secondment:D}");
        var secondmentEffect = await EffectAsync(secondment);
        var secondmentReason = await Pay($"SELECT COALESCE((SELECT \"NoChangeReason\" FROM \"MovementPayEffects\" WHERE \"MovementRequestId\"='{secondment:D}'), '');");
        var secondmentAdjustmentsAfter = (await CountsAsync(seconded.EmployeeId, "SecondmentRequest:")).Adjustments;

        var checks = new
        {
            effect,
            reverse,
            restored = new { restored.GradeCode, restored.Base, restored.Unit, from = Iso(restored.From) },
            countsApplied,
            countsCompensated,
            countsAgain,
            secondment = new { effect = secondmentEffect, reason = secondmentReason, adjustmentsBefore = secondmentAdjustments, adjustmentsAfter = secondmentAdjustmentsAfter },
        };
        s.Checks(checks);
        Assert.Equal($"{SourceCorrection}|TransferRequest:{transfer:D}:compensate", reverse);
        Assert.Equal((before.GradeCode, before.Base, before.Unit), (restored.GradeCode, restored.Base, restored.Unit));
        Assert.Equal(applied.From, restored.From);
        Assert.Equal((countsApplied.Versions + 1, countsApplied.Requests + 1, countsApplied.Adjustments), countsCompensated);
        Assert.Equal(countsCompensated, countsAgain);
        Assert.StartsWith($"{NoChange}||", secondmentEffect, StringComparison.Ordinal);
        Assert.EndsWith("|1", secondmentEffect, StringComparison.Ordinal);
        Assert.Equal(SecondmentNoEffect, secondmentReason);
        Assert.Equal(secondmentAdjustments, secondmentAdjustmentsAfter);
        s.Recorder.WriteResult("Pass");
    }
}
