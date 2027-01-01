using System.ComponentModel.DataAnnotations;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using Microsoft.AspNetCore.Authorization;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Web.ViewModels;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

[OrgScoped(typeof(SuccessionPlan))]
public class SuccessionPlansController(HRCoreDbContext db) : Controller
{
    /// <summary>PLAN-52: a branch user's list holds his scope's key positions only.</summary>
    private async Task<HrOptionList> KeyPositionsAsync(Guid? selected = null) =>
        await HrOptionList.ReadAsync(
            (await db.KeyPositions.AsNoTracking().InOrgScopeAsync(HttpContext, db)).OrderBy(k => k.Title).ThenBy(k => k.Id), k => k.Id, k => k.Title, selected);

    public async Task<IActionResult> Index(Guid? keyPositionId, int? year)
    {
        var query = await db.SuccessionPlans.AsNoTracking()
            .Include(p => p.KeyPosition)
            .Include(p => p.Candidates)
            .AsQueryable()
            .InOrgScopeAsync(HttpContext, db);
        if (keyPositionId is Guid kpid)
            query = query.Where(p => p.KeyPositionId == kpid);
        if (year is int y)
            query = query.Where(p => p.Year == y);

        var items = await query.OrderByDescending(p => p.Year).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.KeyPositions = await KeyPositionsAsync(keyPositionId);
        return View(new SuccessionPlansIndexViewModel { Items = items, KeyPositionId = keyPositionId, Year = year });
    }

    public async Task<IActionResult> Create()
    {
        ViewBag.KeyPositions = await KeyPositionsAsync();
        return View(new SuccessionPlanCreateViewModel());
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(SuccessionPlanCreateViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.KeyPositions = await KeyPositionsAsync(vm.KeyPositionId);
            return View(vm);
        }
        var model = new SuccessionPlan
        {
            KeyPositionId = vm.KeyPositionId,
            Year = vm.Year,
            Notes = vm.Notes
        };
        db.SuccessionPlans.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء خطة التعاقب";
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var plan = await db.SuccessionPlans
            .Include(p => p.KeyPosition)
            .Include(p => p.Candidates).ThenInclude(c => c.Employee)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id);
        if (plan == null) return NotFound();
        return View(plan);
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddCandidate(
        Guid successionPlanId, [Display(Name = "الموظف"), HrLookup(HrLookupKind.Employee)] Guid employeeId,
        [Display(Name = "آخر درجة تقييم"), Range(0, 100)] decimal? latestEvaluationScore, [Display(Name = "سنوات الخدمة")] int yearsInService,
        bool meetsQualification)
    {
        var plan = await db.SuccessionPlans.FindAsync(successionPlanId);
        if (plan == null) return NotFound();
        if (this.FormRefusal() is { } refusal)
        {
            TempData["Error"] = refusal;
            return RedirectToAction(nameof(Details), new { id = successionPlanId });
        }

        var score = latestEvaluationScore ?? await db.PerformanceEvaluations
            .Where(e => e.EmployeeId == employeeId)
            .OrderByDescending(e => e.Year)
            .Select(e => (decimal?)e.Score)
            .FirstOrDefaultAsync() ?? 0m;

        var readiness = SuccessionReadinessRules.Classify(score, yearsInService, meetsQualification);

        db.SuccessorCandidates.Add(new SuccessorCandidate
        {
            SuccessionPlanId = successionPlanId,
            EmployeeId = employeeId,
            LatestEvaluationScore = score,
            YearsInService = yearsInService < 0 ? 0 : yearsInService,
            MeetsQualification = meetsQualification,
            Readiness = readiness
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "تمت إضافة المرشّح وتصنيف جاهزيته";
        return RedirectToAction(nameof(Details), new { id = successionPlanId });
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    // PLAN-52: id is a candidate; the filter checked it (through its plan) and the plan.
    [OrgScopeId(typeof(SuccessorCandidate))]
    public async Task<IActionResult> RemoveCandidate(Guid id, Guid successionPlanId)
    {
        var candidate = await db.SuccessorCandidates.FindAsync(id);
        if (candidate != null && candidate.SuccessionPlanId != successionPlanId)
            return NotFound();
        if (candidate != null)
        {
            db.SuccessorCandidates.Remove(candidate);
            await db.SaveChangesAsync();
            TempData["Success"] = "تم حذف المرشّح";
        }
        return RedirectToAction(nameof(Details), new { id = successionPlanId });
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var plan = await db.SuccessionPlans.FindAsync(id);
        if (plan == null) return NotFound();
        db.SuccessionPlans.Remove(plan);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم حذف الخطة";
        return RedirectToAction(nameof(Index));
    }
}
