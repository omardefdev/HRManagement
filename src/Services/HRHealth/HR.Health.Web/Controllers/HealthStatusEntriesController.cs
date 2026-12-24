using HR.Health.Domain.Entities;
using HR.Health.Infrastructure.Data;
using HR.Health.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// A health status entry. PLAN-79 (P-4, G-TBH-03): clinical — its notes are a clinical text, so every read and every write passes the
/// clinical policy, and the non-clinical role reaches none of it. PLAN-79 (P-6): its forms take input models; an edit keeps its employee.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
[OrgScoped(typeof(HealthStatusEntry))]
public class HealthStatusEntriesController(HealthDbContext db, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index()
    {
        var query = await db.HealthStatusEntries.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return View(await query.OrderByDescending(x => x.EntryDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    public IActionResult Create() => View(new HealthStatusEntryCreateInput { EntryDate = clock.GetUtcNow().UtcDateTime });

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HealthStatusEntryCreateInput input)
    {
        if (!ModelState.IsValid || input.EmployeeId is not Guid employeeId) return View(input);
        var entry = new HealthStatusEntry { EmployeeId = employeeId, CreatedBy = HealthActor.Id(User) };
        input.ApplyTo(entry);
        db.HealthStatusEntries.Add(entry);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الحالة الصحية";
        return RedirectToAction(nameof(Details), new { id = entry.Id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var entry = await db.HealthStatusEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (entry is null) return NotFound();
        return View(entry);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var entry = await db.HealthStatusEntries.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (entry is null) return NotFound();
        ViewBag.Entry = entry;
        return View(HealthStatusEntryInput.From(entry));
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, HealthStatusEntryInput input)
    {
        var entry = await db.HealthStatusEntries.FirstOrDefaultAsync(x => x.Id == id);
        if (entry is null) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewBag.Entry = entry;
            return View(input);
        }

        input.ApplyTo(entry);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "تم تحديث الحالة الصحية";
        return RedirectToAction(nameof(Details), new { id });
    }
}
