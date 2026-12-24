using Microsoft.AspNetCore.Authorization;
using HR.Health.Domain.Entities;
using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

/// <summary>
/// A health retirement file. PLAN-79 (P-4, G-TBH-03): clinical — its reason is a clinical text, so every read and every write passes the
/// clinical policy, and the non-clinical role reaches none of it.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
public class HealthRetirementRecordsController(HealthDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.HealthRetirementRecords.AsNoTracking().OrderByDescending(x => x.EffectiveDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new HealthRetirementRecord { EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow) });

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HealthRetirementRecord model)
    {
        if (!ModelState.IsValid) return View(model);
        db.HealthRetirementRecords.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل ملف التقاعد الصحي";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var record = await db.HealthRetirementRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (record is null) return NotFound();
        return View(record);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var record = await db.HealthRetirementRecords.FindAsync(id);
        if (record is null) return NotFound();
        return View(record);
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, HealthRetirementRecord model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View(model);

        var record = await db.HealthRetirementRecords.FindAsync(id);
        if (record is null) return NotFound();

        record.EmployeeId = model.EmployeeId;
        record.EffectiveDate = model.EffectiveDate;
        record.Reason = model.Reason;
        record.Documents = model.Documents;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث ملف التقاعد";
        return RedirectToAction(nameof(Details), new { id });
    }
}
