using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Services;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-78 (P-9, D-78-2): the medical compensation requests a committee's approved decision opened, each with its explicit amount and legal
/// reference. Payroll's approver approves one — its one approved adjustment is written in the same save, and the first regular run that
/// covers the employee pays it — or rejects it with a note. The list (pending first) and the details are the module's users'.
/// </summary>
[OrgScopeCentralOnly("PLAN-78: a medical compensation request names an employee, its decision and its amount; Payroll's approver decides it centrally")]
public class MedicalCompensationRequestsController(PayrollDbContext db, MedicalCompensationService service) : Controller
{
    [Authorize(Policy = HrManagementPolicies.ModulePayroll)]
    public async Task<IActionResult> Index() =>
        View(await db.MedicalCompensationRequests.AsNoTracking()
            .OrderBy(r => r.Status != MedicalCompensationStatus.Pending)
            .ThenByDescending(r => r.NeedsDecision)
            .ThenByDescending(r => r.CreatedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());

    [Authorize(Policy = HrManagementPolicies.ModulePayroll)]
    public async Task<IActionResult> Details(Guid id)
    {
        var request = await db.MedicalCompensationRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (request is null) return NotFound();
        ViewBag.Adjustment = request.AdjustmentId is Guid adjustmentId
            ? await db.PayrollAdjustments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == adjustmentId)
            : null;
        ViewBag.CanDecide = request.Status == MedicalCompensationStatus.Pending
            && PayrollPolicyRules.CanApprove(User);
        return View(request);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public async Task<IActionResult> Approve(Guid id)
    {
        var error = await service.ApproveAsync(id, Actor(), ServerAssignedIdentity.ResolveActorName(User), HttpContext.RequestAborted);
        TempData[error is null ? "Success" : "Error"] = error ?? "اعتُمد التعويض الطبي وكُتبت تسويته المعتمدة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public async Task<IActionResult> Reject(Guid id, string? note)
    {
        var error = await service.RejectAsync(id, note, Actor(), ServerAssignedIdentity.ResolveActorName(User), HttpContext.RequestAborted);
        TempData[error is null ? "Success" : "Error"] = error ?? "رُفض التعويض الطبي بسببه";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Guid? Actor()
    {
        var raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
