using HRManagement.SharedKernel.Policy;
using static HRManagement.AcceptanceTests.RecruitmentAcceptance;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-09 (D-V1-4): Shadow records the policy's decision without changing what the service does. Core.Recruitment runs in Shadow on the
/// prod-like stack (its production value, PLAN-49); the requisition's submission (the domain's call point,
/// RecruitmentRequisitionLifecycleService) asks the engine, the ledger keeps the decision in Shadow, and the request goes on to the
/// service's own approval. PLAN-65: the ledger row read from hr_core_db, never matched as a substring of an answer.
/// </summary>
[RequiredAcceptance]
[Trait("Plan", "65")]
[Trait("Wave", "1")]
public class Ac09ShadowPolicyTests
{
    private const string Ac = "AC-09";

    [SkippableFact]
    public async Task Shadow_enforce_keeps_allowed_true_and_writes_ledger()
    {
        AcceptanceEnv.RequireEnabled();
        var s = await StartAsync(Ac, "09", "AC-09 Shadow on Core.Recruitment: the submission is recorded in Shadow and goes on to the service's approval",
            "central-a", "br1-mgr");
        s.Steps("""
            Stack: prod-like (PolicyEngine:Core.Recruitment = Shadow, as in Production).
            1. central-a creates a requisition on a free pool position and submits it (RecruitmentRequisitions/Submit): the service asks the
               policy engine through its call point.
            2. hr_core_db.PolicyEnforcementLedgers: one row for the requisition, written after the submission: domain Core.Recruitment,
               action SubmitForApproval, mode Shadow, agency A, no caller client (in process), no workflow instance (Shadow starts nothing).
            3. The request is allowed: the requisition is PendingApproval with the service's own RECRUITMENT-REQUISITION-APPROVAL instance.
            4. Clean-up through the screens: br1-mgr rejects the workflow, central-a cancels the requisition (the pool position is free again).
            """);

        var clock = await PolicyScopeJourney.ClockAsync();
        var requisition = await CreateRequisitionAsync(s, "09");
        try
        {
            await s["central-a"].PostAsync("09-submit", $"ui/hr-core/RecruitmentRequisitions/Submit/{requisition}", ReqDetails(requisition), []);
            var state = (await RequisitionStateAsync(requisition)).Split('|');
            var workflow = state[1].Length > 0 ? await WorkflowCodeAsync(state[1]) : "";
            var rows = await PolicyScopeJourney.LedgerAsync($"""l."EntityId" = '{requisition}' AND l."OccurredAt" >= '{clock}'""");

            s.Checks(new
            {
                requisition,
                status = state[0],
                workflowInstance = state[1],
                workflow,
                ledger = rows.Select(r => new { r.Domain, r.Action, r.Mode, r.Caller, r.Tenant, r.Instance, allowed = r.Decision.Allowed, matched = r.Decision.MatchedRuleIds }).ToList()
            });

            var row = Assert.Single(rows);
            PolicyScopeJourney.AssertShadowRow(row, PolicyDomains.CoreRecruitment, "SubmitForApproval", caller: null);
            Assert.Equal("PendingApproval", state[0]);
            Assert.Equal("RECRUITMENT-REQUISITION-APPROVAL", workflow);
            s.Recorder.WriteResult("Pass");
        }
        finally
        {
            await CancelAsync(s, requisition);
        }
    }

    /// <summary>The requisition goes, through the screens: a pending one is rejected by its step holder, then cancelled by its author.</summary>
    internal static async Task CancelAsync(RecruitmentSession s, string requisition)
    {
        var status = (await RequisitionStateAsync(requisition)).Split('|')[0];
        if (status == "PendingApproval")
            await s["br1-mgr"].PostAsync("cleanup-reject", $"ui/hr-core/RecruitmentRequisitions/RejectWorkflow/{requisition}", ReqDetails(requisition),
                [new("RequisitionId", requisition), new("Comments", "تنظيف بعد سيناريو القبول")]);
        if (status is "PendingApproval" or "Draft" or "Rejected")
            await s["central-a"].PostAsync("cleanup-cancel", $"ui/hr-core/RecruitmentRequisitions/Cancel/{requisition}", ReqDetails(requisition),
                [new("reason", "تنظيف بعد سيناريو القبول")]);
    }
}
