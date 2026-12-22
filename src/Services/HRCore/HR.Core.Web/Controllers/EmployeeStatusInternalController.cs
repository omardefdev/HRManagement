using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>
/// PLAN-77 (P-6): an employee's status as HR.Core — its owner — knows it today, for IDCard alone, which asks it before it issues or
/// replaces a card. Nothing else of the employee leaves. An id that is nobody's, or an employee of another agency (row security, the
/// agency in <c>X-Tenant-ID</c>), answers 404, which IDCard reads as «the status cannot be read».
/// </summary>
[ApiController]
[Route("api/internal/employees")]
[Authorize(Policy = ServicePolicies.HrCoreEmployeeStatusS2S)]
[OrgScopeNotApplicable("service-to-service: an employee's status, which IDCard asks before it issues or replaces a card")]
public class EmployeeStatusInternalController(HRCoreDbContext db) : ControllerBase
{
    [HttpGet("{employeeId:guid}/status")]
    public async Task<ActionResult<EmployeeStatusAnswer>> Get(Guid employeeId, CancellationToken ct)
    {
        var status = await db.Employees.AsNoTracking()
            .Where(e => e.Id == employeeId)
            .Select(e => (HRManagement.SharedKernel.Enums.EmploymentStatus?)e.CurrentStatus)
            .FirstOrDefaultAsync(ct);
        return status is { } known ? Ok(new EmployeeStatusAnswer(employeeId, known.ToString())) : NotFound();
    }
}
