using System.Globalization;
using System.Net;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-78: the medical committee through the pages its people use — shared by AC-TBH-78 and AC-SEP-61f. It forms agency A's committee when
/// none can sit (the director creates it, the three clinicians ask to join, he confirms them and names a-clinician its chair) and finds it on
/// a later run; it gives a record its consent with a document the file custodian uploaded; and it takes a report from its proposal to the
/// director's approval. Every step is posted through the form its page renders: a missing button fails the scenario.
/// </summary>
internal static class MedicalCommitteeJourney
{
    public const string Chair = "a-clinician";
    public const string Member2 = "a-clinician-2";
    public const string Member3 = "a-clinician-3";
    public const string Director = "a-health-director";
    public const string NonClinical = "a-health";
    public const string HealthDb = "hr_health_db";
    public const string CommitteeName = "اللجنة الطبية لاختبارات القبول — الجهة أ";

    public static readonly string[] Members = [Chair, Member2, Member3];
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(240);

    // HR.Health.Domain.Enums.MedicalCommitteeReportStatus.
    public const int Draft = 0;
    public const int QuorumReached = 1;
    public const int Approved = 2;
    public const int Rejected = 3;

    public static string UserName(string persona) => AcceptanceHarness.RequirePersona(persona).Username;

    public static string RecordPage(Guid record) => $"ui/hr-health/MedicalRecords/Details/{record:D}";

    public static string ReportPage(Guid report) => $"ui/hr-health/MedicalCommitteeReports/Details/{report:D}";

    public static string CommitteePage(Guid committee) => $"ui/hr-health/MedicalCommittees/Details/{committee:D}";

    public static Task<string> Health(string sql) => CustodyJourney.ScalarAsync(HealthDb, sql);

    public static Task<long> HealthCount(string sql) => CustodyJourney.CountAsync(HealthDb, sql);

    public static DateOnly Today() => DisciplineJourney.Today();

    public static string Iso(DateOnly day) => DisciplineJourney.Iso(day);

