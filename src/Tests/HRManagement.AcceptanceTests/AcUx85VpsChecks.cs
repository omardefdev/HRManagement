using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-85 (P-14) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only, counts and the
/// reference's codes only:</b> the forms of P-7 and P-9 open for the demo's administrator (Payroll's for its processor) with a picker in the field's place; the pickers' new
/// addresses answer them; a code that ended is not offered; the demo's reference holds <c>SEC</c>, <c>UNI</c> and <c>MSC</c>; the numbers of
/// P-3 again, listed and never failed: an old value is the owner's to correct by choosing. Nothing is posted and nothing changes. Evidence
/// under <c>artifacts/plan85/vps</c>, never committed, without a name, an id or a picked value.
/// </summary>
[Trait("Plan", "85")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Ux85Admin = "hradmin";

    /// <summary>Payroll's rows: the administrator carries two payroll roles that conflict, and Payroll refuses such a token (D-PAY-20).</summary>
    private const string Ux85Payroll = "e2e-payroll-processor";
    private const string Ux85National = "00000000-0000-4000-8000-000000000001";
    private static readonly string Ux85Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan85", "vps");

    /// <summary>The codes the demo's employees carry, which <c>DemoMdmReferencePatch</c> adds.</summary>
    private static readonly string[] Ux85DemoCodes = ["SEC", "UNI", "MSC"];

    /// <summary>The forms of P-7 and P-9 that open without a record: the page, the field, and what its control is ({0}: an employee in service).</summary>
    private static readonly (string Page, string Field, string Picker)[] Ux85Forms =
    [
        ("/ui/hr-core/FieldInspectionVisits/Create", "LeadInspectorId", "employee"),
        ("/ui/hr-core/Delegations", "principalEmployeeId", "employee"),
        ("/ui/hr-core/Delegations", "delegateEmployeeId", "employee"),
        ("/ui/hr-core/EmploymentRecords/Create?employeeId={0}", "PositionCode", "funded-position"),
        ("/ui/hr-core/Qualifications?employeeId={0}&showCreate=true", "QualificationCode", "reference"),
        ("/ui/hr-contracts/CommencementRecords/Create", "NotifiedBy", "employee"),
        ("/ui/hr-contracts/CommencementRecords/Create", "ContractId", "contract"),
        ("/ui/hr-contracts/ProbationRecords/Create", "ContractId", "contract"),
        ("/ui/hr-movements/TransferRequests/Create", "FromOrgUnitId", "org-unit"),
        ("/ui/hr-movements/TransferRequests/Create", "TargetLegalRegimeId", "regime-transition"),
        ("/ui/hr-movements/LoanAssignmentRequests/Create", "LendingOrgUnitId", "org-unit"),
        ("/ui/hr-training/QualificationCodes/Create", "RequiredCourseIds", "select"),
        ("/ui/hr-training/TrainingPlans/Create", "PlannedCourseIds", "select"),
        ("/ui/it-infra/SystemPermissionRecords/Create", "UserId", "employee"),
        ("/ui/it-infra/UserDevices/Create", "AssignedTo", "employee"),
        ("/ui/auth-directory/DirectoryEntries/Create", "PrimaryOrgUnitId", "org-unit"),
        ("/ui/idcard/AccessPermissions/Create", "IssuedCardId", "issued-card"),
        ("/ui/payroll/EmployeePayProfiles/Create", "ProposedPayGradeId", "pay-grade"),
        ("/ui/payroll/DeductionRecords/Create", "DeductionType", ""),
    ];

    /// <summary>The columns P-3 counted: where a typed id may stand that is no employee's.</summary>
    private static readonly (string Database, string Table, string Column)[] Ux85EmployeeColumns =
    [
        ("it_infra_db", "SystemPermissionRecords", "UserId"), ("it_infra_db", "UserDevices", "AssignedTo"),
        ("it_infra_db", "ITSupportTickets", "ReportedBy"), ("it_infra_db", "ITSupportTickets", "AssignedTo"),
        ("compliance_db", "LegalCases", "AssignedTo"), ("compliance_db", "Complaints", "AssignedTo"),
        ("payroll_db", "FraudAlerts", "OwnerId"), ("admin_db", "ReceiptRecords", "ReceivedBy"), ("hr_contracts_db", "CommencementRecords", "NotifiedBy"),
        ("hr_core_db", "FieldInspectionVisits", "LeadInspectorId"),
    ];

    private static EvidenceRecorder StartUx85(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"ux85-{key}-{Guid.NewGuid():N}", Ux85Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo server (read-only queries; the demo administrator with the password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    private static string Ux85One(string database, string sql) => Sql(database, sql).SingleOrDefault()?.Trim() ?? "";

    private static HashSet<string> Ux85Set(string database, string sql) =>
        [.. Ux85One(database, sql).Split(',', StringSplitOptions.RemoveEmptyEntries)];

    private static HttpClient Ux85Caller(HttpClient administrator, HttpClient payroll, string address) =>
        address.StartsWith("/ui/payroll/", StringComparison.Ordinal) ? payroll : administrator;

    private static string Ux85Employee() =>
        Ux85One("hr_core_db", $"select \"Id\" from \"Employees\" where \"TenantId\" = '{Ux85National}' and \"CurrentStatus\" = 0 and \"PrimaryOrgUnitId\" is not null order by \"Id\" limit 1");

    [SkippableFact]
    public async Task AC_UX_85_vps_the_converted_forms_open_with_a_picker_in_the_fields_place()
    {
        var recorder = StartUx85("forms", $"Demo server: {Ux85Forms.Length} forms of P-7 and P-9 open for {Ux85Admin} (Payroll's for {Ux85Payroll}), each with its picker and without a typed field");
        var employee = Ux85Employee();
        AcceptanceGate.RequireData(recorder, employee.Length == 36, "لا موظف على رأس العمل", "The demo holds no employee in service.");
        var (client, _) = await SignInAsync(Ux85Admin, DemoPassword(), "/ui/hr-core/Employees");
        var (payroll, _) = await SignInAsync(Ux85Payroll, DemoPassword(), "/ui/payroll/EmployeePayProfiles");
        var seen = new List<object>();
        var failed = new List<string>();
        using (client)
        using (payroll)
        {
            foreach (var (path, field, picker) in Ux85Forms)
            {
                using var page = await Ux85Caller(client, payroll, path).GetAsync($"https://{AppDomain}{string.Format(System.Globalization.CultureInfo.InvariantCulture, path, employee)}");
                var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
                var controls = Regex.Matches(html, $@"<(?:select|input|textarea)\b[^>]*\bname=""{field}""[^>]*>", RegexOptions.IgnoreCase)
                    .Select(m => m.Value).Where(c => !c.Contains("type=\"hidden\"", StringComparison.OrdinalIgnoreCase)).ToList();
                var ok = page.StatusCode == HttpStatusCode.OK && controls.Count > 0
                    && controls.All(c => c.StartsWith("<select", StringComparison.OrdinalIgnoreCase) && (picker.Length == 0 || c.Contains($"data-hr-picker=\"{picker}\"", StringComparison.Ordinal)));
                var shown = path.Split('?')[0];
                seen.Add(new { page = shown, field, picker, status = (int)page.StatusCode, controls = controls.Count, ok });
                if (!ok)
                    failed.Add($"{shown} {field} ({(int)page.StatusCode}, {controls.Count} control(s))");
            }
        }

        recorder.WriteScenarioDbChecks(new { seen });
        Assert.True(failed.Count == 0, "Forms without their picker: " + string.Join("; ", failed));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_UX_85_vps_the_pickers_new_addresses_answer_and_offer_no_code_that_ended()
    {
        var recorder = StartUx85("addresses", $"Demo server: the pickers' new addresses answer {Ux85Admin} (Payroll's {Ux85Payroll}); the reference's address offers the codes in force and none that is stopped or past its last day");
        var employee = Ux85Employee();
        AcceptanceGate.RequireData(recorder, employee.Length == 36, "لا موظف على رأس العمل", "The demo holds no employee in service.");
        var unit = Ux85One("hr_core_db", $"select \"OrgUnitId\" from \"FundedPositions\" where \"TenantId\" = '{Ux85National}' and \"OrgUnitId\" is not null order by \"PositionCode\" limit 1");
        // The day the forms send: a picker that names none offers a code past its last day too, as before this plan.
        var today = Ux85One("hr_core_db", "select to_char(now() at time zone 'Asia/Damascus', 'YYYY-MM-DD')");
        string[] addresses =
        [
            $"/ui/hr-core/api/lookup/org-units?ofEmployee={employee}", $"/ui/hr-core/api/lookup/regime-transitions?ofEmployee={employee}",
            $"/ui/hr-core/api/lookup/funded-positions?orgUnitId={unit}", $"/ui/hr-contracts/api/lookup/contracts?ofEmployee={employee}",
            $"/ui/idcard/api/lookup/issued-cards?ofEmployee={employee}", $"/ui/payroll/api/lookup/pay-grades?asOf={today}",
        ];
        var answers = new List<object>();
        var failed = new List<string>();
        var codes = new List<object>();
        var (client, _) = await SignInAsync(Ux85Admin, DemoPassword(), "/ui/hr-core/Employees");
        var (payroll, _) = await SignInAsync(Ux85Payroll, DemoPassword(), "/ui/payroll/EmployeePayProfiles");
        using (client)
        using (payroll)
        {
            foreach (var address in addresses)
            {
                using var answer = await Ux85Caller(client, payroll, address).GetAsync($"https://{AppDomain}{address}");
                var items = answer.StatusCode == HttpStatusCode.OK
                    ? JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement.GetProperty("items").GetArrayLength()
                    : -1;
                answers.Add(new { address = address.Split('?')[0], status = (int)answer.StatusCode, items });
                if (items < 0)
                    failed.Add($"{address.Split('?')[0]}: {(int)answer.StatusCode}");
            }

            foreach (var kind in new[] { "Grade", "Qualification", "Currency" })
            {
                string Codes(string where) => $"select coalesce(string_agg(\"Code\", ','), '') from \"ReferenceCatalogEntries\" where \"TenantId\" = '{Ux85National}' and \"CatalogKind\" = '{kind}' and {where}";
                // A day is the agency's: one that begins or ends at the turn of the day is read as the service reads it, in Damascus.
                const string day = "(now() at time zone 'Asia/Damascus')::date";
                var ended = Ux85Set("hr_core_db", Codes($"(not \"IsActive\" or \"ValidTo\"::date < {day} or \"ValidFrom\"::date > {day})"));
                var offered = new HashSet<string>(StringComparer.Ordinal);
                foreach (var code in Ux85Set("hr_core_db", Codes("true")))
                {
                    using var answer = await client.GetAsync($"https://{AppDomain}/ui/hr-core/api/lookup/reference-data?kind={kind}&q={Uri.EscapeDataString(code)}&asOf={today}");
                    var body = await answer.Content.ReadAsStringAsync();
                    if (answer.StatusCode != HttpStatusCode.OK)
                        failed.Add($"reference-data {kind}: {(int)answer.StatusCode}");
                    else if (body.Contains($"\"{code}\"", StringComparison.Ordinal))
                        offered.Add(code);
                }

                var wrong = offered.Intersect(ended).Order(StringComparer.Ordinal).ToList();
                codes.Add(new { kind, offered = offered.Count, ended = ended.Count, endedAndOffered = wrong });
                if (wrong.Count > 0)
                    failed.Add($"{kind}: ended and offered: {string.Join(", ", wrong)}");
                if (offered.Count == 0)
                    failed.Add($"{kind}: nothing is offered");
            }
        }

        recorder.WriteScenarioDbChecks(new { answers, codes });
        Assert.True(failed.Count == 0, string.Join("; ", failed.Distinct()));
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_UX_85_vps_the_reference_holds_the_demos_codes_and_the_old_values_are_listed()
    {
        var recorder = StartUx85("numbers", "Demo server, read: the reference holds SEC, UNI and MSC; the numbers of P-3 again: values that are no employee's, codes nobody defined, deductions' types (listed, never failed)");
        var reference = Ux85Set("hr_core_db", $"select coalesce(string_agg(\"Code\", ','), '') from \"ReferenceCatalogEntries\" where \"TenantId\" = '{Ux85National}' and \"CatalogKind\" = 'Qualification'");
        var carried = Ux85Set("hr_core_db",
            "select coalesce(string_agg(distinct \"QualificationCode\", ','), '') from \"Qualifications\" where \"QualificationCode\" is not null and \"QualificationCode\" !~* '^[0-9a-f-]{36}$'");
        var employees = Sql("hr_core_db", "select \"Id\" from \"Employees\"").Select(x => x.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var people = new List<object>();
        foreach (var (database, table, column) in Ux85EmployeeColumns)
        {
            var set = Sql(database, $"select \"{column}\" from \"{table}\" where \"{column}\" is not null").Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            people.Add(new { table, column, set = set.Count, notAnEmployee = set.Count(x => !employees.Contains(x)) });
        }

        var unknownPositions = Ux85One("hr_core_db",
            "select count(*) from \"EmploymentRecords\" r where \"PositionCode\" is not null and not exists (select 1 from \"FundedPositions\" f where f.\"PositionCode\" = r.\"PositionCode\")");
        var deductions = Ux85One("payroll_db",
            "select count(*) filter (where exists (select 1 from \"DeductionTypes\" t where t.\"NameAr\" = d.\"DeductionType\")) || '/' || count(*) from \"DeductionRecords\" d");
        var missing = Ux85DemoCodes.Where(c => !reference.Contains(c)).ToList();
        recorder.WriteScenarioDbChecks(new
        {
            missing,
            qualificationCodesNobodyDefined = carried.Where(c => !reference.Contains(c)).Order(StringComparer.Ordinal),
            people,
            unknownPositions,
            deductionsByANameOfTheListOfAll = deductions,
        });
        Assert.Empty(missing);
        recorder.WriteResult("Pass");
    }
}
