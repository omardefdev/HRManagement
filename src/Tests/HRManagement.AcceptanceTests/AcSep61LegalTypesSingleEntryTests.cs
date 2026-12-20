using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.E2E;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.SeparationJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-SEP-61a..h (PLAN-61, P-11) on the production-like profile: one catalog of separation types per service regime, and one entry to
/// ending a service. Each scenario takes its own copies of the leaver templates (<c>a-leaver</c> law50, <c>a-leaver-53</c> law53), or the
/// persona <c>a-disciplined</c> (e, h), relies on no other, ends every instance it starts, cancels every record it opens, cancels its
/// payroll run, and leaves <c>a-disciplined</c>'s pay profile active: the class runs first, last or twice on one stack. psql reads; it
/// writes only through the class's two named allowances — the payroll classes' regime precondition before e's calculation, and h's
/// legacy deactivation (<see cref="AcceptanceLegacyDeactivation"/>) — and the fixture's own two.
/// </summary>
[Trait("Plan", "61")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class AcSep61LegalTypesSingleEntryTests
{
    private const string Ac = "AC-SEP-61";
    private const string Law50 = AcceptanceLeaverFixture.TemplatePersona;
    private const string Law53 = AcceptanceLeaverFixture.Law53Template;
    private const string Disciplined = "a-disciplined";
    private const string Compliance2 = "a-compliance-2";
    private const string Health = "a-health";
    private const string Clinician = "a-clinician";
    private const string PayrollApprover = "payroll-approver";
    private const string PayrollProcessor = "payroll-processor";
    private const string CreatePage = "ui/hr-contracts/SeparationRecords/Create";
    private const string HealthDb = "hr_health_db";
    private const string ComplianceDb = "compliance_db";
    private static readonly string TenantA = AcceptanceSeedIds.AgencyAId.ToString("D");
    private static readonly TimeSpan InboundWindow = TimeSpan.FromSeconds(30);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [Law50, Law53, Disciplined], key, scenario, personas);

    private static Dictionary<string, string> Fields(LeaverCopy copy, string type, DateOnly effective, IDictionary<string, string>? extra = null)
    {
        var fields = RecordFields(copy.EmployeeId, copy.FormContract, type, effective, $"{Ac} {copy.Label}");
        foreach (var (key, value) in extra ?? new Dictionary<string, string>())
            fields[key] = value;
        return fields;
    }

    /// <summary>The maker's record on <c>SeparationRecords/Create</c>; tracked for the cleanup from its creation.</summary>
    private static async Task<Guid> CreateWithAsync(ScreenSession maker, LeaverCopy copy, string type, DateOnly effective, string step,
        ICollection<Guid> track, IDictionary<string, string>? extra = null)
    {
        var page = await maker.PostAsync(step, CreatePage, CreatePage, Fields(copy, type, effective, extra));
        var id = await OpenRecordOfAsync(copy.EmployeeId);
        Assert.True(id is not null, $"{step}: no record for {copy.Label}: {(int)page.Status} {page.Alerts} {ValidationErrors(page.Html)}");
        track.Add(id!.Value);
        return id.Value;
    }

    private static Task<long> TransactionsOfAsync(Guid employee) =>
        CountAsync(Contracts, $"SELECT count(*) FROM \"ServiceTransactions\" WHERE \"EmployeeId\"='{employee:D}' AND \"TransactionType\"='Separation';");

    private static Task<string> EmployeeStatusAsync(Guid employee) =>
        ReadAsync(Core, $"SELECT \"CurrentStatus\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}';");

    private static Task<string> RecordAsync(Guid record) =>
        ReadAsync(Contracts,
            "SELECT \"SeparationType\" || '|' || \"Status\" || '|' || \"SourceKind\" || '|' || COALESCE(\"SourceEntityId\"::text,'') || '|' || " +
            "COALESCE(\"SourceReference\",'') || '|' || COALESCE(\"EvidenceReference\",'') || '|' || COALESCE(\"EvidenceDate\"::text,'') || '|' || " +
            "COALESCE(\"NoticeExceptionReason\",'') || '|' || COALESCE(\"LegalRuleStatus\",'') " +
            $"FROM \"SeparationRecords\" WHERE \"Id\"='{record:D}';");

    private static async Task<bool> PollAsync(Func<Task<bool>> condition, TimeSpan window)
    {
        var deadline = DateTime.UtcNow + window;
        do
        {
            if (await condition())
                return true;
            await Task.Delay(TimeSpan.FromSeconds(1));
        } while (DateTime.UtcNow < deadline);
        return await condition();
    }

    /// <summary>The notice is judged on Damascus's date at the creation: a boundary test keeps a few minutes away from its midnight.</summary>
    private static async Task AwayFromDamascusMidnightAsync()
    {
        var local = DateTime.UtcNow.AddHours(3);
        var toMidnight = local.Date.AddDays(1) - local;
        if (toMidnight < TimeSpan.FromMinutes(3))
            await Task.Delay(toMidnight + TimeSpan.FromSeconds(30));
    }

    /// <summary><c>separation_inbound_rejected_total</c> on hr-contracts-web's /metrics, summed over the series of <paramref name="source"/>.</summary>
    private static async Task<double> RejectedAsync(string source, string? reason = null)
    {
        var container = await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync("hr-contracts-web");
        var (code, output) = await AcceptanceMessagingHelper.RunProcessAsync("docker", "exec", container, "sh", "-c",
            "curl -s http://localhost:8080/metrics || wget -qO- http://localhost:8080/metrics");
        Assert.True(code == 0, $"hr-contracts-web's /metrics: exit {code}");
        double total = 0;
        foreach (var line in output.Split('\n'))
        {
            if (!line.StartsWith("separation_inbound_rejected_total", StringComparison.Ordinal)
                || !line.Contains($"source=\"{source}\"", StringComparison.Ordinal)
                || (reason is not null && !line.Contains($"reason=\"{reason}\"", StringComparison.Ordinal)))
                continue;
            // «name{labels} value timestamp»: the value is the first token after the labels (the exporter writes a timestamp after it).
            total += double.Parse(line[(line.LastIndexOf('}') + 1)..].Trim().Split(' ')[0], CultureInfo.InvariantCulture);
        }

        return total;
    }

    /// <summary>The fields of the first form whose action contains <paramref name="action"/>, as the page renders them (inputs, selects, textareas).</summary>
    internal static Dictionary<string, string> RenderedFields(string html, string action)
    {
        var form = Regex.Matches(html, @"<form\b[^>]*>.*?</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase)
            .FirstOrDefault(f => Regex.Match(f.Value, @"<form\b[^>]*>", RegexOptions.IgnoreCase).Value.Contains(action, StringComparison.OrdinalIgnoreCase));
        Assert.True(form is not null, $"No form posting to {action}.");
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match input in Regex.Matches(form!.Value, @"<input\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var name = Regex.Match(input.Value, @"\sname=""([^""]+)""");
            var type = Regex.Match(input.Value, @"\stype=""([^""]+)""").Groups[1].Value.ToLowerInvariant();
            if (!name.Success || type is "submit" or "button" or "file" || name.Groups[1].Value == "__RequestVerificationToken")
                continue;
            if (type is "checkbox" or "radio" && !input.Value.Contains("checked", StringComparison.OrdinalIgnoreCase))
                continue;
            fields[name.Groups[1].Value] = Regex.Match(input.Value, @"\svalue=""([^""]*)""").Groups[1].Value;
        }

        foreach (Match select in Regex.Matches(form.Value, @"<select\b[^>]*>.*?</select>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            var name = Regex.Match(select.Value, @"\sname=""([^""]+)""");
            if (!name.Success)
                continue;
            var options = Regex.Matches(select.Value, @"<option\b[^>]*>", RegexOptions.IgnoreCase);
            var chosen = options.FirstOrDefault(o => o.Value.Contains("selected", StringComparison.OrdinalIgnoreCase)) ?? options.FirstOrDefault();
            fields[name.Groups[1].Value] = chosen is null ? "" : Regex.Match(chosen.Value, @"\svalue=""([^""]*)""").Groups[1].Value;
        }

        foreach (Match area in Regex.Matches(form.Value, @"<textarea\b[^>]*>(.*?)</textarea>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            var name = Regex.Match(area.Value, @"\sname=""([^""]+)""");
            if (name.Success)
                fields[name.Groups[1].Value] = area.Groups[1].Value;
        }

        return fields;
    }

    // ------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac61a_A_death_with_its_certificate_is_submitted_and_one_without_its_number_is_refused_at_the_submission()
    {
        var s = await StartAsync("61a",
            "AC-SEP-61a: a Death with the certificate's number and date (the effective date) → Draft → submitted to SEPARATION-APPROVAL; " +
            "negative: a Death without the number is refused at its submission and stays Draft",
            Maker, CoreStep);
        s.Steps("""
            1. Fixture: two copies of the law50 leaver template.
            2. Negative: a-contracts-maker creates a Death for copy 1 with the death's date and no certificate number → Draft; his submission is
               refused («رقم شهادة الوفاة وتاريخها مطلوبان عند التقديم.») and the record stays Draft, with no instance.
            3. He creates a Death for copy 2 with the certificate's number and date, effective that date (today in Damascus) → Draft, its rule
               ApprovedInterim; he submits it → PendingApproval with an instance of SEPARATION-APPROVAL (a death takes the standard chain).
            4. Cleanup: both records cancelled with a reason (the pending one withdrawn first); the templates unchanged.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50);
        var bare = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        var certified = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        var created = new List<Guid>();
        List<string> leftovers;
        object checks;
        try
        {
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            var died = TodayInDamascus();
            var noNumber = await CreateWithAsync(maker, bare, "Death", died, "create-without-number", created,
                new Dictionary<string, string> { ["EvidenceDate"] = Iso(died) });
            var refused = await maker.PostRenderedAsync("submit-without-number", Details(noNumber), "submit");
            var afterRefusal = await StateAsync(noNumber);
            Assert.Equal(("Draft", (Guid?)null), afterRefusal);
            Assert.True(refused.Says("رقم شهادة الوفاة وتاريخها مطلوبان عند التقديم."), refused.Alerts);

            const string certificate = "شهادة وفاة رقم س-2026-خمسة";
            var record = await CreateWithAsync(maker, certified, "Death", died, "create-death", created,
                new Dictionary<string, string> { ["EvidenceReference"] = certificate, ["EvidenceDate"] = Iso(died) });
            var row = (await RecordAsync(record)).Split('|');
            Assert.Equal(("Death", "Draft", certificate, Iso(died), "ApprovedInterim"), (row[0], row[1], row[5], row[6], row[8]));
            s.Before(new { bare = bare.Label, certified = certified.Label, noNumber, record, died = Iso(died) });

            var instance = await SubmitAsync(maker, record);
            var pending = await InstanceAsync(instance);
            Assert.Equal((StandardCode, 1), (pending.Code, pending.Step));
            checks = new
            {
                negative = new { record = noNumber, status = afterRefusal.Status, alert = refused.Alerts },
                death = new { record, type = row[0], evidenceReference = row[5], evidenceDate = row[6], legalRuleStatus = row[8] },
                instance,
                workflowCode = pending.Code
            };
        }
        finally
        {
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50));
        await s.AuditAsync(created.Select(c => (Guid?)c).ToArray());
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac61b_Contract_end_is_a_law53_type_and_is_refused_for_law50_before_any_record()
    {
        var s = await StartAsync("61b",
            "AC-SEP-61b: an EndOfContract for a law53 copy is created (ApprovedInterim); negative: for a law50 copy it is refused at the " +
            "creation with the regime's message, no record, no transaction, the contract still Pending",
            Maker);
        s.Steps("""
            1. Fixture: a copy of a-leaver-53 (its own record classified law53, no contract) and a copy of a-leaver (law50, a Pending contract).
            2. a-contracts-maker creates an EndOfContract for the law53 copy → Draft, its rule ApprovedInterim.
            3. Negative: he creates an EndOfContract for the law50 copy → refused on the form with «نوع الإنهاء (انتهاء عقد) غير مسموح لنظام
               الخدمة (القانون الأساسي للعاملين في الدولة).»; no separation record and no separation transaction for him; his contract Pending.
            4. Cleanup: the law53 record cancelled with a reason; both templates unchanged.
            """);
        var template50 = await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50);
        var template53 = await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law53);
        var law53 = await AcceptanceLeaverFixture.CreateAsync(Law53, s.Recorder, Ac);
        var law50 = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        var created = new List<Guid>();
        List<string> leftovers;
        object checks;
        try
        {
            Assert.False(law53.HasContract);
            Assert.Equal("law53", await ReadAsync(Core,
                $"SELECT COALESCE(\"LegalRegimeId\",'') FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{law53.EmployeeId:D}' AND \"EndDate\" IS NULL;"));
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            var effective = TodayInDamascus().AddDays(10);
            var record = await CreateWithAsync(maker, law53, "EndOfContract", effective, "create-law53", created);
            var row = (await RecordAsync(record)).Split('|');
            Assert.Equal(("EndOfContract", "Draft", "ApprovedInterim"), (row[0], row[1], row[8]));

            var contractBefore = await ContractAsync(law50.ContractId);
            var refused = await maker.PostAsync("create-law50", CreatePage, CreatePage, Fields(law50, "EndOfContract", effective));
            const string message = "نوع الإنهاء (انتهاء عقد) غير مسموح لنظام الخدمة (القانون الأساسي للعاملين في الدولة).";
            Assert.True(refused.Says(message), $"{(int)refused.Status} {ValidationErrors(refused.Html)}");
            Assert.Equal(0, await RecordsOfAsync(law50.EmployeeId));
            Assert.Equal(0, await TransactionsOfAsync(law50.EmployeeId));
            var contractAfter = await ContractAsync(law50.ContractId);
            Assert.Equal(contractBefore, contractAfter);
            Assert.StartsWith("Pending", contractAfter, StringComparison.Ordinal);
            s.Before(new { law53 = law53.Label, law50 = law50.Label, contractBefore });
            checks = new
            {
                law53 = new { record, type = row[0], status = row[1], legalRuleStatus = row[8] },
                law50 = new { refusal = message, records = 0, transactions = 0, contract = contractAfter }
            };
        }
        finally
        {
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
        }

        Assert.Empty(leftovers);
        Assert.Equal(template50, await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50));
        Assert.Equal(template53, await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law53));
        await s.AuditAsync(created.Select(c => (Guid?)c).ToArray());
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac61c_A_resignation_takes_its_notice_and_a_shorter_one_needs_a_reason_and_the_sensitive_chain()
    {
        var s = await StartAsync("61c",
            "AC-SEP-61c: a Resignation effective exactly 30 days ahead (Damascus) → standard chain; negative: 5 days ahead without a reason " +
            "→ refused at the creation; with a reason of 20 characters or more → SEPARATION-APPROVAL-SENSITIVE, compliance among its steps",
            Maker);
        s.Steps("""
            1. Fixture: two law50 copies. Away from Damascus's midnight (the notice is judged on its date at the creation).
            2. a-contracts-maker creates a Resignation for copy 1 effective today + 30 days in Damascus (the boundary), with its letter's
               reference → Draft; he submits it → SEPARATION-APPROVAL.
            3. Negative: a Resignation for copy 2 effective today + 5 days without a reason → refused on the form, no record. With a reason of
               20 characters or more → Draft with the reason kept; submitted → SEPARATION-APPROVAL-SENSITIVE, whose steps include compliance.
            4. Cleanup: both records withdrawn and cancelled with a reason.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50);
        var onTime = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        var early = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        var created = new List<Guid>();
        List<string> leftovers;
        object checks;
        try
        {
            await AwayFromDamascusMidnightAsync();
            using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
            var today = TodayInDamascus();
            var boundary = await CreateWithAsync(maker, onTime, "Resignation", today.AddDays(30), "create-boundary", created);
            var standard = await InstanceAsync(await SubmitAsync(maker, boundary, "submit-boundary"));
            Assert.Equal(StandardCode, standard.Code);

            var refused = await maker.PostAsync("create-early", CreatePage, CreatePage, Fields(early, "Resignation", today.AddDays(5)));
            Assert.True(refused.Says("مهلة الإشعار لنوع الإنهاء (استقالة) 30 يوماً"), $"{(int)refused.Status} {ValidationErrors(refused.Html)}");
            Assert.Equal(0, await RecordsOfAsync(early.EmployeeId));

            const string reason = "ظرف عائلي طارئ موثق بكتاب رسمي من الجهة";
            var shortened = await CreateWithAsync(maker, early, "Resignation", today.AddDays(5), "create-early-with-reason", created,
                new Dictionary<string, string> { ["NoticeExceptionReason"] = reason });
            Assert.Equal(reason, (await RecordAsync(shortened)).Split('|')[7]);
            var sensitiveInstance = await SubmitAsync(maker, shortened, "submit-early");
            var sensitive = await InstanceAsync(sensitiveInstance);
            Assert.Equal(SensitiveCode, sensitive.Code);
            var steps = await ReadAsync(Core,
                "SELECT string_agg(s->>'RoleRequired', ',' ORDER BY (s->>'Level')::int) FROM \"WorkflowInstances\" i JOIN \"WorkflowDefinitions\" d " +
                $"ON d.\"Id\"=i.\"DefinitionId\" CROSS JOIN LATERAL jsonb_array_elements(d.\"StepsJson\"::jsonb) s WHERE i.\"Id\"='{sensitiveInstance:D}';");
            Assert.Contains("compliance", steps, StringComparison.Ordinal);
            s.Before(new { onTime = onTime.Label, early = early.Label, today = Iso(today) });
            checks = new
            {
                boundary = new { record = boundary, effective = Iso(today.AddDays(30)), workflowCode = standard.Code },
                withoutReason = new { refused = true, records = 0 },
                withReason = new { record = shortened, effective = Iso(today.AddDays(5)), workflowCode = sensitive.Code, steps }
            };
        }
        finally
        {
            leftovers = await CancelLeftoversAsync(s.Recorder, created);
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50));
        await s.AuditAsync(created.Select(c => (Guid?)c).ToArray());
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac61d_The_employee_edit_offers_no_terminal_status_and_refuses_one_with_the_journeys_link()
    {
        var s = await StartAsync("61d",
            "AC-SEP-61d: central-a posts Terminated on a copy's Employees/Edit, from the page's form and token → refused with the journey's " +
            "message and link; the status unchanged; the page's list offers no terminal status",
            CoreStep);
        s.Steps("""
            1. Fixture: a law50 copy (Active).
            2. central-a opens his Employees/Edit page: the status list offers no Terminated, Retired, Resigned or Deceased.
            3. Negative: he posts the page's own form, as rendered, with CurrentStatus=Terminated and the page's token → the page again, with
               «الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.» and a link to the separation wizard's first step for this employee; the
               employee stays Active, with no new status history row.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50);
        var copy = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        var editPage = $"ui/hr-core/Employees/Edit/{copy.EmployeeId:D}";
        using var central = await ScreenSession.OpenAsync(CoreStep, s.Recorder);
        var page = await central.GetAsync("open-edit", editPage);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        var statusList = Regex.Match(page.Html, @"<select\b[^>]*name=""CurrentStatus""[^>]*>(.*?)</select>", RegexOptions.Singleline).Groups[1].Value;
        var offered = Regex.Matches(statusList, @"value=""([^""]+)""").Select(m => m.Groups[1].Value).ToList();
        foreach (var terminal in new[] { "Terminated", "Retired", "Resigned", "Deceased" })
            Assert.DoesNotContain(terminal, offered);

        var statusBefore = await EmployeeStatusAsync(copy.EmployeeId);
        var historyBefore = await CountAsync(Core, $"SELECT count(*) FROM \"EmploymentStatusHistories\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}';");
        var fields = RenderedFields(page.Html, $"/Employees/Edit/{copy.EmployeeId:D}");
        fields["CurrentStatus"] = "Terminated";
        var posted = await central.PostAsync("post-terminated", editPage, editPage, fields);
        Assert.True(posted.Says("الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط."), $"{(int)posted.Status} {posted.Alerts}");
        Assert.Contains($"SeparationWizard/Step1?employeeId={copy.EmployeeId:D}", posted.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(statusBefore, await EmployeeStatusAsync(copy.EmployeeId));
        Assert.Equal("0", statusBefore);
        Assert.Equal(historyBefore,
            await CountAsync(Core, $"SELECT count(*) FROM \"EmploymentStatusHistories\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}';"));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50));

        s.Before(new { copy = copy.Label, statusBefore, offered });
        await s.AuditAsync(copy.EmployeeId);
        s.Checks(new
        {
            copy = copy.Label,
            offered,
            posted = (int)posted.Status,
            refusal = "الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.",
            statusAfter = await EmployeeStatusAsync(copy.EmployeeId),
            historyRows = historyBefore
        });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac61e_An_approved_dismissal_opens_one_disciplinary_draft_and_the_pay_profile_stays_active()
    {
        var s = await StartAsync("61e",
            "AC-SEP-61e: a-compliance's Dismissal for a-disciplined, on a closed inquiry, with an expedited execution and its reason, approved by " +
            "a-compliance-2, a-directory-checker (legal review), a-management-approver and a-er-authority → a Disciplinary Draft " +
            "(SourceKind=Compliance) within 30 seconds; the pay profile unchanged and active, his line in a calculation; negative: " +
            "the same action again (a new message id) → no second record",
            ComplianceStep, Compliance2, Management, Maker, PayrollProcessor, DisciplineJourney.Investigator, DisciplineJourney.LegalReview,
            DisciplineJourney.Authority, DisciplineJourney.Custodian);
        s.Steps("""
            1. a-disciplined's pay profile: active; its row's checksum.
            2. PLAN-75: a-compliance opens an inquiry on his employee; a-er-investigator closes it with the record a-file-custodian uploaded.
               a-compliance creates a Dismissal on it on DisciplinaryActions/Create, with an expedited execution and its reason (which
               submits it to DISCIPLINARY-APPROVAL-DISMISSAL); a-compliance-2 approves step 1, a-directory-checker the legal review,
               a-management-approver step 3 and a-er-authority step 4 from HR.Core's inbox → the action Approved, its effect published at
               the approval (expedited).
            3. Within 30 seconds of the approval: one separation record of type Disciplinary, Draft, SourceKind Compliance, its source the
               action, «DisciplinaryAction:<id>»; its page flags «تحقق من نهائية القرار».
            4. The pay profile's row unchanged, active. A regular payroll run of the class's month (the months registry's AC-SEP-61 window,
               after the payroll classes' regime precondition) is created and calculated by payroll-processor: his employee has a line. The
               run is cancelled through the API.
            5. Negative: IDisciplinaryActionTaken for the same action again, with a new message id → still one record.
            6. Cleanup: the Draft cancelled with a reason; the profile still active.
            """);
        var employee = AcceptanceLeaverFixture.TemplateEmployee(Disciplined);
        var profileRow =
            $"SELECT COALESCE(md5(row_to_json(p)::text),'') FROM \"EmployeePayProfiles\" p WHERE p.\"EmployeeId\"='{employee:D}' AND p.\"IsActive\";";
        var profileBefore = await ReadAsync(Payroll, profileRow);
        AcceptanceGate.RequireData(s.Recorder, profileBefore.Length > 0,
            $"لا يوجد ملف أجر نشط لـ {Disciplined}", $"{Disciplined} has no active pay profile (scripts/acceptance-reset.ps1).");
        AcceptanceGate.RequireData(s.Recorder, await OpenRecordOfAsync(employee) is null,
            $"لـ {Disciplined} سجل فصل مفتوح", $"{Disciplined} has an open separation record (a run before this one did not clean up).");
        var marker = $"{Ac}e-{Guid.NewGuid():N}"[..20];
        Guid? record = null;
        string? run = null;
        List<string> leftovers;
        object checks;
        using var processor = await AcceptanceHarness.CreatePayrollClientAsync(AcceptanceHarness.RequirePersona(PayrollProcessor), Guid.NewGuid().ToString("D"));
        try
        {
            Guid action;
            // PLAN-75 (P-12): the dismissal rests on a closed inquiry, and its expedited execution (with its reason, approved by the chain)
            // publishes the effect at the approval, so the separation draft opens as before.
            var inquiry = await DisciplineJourney.ClosedInquiryAsync(s.Recorder, employee, "61e");
            using (var compliance = await ScreenSession.OpenAsync(ComplianceStep, s.Recorder))
            {
                var fields = DisciplineJourney.DecisionFields(inquiry, DisciplineJourney.Dismissal, marker, expedited: true,
                    reason: "خطر جسيم على سير العمل لا يحتمل انتظار مهلة الاستئناف");
                var page = await compliance.PostAsync("create-dismissal", "ui/compliance/DisciplinaryActions/Create",
                    "ui/compliance/DisciplinaryActions/Create", fields);
                var id = await ReadAsync(ComplianceDb,
                    $"SELECT \"Id\" FROM \"DisciplinaryActions\" WHERE \"EmployeeId\"='{employee:D}' AND \"Notes\"='{marker}' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
                Assert.True(Guid.TryParse(id, out action), $"No dismissal: {page.Alerts}");
            }

            var instance = await CrossServiceJourney.ActionInstanceAsync(action);
            Assert.NotEqual(Guid.Empty, instance);
            Assert.Equal("DISCIPLINARY-APPROVAL-DISMISSAL", await ReadAsync(ComplianceDb,
                $"SELECT \"ApprovalWorkflowCode\" FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';"));
            await CustodyJourney.ApproveFromInboxAsync(Compliance2, instance, s.Recorder);
            await CustodyJourney.ApproveFromInboxAsync(DisciplineJourney.LegalReview, instance, s.Recorder);
            await CustodyJourney.ApproveFromInboxAsync(Management, instance, s.Recorder);
            await CustodyJourney.ApproveFromInboxAsync(DisciplineJourney.Authority, instance, s.Recorder);
            Assert.True(await PollAsync(async () => await CrossServiceJourney.ActionStatusAsync(action) == CrossServiceJourney.ActionApproved, InboundWindow),
                "The dismissal is not approved.");

            var watch = Stopwatch.StartNew();
            var found = await PollAsync(async () => (await ReadAsync(Contracts,
                $"SELECT \"Id\" FROM \"SeparationRecords\" WHERE \"SourceKind\"='Compliance' AND \"SourceEntityId\"='{action:D}';")).Length > 0, InboundWindow);
            var draftWithinMs = watch.ElapsedMilliseconds;
            Assert.True(found, $"No separation Draft for the dismissal within {InboundWindow.TotalSeconds:0}s.");
            record = Guid.Parse(await ReadAsync(Contracts,
                $"SELECT \"Id\" FROM \"SeparationRecords\" WHERE \"SourceKind\"='Compliance' AND \"SourceEntityId\"='{action:D}';"));
            var row = (await RecordAsync(record.Value)).Split('|');
            Assert.Equal(("Disciplinary", "Draft", "Compliance", action.ToString("D"), $"DisciplinaryAction:{action:D}"),
                (row[0], row[1], row[2], row[3], row[4]));
            using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
                Assert.True((await maker.GetAsync("open-draft", Details(record.Value))).Says("تحقق من نهائية القرار"));

            // Payroll consumes the same event on its own: its marker for the action proves it did, before the profile is compared (the
            // old code closed the profile in that same save).
            var payrollMarkers = $"SELECT count(*) FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}' " +
                                 $"AND \"AdjustmentReason\" LIKE '%DisciplinaryAction-{action:D}%';";
            Assert.True(await PollAsync(async () => await CountAsync(Payroll, payrollMarkers) >= 1, InboundWindow),
                $"Payroll did not consume the dismissal within {InboundWindow.TotalSeconds:0}s.");
            var profileAfter = await ReadAsync(Payroll, profileRow);
            Assert.Equal(profileBefore, profileAfter);
            s.Before(new { employee, action, instance, profileChecksum = profileBefore });

            // The payroll classes' stated precondition (the class's first named allowance), then a regular run of the class's month.
            await AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(TenantA);
            var (month, runId, refusedMonths) = await AcceptancePayrollMonths.CreateRunAsync(processor, s.Recorder, "61e", AcceptancePayrollMonths.WindowOf(Ac));
            run = runId;
            using (var calculated = await processor.PostAsync($"api/payroll/runs/{run}/calculate", JsonContent.Create(new { })))
                Assert.True(calculated.StatusCode == HttpStatusCode.OK, $"The calculation answered {(int)calculated.StatusCode}: {await calculated.Content.ReadAsStringAsync()}");
            var lines = await CountAsync(Payroll,
                $"SELECT count(*) FROM \"SalaryLines\" WHERE \"PayrollRunId\"='{run}' AND \"EmployeeId\"='{employee:D}';");
            Assert.Equal(1, lines);

            // Negative: the same action again, with a new message id.
            var markersBefore = await CountAsync(Payroll, payrollMarkers);
            var again = await AcceptanceMessagingHelper.PublishDisciplinaryActionTakenAsync(
                AcceptanceSeedIds.AgencyAId, employee, action, "Dismissal", DateTime.UtcNow, $"{Ac}e-again");
            // Both consumers took the second message: HR.Contracts' inbox row for it, and Payroll's second marker.
            Assert.True(await PollAsync(async () => await CountAsync(Contracts,
                    $"SELECT count(*) FROM \"InboxState\" WHERE \"MessageId\"='{again:D}' AND \"Consumed\" IS NOT NULL;") >= 1, InboundWindow),
                $"HR.Contracts did not consume the second message within {InboundWindow.TotalSeconds:0}s.");
            Assert.True(await PollAsync(async () => await CountAsync(Payroll, payrollMarkers) > markersBefore, InboundWindow),
                $"Payroll did not consume the second message within {InboundWindow.TotalSeconds:0}s.");
            Assert.Equal(profileBefore, await ReadAsync(Payroll, profileRow));
            Assert.Equal(1, await CountAsync(Contracts,
                $"SELECT count(*) FROM \"SeparationRecords\" WHERE \"SourceKind\"='Compliance' AND \"SourceEntityId\"='{action:D}';"));
            Assert.Equal(1, await RecordsOfAsync(employee));
            checks = new
            {
                action,
                instance,
                record,
                sourceKind = row[2],
                sourceReference = row[4],
                draftWithinMs,
                profileUnchanged = profileBefore == profileAfter,
                month = AcceptancePayrollMonths.Ym(month),
                refusedMonths,
                run,
                linesOfTheEmployee = lines,
                redelivered = new { sameAction = action, messageId = again, consumedByContractsAndPayroll = true, records = 1 }
            };
        }
        finally
        {
            if (run is not null)
                await AcceptancePayrollMonths.CancelRunAsync(processor, s.Recorder, "61e-cleanup", run, "AC-SEP-61e: a calculation to see the employee's line");
            leftovers = await CancelLeftoversAsync(s.Recorder, record);
        }

        Assert.Empty(leftovers);
        Assert.Equal(profileBefore, await ReadAsync(Payroll, profileRow));
        if (run is not null)
        {
            // PayrollRunStatus is stored as its number: 8 is Cancelled.
            var runStatus = await ReadAsync(Payroll, $"SELECT \"Status\"::text FROM \"PayrollRuns\" WHERE \"Id\"='{run}';");
            Assert.True(runStatus is "8" or "Cancelled", $"The run of the class's month is {runStatus}, not cancelled.");
        }
        await s.AuditAsync(record);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac61f_A_committees_retirement_opens_one_medical_draft_and_a_single_recommendation_opens_nothing()
    {
        var s = await StartAsync("61f",
            "AC-SEP-61f: a medical committee's Retirement → a Medical Draft (SourceKind=Health), the employee Active in HR.Core; negatives: " +
            "a-clinician's single Retirement recommendation, a LimitedDuties recommendation and a committee's LimitedDuties → no record, Active",
            Clinician, Health);
        s.Steps("""
            1. Fixture: two law50 copies. Each copy's medical record is the one HR.Health opened for the new employee (EmployeeCreated);
               a-clinician makes it from MedicalRecords/Create only if none came within 30 seconds, and records its consent on the
               record's page (RecordConsent). Each copy has one active medical record.
            2. a-health records a committee report «Retirement» for copy 1 (MedicalCommitteeReports/Create) → within 30 seconds a Medical
               Draft for him, its source the report (SourceKind Health); HR.Core keeps him Active.
            3. Negatives on copy 2: a-clinician's single «Retirement» recommendation, his «LimitedDuties» recommendation, and a-health's
               committee «LimitedDuties» → no separation record, Active.
            4. Cleanup: the Draft cancelled with a reason.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50);
        var retired = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        var other = await AcceptanceLeaverFixture.CreateAsync(Law50, s.Recorder, Ac);
        Guid? record = null;
        List<string> leftovers;
        object checks;
        try
        {
            var today = TodayInDamascus();
            var medical = new Dictionary<Guid, Guid>();
            using (var clinician = await ScreenSession.OpenAsync(Clinician, s.Recorder))
            {
                foreach (var copy in new[] { retired, other })
                {
                    // HR.Health opens a medical record for every new employee (EmployeeCreatedConsumer), and a recommendation reads the
                    // employee's record, not a chosen one: the copy's own record is the one used, and made from the page only if none came.
                    var active = $"SELECT \"Id\" FROM \"MedicalRecords\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND NOT \"IsCancelled\" ORDER BY \"CreatedAt\" LIMIT 1;";
                    await PollAsync(async () => Guid.TryParse(await ReadAsync(HealthDb, active), out _), InboundWindow);
                    if (!Guid.TryParse(await ReadAsync(HealthDb, active), out _))
                    {
                        await clinician.PostAsync($"medical-record-{copy.Label}", "ui/hr-health/MedicalRecords/Create", "ui/hr-health/MedicalRecords/Create",
                            new Dictionary<string, string>
                            {
                                ["EmployeeId"] = copy.EmployeeId.ToString("D"),
                                ["MedicalHistory"] = $"{Ac}f",
                                ["LastExamDate"] = Iso(today)
                            });
                    }

                    Assert.True(Guid.TryParse(await ReadAsync(HealthDb, active), out var medicalRecord), $"No medical record for {copy.Label}.");
                    Assert.Equal(1, await CountAsync(HealthDb,
                        $"SELECT count(*) FROM \"MedicalRecords\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND NOT \"IsCancelled\";"));
                    medical[copy.EmployeeId] = medicalRecord;
                    var consent = await clinician.PostAsync($"consent-{copy.Label}", $"ui/hr-health/MedicalRecords/Details/{medicalRecord:D}",
                        $"ui/hr-health/MedicalRecords/RecordConsent/{medicalRecord:D}",
                        new Dictionary<string, string> { ["purpose"] = "قرار اللجنة الطبية", ["validDays"] = "365" });
                    Assert.True("1" == await ReadAsync(HealthDb,
                        $"SELECT count(*) FROM \"MedicalRecords\" WHERE \"Id\"='{medicalRecord:D}' AND \"ConsentGivenAt\" IS NOT NULL;"),
                        $"No consent on {copy.Label}'s medical record: {(int)consent.Status} {consent.Alerts}");
                }
            }

            using (var health = await ScreenSession.OpenAsync(Health, s.Recorder))
            {
                await health.PostAsync("committee-retirement", "ui/hr-health/MedicalCommitteeReports/Create", "ui/hr-health/MedicalCommitteeReports/Create",
                    new Dictionary<string, string>
                    {
                        ["MedicalRecordId"] = medical[retired.EmployeeId].ToString("D"),
                        ["CommitteeDate"] = Iso(today),
                        ["Findings"] = $"{Ac}f: عجز دائم عن العمل",
                        ["Recommendation"] = "Retirement"
                    });
            }

            var report = await ReadAsync(HealthDb,
                $"SELECT \"Id\" FROM \"MedicalCommitteeReports\" WHERE \"MedicalRecordId\"='{medical[retired.EmployeeId]:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
            Assert.True(Guid.TryParse(report, out var reportId), "No committee report.");
            var watch = Stopwatch.StartNew();
            Assert.True(await PollAsync(async () => await OpenRecordOfAsync(retired.EmployeeId) is not null, InboundWindow),
                $"No separation Draft for the committee's retirement within {InboundWindow.TotalSeconds:0}s.");
            var draftWithinMs = watch.ElapsedMilliseconds;
            record = await OpenRecordOfAsync(retired.EmployeeId);
            var row = (await RecordAsync(record!.Value)).Split('|');
            Assert.Equal(("Medical", "Draft", "Health", reportId.ToString("D")), (row[0], row[1], row[2], row[3]));
            Assert.Equal("0", await EmployeeStatusAsync(retired.EmployeeId));

            using (var clinician = await ScreenSession.OpenAsync(Clinician, s.Recorder))
            {
                foreach (var type in new[] { "Retirement", "LimitedDuties" })
                    await clinician.PostAsync($"recommendation-{type}", "ui/hr-health/MedicalRecommendations/Create", "ui/hr-health/MedicalRecommendations/Create",
                        new Dictionary<string, string>
                        {
                            ["EmployeeId"] = other.EmployeeId.ToString("D"),
                            ["RecommendationType"] = type,
                            ["Details"] = $"{Ac}f: توصية طبيب منفرد",
                            ["IssuedAt"] = DamascusClock.Input(DateTime.UtcNow)
                        });
            }

            using (var health = await ScreenSession.OpenAsync(Health, s.Recorder))
            {
                await health.PostAsync("committee-limited", "ui/hr-health/MedicalCommitteeReports/Create", "ui/hr-health/MedicalCommitteeReports/Create",
                    new Dictionary<string, string>
                    {
                        ["MedicalRecordId"] = medical[other.EmployeeId].ToString("D"),
                        ["CommitteeDate"] = Iso(today),
                        ["Findings"] = $"{Ac}f: مهام محدودة",
                        ["Recommendation"] = "LimitedDuties"
                    });
            }

            var recommendations = await CountAsync(HealthDb,
                $"SELECT count(*) FROM \"MedicalRecommendations\" WHERE \"EmployeeId\"='{other.EmployeeId:D}';");
            Assert.Equal(2, recommendations);
            await Task.Delay(TimeSpan.FromSeconds(15));
            Assert.Equal(0, await RecordsOfAsync(other.EmployeeId));
            Assert.Equal("0", await EmployeeStatusAsync(other.EmployeeId));
            Assert.Equal("0", await EmployeeStatusAsync(retired.EmployeeId));
            s.Before(new { retired = retired.Label, other = other.Label, medical });
            checks = new
            {
                committee = new { report = reportId, record, type = row[0], status = row[1], sourceKind = row[2], draftWithinMs, employeeStatus = "Active" },
                negatives = new { recommendations, committeeLimitedDuties = 1, records = 0, employeeStatus = "Active" }
            };
        }
        finally
        {
            leftovers = await CancelLeftoversAsync(s.Recorder, record);
        }

        Assert.Empty(leftovers);
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law50));
        await s.AuditAsync(record);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ g

    [SkippableFact]
    public async Task Ac61g_A_cases_close_publishes_nothing_and_a_judgment_with_no_employee_is_counted_not_recorded()
    {
        var s = await StartAsync("61g",
            "AC-SEP-61g: a-compliance creates a legal case and closes it → no new separation record within 30 seconds and the counter's " +
            "Judicial series unchanged; the close posted again → nothing; negative: an ILegalJudgmentIssued with an empty employee → no " +
            "record, separation_inbound_rejected_total rose by one",
            ComplianceStep);
        s.Steps("""
            1. The separation records' count, and separation_inbound_rejected_total's Judicial series on hr-contracts-web's /metrics.
            2. a-compliance creates a legal case (LegalCases/Create) and closes it on its page → Closed; within 30 seconds no new separation
               record, the Judicial series unchanged. The close posted again (the page's token) → still Closed, the row unchanged.
            3. Negative: an ILegalJudgmentIssued with an empty employee (as the close published it before PLAN-61) → no record; the counter's
               {source="Judicial",reason="EmployeeMissing"} rose by one.
            """);
        var records = $"SELECT count(*) FROM \"SeparationRecords\";";
        var recordsBefore = await CountAsync(Contracts, records);
        var judicialBefore = await RejectedAsync("Judicial");
        var missingBefore = await RejectedAsync("Judicial", "EmployeeMissing");
        var subject = $"{Ac}g-{Guid.NewGuid():N}"[..20];
        using var compliance = await ScreenSession.OpenAsync(ComplianceStep, s.Recorder);
        await compliance.PostAsync("create-case", "ui/compliance/LegalCases/Create", "ui/compliance/LegalCases/Create",
            new Dictionary<string, string>
            {
                ["CaseNumber"] = "PENDING",
                ["Subject"] = subject,
                ["Parties"] = "الجهة A",
                ["CourtDetails"] = "محكمة القضاء الإداري"
            });
        var caseText = await ReadAsync(ComplianceDb, $"SELECT \"Id\" FROM \"LegalCases\" WHERE \"Subject\"='{subject}' LIMIT 1;");
        Assert.True(Guid.TryParse(caseText, out var legalCase), "No legal case.");
        var details = $"ui/compliance/LegalCases/Details/{legalCase:D}";
        await compliance.PostAsync("close", details, $"ui/compliance/LegalCases/Close/{legalCase:D}");
        var caseRow = $"SELECT \"Status\"::text || '|' || \"UpdatedAt\"::text FROM \"LegalCases\" WHERE \"Id\"='{legalCase:D}';";
        var closed = await ReadAsync(ComplianceDb, caseRow);
        Assert.StartsWith("2|", closed, StringComparison.Ordinal);
        await Task.Delay(InboundWindow);
        Assert.Equal(recordsBefore, await CountAsync(Contracts, records));
        Assert.Equal(judicialBefore, await RejectedAsync("Judicial"));

        // A closed case's page renders no close form: the token is the session's, taken from the case form.
        var again = await compliance.PostAsync("close-again", "ui/compliance/LegalCases/Create", $"ui/compliance/LegalCases/Close/{legalCase:D}");
        Assert.Equal(closed, await ReadAsync(ComplianceDb, caseRow));

        await AcceptanceMessagingHelper.PublishLegalJudgmentIssuedAsync(AcceptanceSeedIds.AgencyAId, Guid.Empty, $"{subject}-JUDGMENT", legalCase, $"{Ac}g");
        var counted = await PollAsync(async () => await RejectedAsync("Judicial", "EmployeeMissing") >= missingBefore + 1, InboundWindow);
        var missingAfter = await RejectedAsync("Judicial", "EmployeeMissing");
        Assert.True(counted, $"The counter did not rise: {missingBefore} → {missingAfter}.");
        Assert.Equal(missingBefore + 1, missingAfter);
        Assert.Equal(recordsBefore, await CountAsync(Contracts, records));
        Assert.Equal(0, await CountAsync(Contracts,
            "SELECT count(*) FROM \"SeparationRecords\" WHERE \"EmployeeId\"='00000000-0000-0000-0000-000000000000' AND \"Status\"<>'Cancelled';"));

        s.Before(new { recordsBefore, judicialBefore, missingBefore });
        await s.AuditAsync(legalCase);
        s.Checks(new
        {
            legalCase,
            closed,
            closedAgain = (int)again.Status,
            records = recordsBefore,
            judicialAfterTheClose = judicialBefore,
            emptyJudgment = new { before = missingBefore, after = missingAfter }
        });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ h

    [SkippableFact]
    public async Task Ac61h_A_profile_closed_by_a_dismissal_before_PLAN61_is_listed_and_restored_by_the_approver_only()
    {
        var s = await StartAsync("61h",
            "AC-SEP-61h: a-disciplined's profile closed as the old code closed it is listed by the report (payroll-approver); " +
            "payroll-processor's restore → 403; payroll-approver restores it with a reason → active, its history snapshot, its audit; " +
            "the report no longer lists it",
            PayrollApprover, PayrollProcessor);
        s.Steps("""
            1. a-disciplined's active profile closed as HandleDisciplinaryActionHandler closed it before PLAN-61 — inactive, its end now, and a
               dismissal marker of its own (the class's second named SQL allowance: the code that did it is gone; the migration's half of
               AC-SEP-61h is Sep061MigrationPostgreSqlTests').
            2. payroll-approver: GET api/payroll/disciplinary-deactivations lists the profile with the marker's action.
            3. Negative: payroll-processor's restore → 403; the profile still closed.
            4. payroll-approver restores it with a reason of 20 characters or more → active again, no end; a history snapshot of the closed
               profile with the reason; an audit entry DisciplinaryDeactivationRestore; the report no longer lists it.
            5. Cleanup: a run that fails in between restores the profile, so it is active at the end of every run.
            """);
        var employee = AcceptanceLeaverFixture.TemplateEmployee(Disciplined);
        var action = Guid.NewGuid();
        var reason = $"قرار المحكمة الإدارية بوقف تنفيذ الفصل التأديبي — {Guid.NewGuid():N}"[..60];
        using var approver = await AcceptanceHarness.CreatePayrollClientAsync(AcceptanceHarness.RequirePersona(PayrollApprover), Guid.NewGuid().ToString("D"));
        using var processor = await AcceptanceHarness.CreatePayrollClientAsync(AcceptanceHarness.RequirePersona(PayrollProcessor), Guid.NewGuid().ToString("D"));
        var profile = await AcceptanceLegacyDeactivation.CloseAsTheOldCodeDidAsync(AcceptanceSeedIds.AgencyAId, employee, action);
        var state = $"SELECT \"IsActive\"::text || '|' || COALESCE(\"EffectiveTo\"::text,'') FROM \"EmployeePayProfiles\" WHERE \"Id\"='{profile:D}';";
        object checks;
        try
        {
            var closed = await ReadAsync(Payroll, state);
            Assert.StartsWith("false|", closed, StringComparison.Ordinal);
            s.Before(new { employee, profile, action, closed });

            async Task<JsonElement> ListAsync(string step)
            {
                using var response = await approver.GetAsync("api/payroll/disciplinary-deactivations");
                var body = await response.Content.ReadAsStringAsync();
                s.Recorder.CaptureHttp($"61h-{step}", "GET", "/api/payroll/disciplinary-deactivations", (int)response.StatusCode, body.Length > 2000 ? body[..2000] : body);
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"The report answered {(int)response.StatusCode}.");
                return JsonSerializer.Deserialize<JsonElement>(body);
            }

            bool Lists(JsonElement list) => list.EnumerateArray().Any(i => i.GetProperty("profileId").GetGuid() == profile);
            var listed = await ListAsync("report");
            var item = listed.EnumerateArray().Single(i => i.GetProperty("profileId").GetGuid() == profile);
            Assert.Equal((employee, action), (item.GetProperty("employeeId").GetGuid(), item.GetProperty("actionId").GetGuid()));

            using (var denied = await processor.PostAsJsonAsync($"api/payroll/disciplinary-deactivations/{profile:D}/restore", new { reason }))
            {
                s.Recorder.CaptureHttp("61h-restore-processor", "POST", $"/api/payroll/disciplinary-deactivations/{profile:D}/restore", (int)denied.StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            }

            Assert.Equal(closed, await ReadAsync(Payroll, state));
            string restoredBody;
            using (var restored = await approver.PostAsJsonAsync($"api/payroll/disciplinary-deactivations/{profile:D}/restore", new { reason }))
            {
                restoredBody = await restored.Content.ReadAsStringAsync();
                s.Recorder.CaptureHttp("61h-restore-approver", "POST", $"/api/payroll/disciplinary-deactivations/{profile:D}/restore", (int)restored.StatusCode, restoredBody);
                Assert.True(restored.StatusCode == HttpStatusCode.OK, $"The restore answered {(int)restored.StatusCode}: {restoredBody}");
            }

            Assert.Equal("true|", await ReadAsync(Payroll, state));
            var snapshot = await CountAsync(Payroll,
                $"SELECT count(*) FROM \"EmployeePayProfileHistories\" WHERE \"SourceProfileId\"='{profile:D}' AND \"ChangeReason\" LIKE '%{reason}%';");
            Assert.Equal(1, snapshot);
            var audit = await CountAsync(Payroll,
                $"SELECT count(*) FROM \"AuditLogs\" WHERE \"Action\"='DisciplinaryDeactivationRestore' AND \"EntityId\"='{profile:D}';");
            Assert.True(audit >= 1, "No audit entry of the restore.");
            Assert.False(Lists(await ListAsync("report-after")));
            checks = new { profile, action, listed = true, processorRestore = 403, restored = restoredBody, snapshot, audit, listedAfter = false };
        }
        finally
        {
            if (!(await ReadAsync(Payroll, state)).StartsWith("true|", StringComparison.Ordinal))
            {
                using var cleanup = await approver.PostAsJsonAsync($"api/payroll/disciplinary-deactivations/{profile:D}/restore",
                    new { reason = "AC-SEP-61h: إعادة الملف في تنظيف الاختبار بعد فشله" });
                s.Recorder.CaptureHttp("61h-cleanup-restore", "POST", $"/api/payroll/disciplinary-deactivations/{profile:D}/restore", (int)cleanup.StatusCode);
            }
        }

        Assert.Equal("true|", await ReadAsync(Payroll, state));
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }
}
