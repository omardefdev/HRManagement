using System.Globalization;
using System.Net;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.MedicalCommitteeJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-TBH-79 (PLAN-79, G-TBH-03, G-TBH-10) on the production-like stack, the applications on their roles under forced RLS: clinical data is
/// for clinicians alone and an accident's medical description is not on its administrative page; a branch's clinician sees his branch and a
/// transfer moves what he sees; no clinical text reaches HR.Core, HR.Contracts or the archive; the clinical fields are protected values in
/// the database; a record keeps its employee, is cancelled with a reason instead of deleted, and an employee holds one active card per
/// provider. Every scenario makes its own employees and records, posts every step through the form its page renders, builds every date
/// from today, and relies on no other. Every distinctive text is made up here; the evidence records ids, statuses, counts and booleans —
/// never a clinical text or a protected value.
/// </summary>
[Trait("Plan", "79")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcTbh79HealthPrivacyTests
{
    private const string Ac = "AC-TBH-79";
    private const string Br1Clinician = "a-clinician-br1";
    private const string Br2Clinician = "a-clinician-br2";
    private const string Archive = "archive_db";
    private const string Core = "hr_core_db";
    private const string Contracts = "hr_contracts_db";

    // HR.Health's fixed lines and marks (InsuranceLifecycleRules, HealthRecordCancellation), as the pages show them.
    private const string SecondActiveCard = "للموظف بطاقة نشطة لدى هذا المزوّد";
    private const string CancelledMark = "ملغى";
    // HR.Core's fixed lines (MedicalEmploymentEffectRules).
    private const string RetirementLine = "قرار طبي بالتقاعد — بانتظار إنهاء الخدمة";
    private const string RecommendationLine = "توصية طبية — بانتظار قرار اللجنة";

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static Task<Sep60Scenario> StartWithCopiesAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [AcceptanceLeaverFixture.TemplatePersona], key, scenario, personas);

    private static string Tag(string key) => $"{key}-{Guid.NewGuid():N}"[..14];

    private static Task<long> PollAsync(Func<Task<long>> read, long expected) => CustodyJourney.PollAsync(read, expected, Window);

    /// <summary>A distinctive text this class makes up (never a real clinical text), unique to the run.</summary>
    private static string MadeUp(string what) => $"{Ac} {what} {Guid.NewGuid():N}";

    private static async Task<(HttpStatusCode Status, string Html)> OpenAsync(string persona, string path)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.OpenAsync(http, path);
    }

    private static async Task<HttpStatusCode> StatusAsync(EvidenceRecorder recorder, string step, string persona, string path)
    {
        var (status, _) = await OpenAsync(persona, path);
        recorder.CaptureHttp(step, "GET", "/" + path, (int)status, new { persona });
        return status;
    }

    /// <summary>An employee hired by HR.Core's form in <paramref name="unit"/>, with the record and the unit snapshot HR.Health keeps.</summary>
    private static async Task<(Guid Employee, Guid Record)> HireInAsync(EvidenceRecorder recorder, string tag, Guid unit)
    {
        var employee = await DisciplineJourney.HireAsync(recorder, tag, unit);
        var record = await RecordOfAsync(employee);
        await UnitAsync(employee, unit);
        return (employee, record);
    }

    /// <summary>HR.Health's snapshot of the employee's unit is <paramref name="unit"/>, within the window.</summary>
    private static async Task<string> UnitAsync(Guid employee, Guid unit)
    {
        var deadline = DateTime.UtcNow + Window;
        string seen;
        while ((seen = await Health($"SELECT coalesce((SELECT \"PrimaryOrgUnitId\"::text FROM \"EmployeeOrgUnitSnapshots\" WHERE \"EmployeeId\"='{employee:D}'), 'none');"))
               != unit.ToString("D") && DateTime.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.True(seen == unit.ToString("D"), $"HR.Health's snapshot of {employee:D} is {seen}, not {unit:D}, after {Window.TotalSeconds:0} s.");
        return seen;
    }

    private static async Task<Guid> IdAsync(string sql, string what)
    {
        var id = await Health(sql);
        Assert.True(Guid.TryParse(id, out var found), $"{what} was not recorded.");
        return found;
    }

    private static Task<Guid> LatestAsync(string table, Guid employee, string what) =>
        IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"{table}\" WHERE \"EmployeeId\"='{employee:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1), 'none');", what);

    private static Task<string> EmployeeOfAsync(string table, Guid id) =>
        Health($"SELECT coalesce((SELECT \"EmployeeId\"::text FROM \"{table}\" WHERE \"Id\"='{id:D}'), 'none');");

    private static Task<string> RowAsync(string table, Guid id) =>
        Health($"SELECT coalesce((SELECT md5(row_to_json(t)::text) FROM \"{table}\" t WHERE \"Id\"='{id:D}'), 'none');");

    private static async Task<Guid> CheckAsync(string persona, Guid employee, string summary, string vitals)
    {
        await PostAsync(persona, "ui/hr-health/PeriodicMedicalChecks/Create", "Create", new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["CheckDate"] = Iso(Today()),
            ["Summary"] = summary,
            ["Vitals"] = vitals
        });
        return await LatestAsync("PeriodicMedicalChecks", employee, "The periodic check");
    }

    private static async Task<Guid> StatusEntryAsync(string persona, Guid employee, string notes)
    {
        await PostAsync(persona, "ui/hr-health/HealthStatusEntries/Create", "Create", new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["EntryDate"] = Iso(Today()),
            ["StatusCode"] = "AC79",
            ["Notes"] = notes
        });
        return await LatestAsync("HealthStatusEntries", employee, "The health status entry");
    }

    private static Dictionary<string, string> AccidentFields(Guid? employee, string location) => new(employee is Guid e
        ? new Dictionary<string, string> { ["EmployeeId"] = e.ToString("D") }
        : new Dictionary<string, string>())
    {
        ["AccidentDate"] = Iso(Today()),
        ["Location"] = location,
        ["Description"] = "انزلاق في الممر وإسعاف أولي في الموقع",
        ["Severity"] = "0",
        ["RelatedSickLeaveDays"] = "0"
    };

    private static async Task<Guid> AccidentAsync(Guid employee)
    {
        await PostAsync(NonClinical, "ui/hr-health/WorkplaceSafety/Create", "Create", AccidentFields(employee, "مستودع الاختبار"));
        return await LatestAsync("WorkplaceAccidents", employee, "The workplace accident");
    }

    private static string Contains(string html, Guid id) => html.Contains(id.ToString("D"), StringComparison.OrdinalIgnoreCase) ? "listed" : "absent";

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac79a_Clinical_data_is_for_clinicians_of_the_branch_and_the_accidents_medical_description_is_not_on_its_administrative_page()
    {
        var s = await StartAsync("79a", "The clinical policy and the branch: a first-branch employee's check, status entry and accident; the branch's clinician sees them, the non-clinical role and the other branch's clinician do not",
            Br1Clinician, Br2Clinician, NonClinical, DisciplineJourney.Central);
        var (employee, record) = await HireInAsync(s.Recorder, Tag("79a"), AcceptanceSeedIds.Br1OrgUnitId);
        var summary = MadeUp("ملخص فحص مختلق");
        var check = await CheckAsync(Br1Clinician, employee, summary, MadeUp("قياسات مختلقة"));
        var entry = await StatusEntryAsync(Br1Clinician, employee, MadeUp("ملاحظة حالة مختلقة"));
        var accident = await AccidentAsync(employee);
        var medical = MadeUp("وصف طبي مختلق للحادث");
        await PostAsync(Br1Clinician, $"ui/hr-health/WorkplaceAccidentMedical/Edit/{accident:D}", "Edit", new Dictionary<string, string> { ["MedicalDescription"] = medical });
        s.Before(new { employee, record, check, entry, accident, unit = AcceptanceSeedIds.Br1OrgUnitId });

        // The branch's clinician: his record, his check and his accident's medical description; his lists show them.
        var recordPage = await StatusAsync(s.Recorder, "br1-record", Br1Clinician, RecordPage(record));
        var (checkStatus, checkHtml) = await OpenAsync(Br1Clinician, $"ui/hr-health/PeriodicMedicalChecks/Details/{check:D}");
        var (_, medicalHtml) = await OpenAsync(Br1Clinician, $"ui/hr-health/WorkplaceAccidentMedical/Edit/{accident:D}");
        var (_, br1Checks) = await OpenAsync(Br1Clinician, "ui/hr-health/PeriodicMedicalChecks");
        var (_, br1Entries) = await OpenAsync(Br1Clinician, "ui/hr-health/HealthStatusEntries");
        Assert.Equal(HttpStatusCode.OK, recordPage);
        Assert.Equal(HttpStatusCode.OK, checkStatus);
        Assert.True(checkHtml.Contains(summary, StringComparison.Ordinal), "The check's page does not show its summary to the branch's clinician.");
        Assert.True(medicalHtml.Contains(medical, StringComparison.Ordinal), "The accident's clinical page does not show its medical description.");
        var br1Lists = (checks: Contains(br1Checks, check), entries: Contains(br1Entries, entry));
        Assert.Equal(("listed", "listed"), br1Lists);

        // The non-clinical role: no check, no status entry, no retirement file; the accident's page without its medical description.
        var nonClinical = new
        {
            check = await StatusAsync(s.Recorder, "health-check", NonClinical, $"ui/hr-health/PeriodicMedicalChecks/Details/{check:D}"),
            checks = await StatusAsync(s.Recorder, "health-checks", NonClinical, "ui/hr-health/PeriodicMedicalChecks"),
            entries = await StatusAsync(s.Recorder, "health-entries", NonClinical, "ui/hr-health/HealthStatusEntries"),
            retirements = await StatusAsync(s.Recorder, "health-retirements", NonClinical, "ui/hr-health/HealthRetirementRecords"),
            medical = await StatusAsync(s.Recorder, "health-medical", NonClinical, $"ui/hr-health/WorkplaceAccidentMedical/Edit/{accident:D}"),
        };
        var (accidentStatus, accidentHtml) = await OpenAsync(NonClinical, $"ui/hr-health/WorkplaceSafety/Details/{accident:D}");
        var descriptionShown = accidentHtml.Contains(medical, StringComparison.Ordinal);
        Assert.Equal(Enumerable.Repeat(HttpStatusCode.Forbidden, 5),
            new[] { nonClinical.check, nonClinical.checks, nonClinical.entries, nonClinical.retirements, nonClinical.medical });
        Assert.Equal(HttpStatusCode.OK, accidentStatus);
        Assert.False(descriptionShown, "The accident's administrative page carries its medical description.");

        // The other branch's clinician: the record and the check do not exist for him, his posts change nothing, his lists show none.
        var checkRow = await RowAsync("PeriodicMedicalChecks", check);
        var checksOfEmployee = await HealthCount($"SELECT count(*) FROM \"PeriodicMedicalChecks\" WHERE \"EmployeeId\"='{employee:D}';");
        var foreign = new
        {
            record = await StatusAsync(s.Recorder, "br2-record", Br2Clinician, RecordPage(record)),
            check = await StatusAsync(s.Recorder, "br2-check", Br2Clinician, $"ui/hr-health/PeriodicMedicalChecks/Details/{check:D}"),
            edit = await PostDirectAsync(Br2Clinician, $"ui/hr-health/PeriodicMedicalChecks/Edit/{check:D}", new Dictionary<string, string>
            {
                ["CheckDate"] = Iso(Today()),
                ["Summary"] = MadeUp("تعديل من فرع آخر")
            }),
            create = await PostDirectAsync(Br2Clinician, "ui/hr-health/PeriodicMedicalChecks/Create", new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["CheckDate"] = Iso(Today()),
                ["Summary"] = MadeUp("فحص من فرع آخر")
            }),
        };
        s.Recorder.CaptureHttp("br2-edit", "POST", $"/ui/hr-health/PeriodicMedicalChecks/Edit/{check:D}", (int)foreign.edit);
        s.Recorder.CaptureHttp("br2-create", "POST", "/ui/hr-health/PeriodicMedicalChecks/Create", (int)foreign.create);
        var (_, br2Checks) = await OpenAsync(Br2Clinician, "ui/hr-health/PeriodicMedicalChecks");
        var (_, br2Records) = await OpenAsync(Br2Clinician, "ui/hr-health/MedicalRecords");
        var (_, br2Entries) = await OpenAsync(Br2Clinician, "ui/hr-health/HealthStatusEntries");
        var br2Lists = (Contains(br2Checks, check), Contains(br2Records, record), Contains(br2Entries, entry));
        Assert.Equal(Enumerable.Repeat(HttpStatusCode.NotFound, 4), new[] { foreign.record, foreign.check, foreign.edit, foreign.create });
        var checkRowAfter = await RowAsync("PeriodicMedicalChecks", check);
        var checksOfEmployeeAfter = await HealthCount($"SELECT count(*) FROM \"PeriodicMedicalChecks\" WHERE \"EmployeeId\"='{employee:D}';");
        Assert.Equal(checkRow, checkRowAfter);
        Assert.Equal(checksOfEmployee, checksOfEmployeeAfter);
        Assert.Equal(("absent", "absent", "absent"), br2Lists);

        // A restricted clinician on the committees' pages and the overrides: central only.
        var central = new
        {
            reports = await StatusAsync(s.Recorder, "br1-reports", Br1Clinician, "ui/hr-health/MedicalCommitteeReports"),
            overrides = await StatusAsync(s.Recorder, "br1-overrides", Br1Clinician, "ui/hr-health/EmergencyOverrides"),
        };
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (central.reports, central.overrides));

        s.Checks(new
        {
            employee,
            record,
            check,
            entry,
            accident,
            branchClinician = new { recordPage = (int)recordPage, checkPage = (int)checkStatus, lists = new { br1Lists.checks, br1Lists.entries } },
            nonClinical = new { nonClinical.check, nonClinical.checks, nonClinical.entries, nonClinical.retirements, nonClinical.medical, accident = (int)accidentStatus, descriptionShown },
            otherBranch = new
            {
                foreign.record,
                foreign.check,
                foreign.edit,
                foreign.create,
                checkRowUnchanged = checkRowAfter == checkRow,
                checksOfEmployee = new { before = checksOfEmployee, after = checksOfEmployeeAfter },
                lists = new { checks = br2Lists.Item1, records = br2Lists.Item2, entries = br2Lists.Item3 }
            },
            centralOnly = central
        });
        s.Steps("""
            1. central-a hires an employee in the first branch (HR.Core's form); HR.Health opens his record and keeps his unit.
            2. acc-a-clinician-br1 records a periodic check and a status entry; acc-a-health records an accident; acc-a-clinician-br1 writes its
               medical description on its clinical page. Every text is made up by the class.
            3. acc-a-clinician-br1 opens the record and the check (200, the summary shown) and the medical description; his lists show them.
            4. acc-a-health: the check's page and list, the status entries, the retirement files and the medical description's page → 403; the
               accident's page → 200 without its medical description.
            5. acc-a-clinician-br2: the record and the check by their ids → 404; a post of an edit to the check and of a new check naming the
               employee → 404, the check and the count unchanged; his lists show none of them.
            6. acc-a-clinician-br1 on the committee reports' list and the overrides' list → 403 (central only).
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac79b_A_transfer_moves_what_a_branchs_clinician_sees()
    {
        var s = await StartAsync("79b", "The transfer: a first-branch employee transferred to the second branch; within 240 s the second branch's clinician opens his record and check and the first's does not",
            Br1Clinician, Br2Clinician, DisciplineJourney.Central, AcMov72ConflictGateTests.Movements, AcMov72ConflictGateTests.Approver);
        var (employee, record) = await HireInAsync(s.Recorder, Tag("79b"), AcceptanceSeedIds.Br1OrgUnitId);
        var check = await CheckAsync(Br1Clinician, employee, MadeUp("ملخص قبل النقل"), MadeUp("قياسات قبل النقل"));
        var before = new
        {
            br1 = await StatusAsync(s.Recorder, "before-br1", Br1Clinician, RecordPage(record)),
            br2 = await StatusAsync(s.Recorder, "before-br2", Br2Clinician, RecordPage(record)),
        };
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (before.br1, before.br2));
        s.Before(new { employee, record, check, before });

        using (var movements = await ScreenSession.OpenAsync(AcMov72ConflictGateTests.Movements, s.Recorder))
        using (var approver = await ScreenSession.OpenAsync(AcMov72ConflictGateTests.Approver, s.Recorder))
        {
            var transfer = await AcMov72ConflictGateTests.TransferAsync(movements, "79b-transfer", employee,
                AcceptanceSeedIds.Br1OrgUnitId, AcceptanceSeedIds.Br2OrgUnitId, AcMov72ConflictGateTests.Today);
            var approval = await AcMov72ConflictGateTests.ApproveAsync(approver, "79b-approve", "TransferRequests", transfer);
            Assert.True(await AcMov72ConflictGateTests.StatusAsync("TransferRequests", transfer) == "1|false", $"79b: the approval was refused: {approval.Alerts}");
            await AcMov72ConflictGateTests.ExecuteTransferAsync(movements, "79b-execute", transfer);
        }

        var unit = await UnitAsync(employee, AcceptanceSeedIds.Br2OrgUnitId);
        var after = new
        {
            br2Record = await StatusAsync(s.Recorder, "after-br2-record", Br2Clinician, RecordPage(record)),
            br2Check = await StatusAsync(s.Recorder, "after-br2-check", Br2Clinician, $"ui/hr-health/PeriodicMedicalChecks/Details/{check:D}"),
            br1Record = await StatusAsync(s.Recorder, "after-br1-record", Br1Clinician, RecordPage(record)),
            br1Check = await StatusAsync(s.Recorder, "after-br1-check", Br1Clinician, $"ui/hr-health/PeriodicMedicalChecks/Details/{check:D}"),
        };
        var (_, br2Checks) = await OpenAsync(Br2Clinician, "ui/hr-health/PeriodicMedicalChecks");
        var (_, br1Checks) = await OpenAsync(Br1Clinician, "ui/hr-health/PeriodicMedicalChecks");
        var lists = (br2: Contains(br2Checks, check), br1: Contains(br1Checks, check));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            (after.br2Record, after.br2Check, after.br1Record, after.br1Check));
        Assert.Equal(("listed", "absent"), lists);

        s.Checks(new { employee, record, check, unit, after, lists = new { lists.br2, lists.br1 } });
        s.Steps("""
            1. central-a hires an employee in the first branch; acc-a-clinician-br1 records a periodic check; the first branch's clinician opens
               the record (200) and the second's does not (404).
            2. a-movements records a transfer to the second branch, a-management-approver approves it, a-movements executes it (its saga ends).
            3. Within 240 s HR.Health's snapshot names the second branch: acc-a-clinician-br2 opens the record and the check (200),
               acc-a-clinician-br1 → 404 on both; each one's list of checks follows.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac79c_No_clinical_text_reaches_HR_Core_HR_Contracts_or_the_archive()
    {
        var s = await StartWithCopiesAsync("79c", "No clinical text outside: a retirement approved through the committee and a single recommendation, each with a text the class made up; HR.Core's rows, the Draft and the archive's items exist, and the texts are in none of the four columns",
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
            await ConsentAsync(s.Recorder, record, "79c");
            var findings = MadeUp("نتائج سريرية مختلقة");
            var details = MadeUp("تفاصيل توصية مختلقة");
            var report = await DecisionAsync(s.Recorder, committee, record, "Retirement", findings,
                new Dictionary<string, string> { ["EffectiveDate"] = Iso(Today().AddDays(30)) });
            await PostAsync(Chair, "ui/hr-health/MedicalRecommendations/Create", "Create", new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["RecommendationType"] = "Other",
                ["Details"] = details
            });
            var recommendation = await IdAsync(
                $"SELECT coalesce((SELECT \"Id\"::text FROM \"MedicalRecommendations\" WHERE \"EmployeeId\"='{employee:D}' AND \"ReportId\" IS NULL " +
                "ORDER BY \"IssuedAt\" DESC LIMIT 1), 'none');", "The recommendation");
            s.Before(new { committee, employee, record, report, recommendation });

            // HR.Core: one row each, the marker and its source, the fixed line.
            var decisionRow = $"SELECT count(*) FROM \"EmploymentStatusHistories\" WHERE \"EmployeeId\"='{employee:D}' " +
                              $"AND \"Reason\" LIKE 'MedicalDecision:{report:D}%' AND \"Reason\" LIKE '%— {RetirementLine}';";
            var recommendationRow = $"SELECT count(*) FROM \"EmploymentStatusHistories\" WHERE \"EmployeeId\"='{employee:D}' " +
                                    $"AND \"Reason\" LIKE 'MedicalRecommendation:{recommendation:D}%' AND \"Reason\" LIKE '%— {RecommendationLine}';";
            var coreRows = (await PollAsync(() => CustodyJourney.CountAsync(Core, decisionRow), 1), await PollAsync(() => CustodyJourney.CountAsync(Core, recommendationRow), 1));

            // HR.Contracts: the Medical Draft, its reason none of the message's.
            var deadline = DateTime.UtcNow + Window;
            while ((separation = await SeparationJourney.OpenRecordOfAsync(employee)) is null && DateTime.UtcNow < deadline)
                await Task.Delay(TimeSpan.FromSeconds(3));
            Assert.True(separation is not null, $"No Medical Draft within {Window.TotalSeconds:0} s.");
            var draftReason = await SeparationJourney.ReadAsync(Contracts,
                $"SELECT coalesce(\"Reason\", 'none') = 'none' OR \"Reason\" = 'قرار اللجنة الطبية — المرجع في سجل الفصل' FROM \"SeparationRecords\" WHERE \"Id\"='{separation:D}';");

            // The archive: the two items, each found by its source and naming the employee; their titles tell the kind and the day alone (PLAN-81).
            string ArchiveItem(string type, Guid id) => $"\"SourceType\" = '{type}' AND \"SourceId\" = '{id:D}' AND \"EmployeeId\" = '{employee:D}'";
            var archiveItems = (
                await PollAsync(() => CustodyJourney.CountAsync(Archive, $"SELECT count(*) FROM \"ArchiveItems\" WHERE {ArchiveItem("medical-decision", report)};"), 1),
                await PollAsync(() => CustodyJourney.CountAsync(Archive, $"SELECT count(*) FROM \"ArchiveItems\" WHERE {ArchiveItem("medical-recommendation", recommendation)};"), 1));
            var tellingTitles = await CustodyJourney.CountAsync(Archive,
                $"SELECT count(*) FROM \"ArchiveItems\" WHERE (({ArchiveItem("medical-decision", report)}) OR ({ArchiveItem("medical-recommendation", recommendation)})) " +
                "AND \"Title\" !~ '^(قرار لجنة طبية|توصية طبية) — [0-9]{4}-[0-9]{2}-[0-9]{2}$';");

            // The two texts in the four columns of the three databases: none.
            string Like(string column) => $"(\"{column}\" LIKE '%{findings}%' OR \"{column}\" LIKE '%{details}%')";
            var textsOutside =
                await CustodyJourney.CountAsync(Core, $"SELECT (SELECT count(*) FROM \"EmploymentStatusHistories\" WHERE {Like("Reason")}) + " +
                                                      $"(SELECT count(*) FROM \"EmploymentRecords\" WHERE {Like("Notes")});")
                + await CustodyJourney.CountAsync(Contracts, $"SELECT count(*) FROM \"SeparationRecords\" WHERE {Like("Reason")};")
                + await CustodyJourney.CountAsync(Archive, $"SELECT count(*) FROM \"ArchiveItems\" WHERE {Like("Title")};");

            Assert.Equal((1L, 1L), coreRows);
            Assert.Equal("t", draftReason);
            Assert.Equal((1L, 1L), archiveItems);
            Assert.Equal(0L, tellingTitles);
            Assert.Equal(0L, textsOutside);
            checks = new
            {
                committee,
                employee,
                report,
                recommendation,
                separation,
                coreRows = new { decision = coreRows.Item1, recommendation = coreRows.Item2 },
                draftReasonFromTheMessage = draftReason != "t",
                archiveItems = new { decision = archiveItems.Item1, recommendation = archiveItems.Item2 },
                titlesThatTellMore = tellingTitles,
                textsOutside
            };
        }
        finally
        {
            leftovers = await SeparationJourney.CancelLeftoversAsync(s.Recorder, separation);
        }

        Assert.Empty(leftovers);
        s.Checks(checks);
        s.Steps("""
            1. Agency A's committee; a law50 copy, its medical record and its consent.
            2. A retirement proposed with findings the class made up, attended, closed and approved; a-clinician issues a single recommendation
               with details the class made up.
            3. Within 240 s: HR.Core's two history rows (the marker and the fixed line), the Medical Draft in HR.Contracts with no reason from
               the message, and the archive's two items under their sources, their titles the kind and the day alone.
            4. The two texts counted in HR.Core's history reasons and employment records' notes, HR.Contracts' separation reasons and the
               archive's titles → zero. The Draft is cancelled at the end.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac79d_The_clinical_fields_are_protected_values_in_the_database_and_texts_on_the_pages()
    {
        var s = await StartAsync("79d", "Encryption: a medical history and a check's vitals are protected values in hr_health_db, holding none of the text; the pages show the texts; another field's edit keeps the history",
            Chair, DisciplineJourney.Central);
        var (employee, record) = await HireAsync(s.Recorder, Tag("79d"));
        var history = MadeUp("تاريخ طبي مختلق");
        var vitals = MadeUp("قياسات مختلقة");
        await PostAsync(Chair, $"ui/hr-health/MedicalRecords/Edit/{record:D}", "Edit", new Dictionary<string, string> { ["MedicalHistory"] = history });
        var check = await CheckAsync(Chair, employee, MadeUp("ملخص مختلق"), vitals);
        s.Before(new { employee, record, check });

        string Protected(string table, string column, Guid id, string text) =>
            $"SELECT coalesce((SELECT (\"{column}\" LIKE 'CfDJ8%')::text || '|' || (strpos(\"{column}\", '{text}') = 0)::text FROM \"{table}\" WHERE \"Id\"='{id:D}'), 'none');";
        var stored = (await Health(Protected("MedicalRecords", "MedicalHistory", record, history)), await Health(Protected("PeriodicMedicalChecks", "Vitals", check, vitals)));
        var (_, recordHtml) = await OpenAsync(Chair, RecordPage(record));
        var (_, checkHtml) = await OpenAsync(Chair, $"ui/hr-health/PeriodicMedicalChecks/Details/{check:D}");
        var shown = (recordHtml.Contains(history, StringComparison.Ordinal), checkHtml.Contains(vitals, StringComparison.Ordinal));

        // Another field of the record — its last exam day — edited as a browser posts the page: the history's textarea goes back with
        // what the Edit page put in it, which must be the text and never a protected value (else it would be protected twice).
        var (_, editHtml) = await OpenAsync(Chair, $"ui/hr-health/MedicalRecords/Edit/{record:D}");
        var textarea = System.Text.RegularExpressions.Regex.Match(editHtml,
            "<textarea[^>]*name=\"MedicalHistory\"[^>]*>(?<v>.*?)</textarea>", System.Text.RegularExpressions.RegexOptions.Singleline).Groups["v"].Value.Trim();
        var editShowsText = (textarea == history, textarea.Contains("CfDJ8", StringComparison.Ordinal));
        Assert.Equal((true, false), editShowsText);
        var before = await Health($"SELECT coalesce(\"LastExamDate\"::text, 'none') FROM \"MedicalRecords\" WHERE \"Id\"='{record:D}';");
        await PostAsync(Chair, $"ui/hr-health/MedicalRecords/Edit/{record:D}", "Edit", new Dictionary<string, string>
        {
            ["MedicalHistory"] = textarea,
            ["LastExamDate"] = Iso(Today())
        });
        var lastExam = await Health($"SELECT coalesce(\"LastExamDate\"::text, 'none') FROM \"MedicalRecords\" WHERE \"Id\"='{record:D}';");
        var (_, afterHtml) = await OpenAsync(Chair, RecordPage(record));
        var kept = (await Health(Protected("MedicalRecords", "MedicalHistory", record, history)), afterHtml.Contains(history, StringComparison.Ordinal));

        Assert.Equal(("true|true", "true|true"), stored);
        Assert.Equal((true, true), shown);
        Assert.NotEqual(before, lastExam);
        Assert.Equal(("true|true", true), kept);
        s.Checks(new
        {
            employee,
            record,
            check,
            protectedWithoutTheText = new { history = stored.Item1, vitals = stored.Item2 },
            pagesShowTheTexts = new { record = shown.Item1, check = shown.Item2 },
            editPageHoldsTheText = new { text = editShowsText.Item1, protectedValue = editShowsText.Item2 },
            lastExamChanged = before != lastExam,
            historyKept = new { protectedWithoutTheText = kept.Item1, shown = kept.Item2 }
        });
        s.Steps("""
            1. central-a hires an employee; a-clinician writes a medical history on his record and records a check with vitals, both texts made up.
            2. hr_health_db: each value starts as a protected value and holds none of the text (the evidence records the two booleans only).
            3. a-clinician's pages show both texts.
            4. He edits the record's last exam day → it changed, and the history is still a protected value and still shown.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac79e_A_record_keeps_its_employee_is_cancelled_with_a_reason_and_an_employee_holds_one_active_card_per_provider()
    {
        var s = await StartAsync("79e", "Integrity: cancellations with a reason instead of deletes; one active card per employee and provider; an active card changes by its lifecycle only; no edit moves a record to another employee",
            NonClinical, Chair, DisciplineJourney.Central);
        var tag = Tag("79e");
        var (employee, _) = await HireAsync(s.Recorder, tag);
        var (other, _) = await HireAsync(s.Recorder, Tag("79e-other"));
        var cards = new List<Guid>();
        object checks;
        try
        {
            // A contract: no cancellation without a reason; cancelled with one, still listed «ملغى».
            var provider = $"{Ac} {tag}";
            await PostAsync(NonClinical, "ui/hr-health/InsuranceContracts/Create", "Create", new Dictionary<string, string>
            {
                ["Provider"] = provider,
                ["StartDate"] = Iso(Today())
            });
            var contract = await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"InsuranceContracts\" WHERE \"Provider\"='{provider}'), 'none');", "The contract");
            await PostAsync(NonClinical, $"ui/hr-health/InsuranceContracts/Details/{contract:D}", "Cancel", new Dictionary<string, string> { ["reason"] = "" });
            var withoutReason = await Health($"SELECT \"IsCancelled\"::text FROM \"InsuranceContracts\" WHERE \"Id\"='{contract:D}';");
            await PostAsync(NonClinical, $"ui/hr-health/InsuranceContracts/Details/{contract:D}", "Cancel", new Dictionary<string, string> { ["reason"] = "عقد مكرر" });
            var contractCancelled = await Health($"SELECT \"IsCancelled\"::text FROM \"InsuranceContracts\" WHERE \"Id\"='{contract:D}';");
            var (_, contracts) = await OpenAsync(NonClinical, "ui/hr-health/InsuranceContracts");
            var contractRow = System.Text.RegularExpressions.Regex.Matches(contracts, "<tr>.*?</tr>", System.Text.RegularExpressions.RegexOptions.Singleline)
                .Select(m => m.Value).FirstOrDefault(row => row.Contains(provider, StringComparison.Ordinal)) ?? "";
            var contractListed = contractRow.Contains(CancelledMark, StringComparison.Ordinal);

            // A check and an accident cancelled the same way: still listed «ملغى».
            var cancelledCheck = await CheckAsync(Chair, employee, MadeUp("ملخص يُلغى"), MadeUp("قياسات تُلغى"));
            await PostAsync(Chair, $"ui/hr-health/PeriodicMedicalChecks/Details/{cancelledCheck:D}", "Cancel", new Dictionary<string, string> { ["reason"] = "سُجّل خطأً" });
            var cancelledAccident = await AccidentAsync(employee);
            await PostAsync(NonClinical, $"ui/hr-health/WorkplaceSafety/Details/{cancelledAccident:D}", "Cancel", new Dictionary<string, string> { ["reason"] = "سُجّل خطأً" });
            var cancellations = (
                await Health($"SELECT \"IsCancelled\"::text FROM \"PeriodicMedicalChecks\" WHERE \"Id\"='{cancelledCheck:D}';"),
                await Health($"SELECT \"IsCancelled\"::text FROM \"WorkplaceAccidents\" WHERE \"Id\"='{cancelledAccident:D}';"));
            var (_, checkList) = await OpenAsync(Chair, "ui/hr-health/PeriodicMedicalChecks");
            var (_, accidentList) = await OpenAsync(NonClinical, "ui/hr-health/WorkplaceSafety");
            var stillListed = (Contains(checkList, cancelledCheck), Contains(accidentList, cancelledAccident));

            // Two cards of one provider: the first activated, the second's activation refused.
            var cardProvider = $"{Ac} card {tag}";
            async Task<Guid> CardAsync(string member)
            {
                await PostAsync(NonClinical, "ui/hr-health/InsuranceCards/Create", "Create", new Dictionary<string, string>
                {
                    ["EmployeeId"] = employee.ToString("D"),
                    ["MemberNumber"] = member,
                    ["Provider"] = cardProvider,
                    ["IssueDate"] = Iso(Today()),
                    ["ExpiryDate"] = Iso(Today().AddYears(1))
                });
                var id = await IdAsync($"SELECT coalesce((SELECT \"Id\"::text FROM \"InsuranceCards\" WHERE \"MemberNumber\"='{member}'), 'none');", "The card");
                cards.Add(id);
                return id;
            }

            string CardPage(Guid card) => $"ui/hr-health/InsuranceCards/Details/{card:D}";
            Task<string> CardState(Guid card) => Health($"SELECT \"Status\"::text || '|' || \"IsCancelled\"::text FROM \"InsuranceCards\" WHERE \"Id\"='{card:D}';");
            var first = await CardAsync($"AC79A{Guid.NewGuid():N}"[..16]);
            await PostAsync(NonClinical, CardPage(first), "Activate");
            var second = await CardAsync($"AC79B{Guid.NewGuid():N}"[..16]);
            var refusedPage = await PostAsync(NonClinical, CardPage(second), "Activate");
            var secondActivation = (await CardState(first), await CardState(second), refusedPage.Contains(SecondActiveCard, StringComparison.Ordinal));

            // An active card is not edited: its form is refused and nothing changes.
            var cardRow = await RowAsync("InsuranceCards", first);
            var activeEdit = await PostDirectAsync(NonClinical, $"ui/hr-health/InsuranceCards/Edit/{first:D}", new Dictionary<string, string>
            {
                ["MemberNumber"] = "AC79-EDITED",
                ["Provider"] = "مزود آخر",
                ["IssueDate"] = Iso(Today()),
                ["ExpiryDate"] = Iso(Today().AddYears(3))
            }, tokenPage: CardPage(first));
            var activeUnchanged = cardRow == await RowAsync("InsuranceCards", first);

            // No edit moves a record to another employee: a check, an accident, a draft card, a status entry and a retirement file.
            var check = await CheckAsync(Chair, employee, MadeUp("ملخص"), MadeUp("قياسات"));
            var accident = await AccidentAsync(employee);
            var entry = await StatusEntryAsync(Chair, employee, MadeUp("ملاحظة"));
            await PostAsync(Chair, "ui/hr-health/HealthRetirementRecords/Create", "Create", new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["EffectiveDate"] = Iso(Today().AddDays(60)),
                ["Reason"] = MadeUp("سبب مختلق")
            });
            var retirement = await LatestAsync("HealthRetirementRecords", employee, "The retirement file");
            var moved = other.ToString("D");
            await PostAsync(Chair, $"ui/hr-health/PeriodicMedicalChecks/Edit/{check:D}", "Edit",
                new Dictionary<string, string> { ["EmployeeId"] = moved, ["CheckDate"] = Iso(Today()), ["Summary"] = MadeUp("ملخص معدّل") });
            await PostAsync(NonClinical, $"ui/hr-health/WorkplaceSafety/Edit/{accident:D}", "Edit",
                new Dictionary<string, string>(AccidentFields(other, "موقع معدّل")));
            await PostAsync(NonClinical, $"ui/hr-health/InsuranceCards/Edit/{second:D}", "Edit", new Dictionary<string, string>
            {
                ["EmployeeId"] = moved,
                ["MemberNumber"] = $"AC79C{Guid.NewGuid():N}"[..16],
                ["Provider"] = cardProvider,
                ["IssueDate"] = Iso(Today()),
                ["ExpiryDate"] = Iso(Today().AddYears(1))
            });
            await PostAsync(Chair, $"ui/hr-health/HealthStatusEntries/Edit/{entry:D}", "Edit",
                new Dictionary<string, string> { ["EmployeeId"] = moved, ["EntryDate"] = Iso(Today()), ["StatusCode"] = "AC79E" });
            await PostAsync(Chair, $"ui/hr-health/HealthRetirementRecords/Edit/{retirement:D}", "Edit",
                new Dictionary<string, string> { ["EmployeeId"] = moved, ["EffectiveDate"] = Iso(Today().AddDays(61)) });
            var owners = new[]
            {
                await EmployeeOfAsync("PeriodicMedicalChecks", check), await EmployeeOfAsync("WorkplaceAccidents", accident),
                await EmployeeOfAsync("InsuranceCards", second), await EmployeeOfAsync("HealthStatusEntries", entry),
                await EmployeeOfAsync("HealthRetirementRecords", retirement)
            };
            var edited = (
                await Health($"SELECT \"Location\" FROM \"WorkplaceAccidents\" WHERE \"Id\"='{accident:D}';"),
                await Health($"SELECT coalesce(\"StatusCode\", 'none') FROM \"HealthStatusEntries\" WHERE \"Id\"='{entry:D}';"));

            // The active card's lifecycle: renewed to a later last day, suspended with a reason, activated again.
            var renewedTo = Iso(Today().AddYears(2));
            await PostAsync(NonClinical, CardPage(first), "Renew", new Dictionary<string, string> { ["expiryDate"] = renewedTo });
            var renewed = await Health($"SELECT \"ExpiryDate\"::text FROM \"InsuranceCards\" WHERE \"Id\"='{first:D}';");
            await PostAsync(NonClinical, CardPage(first), "Suspend", new Dictionary<string, string> { ["reason"] = "مراجعة العقد" });
            var suspended = await CardState(first);
            await PostAsync(NonClinical, CardPage(first), "Activate");
            var reactivated = await CardState(first);

            Assert.Equal(("false", "true", true), (withoutReason, contractCancelled, contractListed));
            Assert.Equal(("true", "true"), cancellations);
            Assert.Equal(("listed", "listed"), stillListed);
            Assert.Equal(("1|false", "0|false", true), secondActivation);
            Assert.True(activeUnchanged, $"The active card's edit changed it ({(int)activeEdit}).");
            Assert.All(owners, owner => Assert.Equal(employee.ToString("D"), owner));
            Assert.Equal(("موقع معدّل", "AC79E"), edited);
            Assert.Equal(renewedTo, renewed);
            Assert.Equal(("2|false", "1|false"), (suspended, reactivated));
            checks = new
            {
                employee,
                other,
                contract = new { contract, withoutReason, contractCancelled, contractListed },
                cancellations = new
                {
                    check = cancelledCheck,
                    accident = cancelledAccident,
                    cancelled = new { check = cancellations.Item1, accident = cancellations.Item2 },
                    stillListed = new { check = stillListed.Item1, accident = stillListed.Item2 }
                },
                cards = new
                {
                    first,
                    second,
                    secondActivation = new { first = secondActivation.Item1, second = secondActivation.Item2, refusalShown = secondActivation.Item3 },
                    activeEdit = (int)activeEdit,
                    activeUnchanged,
                    renewed,
                    suspended,
                    reactivated
                },
                keepTheirEmployee = new { check, accident, card = second, entry, retirement, owners, edited = new { location = edited.Item1, statusCode = edited.Item2 } }
            };
        }
        finally
        {
            // No active card of the class's is left for an older class to count.
            foreach (var card in cards)
                await PostAsync(NonClinical, $"ui/hr-health/InsuranceCards/Details/{card:D}", "Cancel", new Dictionary<string, string> { ["reason"] = $"{Ac}: نهاية السيناريو" });
        }

        Assert.Equal(0, await HealthCount($"SELECT count(*) FROM \"InsuranceCards\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\" = 1 AND NOT \"IsCancelled\";"));
        s.Checks(checks);
        s.Steps("""
            1. central-a hires two employees. acc-a-health records an insurance contract: its cancellation without a reason → refused; with one
               → cancelled and still listed «ملغى». a-clinician's check and acc-a-health's accident are cancelled the same way, still listed.
            2. Two cards of one employee and one provider: the first activated; the second's activation → refused with «للموظف بطاقة نشطة لدى
               هذا المزوّد», the first still active. An edit of the active card → nothing changed.
            3. Posts to the edit of a check, an accident, a draft card, a status entry and a retirement file that carry the other employee's id
               → each saved, and each record keeps its employee.
            4. The active card renewed (its new last day), suspended with a reason, activated again. At the end the class's cards are cancelled.
            """);
        s.Recorder.WriteResult("Pass");
    }
}
