using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HRManagement.E2E;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using static HRManagement.AcceptanceTests.MedicalCommitteeJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// A temporary endpoint on the stack's bus that keeps each <c>IMedicalDecisionIssued</c> and <c>IMedicalDecisionRevised</c> as it arrived
/// (serialized), by decision: started before the approval, read after the message arrived and a settling pause, so «exactly one» and «no
/// findings in it» are what the bus carried.
/// </summary>
internal sealed class MedicalBusTap : IAsyncDisposable
{
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(15);
    private readonly ConcurrentBag<(string Type, Guid Decision, string Json)> _seen = [];
    private IBusControl? _bus;
    private IServiceProvider? _provider;

    public static async Task<MedicalBusTap> StartAsync()
    {
        var tap = new MedicalBusTap();
        (tap._bus, tap._provider) = await AcceptanceMessagingHelper.ConnectBusAsync();
        var handle = tap._bus.ConnectReceiveEndpoint(new TemporaryEndpointDefinition(), null, e =>
        {
            e.Handler<IMedicalDecisionIssued>(ctx =>
            {
                var m = ctx.Message;
                var json = JsonSerializer.Serialize(new
                {
                    m.EmployeeId,
                    m.EffectiveDate,
                    m.MedicalRef,
                    m.Notes,
                    m.SourceSystem,
                    m.CorrelationId,
                    m.DecisionId,
                    m.ReviewDate,
                    m.CompensationAmount,
                    m.LegalReference
                });
                tap._seen.Add(("issued", Guid.TryParse(m.CorrelationId, out var id) ? id : Guid.Empty, json));
                return Task.CompletedTask;
            });
            e.Handler<IMedicalDecisionRevised>(ctx =>
            {
                var m = ctx.Message;
                tap._seen.Add(("revised", m.OriginalDecisionId, JsonSerializer.Serialize(new
                {
                    m.RevisionId,
                    m.OriginalDecisionId,
                    m.OriginalMedicalRef,
                    m.EmployeeId,
                    m.RevisedAt,
                    m.SourceSystem
                })));
                return Task.CompletedTask;
            });
        });
        await handle.Ready;
        return tap;
    }

    public async Task<IReadOnlyList<string>> SeenAsync(string type, Guid decision, TimeSpan window)
    {
        var deadline = DateTime.UtcNow + window;
        while (!_seen.Any(m => m.Type == type && m.Decision == decision) && DateTime.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromSeconds(2));
        await Task.Delay(Settle);
        return _seen.Where(m => m.Type == type && m.Decision == decision).Select(m => m.Json).ToList();
    }

    public async ValueTask DisposeAsync()
    {
        if (_bus is not null)
            await _bus.StopAsync();
        if (_provider is IAsyncDisposable disposable)
            await disposable.DisposeAsync();
    }
}