    /// <summary>Posts the form <paramref name="page"/> renders for <paramref name="action"/> as <paramref name="persona"/>; answers the page after.</summary>
    public static async Task<string> PostAsync(string persona, string page, string action, IReadOnlyDictionary<string, string>? fields = null)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.PostFormAsync(http, page, action, fields);
    }

    public static async Task<bool> RendersAsync(string persona, string page, string action)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.HasFormAsync(http, page, action);
    }

    /// <summary>
    /// A post with the antiforgery token of a page <paramref name="persona"/> can open (the module's dashboard), for a negative whose own
    /// page he may not see; answers the status.
    /// </summary>
    public static async Task<HttpStatusCode> PostDirectAsync(string persona, string url, IReadOnlyDictionary<string, string>? fields = null,
        string tokenPage = "ui/hr-health/Dashboard")
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        var (opened, html) = await CustodyJourney.OpenAsync(http, tokenPage);
        Assert.True(opened == HttpStatusCode.OK, $"GET {tokenPage} as {persona}: {(int)opened}");
        var form = new Dictionary<string, string>(fields ?? new Dictionary<string, string>())
        {
            ["__RequestVerificationToken"] = AcMsg40AtomicPublishingTests.RequireAntiforgeryToken(html)
        };
        using var posted = await http.PostAsync(url, new FormUrlEncodedContent(form));
        return posted.StatusCode;
    }

    /// <summary>The medical record HR.Health opened for a new employee (EmployeeCreatedConsumer), within the window.</summary>
    public static async Task<Guid> RecordOfAsync(Guid employee)
    {
        var deadline = DateTime.UtcNow + Window;
        while (true)
        {
            var id = await Health(
                $"SELECT coalesce((SELECT \"Id\"::text FROM \"MedicalRecords\" WHERE \"EmployeeId\"='{employee:D}' AND NOT \"IsCancelled\" ORDER BY \"CreatedAt\" LIMIT 1), 'none');");
            if (Guid.TryParse(id, out var record))
                return record;
            Assert.True(DateTime.UtcNow < deadline, $"HR.Health opened no medical record for {employee:D} within {Window.TotalSeconds:0} s.");
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }

    /// <summary>An employee hired by HR.Core's form and classified in law50, with the medical record HR.Health opened for him.</summary>
    public static async Task<(Guid Employee, Guid Record)> HireAsync(EvidenceRecorder recorder, string tag)
    {
        var employee = await DisciplineJourney.HireAsync(recorder, tag);
        return (employee, await RecordOfAsync(employee));
    }

    public static Task<long> ActiveConsentsAsync(Guid record) =>
        HealthCount($"SELECT count(*) FROM \"MedicalConsents\" WHERE \"MedicalRecordId\"='{record:D}' AND \"WithdrawnAt\" IS NULL " +
                    "AND \"GivenAt\" <= now() AND (\"ExpiresAt\" IS NULL OR \"ExpiresAt\" > now());");

    /// <summary>a-clinician records a consent on the record's page with a document the file custodian uploaded; answers the consent.</summary>
    public static async Task<Guid> ConsentAsync(EvidenceRecorder recorder, Guid record, string tag, string persona = Chair)
    {
        var document = await DisciplineJourney.UploadAsync(recorder, $"tbh078-consent-{tag}");
        var page = await PostAsync(persona, RecordPage(record), "RecordConsent", new Dictionary<string, string>
        {
            ["Purpose"] = $"متابعة اللياقة الوظيفية وقرار اللجنة الطبية — {tag}",
            ["LastDay"] = Iso(Today().AddYears(1)),
            ["DocumentFileId"] = document.ToString("D")
        });
        var consent = await Health(
            $"SELECT coalesce((SELECT \"Id\"::text FROM \"MedicalConsents\" WHERE \"MedicalRecordId\"='{record:D}' AND \"DocumentFileId\"='{document:D}'), 'none');");
        Assert.True(Guid.TryParse(consent, out var id), $"No consent on {tag}'s record: {AcS2s42TrustBoundaryTests.Alerts(page)}");
        return id;
    }

    private static string MembershipSql(string persona, DateOnly today) =>
        $"m.\"UserName\"='{UserName(persona)}' AND m.\"ConfirmedAt\" IS NOT NULL AND m.\"RemovedAt\" IS NULL AND m.\"FirstDay\" <= '{Iso(today)}' " +
        $"AND (m.\"LastDay\" IS NULL OR m.\"LastDay\" >= '{Iso(today)}')";

    /// <summary>Agency A's committee in which the three clinicians sit today, a-clinician its chair; 'none' when there is none.</summary>
    private static Task<string> SittingCommitteeAsync()
    {
        var today = Today();
        var tenant = AcceptanceSeedIds.AgencyAId.ToString("D");
        var sitting = string.Join(" AND ", Members.Select(p =>
            $"EXISTS (SELECT 1 FROM \"MedicalCommitteeMembers\" m WHERE m.\"CommitteeId\"=c.\"Id\" AND {MembershipSql(p, today)}" +
            (p == Chair ? " AND m.\"IsChair\")" : ")")));
        return Health($"SELECT coalesce((SELECT c.\"Id\"::text FROM \"MedicalCommittees\" c WHERE c.\"TenantId\"='{tenant}' AND c.\"ClosedAt\" IS NULL " +
                      $"AND {sitting} ORDER BY c.\"FormedAt\" LIMIT 1), 'none');");
    }

    /// <summary>
    /// Agency A's committee that can sit today with the three clinicians, a-clinician its chair: found, or formed on the pages — the director
    /// creates it, each clinician asks to join from its page, the director confirms each request and names the chair.
    /// </summary>
    public static async Task<Guid> CommitteeAsync(EvidenceRecorder recorder)
    {
        if (Guid.TryParse(await SittingCommitteeAsync(), out var found))
        {
            recorder.CaptureHttp("committee-found", "FIXTURE", "/journey/medical-committee", 200, new { committee = found, formed = false });
            return found;
        }

        var name = $"{CommitteeName} {DateTime.UtcNow:yyyyMMddHHmmss}";
        var created = await PostAsync(Director, "ui/hr-health/MedicalCommittees/Create", "Create", new Dictionary<string, string> { ["name"] = name });
        var text = await Health($"SELECT coalesce((SELECT \"Id\"::text FROM \"MedicalCommittees\" WHERE \"Name\"='{name}'), 'none');");
        Assert.True(Guid.TryParse(text, out var committee), $"The director formed no committee: {AcS2s42TrustBoundaryTests.Alerts(created)}");

        foreach (var member in Members)
            await PostAsync(member, CommitteePage(committee), "RequestToJoin");
        Assert.Equal(3, await HealthCount($"SELECT count(*) FROM \"MedicalCommitteeMembers\" WHERE \"CommitteeId\"='{committee:D}' AND \"RemovedAt\" IS NULL;"));

        foreach (var member in Members)
        {
            var id = await Health(
                $"SELECT \"Id\"::text FROM \"MedicalCommitteeMembers\" WHERE \"CommitteeId\"='{committee:D}' AND \"UserName\"='{UserName(member)}' AND \"RemovedAt\" IS NULL;");
            await PostAsync(Director, CommitteePage(committee), "Confirm", new Dictionary<string, string>
            {
                ["memberId"] = id,
                ["firstDay"] = Iso(Today())
            });
        }

        var chair = await Health(
            $"SELECT \"Id\"::text FROM \"MedicalCommitteeMembers\" WHERE \"CommitteeId\"='{committee:D}' AND \"UserName\"='{UserName(Chair)}' AND \"RemovedAt\" IS NULL;");
        var named = await PostAsync(Director, CommitteePage(committee), "SetChair", new Dictionary<string, string> { ["memberId"] = chair });
        Assert.True(await SittingCommitteeAsync() == committee.ToString("D"),
            $"The committee formed on the pages cannot sit: {AcS2s42TrustBoundaryTests.Alerts(named)}");
        recorder.CaptureHttp("committee-formed", "FIXTURE", "/journey/medical-committee", 200, new { committee, formed = true });
        return committee;
    }

    /// <summary>The newest report of <paramref name="record"/>; Guid.Empty when there is none.</summary>
    public static async Task<Guid> LatestReportAsync(Guid record)
    {
        var text = await Health(
            $"SELECT coalesce((SELECT \"Id\"::text FROM \"MedicalCommitteeReports\" WHERE \"MedicalRecordId\"='{record:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1), 'none');");
        return Guid.TryParse(text, out var id) ? id : Guid.Empty;
    }

    public static async Task<long> StatusAsync(Guid report) =>
        long.Parse(await Health($"SELECT coalesce((SELECT \"Status\"::text FROM \"MedicalCommitteeReports\" WHERE \"Id\"='{report:D}'), '-1');"),
            CultureInfo.InvariantCulture);

    /// <summary>The proposal's fields of a type: what it carries, and findings the scenario makes up.</summary>
    public static Dictionary<string, string> ReportFields(Guid committee, string recommendation, string findings, IReadOnlyDictionary<string, string>? extra = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["CommitteeId"] = committee.ToString("D"),
            ["CommitteeDate"] = Iso(Today()),
            ["Findings"] = findings,
            ["Recommendation"] = recommendation
        };
        foreach (var (key, value) in extra ?? new Dictionary<string, string>())
            fields[key] = value;
        return fields;
    }

    /// <summary>a-clinician proposes a report from the record's proposal form; answers it (Guid.Empty when refused) and the page.</summary>
    public static async Task<(Guid Report, string Page)> ProposeAsync(Guid record, Dictionary<string, string> fields, string persona = Chair, Guid? revises = null)
    {
        var before = await LatestReportAsync(record);
        var page = revises is Guid original
            ? $"ui/hr-health/MedicalCommitteeReports/Create?revises={original:D}"
            : $"ui/hr-health/MedicalCommitteeReports/Create?recordId={record:D}";
        var html = await PostAsync(persona, page, "Create", fields);
        var report = await LatestReportAsync(record);
        return (report == before ? Guid.Empty : report, html);
    }

    /// <summary>Each of <paramref name="personas"/> records his presence and vote on the report's page.</summary>
    public static async Task AttendAsync(Guid report, bool votesFor, params string[] personas)
    {
        foreach (var persona in personas)
            await PostAsync(persona, ReportPage(report), "Attend", new Dictionary<string, string> { ["votesFor"] = votesFor ? "true" : "false" });
    }

    /// <summary>A report taken from its proposal to the director's approval: the three attend for it, the chair closes, the director approves.</summary>
    public static async Task<Guid> DecisionAsync(EvidenceRecorder recorder, Guid committee, Guid record, string recommendation, string findings,
        IReadOnlyDictionary<string, string>? extra = null, Guid? revises = null, string? revisionReason = null)
    {
        var fields = ReportFields(committee, recommendation, findings, extra);
        if (revisionReason is not null)
            fields["RevisionReason"] = revisionReason;
        var (report, page) = await ProposeAsync(record, fields, revises: revises);
        Assert.True(report != Guid.Empty, $"The report «{recommendation}» was not proposed: {AcS2s42TrustBoundaryTests.Alerts(page)}");
        await AttendAsync(report, votesFor: true, Members);
        var closed = await PostAsync(Chair, ReportPage(report), "CloseSession");
        Assert.True(await StatusAsync(report) == QuorumReached, $"The session did not close: {AcS2s42TrustBoundaryTests.Alerts(closed)}");
        var approved = await PostAsync(Director, ReportPage(report), "Approve");
        Assert.True(await StatusAsync(report) == Approved, $"The director's approval did not land: {AcS2s42TrustBoundaryTests.Alerts(approved)}");
        recorder.CaptureHttp($"decision-{recommendation}-{report:N}", "FIXTURE", "/journey/medical-decision", 200,
            new { report, recommendation, status = "Approved" });
        return report;
    }
}
