using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payroll.Application.Features.Movements;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Data;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-73 (P-6, D-MOV-8): the page of the pending retroactive differences — by employee, movement and stretch, with their total. Read only;
/// the branch scope is the employee's. They wait for PAY-H: nothing here pays.
/// </summary>
[Authorize(Policy = HrManagementPolicies.ModulePayroll)]
[OrgScoped(typeof(MovementPayEffect))]
public sealed class MovementRetroPendingController(PayrollDbContext db) : Controller
{
    public async Task<IActionResult> Index(Guid? employeeId, int page = 1, CancellationToken ct = default)
    {
        var scoped = await db.MovementPayEffects.InOrgScopeAsync(HttpContext, db);
        ViewData["EmployeeId"] = employeeId;
        return View(await MovementRetroPendingReport.ReadAsync(scoped, employeeId, page, MovementRetroPendingReport.DefaultPageSize, ct));
    }
}
