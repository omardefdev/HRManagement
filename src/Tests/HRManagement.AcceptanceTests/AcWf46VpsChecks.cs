using System.Net;
using HRManagement.E2E;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-46 (P7) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. The demo users' password is read
/// from the server's .env into memory only. Evidence goes under <c>artifacts/plan46/vps</c>: it is never committed. The checks leave, on the
/// demo server, a processed card request and a withdrawn one. PLAN-75: the warning check now proves a decision without a closed inquiry is
/// refused and leaves nothing (the approved warnings it left before PLAN-75 stay as they are).
/// </summary>
[Trait("Plan", "46")]
[Trait("Wave", "1")]
public partial class AcOps36VpsBootTests
{
    private const string Wf46CardMaker = "e2e-idcard-maker";
    private const string Wf46CardChecker = "e2e-idcard-checker";
    private const string Wf46ComplianceMaker = "e2e-compliance";

    private static EvidenceRecorder StartWf46(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"wf46-{key}-{Guid.NewGuid():N}", Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan46", "vps"))
        {
            ScenarioKey = key
        };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_WF_46_vps_the_migrations_the_old_actions_and_the_definitions()
    {
        var recorder = StartWf46("vps-schema", "Demo server: both migrations, the actions published before approved and never again, the definitions");

        Assert.Single(Sql("idcard_db", "select \"MigrationId\" from \"__EFMigrationsHistory\" where \"MigrationId\" like '%WF046_CardRequestApproval'"));
        Assert.Single(Sql("compliance_db", "select \"MigrationId\" from \"__EFMigrationsHistory\" where \"MigrationId\" like '%WF046_DisciplinaryApproval'"));
        Assert.Equal("t", Sql("compliance_db", "select relforcerowsecurity from pg_class where oid = '\"DisciplinaryActions\"'::regclass").Single());
        Assert.Equal("t", Sql("idcard_db", "select relforcerowsecurity from pg_class where oid = '\"CardRequests\"'::regclass").Single());

        // Every action published before PLAN-46 is approved-before-engine, stamped, and reached payroll at most once.
        var old = Sql("compliance_db",
            "select count(*), count(*) filter (where \"ApprovalStatus\" = 2 and \"OutcomePublishedAt\" = \"CreatedAt\") from \"DisciplinaryActions\" where \"ApprovedBeforeEngine\"").Single().Split('|');
        Assert.Equal(old[0], old[1]);
        var oldIds = Sql("compliance_db", "select \"Id\" from \"DisciplinaryActions\" where \"ApprovedBeforeEngine\"");
        var twice = oldIds.Count(id => int.Parse(Sql("payroll_db",
            $"select count(*) from \"PayrollAdjustments\" where \"AdjustmentReason\" like '%DisciplinaryAction-{id}%'").Single(), System.Globalization.CultureInfo.InvariantCulture) > 1);
        Assert.Equal(0, twice);

        var versions = Sql("hr_core_db",
            "select \"Code\", \"Version\", \"Status\", \"IsPublished\" from \"WorkflowDefinitions\" where \"Code\" in ('ID-CARD-ISSUANCE','DISCIPLINARY-APPROVAL') order by 1, 2");
        Assert.Equal(
            ["DISCIPLINARY-APPROVAL|1|Retired|f", "DISCIPLINARY-APPROVAL|2|Published|t", "ID-CARD-ISSUANCE|1|Retired|f", "ID-CARD-ISSUANCE|2|Published|t"],
            versions);
        Assert.Equal("0", Sql("hr_core_db",
            "select count(*) from \"WorkflowDefinitions\" where \"Code\" in ('HIRE-WIZARD','TRANSFER-APPROVAL','IT-TICKET','SEPARATION-WIZARD') and \"IsPublished\"").Single());

        var (code, settings) = Sh($"docker exec {ContainerOf("hr-core-web")} sh -c {Q("grep -c -E '\"(SeparationRecord|DisciplinaryAction|CardRequest|Ticket)\"' /app/appsettings.Production.json || true")}");
        Assert.True(code == 0, settings);
        Assert.Equal("0", settings.Trim());

        recorder.WriteScenarioDbChecks(new { oldActions = old[0], publishedTwice = twice, versions });
        recorder.WriteScenarioSteps(
            "psql: both WF046 migrations are recorded and both tables keep forced row security; every action from before is Approved, approved-before-engine and stamped,\n" +
            "and none has more than one payroll record; card and discipline have v1 Retired and v2 Published; the four orphans are unpublished; the running settings exempt no type.");
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    [VpsWrites(VpsWriteKind.Data, "for the demo's first active employee: a card request (a replacement of his active card when he holds one, which it revokes) issued; a second replacement request submitted, withdrawn and cancelled with its reason — every run leaves him one active card and no open request (PLAN-77)", "idcard_db.CardRequests", "idcard_db.IssuedCards", "hr_core_db.WorkflowInstances", "idcard_db.CardChecklists")]
    public async Task AC_WF_46_vps_a_card_through_the_card_office_and_a_withdrawal()
    {
        var recorder = StartWf46("vps-card", "Demo server: a card request submitted, approved by the second card officer from the inbox, processed; a withdrawal");
        var password = DemoPassword();

        var (maker, _) = await SignInAsync(Wf46CardMaker, password, "/ui/idcard/");
        var (checker, _) = await SignInAsync(Wf46CardChecker, password, "/ui/idcard/");
        using (maker)
        using (checker)
        {
            // PLAN-77 (P-6, P-11): a real employee in service (the demo's first active one), never an invented id. When he holds an active
            // card the request is its replacement (its page's «طلب بطاقة بديلة»), else a new request on the Create page.
            var employee = Sql("hr_core_db",
                $"select \"Id\" from \"Employees\" where \"CurrentStatus\" = 0 and \"TenantId\" = '{HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId}' order by \"Id\" limit 1").Single();
            async Task<string> DraftAsync()
            {
                var active = Sql("idcard_db",
                    $"select coalesce((select \"Id\"::text from \"IssuedCards\" where \"EmployeeId\" = '{employee}' and \"Status\" = 0 limit 1), 'none')").Single();
                if (active != "none")
                {
                    await Wf45PostRenderedAsync(maker, $"/ui/idcard/IssuedCards/Details/{active}", "Renew");
                    return Sql("idcard_db",
                        $"select \"Id\" from \"CardRequests\" where \"ReplacesCardId\" = '{active}' and \"Status\" = 0 and not \"IsCancelled\" order by \"CreatedAt\" desc limit 1").Single();
                }

                const string create = "/ui/idcard/CardRequests/Create";
                await PostFormAsync(maker, create, new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = await TokenAsync(maker, create),
                    ["EmployeeId"] = employee,
                    ["RequestDate"] = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    ["Purpose"] = "0"
                });
                return Sql("idcard_db",
                    $"select \"Id\" from \"CardRequests\" where \"EmployeeId\" = '{employee}' and \"RequestedBy\" is not null order by \"CreatedAt\" desc limit 1").Single();
            }

            var request = await DraftAsync();
            var page = $"/ui/idcard/CardRequests/Details/{request}";
            await Wf45PostRenderedAsync(maker, page, "Submit");
            var submitted = Sql("idcard_db", $"select \"Status\", \"WorkflowInstanceId\" from \"CardRequests\" where \"Id\" = '{request}'").Single().Split('|');
            Assert.Equal("3", submitted[0]);
            var instance = submitted[1];

            // The requester sees no approve form; the second officer approves from the inbox.
            Assert.DoesNotContain("/ApproveWorkflow", await Wf45PageAsync(maker, $"/ui/hr-core/WorkflowApprovals/Details/{instance}"), StringComparison.Ordinal);
            using (var employees = await checker.GetAsync($"https://{AppDomain}/ui/hr-core/Employees"))
                Assert.Equal(HttpStatusCode.Forbidden, employees.StatusCode);
            Assert.Contains($"/ui/hr-core/WorkflowApprovals/Details/{instance}", await Wf45PageAsync(checker, "/ui/hr-core/WorkInbox"), StringComparison.OrdinalIgnoreCase);
            await Wf45PostRenderedAsync(checker, $"/ui/hr-core/WorkflowApprovals/Details/{instance}", "ApproveWorkflow", new Dictionary<string, string> { ["Comments"] = "موافق، المستندات مكتملة" });

            var approved = await Wf45PollAsync(() => Sql("idcard_db", $"select \"Status\" from \"CardRequests\" where \"Id\" = '{request}'").Single(), s => s == "4");
            Assert.Equal("4", approved);
            var design = Sql("idcard_db",
                $"select \"Id\" from \"CardDesigns\" where \"ValidityDays\" > 0 and \"TenantId\" = '{HRManagement.SharedKernel.Tenancy.TenantDefaults.DefaultTenantId}' order by \"Id\" limit 1").Single();
            await Wf45PostRenderedAsync(maker, page, "ProcessRequest", new Dictionary<string, string> { ["cardDesignId"] = design });
            var card = Sql("idcard_db", $"select c.\"Status\" from \"IssuedCards\" c join \"CardRequests\" r on r.\"IssuedCardId\" = c.\"Id\" where r.\"Id\" = '{request}'").Single();
            Assert.Equal("0", card);
            Assert.Equal("1", Sql("idcard_db", $"select count(*) from \"IssuedCards\" where \"EmployeeId\" = '{employee}' and \"Status\" = 0").Single());

            // A withdrawal returns a pending request to draft.
            var withdrawn = await DraftAsync();
            var withdrawnPage = $"/ui/idcard/CardRequests/Details/{withdrawn}";
            await Wf45PostRenderedAsync(maker, withdrawnPage, "Submit");
            var withdrawnInstance = Sql("idcard_db", $"select \"WorkflowInstanceId\" from \"CardRequests\" where \"Id\" = '{withdrawn}'").Single();
            await Wf45PostRenderedAsync(maker, withdrawnPage, "Withdraw");
            Assert.Equal("0", Sql("idcard_db", $"select \"Status\" from \"CardRequests\" where \"Id\" = '{withdrawn}'").Single());
            Assert.Equal("Cancelled", Sql("hr_core_db", $"select \"Status\" from \"WorkflowInstances\" where \"Id\" = '{withdrawnInstance}'").Single());
            // No open request is left: the next run can ask for its replacement again.
            await Wf45PostRenderedAsync(maker, withdrawnPage, "Cancel", new Dictionary<string, string> { ["reason"] = "فحص الخادم: طلب مسحوب أُلغي" });
            Assert.Equal("true", Sql("idcard_db", $"select \"IsCancelled\"::text from \"CardRequests\" where \"Id\" = '{withdrawn}'").Single());

            recorder.WriteScenarioDbChecks(new { employee, request, instance, card = "Active", withdrawn, withdrawnInstance });
            recorder.WriteScenarioSteps(
                $"1. {Wf46CardMaker} creates and submits a card request: PendingApproval with an instance; the requester sees no approve form; {Wf46CardChecker} gets 403 on /ui/hr-core/Employees.\n" +
                $"2. {Wf46CardChecker} approves from the inbox; the request is Approved; {Wf46CardMaker} processes it: an Active card.\n" +
                "3. A second request is submitted and withdrawn: Draft, and its instance Cancelled; then cancelled with its reason (PLAN-77: one active card, no open request left).");
            recorder.WriteResult("Pass");
        }
    }

    /// <summary>
    /// PLAN-75 (P-12): a warning cannot be made and approved on the demo without an investigator closing an inquiry first (AC-ER-75 does that on
    /// the acceptance stack). What this check keeps of PLAN-46's meaning — nothing reaches the engine or payroll without the procedure — it
    /// proves by the refusal: a decision posted with no closed inquiry is refused, and no action, instance or payroll row is written.
    /// </summary>
    [SkippableFact]
    [VpsWrites(VpsWriteKind.AuditOnly, "a warning posted with no closed inquiry, refused before any write; rows compared before and after", "gateway_audit_db.gateway_audit_entries")]
    public async Task AC_WF_46_vps_a_warning_without_a_closed_inquiry_is_refused_and_writes_nothing()
    {
        var recorder = StartWf46("vps-discipline", "Demo server: a warning posted with no closed inquiry is refused; no action, instance or payroll row");
        var password = DemoPassword();
        var employee = Sql("hr_core_db", "select \"Id\"::text from \"Employees\" order by \"Id\" limit 1").Single();
        var token = Guid.NewGuid().ToString("N")[..8];
        string Count(string database, string sql) => Sql(database, sql).Single();
        var before = (
            Actions: Count("compliance_db", "select count(*) from \"DisciplinaryActions\""),
            Instances: Count("hr_core_db", "select count(*) from \"WorkflowInstances\" where \"EntityType\" = 'DisciplinaryAction'"));

        var (maker, _) = await SignInAsync(Wf46ComplianceMaker, password, "/ui/compliance/");
        using (maker)
        {
            const string create = "/ui/compliance/DisciplinaryActions/Create";
            // PLAN-67 (P-11): the notes read as a real note; a short token would find a row, and none must exist.
            var page = await PostFormAsync(maker, create, new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await TokenAsync(maker, create),
                ["EmployeeId"] = employee,
                // PLAN-76 (P-13): no type of the catalogue either; the inquiry's refusal is the one this check reads.
                ["IssuedAt"] = DamascusClock.Input(DateTime.UtcNow),
                ["Notes"] = $"إنذار خطي لتكرار التأخر عن الدوام — {token}"
            });
            Assert.Contains("لا يُقدَّم قرار تأديبي بلا تحقيق", WebUtility.HtmlDecode(page.Body), StringComparison.Ordinal);
        }

        Assert.Equal("0", Count("compliance_db", $"select count(*) from \"DisciplinaryActions\" where \"Notes\" like '%{token}'"));
        var after = (
            Actions: Count("compliance_db", "select count(*) from \"DisciplinaryActions\""),
            Instances: Count("hr_core_db", "select count(*) from \"WorkflowInstances\" where \"EntityType\" = 'DisciplinaryAction'"));
        Assert.Equal(before, after);

        recorder.WriteScenarioDbChecks(new { before = before.ToString(), after = after.ToString(), token });
        recorder.WriteScenarioSteps(
            $"1. {Wf46ComplianceMaker} posts a warning with an employee and no inquiry: the page says «لا يُقدَّم قرار تأديبي بلا تحقيق مغلق بمحضر على الموظف نفسه».\n" +
            "2. No action carries the check's token, and the counts of disciplinary actions and of their engine instances are unchanged (psql).");
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_WF_46_vps_the_sweeps_run_and_the_metrics_exist()
    {
        var recorder = StartWf46("vps-sweep", "Demo server: a cycle of each sweep in the log, and the metrics");
        var lines = new Dictionary<string, string>();
        var metrics = new Dictionary<string, string>();
        foreach (var (service, type) in new[] { ("idcard-web", "CardRequest"), ("compliance-web", "DisciplinaryAction") })
        {
            var container = ContainerOf(service);
            var (logCode, log) = Sh($"docker logs --tail 5000 {container} 2>&1 | grep -a 'Workflow approval sweep of {type}' | tail -1");
            Assert.True(logCode == 0 && log.Contains("tenant(s)", StringComparison.Ordinal), $"No cycle of the {type} sweep in the log of {service}: {log}");
            lines[service] = log.Trim();

            var (metricCode, metric) = Sh($"docker exec {container} sh -c {Q("curl -s http://localhost:8080/metrics | grep -E '^workflow_(outcome_ignored|approval_sweep_applied)_total' || true")}");
            Assert.True(metricCode == 0, metric);
            Assert.Contains($"entity_type=\"{type}\"", metric, StringComparison.Ordinal);
            Assert.Contains("workflow_outcome_ignored_total", metric, StringComparison.Ordinal);
            Assert.Contains("workflow_approval_sweep_applied_total", metric, StringComparison.Ordinal);
            metrics[service] = metric.Trim();
        }

        recorder.WriteScenarioDbChecks(new { lines, metrics });
        recorder.WriteScenarioSteps("docker logs of idcard-web and compliance-web each hold a sweep cycle; /metrics inside each container holds workflow_outcome_ignored_total and workflow_approval_sweep_applied_total for its type.");
        recorder.WriteResult("Pass");
    }
}
