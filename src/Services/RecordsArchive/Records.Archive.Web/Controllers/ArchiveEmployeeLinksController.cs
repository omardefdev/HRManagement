using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Enums;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;
using Records.Archive.Web.Models;

namespace Records.Archive.Web.Controllers;

/// <summary>PLAN-81 (P-13): «تحتاج ربطاً يدوياً» — the items with no employee that should have one, the requests to tie them, and their decision.</summary>
[OrgScopeCentralOnly("PLAN-81 (P-13): an item with no employee is central, and so is saying whose it is")]
public sealed class ArchiveEmployeeLinksController(ArchiveDbContext db, ArchiveEmployeeLinks links) : Controller
{
    public async Task<IActionResult> Index(int page, CancellationToken ct)
    {
        var items = await ArchiveEmployeeLinks.NeedingLink(db.ArchiveItems.AsNoTracking()).NewestFirst()
            .Select(i => new ArchiveUnlinkedRow(i.Id, i.ReferenceNumber, i.Title, i.SourceType, i.CreatedAt,
                db.ArchiveEmployeeLinkRequests.Any(r => r.ArchiveItemId == i.Id && r.Status == ArchiveEmployeeLinkStatus.Pending)))
            .ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct);
        ViewBag.Waiting = await WaitingCountAsync(ct);
        return View(items);
    }

    /// <summary>The requests that wait for another person's decision, the oldest first.</summary>
    public async Task<IActionResult> Pending(int page, CancellationToken ct) =>
        View(await db.ArchiveEmployeeLinkRequests.AsNoTracking().Include(r => r.ArchiveItem).Where(r => r.Status == ArchiveEmployeeLinkStatus.Pending)
            .OrderBy(r => r.RequestedAt).ThenBy(r => r.Id).ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct));

    public async Task<IActionResult> Create(Guid archiveItemId, CancellationToken ct) =>
        await FormAsync(new ArchiveEmployeeLinkInput { ArchiveItemId = archiveItemId }, ct);

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ArchiveEmployeeLinkInput model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await FormAsync(model, ct);
        if (await links.RequestAsync(model.ArchiveItemId!.Value, model.EmployeeId!.Value, model.Reason, User.UserId(), ct) is { } refusal)
        {
            ModelState.Add(refusal);
            return await FormAsync(model, ct);
        }

        TempData["Success"] = "سُجّل طلب الربط، وهو بانتظار قرار شخص آخر.";
        return RedirectToAction(nameof(ArchiveItemsController.Details), "ArchiveItems", new { id = model.ArchiveItemId });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(Guid id, bool approve, string? note, CancellationToken ct)
    {
        if (!await db.ArchiveEmployeeLinkRequests.AnyAsync(r => r.Id == id, ct))
            return NotFound();
        var refusal = note?.Length > Records.Archive.Domain.Entities.ArchiveEmployeeLinkRequest.TextMaxLength
            ? "الملاحظة أطول من 1000 حرف"
            : await links.DecideAsync(id, approve, note, User.UserId(), ct);
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? (approve ? "رُبط العنصر بالموظف." : "رُفض طلب الربط.");
        return RedirectToAction(nameof(Pending));
    }

    private Task<int> WaitingCountAsync(CancellationToken ct) =>
        db.ArchiveEmployeeLinkRequests.CountAsync(r => r.Status == ArchiveEmployeeLinkStatus.Pending, ct);

    private async Task<IActionResult> FormAsync(ArchiveEmployeeLinkInput model, CancellationToken ct)
    {
        var item = await db.ArchiveItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == model.ArchiveItemId, ct);
        if (item is null)
            return NotFound();
        ViewBag.ArchiveItem = item;
        return View(nameof(Create), model);
    }
}
