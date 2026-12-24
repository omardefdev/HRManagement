using HR.Health.Domain.Entities;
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
/// A periodic medical check. PLAN-79 (P-4, G-TBH-03): clinical — its summary and its vitals are clinical texts, so every read and every
/// write passes the clinical policy, and the non-clinical role reaches none of it. PLAN-79 (P-6, G-TBH-10): its forms take input models —
/// an edit keeps the check's employee — and a cancellation with its reason replaces the delete.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
[OrgScoped(typeof(PeriodicMedicalCheck))]
public class PeriodicMedicalChecksController(HealthDbContext db, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index()
    {
        var query = await db.PeriodicMedicalChecks.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return View(await query.OrderByDescending(x => x.CheckDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    public IActionResult Create() => View(new PeriodicMedicalCheckCreateInput { CheckDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) });

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PeriodicMedicalCheckCreateInput input)
    {
        if (!ModelState.IsValid || input.EmployeeId is not Guid employeeId) return View(input);
        var check = new PeriodicMedicalCheck { EmployeeId = employeeId };
        input.ApplyTo(check);
        db.PeriodicMedicalChecks.Add(check);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الفحص الدوري";
        return RedirectToAction(nameof(Details), new { id = check.Id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var check = await db.PeriodicMedicalChecks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (check is null) return NotFound();
        SensitiveDataAudit.Log(HttpContext, "HR.Health", "PeriodicMedicalCheckView", $"CheckId={id}");
        return View(check);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var check = await db.PeriodicMedicalChecks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (check is null) return NotFound();
        if (check.IsCancelled)
        {
            TempData["Error"] = HealthRecordCancellation.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        ViewBag.Check = check;
        return View(PeriodicMedicalCheckInput.From(check));
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, PeriodicMedicalCheckInput input)
    {
        var check = await db.PeriodicMedicalChecks.FirstOrDefaultAsync(x => x.Id == id);
        if (check is null) return NotFound();
        if (check.IsCancelled)
        {
            TempData["Error"] = HealthRecordCancellation.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Check = check;
            return View(input);
        }

        input.ApplyTo(check);
        if (await SaveAsync() is { } refused) return refused(id);
        TempData["Success"] = "تم تحديث الفحص";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-79 (P-6): the check is cancelled with its reason, never deleted; it stays in the list, marked «ملغى».</summary>
    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var check = await db.PeriodicMedicalChecks.FirstOrDefaultAsync(x => x.Id == id);
        if (check is null) return NotFound();
        if (HealthRecordCancellation.Cancel(check, reason, clock.GetUtcNow().UtcDateTime) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (await SaveAsync() is { } refused) return refused(id);
        TempData["Success"] = "أُلغي الفحص بسببه، ولا يُحذف";
        return RedirectToAction(nameof(Index));
    }

    private async Task<Func<Guid, IActionResult>?> SaveAsync()
    {
        try
        {
            await db.SaveChangesAsync();
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return id =>
            {
                TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
                return RedirectToAction(nameof(Details), new { id });
            };
        }
    }
}