/// <summary>
/// AC-TBH-78 (PLAN-78, G-TBH-01, G-TBH-02) on the production-like stack, the applications on their roles under forced RLS: consent is a
/// dated record with its signed document that no edit touches; the emergency override exists for an urgent fitness recommendation only,
/// with a reason and a second clinician's review; a committee's decision needs its quorum and the director's approval and is published once,
/// with no clinical text; limited duties are an assignment request in HR.Movements and a compensation a request in Payroll with an explicit
/// amount; a revision cancels what is open on the original. Every scenario makes its own employees, consents and reports, posts every step
/// through the form its page renders, builds every date from today, and relies on no other; agency A's committee is found, or formed on its
/// pages. Time passes only by the indexed fixture AC-TBH-78-override-aged on the class's own override.
/// </summary>
[Trait("Plan", "78")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcTbh78MedicalDecisionTests
{
    private const string Ac = "AC-TBH-78";
    private const string Movements = "a-movements";
    private const string PayrollApprover = "payroll-approver";
    private const string PayrollProcessor = "payroll-processor";
    private static readonly Guid TenantA = AcceptanceSeedIds.AgencyAId;

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static Task<Sep60Scenario> StartWithCopiesAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [AcceptanceLeaverFixture.TemplatePersona], key, scenario, personas);

    private static string Tag(string key) => $"{key}-{Guid.NewGuid():N}"[..14];

    private static Task<string> Pay(string sql) => CustodyJourney.ScalarAsync("payroll_db", sql);

    private static Task<long> PayCount(string sql) => CustodyJourney.CountAsync("payroll_db", sql);

    private static Task<long> MovCount(string sql) => CustodyJourney.CountAsync("hr_movements_db", sql);

    private static Task<string> Mov(string sql) => CustodyJourney.ScalarAsync("hr_movements_db", sql);

    private static Task<string> CoreStatusAsync(Guid employee) =>
        CustodyJourney.ScalarAsync("hr_core_db", $"SELECT coalesce((SELECT \"CurrentStatus\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}'), 'none');");

    private static Task<long> EmploymentRecordsAsync(Guid employee) =>
        CustodyJourney.CountAsync("hr_core_db", $"SELECT count(*) FROM \"EmploymentRecords\" WHERE \"EmployeeId\"='{employee:D}';");

    private static Task<long> RecommendationsAsync(Guid employee) =>
        HealthCount($"SELECT count(*) FROM \"MedicalRecommendations\" WHERE \"EmployeeId\"='{employee:D}';");

    private static Task<long> PollAsync(Func<Task<long>> read, long expected) => CustodyJourney.PollAsync(read, expected, Window);

    private static Dictionary<string, string> Recommendation(Guid employee, string type, string details, bool emergency = false, string? reason = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["RecommendationType"] = type,
            ["Details"] = details
        };
        if (emergency)
        {
            fields["EmergencyOverride"] = "true";
            fields["OverrideReason"] = reason ?? "";
        }

        return fields;
    }

    private static Task<string> RecommendAsync(Dictionary<string, string> fields, string persona = Chair) =>
        PostAsync(persona, "ui/hr-health/MedicalRecommendations/Create", "Create", fields);

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac78a_Consent_is_recorded_with_its_document_untouched_by_an_edit_and_withdrawn_from_the_records_page()
    {
        var s = await StartAsync("78a", "Consent: recorded with its signed document from the record's page, untouched by the record's edit, withdrawn with a reason",
            Chair, NonClinical, DisciplineJourney.Custodian, DisciplineJourney.Central);
        var (employee, record) = await HireAsync(s.Recorder, Tag("78a"));
        var (bare, bareRecord) = await HireAsync(s.Recorder, Tag("78a-bare"));

        // Negatives first, on a record with no consent.
        await PostAsync(Chair, $"ui/hr-health/MedicalRecords/Edit/{bareRecord:D}", "Edit", new Dictionary<string, string>
        {
            ["MedicalHistory"] = $"{Ac}a: لا موافقة",
            ["ConsentGivenAt"] = DamascusClock.Input(DateTime.UtcNow.AddDays(-1)),
            ["ConsentPurpose"] = "موافقة مصطنعة",
            ["ConsentExpiresAt"] = DamascusClock.Input(DateTime.UtcNow.AddYears(1))
        });
        var craftedConsents = await HealthCount($"SELECT count(*) FROM \"MedicalConsents\" WHERE \"MedicalRecordId\"='{bareRecord:D}';");
        var craftedColumns = await HealthCount($"SELECT count(*) FROM \"MedicalRecords\" WHERE \"Id\"='{bareRecord:D}' AND \"ConsentGivenAt\" IS NOT NULL;");
        Assert.Equal((0L, 0L), (craftedConsents, craftedColumns));

        var noDocument = await PostAsync(Chair, RecordPage(bareRecord), "RecordConsent", new Dictionary<string, string>
        {
            ["Purpose"] = $"{Ac}a: بلا مستند",
            ["LastDay"] = Iso(Today().AddYears(1))
        });
        Assert.Equal(0, await HealthCount($"SELECT count(*) FROM \"MedicalConsents\" WHERE \"MedicalRecordId\"='{bareRecord:D}';"));
        Assert.Contains("المستند الموقّع للموافقة مطلوب", noDocument, StringComparison.Ordinal);

        await RecommendAsync(Recommendation(bare, "FitnessForDuty", $"{Ac}a: بلا موافقة"));
        var refusedRecommendations = await RecommendationsAsync(bare);
        Assert.Equal(0, refusedRecommendations);

        var forbidden = await PostDirectAsync(NonClinical, $"ui/hr-health/MedicalRecords/RecordConsent/{bareRecord:D}", new Dictionary<string, string>
        {
            ["Purpose"] = $"{Ac}a: من غير الطبيب",
            ["LastDay"] = Iso(Today().AddYears(1)),
            ["DocumentFileId"] = Guid.NewGuid().ToString("D")
        });
        s.Recorder.CaptureHttp("consent-by-non-clinical", "POST", $"/ui/hr-health/MedicalRecords/RecordConsent/{bareRecord:D}", (int)forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden);

        // The consent, its document registered with the file store for it.
        var consent = await ConsentAsync(s.Recorder, record, "78a");
        Assert.Equal(1, await ActiveConsentsAsync(record));
        var document = await Health($"SELECT \"DocumentFileId\"::text FROM \"MedicalConsents\" WHERE \"Id\"='{consent:D}';");
        var registered = await CustodyJourney.CountAsync("file_storage_db",
            $"SELECT count(*) FROM \"FileReferences\" WHERE \"FileId\"='{document}' AND \"HolderKey\" LIKE 'hr-health:MedicalConsent:{consent:N}:%';");
        Assert.Equal(1, registered);

        await RecommendAsync(Recommendation(employee, "FitnessForDuty", $"{Ac}a: لائق"));
        var issued = await RecommendationsAsync(employee);
        Assert.Equal(1, issued);
        Assert.Equal(0, await HealthCount($"SELECT count(*) FROM \"EmergencyOverrides\" WHERE \"EmployeeId\"='{employee:D}';"));

        // The record's edit leaves the consent's row as it was.
        var row = $"SELECT \"Purpose\" || '|' || \"GivenAt\"::text || '|' || coalesce(\"ExpiresAt\"::text,'-') || '|' || coalesce(\"DocumentFileId\"::text,'-') " +
                  $"|| '|' || coalesce(\"WithdrawnAt\"::text,'-') || '|' || xmin::text FROM \"MedicalConsents\" WHERE \"Id\"='{consent:D}';";
        var before = await Health(row);
        // PLAN-79 (P-9, P-12): the history is a protected value in the database — the page shows its text, the database only says it changed.
        var historyStored = $"SELECT coalesce(md5(\"MedicalHistory\"), 'none') FROM \"MedicalRecords\" WHERE \"Id\"='{record:D}';";
        var historyBefore = await Health(historyStored);
        await PostAsync(Chair, $"ui/hr-health/MedicalRecords/Edit/{record:D}", "Edit", new Dictionary<string, string>
        {
            ["MedicalHistory"] = $"{Ac}a: تعديل التاريخ الطبي",
            ["ConsentWithdrawnAt"] = DamascusClock.Input(DateTime.UtcNow),
            ["ConsentPurpose"] = "غرض معدَّل"
        });
        var afterEdit = await Health(row);
        Assert.Equal(before, afterEdit);
        // The edit itself was saved: only the consent stayed as it was.
        Assert.NotEqual(historyBefore, await Health(historyStored));
        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Chair))
            Assert.Contains($"{Ac}a: تعديل التاريخ الطبي", (await CustodyJourney.OpenAsync(http, RecordPage(record))).Html, StringComparison.Ordinal);
        Assert.Equal(1, await ActiveConsentsAsync(record));

        // The withdrawal, with its reason.
        await PostAsync(Chair, RecordPage(record), "WithdrawConsent", new Dictionary<string, string>
        {
            ["consentId"] = consent.ToString("D"),
            ["reason"] = $"{Ac}a: طلب الموظف"
        });
        var active = await ActiveConsentsAsync(record);
        Assert.Equal(0, active);
        var withdrawal = await Health($"SELECT coalesce(\"WithdrawalReason\", 'none') FROM \"MedicalConsents\" WHERE \"Id\"='{consent:D}';");
        Assert.Equal($"{Ac}a: طلب الموظف", withdrawal);

        s.Checks(new
        {
            employee,
            record,
            consent,
            document,
            registered,
            issued,
            consentUnchangedByEdit = before == afterEdit,
            activeAfterWithdrawal = active,
            withdrawal,
            negatives = new { bare, craftedConsents, craftedColumns, refusedRecommendations, nonClinical = (int)forbidden }
        });
        s.Steps("""
            1. Two employees hired by HR.Core's form; their medical records opened by HR.Health (psql).
            2. Negatives on the second, with no consent: a post to Edit carrying the four old consent fields → no consent row and the old
               columns empty; a consent posted with no document → refused («المستند الموقّع للموافقة مطلوب»), nothing saved; a recommendation
               with no active consent and no override → refused, none saved; a-health posts the consent's form → 403.
            3. a-file-custodian uploads the signed document; a-clinician records the consent on the record's page → active, its document a
               reference of the file store for that consent (psql). His fitness recommendation → saved, with no override.
            4. a-clinician edits the record (the post carries old consent fields) → the consent's row is the same row, unchanged (its fields
               and its row version).
            5. He withdraws it with a reason → no active consent; the reason recorded.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac78b_The_override_is_for_an_urgent_fitness_recommendation_with_a_reason_reviewed_by_another_clinician()
    {
        var s = await StartAsync("78b", "The emergency override: a fitness recommendation only, with a reason; reviewed by another clinician; the overdue marked",
            Chair, Member2, DisciplineJourney.Central);
        var (employee, _) = await HireAsync(s.Recorder, Tag("78b"));

        // Negatives first, on a record with no consent.
        await RecommendAsync(Recommendation(employee, "FitnessForDuty", $"{Ac}b: بلا سبب", emergency: true, reason: ""));
        await RecommendAsync(Recommendation(employee, "Retirement", $"{Ac}b: تقاعد", emergency: true, reason: "حالة عاجلة"));
        var refused = await RecommendationsAsync(employee);
        Assert.Equal(0, refused);

        await RecommendAsync(Recommendation(employee, "FitnessForDuty", $"{Ac}b: لياقة عاجلة", emergency: true, reason: $"{Ac}b: إسعاف ميداني"));
        Assert.Equal(1, await RecommendationsAsync(employee));
        var entry = await Health($"SELECT coalesce((SELECT \"Id\"::text || '|' || \"RecommendationId\"::text FROM \"EmergencyOverrides\" WHERE \"EmployeeId\"='{employee:D}'), 'none');");
        Assert.True(entry.Contains('|', StringComparison.Ordinal), "The override was not saved with its recommendation.");
        var overrideId = Guid.Parse(entry.Split('|')[0]);
        string ListPage() => "ui/hr-health/EmergencyOverrides";
        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Chair))
            Assert.Contains($"data-override-id=\"{overrideId:D}\"", (await CustodyJourney.OpenAsync(http, ListPage())).Html, StringComparison.Ordinal);

        // Negative: its user reviews it himself — the list renders no review for him, and a post is refused.
        Assert.False(await RendersAsync(Chair, ListPage(), $"Review/{overrideId:D}"));
        var own = await PostDirectAsync(Chair, $"ui/hr-health/EmergencyOverrides/Review/{overrideId:D}",
            new Dictionary<string, string> { ["Outcome"] = "0" }, tokenPage: ListPage());
        s.Recorder.CaptureHttp("review-own-override", "POST", $"/ui/hr-health/EmergencyOverrides/Review/{overrideId:D}", (int)own);
        Assert.Equal(0, await HealthCount($"SELECT count(*) FROM \"EmergencyOverrides\" WHERE \"Id\"='{overrideId:D}' AND \"ReviewedAt\" IS NOT NULL;"));

        await PostAsync(Member2, ListPage(), $"Review/{overrideId:D}", new Dictionary<string, string> { ["Outcome"] = "0" });
        var reviewer = await Health($"SELECT coalesce((SELECT \"ReviewedByName\" FROM \"EmergencyOverrides\" WHERE \"Id\"='{overrideId:D}' AND \"ReviewedAt\" IS NOT NULL), 'none');");
        Assert.Equal(UserName(Member2), reviewer);
        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Member2))
            Assert.DoesNotContain($"data-override-id=\"{overrideId:D}\"", (await CustodyJourney.OpenAsync(http, ListPage())).Html, StringComparison.Ordinal);

        // A second override, of another employee, moved back 73 hours by the fixture → marked past its deadline.
        var (other, _) = await HireAsync(s.Recorder, Tag("78b-late"));
        await RecommendAsync(Recommendation(other, "FitnessForDuty", $"{Ac}b: لياقة عاجلة ثانية", emergency: true, reason: $"{Ac}b: حالة طارئة"));
        var late = await Health($"SELECT coalesce((SELECT \"Id\"::text || '|' || \"RecommendationId\"::text FROM \"EmergencyOverrides\" WHERE \"EmployeeId\"='{other:D}'), 'none');");
        Assert.True(late.Contains('|', StringComparison.Ordinal), "The second override was not saved.");
        var lateId = Guid.Parse(late.Split('|')[0]);
        var fixture = await AgeOverrideAsync(s.Recorder, Guid.Parse(late.Split('|')[1]), 73);
        string row;
        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Member2))
        {
            var html = (await CustodyJourney.OpenAsync(http, ListPage())).Html;
            var start = html.IndexOf($"data-override-id=\"{lateId:D}\"", StringComparison.Ordinal);
            Assert.True(start >= 0, "The aged override is not on the list.");
            row = html[start..html.IndexOf("</tr>", start, StringComparison.Ordinal)];
        }

        var overdue = row.Contains("تجاوزت مهلة المراجعة", StringComparison.Ordinal);
        Assert.True(overdue, "The aged override is not marked past its deadline.");
        // Nothing is left for another class: the second override is reviewed too (an objection, with its note).
        await PostAsync(Member2, ListPage(), $"Review/{lateId:D}", new Dictionary<string, string> { ["Outcome"] = "1", ["Note"] = $"{Ac}b: اعتراض للاختبار" });
        var objected = await HealthCount($"SELECT count(*) FROM \"EmergencyOverrides\" WHERE \"Id\"='{lateId:D}' AND \"ReviewOutcome\"=1;");
        Assert.Equal(1, objected);
        Assert.Equal(1, await RecommendationsAsync(other));

        s.Checks(new { employee, refused, overrideId, ownReviewStatus = (int)own, reviewer, other, lateId, overdue, objected, fixture });
        s.Steps("""
            1. An employee hired by HR.Core's form, with no consent. Negatives: an override with no reason, and an override on a retirement
               recommendation → refused, no recommendation saved (psql).
            2. a-clinician issues a «لياقة للعمل» recommendation with the override and a reason → saved, its override saved with it and on the
               list that awaits a review. Negative: the list renders him no review of his own override; his post is refused, nothing reviewed.
            3. a-clinician-2 reviews it from the list → reviewed by him, and gone from the list.
            4. A second override, of another employee, moved back 73 hours by the indexed fixture AC-TBH-78-override-aged → the list marks it
               «تجاوزت مهلة المراجعة». a-clinician-2 then objects to it with a note (recorded; the recommendation stays).
            """);
        s.Recorder.WriteResult("Pass");
    }

    private static async Task<object> AgeOverrideAsync(EvidenceRecorder recorder, Guid recommendation, int hours)
    {
        var (exit, output) = await AcceptanceMessagingHelper.RunScriptAsync("acceptance-tbh078-age-override.ps1",
            ("TenantId", TenantA.ToString("D")), ("RecommendationId", recommendation.ToString("D")), ("Hours", hours.ToString(CultureInfo.InvariantCulture)),
            ("EvidenceDir", recorder.Folder));
        Assert.True(exit == 0, $"acceptance-tbh078-age-override.ps1 failed: {output}");
        using var report = AcceptanceMessagingHelper.TryParseJson(output);
        Assert.NotNull(report);
        return AcceptanceFixtureEvidence.Expect(report.RootElement.GetProperty("fixture"), "AC-TBH-78-override-aged");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac78c_A_decision_needs_its_quorum_and_the_directors_approval_and_is_published_once_with_no_clinical_text()
    {
        var s = await StartAsync("78c", "The committee: a quorum of its sitting members with the chair, the director's approval by one who neither made nor attended it, one message with no findings",
            Chair, Member2, Member3, Director, NonClinical, DisciplineJourney.Custodian, DisciplineJourney.Central);
        var committee = await CommitteeAsync(s.Recorder);
        var (employee, record) = await HireAsync(s.Recorder, Tag("78c"));
        await ConsentAsync(s.Recorder, record, "78c");
        var (_, bareRecord) = await HireAsync(s.Recorder, Tag("78c-bare"));
        var findings = $"{Ac}c نتائج سريرية مختلقة {Guid.NewGuid():N}";
        var fields = ReportFields(committee, "LimitedDuties", findings, new Dictionary<string, string> { ["DutyFirstDay"] = Iso(Today().AddDays(7)) });

        // Negatives first.
        var nonClinical = await PostDirectAsync(NonClinical, "ui/hr-health/MedicalCommitteeReports/Create",
            new Dictionary<string, string>(fields) { ["MedicalRecordId"] = record.ToString("D") });
        s.Recorder.CaptureHttp("proposal-by-non-clinical", "POST", "/ui/hr-health/MedicalCommitteeReports/Create", (int)nonClinical);
        Assert.Equal(HttpStatusCode.Forbidden, nonClinical);
        var (noConsent, _) = await ProposeAsync(bareRecord, fields);
        Assert.Equal(Guid.Empty, noConsent);

        var (report, proposed) = await ProposeAsync(record, fields);
        Assert.True(report != Guid.Empty, $"The report was not proposed: {AcS2s42TrustBoundaryTests.Alerts(proposed)}");
        await AttendAsync(report, votesFor: true, Chair, Member2);
        var shortClose = await PostAsync(Chair, ReportPage(report), "CloseSession");
        var afterShortClose = await StatusAsync(report);
        Assert.Equal(Draft, afterShortClose);
        Assert.Contains("لم يكتمل النصاب", shortClose, StringComparison.Ordinal);
        Assert.False(await RendersAsync(Director, ReportPage(report), "Approve"));
        var draftApproval = await PostDirectAsync(Director, $"ui/hr-health/MedicalCommitteeReports/Approve/{report:D}", tokenPage: ReportPage(report));
        var afterDraftApproval = await StatusAsync(report);
        Assert.Equal(Draft, afterDraftApproval);

        await AttendAsync(report, votesFor: true, Member3);
        await PostAsync(Chair, ReportPage(report), "CloseSession");
        Assert.Equal(QuorumReached, await StatusAsync(report));
        var byMaker = await PostDirectAsync(Chair, $"ui/hr-health/MedicalCommitteeReports/Approve/{report:D}", tokenPage: ReportPage(report));
        s.Recorder.CaptureHttp("approval-by-maker", "POST", $"/ui/hr-health/MedicalCommitteeReports/Approve/{report:D}", (int)byMaker);
        Assert.Equal(HttpStatusCode.Forbidden, byMaker);

        IReadOnlyList<string> messages;
        await using (var tap = await MedicalBusTap.StartAsync())
        {
            await PostAsync(Director, ReportPage(report), "Approve");
            Assert.Equal(Approved, await StatusAsync(report));
            messages = await tap.SeenAsync("issued", report, Window);
        }

        var message = Assert.Single(messages);
        string notes;
        using (var doc = JsonDocument.Parse(message))
        {
            notes = doc.RootElement.GetProperty("Notes").GetString() ?? "";
            Assert.True(notes.Length == 0, "The decision's message carries notes.");
            Assert.Equal("LIMITED_DUTIES", doc.RootElement.GetProperty("MedicalRef").GetString());
            Assert.Equal(report, doc.RootElement.GetProperty("DecisionId").GetGuid());
        }

        var findingsInMessage = message.Contains(findings, StringComparison.Ordinal) || message.Contains("نتائج سريرية", StringComparison.Ordinal);
        Assert.False(findingsInMessage, "The findings travelled in the decision's message.");

        // Negative: the maker's edit of the approved report — no edit link on its page, and a post changes nothing.
        var findingsStored = await Health($"SELECT md5(\"Findings\") FROM \"MedicalCommitteeReports\" WHERE \"Id\"='{report:D}';");
        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Chair))
            Assert.DoesNotContain($"MedicalCommitteeReports/Edit/{report:D}", (await CustodyJourney.OpenAsync(http, ReportPage(report))).Html, StringComparison.Ordinal);
        var edit = await PostDirectAsync(Chair, $"ui/hr-health/MedicalCommitteeReports/Edit/{report:D}",
            new Dictionary<string, string>(fields) { ["Findings"] = $"{Ac}c: تعديل بعد الاعتماد", ["Recommendation"] = "Retirement" }, tokenPage: ReportPage(report));
        // PLAN-79 (P-9, P-12): the findings are a protected value — the database says they did not change, the page shows their text.
        var after = await Health($"SELECT md5(\"Findings\") || '|' || \"Recommendation\"::text || '|' || \"Status\"::text FROM \"MedicalCommitteeReports\" WHERE \"Id\"='{report:D}';");
        Assert.Equal($"{findingsStored}|1|{Approved}", after);
        using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Chair))
            Assert.Contains(findings, (await CustodyJourney.OpenAsync(http, ReportPage(report))).Html, StringComparison.Ordinal);

        s.Checks(new
        {
            committee,
            employee,
            record,
            report,
            messages = messages.Count,
            notesLength = notes.Length,
            findingsInMessage,
            negatives = new { nonClinical = (int)nonClinical, noConsent, afterShortClose, afterDraftApproval, draftApproval = (int)draftApproval, byMaker = (int)byMaker, edit = (int)edit, after }
        });
        s.Steps("""
            1. Agency A's committee (found, or formed on its pages: the director creates it, the three clinicians ask to join, he confirms them
               and names a-clinician its chair). An employee hired by HR.Core's form, his consent recorded with its document.
            2. Negatives first: a-health posts the proposal → 403; a report proposed for a record with no consent → refused.
            3. a-clinician proposes «مهام محدودة» with findings the class makes up. With two members present the closing is refused
               («لم يكتمل النصاب»), the director's page renders no approval of the draft and his post leaves it a draft. The third member
               attends; the session closes → QuorumReached. Negative: a-clinician, its maker, posts the approval → 403.
            4. The director approves → Approved, and exactly one IMedicalDecisionIssued on the bus (a temporary endpoint): its Notes empty, its
               decision id the report's, and the findings' text nowhere in it.
            5. Negative: the maker's edit of the approved report — no form; a post changes nothing (psql).
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac78d_Limited_duties_are_an_assignment_request_in_HR_Movements_and_nothing_in_HR_Core()
    {
        var s = await StartAsync("78d", "Limited duties: one pending request in HR.Movements naming the decision; no separation; HR.Core's records and status unchanged; the movements office approves",
            Chair, Member2, Member3, Director, Movements, DisciplineJourney.Custodian, DisciplineJourney.Central);
        var committee = await CommitteeAsync(s.Recorder);
        var (employee, record) = await HireAsync(s.Recorder, Tag("78d"));
        await ConsentAsync(s.Recorder, record, "78d");
        var records = await EmploymentRecordsAsync(employee);
        var status = await CoreStatusAsync(employee);

        var first = Today().AddDays(7);
        var report = await DecisionAsync(s.Recorder, committee, record, "LimitedDuties", $"{Ac}d: نتائج", new Dictionary<string, string>
        {
            ["DutyFirstDay"] = Iso(first),
            ["DutyReviewDay"] = Iso(first.AddDays(90))
        });
        var requestsOf = $"SELECT count(*) FROM \"MedicalDutyAdjustmentRequests\" WHERE \"EmployeeId\"='{employee:D}' AND \"DecisionId\"='{report:D}'";
        Assert.Equal(1, await PollAsync(() => MovCount(requestsOf + " AND \"Status\"=0;"), 1));
        var request = Guid.Parse(await Mov($"SELECT \"Id\"::text FROM \"MedicalDutyAdjustmentRequests\" WHERE \"DecisionId\"='{report:D}';"));
        var days = await Mov($"SELECT \"FirstDay\"::text || '|' || coalesce(\"ReviewDay\"::text,'-') || '|' || \"Kind\"::text FROM \"MedicalDutyAdjustmentRequests\" WHERE \"Id\"='{request:D}';");
        Assert.Equal($"{Iso(first)}|{Iso(first.AddDays(90))}|0", days);
        Assert.Equal(0, await SeparationJourney.RecordsOfAsync(employee));
        Assert.Equal(records, await EmploymentRecordsAsync(employee));
        Assert.Equal(status, await CoreStatusAsync(employee));

        await PostAsync(Movements, $"ui/hr-movements/MedicalDutyAdjustments/Details/{request:D}", "Approve");
        var approved = await MovCount($"SELECT count(*) FROM \"MedicalDutyAdjustmentRequests\" WHERE \"Id\"='{request:D}' AND \"Status\"=1;");
        Assert.Equal(1, approved);
        await Task.Delay(TimeSpan.FromSeconds(10));
        var separations = await SeparationJourney.RecordsOfAsync(employee);
        Assert.Equal(0, separations);
        var recordsAfter = await EmploymentRecordsAsync(employee);
        var statusAfter = await CoreStatusAsync(employee);
        Assert.Equal((records, status), (recordsAfter, statusAfter));
        Assert.Equal(1, await MovCount(requestsOf + ";"));

        s.Checks(new { committee, employee, report, request, days, separations, employmentRecords = recordsAfter, employeeStatus = statusAfter, approved });
        s.Steps("""
            1. Agency A's committee; an employee hired by HR.Core's form, his consent recorded; his employment records and status read (psql).
            2. A decision «مهام محدودة» (first day today + 7, review day 90 days later) proposed, attended by the three, closed and approved by
               the director → within 240 s one Pending request in HR.Movements for him, naming the decision, with its days (psql).
            3. No separation record; his employment records in HR.Core are the ones he had and his status is unchanged.
            4. a-movements approves it from its page → Approved; HR.Core is still unchanged; still one request for the decision.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac78e_A_compensation_is_a_request_with_its_explicit_amount_paid_once_and_withdrawn_by_a_revision()
    {
        var s = await StartWithCopiesAsync("78e", "A compensation: a request in Payroll with the decision's amount, approved by Payroll's approver, paid once by the class's run, a republished message changes nothing, a revision rejects the adjustment",
            Chair, Member2, Member3, Director, PayrollApprover, PayrollProcessor, DisciplineJourney.Custodian);
        var committee = await CommitteeAsync(s.Recorder);
        var copy = await AcceptanceLeaverFixture.HiredAsync($"78e{Guid.NewGuid():N}"[..10], Today().AddDays(-60), s.Recorder);
        var employee = copy.EmployeeId;
        var record = await RecordOfAsync(employee);
        await ConsentAsync(s.Recorder, record, "78e");
        const decimal amount = 254321.50m;
        var reference = $"{Ac}e: المادة 12 من نظام الاختبار";

        // Negatives first: no amount, and no legal reference → refused.
        var (noAmount, _) = await ProposeAsync(record, ReportFields(committee, "Compensation", $"{Ac}e: نتائج",
            new Dictionary<string, string> { ["CompensationLegalReference"] = reference }));
        var (noReference, _) = await ProposeAsync(record, ReportFields(committee, "Compensation", $"{Ac}e: نتائج",
            new Dictionary<string, string> { ["CompensationAmount"] = amount.ToString(CultureInfo.InvariantCulture) }));
        Assert.Equal((Guid.Empty, Guid.Empty), (noAmount, noReference));

        var report = await DecisionAsync(s.Recorder, committee, record, "Compensation", $"{Ac}e: نتائج", new Dictionary<string, string>
        {
            ["CompensationAmount"] = amount.ToString(CultureInfo.InvariantCulture),
            ["CompensationLegalReference"] = reference
        });
        var requests = $"SELECT count(*) FROM \"MedicalCompensationRequests\" WHERE \"DecisionId\"='{report:D}'";
        Assert.Equal(1, await PollAsync(() => PayCount(requests + $" AND \"Status\"=0 AND \"Amount\"={amount.ToString(CultureInfo.InvariantCulture)};"), 1));
        var request = Guid.Parse(await Pay($"SELECT \"Id\"::text FROM \"MedicalCompensationRequests\" WHERE \"DecisionId\"='{report:D}';"));

        await PostAsync(PayrollApprover, $"ui/payroll/MedicalCompensationRequests/Details/{request:D}", "Approve");
        var adjustments = $"SELECT count(*) FROM \"PayrollAdjustments\" WHERE \"EmployeeId\"='{employee:D}' AND \"AdjustmentReason\" LIKE '%MedicalDecision-{report:D}%'";
        Assert.Equal(1, await PayCount(requests + " AND \"Status\"=1;"));
        Assert.Equal(1, await PayCount(adjustments + " AND \"ApprovalStatus\"='Approved';"));
        var adjustment = Guid.Parse(await Pay($"SELECT \"AdjustmentId\"::text FROM \"MedicalCompensationRequests\" WHERE \"Id\"='{request:D}';"));

        using var processor = await AcceptanceHarness.CreatePayrollClientAsync(AcceptanceHarness.RequirePersona(PayrollProcessor), Guid.NewGuid().ToString("D"));
        string? run = null;
        long lines;
        string lineAmount;
        DateOnly month;
        try
        {
            await AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(TenantA.ToString("D"));
            (month, run, _) = await AcceptancePayrollMonths.CreateRunAsync(processor, s.Recorder, "78e", AcceptancePayrollMonths.WindowOf(Ac));
            using (var calculated = await processor.PostAsync($"api/payroll/runs/{run}/calculate", JsonContent.Create(new { })))
            {
                var body = await calculated.Content.ReadAsStringAsync();
                s.Recorder.CaptureHttp("calculate", "POST", $"/api/payroll/runs/{run}/calculate", (int)calculated.StatusCode, body.Length > 300 ? body[..300] : body);
                Assert.True(calculated.StatusCode == HttpStatusCode.OK, $"The calculation answered {(int)calculated.StatusCode}: {body}");
            }

            var components = "FROM \"SalaryLineComponents\" c JOIN \"SalaryLines\" l ON l.\"Id\" = c.\"SalaryLineId\" " +
                             $"WHERE l.\"PayrollRunId\"='{run}' AND l.\"EmployeeId\"='{employee:D}' AND c.\"ReferenceId\"='{adjustment:D}'";
            lines = await PayCount($"SELECT count(*) {components};");
            lineAmount = await Pay($"SELECT coalesce((SELECT c.\"Amount\"::text {components} LIMIT 1), 'none');");
            Assert.Equal(1, lines);
            Assert.Equal(amount, decimal.Parse(lineAmount, CultureInfo.InvariantCulture));
        }
        finally
        {
            if (run is not null)
                await AcceptancePayrollMonths.CancelRunAsync(processor, s.Recorder, "78e-cancel", run, "AC-TBH-78e: a calculation to read the compensation's line");
        }

        // Negative: the decision's message published again under a new message id → still one request and one adjustment.
        await AcceptanceMessagingHelper.PublishMovementMessageAsync<IMedicalDecisionIssued>(new
        {
            EmployeeId = employee,
            EffectiveDate = Today().ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            MedicalRef = "COMPENSATION",
            Notes = string.Empty,
            SourceSystem = "HR.Health",
            CorrelationId = report.ToString(),
            DecisionId = (Guid?)report,
            CompensationAmount = (decimal?)amount,
            LegalReference = reference
        }, TenantA);
        await Task.Delay(TimeSpan.FromSeconds(30));
        var requestsAfter = await PayCount(requests + ";");
        var adjustmentsAfter = await PayCount(adjustments + ";");
        Assert.Equal((1L, 1L), (requestsAfter, adjustmentsAfter));

        // The committee revises its own decision to «أخرى»: the request cancelled and the adjustment no run holds rejected with the note.
        var revision = await DecisionAsync(s.Recorder, committee, record, "Other", $"{Ac}e: مراجعة", revises: report,
            revisionReason: $"{Ac}e: عُدل التعويض");
        Assert.Equal(1, await PollAsync(() => PayCount(requests + " AND \"Status\"=3;"), 1));
        var rejected = await PayCount($"SELECT count(*) FROM \"PayrollAdjustments\" WHERE \"Id\"='{adjustment:D}' AND \"ApprovalStatus\"='Rejected' " +
                                      $"AND \"DecisionNote\" LIKE '%MedicalDecision-{revision:D}%' AND \"PayrollRunId\" IS NULL;");
        Assert.Equal(1, rejected);

        s.Checks(new
        {
            committee,
            employee,
            report,
            request,
            amount,
            reference,
            adjustment,
            month = AcceptancePayrollMonths.Ym(month),
            run,
            lines,
            lineAmount,
            republished = new { requests = requestsAfter, adjustments = adjustmentsAfter },
            revision,
            adjustmentRejected = rejected,
            negatives = new { noAmount = noAmount == Guid.Empty, noReference = noReference == Guid.Empty }
        });
        s.Steps("""
            1. Agency A's committee; an employee hired by the hire path with a priced pay profile (AcceptanceLeaverFixture.HiredAsync), his medical
               record opened by HR.Health and his consent recorded.
            2. Negatives first: a compensation proposed with no amount, and one with no legal reference → refused, none saved.
            3. A decision «تعويض» with its amount and legal reference → within 240 s one Pending request in Payroll with that amount (psql).
               e2e-payroll-approver approves it from its page → one approved adjustment.
            4. e2e-payroll-processor calculates the regular run of the class's month (2033-01..06, the first with no live regular run) → the
               employee's line carries that amount exactly once; the run is cancelled through PLAN-56's API.
            5. Negative: the decision's message published again under a new message id → still one request and one adjustment.
            6. The committee revises its own decision to «أخرى» (proposed, attended, closed, approved) → the request Cancelled and the
               adjustment rejected with the revision's note: nothing is left for a later class's run to pay.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac78f_A_revision_cancels_the_retirements_draft_and_the_original_says_it_was_revised()
    {
        var s = await StartWithCopiesAsync("78f", "A revision: a retirement's Medical Draft cancelled by the committee's approved revision to a return to work, one IMedicalDecisionRevised, the original marked revised",
            Chair, Member2, Member3, Director, DisciplineJourney.Custodian);
        var committee = await CommitteeAsync(s.Recorder);
        var copy = await AcceptanceLeaverFixture.CreateAsync(AcceptanceLeaverFixture.TemplatePersona, s.Recorder, Ac);
        var employee = copy.EmployeeId;
        Guid? separation = null;
        List<string> leftovers;
        object checks;
        try
        {
            var record = await RecordOfAsync(employee);
            await ConsentAsync(s.Recorder, record, "78f");
            var report = await DecisionAsync(s.Recorder, committee, record, "Retirement", $"{Ac}f: نتائج",
                new Dictionary<string, string> { ["EffectiveDate"] = Iso(Today().AddDays(30)) });
            var deadline = DateTime.UtcNow + Window;
            while ((separation = await SeparationJourney.OpenRecordOfAsync(employee)) is null && DateTime.UtcNow < deadline)
                await Task.Delay(TimeSpan.FromSeconds(3));
            Assert.True(separation is not null, $"No Medical Draft within {Window.TotalSeconds:0} s.");
            var draft = await SeparationJourney.ReadAsync(SeparationJourney.Contracts,
                $"SELECT \"SeparationType\" || '|' || \"Status\" || '|' || \"SourceKind\" || '|' || \"SourceEntityId\"::text FROM \"SeparationRecords\" WHERE \"Id\"='{separation:D}';");
            Assert.Equal($"Medical|Draft|Health|{report:D}", draft);
            Assert.Equal("0", await CoreStatusAsync(employee));

            IReadOnlyList<string> revised;
            Guid revision;
            await using (var tap = await MedicalBusTap.StartAsync())
            {
                revision = await DecisionAsync(s.Recorder, committee, record, "ReturnToWork", $"{Ac}f: مراجعة", revises: report,
                    revisionReason: $"{Ac}f: تحسن الحالة");
                revised = await tap.SeenAsync("revised", report, Window);
            }

            var message = Assert.Single(revised);
            using (var doc = JsonDocument.Parse(message))
            {
                Assert.Equal(revision, doc.RootElement.GetProperty("RevisionId").GetGuid());
                Assert.Equal("MEDICAL_RETIREMENT", doc.RootElement.GetProperty("OriginalMedicalRef").GetString());
            }

            var cancelled = $"SELECT count(*) FROM \"SeparationRecords\" WHERE \"Id\"='{separation:D}' AND \"Status\"='Cancelled' " +
                            "AND \"CancellationReason\" LIKE '%عُدّل القرار الطبي بقرار مراجعة من اللجنة الطبية%'";
            var draftCancelled = await PollAsync(() => CustodyJourney.CountAsync("hr_contracts_db", cancelled + ";"), 1);
            Assert.Equal(1, draftCancelled);
            string originalPage;
            using (var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Chair))
                originalPage = (await CustodyJourney.OpenAsync(http, ReportPage(report))).Html;
            var originalMarked = originalPage.Contains("عُدّل هذا القرار", StringComparison.Ordinal);
            Assert.True(originalMarked, "The original's page does not say it was revised.");
            Assert.Equal(revision.ToString("D"), await Health($"SELECT coalesce(\"RevisedByReportId\"::text, 'none') FROM \"MedicalCommitteeReports\" WHERE \"Id\"='{report:D}';"));
            Assert.Equal(1, await HealthCount($"SELECT count(*) FROM \"HealthRetirementRecords\" WHERE \"ReportId\"='{report:D}' AND \"WithdrawnAt\" IS NOT NULL;"));
            var status = await CoreStatusAsync(employee);
            Assert.Equal("0", status);
            Assert.Null(await SeparationJourney.OpenRecordOfAsync(employee));

            // Negatives: a second revision of the original, and a revision of a report that is still a draft → refused.
            var (second, _) = await ProposeAsync(record, ReportFields(committee, "Other", $"{Ac}f: مراجعة ثانية",
                new Dictionary<string, string> { ["RevisionReason"] = "ثانية" }), revises: report);
            var (draftReport, _) = await ProposeAsync(record, ReportFields(committee, "Other", $"{Ac}f: مسودة"));
            Assert.True(draftReport != Guid.Empty, "The draft for the last negative was not proposed.");
            var (ofDraft, _) = await ProposeAsync(record, ReportFields(committee, "Other", $"{Ac}f: مراجعة مسودة",
                new Dictionary<string, string> { ["RevisionReason"] = "مسودة" }), revises: draftReport);
            Assert.Equal((Guid.Empty, Guid.Empty), (second, ofDraft));

            checks = new
            {
                committee,
                employee,
                report,
                separation,
                draft,
                revision,
                revisedMessages = revised.Count,
                draftCancelled,
                originalMarked,
                employeeStatus = status,
                negatives = new { secondRevision = second == Guid.Empty, revisionOfADraft = ofDraft == Guid.Empty }
            };
        }
        finally
        {
            leftovers = await SeparationJourney.CancelLeftoversAsync(s.Recorder, separation);
        }

        Assert.Empty(leftovers);
        s.Checks(checks);
        s.Steps("""
            1. Agency A's committee; a law50 copy (as AC-SEP-61f makes them), its medical record opened by HR.Health and its consent recorded.
            2. A decision «تقاعد» proposed, attended, closed and approved → within 240 s a Medical Draft whose source is the report; the employee
               Active.
            3. The committee revises it to «عودة للعمل» with a reason, the director approves → exactly one IMedicalDecisionRevised (a temporary
               endpoint); within 240 s the Draft is cancelled with the revision's reason; the original's page says it was revised and its
               retirement file is withdrawn; the employee is still Active, with no open separation.
            4. Negatives: a second revision of the original → refused; a revision of a report that is still a draft → refused.
            """);
        s.Recorder.WriteResult("Pass");
    }
}
