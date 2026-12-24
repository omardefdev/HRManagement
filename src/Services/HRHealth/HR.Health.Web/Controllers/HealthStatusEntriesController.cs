using Microsoft.AspNetCore.Authorization;
using HR.Health.Domain.Entities;
using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// A health status entry. PLAN-79 (P-4, G-TBH-03): clinical — its notes are a clinical text, so every read and every write passes the
/// clinical policy, and the non-clinical role reaches none of it.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
public class HealthStatusEntriesController(HealthDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.HealthStatusEntries.AsNoTracking().OrderByDescending(x => x.EntryDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new HealthStatusEntry { EntryDate = DateTime.UtcNow });

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HealthStatusEntry model)
    {
        if (!ModelState.IsValid) return View(model);
        db.HealthStatusEntries.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الحالة الصحية";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var entry = await db.HealthStatusEntries.FirstOrDefaultAsync(x => x.Id == id);
        if (entry is null) return NotFound();
        return View(entry);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var entry = await db.HealthStatusEntries.FindAsync(id);
        if (entry is null) return NotFound();
        return View(entry);
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, HealthStatusEntry model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View(model);

        var entry = await db.HealthStatusEntries.FindAsync(id);
        if (entry is null) return NotFound();

        entry.EmployeeId = model.EmployeeId;
        entry.EntryDate = model.EntryDate;
        entry.StatusCode = model.StatusCode;
        entry.Notes = model.Notes;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث الحالة الصحية";
        return RedirectToAction(nameof(Details), new { id });
    }
}
