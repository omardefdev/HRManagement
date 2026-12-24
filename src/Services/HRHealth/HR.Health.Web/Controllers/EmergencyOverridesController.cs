using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// PLAN-78 (P-5, D-TBH-3): the emergency overrides that await their review — the overdue first, marked «تجاوزت مهلة المراجعة» — each with
/// the review's form. A clinician reviews another's override once (upheld, or objected to with a note); an objection is recorded and shown
/// on the recommendation, and withdraws nothing by itself.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
[OrgScopeCentralOnly("PLAN-78: the review of emergency overrides is the agency's occupational-health office's, central")]
public class EmergencyOverridesController(HealthDbContext db, TimeProvider clock) : Controller
{
    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public async Task<IActionResult> Index()
    {
        var now = UtcNow;
        var pending = await db.EmergencyOverrides.AsNoTracking()
            .Where(o => o.ReviewedAt == null)
            .OrderBy(o => o.ReviewDueAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        // The overdue first (the earliest deadline first within each group).
        ViewBag.UtcNow = now;
        ViewBag.CurrentUser = HealthActor.Id(User);
        ViewBag.IsClinician = HealthActor.IsClinician(User);
        return View(pending.OrderByDescending(o => EmergencyOverrideRules.IsOverdue(o, now)).ThenBy(o => o.ReviewDueAt).ToList());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Review(Guid id, EmergencyOverrideReviewInput input)
    {
        var entry = await db.EmergencyOverrides.FirstOrDefaultAsync(o => o.Id == id);
        if (entry is null) return NotFound();
        if (!ModelState.IsValid)
        {
            TempData["Error"] = EmergencyOverrideRules.MissingObjectionNoteMessage;
            return RedirectToAction(nameof(Index));
        }

        var error = EmergencyOverrideRules.Review(
            entry, HealthActor.IsClinician(User), HealthActor.Id(User), HealthActor.Name(User), input.Outcome, input.Note, UtcNow);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = EmergencyOverrideRules.AlreadyReviewedMessage;
            return RedirectToAction(nameof(Index));
        }

        SensitiveDataAudit.Log(HttpContext, "HR.Health", "EmergencyOverrideReviewed", $"OverrideId={id}");
        TempData["Success"] = "سُجّلت مراجعة التجاوز الطارئ";
        return RedirectToAction(nameof(Index));
    }
}
