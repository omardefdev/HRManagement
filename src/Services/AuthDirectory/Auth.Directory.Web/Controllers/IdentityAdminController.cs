using Auth.Directory.Infrastructure.Services;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Auth.Directory.Web.Controllers;

/// <summary>
/// PLAN-62 (P-5): the leavers' reconciliation on demand, for the caller's agency, and the identity drift report — both under
/// <c>AuthDirectory.LeaverReconcile</c> (roles from <c>Authorization:Policies:AuthDirectory.LeaverReconcile:Roles</c>, by default
/// <c>hr-admin</c> and <c>auth-directory</c>). The gateway forwards <c>/api/auth-directory/…</c> unchanged.
/// </summary>
[ApiController]
[Route("api/auth-directory/admin")]
[Authorize(Policy = HrManagementPolicies.AuthDirectoryLeaverReconcile)]
[OrgScopeCentralOnly("identity lifecycle: the agency's logins and their Keycloak users")]
public class IdentityAdminController(
    IdentityLeaverReconciler reconciler, IdentityDriftQuery drift, IdentityProvisioningBatches batches, LoginDirectory logins) : ControllerBase
{
    /// <summary>The token the reconciliation's POST validates.</summary>
    [HttpGet("antiforgery")]
    public MessagingRepairAntiforgery Antiforgery([FromServices] IAntiforgery antiforgery) =>
        MessagingRepairAntiforgery.Issue(antiforgery, HttpContext);

    /// <summary>Runs the reconciliation now: a leaver's Keycloak user found enabled is disabled again; the rest is listed.</summary>
    [Authorize(Policy = HrManagementPolicies.AuthDirectoryLeaverReconcile)]
    [HttpPost("leaver-reconcile")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<LeaverReconcileSummary>> LeaverReconcile(CancellationToken ct) =>
        Ok(await reconciler.RunAsync(User.Identity?.Name, ct));

    /// <summary>
    /// PLAN-82 (P-9): «تزويد الحسابات» for the logins named, or for all a filter finds; what the page does. 409 with the reason when nothing
    /// was started.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.AuthDirectoryWrite)]
    [HttpPost("provision-batch")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<ProvisioningStart>> ProvisionBatch([FromBody] LoginChoice choice, CancellationToken ct)
    {
        var started = await batches.StartAsync(await logins.ChosenAsync(choice, ct), ServerAssignedIdentity.ResolveActorEmployeeId(User), ct);
        return started.Refusal is null ? Ok(started) : Conflict(started);
    }

    /// <summary>The identity drift, read-only.</summary>
    [HttpGet("identity-drift")]
    public async Task<ActionResult<IdentityDriftReport>> IdentityDrift(CancellationToken ct) => Ok(await drift.ReadAsync(ct));
}
