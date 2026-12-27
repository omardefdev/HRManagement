using System.Net;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-84 (P-11, P-14) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only, numbers
/// and grade codes only</b>: the reference holds each of the demo's ten codes and every grade code of an active job or a position (a code
/// there but inactive by the owner's hand is listed, not failed); no pay grade's code is absent from the reference (the two databases read
/// apart); the seventeen pages that got a menu link answer 200 to the demo's administrator; the funded positions' list shows no Latin status
/// and no card's id beside its heading. They decide nothing and change nothing. Evidence under <c>artifacts/plan84/vps</c>, never committed.
/// </summary>
[Trait("Plan", "84")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Ux84Admin = "hradmin";
    private const string Ux84National = "00000000-0000-4000-8000-000000000001";
    private static readonly string Ux84Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan84", "vps");

    private static readonly string[] Ux84DemoCodes = ["G1", "G2", "G3", "G4", "G5", "G6", "G7", "G8", "G9", "G10"];

    /// <summary>The seventeen pages of P-7 that got a link in a module's menu.</summary>
    private static readonly string[] Ux84LinkedPages =
    [
        "/ui/hr-core/Delegations", "/ui/hr-core/EmployeeCorrections", "/ui/hr-core/BenefitPlans", "/ui/hr-core/OfferLetters",
        "/ui/hr-core/CodePolicies", "/ui/hr-core/DataImport", "/ui/hr-core/ServiceRegimeExceptions",
        "/ui/hr-contracts/CommencementRecords", "/ui/hr-contracts/ProbationRecords", "/ui/hr-contracts/AdministrativeDecisions",
        "/ui/hr-contracts/ContractTypes", "/ui/hr-contracts/ContractTypeRegimeMaps",
        "/ui/hr-movements/PromotionRequests", "/ui/hr-movements/DelegationRequests", "/ui/hr-movements/LoanAssignmentRequests",
        "/ui/compliance/DisciplinaryAppeals", "/ui/payroll/PayrollConfigurations",
    ];

    private static EvidenceRecorder StartUx84(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"ux84-{key}-{Guid.NewGuid():N}", Ux84Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo server (read-only queries; the demo administrator with the password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    /// <summary>The default agency's grade codes in the reference: code → active.</summary>
    private static Dictionary<string, bool> Ux84ReferenceGrades() =>
        Sql("hr_core_db",
                $"select coalesce(string_agg(\"Code\" || '|' || \"IsActive\"::text, ',' order by \"Code\"), 'none') from \"ReferenceCatalogEntries\" " +
                $"where \"TenantId\" = '{Ux84National}' and \"CatalogKind\" = 'Grade'")
            .Single().Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Where(r => r != "none")
            .Select(r => r.Split('|'))
            .ToDictionary(p => p[0], p => p[1] == "true", StringComparer.Ordinal);

    [SkippableFact]
    public void AC_UX_84_vps_the_reference_holds_the_demos_codes_and_every_grade_code_of_a_job_or_a_position()
    {
        var recorder = StartUx84("grades", "Demo server, read: the default agency's reference holds each of G1..G10; no grade code of an active job or of a funded position is absent from it (a code there but inactive is listed)");
        var reference = Ux84ReferenceGrades();
        var used = Sql("hr_core_db",
                "select coalesce(string_agg(distinct c, ',' order by c), 'none') from (select \"GradeCode\" c from \"JobCatalogEntries\" where \"IsActive\" " +
                "union select \"GradeCode\" from \"FundedPositions\") u")
            .Single().Split(',', StringSplitOptions.RemoveEmptyEntries).Where(c => c != "none").ToList();
        var missingDemo = Ux84DemoCodes.Where(c => !reference.ContainsKey(c)).ToList();
        var usedAbsent = used.Where(c => !reference.ContainsKey(c)).ToList();
        var usedInactive = used.Where(c => reference.TryGetValue(c, out var active) && !active).ToList();
        recorder.WriteScenarioDbChecks(new { referenceGrades = reference.Count, used, missingDemo, usedAbsent, usedInactive });
        Assert.Empty(missingDemo);
        Assert.Empty(usedAbsent);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_UX_84_vps_no_pay_grades_code_is_absent_from_the_reference()
    {
        var recorder = StartUx84("pay-grades", "Demo server, read: every pay grade's code of Payroll (default agency) is a grade code of HR.Core's reference — the two databases read apart and compared here");
        var reference = Ux84ReferenceGrades();
        var payGrades = Sql("payroll_db",
                $"select coalesce(string_agg(distinct \"GradeCode\", ',' order by \"GradeCode\"), 'none') from \"PayGrades\" where \"TenantId\" = '{Ux84National}'")
            .Single().Split(',', StringSplitOptions.RemoveEmptyEntries).Where(c => c != "none").ToList();
        var absent = payGrades.Where(c => !reference.ContainsKey(c)).ToList();
        recorder.WriteScenarioDbChecks(new { payGrades, absent });
        Assert.Empty(absent);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_UX_84_vps_the_seventeen_newly_linked_pages_answer_200_to_the_administrator()
    {
        var recorder = StartUx84("pages", $"Demo server: each of the seventeen pages that got a link in a module's menu answers 200 to {Ux84Admin}");
        var (client, _) = await SignInAsync(Ux84Admin, DemoPassword(), "/ui/hr-core/Employees");
        var statuses = new Dictionary<string, int>(StringComparer.Ordinal);
        using (client)
        {
            foreach (var path in Ux84LinkedPages)
            {
                using var page = await client.GetAsync($"https://{AppDomain}{path}");
                statuses[path] = (int)page.StatusCode;
            }
        }

        recorder.WriteScenarioDbChecks(new { statuses });
        var failed = statuses.Where(s => s.Value != (int)HttpStatusCode.OK).Select(s => $"{s.Key}: {s.Value}").ToList();
        Assert.True(failed.Count == 0, "Pages that do not answer 200: " + string.Join(", ", failed));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_UX_84_vps_the_funded_positions_list_shows_no_latin_status_and_no_cards_id()
    {
        var recorder = StartUx84("positions-list", $"Demo server: the funded positions' list, as {Ux84Admin}, offers its statuses in Arabic and shows no card's id beside its heading");
        var (client, _) = await SignInAsync(Ux84Admin, DemoPassword(), "/ui/hr-core/FundedPositions");
        string html;
        int status;
        using (client)
        {
            using var page = await client.GetAsync($"https://{AppDomain}/ui/hr-core/FundedPositions");
            status = (int)page.StatusCode;
            html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        }

        var select = Regex.Match(html, @"<select[^>]*name=""Status""[^>]*>(?<body>.*?)</select>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var options = Regex.Matches(select.Groups["body"].Value, @"<option[^>]*>(?<text>[^<]*)</option>").Select(m => m.Groups["text"].Value.Trim()).ToList();
        var latinOptions = options.Count(o => Regex.IsMatch(o, "[A-Za-z]"));
        var cardIds = Regex.Matches(html, @"hr-internal-code"">\s*[A-Z]+-[0-9]{3}\s*<").Count;
        recorder.WriteScenarioDbChecks(new { status, statusFilter = select.Success, options = options.Count, latinOptions, cardIds });
        Assert.Equal((int)HttpStatusCode.OK, status);
        Assert.True(select.Success && options.Count > 1, "The list renders no status filter.");
        Assert.Equal(0, latinOptions);
        Assert.Equal(0, cardIds);
        recorder.WriteResult("Pass");
    }
}
