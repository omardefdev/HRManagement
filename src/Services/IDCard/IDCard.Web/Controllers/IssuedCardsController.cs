using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using IDCard.Infrastructure.Services;
using IDCard.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.ViewModels;

namespace IDCard.Web.Controllers;

/// <summary>
/// The issued cards and their steps. PLAN-77 (P-4, D-77-1): a card is not made here — it comes from its approved request
/// (<c>CardRequests/ProcessRequest</c>, through <c>CardIssuanceService</c>); <c>IssuedCards/Create</c> is gone.
/// </summary>
public class IssuedCardsController : Controller
{
    private readonly IDCardDbContext _db;
    private readonly CardLifecycleService _cards;

    public IssuedCardsController(IDCardDbContext db, CardLifecycleService cards)
    {
        _db = db;
        _cards = cards;
    }

    public async Task<IActionResult> Index()
    {
        return View(await _db.IssuedCards
            .Include(c => c.CardDesign)
            .Include(c => c.DeliveryRecord)
            .AsNoTracking()
            .OrderByDescending(c => c.IssuedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var card = await _db.IssuedCards
            .Include(c => c.CardDesign)
            .Include(c => c.DeliveryRecord)
            .Include(c => c.AccessPermissions)
            .FirstOrDefaultAsync(c => c.Id == id);
        if (card is null) return NotFound();
        // PLAN-77 (P-7): the buttons show by state; Damascus's day and the clock decide expiry and an urgent report's deadline.
        ViewBag.Today = _cards.Today();
        ViewBag.Now = _cards.Now();
        ViewBag.CanRequestReplacement = await _cards.ReplacementOpenToAsync(card, HttpContext.RequestAborted);
        return View(card);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var card = await _db.IssuedCards.FindAsync(id);
        if (card is null) return NotFound();
        if (!CardStepRules.CanEdit(card))
        {
            TempData["Error"] = CardStepRules.EditNotActiveMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        await LoadDesignsAsync(card.CardDesignId);
        return View(IssuedCardFormModel.From(card));
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, IssuedCardFormModel model)
    {
        if (id != model.Id) return NotFound();
        if (model.CardDesignId is { } designId && !await _db.CardDesigns.AnyAsync(d => d.Id == designId))
            ModelState.AddModelError(nameof(model.CardDesignId), "التصميم غير موجود");
        var card = await _db.IssuedCards.FindAsync(id);
        if (card is null) return NotFound();
        // PLAN-77 (P-7): only an active card is edited; another state changes by its actions alone.
        if (!CardStepRules.CanEdit(card))
        {
            TempData["Error"] = CardStepRules.EditNotActiveMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!ModelState.IsValid)
        {
            await LoadDesignsAsync(model.CardDesignId);
            model.SerialNumber = card.SerialNumber;
            return View(model);
        }

        // PLAN-46/77 (P-5): the holder was approved with the request; the form carries neither the employee nor the status, which change only
        // by the card's actions — a card never moves to another employee.
        card.CardDesignId = model.CardDesignId!.Value;
        // PLAN-46 (review): a later expiry is a renewal, which goes through an approved request; an edit may only bring it forward.
        if (model.ExpiresAt is { } expires && (card.ExpiresAt is null || expires <= card.ExpiresAt))
            card.ExpiresAt = expires;
        else if (model.ExpiresAt != card.ExpiresAt)
        {
            await LoadDesignsAsync(model.CardDesignId);
            model.SerialNumber = card.SerialNumber;
            ModelState.AddModelError(nameof(model.ExpiresAt), "تمديد الصلاحية يكون بطلب تجديد معتمد.");
            return View(model);
        }
        // SerialNumber immutable (COD-001)
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث البطاقة";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task LoadDesignsAsync(Guid? selected) =>
        ViewBag.Designs = await HrOptionList.ReadAsync(
            _db.CardDesigns.AsNoTracking().OrderBy(d => d.Name), d => d.Id, d => d.Name, selected, HttpContext.RequestAborted);

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkPrinted(Guid id) =>
        Answer(id, await _cards.PrintAsync(id, ParseUserId(User), HttpContext.RequestAborted), "تم تسجيل الطباعة");

    /// <summary>
    /// PLAN-77 (P-7): the delivery form — the recipient is the holder, or a proxy with his name and what proves his authority; the receipt is a
    /// text or a file of the file store. No proof: refused by its text, nothing changed.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkDelivered(Guid id, bool byProxy, string? proxyName, string? proxyAuthority, string? signatureOrReceipt,
        Guid? receiptFileId) =>
        Answer(id, await _cards.DeliverAsync(id, new CardDelivery(byProxy, proxyName, proxyAuthority, signatureOrReceipt, receiptFileId),
            ParseUserId(User), HttpContext.RequestAborted), "تم تسجيل التسليم بإثبات");

    /// <summary>PLAN-77 (P-7): a revocation needs a reason, always; <c>ICardRevoked</c> leaves with it.</summary>
    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(Guid id, string? reason) =>
        Answer(id, await _cards.RevokeAsync(id, reason, ParseUserId(User), HttpContext.RequestAborted), "تم إبطال البطاقة");

    /// <summary>PLAN-77 (D-77-4): the urgent report by the card office — the reason, the time and the deadline's hours.</summary>
    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportUrgent(Guid id, string? reason) =>
        Answer(id, await _cards.ReportUrgentAsync(id, reason, ParseUserId(User), HttpContext.RequestAborted), "سُجّل بلاغ الإبطال العاجل");

    /// <summary>PLAN-77 (D-77-4): the urgent revocation by whoever may revoke; with no report, one click records both and needs the reason.</summary>
    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UrgentRevoke(Guid id, string? reason) =>
        Answer(id, await _cards.UrgentRevokeAsync(id, reason, ParseUserId(User), HttpContext.RequestAborted), "تم الإبطال العاجل");

    /// <summary>PLAN-77 (P-7): a loss with its reason; the card is no longer active.</summary>
    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkLost(Guid id, string? reason) =>
        Answer(id, await _cards.MarkLostAsync(id, reason, ParseUserId(User), HttpContext.RequestAborted), "تم وسم البطاقة مفقودة");

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkExpired(Guid id) =>
        Answer(id, await _cards.ExpireAsync(id, HttpContext.RequestAborted), "تم وسم البطاقة منتهية");

    /// <summary>
    /// PLAN-46/77 (P-7): a replacement issues nothing — it opens a replacement request, approved like any other; the old card stays as it is
    /// until its substitute is issued.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Renew(Guid id)
    {
        var result = await _cards.RequestReplacementAsync(id, ParseUserId(User), HttpContext.RequestAborted);
        if (result.CardMissing) return NotFound();
        if (!result.Success)
        {
            TempData["Error"] = result.Error;
            return result.RequestId is Guid open
                ? RedirectToAction("Details", "CardRequests", new { id = open })
                : RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "أُنشئ طلب بطاقة بديلة مسودةً. قدّمه للاعتماد.";
        return RedirectToAction("Details", "CardRequests", new { id = result.RequestId });
    }

    private IActionResult Answer(Guid id, CardStepResult result, string success)
    {
        if (result.CardMissing) return NotFound();
        if (result.Success)
            TempData["Success"] = success;
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var raw = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
