using Microsoft.AspNetCore.Authorization;
using HR.Health.Domain.Entities;
using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Web.Controllers;

public class InsuranceContractsController(HealthDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.InsuranceContracts.AsNoTracking().OrderByDescending(x => x.StartDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new InsuranceContract { StartDate = DateOnly.FromDateTime(DateTime.UtcNow) });

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(InsuranceContract model)
    {
        if (!ModelState.IsValid) return View(model);
        db.InsuranceContracts.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل عقد التأمين";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var contract = await db.InsuranceContracts.FirstOrDefaultAsync(x => x.Id == id);
        if (contract is null) return NotFound();
        return View(contract);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var contract = await db.InsuranceContracts.FindAsync(id);
        if (contract is null) return NotFound();
        return View(contract);
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, InsuranceContract model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View(model);

        var contract = await db.InsuranceContracts.FindAsync(id);
        if (contract is null) return NotFound();

        contract.Provider = model.Provider;
        contract.CoverageDetails = model.CoverageDetails;
        contract.StartDate = model.StartDate;
        contract.EndDate = model.EndDate;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث عقد التأمين";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var contract = await db.InsuranceContracts.FindAsync(id);
        if (contract is null) return NotFound();
        db.InsuranceContracts.Remove(contract);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم حذف عقد التأمين";
        return RedirectToAction(nameof(Index));
    }
}

public class HealthRetirementRecordsController(HealthDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.HealthRetirementRecords.AsNoTracking().OrderByDescending(x => x.EffectiveDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new HealthRetirementRecord { EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow) });

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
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

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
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

public class HealthStatusEntriesController(HealthDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.HealthStatusEntries.AsNoTracking().OrderByDescending(x => x.EntryDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new HealthStatusEntry { EntryDate = DateTime.UtcNow });

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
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

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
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
