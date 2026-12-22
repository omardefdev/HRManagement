using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;

namespace HR.Core.Web.Controllers;

/// <summary>FUN-002 / GOV: internal lifecycle flags for peer services (S2S).</summary>
[ApiController]
[Route("api/internal/employees")]
[Authorize(Policy = ServicePolicies.HrCoreLifecycleS2S)]
[OrgScopeNotApplicable("service-to-service: the employee lifecycle flags other services read")]
public class EmployeeLifecycleInternalController(
    HRCoreDbContext db,
    HR.Core.Infrastructure.Services.Discipline.DisciplinarySanctionService sanctions) : ControllerBase
{
    [HttpGet("{employeeId:guid}/lifecycle-flags")]
    public async Task<ActionResult<object>> GetFlags(Guid employeeId, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking()
            .Where(e => e.Id == employeeId)
            .Select(e => new { e.Id, e.LegalHold, e.LegalHoldReason, e.CurrentStatus })
            .FirstOrDefaultAsync(ct);
        if (employee is null) return NotFound();
        return Ok(new
        {
            employeeId = employee.Id,
            legalHold = employee.LegalHold,
            legalHoldReason = employee.LegalHoldReason,
            status = employee.CurrentStatus.ToString()
        });
    }

    /// <summary>
    /// PLAN-76 (P-8): the disciplinary sanctions in force on <paramref name="on"/> (Damascus's today when absent) — not ended by an appeal, not
    /// erased — for HR.Movements' promotion check. No free text of the decision.
    /// </summary>
    [HttpGet("{employeeId:guid}/active-sanctions")]
    public async Task<ActionResult<object>> GetActiveSanctions(Guid employeeId, [FromQuery] DateOnly? on, CancellationToken ct)
    {
        if (!await db.Employees.AsNoTracking().AnyAsync(e => e.Id == employeeId, ct)) return NotFound();
        var day = on ?? sanctions.Today();
        return Ok(new { employeeId, on = day, sanctions = await sanctions.InForceAsync(employeeId, day, ct) });
    }
}
