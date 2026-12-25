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
/// A health retirement file. PLAN-79 (P-4, G-TBH-03): clinical — its reason is a clinical text, so every read and every write passes the
/// clinical policy, and the non-clinical role reaches none of it. PLAN-79 (P-6): its forms take input models — an edit keeps its employee
/// and never names a committee report — and a file a committee's revision withdrew takes no edit (PLAN-78, P-10).
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
[OrgScoped(typeof(HealthRetirementRecord))]
public class HealthRetirementRecordsController(HealthDbContext db, TimeProvider clock) : Controller
{
    public const string WithdrawnMessage = "سحبت اللجنة الطبية هذا الملف بقرار مراجعة، فلا يُعدَّل";

    public async Task<IActionResult> Index()
    {
        var query = await db.HealthRetirementRecords.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return View(await query.OrderByDescending(x => x.EffectiveDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    public IActionResult Create() => View(new HealthRetirementRecordCreateInput { EffectiveDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) });

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HealthRetirementRecordCreateInput input)
    {
        if (!ModelState.IsValid || input.EmployeeId is not Guid employeeId) return View(input);
        var record = new HealthRetirementRecord { EmployeeId = employeeId };
        input.ApplyTo(record);
        db.HealthRetirementRecords.Add(record);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل ملف التقاعد الصحي";
        return RedirectToAction(nameof(Details), new { id = record.Id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var record = await db.HealthRetirementRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (record is null) return NotFound();
        return View(record);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var record = await db.HealthRetirementRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (record is null) return NotFound();
        if (record.WithdrawnAt is not null)
        {
            TempData["Error"] = WithdrawnMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        ViewBag.Record = record;
        return View(HealthRetirementRecordInput.From(record));
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthClinical)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, HealthRetirementRecordInput input)
    {
        var record = await db.HealthRetirementRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (record is null) return NotFound();
        if (record.WithdrawnAt is not null)
        {
            TempData["Error"] = WithdrawnMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Record = record;
            return View(input);
        }

        input.ApplyTo(record);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "تم تحديث ملف التقاعد";
        return RedirectToAction(nameof(Details), new { id });
    }
}
