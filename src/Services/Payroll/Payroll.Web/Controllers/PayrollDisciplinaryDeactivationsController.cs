using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using MediatR;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payroll.Application.Features.DisciplinaryDeactivations;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-61 (§3, P-8, G-ER-02): the pay profiles a dismissal closed before PLAN-61, and their restore. The report and the restore are the
/// payroll approver's (<c>Payroll.Approve</c>): <c>PayrollAdminController</c> stays administrators-only, as PLAN-55 made it. The restore
/// is one profile at a time, with a reason, never automatic; refused once the separation reached Payroll (an end-of-service settlement,
/// or the separation's marker when it met no active profile), and 409 while a calculation of the agency is pending or running. The
/// write validates an antiforgery token (a gateway
/// session as well as a bearer token reaches it). <c>scripts/sep061-disciplinary-profiles.ps1</c> calls it.
/// </summary>
[ApiController]
[Route("api/payroll/disciplinary-deactivations")]
[Authorize(Policy = HrManagementPolicies.ModulePayroll)]
[OrgScopeCentralOnly("lists and restores the agency's pay profiles a dismissal closed before PLAN-61, whatever their branch")]
public sealed class PayrollDisciplinaryDeactivationsController(IMediator mediator) : ControllerBase
{
    /// <summary>The antiforgery token the restore must send; the matching cookie is set on this response.</summary>
    [HttpGet("antiforgery")]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public MessagingRepairAntiforgery Antiforgery([FromServices] IAntiforgery antiforgery) =>
        MessagingRepairAntiforgery.Issue(antiforgery, HttpContext);

    /// <summary>Each employee with a dismissal marker, no active pay profile and no separation in Payroll: the profile it closed.</summary>
    [HttpGet]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public async Task<ActionResult<IReadOnlyList<DisciplinaryDeactivationItem>>> List(CancellationToken ct) =>
        Ok(await mediator.Send(new ListDisciplinaryDeactivationsQuery(), ct));

    /// <summary>Makes one listed profile active again, with its history snapshot and its audit entry. Idempotent.</summary>
    [HttpPost("{profileId:guid}/restore")]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public async Task<IActionResult> Restore(
        [NotOrgScopeKey("a pay profile of the agency, judged by the central-only stance")] Guid profileId,
        [FromBody] RestoreDisciplinaryDeactivationApiRequest? request,
        CancellationToken ct)
    {
        var result = await mediator.Send(new RestoreDisciplinaryDeactivationCommand(
            profileId, request?.Reason, PayProfileChangeHttp.RequireUserId(User), PayProfileChangeHttp.UserName(User)), ct);
        switch (result.Outcome)
        {
            case DisciplinaryRestoreOutcome.NotFound:
                return NotFound();
            case DisciplinaryRestoreOutcome.Refused:
                return BadRequest(new { error = result.Error });
            case DisciplinaryRestoreOutcome.CalculationInProgress:
                return Conflict(new { error = result.Error });
            case DisciplinaryRestoreOutcome.AlreadyActive:
                return Ok(new { profileId, outcome = "AlreadyActive" });
            default:
                SecurityAudit.Log(
                    HttpContext,
                    SecurityAudit.EventTypes.PayrollOverride,
                    resource: $"PayProfile:{profileId:D}",
                    detailJson: FormattableString.Invariant(
                        $"{{\"action\":\"{RestoreDisciplinaryDeactivationHandler.AuditAction}\",\"auditEntryId\":\"{result.AuditEntryId:D}\"}}"));
                return Ok(new { profileId, outcome = "Restored", auditEntryId = result.AuditEntryId });
        }
    }
}

/// <summary>The restore's reason (20 characters or more).</summary>
public sealed record RestoreDisciplinaryDeactivationApiRequest(string? Reason);
