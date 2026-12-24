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
