using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HR.Health.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HR.Health.Web.Controllers;

/// <summary>
/// An employee's insurance card. Administrative. PLAN-79 (P-6, G-TBH-10): its forms take input models with the entity's field names;
/// only a draft is edited, and an employee's card never moves to another employee. After its activation it changes only by its lifecycle
/// (<see cref="InsuranceLifecycleRules"/>): suspended with a reason, activated again, renewed, marked expired, revoked, cancelled. An
/// employee holds one active card per provider — the check before the save, and UX_InsuranceCards_OneActivePerProvider behind it. Two
/// actions at once on one card: one wins, the other is refused by a message.
/// </summary>
[OrgScoped(typeof(InsuranceCard))]
public class InsuranceCardsController(HealthDbContext db, TimeProvider clock, ILogger<InsuranceCardsController> logger) : Controller
{
    private const string UniqueViolation = "23505";

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, HrLocalTime.Zone));

    public async Task<IActionResult> Index()
    {
        var query = await db.InsuranceCards.AsNoTracking().Where(x => !x.IsCancelled).InOrgScopeAsync(HttpContext, db);
        return View(await query.OrderByDescending(x => x.IssueDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    public async Task<IActionResult> Create()
    {
        await PopulateContracts(null);
        return View(new InsuranceCardCreateInput { IssueDate = Today, ExpiryDate = Today.AddYears(1) });
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(InsuranceCardCreateInput input)
    {
        if (!ModelState.IsValid || input.EmployeeId is not Guid employeeId) { await PopulateContracts(null); return View(input); }
        var card = new InsuranceCard { EmployeeId = employeeId, MemberNumber = string.Empty, Status = InsuranceCardStatus.Draft };
        input.ApplyTo(card);
        db.InsuranceCards.Add(card);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل بطاقة التأمين (مسودة)";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var card = await db.InsuranceCards.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        ViewBag.Today = Today;
        return View(card);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var card = await db.InsuranceCards.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (!InsuranceLifecycleRules.CanEdit(card))
        {
            TempData["Error"] = card.IsCancelled ? "البطاقة ملغاة" : InsuranceLifecycleRules.OnlyDraftEditedMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        await PopulateContracts(card.InsuranceContractId);
        ViewBag.Card = card;
        return View(InsuranceCardInput.From(card));
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, InsuranceCardInput input)
    {
        var card = await db.InsuranceCards.FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (!InsuranceLifecycleRules.CanEdit(card))
        {
            TempData["Error"] = card.IsCancelled ? "البطاقة ملغاة" : InsuranceLifecycleRules.OnlyDraftEditedMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!ModelState.IsValid)
        {
            await PopulateContracts(card.InsuranceContractId);
            ViewBag.Card = card;
            return View(input);
        }

        input.ApplyTo(card);
        return await SaveAsync(id, "تم تحديث بطاقة التأمين");
    }

    /// <summary>A draft's activation, or a suspended card's resumption — refused when the employee already holds an active card of its provider.</summary>
    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Activate(Guid id)
    {
        var card = await db.InsuranceCards.FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (!InsuranceLifecycleRules.CanActivate(card))
        {
            TempData["Error"] = "لا يمكن تفعيل البطاقة في حالتها الحالية";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (await HoldsAnotherActiveCardAsync(card))
        {
            TempData["Error"] = InsuranceLifecycleRules.SecondActiveCardMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        InsuranceLifecycleRules.Activate(card);
        return await SaveAsync(id, "تم تفعيل بطاقة التأمين");
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Suspend(Guid id, string? reason)
    {
        var card = await db.InsuranceCards.FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (!InsuranceLifecycleRules.CanSuspend(card))
        {
            TempData["Error"] = "لا يمكن تعليق البطاقة";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (InsuranceLifecycleRules.Suspend(card, reason) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        return await SaveAsync(id, "تم تعليق البطاقة");
    }

    /// <summary>PLAN-79 (P-6): an active card renewed to a later last day; an expired one renewed back to active (if no other is active).</summary>
    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Renew(Guid id, DateOnly? expiryDate)
    {
        var card = await db.InsuranceCards.FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (!InsuranceLifecycleRules.CanRenew(card))
        {
            TempData["Error"] = "لا يمكن تجديد البطاقة في حالتها الحالية";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (card.Status != InsuranceCardStatus.Active && await HoldsAnotherActiveCardAsync(card))
        {
            TempData["Error"] = InsuranceLifecycleRules.SecondActiveCardMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (InsuranceLifecycleRules.Renew(card, expiryDate, Today) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        return await SaveAsync(id, "جُدّدت بطاقة التأمين");
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(Guid id, string? reason)
    {
        var card = await db.InsuranceCards.FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (!InsuranceLifecycleRules.CanRevoke(card))
        {
            TempData["Error"] = "لا يمكن إلغاء البطاقة";
            return RedirectToAction(nameof(Details), new { id });
        }

        card.Status = InsuranceCardStatus.Revoked;
        InsuranceLifecycleRules.SoftCancel(card, reason ?? "إبطال");
        return await SaveAsync(id, "تم إبطال بطاقة التأمين");
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkExpired(Guid id)
    {
        var card = await db.InsuranceCards.FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (!InsuranceLifecycleRules.CanMarkExpired(card, Today))
        {
            TempData["Error"] = "البطاقة غير منتهية أو غير نشطة";
            return RedirectToAction(nameof(Details), new { id });
        }

        card.Status = InsuranceCardStatus.Expired;
        return await SaveAsync(id, "تم وسم البطاقة منتهية");
    }

    [Authorize(Policy = HrManagementPolicies.HrHealthWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var card = await db.InsuranceCards.FirstOrDefaultAsync(x => x.Id == id);
        if (card is null) return NotFound();
        if (card.IsCancelled)
        {
            TempData["Error"] = "ملغاة مسبقاً";
            return RedirectToAction(nameof(Details), new { id });
        }

        InsuranceLifecycleRules.SoftCancel(card, reason);
        return await TrySaveAsync("أُلغيت البطاقة، ولا تُحذف")
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>The employee's other active, uncancelled card of the same provider (a missing provider is one provider).</summary>
    private async Task<bool> HoldsAnotherActiveCardAsync(InsuranceCard card)
    {
        var key = InsuranceLifecycleRules.ProviderKey(card.Provider);
        var providers = await db.InsuranceCards.AsNoTracking()
            .Where(c => c.EmployeeId == card.EmployeeId && c.Id != card.Id && !c.IsCancelled && c.Status == InsuranceCardStatus.Active)
            .Select(c => c.Provider)
            .ToListAsync();
        return providers.Any(p => InsuranceLifecycleRules.ProviderKey(p) == key);
    }

    /// <summary>The save of one lifecycle step: a concurrent act on the card, or a second active card of the provider, is refused by a message.</summary>
    private async Task<IActionResult> SaveAsync(Guid id, string success)
    {
        await TrySaveAsync(success);
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<bool> TrySaveAsync(string success)
    {
        try
        {
            await db.SaveChangesAsync();
            TempData["Success"] = success;
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = ConcurrencyConflictMessages.StaleWrite;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            logger.LogInformation("An insurance card's step was refused: the employee already holds an active card of its provider.");
            TempData["Error"] = InsuranceLifecycleRules.SecondActiveCardMessage;
        }

        return false;
    }

    private async Task PopulateContracts(Guid? current)
    {
        ViewBag.Contracts = await HrOptionList.ReadAsync(
            db.InsuranceContracts.AsNoTracking().Where(c => !c.IsCancelled || c.Id == current).OrderByDescending(c => c.StartDate),
            c => c.Id, c => c.Provider, current, HttpContext.RequestAborted);
    }
}
