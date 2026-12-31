using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>
/// PLAN-64 (§1, P-4): an employee's service record for the services that settle an end of service — HR.Contracts at the separation's
/// execution (its snapshot), Payroll at a settlement's recalculation. PLAN-71 (P-5): and the agency's employees in service with their hire
/// dates, for HR.Contracts' leave year. Its own controller and policy (<see cref="ServicePolicies.HrCoreServiceRecordS2S"/>:
/// scope <c>hr-core.lookup</c>, clients hr-contracts and payroll only); no user passes. Read-only.
/// </summary>
[ApiController]
[Route("api/internal/employees")]
[Authorize(Policy = ServicePolicies.HrCoreServiceRecordS2S)]
[OrgScopeNotApplicable("service-to-service: the service record the end-of-service settlement reads, and the agency's in-service list the leave year reads")]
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

    /// <summary>Largest page of <see cref="InService"/>.</summary>
    public const int InServiceMaxTake = 1000;

    /// <summary>
    /// PLAN-71 (P-5): the employees in service of the caller's agency (the <c>X-Tenant-ID</c> the service client sends; row security keeps
    /// every other agency out) — Active, on leave, seconded or suspended (<see cref="EmploymentStatusInService"/>) — with the hire date
    /// HR.Core holds and the national number's hash (never the number), a page at a time in the order of their ids, and the total.
    /// HR.Contracts opens each leave year for them, and matches an opening file's rows to them; Payroll matches a file of salaries to them,
    /// with the grade of the open employment record and its first day (PLAN-82, P-7). Read-only.
    /// </summary>
    [HttpGet("in-service")]
    public async Task<ActionResult<InServiceEmployeesPage>> InService([FromQuery] int skip = 0, [FromQuery] int take = 500, CancellationToken ct = default)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, InServiceMaxTake);
        var statuses = EmploymentStatusInService.Statuses.ToList();
        var query = db.Employees.AsNoTracking().Where(e => statuses.Contains(e.CurrentStatus));
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(e => e.Id).Skip(skip).Take(take)
            .Select(e => new
            {
                e.Id,
                e.HireDate,
                e.CurrentStatus,
                e.NationalIdHash,
                Record = db.EmploymentRecords.Where(r => r.EmployeeId == e.Id && r.EndDate == null)
                    .OrderByDescending(r => r.StartDate).ThenByDescending(r => r.CreatedAt)
                    .Select(r => new { r.PayGradeCode, r.GradeEffectiveFrom }).FirstOrDefault()
            })
            .ToListAsync(ct);
        var items = rows.Select(r => new InServiceEmployee(
            r.Id, r.HireDate is DateTime hire ? DateOnly.FromDateTime(hire) : null, r.CurrentStatus.ToString(), r.NationalIdHash,
            r.Record?.PayGradeCode, r.Record?.GradeEffectiveFrom)).ToList();
        return Ok(new InServiceEmployeesPage(items, total, skip, take));
    }
}
