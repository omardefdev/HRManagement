using HR.Core.Infrastructure.Services.Separation;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Core.Web.Controllers;

/// <summary>
/// PLAN-63 (P-4, G-SEP-05): the repair of the positions left <c>Occupied</c> by an employee in a terminal status — separations executed
/// before HR.Core's party vacated anything. <c>dryRun</c> (the default) lists them; <c>dryRun=false</c> vacates each with a <c>Vacated</c>
/// version «PLAN-63: إصلاح فصل سابق». Run by <c>scripts/sep063-vacate-orphan-positions.ps1</c>.
/// </summary>
[ApiController]
[Route("api/establishment/admin")]
[Authorize(Policy = HrManagementPolicies.HrCoreDelete)]
[OrgScopeCentralOnly("an establishment repair across the agency's positions (PLAN-63): a central administrator's, never a branch's")]
public class EstablishmentSeparationRepairController(SeparationHrCoreEffectsService effects) : ControllerBase
{
    /// <summary>The token the repair's POST validates.</summary>
    [HttpGet("antiforgery")]
    public MessagingRepairAntiforgery Antiforgery([FromServices] IAntiforgery antiforgery) =>
        MessagingRepairAntiforgery.Issue(antiforgery, HttpContext);

    [HttpPost("vacate-separated")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VacateSeparated([FromQuery] bool dryRun = true, CancellationToken ct = default)
    {
        var found = await effects.VacateSeparatedAsync(apply: !dryRun, ct);
        return Ok(new
        {
            dryRun,
            count = found.Count,
            vacated = dryRun ? 0 : found.Count,
            positions = found.Select(p => new { p.PositionId, p.PositionCode, p.EmployeeId, p.EmployeeStatus })
        });
    }
}
