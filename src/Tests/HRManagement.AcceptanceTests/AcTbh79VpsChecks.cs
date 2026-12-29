using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-79 (P-10, P-13) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only, numbers
/// only</b>: no clinical field of hr_health_db holds a value that is not protected; the four columns the scrub rewrote hold no row that still
/// carries text after its marker or its prefix; no employee holds two active cards of one provider; the periodic checks' page answers 200
/// to the demo's administrator and 403 to e2e-health-ops. They decide nothing, change nothing, and record no text and no protected value.
/// Evidence under <c>artifacts/plan79/vps</c>, never committed.
/// </summary>
[Trait("Plan", "79")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Tbh79Admin = "hradmin";
    private const string Tbh79NonClinical = "e2e-health-ops";
    private static readonly string Tbh79Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan79", "vps");

    /// <summary>The clinical columns of hr_health_db (HR.Health's ClinicalDataCatalog).</summary>
    private static readonly (string Table, string Column)[] Tbh79ClinicalColumns =
    [
        ("MedicalRecords", "MedicalHistory"), ("MedicalRecords", "CurrentConditions"), ("MedicalRecords", "Allergies"), ("MedicalRecords", "Disabilities"),
        ("MedicalRecommendations", "Details"),
        ("MedicalCommitteeReports", "Findings"), ("MedicalCommitteeReports", "RejectionReason"), ("MedicalCommitteeReports", "RevisionReason"),
        ("PeriodicMedicalChecks", "Summary"), ("PeriodicMedicalChecks", "Vitals"),
        ("HealthStatusEntries", "Notes"),
        ("HealthRetirementRecords", "Reason"),
        ("EmergencyOverrides", "Reason"), ("EmergencyOverrides", "ReviewNote"),
        ("WorkplaceAccidents", "MedicalDescription"),
    ];

    private static EvidenceRecorder StartTbh79(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"tbh79-{key}-{Guid.NewGuid():N}", Tbh79Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo server (read-only queries; demo users with the password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_TBH_79_vps_no_clinical_field_holds_a_value_that_is_not_protected()
    {
        var recorder = StartTbh79("protected", "Demo server, read: every non-empty value of every clinical column of hr_health_db is a protected value");
        var counts = Tbh79ClinicalColumns.ToDictionary(
            c => $"{c.Table}.{c.Column}",
            c => Sql("hr_health_db", $"select count(*) from \"{c.Table}\" where \"{c.Column}\" is not null and \"{c.Column}\" <> '' and \"{c.Column}\" not like 'CfDJ8%'").Single());
        var protectedValues = Tbh79ClinicalColumns.Sum(c => long.Parse(Sql("hr_health_db",
            $"select count(*) from \"{c.Table}\" where \"{c.Column}\" like 'CfDJ8%'").Single(), System.Globalization.CultureInfo.InvariantCulture));
        recorder.WriteScenarioDbChecks(new { notProtected = counts, protectedValues });
        Assert.All(counts, kv => Assert.True(kv.Value == "0", $"{kv.Key}: {kv.Value} values are not protected"));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_TBH_79_vps_the_four_scrubbed_columns_hold_no_text_after_a_marker_or_a_prefix()
    {
        var recorder = StartTbh79("scrubbed", "Demo server, read: HR.Core's history reasons and employment records' notes, HR.Contracts' separation reasons from HR.Health hold only their marker, the reference and today's fixed line; the archive's medical titles tell the kind and the day alone (PLAN-81)");
        const string fixedLines = "('قرار طبي بالتقاعد — بانتظار إنهاء الخدمة', 'قرار اللجنة الطبية بمهام محدودة — بانتظار قرار الحركة الوظيفية', " +
                                  "'قرار اللجنة الطبية بعمل مكتبي — بانتظار قرار الحركة الوظيفية', 'قرار اللجنة الطبية بتعويض — بانتظار اعتماد الرواتب', " +
                                  "'قرار اللجنة الطبية بالعودة للعمل — لا يغيّر الحالة الوظيفية', 'قرار اللجنة الطبية', 'توصية طبية — بانتظار قرار اللجنة')";
        string Core(string table, string column) =>
            $"select count(*) from \"{table}\" where (\"{column}\" like 'MedicalDecision:%' or \"{column}\" like 'MedicalRecommendation:%') " +
            $"and strpos(\"{column}\", ' — ') > 0 and substr(\"{column}\", strpos(\"{column}\", ' — ') + 3) not in {fixedLines}";
        var histories = Sql("hr_core_db", Core("EmploymentStatusHistories", "Reason")).Single();
        var records = Sql("hr_core_db", Core("EmploymentRecords", "Notes")).Single();
        var separations = Sql("hr_contracts_db",
            "select count(*) from \"SeparationRecords\" where \"SourceKind\" = 'Health' and \"Reason\" is not null and btrim(\"Reason\") <> '' " +
            "and \"Reason\" <> 'قرار اللجنة الطبية — المرجع في سجل الفصل'").Single();
        var titles = Sql("archive_db",
            "select count(*) from \"ArchiveItems\" where (\"SourceType\" in ('medical-decision', 'medical-recommendation') or \"Title\" like 'ملف طبي — %') " +
            "and \"Title\" !~ '^(قرار لجنة طبية|توصية طبية) — [0-9]{4}-[0-9]{2}-[0-9]{2}$'").Single();
        recorder.WriteScenarioDbChecks(new { histories, records, separations, titles });
        Assert.Equal(["0", "0", "0", "0"], [histories, records, separations, titles]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_TBH_79_vps_no_employee_holds_two_active_cards_of_one_provider()
    {
        var recorder = StartTbh79("cards", "Demo server, read: no employee holds two active, uncancelled insurance cards of one provider; the unique index exists");
        var doubled = Sql("hr_health_db",
            "select count(*) from (select 1 from \"InsuranceCards\" where \"Status\" = 1 and not \"IsCancelled\" " +
            "group by \"TenantId\", \"EmployeeId\", lower(btrim(coalesce(\"Provider\", ''))) having count(*) > 1) d").Single();
        var index = Sql("hr_health_db",
            "select count(*) from pg_indexes where tablename = 'InsuranceCards' and indexname = 'UX_InsuranceCards_OneActivePerProvider'").Single();
        recorder.WriteScenarioDbChecks(new { doubled, index });
        Assert.Equal(["0", "1"], [doubled, index]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_TBH_79_vps_the_periodic_checks_page_is_the_administrators_and_not_the_non_clinical_roles()
    {
        var recorder = StartTbh79("policy", $"Demo server: the periodic checks' page answers 200 to {Tbh79Admin} and 403 to {Tbh79NonClinical}");
        var statuses = new Dictionary<string, int>();
        foreach (var user in new[] { Tbh79Admin, Tbh79NonClinical })
        {
            var (client, _) = await SignInAsync(user, DemoPassword(), "/ui/hr-health/Dashboard");
            using (client)
            {
                using var page = await client.GetAsync($"https://{AppDomain}/ui/hr-health/PeriodicMedicalChecks");
                statuses[user] = (int)page.StatusCode;
            }
        }

        recorder.WriteScenarioDbChecks(new { statuses });
        Assert.Equal((int)HttpStatusCode.OK, statuses[Tbh79Admin]);
        Assert.Equal((int)HttpStatusCode.Forbidden, statuses[Tbh79NonClinical]);
        recorder.WriteResult("Pass");
    }
}
