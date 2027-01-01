using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.ExportJobs;
using Records.Archive.Infrastructure.Services;
using Records.Archive.Web.Models;
using HRManagement.SharedKernel.ViewModels;
using System.ComponentModel.DataAnnotations;

namespace Records.Archive.Web.Controllers;

[OrgScoped(typeof(ArchiveItem))]
public class ArchiveItemsController(
    ArchiveDbContext db, ArchiveManualItems items, ArchiveEmployeeUnits employeeUnits, ArchiveLoans loans, ArchiveDigitalFiles files,
    IArchiveExportJobService exports) : Controller
{
    /// <summary>PLAN-81 (P-12): the agency's archive, searched and paged — every item is reached, whatever their number.</summary>
    public async Task<IActionResult> Index(ArchiveItemFilter filter, CancellationToken ct)
    {
        ViewBag.Classifications = await ArchiveFormSupport.ClassificationsAsync(db, ct);
        return View(new ArchiveItemListPage(filter, await PageAsync(filter, ct)));
    }

    /// <summary>PLAN-81 (P-12): «ملف الموظف الأرشيفي».</summary>
    public async Task<IActionResult> EmployeeFile(Guid? employeeId, int page, CancellationToken ct)
    {
        if (employeeId is null)
            return View(new ArchiveEmployeeFilePage(null, PaginatedList<ArchiveItemRow>.Empty(), []));
        var filter = new ArchiveItemFilter { EmployeeId = employeeId, Page = page };
        var classes = await (await db.ArchiveItems.AsNoTracking().InOrgScopeAsync(HttpContext, db)).Matching(filter)
            .GroupBy(i => i.Classification!.NameAr).Select(g => new ArchiveClassCount(g.Key, g.Count())).ToListAsync(ct);
        return View(new ArchiveEmployeeFilePage(employeeId, await PageAsync(filter, ct), [.. classes.OrderByDescending(c => c.Count).ThenBy(c => c.ClassNameAr, StringComparer.Ordinal)]));
    }

    /// <summary>
    /// PLAN-81 (P-14): the inventory of what the list's filters find, made in the background. The answer is 202 with the job's id; a post of the
    /// page's button (<paramref name="fromPage"/>) lands on «تصدير الجرد».
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost("~/exports/inventory")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportInventory(ArchiveItemFilter filter, bool fromPage, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);
        var (job, error) = await exports.EnqueueInventoryAsync(filter, User, ct);
        if (!fromPage)
            return job is { } id ? Accepted(ExportJobMessages.AcceptedBody(id)) : BadRequest(error);
        TempData[job is null ? "Error" : "Success"] = error ?? "سُجّل طلب التصدير. يُنزَّل الملف من هذه الصفحة حين يكتمل.";
        return RedirectToAction(nameof(ExportJobsController.Index), "ExportJobs");
    }

    private async Task<PaginatedList<ArchiveItemRow>> PageAsync(ArchiveItemFilter filter, CancellationToken ct) =>
        await (await db.ArchiveItems.AsNoTracking().InOrgScopeAsync(HttpContext, db)).Matching(filter).NewestFirst().Rows()
            .ToPaginatedListAsync(filter.Page, SearchFilterBase.DefaultPageSize, ct);

    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var item = await db.ArchiveItems.AsNoTracking().AsSplitQuery()
            .Include(x => x.Classification)
            .Include(x => x.LoanRecords)
            .Include(x => x.DigitalFiles)
            .Include(x => x.PhysicalFiles)
            .Include(x => x.IndexEntries)
            .Include(x => x.CustodyEvents)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return NotFound();
        return View(new ArchiveItemPage(
            item,
            await db.ArchiveItems.Where(i => i.Id == id).Select(ArchiveItemSearch.StateOf).SingleAsync(ct),
            await db.OrgUnitSnapshots.Where(u => u.Id == item.OrgUnitId).Select(u => u.NameAr).FirstOrDefaultAsync(ct),
            await db.ArchiveChecklists.AsNoTracking().Where(c => c.CorrelationId == id).OrderBy(c => c.Step).ToListAsync(ct),
            await db.DisposalRecords.AsNoTracking().Where(d => d.ArchiveItemId == id).OrderByDescending(d => d.DisposalDate).ToListAsync(ct),
            await db.ArchiveEmployeeLinkRequests.AsNoTracking().Where(r => r.ArchiveItemId == id).OrderByDescending(r => r.RequestedAt).ToListAsync(ct)));
    }

    public async Task<IActionResult> Create(CancellationToken ct) => await FormAsync(new ArchiveItemCreateInput(), ct);

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ArchiveItemCreateInput model, CancellationToken ct)
    {
        if (await OutsideTheBranchAsync(model, ct))
            return NotFound();
        if (!ModelState.IsValid)
            return await FormAsync(model, ct);
        var (item, refusal) = await items.CreateAsync(model.ToDetails(), User.UserId(), ct);
        if (refusal is not null)
        {
            ModelState.Add(refusal);
            return await FormAsync(model, ct);
        }

        TempData["Success"] = $"حُفظ العنصر بالمرجع {item!.ReferenceNumber}";
        return RedirectToAction(nameof(Details), new { id = item.Id });
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var item = await db.ArchiveItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        return item is null ? NotFound() : await EditFormAsync(id, ArchiveItemInput.From(item), ct);
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ArchiveItemInput model, CancellationToken ct)
    {
        var item = await db.ArchiveItems.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return NotFound();
        if (!ModelState.IsValid)
            return await EditFormAsync(id, model, ct);
        if (await items.EditAsync(item, model.ToDetails(), ct) is { } refusal)
        {
            ModelState.Add(refusal);
            return await EditFormAsync(id, model, ct);
        }

        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-81 (P-11): a branch user's item names an employee of his branch; one of another branch, or unknown, does not exist for him. An
    /// employee the archive has not met is asked for first (P-6), which is why the filter leaves this one id to the action.
    /// </summary>
    private async Task<bool> OutsideTheBranchAsync(ArchiveItemCreateInput model, CancellationToken ct)
    {
        var scope = await HttpContext.GetOrgScopeAsync();
        if (!scope.MustFilter)
            return false;
        if (model.EmployeeId is not { } employee)
        {
            ModelState.AddModelError(nameof(model.EmployeeId), "اختر موظفاً من فرعك");
            return false;
        }

        try
        {
            return (await employeeUnits.ResolveAsync(employee, ct)).OrgUnitId is not { } unit || !scope.AllowedOrgUnitIds.Contains(unit);
        }
        catch (ArchiveEmployeeUnitUnavailableException)
        {
            ModelState.AddModelError(nameof(model.EmployeeId), ArchiveManualItems.EmployeeUnavailableMessage);
            return false;
        }
    }

    private async Task<IActionResult> FormAsync(ArchiveItemCreateInput model, CancellationToken ct)
    {
        ViewBag.Classifications = await ArchiveFormSupport.ClassificationsAsync(db, ct);
        return View(nameof(Create), model);
    }

    private async Task<IActionResult> EditFormAsync(Guid id, ArchiveItemInput model, CancellationToken ct)
    {
        ViewBag.ItemId = id;
        ViewBag.Classifications = await ArchiveFormSupport.ClassificationsAsync(db, ct);
        return View(nameof(Edit), model);
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartLoan(Guid id, string? borrower, DateTime loanDate, DateTime dueDate, CancellationToken ct)
    {
        if (!await db.ArchiveItems.AnyAsync(i => i.Id == id, ct)) return NotFound();
        var (_, refusal) = await loans.LendAsync(id, borrower, loanDate, dueDate, ct);
        TempData[refusal is null ? "Success" : "Error"] = refusal?.Message ?? "تم تسجيل الإعارة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnLoan(Guid loanId, CancellationToken ct)
    {
        var loan = await db.LoanRecords.FirstOrDefaultAsync(l => l.Id == loanId, ct);
        if (loan is null) return NotFound();
        if (loan.ReturnedDate is null)
        {
            loan.ReturnedDate = DateTime.UtcNow;
            loan.Status = LoanStatus.Returned;
            await db.SaveChangesAsync(ct);
        }

        return RedirectToAction(nameof(Details), new { id = loan.ArchiveItemId });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PlaceLegalHold(Guid id, string? reason)
    {
        var item = await db.ArchiveItems.FindAsync(id);
        if (item is null) return NotFound();
        if (ArchiveEvidenceRules.IsTooLong(reason))
        {
            TempData["Error"] = ArchiveEvidenceRules.TooLongMessage;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!ArchiveRetentionRules.CanPlaceHold(item))
        {
            TempData["Error"] = "لا يمكن وضع حجز قانوني على هذا العنصر";
            return RedirectToAction(nameof(Details), new { id });
        }
        var actor = User.UserId();
        ArchiveRetentionRules.PlaceHold(item, reason);
        db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(id, "Held", item.LegalHoldReason, actor));
        var held = await db.ArchiveChecklists.FirstOrDefaultAsync(c =>
            c.CorrelationId == id && c.Step == ArchiveChecklistStep.Held);
        if (held is not null)
            ArchiveChecklistDefaults.Mark(held, actor, "legal-hold");
        await db.SaveChangesAsync();
        TempData["Success"] = "وُضع الحجز القانوني";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReleaseLegalHold(Guid id)
    {
        var item = await db.ArchiveItems.FindAsync(id);
        if (item is null) return NotFound();
        if (!ArchiveRetentionRules.CanReleaseHold(item))
        {
            TempData["Error"] = "لا حجز قانونياً على هذا العنصر";
            return RedirectToAction(nameof(Details), new { id });
        }
        var actor = User.UserId();
        ArchiveRetentionRules.ReleaseHold(item);
        db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(id, "Released", "hold-released", actor));
        var released = await db.ArchiveChecklists.FirstOrDefaultAsync(c =>
            c.CorrelationId == id && c.Step == ArchiveChecklistStep.Released);
        if (released is not null)
            ArchiveChecklistDefaults.Mark(released, actor, "hold-released");
        await db.SaveChangesAsync();
        TempData["Success"] = "رُفع الحجز القانوني";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestDisposal(Guid id, string? method)
    {
        var item = await db.ArchiveItems.FindAsync(id);
        if (item is null) return NotFound();
        if (ArchiveEvidenceRules.IsTooLong(method))
        {
            TempData["Error"] = ArchiveEvidenceRules.TooLongMessage;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (await db.DisposalRecords.AnyAsync(d => d.ArchiveItemId == id))
        {
            TempData["Error"] = "تم الإتلاف مسبقاً";
            return RedirectToAction(nameof(Details), new { id });
        }

        var hasActiveLoans = await db.LoanRecords.AnyAsync(l => l.ArchiveItemId == id && l.ReturnedDate == null);
        if (!ArchiveRetentionRules.CanRequestDispose(item, hasActiveLoans))
        {
            TempData["Error"] = item.IsOnLegalHold
                ? "مرفوض: العنصر تحت حجز قانوني"
                : hasActiveLoans
                    ? "لا يمكن الإتلاف — إعارة نشطة"
                    : "لا يمكن طلب الإتلاف — تحقق من الاحتفاظ/الطلب السابق";
            return RedirectToAction(nameof(Details), new { id });
        }

        var actor = User.UserId() ?? Guid.Empty;
        item.DisposeRequestedBy = actor == Guid.Empty ? null : actor;
        item.DisposeRequestedAt = DateTime.UtcNow;
        item.IsDisposeCancelled = false;
        item.DisposeCancelReason = method;

        var step = await db.ArchiveChecklists.FirstOrDefaultAsync(c =>
            c.CorrelationId == id && c.Step == ArchiveChecklistStep.DisposeRequested);
        if (step is not null)
            ArchiveChecklistDefaults.Mark(step, actor == Guid.Empty ? null : actor, "dispose-request");
        db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(id, "DisposeRequested", method, actor == Guid.Empty ? null : actor));
        await db.SaveChangesAsync();
        TempData["Success"] = "تم طلب الإتلاف — بانتظار موافقة شخص آخر";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveDisposal(Guid id, DateTime? disposalDate, string? method, Guid? approvalEvidenceFileId)
    {
        var item = await db.ArchiveItems.FindAsync(id);
        if (item is null) return NotFound();
        var approver = User.UserId() ?? Guid.Empty;
        if (!ArchiveRetentionRules.CanApproveDispose(item, item.DisposeRequestedBy, approver))
        {
            TempData["Error"] = "الموافقة مرفوضة: يوافق على الإتلاف شخص آخر غير طالبه، وعلى طلب قائم";
            return RedirectToAction(nameof(Details), new { id });
        }

        var hasActiveLoans = await db.LoanRecords.AnyAsync(l => l.ArchiveItemId == id && l.ReturnedDate == null);
        if (hasActiveLoans || item.IsOnLegalHold)
        {
            TempData["Error"] = "لا يمكن الاعتماد: العنصر تحت حجز قانوني أو معار";
            return RedirectToAction(nameof(Details), new { id });
        }

        item.DisposeApprovedBy = approver;
        item.DisposeApprovedAt = DateTime.UtcNow;

        db.DisposalRecords.Add(new DisposalRecord
        {
            Id = Guid.NewGuid(),
            ArchiveItemId = id,
            DisposalDate = disposalDate ?? DateTime.UtcNow,
            Method = string.IsNullOrWhiteSpace(method) ? "إتلاف معتمد" : method.Trim(),
            ApprovedBy = approver,
            ApprovalEvidenceFileId = approvalEvidenceFileId
        });

        var approved = await db.ArchiveChecklists.FirstOrDefaultAsync(c =>
            c.CorrelationId == id && c.Step == ArchiveChecklistStep.DisposeApproved);
        if (approved is not null)
            ArchiveChecklistDefaults.Mark(approved, approver, $"approver:{approver}");
        var disposed = await db.ArchiveChecklists.FirstOrDefaultAsync(c =>
            c.CorrelationId == id && c.Step == ArchiveChecklistStep.Disposed);
        if (disposed is not null)
            ArchiveChecklistDefaults.Mark(disposed, approver, "disposed");

        db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(id, "Disposed", $"approved-by:{approver}", approver));
        await db.SaveChangesAsync();
        TempData["Success"] = "تم اعتماد وتنفيذ الإتلاف";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelDisposalRequest(Guid id, string? reason)
    {
        var item = await db.ArchiveItems.FindAsync(id);
        if (item is null) return NotFound();
        if (ArchiveEvidenceRules.IsTooLong(reason))
        {
            TempData["Error"] = ArchiveEvidenceRules.TooLongMessage;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (item.DisposeApprovedAt.HasValue)
        {
            TempData["Error"] = "لا يمكن إلغاء إتلاف معتمد";
            return RedirectToAction(nameof(Details), new { id });
        }
        ArchiveRetentionRules.SoftCancelDispose(item, reason);
        db.CustodyEvents.Add(ArchiveEvidenceRules.CreateCustody(id, "DisposeCancelled", reason, User.UserId()));
        await db.SaveChangesAsync();
        TempData["Success"] = "أُلغي طلب الإتلاف";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Legacy single-step disposal — redirects to request/approve flow.</summary>
    [Authorize(Policy = HrManagementPolicies.RecordsArchiveApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RecordDisposal(Guid id, DateTime disposalDate, string? method) =>
        RequestDisposal(id, method);

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateRetention(Guid id, [Display(Name = "سنوات الاحتفاظ"), Range(1, 200)] int? retentionPeriodYears)
    {
        var item = await db.ArchiveItems.FindAsync(id);
        if (item is null) return NotFound();
        if (this.FormRefusal() is { } refusal)
        {
            TempData["Error"] = refusal;
            return RedirectToAction(nameof(Details), new { id = id });
        }

        item.RetentionPeriodYears = retentionPeriodYears;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AttestCompleteness(Guid id, CancellationToken ct)
    {
        var item = await db.ArchiveItems.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (item is null) return NotFound();
        var refusal = await files.AttestAsync(item, User.UserId(), ct);
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? "تم إثبات الاكتمال";
        return RedirectToAction(nameof(Details), new { id });
    }
}
