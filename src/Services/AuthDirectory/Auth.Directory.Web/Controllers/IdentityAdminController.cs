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
public class IdentityAdminController(IdentityLeaverReconciler reconciler, IdentityDriftQuery drift) : ControllerBase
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

    /// <summary>The identity drift, read-only.</summary>
    [HttpGet("identity-drift")]
    public async Task<ActionResult<IdentityDriftReport>> IdentityDrift(CancellationToken ct) => Ok(await drift.ReadAsync(ct));
}
