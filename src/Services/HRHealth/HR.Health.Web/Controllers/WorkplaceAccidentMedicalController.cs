using HR.Health.Domain.Entities;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Web.Models;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// PLAN-79 (P-4, D-79-1): an accident's medical description — clinical. Shown and written only by who passes the clinical policy, on this
/// page of its own; the accident's administrative pages never carry it. Its page shows the accident's administrative facts beside it.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
[OrgScoped(typeof(WorkplaceAccident))]
public class WorkplaceAccidentMedicalController(HealthDbContext db) : Controller
{
    public async Task<IActionResult> Edit(Guid id)
    {
        var view = await ViewOfAsync(id);
        if (view is null) return NotFound();
        var medical = await db.WorkplaceAccidents.AsNoTracking().Where(x => x.Id == id).Select(x => x.MedicalDescription).FirstOrDefaultAsync();
        SensitiveDataAudit.Log(HttpContext, "HR.Health", "AccidentMedicalDescriptionView", $"AccidentId={id}");
        ViewBag.Accident = view;
        return View(new WorkplaceAccidentMedicalInput { MedicalDescription = medical });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    public async Task<IActionResult> Edit(Guid id, WorkplaceAccidentMedicalInput input)
    {
        var accident = await db.WorkplaceAccidents.FirstOrDefaultAsync(x => x.Id == id);
        if (accident is null) return NotFound();
        if (accident.IsCancelled)
        {
            TempData["Error"] = HealthRecordCancellation.CancelledRecordMessage;
            return RedirectToAction(nameof(Edit), new { id });
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Accident = await ViewOfAsync(id);
            return View(input);
        }

        accident.MedicalDescription = string.IsNullOrWhiteSpace(input.MedicalDescription) ? null : input.MedicalDescription.Trim();
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return RedirectToAction(nameof(Edit), new { id });
        }

        SensitiveDataAudit.Log(HttpContext, "HR.Health", "AccidentMedicalDescriptionUpdated", $"AccidentId={id}");
        TempData["Success"] = "حُفظ الوصف الطبي للحادث";
        return RedirectToAction(nameof(Edit), new { id });
    }

    private Task<WorkplaceAccidentView?> ViewOfAsync(Guid id) =>
        db.WorkplaceAccidents.AsNoTracking().Where(x => x.Id == id).Select(WorkplaceAccidentView.Projection).FirstOrDefaultAsync();
}
