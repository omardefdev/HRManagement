using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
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
/// An insurance contract of the agency. Administrative. PLAN-79 (P-6, G-TBH-10): its forms take an input model, and a cancellation with
/// its reason replaces the delete — the contract stays in its list, marked «ملغى», takes no further edit, and is not cancelled while a
/// card under it is active.
/// </summary>
[OrgScopeNotApplicable("PLAN-79 (P-5): an insurance contract belongs to the agency — reference data every user of the module reads")]
public class InsuranceContractsController(HealthDbContext db, TimeProvider clock) : Controller
{
    public const string ActiveCardMessage = "للعقد بطاقة تأمين نشطة، فلا يُلغى";

    public async Task<IActionResult> Index() =>
        View(await db.InsuranceContracts.AsNoTracking().OrderByDescending(x => x.StartDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    [OrgScopeCentralOnly("PLAN-79 (P-5): the agency's insurance contracts are written centrally")]
    public IActionResult Create() => View(new InsuranceContractInput { StartDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) });

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeCentralOnly("PLAN-79 (P-5): the agency's insurance contracts are written centrally")]
    public async Task<IActionResult> Create(InsuranceContractInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var contract = new InsuranceContract();
        input.ApplyTo(contract);
        db.InsuranceContracts.Add(contract);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل عقد التأمين";
        return RedirectToAction(nameof(Details), new { id = contract.Id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var contract = await db.InsuranceContracts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (contract is null) return NotFound();
        return View(contract);
    }

    [OrgScopeCentralOnly("PLAN-79 (P-5): the agency's insurance contracts are written centrally")]
    public async Task<IActionResult> Edit(Guid id)
    {
        var contract = await db.InsuranceContracts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (contract is null) return NotFound();
        if (contract.IsCancelled)
        {
            TempData["Error"] = HealthRecordCancellation.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        ViewBag.Contract = contract;
        return View(InsuranceContractInput.From(contract));
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeCentralOnly("PLAN-79 (P-5): the agency's insurance contracts are written centrally")]
    public async Task<IActionResult> Edit(Guid id, InsuranceContractInput input)
    {
        var contract = await db.InsuranceContracts.FirstOrDefaultAsync(x => x.Id == id);
        if (contract is null) return NotFound();
        if (contract.IsCancelled)
        {
            TempData["Error"] = HealthRecordCancellation.CancelledRecordMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!ModelState.IsValid)
        {
            ViewBag.Contract = contract;
            return View(input);
        }

        input.ApplyTo(contract);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "تم تحديث عقد التأمين";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-79 (P-6): the contract is cancelled with its reason, never deleted — and not while a card under it is active.</summary>
    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeCentralOnly("PLAN-79 (P-5): the agency's insurance contracts are written centrally")]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var contract = await db.InsuranceContracts.FirstOrDefaultAsync(x => x.Id == id);
        if (contract is null) return NotFound();
        if (await db.InsuranceCards.AnyAsync(c => c.InsuranceContractId == id && !c.IsCancelled && c.Status == InsuranceCardStatus.Active))
        {
            TempData["Error"] = ActiveCardMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (HealthRecordCancellation.Cancel(contract, reason, clock.GetUtcNow().UtcDateTime) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "أُلغي عقد التأمين بسببه، ولا يُحذف";
        return RedirectToAction(nameof(Index));
    }
}
