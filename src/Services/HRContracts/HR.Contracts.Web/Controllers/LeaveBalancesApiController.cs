using System.Security.Claims;
using HR.Contracts.Application.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Web.Controllers;

/// <summary>
/// PLAN-71 (§4, P-7): the opening file as an API — the dry run (<c>HrContractsWrite</c>) and the apply by a second person
/// (<c>HrContractsApprove</c>, not the uploader), each validating an antiforgery token (<c>GET …/antiforgery</c>). The same service as the
/// pages (<see cref="LeaveOpeningBalanceImport"/>); PLAN-82's agency import calls it. Each row's employee is checked against the caller's
/// org scope by the service.
/// </summary>
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[ApiController]
[Route("api/leave-balances")]
[Route("api/hr-contracts/leave-balances")]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.LeaveBalance), OutOfScope = OrgScopeAnswer.Forbid)]
public class LeaveBalancesApiController(
    ContractsDbContext db,
    LeaveOpeningBalanceImport opening,
    IOptions<LeaveOpeningImportOptions> options) : ControllerBase
{
    /// <summary>The token the two POSTs validate.</summary>
    [HttpGet("antiforgery")]
    public HRManagement.ServiceDefaults.Messaging.MessagingRepairAntiforgery Antiforgery(
        [FromServices] Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
        HRManagement.ServiceDefaults.Messaging.MessagingRepairAntiforgery.Issue(antiforgery, HttpContext);

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost("opening/dry-run")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<LeaveOpeningResult>> DryRun(IFormFile? file, CancellationToken ct)
    {
        if (UserId() is not Guid uploader)
            return Forbid();
        var (bytes, error) = await ReadAsync(file, ct);
        if (bytes is null)
            return BadRequest(new { message = error });
        var result = await opening.DryRunAsync(file!.FileName, bytes, uploader, await InScopeAsync(ct), ct);
        return result.Refusal is null ? Ok(result) : StatusCode(StatusCodes.Status503ServiceUnavailable, result);
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost("opening/apply")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<LeaveOpeningResult>> Apply([FromForm] Guid importId, IFormFile? file, CancellationToken ct)
    {
        if (UserId() is not Guid applier)
            return Forbid();
        var (bytes, error) = await ReadAsync(file, ct);
        if (bytes is null)
            return BadRequest(new { message = error });
        var result = await opening.ApplyAsync(importId, bytes, applier, await InScopeAsync(ct), ct);
        return result.Clean ? Ok(result) : BadRequest(result);
    }

    private Guid? UserId()
    {
        var v = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    private async Task<(byte[]? Bytes, string? Error)> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return (null, LeaveOpeningBalanceImport.NoFile);
        if (file.Length > options.Value.MaxBytes)
            return (null, LeaveOpeningBalanceImport.TooLarge);
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        return (buffer.ToArray(), null);
    }

    private async Task<Func<Guid, bool>> InScopeAsync(CancellationToken ct)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots, ct: ct);
        if (scope.IsDenied)
            return _ => false;
        if (!scope.MustFilter)
            return _ => true;
        var allowed = (await db.EmployeeOrgUnitSnapshots.AsNoTracking()
                .Where(e => e.PrimaryOrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(e.PrimaryOrgUnitId.Value))
                .Select(e => e.EmployeeId).ToListAsync(ct))
            .ToHashSet();
        return allowed.Contains;
    }
}
