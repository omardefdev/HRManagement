using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.E2E;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Seeding;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-75: the disciplinary decision's procedure through the pages a person uses — an employee hired for the class, an inquiry opened by
/// compliance and closed by the investigator with the record a file custodian uploaded, a decision made on it, its notification, its
/// appeal and the authority's decision. Shared by AC-ER-75 and the older classes whose decisions now need their inquiry (AC-WF-46, AC-SEP-61e).
/// PLAN-76: every decision names a lab type of the published catalogue, and a hired subject is classified in law50 on HR.Core's screens.
/// </summary>
internal static class DisciplineJourney
{
    public const string Maker = "a-compliance";
    public const string Reviewer = "a-compliance-2";
    public const string Approver = "a-management-approver";
    public const string Investigator = "a-er-investigator";
    public const string Authority = "a-er-authority";
    public const string Custodian = "a-file-custodian";
    public const string LegalReview = "a-directory-checker";
    public const string Central = "central-a";

    // Compliance.Domain.Enums.
    public const int Warning = 0;
    public const int Suspension = 1;
    public const int Dismissal = 2;
    public const int StateNone = 0;
    public const int StateAwaitingNotification = 1;
    public const int StateNotified = 2;
    public const int StateAppealed = 3;
    public const int StateFinal = 4;
    public const int StateAnnulled = 5;
    public const int InquiryClosed = 1;
    public const int Upheld = 0;
    public const int Modified = 1;
    public const int Revoked = 2;

    public const string NoClosedInquiry = "لا يُقدَّم قرار تأديبي بلا تحقيق مغلق بمحضر على الموظف نفسه";

    // PLAN-76 (P-13): a decision names a type of the catalogue published for its employee's regime — on the stacks, the lab catalogue seeded
    // by the acceptance profile («مختبري — ليست قيماً قانونية»). PLAN-75's three words map to its lab types.
    public const string LabWarn = "LAB-WARN";
    public const string LabDeduction10x3 = "LAB-DED-10x3";
    public const string LabDeduction20x2 = "LAB-DED-20x2";
    public const string LabPromotion12 = "LAB-PROMO-12";
    public const string LabSuspension10 = "LAB-SUSP-10";
    public const string LabDismiss = "LAB-DISMISS";
    public const string Regime = "law50";

