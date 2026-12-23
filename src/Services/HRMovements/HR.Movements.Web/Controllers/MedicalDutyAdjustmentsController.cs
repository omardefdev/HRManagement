using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Movements.Web.Controllers;

/// <summary>
/// PLAN-78 (P-8, D-TBH-1): the assignment requests a medical committee's approved decision opened — limited duties or desk work. The
/// movements office accepts the assignment, or refuses it with a reason, under HR.Movements' own approval policy (as
/// <c>DistributionPlansController</c> approves): outside the conflict gate, the checklists, the sagas and the management approver's paths of
/// the five movement types — the committee and the director have already decided. An acceptance records the decision and writes nothing in
/// HR.Core. The page shows no clinical text: none reaches HR.Movements.
/// </summary>
[OrgScopeCentralOnly("PLAN-78: an assignment request names an employee and his decision only; the movements office decides it centrally")]
public class MedicalDutyAdjustmentsController(MovementsDbContext db, TimeProvider clock) : Controller
{
    [Authorize(Policy = HrManagementPolicies.ModuleHrMovements)]
    public async Task<IActionResult> Index() =>
        View(await db.MedicalDutyAdjustmentRequests.AsNoTracking()
            .OrderBy(r => r.Status != MedicalDutyAdjustmentStatus.Pending)
            .ThenByDescending(r => r.NeedsDecision)
            .ThenByDescending(r => r.CreatedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());

    [Authorize(Policy = HrManagementPolicies.ModuleHrMovements)]
    public async Task<IActionResult> Details(Guid id)
    {
        var request = await db.MedicalDutyAdjustmentRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (request is null) return NotFound();
        ViewBag.CanDecide = request.Status == MedicalDutyAdjustmentStatus.Pending
            && (User.IsInRole(HrManagementRoles.HrMovements) || User.IsInRole(HrManagementRoles.Admin));
        return View(request);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsApprove)]
    public Task<IActionResult> Approve(Guid id, string? note) => DecideAsync(id, approve: true, note);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsApprove)]
    public Task<IActionResult> Reject(Guid id, string? note) => DecideAsync(id, approve: false, note);

    private async Task<IActionResult> DecideAsync(Guid id, bool approve, string? note)
    {
        var request = await db.MedicalDutyAdjustmentRequests.FirstOrDefaultAsync(r => r.Id == id);
        if (request is null) return NotFound();
        var raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        var error = MedicalDutyAdjustmentRules.Decide(
            request, approve, note, Guid.TryParse(raw, out var by) ? by : null, ServerAssignedIdentity.ResolveActorName(User),
            clock.GetUtcNow().UtcDateTime);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // A revision (or another decision) changed the request at the same time: it won, this one is refused.
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = approve ? "قُبل التكليف الطبي" : "رُفض التكليف الطبي بسببه";
        return RedirectToAction(nameof(Details), new { id });
    }
}
