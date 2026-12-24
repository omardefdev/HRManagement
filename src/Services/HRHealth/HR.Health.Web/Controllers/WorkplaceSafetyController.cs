using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using HR.Health.Domain.Entities;
using HR.Health.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;
using HR.Health.Web.Models;

namespace HR.Health.Web.Controllers;

/// <summary>
/// Workplace safety: accidents, safety inspections and first-aid training. PLAN-79 (P-4, D-79-1): administrative — an accident is its
/// day, its place, its kind and what was done; its pages read <see cref="WorkplaceAccidentView"/>, which carries no clinical field. The
/// medical description is the clinical page's (<see cref="WorkplaceAccidentMedicalController"/>). An edit keeps the accident's employee.
/// </summary>
public class WorkplaceSafetyController(HealthDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.WorkplaceAccidents.AsNoTracking()
            .OrderByDescending(x => x.AccidentDate)
            .Take(SearchFilterBase.MaxPageSize)
            .Select(WorkplaceAccidentView.Projection)
            .ToListAsync());

    public IActionResult Create() =>
        View(new WorkplaceAccidentCreateInput { AccidentDate = DateOnly.FromDateTime(DateTime.UtcNow) });

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(WorkplaceAccidentCreateInput input)
    {
        if (!ModelState.IsValid || input.EmployeeId is not Guid employeeId) return View(input);
        var accident = new WorkplaceAccident { EmployeeId = employeeId };
        input.ApplyTo(accident);
        db.WorkplaceAccidents.Add(accident);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل حادث العمل";
        return RedirectToAction(nameof(Details), new { id = accident.Id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var accident = await ViewOfAsync(id);
        if (accident is null) return NotFound();
        return View(accident);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var accident = await ViewOfAsync(id);
        if (accident is null) return NotFound();
        ViewBag.Accident = accident;
        return View(WorkplaceAccidentInput.From(accident));
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, WorkplaceAccidentInput input)
    {
        var accident = await db.WorkplaceAccidents.FirstOrDefaultAsync(x => x.Id == id);
        if (accident is null) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewBag.Accident = await ViewOfAsync(id);
            return View(input);
        }

        input.ApplyTo(accident);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الحادث";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<WorkplaceAccidentView?> ViewOfAsync(Guid id) =>
        db.WorkplaceAccidents.AsNoTracking().Where(x => x.Id == id).Select(WorkplaceAccidentView.Projection).FirstOrDefaultAsync();

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var accident = await db.WorkplaceAccidents.FindAsync(id);
        if (accident is null) return NotFound();
        db.WorkplaceAccidents.Remove(accident);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم حذف الحادث";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Inspections() =>
        View(await db.SafetyInspections.AsNoTracking().OrderByDescending(x => x.InspectionDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateInspection(SafetyInspection model)
    {
        if (ModelState.IsValid)
        {
            db.SafetyInspections.Add(model);
            await db.SaveChangesAsync();
            TempData["Success"] = "تم تسجيل التفتيش";
        }
        else
        {
            TempData["Error"] = "تعذّر حفظ التفتيش — تحقق من الحقول";
        }
        return RedirectToAction(nameof(Inspections));
    }

    public async Task<IActionResult> FirstAid() =>
        View(await db.FirstAidTrainingRecords.AsNoTracking().OrderByDescending(x => x.TrainingDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateFirstAid(FirstAidTrainingRecord model)
    {
        if (ModelState.IsValid)
        {
            db.FirstAidTrainingRecords.Add(model);
            await db.SaveChangesAsync();
            TempData["Success"] = "تم تسجيل تدريب الإسعافات";
        }
        else
        {
            TempData["Error"] = "تعذّر حفظ السجل — تحقق من الحقول";
        }
        return RedirectToAction(nameof(FirstAid));
    }
}