    public static string LabCodeOf(int type) => type switch
    {
        Warning => LabWarn,
        Suspension => LabSuspension10,
        Dismissal => LabDismiss,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "PLAN-75's types are warning, suspension and dismissal")
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Code, string Regime), Guid> LabTypes = new();

    /// <summary>The id of a lab type of agency A's published version for <paramref name="regime"/> (read once from compliance_db).</summary>
    public static Guid LabTypeId(string code, string regime = Regime) =>
        LabTypes.GetOrAdd((code, regime), key =>
        {
            var id = ScalarAsync("compliance_db",
                "SELECT coalesce((SELECT t.\"Id\"::text FROM \"DisciplinarySanctionTypes\" t JOIN \"DisciplinaryCatalogVersions\" v ON v.\"Id\" = t.\"CatalogVersionId\" " +
                $"WHERE v.\"TenantId\"='{AcceptanceSeedIds.AgencyAId:D}' AND v.\"LegalRegimeId\"='{key.Regime}' AND v.\"State\"=3 AND v.\"IsLab\" " +
                $"AND t.\"Code\"='{key.Code}' LIMIT 1), 'none');").GetAwaiter().GetResult();
            Assert.True(Guid.TryParse(id, out var typeId), $"No published lab type {key.Code} for {key.Regime} in agency A ({id}).");
            return typeId;
        });

    public static string InquiryPage(Guid inquiry) => $"ui/compliance/DisciplinaryInquiries/Details/{inquiry:D}";

    public static string DecisionPage(Guid action) => $"ui/compliance/DisciplinaryActions/Details/{action:D}";

    public static string AppealPage(Guid action) => $"ui/compliance/DisciplinaryAppeals/Details/{action:D}";

    /// <summary>The investigator's employee (the persona's seeded employee, his account's employee_id).</summary>
    public static Guid InvestigatorEmployee =>
        AcceptancePersonaCatalog.Get(Investigator).Employee?.Id ?? throw new InvalidOperationException($"{Investigator} has no employee.");

    /// <summary>Today in Damascus, the agency's day.</summary>
    public static DateOnly Today()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Damascus");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
    }

    public static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static Task<string> ScalarAsync(string database, string sql) => CustodyJourney.ScalarAsync(database, sql);

    public static Task<long> CountAsync(string database, string sql) => CustodyJourney.CountAsync(database, sql);

    public static Task<long> StateAsync(Guid action) =>
        CountAsync("compliance_db", $"SELECT \"DecisionState\" FROM \"DisciplinaryActions\" WHERE \"Id\"='{action:D}';");

    public static Task<long> PayrollRecordsAsync(Guid action) => CrossServiceJourney.PayrollRecordsAsync(action);

    public static async Task<long> PollAsync(Func<Task<long>> read, long expected, TimeSpan window)
    {
        var deadline = DateTime.UtcNow + window;
        var value = await read();
        while (value != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            value = await read();
        }

        return value;
    }

    /// <summary>
    /// An employee of agency A's HQ — or of <paramref name="orgUnit"/> (PLAN-79: a branch's employee) — hired by HR.Core's form for this
    /// class (the redirect names his id).
    /// </summary>
    public static async Task<Guid> HireAsync(EvidenceRecorder recorder, string tag, Guid? orgUnit = null)
    {
        var suffix = string.Concat(Guid.NewGuid().ToString("N")[..8].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        using var central = await ScreenSession.OpenAsync(Central, recorder);
        var created = await central.PostAsync($"hire-{tag}", "ui/hr-core/Employees/Create", "ui/hr-core/Employees/Create",
            new Dictionary<string, string>
            {
                ["NationalId"] = "97" + string.Concat(Enumerable.Range(0, 9).Select(_ => RandomNumberGenerator.GetInt32(0, 10).ToString(CultureInfo.InvariantCulture))),
                ["FirstName"] = "مساءلة",
                ["MiddleName"] = "اختبار",
                ["LastName"] = $"تأديب-{suffix}",
                ["BirthDate"] = "1990-03-15",
                ["Gender"] = "Male",
                ["MaritalStatus"] = "Single",
                ["PrimaryOrgUnitId"] = (orgUnit ?? AcceptanceSeedIds.HqOrgUnitId).ToString("D"),
                ["HireDate"] = Iso(Today().AddYears(-2))
            });
        var id = Regex.Match(created.Location ?? "", @"/Employees/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"Employees/Create did not redirect to the new employee: {(int)created.Status} {created.Alerts}");
        var employee = Guid.Parse(id.Groups[1].Value);
        await ClassifyAsync(central, recorder, employee, tag);
        return employee;
    }

    /// <summary>
    /// PLAN-76 (P-13): the subject's service regime, the product's way — HR.Core's employee form gives him an initial employment record that
    /// names no regime and opens its «unclassified regime» exception; central-a resolves it to law50 on the regimes screen. A decision is
    /// made only for an employee whose open record names a regime.
    /// </summary>
    public static async Task ClassifyAsync(ScreenSession central, EvidenceRecorder recorder, Guid employee, string tag)
    {
        var exception = await ScalarAsync("hr_core_db",
            $"SELECT coalesce((SELECT \"Id\"::text FROM \"ServiceRegimeExceptions\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\"=0 LIMIT 1), 'none');");
        Assert.True(Guid.TryParse(exception, out var exceptionId), $"The employee form opened no «unclassified regime» exception for {employee:D}.");
        var resolved = await central.PostAsync($"regime-{tag}", "ui/hr-core/ServiceRegimeExceptions", $"ui/hr-core/ServiceRegimeExceptions/Resolve/{exceptionId:D}",
            new Dictionary<string, string>
            {
                ["resolvedRegimeId"] = Regime,
                ["transitionDecisionRef"] = $"قرار تصنيف {tag}",
                ["effectiveFrom"] = Iso(Today().AddYears(-2)),
                ["resolution"] = "تصنيف موظف الاختبار في القانون 50/2004"
            });
        Assert.Equal(Regime, await ScalarAsync("hr_core_db",
            $"SELECT coalesce((SELECT \"LegalRegimeId\" FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{employee:D}' AND \"EndDate\" IS NULL " +
            "ORDER BY \"StartDate\" DESC LIMIT 1), 'none');"));
        recorder.CaptureHttp($"classify-{tag}", "FIXTURE", "/journey/classify-regime", (int)resolved.Status, new { employee, exception = exceptionId, regime = Regime });
    }

    /// <summary>A document uploaded by the file custodian (File.Storage's rule: he may upload, the others attach it by id), scanned Clean.</summary>
    public static async Task<Guid> UploadAsync(EvidenceRecorder recorder, string label)
    {
        var persona = AcceptanceHarness.RequirePersona(Custodian);
        using var http = await AcceptanceHarness.CreateAuthorizedClientAsync(persona, Guid.NewGuid().ToString("D"));
        var bytes = System.Text.Encoding.UTF8.GetBytes($"%PDF-1.4\n% er075 {label} {Guid.NewGuid():N}\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", $"er075-{label}.pdf");
        var upload = await http.PostAsync("api/files", form);
        var body = await upload.Content.ReadAsStringAsync();
        recorder.CaptureHttp($"upload-{label}", "POST", "/api/files", (int)upload.StatusCode, body);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Guid id;
        using (var doc = JsonDocument.Parse(body))
            id = doc.RootElement.GetProperty("fileId").GetGuid();
        // The scan (ClamAV) can take minutes under a loaded stack: the class's 240-second window.
        var scanned = "";
        for (var i = 0; i < 240 && scanned != "Clean"; i++)
        {
            using var meta = JsonDocument.Parse(await http.GetStringAsync($"api/files/{id:D}"));
            scanned = meta.RootElement.GetProperty("scanStatus").GetString() ?? "";
            if (scanned != "Clean")
                await Task.Delay(1000);
        }

        Assert.Equal("Clean", scanned);
        return id;
    }

    /// <summary>An inquiry opened by compliance on <paramref name="employee"/>, assigned to the investigator.</summary>
    public static async Task<Guid> OpenInquiryAsync(EvidenceRecorder recorder, Guid employee, string tag, string maker = Maker)
    {
        using var session = await ScreenSession.OpenAsync(maker, recorder);
        var page = await session.PostAsync($"inquiry-{tag}", "ui/compliance/DisciplinaryInquiries/Create", "ui/compliance/DisciplinaryInquiries/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["Subject"] = $"تأخر متكرر عن الدوام — {tag}",
                ["InvestigatorEmployeeId"] = InvestigatorEmployee.ToString("D")
            });
        var id = Regex.Match(page.Location ?? "", @"/DisciplinaryInquiries/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"DisciplinaryInquiries/Create did not redirect to the new inquiry: {(int)page.Status} {page.Alerts}");
        return Guid.Parse(id.Groups[1].Value);
    }

    /// <summary>The investigator's close: the hearing, the record (an uploaded file's id) and a conclusion.</summary>
    public static async Task<ScreenPage> CloseInquiryAsync(EvidenceRecorder recorder, Guid inquiry, Guid? record, string tag, string persona = Investigator)
    {
        using var session = await ScreenSession.OpenAsync(persona, recorder);
        var fields = new Dictionary<string, string>
        {
            ["Hearing"] = "0",
            ["Conclusion"] = "ثبت التأخر المتكرر بعد سماع أقوال الموظف"
        };
        if (record is Guid file)
            fields["RecordFileId"] = file.ToString("D");
        return await session.PostAsync($"close-{tag}", InquiryPage(inquiry), $"ui/compliance/DisciplinaryInquiries/Close/{inquiry:D}", fields);
    }

    public static Task<long> InquiryStatusAsync(Guid inquiry) =>
        CountAsync("compliance_db", $"SELECT \"Status\" FROM \"DisciplinaryInquiries\" WHERE \"Id\"='{inquiry:D}';");

    /// <summary>An inquiry on <paramref name="employee"/>, opened and closed with its record.</summary>
    public static async Task<Guid> ClosedInquiryAsync(EvidenceRecorder recorder, Guid employee, string tag)
    {
        var inquiry = await OpenInquiryAsync(recorder, employee, tag);
        var record = await UploadAsync(recorder, $"record-{tag}");
        var closed = await CloseInquiryAsync(recorder, inquiry, record, tag);
        Assert.True(await InquiryStatusAsync(inquiry) == InquiryClosed, $"The inquiry is not closed: {closed.Alerts}");
        return inquiry;
    }

    /// <summary>The fields of a decision's Create form (PLAN-75's three words as their lab types).</summary>
    public static Dictionary<string, string> DecisionFields(Guid? inquiry, int type, string notes, bool expedited = false, string? reason = null) =>
        DecisionFields(inquiry, LabCodeOf(type), notes, expedited, reason);

    /// <summary>PLAN-76 (P-6): the fields of a decision's Create form naming a lab type by its code; the four words are the server's.</summary>
    public static Dictionary<string, string> DecisionFields(Guid? inquiry, string labCode, string notes, bool expedited = false, string? reason = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["SanctionTypeId"] = LabTypeId(labCode).ToString("D"),
            ["IssuedAt"] = DamascusClock.Input(DateTime.UtcNow),
            ["Notes"] = notes
        };
        if (inquiry is Guid id)
            fields["InquiryId"] = id.ToString("D");
        if (expedited)
        {
            fields["ExpeditedExecution"] = "true";
            if (reason is not null)
                fields["ExpeditedReason"] = reason;
        }

        return fields;
    }

    /// <summary>A decision made on the Create page (saved and submitted); its id and its engine instance.</summary>
    public static Task<(Guid Action, Guid Instance)> DecisionAsync(
        EvidenceRecorder recorder, Guid inquiry, int type, string tag, bool expedited = false, string? reason = null, string maker = Maker) =>
        DecisionAsync(recorder, inquiry, LabCodeOf(type), tag, expedited, reason, maker);

    /// <summary>PLAN-76: a decision naming a lab type by its code, made on the Create page (saved and submitted).</summary>
    public static async Task<(Guid Action, Guid Instance)> DecisionAsync(
        EvidenceRecorder recorder, Guid inquiry, string labCode, string tag, bool expedited = false, string? reason = null, string maker = Maker,
        string? notes = null)
    {
        using var session = await ScreenSession.OpenAsync(maker, recorder);
        var page = await session.PostAsync($"decision-{tag}", "ui/compliance/DisciplinaryActions/Create", "ui/compliance/DisciplinaryActions/Create",
            DecisionFields(inquiry, labCode, notes ?? $"قرار تأديبي — {tag}", expedited, reason));
        var id = await ScalarAsync("compliance_db", $"SELECT coalesce(\"Id\"::text, 'none') FROM \"DisciplinaryActions\" WHERE \"InquiryId\"='{inquiry:D}';");
        Assert.True(Guid.TryParse(id, out var action), $"No decision on the inquiry: {page.Alerts}");
        var instance = await CrossServiceJourney.ActionInstanceAsync(action);
        Assert.True(instance != Guid.Empty, $"The decision has no instance: {page.Alerts}");
        return (action, instance);
    }

    /// <summary>A decision approved by its whole chain from HR.Core's inbox, the approvers in order.</summary>
    public static async Task ApproveChainAsync(EvidenceRecorder recorder, Guid action, Guid instance, params string[] approvers)
    {
        foreach (var approver in approvers)
            await CustodyJourney.ApproveFromInboxAsync(approver, instance, recorder);
        Assert.Equal(CrossServiceJourney.ActionApproved,
            await CustodyJourney.PollAsync(() => CrossServiceJourney.ActionStatusAsync(action), CrossServiceJourney.ActionApproved, TimeSpan.FromSeconds(240)));
    }

    /// <summary>The notification recorded on the decision's page.</summary>
    public static async Task<ScreenPage> NotifyAsync(
        EvidenceRecorder recorder, Guid action, Guid? document, string tag, bool refused = false, string? witnessOne = null, string? witnessTwo = null)
    {
        using var session = await ScreenSession.OpenAsync(Maker, recorder);
        var fields = new Dictionary<string, string>
        {
            ["NotifiedOn"] = Iso(Today()),
            ["Method"] = "0",
            ["Refused"] = refused ? "true" : "false"
        };
        if (document is Guid file)
            fields["DocumentFileId"] = file.ToString("D");
        if (witnessOne is not null)
            fields["WitnessOne"] = witnessOne;
        if (witnessTwo is not null)
            fields["WitnessTwo"] = witnessTwo;
        return await session.PostAsync($"notify-{tag}", DecisionPage(action), $"ui/compliance/DisciplinaryActions/Notify/{action:D}", fields);
    }

    /// <summary>An appeal recorded by compliance for the employee.</summary>
    public static async Task<ScreenPage> AppealAsync(EvidenceRecorder recorder, Guid action, string tag)
    {
        using var session = await ScreenSession.OpenAsync(Maker, recorder);
        return await session.PostAsync($"appeal-{tag}", DecisionPage(action), $"ui/compliance/DisciplinaryActions/Appeal/{action:D}",
            new Dictionary<string, string> { ["Appellant"] = "0", ["Grounds"] = "لم تُسمع أقوال الشاهد الذي طلبه الموظف" });
    }

    /// <summary>The appeal's decision posted by <paramref name="persona"/> (a page of the module gives the token, whatever the form shows).
    /// PLAN-76: a typed decision is modified to a lighter lab type of its version (<paramref name="substitute"/> → its lab type).</summary>
    public static async Task<ScreenPage> DecideAppealAsync(
        EvidenceRecorder recorder, string persona, Guid action, int outcome, string tag, int? substitute = null, string? substituteCode = null)
    {
        using var session = await ScreenSession.OpenAsync(persona, recorder);
        var fields = new Dictionary<string, string>
        {
            ["Outcome"] = outcome.ToString(CultureInfo.InvariantCulture),
            ["Reasoning"] = "ثبت أن الإجراء لم يستوفِ سماع الشاهد"
        };
        if (substitute is int lighter)
            fields["SubstituteType"] = lighter.ToString(CultureInfo.InvariantCulture);
        if ((substituteCode ?? (substitute is int named ? LabCodeOf(named) : null)) is { } code)
            fields["SubstituteSanctionTypeId"] = LabTypeId(code).ToString("D");
        return await session.PostAsync($"decide-{tag}", AppealPage(action), $"ui/compliance/DisciplinaryAppeals/Decide/{action:D}", fields);
    }

    /// <summary>The indexed fixture AC-ER-75-notification-aged through its script: the decision's notification and deadline moved back.</summary>
    public static async Task<object> AgeNotificationAsync(EvidenceRecorder recorder, Guid action)
    {
        var (exit, output) = await AcceptanceMessagingHelper.RunScriptAsync("acceptance-er075-age-notification.ps1",
            ("TenantId", AcceptanceSeedIds.AgencyAId.ToString("D")), ("ActionId", action.ToString("D")), ("WindowDays", "15"),
            ("EvidenceDir", recorder.Folder));
        Assert.True(exit == 0, $"acceptance-er075-age-notification.ps1 failed: {output}");
        using var report = AcceptanceMessagingHelper.TryParseJson(output);
        Assert.NotNull(report);
        return AcceptanceFixtureEvidence.Expect(report.RootElement.GetProperty("fixture"), "AC-ER-75-notification-aged");
    }
}
