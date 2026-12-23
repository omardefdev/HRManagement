using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using IDCard.Infrastructure.Services;
using HRManagement.SharedKernel.ViewModels;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace IDCard.Web.Controllers;

/// <summary>
/// PLAN-46 (section 3): a request is a draft until it is submitted to the card office in HR.Core's engine; only an approved request is
/// processed into a card. The approval fields are never bound from a form.
/// </summary>
public class CardRequestsController(IDCardDbContext db, CardRequestApprovalService approvals, CardIssuanceService issuance) : Controller
{
    public const string NotApprovedMessage = CardIssuanceRules.NotApprovedMessage;
    public const string NotDraftEditMessage = "يُعدَّل الطلب وهو مسودة فقط.";

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    /// <summary>PLAN-77 (P-4): <paramref name="awaitingIssue"/> lists the approved requests that wait to be processed into a card.</summary>
    public async Task<IActionResult> Index(bool awaitingIssue = false)
    {
        var query = db.CardRequests.AsNoTracking().Where(x => !x.IsCancelled);
        if (awaitingIssue)
            query = query.Where(x => x.Status == CardRequestStatus.Approved && x.IssuedCardId == null);
        ViewBag.AwaitingIssue = awaitingIssue;
        return View(await query
            .OrderByDescending(x => x.RequestDate)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.CardRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        ViewBag.Checklist = await db.CardChecklists.AsNoTracking()
            .Where(c => c.CorrelationId == id).OrderBy(c => c.Step).ToListAsync();
        // PLAN-77 (P-4): the card office chooses the design among the agency's designs; none is chosen for it.
        var designs = await db.CardDesigns.AsNoTracking().OrderBy(d => d.Name).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync();
        ViewBag.Designs = new SelectList(designs, nameof(CardDesign.Id), nameof(CardDesign.Name));
        return View(e);
    }

    public IActionResult Create() => View(new CardRequest
    {
        RequestDate = DateOnly.FromDateTime(DateTime.UtcNow),
        Status = CardRequestStatus.Pending,
        Purpose = CardRequestPurpose.New
    });

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CardRequest model)
    {
        if (!ModelState.IsValid) return View(model);

        // PLAN-46: only what the form shows is taken; the status and every approval field start empty.
        var request = new CardRequest
        {
            EmployeeId = model.EmployeeId,
            RequestDate = model.RequestDate,
            Purpose = model.Purpose,
            Status = CardRequestStatus.Pending,
            // Requester identity comes from the session, never from the posted form.
            RequestedBy = ParseUserId(User)
        };
        await CardRequestDrafts.AddDraftAsync(db, request, HttpContext.RequestAborted);

        TempData["Success"] = "تم تسجيل الطلب مسودةً. قدّمه للاعتماد من صفحة التفاصيل.";
        return RedirectToAction(nameof(Details), new { id = request.Id });
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await db.CardRequests.FindAsync(id);
        if (e == null) return NotFound();
        if (e.IsCancelled || !CardIssuanceWorkflow.CanEdit(e.Status))
        {
            TempData["Error"] = e.IsCancelled ? "الطلب ملغى" : NotDraftEditMessage;
            return RedirectToAction(nameof(Details), new { id });
        }
        return View(e);
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, CardRequest model)
    {
        if (id != model.Id) return BadRequest();
        if (!ModelState.IsValid) return View(model);
        var e = await db.CardRequests.FindAsync(id);
        if (e == null) return NotFound();
        if (e.IsCancelled || !CardIssuanceWorkflow.CanEdit(e.Status))
        {
            TempData["Error"] = e.IsCancelled ? "الطلب ملغى" : NotDraftEditMessage;
            return RedirectToAction(nameof(Details), new { id });
        }
        e.EmployeeId = model.EmployeeId;
        // RequestedBy is deliberately not copied: the original requester is part of the audit
        // trail and of the four-eyes comparison at approval time.
        e.RequestDate = model.RequestDate;
        e.Purpose = model.Purpose;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-46: the draft goes to the card office; the requester and the submitter cannot approve it.</summary>
    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(Guid id)
    {
        var e = await db.CardRequests.FindAsync(id);
        if (e is null) return NotFound();
        if (ParseUserId(User) is not Guid submitter)
            return Forbid();

        var result = await approvals.SubmitAsync(e, submitter, HttpContext.RequestAborted);
        if (result.Success)
            TempData["Success"] = result.Finished ? "انتهى اعتماد هذا الطلب سابقاً وطُبّقت نتيجته." : "قُدّم الطلب للاعتماد.";
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-46: the instance is withdrawn first; one that had ended keeps its outcome.</summary>
    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(Guid id, string? reason)
    {
        var e = await db.CardRequests.FindAsync(id);
        if (e is null) return NotFound();

        var result = await approvals.WithdrawAsync(e, ParseUserId(User), Reason(reason, "سحب طلب البطاقة"), HttpContext.RequestAborted);
        if (result.Success)
            TempData["Success"] = "سُحب الطلب وعاد مسودة.";
        else
            TempData["Error"] = result.Error ?? "انتهى الاعتماد قبل السحب وطُبّقت نتيجته.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var e = await db.CardRequests.FindAsync(id);
        if (e == null) return NotFound();
        // PLAN-77 (P-7): a cancellation needs its reason, written on the page; without one nothing changes.
        if (CardStepRules.Reason(reason) is not { } cancelReason)
        {
            TempData["Error"] = CardStepRules.CancelReasonMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (e.IsCancelled || !CardIssuanceWorkflow.CanCancel(e.Status))
        {
            TempData["Error"] = e.IsCancelled ? "ملغى مسبقاً" : "لا يمكن إلغاء الطلب في حالته الحالية";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-46 (section 3, rule 3): a pending request is withdrawn from the engine before it is cancelled here.
        if (e.Status == CardRequestStatus.PendingApproval)
        {
            var withdrawn = await approvals.WithdrawAsync(e, ParseUserId(User), cancelReason, HttpContext.RequestAborted);
            if (!withdrawn.Success)
            {
                TempData["Error"] = withdrawn.Error ?? "انتهى الاعتماد قبل الإلغاء وطُبّقت نتيجته. أعد المحاولة إن لزم.";
                return RedirectToAction(nameof(Details), new { id });
            }
        }

        CardRequestRules.SoftCancel(e, cancelReason);
        await db.SaveChangesAsync();
        TempData["Success"] = "أُلغي الطلب، ويبقى سجله بسببه ووقته.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-77 (P-4, D-77-1): the card office processes an approved request into a card with the design it chose; the one issuing service
    /// checks, issues and publishes. Every refusal is shown by its text.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessRequest(Guid id, Guid? cardDesignId)
    {
        var result = await issuance.IssueFromRequestAsync(id, cardDesignId, ParseUserId(User), HttpContext.RequestAborted);
        if (result.RequestMissing) return NotFound();
        if (result.Success)
            TempData["Success"] = "تمت معالجة الطلب وإصدار البطاقة";
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    private static string Reason(string? reason, string fallback) => string.IsNullOrWhiteSpace(reason) ? fallback : reason.Trim();
}
