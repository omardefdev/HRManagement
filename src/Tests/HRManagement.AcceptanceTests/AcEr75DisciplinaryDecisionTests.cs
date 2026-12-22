using System.Collections.Concurrent;
using System.Net;
using HRManagement.E2E;
using HRManagement.MessageContracts.Events;
using MassTransit;
using static HRManagement.AcceptanceTests.DisciplineJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-ER-75 (PLAN-75) on the production-like stack, the applications on their roles under forced RLS: a governed disciplinary decision —
/// an inquiry closed by its investigator with the record before any decision, the chain by the penalty ending at the final authority, the
/// notification and the appeal's window before any effect, an appeal decided by an authority who took no part, no field from the client,
/// and an expedited execution with its reason. Every scenario hires its own employees, makes its own inquiries and decisions, and builds
/// every date from today; time passes only by the indexed fixture AC-ER-75-notification-aged on the class's own decisions.
/// </summary>
[Trait("Plan", "75")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcEr75DisciplinaryDecisionTests
{
    private const string Ac = "AC-ER-75";

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(240);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static Task<string> StepAsync(Guid instance) =>
        ScalarAsync("hr_core_db", $"SELECT \"CurrentStepLevel\" FROM \"WorkflowInstances\" WHERE \"Id\"='{instance:D}';");

    private static async Task<HttpStatusCode> ApiApproveAsync(Sep60Scenario s, string persona, Guid instance, int level, string step)
    {
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(AcceptanceHarness.RequirePersona(persona), Guid.NewGuid().ToString("D"));
        using var answer = await http.PostAsync($"api/hr-core/api/workflow-instances/{instance:D}/approve",
            new StringContent($$"""{"comments":"AC-ER-75","targetStepLevel":{{level}}}""", System.Text.Encoding.UTF8, "application/json"));
        s.Recorder.CaptureHttp(step, "POST", $"/api/hr-core/api/workflow-instances/{instance:D}/approve", (int)answer.StatusCode, await answer.Content.ReadAsStringAsync());
        return answer.StatusCode;
    }

    private static Task<long> DecisionsOfAsync(Guid employee) =>
        CountAsync("compliance_db", $"SELECT count(*) FROM \"DisciplinaryActions\" WHERE \"EmployeeId\"='{employee:D}';");

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task AcEr75a_A_warning_rests_on_a_closed_inquiry_and_its_approval_publishes_nothing()
    {
        var s = await StartAsync("75a",
            "AC-ER-75a: an inquiry assigned, closed by its investigator with the record; a warning on it approved by two people → awaiting " +
            "notification, nothing for payroll; negative: no inquiry, an open one, and another employee's are refused",
            Maker, Investigator, Reviewer, Approver, Custodian, Central);
        s.Steps("""
            1. central-a hires two employees for the class (HR.Core's Employees/Create).
            2. a-compliance opens an inquiry on the first, assigned to a-er-investigator's employee.
            3. Negative: a-compliance posts a warning with no inquiry, then with the open inquiry: both refused by the server
               («لا يُقدَّم قرار تأديبي بلا تحقيق مغلق بمحضر على الموظف نفسه»), no decision for the employee (psql).
            4. Negative: a-er-investigator closes the inquiry with no record: refused, the inquiry stays open (psql).
            5. a-file-custodian uploads the record; a-er-investigator closes the inquiry with it: Closed (psql).
            6. a-compliance makes a warning on it (submitted to DISCIPLINARY-APPROVAL); a-compliance-2 then a-management-approver approve it
               from the inbox → Approved, DecisionState 1 (awaiting notification), and after 15 s no payroll record (psql).
            7. Negative: a second decision on the second employee's closed inquiry is made and withdrawn to a draft; editing it to name the
               first employee's inquiry is refused, and its inquiry is unchanged (psql).
            """);
        var first = await HireAsync(s.Recorder, "a1");
        var second = await HireAsync(s.Recorder, "a2");
        var inquiry = await OpenInquiryAsync(s.Recorder, first, "a1");

        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        {
            var none = await maker.PostAsync("decision-no-inquiry", "ui/compliance/DisciplinaryActions/Create", "ui/compliance/DisciplinaryActions/Create",
                DecisionFields(null, Warning, "بلا تحقيق"));
            Assert.True(none.Says(NoClosedInquiry), $"No refusal without an inquiry: {none.Alerts}");
            var open = await maker.PostAsync("decision-open-inquiry", "ui/compliance/DisciplinaryActions/Create", "ui/compliance/DisciplinaryActions/Create",
                DecisionFields(inquiry, Warning, "تحقيق مفتوح"));
            Assert.True(open.Says(NoClosedInquiry), $"No refusal on an open inquiry: {open.Alerts}");
        }

        Assert.Equal(0, await DecisionsOfAsync(first));

        var noRecord = await CloseInquiryAsync(s.Recorder, inquiry, null, "a1-no-record");
        Assert.True(noRecord.Says("لا يُغلق التحقيق بلا محضر سماع الأقوال أو تنازل موثق"), $"No refusal without the record: {noRecord.Alerts}");
        Assert.NotEqual(InquiryClosed, await InquiryStatusAsync(inquiry));
        var record = await UploadAsync(s.Recorder, "record-a1");
        await CloseInquiryAsync(s.Recorder, inquiry, record, "a1");
        Assert.Equal(InquiryClosed, await InquiryStatusAsync(inquiry));

        var (action, instance) = await DecisionAsync(s.Recorder, inquiry, Warning, "a1");
        Assert.Equal("DISCIPLINARY-APPROVAL", await ScalarAsync("compliance_db", $"SELECT \"ApprovalWorkflowCode\" FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';"));
        await ApproveChainAsync(s.Recorder, action, instance, Reviewer, Approver);
        Assert.Equal(StateAwaitingNotification, await PollAsync(() => StateAsync(action), StateAwaitingNotification, Window));
        await Task.Delay(TimeSpan.FromSeconds(15));
        Assert.Equal(0, await PayrollRecordsAsync(action));
        Assert.Equal("none", await ScalarAsync("compliance_db", $"SELECT coalesce(\"OutcomePublishedAt\"::text, 'none') FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';"));

        // Another employee's inquiry, on a decision withdrawn to a draft.
        var other = await ClosedInquiryAsync(s.Recorder, second, "a2");
        var (draft, _) = await DecisionAsync(s.Recorder, other, Warning, "a2");
        string refusal;
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        {
            await maker.PostAsync("withdraw-a2", DecisionPage(draft), $"ui/compliance/DisciplinaryActions/Withdraw/{draft:D}",
                new Dictionary<string, string> { ["reason"] = "AC-ER-75a" });
            Assert.Equal(CrossServiceJourney.ActionDraft, await CrossServiceJourney.ActionStatusAsync(draft));
            var edited = await maker.PostAsync("edit-other-employee", $"ui/compliance/DisciplinaryActions/Edit/{draft:D}",
                $"ui/compliance/DisciplinaryActions/Edit/{draft:D}", DecisionFields(inquiry, Warning, "تحقيق موظف آخر"));
            refusal = edited.Alerts;
            Assert.True(edited.Says(NoClosedInquiry), $"No refusal for another employee's inquiry: {edited.Alerts}");
        }

        Assert.Equal(other.ToString("D"), await ScalarAsync("compliance_db", $"SELECT \"InquiryId\" FROM \"DisciplinaryActions\" WHERE \"Id\"='{draft:D}';"));

        s.Checks(new { first, second, inquiry, action, instance, decisionState = StateAwaitingNotification, payrollRecords = 0, draft, refusal });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task AcEr75b_A_suspension_takes_the_major_chain_and_the_final_authority_takes_its_last_step()
    {
        var s = await StartAsync("75b",
            "AC-ER-75b: a suspension takes DISCIPLINARY-APPROVAL-MAJOR and a-er-authority takes its last step in the inbox; negative: the " +
            "investigator cannot approve it, and a-management-approver cannot take the last step",
            Maker, Investigator, Reviewer, Approver, Authority, Custodian, Central);
        s.Steps("""
            1. An employee hired for the class; an inquiry closed by a-er-investigator with its record; a-compliance makes a suspension on it:
               its instance runs DISCIPLINARY-APPROVAL-MAJOR (compliance, hr-management-approver, er-decision-authority), the code stored on
               the decision (psql).
            2. a-compliance-2 approves step 1 from the inbox. Negative: a-er-investigator approves through the API: refused (403); the step
               stays 2.
            3. a-management-approver approves step 2. Negative: a-management-approver on step 3: refused; the step stays 3.
            4. a-er-authority approves step 3 from his inbox: the suspension is Approved, awaiting notification, and no payroll record (psql).
            """);
        var employee = await HireAsync(s.Recorder, "b");
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, "b");
        var (action, instance) = await DecisionAsync(s.Recorder, inquiry, Suspension, "b");
        var code = await ScalarAsync("hr_core_db",
            $"SELECT d.\"Code\" FROM \"WorkflowInstances\" i JOIN \"WorkflowDefinitions\" d ON d.\"Id\" = i.\"DefinitionId\" WHERE i.\"Id\"='{instance:D}';");
        Assert.Equal("DISCIPLINARY-APPROVAL-MAJOR", code);
        Assert.Equal(code, await ScalarAsync("compliance_db", $"SELECT \"ApprovalWorkflowCode\" FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';"));

        await CustodyJourney.ApproveFromInboxAsync(Reviewer, instance, s.Recorder);
        Assert.Equal("2", await StepAsync(instance));
        var investigator = await ApiApproveAsync(s, Investigator, instance, 2, "investigator-approve-negative");
        Assert.True((int)investigator is 401 or 403, $"The investigator's approval answered {(int)investigator}.");
        Assert.Equal("2", await StepAsync(instance));

        await CustodyJourney.ApproveFromInboxAsync(Approver, instance, s.Recorder);
        Assert.Equal("3", await StepAsync(instance));
        var management = await ApiApproveAsync(s, Approver, instance, 3, "management-last-step-negative");
        Assert.True((int)management is 400 or 403, $"The management approver's last step answered {(int)management}.");
        Assert.Equal("3", await StepAsync(instance));

        await CustodyJourney.ApproveFromInboxAsync(Authority, instance, s.Recorder);
        Assert.Equal(CrossServiceJourney.ActionApproved,
            await CustodyJourney.PollAsync(() => CrossServiceJourney.ActionStatusAsync(action), CrossServiceJourney.ActionApproved, Window));
        Assert.Equal(StateAwaitingNotification, await PollAsync(() => StateAsync(action), StateAwaitingNotification, Window));
        await Task.Delay(TimeSpan.FromSeconds(15));
        Assert.Equal(0, await PayrollRecordsAsync(action));

        s.Checks(new { employee, inquiry, action, instance, code, investigatorAnswer = (int)investigator, managementAnswer = (int)management, payrollRecords = 0 });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task AcEr75c_A_notified_decision_becomes_final_after_its_window_and_its_effect_reaches_payroll_once()
    {
        var s = await StartAsync("75c",
            "AC-ER-75c: a notification with the acknowledgement and its document → notified, the deadline on the page; the window aged by the " +
            "indexed fixture; the job's next pass → final, and payroll holds exactly one line — still one after two more passes; negative: a " +
            "refusal recorded with one witness is refused",
            Maker, Investigator, Reviewer, Approver, Custodian, Central);
        s.Steps("""
            1. An employee hired for the class; an inquiry closed with its record; a warning on it approved by a-compliance-2 and
               a-management-approver: awaiting notification.
            2. Negative: a-compliance records a refusal to receive with one witness: refused («الامتناع عن الاستلام يُسجَّل بشاهدين»), the
               decision still awaiting notification (psql).
            3. a-compliance records the notification today, acknowledged, with its document (uploaded by a-file-custodian): Notified; the
               stored deadline is today + 15 and the page shows it with «مؤقتة حتى اعتماد الكتالوج القانوني» (psql, page).
            4. The fixture AC-ER-75-notification-aged moves the notification and the deadline back by 16 days (its name and hash in evidence).
            5. Within 240 s the finality job (every minute on this stack) makes it Final, and Payroll holds exactly one record for it; 130 s
               later (two more passes) still one (psql).
            """);
        var employee = await HireAsync(s.Recorder, "c");
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, "c");
        var (action, instance) = await DecisionAsync(s.Recorder, inquiry, Warning, "c");
        await ApproveChainAsync(s.Recorder, action, instance, Reviewer, Approver);
        Assert.Equal(StateAwaitingNotification, await PollAsync(() => StateAsync(action), StateAwaitingNotification, Window));

        var document = await UploadAsync(s.Recorder, "notification-c");
        var oneWitness = await NotifyAsync(s.Recorder, action, document, "c-one-witness", refused: true, witnessOne: "سامر الحسن");
        Assert.True(oneWitness.Says("الامتناع عن الاستلام يُسجَّل بشاهدين"), $"No refusal with one witness: {oneWitness.Alerts}");
        Assert.Equal(StateAwaitingNotification, await StateAsync(action));

        var notified = await NotifyAsync(s.Recorder, action, document, "c");
        Assert.Equal(StateNotified, await StateAsync(action));
        var deadline = await ScalarAsync("compliance_db", $"SELECT \"AppealDeadline\"::text FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';");
        Assert.Equal(Iso(Today().AddDays(15)), deadline);
        Assert.True(notified.Says("مؤقتة حتى اعتماد الكتالوج القانوني"), "The page does not mark the deadline provisional.");
        Assert.True(notified.Html.Contains($"data-appeal-deadline=\"{deadline}\"", StringComparison.Ordinal), "The page does not show the deadline.");

        var fixture = await AgeNotificationAsync(s.Recorder, action);
        Assert.Equal(StateFinal, await PollAsync(() => StateAsync(action), StateFinal, Window));
        Assert.Equal(1, await PollAsync(() => PayrollRecordsAsync(action), 1, Window));
        await Task.Delay(TimeSpan.FromSeconds(130));
        Assert.Equal(1, await PayrollRecordsAsync(action));
        Assert.Equal(StateFinal, await StateAsync(action));

        s.Checks(new { employee, inquiry, action, instance, deadline, fixture, decisionState = StateFinal, payrollRecords = 1 });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task AcEr75d_An_appeal_inside_the_window_is_decided_by_an_authority_who_took_no_part()
    {
        var s = await StartAsync("75d",
            "AC-ER-75d: an appeal inside the window on a warning; a-er-authority, who took no part, revokes it → annulled, " +
            "IDisciplinaryAppealDecided staged once, nothing in payroll; negative: an appeal on an aged decision is refused as late, and " +
            "a-er-authority's decision of an appeal on a suspension he approved is refused",
            Maker, Investigator, Reviewer, Approver, Authority, Custodian, Central);
        s.Steps("""
            1. A warning on its own employee and closed inquiry, approved by a-compliance-2 and a-management-approver, notified today.
            2. a-compliance records the employee's appeal: Appealed (psql). The finality job leaves it alone.
            3. a-er-authority revokes it on his appeal page: Annulled (psql); a temporary queue bound before the decision receives
               IDisciplinaryAppealDecided for it exactly once (Revoked, no effect published), and payroll has no record after 15 s.
            4. Negative: a second warning, notified, aged by the fixture AC-ER-75-notification-aged: its appeal is refused
               («انقضت مهلة الاستئناف»).
            5. Negative: a suspension approved by its chain (a-er-authority took the last step), notified and appealed: a-er-authority's
               decision is refused («لا يبتّ في الاستئناف من شارك في القرار»); it stays Appealed (psql).
            """);
        var employee = await HireAsync(s.Recorder, "d1");
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, "d1");
        var (action, instance) = await DecisionAsync(s.Recorder, inquiry, Warning, "d1");
        await ApproveChainAsync(s.Recorder, action, instance, Reviewer, Approver);
        await NotifyAsync(s.Recorder, action, await UploadAsync(s.Recorder, "notification-d1"), "d1");
        Assert.Equal(StateNotified, await StateAsync(action));
        var appealed = await AppealAsync(s.Recorder, action, "d1");
        Assert.Equal(StateAppealed, await StateAsync(action));

        var received = new ConcurrentBag<(Guid Action, string Outcome, bool Effect)>();
        var (bus, provider) = await AcceptanceMessagingHelper.ConnectBusAsync();
        try
        {
            var handle = bus.ConnectReceiveEndpoint(new TemporaryEndpointDefinition(), null, e =>
                e.Handler<IDisciplinaryAppealDecided>(ctx =>
                {
                    received.Add((ctx.Message.ActionId, ctx.Message.Outcome, ctx.Message.EffectPublished));
                    return Task.CompletedTask;
                }));
            await handle.Ready;

            var revoked = await DecideAppealAsync(s.Recorder, Authority, action, Revoked, "d1");
            Assert.Equal(StateAnnulled, await PollAsync(() => StateAsync(action), StateAnnulled, TimeSpan.FromSeconds(30)));
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
            while (!received.Any(m => m.Action == action) && DateTime.UtcNow < deadline)
                await Task.Delay(TimeSpan.FromSeconds(2));
            await Task.Delay(TimeSpan.FromSeconds(15));
            Assert.True(received.Count(m => m.Action == action) == 1, $"IDisciplinaryAppealDecided for {action}: {received.Count(m => m.Action == action)} message(s). {revoked.Alerts}");
        }
        finally
        {
            await bus.StopAsync();
            if (provider is IAsyncDisposable disposable)
                await disposable.DisposeAsync();
        }

        var message = received.Single(m => m.Action == action);
        Assert.Equal(("Revoked", false), (message.Outcome, message.Effect));
        Assert.Equal(0, await PayrollRecordsAsync(action));

        // Late: a notified warning aged past its window.
        var lateEmployee = await HireAsync(s.Recorder, "d2");
        var lateInquiry = await ClosedInquiryAsync(s.Recorder, lateEmployee, "d2");
        var (late, lateInstance) = await DecisionAsync(s.Recorder, lateInquiry, Warning, "d2");
        await ApproveChainAsync(s.Recorder, late, lateInstance, Reviewer, Approver);
        await NotifyAsync(s.Recorder, late, await UploadAsync(s.Recorder, "notification-d2"), "d2");
        Assert.Equal(StateNotified, await StateAsync(late));
        var fixture = await AgeNotificationAsync(s.Recorder, late);
        var lateAppeal = await AppealAsync(s.Recorder, late, "d2-late");
        Assert.True(lateAppeal.Says("انقضت مهلة الاستئناف"), $"No refusal of a late appeal: {lateAppeal.Alerts}");
        Assert.Equal(0, await CountAsync("compliance_db", $"SELECT count(*) FROM \"DisciplinaryAppeals\" WHERE \"DisciplinaryActionId\"='{late:D}';"));

        // A participant: the authority approved the suspension's last step.
        var ownEmployee = await HireAsync(s.Recorder, "d3");
        var ownInquiry = await ClosedInquiryAsync(s.Recorder, ownEmployee, "d3");
        var (own, ownInstance) = await DecisionAsync(s.Recorder, ownInquiry, Suspension, "d3");
        await ApproveChainAsync(s.Recorder, own, ownInstance, Reviewer, Approver, Authority);
        await NotifyAsync(s.Recorder, own, await UploadAsync(s.Recorder, "notification-d3"), "d3");
        await AppealAsync(s.Recorder, own, "d3");
        Assert.Equal(StateAppealed, await StateAsync(own));
        var refused = await DecideAppealAsync(s.Recorder, Authority, own, Upheld, "d3-participant");
        Assert.True(refused.Says("لا يبتّ في الاستئناف من شارك في القرار"), $"No refusal of a participant: {refused.Alerts}");
        Assert.Equal(StateAppealed, await StateAsync(own));

        s.Checks(new
        {
            action,
            instance,
            appealedAlerts = appealed.Alerts,
            decisionState = StateAnnulled,
            appealDecidedMessages = 1,
            payrollRecords = 0,
            late,
            fixture,
            own,
            ownState = StateAppealed
        });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task AcEr75e_No_id_status_state_or_assignment_comes_from_the_client()
    {
        var s = await StartAsync("75e",
            "AC-ER-75e (negative): a decision posted with an id, AppealStatus, ApprovalStatus and DecisionState stores none of them; a complaint " +
            "posted with AssignedTo, Resolution and ReporterProtectedId stores none of them",
            Maker, Investigator, Custodian, Central);
        s.Steps("""
            1. An employee hired for the class, an inquiry closed with its record.
            2. a-compliance posts DisciplinaryActions/Create with the inquiry and also Id, AppealStatus=2, ApprovalStatus=2 (Approved),
               DecisionState=4 (Final) and EmployeeId of another employee: the decision exists with a new id, the inquiry's employee,
               AppealStatus 0, PendingApproval (its own submission), DecisionState 0 (psql). It is withdrawn to a draft afterwards.
            3. a-compliance posts Complaints/Create with AssignedTo, Resolution and ReporterProtectedId: the complaint is Open with none of the
               three stored (psql).
            """);
        var employee = await HireAsync(s.Recorder, "e");
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, "e");
        var forgedId = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        var marker = $"AC-ER-75e-{Guid.NewGuid():N}"[..20];
        Guid action;
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        {
            var fields = DecisionFields(inquiry, Warning, "حقول مزورة");
            fields["Id"] = forgedId.ToString("D");
            fields["AppealStatus"] = "2";
            fields["ApprovalStatus"] = "2";
            fields["DecisionState"] = "4";
            fields["EmployeeId"] = stranger.ToString("D");
            fields["OutcomePublishedAt"] = DateTime.UtcNow.ToString("o");
            await maker.PostAsync("decision-forged", "ui/compliance/DisciplinaryActions/Create", "ui/compliance/DisciplinaryActions/Create", fields);
            var row = (await ScalarAsync("compliance_db",
                $"SELECT \"Id\" || '|' || \"EmployeeId\" || '|' || \"AppealStatus\" || '|' || \"ApprovalStatus\" || '|' || \"DecisionState\" || '|' || coalesce(\"OutcomePublishedAt\"::text, 'none') FROM \"DisciplinaryActions\" WHERE \"InquiryId\"='{inquiry:D}';")).Split('|');
            action = Guid.Parse(row[0]);
            Assert.NotEqual(forgedId, action);
            Assert.Equal((employee.ToString("D"), "0", "1", "0", "none"), (row[1], row[2], row[3], row[4], row[5]));
            Assert.Equal(0, await CountAsync("compliance_db", $"SELECT count(*) FROM \"DisciplinaryActions\" WHERE \"Id\"='{forgedId:D}' OR \"EmployeeId\"='{stranger:D}';"));
            await maker.PostAsync("withdraw-e", DecisionPage(action), $"ui/compliance/DisciplinaryActions/Withdraw/{action:D}",
                new Dictionary<string, string> { ["reason"] = "AC-ER-75e" });

            await maker.PostAsync("complaint-forged", "ui/compliance/Complaints/Create", "ui/compliance/Complaints/Create", new Dictionary<string, string>
            {
                ["FiledBy"] = "موظف اختبار",
                ["Subject"] = marker,
                ["Description"] = "شكوى بحقول مزورة",
                ["FiledAt"] = DamascusClock.Input(DateTime.UtcNow),
                ["AssignedTo"] = Guid.NewGuid().ToString("D"),
                ["Resolution"] = "حُلّت مسبقاً",
                ["ReporterProtectedId"] = Guid.NewGuid().ToString("D"),
                ["Status"] = "3"
            });
        }

        var complaint = (await ScalarAsync("compliance_db",
            $"SELECT \"Status\" || '|' || coalesce(\"AssignedTo\"::text, 'none') || '|' || coalesce(\"Resolution\", 'none') || '|' || coalesce(\"ReporterProtectedId\"::text, 'none') FROM \"Complaints\" WHERE \"Subject\"='{marker}';")).Split('|');
        Assert.Equal(("0", "none", "none", "none"), (complaint[0], complaint[1], complaint[2], complaint[3]));

        s.Checks(new { employee, inquiry, action, forgedId, decision = "new id, the inquiry's employee, AppealStatus 0, PendingApproval, DecisionState 0", complaint });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task AcEr75f_An_expedited_suspension_is_executed_at_its_approval_once_and_can_still_be_notified_and_appealed()
    {
        var s = await StartAsync("75f",
            "AC-ER-75f: a suspension with an expedited execution and its reason → the effect at the approval, once; then its notification and " +
            "an appeal are still possible; negative: expedited with no reason is refused",
            Maker, Investigator, Reviewer, Approver, Authority, Custodian, Central);
        s.Steps("""
            1. An employee hired for the class, an inquiry closed with its record.
            2. Negative: a-compliance asks for an expedited suspension with no reason: refused («التنفيذ المعجّل يحتاج سبباً»), no decision.
            3. The suspension with its reason: the approvers see it among the request's facts; the chain approves it (a-compliance-2,
               a-management-approver, a-er-authority): Approved, awaiting notification, and payroll holds exactly one record within 240 s
               (psql).
            4. a-compliance records its notification and the employee's appeal: Notified, then Appealed; payroll still one record (psql).
            """);
        var employee = await HireAsync(s.Recorder, "f");
        var inquiry = await ClosedInquiryAsync(s.Recorder, employee, "f");
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        {
            var noReason = await maker.PostAsync("expedited-no-reason", "ui/compliance/DisciplinaryActions/Create", "ui/compliance/DisciplinaryActions/Create",
                DecisionFields(inquiry, Suspension, "معجّل بلا سبب", expedited: true));
            Assert.True(noReason.Says("التنفيذ المعجّل يحتاج سبباً"), $"No refusal of an expedited execution without a reason: {noReason.Alerts}");
        }

        Assert.Equal(0, await DecisionsOfAsync(employee));
        const string reason = "خطر جسيم على سلامة العمل أثناء التحقيق";
        var (action, instance) = await DecisionAsync(s.Recorder, inquiry, Suspension, "f", expedited: true, reason: reason);
        // The reason is among the request's facts every approver sees (the facts are stored as JSON with their keys).
        Assert.Equal("true", await ScalarAsync("hr_core_db",
            $"SELECT (coalesce(\"ContextJson\", '') LIKE '%expeditedReason%')::text FROM \"WorkflowInstances\" WHERE \"Id\"='{instance:D}';"));
        await ApproveChainAsync(s.Recorder, action, instance, Reviewer, Approver, Authority);
        Assert.Equal(StateAwaitingNotification, await PollAsync(() => StateAsync(action), StateAwaitingNotification, Window));
        Assert.Equal(1, await PollAsync(() => PayrollRecordsAsync(action), 1, Window));

        await NotifyAsync(s.Recorder, action, await UploadAsync(s.Recorder, "notification-f"), "f");
        Assert.Equal(StateNotified, await StateAsync(action));
        await AppealAsync(s.Recorder, action, "f");
        Assert.Equal(StateAppealed, await StateAsync(action));
        await Task.Delay(TimeSpan.FromSeconds(15));
        Assert.Equal(1, await PayrollRecordsAsync(action));

        s.Checks(new { employee, inquiry, action, instance, reason, payrollRecords = 1, decisionState = StateAppealed });
        s.Recorder.WriteResult("Pass");
    }
}
