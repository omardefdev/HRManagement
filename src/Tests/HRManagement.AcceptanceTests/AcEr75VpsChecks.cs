using System.Net;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-75 (P-10, P-13) on the demo server (<c>VPS_SSH_HOST=hrm-vps</c>) after the deploy, with the AC-OPS-36 helpers. <b>Read-only</b>: the
/// ER075 migrations of compliance_db are recorded and the two new tables force row security; the two new definitions are published with
/// their roles and distinct approvers; no decision of the new cycle has its effect published before its finality unless its expedited
/// execution was approved with a reason; the inquiries' page loads for compliance and for the investigator, who is refused the complaints.
/// No check records, decides or approves anything. Evidence under <c>artifacts/plan75/vps</c>, never committed.
/// </summary>
[Trait("Plan", "75")]
[Trait("Wave", "2A")]
public partial class AcOps36VpsBootTests
{
    private const string Er75Compliance = "e2e-compliance";
    private const string Er75Investigator = "e2e-er-investigator";
    private static readonly string Er75Out = Path.Combine(AcceptanceHarness.RepoRoot, "artifacts", "plan75", "vps");

    private static EvidenceRecorder StartEr75(string key, string scenario)
    {
        var recorder = new EvidenceRecorder("vps", $"er75-{key}-{Guid.NewGuid():N}", Er75Out) { ScenarioKey = key };
        recorder.WriteMetadata(scenario, "demo users on the server (password read into memory only)");
        AcceptanceGate.RequireEnabled(recorder);
        AcceptanceGate.RequireData(recorder, Remote, "خادم العرض غير محدد", "Set VPS_SSH_HOST=hrm-vps: this check is for the demo server.");
        return recorder;
    }

    [SkippableFact]
    public void AC_ER_75_vps_the_migrations_are_recorded_and_the_new_tables_force_row_security()
    {
        var recorder = StartEr75("migration", "Demo server: ER075_Inquiry, ER075_ChainByPenalty, ER075_DecisionCycle and ER075_Appeal are recorded in compliance_db; DisciplinaryInquiries and DisciplinaryAppeals have ENABLE and FORCE row security with the tenant policy");
        var migrations = Sql("compliance_db", "select count(*) from \"__EFMigrationsHistory\" where \"MigrationId\" like '%ER075_Inquiry' or \"MigrationId\" like '%ER075_ChainByPenalty' or \"MigrationId\" like '%ER075_DecisionCycle' or \"MigrationId\" like '%ER075_Appeal'").Single();
        var security = Sql("compliance_db", "select count(*) from pg_class c where c.relname in ('DisciplinaryInquiries', 'DisciplinaryAppeals') and c.relrowsecurity and c.relforcerowsecurity " +
                                             "and exists (select 1 from pg_policies p where p.tablename = c.relname and p.policyname = 'tenant_isolation')").Single();
        recorder.WriteScenarioDbChecks(new { migrations, security });
        Assert.Equal(["4", "2"], [migrations, security]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ER_75_vps_the_two_chains_are_published_with_their_roles_and_distinct_approvers()
    {
        var recorder = StartEr75("chains", "Demo server: DISCIPLINARY-APPROVAL-MAJOR (compliance, hr-management-approver, er-decision-authority) and DISCIPLINARY-APPROVAL-DISMISSAL (compliance, hr-admin, hr-management-approver, er-decision-authority) are published once each, for DisciplinaryAction, with distinct approvers");
        var chains = Sql("hr_core_db",
            "select d.\"Code\" || '|' || d.\"DomainEntityType\" || '|' || d.\"RequireDistinctApprovers\"::text || '|' || " +
            "(select string_agg(s->>'RoleRequired', ',' order by (s->>'Level')::int) from jsonb_array_elements(d.\"StepsJson\"::jsonb) s) " +
            "from \"WorkflowDefinitions\" d where d.\"IsPublished\" and d.\"Code\" in ('DISCIPLINARY-APPROVAL-MAJOR', 'DISCIPLINARY-APPROVAL-DISMISSAL') order by d.\"Code\"");
        recorder.WriteScenarioDbChecks(new { chains });
        Assert.Equal(
            [
                "DISCIPLINARY-APPROVAL-DISMISSAL|DisciplinaryAction|true|compliance,hr-admin,hr-management-approver,er-decision-authority",
                "DISCIPLINARY-APPROVAL-MAJOR|DisciplinaryAction|true|compliance,hr-management-approver,er-decision-authority"
            ],
            chains);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public void AC_ER_75_vps_no_decision_of_the_new_cycle_has_its_effect_before_finality_unless_expedited()
    {
        var recorder = StartEr75("finality", "Demo server, read: no decision awaiting notification, notified, appealed or annulled has its effect published unless its expedited execution was approved with a reason; every final decision of the new cycle has it published; the decisions approved before PLAN-75 (no state) are counted, untouched");
        var early = Sql("compliance_db",
            "select count(*) from \"DisciplinaryActions\" where \"DecisionState\" in (1, 2, 3, 5) and \"OutcomePublishedAt\" is not null " +
            "and not (\"ExpeditedExecution\" and coalesce(\"ExpeditedReason\", '') <> '')").Single();
        var finalWithout = Sql("compliance_db",
            "select count(*) from \"DisciplinaryActions\" where \"DecisionState\" = 4 and \"OutcomePublishedAt\" is null and not \"ApprovedBeforeEngine\"").Single();
        var beforeTheRule = Sql("compliance_db",
            "select count(*) from \"DisciplinaryActions\" where \"DecisionState\" = 0 and \"ApprovalStatus\" = 2").Single();
        recorder.WriteScenarioDbChecks(new { early, finalWithout, beforeTheRule });
        Assert.Equal(["0", "0"], [early, finalWithout]);
        recorder.WriteResult("Pass");
    }

    [SkippableFact]
    public async Task AC_ER_75_vps_the_inquiries_page_loads_for_compliance_and_for_the_investigator_only_on_his_pages()
    {
        var recorder = StartEr75("pages", $"Demo server: {Er75Compliance} and {Er75Investigator} open the disciplinary inquiries' page; the investigator is refused the complaints");
        var password = DemoPassword();
        var answers = new Dictionary<string, int>();
        foreach (var user in new[] { Er75Compliance, Er75Investigator })
        {
            var (client, _) = await SignInAsync(user, password, "/ui/compliance/DisciplinaryInquiries");
            using (client)
            {
                using var inquiries = await client.GetAsync($"https://{AppDomain}/ui/compliance/DisciplinaryInquiries");
                var html = WebUtility.HtmlDecode(await inquiries.Content.ReadAsStringAsync());
                answers[$"{user}:inquiries"] = (int)inquiries.StatusCode;
                Assert.Equal(HttpStatusCode.OK, inquiries.StatusCode);
                Assert.Contains("التحقيقات التأديبية", html, StringComparison.Ordinal);
                if (user != Er75Investigator)
                    continue;
                using var complaints = await client.GetAsync($"https://{AppDomain}/ui/compliance/Complaints");
                answers[$"{user}:complaints"] = (int)complaints.StatusCode;
                Assert.Equal(HttpStatusCode.Forbidden, complaints.StatusCode);
            }
        }

        recorder.WriteScenarioDbChecks(new { answers });
        recorder.WriteResult("Pass");
    }
}
