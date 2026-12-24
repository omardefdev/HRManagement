using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using HR.Health.Domain.Entities;
using HR.Health.Domain.Services;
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
[OrgScoped(typeof(WorkplaceAccident))]
public class WorkplaceSafetyController(HealthDbContext db, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index()
    {
        var query = await db.WorkplaceAccidents.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return View(await query
            .OrderByDescending(x => x.AccidentDate)
            .Take(SearchFilterBase.MaxPageSize)
            .Select(WorkplaceAccidentView.Projection)
            .ToListAsync());
    }

    public IActionResult Create() =>
        View(new WorkplaceAccidentCreateInput { AccidentDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) });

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
        if (accident.IsCancelled)
        {
            TempData["Error"] = HealthRecordCancellation.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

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
        if (accident.IsCancelled)
        {
            TempData["Error"] = HealthRecordCancellation.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Accident = await ViewOfAsync(id);
            return View(input);
        }

        input.ApplyTo(accident);
        if (!await TrySaveAsync()) return RedirectToAction(nameof(Details), new { id });
        TempData["Success"] = "تم تحديث الحادث";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<WorkplaceAccidentView?> ViewOfAsync(Guid id) =>
        db.WorkplaceAccidents.AsNoTracking().Where(x => x.Id == id).Select(WorkplaceAccidentView.Projection).FirstOrDefaultAsync();

    /// <summary>PLAN-79 (P-6): the accident is cancelled with its reason, never deleted; it stays in the list, marked «ملغى».</summary>
    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var accident = await db.WorkplaceAccidents.FirstOrDefaultAsync(x => x.Id == id);
        if (accident is null) return NotFound();
        if (HealthRecordCancellation.Cancel(accident, reason, clock.GetUtcNow().UtcDateTime) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!await TrySaveAsync()) return RedirectToAction(nameof(Details), new { id });
        TempData["Success"] = "أُلغي سجل الحادث بسببه، ولا يُحذف";
        return RedirectToAction(nameof(Index));
    }

    [OrgScopeNotApplicable("PLAN-79 (P-5): a safety inspection describes a place of the agency, not an employee's record")]
    public async Task<IActionResult> Inspections() =>
        View(await db.SafetyInspections.AsNoTracking().OrderByDescending(x => x.InspectionDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeCentralOnly("PLAN-79 (P-5): the agency's safety inspections are written centrally")]
    public async Task<IActionResult> CreateInspection(SafetyInspectionInput input)
    {
        if (ModelState.IsValid)
        {
            db.SafetyInspections.Add(input.ToEntity());
            await db.SaveChangesAsync();
            TempData["Success"] = "تم تسجيل التفتيش";
        }
        else
        {
            TempData["Error"] = "تعذّر حفظ التفتيش — تحقق من الحقول";
        }
        return RedirectToAction(nameof(Inspections));
    }

    public async Task<IActionResult> FirstAid()
    {
        var query = await db.FirstAidTrainingRecords.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return View(await query.OrderByDescending(x => x.TrainingDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateFirstAid(FirstAidTrainingInput input)
    {
        if (ModelState.IsValid)
        {
            db.FirstAidTrainingRecords.Add(input.ToEntity());
            await db.SaveChangesAsync();
            TempData["Success"] = "تم تسجيل تدريب الإسعافات";
        }
        else
        {
            TempData["Error"] = "تعذّر حفظ السجل — تحقق من الحقول";
        }
        return RedirectToAction(nameof(FirstAid));
    }

    private async Task<bool> TrySaveAsync()
    {
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return false;
        }
    }
}
