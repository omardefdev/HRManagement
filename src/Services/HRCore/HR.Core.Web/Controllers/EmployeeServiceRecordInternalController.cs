using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>
/// PLAN-64 (§1, P-4): an employee's service record for the services that settle an end of service — HR.Contracts at the separation's
/// execution (its snapshot), Payroll at a settlement's recalculation. Its own controller and policy (<see cref="ServicePolicies.HrCoreServiceRecordS2S"/>:
/// scope <c>hr-core.lookup</c>, clients hr-contracts and payroll only); no user passes. Read-only.
/// </summary>
[ApiController]
[Route("api/internal/employees")]
[Authorize(Policy = ServicePolicies.HrCoreServiceRecordS2S)]
[OrgScopeNotApplicable("service-to-service: the service record the end-of-service settlement reads")]
public class EmployeeServiceRecordInternalController(HRCoreDbContext db) : ControllerBase
{
    /// <summary>The record as of <paramref name="asOf"/> (the separation's effective date): an end of service dated on or after it is not
    /// counted (<see cref="ServiceRecordRules.Build"/>).</summary>
    [HttpGet("{employeeId:guid}/service-record")]
    public async Task<ActionResult<ServiceRecordDto>> Get(Guid employeeId, [FromQuery] DateOnly? asOf, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking()
            .Where(e => e.Id == employeeId)
            .Select(e => new { e.Id, e.HireDate })
            .FirstOrDefaultAsync(ct);
        if (employee is null)
            return NotFound();

        var rows = await db.EmploymentRecords.AsNoTracking()
            .Where(r => r.EmployeeId == employeeId)
            .Select(r => new { r.StartDate, r.EndDate, r.PositionTitle, r.Notes, r.CreatedAt })
            .ToListAsync(ct);
        var entries = rows.Select(r => new ServiceRecordEntry(
            DateOnly.FromDateTime(r.StartDate),
            r.EndDate is DateTime end ? DateOnly.FromDateTime(end) : null,
            ServiceRecordRules.IsEndOfServiceEntry(r.PositionTitle, r.Notes),
            r.CreatedAt));
        var hire = employee.HireDate is DateTime h ? DateOnly.FromDateTime(h) : (DateOnly?)null;
        return Ok(ServiceRecordRules.Build(employee.Id, hire, entries, asOf));
    }
}
