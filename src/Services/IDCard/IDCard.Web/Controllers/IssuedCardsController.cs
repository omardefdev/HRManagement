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
using HRManagement.SharedKernel.ViewModels;

namespace IDCard.Web.Controllers;

/// <summary>
/// The issued cards and their steps. PLAN-77 (P-4, D-77-1): a card is not made here — it comes from its approved request
/// (<c>CardRequests/ProcessRequest</c>, through <c>CardIssuanceService</c>); <c>IssuedCards/Create</c> is gone.
/// </summary>
public class IssuedCardsController : Controller
{
    private readonly IDCardDbContext _db;
    private readonly IFileReferenceClient _fileRefs;

    public IssuedCardsController(IDCardDbContext db, IFileReferenceClient fileRefs)
    {
        _db = db;
        _fileRefs = fileRefs;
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
        return View(card);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var card = await _db.IssuedCards.FindAsync(id);
        if (card is null) return NotFound();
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

    private async Task LoadDesignsAsync(Guid? selected)
    {
        var designs = await _db.CardDesigns.AsNoTracking().OrderBy(d => d.Name).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync();
        ViewBag.Designs = new SelectList(designs, "Id", "Name", selected);
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkPrinted(Guid id)
    {
        var card = await _db.IssuedCards.FirstOrDefaultAsync(c => c.Id == id);
        if (card == null) return NotFound();

        if (card.DeliveryRecordId == null)
        {
            var rec = new CardDeliveryRecord { IssuedCardId = id, PrintedAt = DateTime.UtcNow };
            _db.CardDeliveryRecords.Add(rec);
            await _db.SaveChangesAsync();
            card.DeliveryRecordId = rec.Id;
        }
        else
        {
            var rec = await _db.CardDeliveryRecords.FindAsync(card.DeliveryRecordId.Value);
            if (rec != null) rec.PrintedAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل الطباعة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkDelivered(Guid id, Guid? deliveredTo, string? signatureOrReceipt, Guid? receiptFileId)
    {
        var card = await _db.IssuedCards.Include(c => c.DeliveryRecord).FirstOrDefaultAsync(c => c.Id == id);
        if (card == null) return NotFound();
        if (card.DeliveryRecord == null)
        {
            TempData["Warning"] = "سجّل الطباعة أولاً قبل التسليم.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!deliveredTo.HasValue)
        {
            TempData["Error"] = "معرّف المستلم مطلوب";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!CardDeliveryRules.HasDeliveryProof(signatureOrReceipt, receiptFileId))
        {
            TempData["Error"] = "إثبات التسليم مطلوب (نص إيصال واضح أو ملف FILE-002) — لا يُقبل الافتراض «موقّع»";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (receiptFileId.HasValue)
        {
            try
            {
                await _fileRefs.RegisterReferenceAsync(
                    receiptFileId.Value,
                    FileReferenceClientExtensions.BuildHolderKey(
                        HrFileServices.IdCard, nameof(CardDeliveryRecord), card.DeliveryRecord.Id, nameof(CardDeliveryRecord.ReceiptFileId)));
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"مرفق مرفوض (FILE-002): {ex.Message}";
                return RedirectToAction(nameof(Details), new { id });
            }
            card.DeliveryRecord.ReceiptFileId = receiptFileId;
        }

        card.DeliveryRecord.DeliveredAt = DateTime.UtcNow;
        card.DeliveryRecord.DeliveredTo = deliveredTo;
        card.DeliveryRecord.SignatureOrReceipt = signatureOrReceipt?.Trim();
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل التسليم بإثبات";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(Guid id)
    {
        var card = await _db.IssuedCards.FindAsync(id);
        if (card is null) return NotFound();
        if (!CardIssuanceWorkflow.CanRevoke(card.Status)) return BadRequest();
        card.Status = CardStatus.Revoked;
        card.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم إلغاء البطاقة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UrgentRevoke(Guid id)
    {
        var card = await _db.IssuedCards.FindAsync(id);
        if (card is null) return NotFound();
        if (!CardIssuanceWorkflow.CanRevoke(card.Status)) return BadRequest();
        card.Status = CardStatus.Revoked;
        card.RevokedAt = DateTime.UtcNow;
        card.UrgentRevoke = true;
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم الإبطال العاجل";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkLost(Guid id)
    {
        var card = await _db.IssuedCards.FindAsync(id);
        if (card is null) return NotFound();
        if (!CardIssuanceWorkflow.CanMarkLost(card.Status))
        {
            TempData["Error"] = "لا يمكن وسم البطاقة مفقودة";
            return RedirectToAction(nameof(Details), new { id });
        }
        card.Status = CardStatus.Lost;
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم وسم البطاقة مفقودة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkExpired(Guid id)
    {
        var card = await _db.IssuedCards.FindAsync(id);
        if (card is null) return NotFound();
        if (card.Status != CardStatus.Active || !CardIssuanceWorkflow.IsExpired(card.ExpiresAt))
        {
            TempData["Error"] = "البطاقة غير منتهية أو غير نشطة";
            return RedirectToAction(nameof(Details), new { id });
        }
        card.Status = CardStatus.Expired;
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم وسم البطاقة منتهية";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Renew(Guid id)
    {
        var card = await _db.IssuedCards.Include(c => c.CardDesign).FirstOrDefaultAsync(c => c.Id == id);
        if (card is null) return NotFound();
        if (!CardIssuanceWorkflow.CanRenew(card.Status, card.ExpiresAt))
        {
            TempData["Error"] = "لا يمكن التجديد في الحالة الحالية";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-46: renewing issues nothing. It opens a replacement request, which the card office approves like any other; the old card
        // stays as it is until the new one is issued.
        var open = await _db.CardRequests.FirstOrDefaultAsync(r => r.ReplacesCardId == card.Id && !r.IsCancelled
            && (r.Status == CardRequestStatus.Pending || r.Status == CardRequestStatus.PendingApproval || r.Status == CardRequestStatus.Approved));
        if (open is not null)
        {
            TempData["Error"] = "يوجد طلب بديل مفتوح لهذه البطاقة.";
            return RedirectToAction("Details", "CardRequests", new { id = open.Id });
        }

        var request = new CardRequest
        {
            EmployeeId = card.EmployeeId,
            RequestDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Purpose = CardRequestPurpose.Replacement,
            Status = CardRequestStatus.Pending,
            RequestedBy = ParseUserId(User),
            ReplacesCardId = card.Id
        };
        await CardRequestDrafts.AddDraftAsync(_db, request, HttpContext.RequestAborted);

        TempData["Success"] = "أُنشئ طلب بطاقة بديلة مسودةً. قدّمه للاعتماد.";
        return RedirectToAction("Details", "CardRequests", new { id = request.Id });
    }

    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var raw = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
