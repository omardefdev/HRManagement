using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>
/// PLAN-72 (§2, P-6, D-72-3): whether an employee may be moved, as HR.Core — the status's owner — knows it today: the status,
/// whether it stops a movement and why (separated in any way, suspended), and a running leave as a notice. HR.Movements asks it
/// at every approval, execution and activation; an employee of another agency answers 404 (row security, the agency in
/// <c>X-Tenant-ID</c>), which HR.Movements reads as «the status cannot be read».
/// </summary>
[ApiController]
[Route("api/internal/employees")]
[Authorize(Policy = ServicePolicies.HrCoreMovementEligibilityS2S)]
[OrgScopeNotApplicable("service-to-service: whether an employee may be moved, which HR.Movements asks at every decision on a movement")]
public class EmployeeMovementEligibilityInternalController(HRCoreDbContext db) : ControllerBase
{
    [HttpGet("{employeeId:guid}/movement-eligibility")]
    public async Task<ActionResult<EmployeeMovementStatusAnswer>> Get(Guid employeeId, CancellationToken ct)
    {
        var status = await db.Employees.AsNoTracking()
            .Where(e => e.Id == employeeId)
            .Select(e => (HRManagement.SharedKernel.Enums.EmploymentStatus?)e.CurrentStatus)
            .FirstOrDefaultAsync(ct);
        return status is { } current
            ? Ok(EmployeeMovementStatusRules.Answer(employeeId, current))
            : NotFound();
    }
}
