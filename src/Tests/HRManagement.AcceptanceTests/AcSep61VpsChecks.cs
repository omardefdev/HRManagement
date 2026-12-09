using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-61 (P8, P-16, P-17) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. The demo's own
/// users act (the password read into memory only); evidence goes under <c>artifacts/plan61/vps</c>, never committed, and holds ids,
/// statuses and counts only — never a name, a national number or an amount.
/// <para>
/// They read the catalog, see three refusals that create nothing (a type the regime does not allow, a resignation short of its notice
/// without a reason, a terminal status on the employee edit page), draft one Resignation and cancel it with «PLAN-61 server check», and
/// list the pay profiles a dismissal closed before PLAN-61, read-only. They add no user, never submit or execute a separation, never
/// create a disciplinary action, a legal case or a medical decision, and never restore a profile.
/// </para>
/// The expectations from the picture before the deploy (<c>artifacts/plan61/vps/picture.sh</c>), in the environment: <c>SEP061_VPS_TAG</c>
/// (the deployed tag), <c>SEP061_VPS_EMPTY</c> (the records with an empty employee not cancelled before the deploy: what the cleanup
/// cancels) and <c>SEP061_VPS_DEACTIVATIONS</c> (the profiles the report should list).
/// </summary>
[Trait("Plan", "61")]
[Trait("Wave", "1")]
public partial class AcOps36VpsBootTests
{
    private const string Sep61Maker = "e2e-maker-contracts";
    private const string Sep61CoreEditor = "e2e-delegate-hr";
    private const string Sep61PayrollApprover = "e2e-payroll-approver";
    private const string Sep61Marker = "PLAN-61 server check";
    private const string Sep61Law50Name = "القانون الأساسي للعاملين في الدولة";

    private static readonly string Sep61Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan61", "vps");

