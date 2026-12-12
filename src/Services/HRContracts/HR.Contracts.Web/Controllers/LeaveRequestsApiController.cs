using HR.Contracts.Application.Services;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HR.Contracts.Web.Controllers;

/// <summary>
/// PLAN-71 (§1, P-10): the integrity report of approved leave requests as an API (<c>HrContractsWrite</c>, in the caller's scope, paged) —
/// the same report as the page.
/// </summary>
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[ApiController]
[Route("api/leave-requests")]
[Route("api/hr-contracts/leave-requests")]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.LeaveRequest), OutOfScope = OrgScopeAnswer.Forbid)]
public class LeaveRequestsApiController(ContractsDbContext db, LeaveIntegrityService integrity) : ControllerBase
{
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpGet("integrity-report")]
    public async Task<ActionResult<LeaveIntegrityPage>> IntegrityReport([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots, ct: ct);
        if (scope.IsDenied)
            return Forbid();
        return Ok(await integrity.ReportAsync(scope.MustFilter ? scope.AllowedOrgUnitIds.ToList() : null, page, pageSize, ct));
    }
}
