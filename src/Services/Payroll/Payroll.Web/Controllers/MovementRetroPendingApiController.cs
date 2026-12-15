using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payroll.Application.Features.Movements;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Data;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-73 (P-6, D-MOV-8): the pending retroactive differences movements left — <c>GET api/payroll/movement-retro-pending</c>, paged, for
/// PAY-H. Read only, under the module's read policy; the branch scope is the employee's (the unit of his active pay profile), as the pay
/// profiles' is. Nothing here pays a difference.
/// </summary>
[ApiController]
[Route("api/payroll/movement-retro-pending")]
[Authorize(Policy = HrManagementPolicies.ModulePayroll)]
[OrgScoped(typeof(MovementPayEffect))]
public sealed class MovementRetroPendingApiController(PayrollDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] Guid? employeeId, [FromQuery] int page = 1, [FromQuery] int pageSize = MovementRetroPendingReport.DefaultPageSize, CancellationToken ct = default)
    {
        var scoped = await db.MovementPayEffects.InOrgScopeAsync(HttpContext, db);
        return Ok(await MovementRetroPendingReport.ReadAsync(scoped, employeeId, page, pageSize, ct));
    }
}