    private static EvidenceRecorder StartSep61(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"sep61-{key}-{Guid.NewGuid():N}", Sep61Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "the demo's users (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    private static string Sep61Env(string name) => VpsPicture.Value($"SEP061_VPS_{name}") ?? "";

    /// <summary>Damascus's today (UTC+3 all year), as the separation clock reads it.</summary>
    private static DateOnly Sep61Today() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    private static string Sep61Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<(int Status, string Html)> Sep61PostAsync(HttpClient client, string tokenPage, string path, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await TokenAsync(client, tokenPage);
        var (status, _, body) = await PostFormAsync(client, path, fields);
        return (status, WebUtility.HtmlDecode(body));
    }

    private static string Sep61RecordsOf(string employee) => Sep60One(Sep60Contracts,
        $"select count(*) from \"SeparationRecords\" where \"EmployeeId\" = '{employee}'");

    // ------------------------------------------------------------------------------------------------ the release

    /// <summary>The records with an empty employee PLAN-61 cancelled; PLAN-68: shared with the picture tool.</summary>
    internal static string Sep61CancelledEmpty() => Sep60One(Sep60Contracts,
        "select count(*) from \"SeparationRecords\" where \"CancellationReason\" = 'PLAN-61: حكم بلا موظف'");

    [SkippableFact]
    public void AC_SEP_61_vps_the_release_runs_both_SEP061_migrations_are_applied_and_the_v2_pack_is_loaded()
    {
        var recorder = StartSep61("release",
            "Demo server: PLAN-61's tag runs, every container healthy, both SEP061 migrations applied and none pending, hr-contracts-web logs the v2 pack's fingerprint");
        var expectedTag = Sep61Env("TAG");
        var tags = Sh("docker ps --format '{{.Image}}' | grep -o ':[0-9a-f]\\{12\\}$' | sort | uniq -c").Output.Trim();
        var unhealthy = Sh("docker ps --format '{{.Names}} {{.Status}}' | grep -v '(healthy)' | grep -ci 'starting\\|unhealthy' || true").Output.Trim();
        var migrations = Directory.GetFiles(Path.Combine(AcceptanceHarness.RepoRoot, "src", "Services", "HRContracts", "HR.Contracts.Infrastructure", "Migrations"), "*.cs")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => n is not null && !n.EndsWith(".Designer", StringComparison.Ordinal) && !n.EndsWith("ModelSnapshot", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        var applied = Sql(Sep60Contracts, "select \"MigrationId\" from \"__EFMigrationsHistory\" where \"MigrationId\" like '%_SEP061_%' order by 1").ToList();
        var last = Sep60One(Sep60Contracts, "select \"MigrationId\" from \"__EFMigrationsHistory\" order by \"MigrationId\" desc limit 1");
        var expectedSha = Convert.ToHexStringLower(SHA256.HashData(System.IO.File.ReadAllBytes(Path.Combine(AcceptanceHarness.RepoRoot, "docs", "syr", "service-regimes.json"))));
        var line = Sh($"docker logs {ContainerOf("hr-contracts-web")} 2>&1 | grep -m1 'LegalPack loaded pack=syr003-service-regimes-v1' || true").Output.Trim();
        recorder.WriteScenarioDbChecks(new { expectedTag, tags, unhealthy, applied, last, lastInTheTree = migrations.Last(), expectedSha, line });

        Assert.False(string.IsNullOrWhiteSpace(expectedTag), "Set SEP061_VPS_TAG to the deployed tag.");
        Assert.Contains(":" + expectedTag, tags, StringComparison.Ordinal);
        Assert.DoesNotMatch(@":(?!" + expectedTag + @")[0-9a-f]{12}", tags);
        Assert.Equal("0", unhealthy);
        Assert.Equal(2, applied.Count);
        Assert.Contains(applied, m => m.EndsWith("_SEP061_SeparationSourceAndEvidence", StringComparison.Ordinal));
        Assert.Contains(applied, m => m.EndsWith("_SEP061_CancelEmptyEmployeeSeparations", StringComparison.Ordinal));
        Assert.Equal(migrations.Last(), last);
        Assert.Contains($"sha256={expectedSha}", line, StringComparison.Ordinal);
        Assert.Contains("separationRules=4", line, StringComparison.Ordinal);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the migrations' data

    [SkippableFact]
    public void AC_SEP_61_vps_the_migrations_cancelled_what_the_picture_predicts_and_left_the_columns_the_index_and_FORCE()
    {
        var recorder = StartSep61("migrations",
            "Demo server: no record with an empty employee left open, as many cancelled by PLAN-61 as the picture predicted; the new columns, the source index, FORCE on the three tables");
        var emptyOpen = Sep60One(Sep60Contracts,
            "select count(*) from \"SeparationRecords\" where \"EmployeeId\" = '00000000-0000-0000-0000-000000000000' and \"Status\" <> 'Cancelled'");
        var cancelled = Sep61CancelledEmpty();
        var columns = Sql(Sep60Contracts,
            "select column_name from information_schema.columns where table_name = 'SeparationRecords' and column_name in " +
            "('SourceKind','SourceEntityId','SourceReference','EvidenceReference','EvidenceDate','EvidenceFileId','NoticeExceptionReason'," +
            "'LegalRuleStatus','SourceFinalityConfirmation','LaterSourceReferences') order by 1").ToList();
        var sourceKinds = Sql(Sep60Contracts, "select \"SourceKind\", count(*) from \"SeparationRecords\" group by 1 order by 1").ToList();
        var index = Sep60One(Sep60Contracts, "select indexdef from pg_indexes where indexname = 'IX_SeparationRecords_Tenant_Source'");
        var force = Sql(Sep60Contracts,
            "select relname, relforcerowsecurity from pg_class where relname in ('SeparationRecords', 'ServiceTransactions', 'ServiceTransactionStateHistories') order by 1").ToList();
        recorder.WriteScenarioDbChecks(new { emptyOpen, cancelled, expectedCancelled = Sep61Env("EMPTY"), columns, sourceKinds, index, force });

        Assert.Equal("0", emptyOpen);
        Assert.False(string.IsNullOrEmpty(Sep61Env("EMPTY")), "Set SEP061_VPS_EMPTY from the picture before the deploy.");
        Assert.Equal(Sep61Env("EMPTY"), cancelled);
        Assert.Equal(10, columns.Count);
        Assert.Contains("(\"TenantId\", \"SourceKind\", \"SourceEntityId\")", index, StringComparison.Ordinal);
        Assert.Contains("WHERE (\"SourceEntityId\" IS NOT NULL)", index, StringComparison.Ordinal);
        Assert.Equal(3, force.Count);
        Assert.All(force, f => Assert.EndsWith("|t", f, StringComparison.Ordinal));
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the catalog and the refusals

    /// <summary>An active demo employee that no realm user is (no one acts on himself), not on legal hold, for the edit page's refusal.</summary>
    private static string Sep61EmployeeWithNoUser()
    {
        var users = Sql("keycloak_db",
                "select ua.value from user_attribute ua join user_entity u on u.id = ua.user_id join realm r on r.id = u.realm_id " +
                "where r.name = 'hrmanagement' and ua.name = 'employee_id'")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidate = Sql(Sep60Core,
                "select \"Id\" from \"Employees\" where \"CurrentStatus\" = 0 and not \"LegalHold\" order by \"Id\" limit 50")
            .FirstOrDefault(id => !users.Contains(id));
        Assert.False(string.IsNullOrEmpty(candidate), "No active demo employee without a realm user.");
        return candidate!;
    }

    [SkippableFact]
    [VpsWrites(VpsWriteKind.AuditOnly, "two creates and an edit refused, nothing created", "gateway_audit_db.gateway_audit_entries")]
    public async Task AC_SEP_61_vps_the_catalog_answers_and_a_wrong_type_a_short_notice_and_a_terminal_edit_are_refused_with_nothing_created()
    {
        var recorder = StartSep61("catalog",
            "Demo server: AllowedTypes for a law50 employee (seven types, interim, no contract_end); EndOfContract and a resignation 5 days ahead without a reason refused with no record; Terminated refused on Employees/Edit with the status unchanged");
        var password = DemoPassword();
        var (employee, contract) = Sep60Subject();
        var checks = new Dictionary<string, object?> { ["employee"] = employee, ["contract"] = contract };
        var recordsBefore = Sep61RecordsOf(employee);

        var (maker, _) = await SignInAsync(Sep61Maker, password, "/ui/hr-contracts/");
        using (maker)
        {
            using var answer = await maker.GetAsync($"https://{AppDomain}/ui/hr-contracts/SeparationRecords/AllowedTypes?employeeId={employee}");
            var json = await answer.Content.ReadAsStringAsync();
            recorder.CaptureHttp("allowed-types", "GET", "/ui/hr-contracts/SeparationRecords/AllowedTypes", (int)answer.StatusCode);
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var types = root.GetProperty("types").EnumerateArray()
                .Select(t => (Code: t.GetProperty("code").GetString(), Status: t.GetProperty("legalStatus").GetString(), Notice: t.GetProperty("noticeDays").GetInt32()))
                .ToList();
            checks["catalog"] = new { ok = root.GetProperty("ok").GetBoolean(), regime = root.GetProperty("regime").GetString(), types = types.Select(t => $"{t.Code}|{t.Status}|{t.Notice}").ToList() };
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("law50", root.GetProperty("regime").GetString());
            Assert.Equal(
                ["death", "disciplinary", "judicial", "medical", "resignation", "retirement", "termination"],
                types.Select(t => t.Code!).Order(StringComparer.Ordinal).ToArray());
            Assert.All(types, t => Assert.Equal("ApprovedInterim", t.Status));
            Assert.Equal(30, types.Single(t => t.Code == "resignation").Notice);

            // A type the regime does not allow: refused on the form, before any record.
            var (wrongStatus, wrongHtml) = await Sep61PostAsync(maker, "/ui/hr-contracts/SeparationRecords/Create", "/ui/hr-contracts/SeparationRecords/Create",
                new Dictionary<string, string>
                {
                    ["EmployeeId"] = employee,
                    ["ContractId"] = contract,
                    ["SeparationType"] = "EndOfContract",
                    ["EffectiveDate"] = Sep61Iso(Sep61Today().AddDays(31)),
                    ["Reason"] = $"{Sep61Marker}: a type law50 does not allow"
                });
            checks["endOfContract"] = new { status = wrongStatus, refused = wrongHtml.Contains($"نوع الإنهاء (انتهاء عقد) غير مسموح لنظام الخدمة ({Sep61Law50Name}).", StringComparison.Ordinal) };
            Assert.Contains($"نوع الإنهاء (انتهاء عقد) غير مسموح لنظام الخدمة ({Sep61Law50Name}).", wrongHtml, StringComparison.Ordinal);

            // A resignation 5 days ahead without a reason: refused by its notice.
            var (shortStatus, shortHtml) = await Sep61PostAsync(maker, "/ui/hr-contracts/SeparationRecords/Create", "/ui/hr-contracts/SeparationRecords/Create",
                new Dictionary<string, string>
                {
                    ["EmployeeId"] = employee,
                    ["ContractId"] = contract,
                    ["SeparationType"] = "Resignation",
                    ["EffectiveDate"] = Sep61Iso(Sep61Today().AddDays(5)),
                    ["EvidenceReference"] = $"{Sep61Marker}: كتاب الاستقالة",
                    ["Reason"] = $"{Sep61Marker}: a resignation short of its notice"
                });
            checks["shortNotice"] = new { status = shortStatus, refused = shortHtml.Contains("مهلة الإشعار لنوع الإنهاء (استقالة) 30 يوماً", StringComparison.Ordinal) };
            Assert.Contains("مهلة الإشعار لنوع الإنهاء (استقالة) 30 يوماً", shortHtml, StringComparison.Ordinal);
        }

        var recordsAfter = Sep61RecordsOf(employee);
        checks["records"] = new { before = recordsBefore, after = recordsAfter };
        Assert.Equal(recordsBefore, recordsAfter);

        // A terminal status on the employee edit page: refused, the status and its history unchanged.
        var subject = Sep61EmployeeWithNoUser();
        var row = $"select \"CurrentStatus\" || '|' || md5(row_to_json(e)::text) from \"Employees\" e where \"Id\" = '{subject}'";
        var history = $"select count(*) from \"EmploymentStatusHistories\" where \"EmployeeId\" = '{subject}'";
        var rowBefore = Sep60One(Sep60Core, row);
        var historyBefore = Sep60One(Sep60Core, history);
        var (editor, _) = await SignInAsync(Sep61CoreEditor, password, "/ui/hr-core/");
        using (editor)
        {
            var page = await editor.GetAsync($"https://{AppDomain}/ui/hr-core/Employees/Edit/{subject}");
            var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
            Assert.True(page.IsSuccessStatusCode, $"GET Employees/Edit answered {(int)page.StatusCode}");
            var offered = System.Text.RegularExpressions.Regex.Matches(html, @"<option value=""(Terminated|Retired|Resigned|Deceased)""").Count;
            var fields = AcSep61LegalTypesSingleEntryTests.RenderedFields(html, $"/Employees/Edit/{subject}");
            fields["CurrentStatus"] = "Terminated";
            var (status, posted) = await Sep61PostAsync(editor, $"/ui/hr-core/Employees/Edit/{subject}", $"/ui/hr-core/Employees/Edit/{subject}", fields);
            recorder.CaptureHttp("edit-terminated", "POST", "/ui/hr-core/Employees/Edit/{id}", status);
            checks["edit"] = new
            {
                subject,
                terminalOptionsOffered = offered,
                status,
                refused = posted.Contains("الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.", StringComparison.Ordinal),
                journeyLink = posted.Contains($"/ui/hr-contracts/SeparationWizard/Step1?employeeId={subject}", StringComparison.OrdinalIgnoreCase)
            };
            Assert.Equal(0, offered);
            Assert.Contains("الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.", posted, StringComparison.Ordinal);
        }

        checks["employeeUnchanged"] = rowBefore == Sep60One(Sep60Core, row);
        checks["historyUnchanged"] = historyBefore == Sep60One(Sep60Core, history);
        recorder.WriteScenarioDbChecks(checks);
        Assert.StartsWith("0|", rowBefore, StringComparison.Ordinal);
        Assert.Equal(rowBefore, Sep60One(Sep60Core, row));
        Assert.Equal(historyBefore, Sep60One(Sep60Core, history));
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ a resignation, drafted and cancelled

    [SkippableFact]
    [VpsWrites(VpsWriteKind.Data, "a resignation draft whose reason starts PLAN-61 server check, cancelled", "hr_contracts_db.SeparationRecords", "hr_contracts_db.SeparationChecklists", "hr_contracts_db.ServiceTransactionStateHistories")]
    public async Task AC_SEP_61_vps_a_resignation_is_drafted_with_its_notice_and_letter_then_cancelled_with_its_reason()
    {
        var recorder = StartSep61("draft",
            "Demo server: a Resignation 31 days ahead (Damascus) with the letter's reference, created by e2e-maker-contracts as a Draft (Manual, ApprovedInterim), then cancelled with «PLAN-61 server check»; never submitted");
        var password = DemoPassword();
        var (employee, contract) = Sep60Subject();
        var effective = Sep61Iso(Sep61Today().AddDays(31));
        string? record = null;
        var checks = new Dictionary<string, object?> { ["employee"] = employee, ["contract"] = contract, ["effectiveDate"] = effective };
        var (maker, _) = await SignInAsync(Sep61Maker, password, "/ui/hr-contracts/");
        using var _maker = maker;
        try
        {
            var (created, _) = await Sep61PostAsync(maker, "/ui/hr-contracts/SeparationRecords/Create", "/ui/hr-contracts/SeparationRecords/Create",
                new Dictionary<string, string>
                {
                    ["EmployeeId"] = employee,
                    ["ContractId"] = contract,
                    ["SeparationType"] = "Resignation",
                    ["EffectiveDate"] = effective,
                    ["EvidenceReference"] = $"{Sep61Marker}: كتاب الاستقالة",
                    ["Reason"] = $"{Sep61Marker}: a resignation drafted, then cancelled"
                });
            record = Sep60One(Sep60Contracts,
                $"select \"Id\" from \"SeparationRecords\" where \"EmployeeId\" = '{employee}' and \"Reason\" like '{Sep61Marker}%' and \"Status\" <> 'Cancelled' order by \"CreatedAt\" desc limit 1");
            checks["create"] = created;
            checks["record"] = record;
            Assert.False(string.IsNullOrEmpty(record), $"The creation answered {created} and made no record.");
            var row = Sep60One(Sep60Contracts,
                "select \"Status\" || '|' || \"SourceKind\" || '|' || coalesce(\"LegalRuleStatus\", '') || '|' || coalesce(\"WorkflowInstanceId\"::text, 'none') " +
                $"from \"SeparationRecords\" where \"Id\" = '{record}'");
            checks["afterTheCreation"] = row;
            Assert.Equal("Draft|Manual|ApprovedInterim|none", row);
        }
        finally
        {
            if (!string.IsNullOrEmpty(record) && Sep60State(record).Status == "Draft")
            {
                var (cancel, _) = await Sep61PostAsync(maker, $"/ui/hr-contracts/SeparationRecords/Details/{record}", $"/ui/hr-contracts/SeparationRecords/Cancel/{record}",
                    new Dictionary<string, string> { ["reason"] = $"{Sep61Marker}: cancelled as drafted (never submitted)" });
                checks["cancel"] = cancel;
                checks["afterTheCancellation"] = Sep60State(record).Status;
            }

            checks["openCheckRecords"] = Sep60One(Sep60Contracts,
                $"select count(*) from \"SeparationRecords\" where \"Reason\" like '{Sep61Marker}%' and \"Status\" <> 'Cancelled'");
            recorder.WriteScenarioDbChecks(checks);
        }

        Assert.Equal("Cancelled", checks["afterTheCancellation"]);
        Assert.Equal("0", checks["openCheckRecords"]);
        recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ the deactivations, read-only

    [SkippableFact]
    public async Task AC_SEP_61_vps_the_profiles_a_dismissal_closed_are_listed_read_only_for_the_owner()
    {
        var recorder = StartSep61("deactivations",
            "Demo server: e2e-payroll-approver lists the pay profiles a dismissal closed before PLAN-61 (GET only); the list goes to the final report for the owner");
        var password = DemoPassword();
        var (approver, _) = await SignInAsync(Sep61PayrollApprover, password, "/ui/payroll/");
        using var _approver = approver;
        using var answer = await approver.GetAsync($"https://{AppDomain}/ui/payroll/api/payroll/disciplinary-deactivations");
        var json = await answer.Content.ReadAsStringAsync();
        recorder.CaptureHttp("list", "GET", "/ui/payroll/api/payroll/disciplinary-deactivations", (int)answer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.EnumerateArray()
            .Select(i => new
            {
                profileId = i.GetProperty("profileId").GetString(),
                employeeId = i.GetProperty("employeeId").GetString(),
                actionId = i.GetProperty("actionId").ValueKind == JsonValueKind.Null ? null : i.GetProperty("actionId").GetString(),
                markedAt = i.GetProperty("markedAt").GetString()
            })
            .ToList();
        recorder.WriteScenarioDbChecks(new { listed = items.Count, expected = Sep61Env("DEACTIVATIONS"), items, restored = 0 });

        Assert.False(string.IsNullOrEmpty(Sep61Env("DEACTIVATIONS")), "Set SEP061_VPS_DEACTIVATIONS from the picture before the deploy.");
        Assert.Equal(Sep61Env("DEACTIVATIONS"), items.Count.ToString(CultureInfo.InvariantCulture));
        recorder.WriteResult("Pass");
    }
}
