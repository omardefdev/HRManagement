using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;
using Records.Archive.Web.Models;

namespace Records.Archive.Web.Controllers;

[OrgScopeCentralOnly("PLAN-81 (P-11): the classes of documents and their retention are the agency's, central")]
public class DocumentClassificationsController(ArchiveDbContext db) : Controller
{
    private const string CodeTakenMessage = "هذا الرمز مستعمل في تصنيف آخر.";

    public async Task<IActionResult> Index(int page, CancellationToken ct) =>
        View(await db.DocumentClassifications.AsNoTracking().OrderBy(x => x.Code).ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct));

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.DocumentClassifications.FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public IActionResult Create() => View(new DocumentClassificationInput());

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DocumentClassificationInput model, CancellationToken ct)
    {
        await RefuseTakenCodeAsync(model, null, ct);
        if (!ModelState.IsValid) return View(model);
        var classification = new DocumentClassification();
        model.ApplyTo(classification);
        db.DocumentClassifications.Add(classification);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "تم إضافة التصنيف";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var e = await db.DocumentClassifications.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (e is null) return NotFound();
        ViewBag.RecordId = id;
        return View(DocumentClassificationInput.From(e));
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, DocumentClassificationInput model, CancellationToken ct)
    {
        var e = await db.DocumentClassifications.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (e is null) return NotFound();
        await RefuseTakenCodeAsync(model, id, ct);
        if (!ModelState.IsValid)
        {
            ViewBag.RecordId = id;
            return View(model);
        }

        model.ApplyTo(e);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task RefuseTakenCodeAsync(DocumentClassificationInput model, Guid? self, CancellationToken ct)
    {
        var code = model.Code?.Trim();
        if (!string.IsNullOrEmpty(code) && await db.DocumentClassifications.AnyAsync(c => c.Code == code && c.Id != self, ct))
            ModelState.AddModelError(nameof(model.Code), CodeTakenMessage);
    }
}

[OrgScoped(typeof(LoanRecord))]
public class LoanRecordsController(ArchiveDbContext db, ArchiveLoans loans) : Controller
{
    public async Task<IActionResult> Index(int page, CancellationToken ct) =>
        View(await (await db.LoanRecords.AsNoTracking().InOrgScopeAsync(HttpContext, db)).Include(l => l.ArchiveItem).OrderByDescending(x => x.LoanDate).ThenBy(x => x.Id).ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct));

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.LoanRecords.Include(l => l.ArchiveItem).FirstOrDefaultAsync(l => l.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public Task<IActionResult> Create(Guid? archiveItemId, CancellationToken ct) =>
        FormAsync(new LoanCreateInput { ArchiveItemId = archiveItemId, LoanDate = DateTime.UtcNow.Date, DueDate = DateTime.UtcNow.Date.AddDays(14) }, archiveItemId is not null, ct);

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LoanCreateInput model, bool fromItem, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await FormAsync(model, fromItem, ct);
        var (_, refusal) = await loans.LendAsync(model.ArchiveItemId!.Value, model.Borrower, model.LoanDate!.Value, model.DueDate!.Value, ct);
        if (refusal is not null)
        {
            ModelState.Add(refusal);
            return await FormAsync(model, fromItem, ct);
        }

        TempData["Success"] = "تم تسجيل الإعارة";
        return this.AfterCreate(fromItem, model.ArchiveItemId.Value, RedirectToAction(nameof(Index)));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        return e is null ? NotFound() : EditForm(e, LoanEditInput.From(e));
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, LoanEditInput model, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        if (e is null) return NotFound();
        if (!ModelState.IsValid)
            return EditForm(e, model);
        if (await loans.EditAsync(e, model.Borrower!, model.LoanDate!.Value, model.DueDate!.Value, model.ReturnedDate, ct) is { } refusal)
        {
            ModelState.Add(refusal);
            return EditForm(e, model);
        }

        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> OverdueLoanCheck()
    {
        // PLAN-81 (P-11): a branch user marks the loans he sees, no others.
        var overdue = await (await db.LoanRecords.InOrgScopeAsync(HttpContext, db))
            .Where(l => l.ReturnedDate == null && l.DueDate < DateTime.UtcNow && l.Status != LoanStatus.Overdue)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        foreach (var l in overdue) l.Status = LoanStatus.Overdue;
        if (overdue.Count > 0) await db.SaveChangesAsync();
        TempData["Success"] = $"تم تحديث {overdue.Count} إعارة متأخرة";
        return RedirectToAction(nameof(Index));
    }

    private Task<LoanRecord?> FindAsync(Guid id, CancellationToken ct) =>
        db.LoanRecords.Include(l => l.ArchiveItem).FirstOrDefaultAsync(l => l.Id == id, ct);

    private async Task<IActionResult> FormAsync(LoanCreateInput model, bool fromItem, CancellationToken ct)
    {
        if (!await this.ItemFieldAsync(db, model.ArchiveItemId, fromItem, ct))
            return NotFound();
        return View(nameof(Create), model);
    }

    private IActionResult EditForm(LoanRecord loan, LoanEditInput model)
    {
        ViewBag.RecordId = loan.Id;
        ViewBag.ArchiveItem = loan.ArchiveItem;
        return View(nameof(Edit), model);
    }
}

[OrgScoped(typeof(PhysicalFileRecord))]
public class PhysicalFileRecordsController(ArchiveDbContext db) : Controller
{
    public async Task<IActionResult> Index(int page, CancellationToken ct) =>
        View(await (await db.PhysicalFileRecords.AsNoTracking().InOrgScopeAsync(HttpContext, db)).Include(p => p.ArchiveItem).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct));

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.PhysicalFileRecords.Include(p => p.ArchiveItem).FirstOrDefaultAsync(p => p.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public Task<IActionResult> Create(Guid? archiveItemId, CancellationToken ct) =>
        FormAsync(new PhysicalFileCreateInput { ArchiveItemId = archiveItemId }, archiveItemId is not null, ct);

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PhysicalFileCreateInput model, bool fromItem, CancellationToken ct)
    {
        if (ModelState.IsValid && !await db.ArchiveItems.AnyAsync(i => i.Id == model.ArchiveItemId, ct))
            ModelState.AddModelError(nameof(model.ArchiveItemId), "عنصر الأرشيف مطلوب");
        if (!ModelState.IsValid)
            return await FormAsync(model, fromItem, ct);
        var file = new PhysicalFileRecord { ArchiveItemId = model.ArchiveItemId!.Value };
        model.ApplyTo(file);
        db.PhysicalFileRecords.Add(file);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "تم تسجيل الملف الورقي";
        return this.AfterCreate(fromItem, model.ArchiveItemId.Value, RedirectToAction(nameof(Index)));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        return e is null ? NotFound() : EditForm(e, PhysicalFileInput.From(e));
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, PhysicalFileInput model, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        if (e is null) return NotFound();
        if (!ModelState.IsValid)
            return EditForm(e, model);
        model.ApplyTo(e);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<PhysicalFileRecord?> FindAsync(Guid id, CancellationToken ct) =>
        db.PhysicalFileRecords.Include(p => p.ArchiveItem).FirstOrDefaultAsync(p => p.Id == id, ct);

    private async Task<IActionResult> FormAsync(PhysicalFileCreateInput model, bool fromItem, CancellationToken ct)
    {
        if (!await this.ItemFieldAsync(db, model.ArchiveItemId, fromItem, ct))
            return NotFound();
        return View(nameof(Create), model);
    }

    private IActionResult EditForm(PhysicalFileRecord file, PhysicalFileInput model)
    {
        ViewBag.RecordId = file.Id;
        ViewBag.ArchiveItem = file.ArchiveItem;
        return View(nameof(Edit), model);
    }
}

[OrgScoped(typeof(DigitalFileRecord))]
public class DigitalFileRecordsController(ArchiveDbContext db, ArchiveDigitalFiles files) : Controller
{
    public async Task<IActionResult> Index(int page, CancellationToken ct) =>
        View(await (await db.DigitalFileRecords.AsNoTracking().InOrgScopeAsync(HttpContext, db)).Include(d => d.ArchiveItem).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct));

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.DigitalFileRecords.Include(d => d.ArchiveItem).FirstOrDefaultAsync(d => d.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public Task<IActionResult> Create(Guid? archiveItemId, CancellationToken ct) =>
        FormAsync(new DigitalFileCreateInput { ArchiveItemId = archiveItemId }, archiveItemId is not null, ct);

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DigitalFileCreateInput model, bool fromItem, CancellationToken ct)
    {
        await RefuseWithoutUploadAsync();
        if (!ModelState.IsValid)
            return await FormAsync(model, fromItem, ct);
        var (file, refusal) = await files.AddAsync(model.ArchiveItemId!.Value, model.FileId, User.UserId(), ct);
        if (refusal is not null)
        {
            ModelState.Add(refusal);
            return await FormAsync(model, fromItem, ct);
        }

        TempData["Success"] = file!.Checksum is null
            ? "تم تسجيل الملف الرقمي. تُسجَّل البصمة بعد اكتمال الفحص."
            : "تم تسجيل الملف الرقمي وبصمته.";
        return this.AfterCreate(fromItem, file.ArchiveItemId, RedirectToAction(nameof(Details), new { id = file.Id }));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        return e is null ? NotFound() : await EditFormAsync(e, new DigitalFileInput { FileId = e.FileId });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, DigitalFileInput model, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        if (e is null) return NotFound();
        await RefuseWithoutUploadAsync();
        if (!ModelState.IsValid)
            return await EditFormAsync(e, model);
        if (await files.ReplaceAsync(e, model.FileId, User.UserId(), ct) is { } refusal)
        {
            ModelState.Add(refusal);
            return await EditFormAsync(e, model);
        }

        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        if (e is null) return NotFound();
        await files.RemoveAsync(e, User.UserId(), ct);
        TempData["Success"] = "أُزيل الملف الرقمي من العنصر";
        return RedirectToAction(nameof(ArchiveItemsController.Details), "ArchiveItems", new { id = e.ArchiveItemId });
    }

    /// <summary>The form shows no upload box to who may not upload; a post without the box is refused with the same words.</summary>
    private async Task RefuseWithoutUploadAsync()
    {
        if (!await this.MayUploadAsync())
            ModelState.AddModelError(nameof(DigitalFileInput.FileId), ArchiveFormSupport.UploadElsewhereMessage);
    }

    private Task<DigitalFileRecord?> FindAsync(Guid id, CancellationToken ct) =>
        db.DigitalFileRecords.Include(d => d.ArchiveItem).FirstOrDefaultAsync(d => d.Id == id, ct);

    private async Task<IActionResult> FormAsync(DigitalFileCreateInput model, bool fromItem, CancellationToken ct)
    {
        ViewBag.MayUpload = await this.MayUploadAsync();
        if (!await this.ItemFieldAsync(db, model.ArchiveItemId, fromItem, ct))
            return NotFound();
        return View(nameof(Create), model);
    }

    private async Task<IActionResult> EditFormAsync(DigitalFileRecord file, DigitalFileInput model)
    {
        ViewBag.MayUpload = await this.MayUploadAsync();
        ViewBag.RecordId = file.Id;
        ViewBag.ArchiveItem = file.ArchiveItem;
        return View(nameof(Edit), model);
    }
}

[OrgScoped(typeof(ArchiveIndexEntry))]
public class ArchiveIndexEntriesController(ArchiveDbContext db) : Controller
{
    public async Task<IActionResult> Index(int page, CancellationToken ct) =>
        View(await (await db.ArchiveIndexEntries.AsNoTracking().InOrgScopeAsync(HttpContext, db)).Include(a => a.ArchiveItem).OrderBy(x => x.ArchiveItemId).ThenBy(x => x.Id).ToPaginatedListAsync(page, SearchFilterBase.DefaultPageSize, ct));

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.ArchiveIndexEntries.Include(a => a.ArchiveItem).FirstOrDefaultAsync(a => a.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public Task<IActionResult> Create(Guid? archiveItemId, CancellationToken ct) =>
        FormAsync(new ArchiveIndexEntryCreateInput { ArchiveItemId = archiveItemId }, archiveItemId is not null, ct);

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ArchiveIndexEntryCreateInput model, bool fromItem, CancellationToken ct)
    {
        if (ModelState.IsValid && !await db.ArchiveItems.AnyAsync(i => i.Id == model.ArchiveItemId, ct))
            ModelState.AddModelError(nameof(model.ArchiveItemId), "عنصر الأرشيف مطلوب");
        if (!ModelState.IsValid)
            return await FormAsync(model, fromItem, ct);
        var entry = new ArchiveIndexEntry { ArchiveItemId = model.ArchiveItemId!.Value };
        model.ApplyTo(entry);
        db.ArchiveIndexEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "تم إضافة الفهرس";
        return this.AfterCreate(fromItem, model.ArchiveItemId.Value, RedirectToAction(nameof(Index)));
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        return e is null ? NotFound() : EditForm(e, ArchiveIndexEntryInput.From(e));
    }

    [Authorize(Policy = HrManagementPolicies.RecordsArchiveWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ArchiveIndexEntryInput model, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        if (e is null) return NotFound();
        if (!ModelState.IsValid)
            return EditForm(e, model);
        model.ApplyTo(e);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<ArchiveIndexEntry?> FindAsync(Guid id, CancellationToken ct) =>
        db.ArchiveIndexEntries.Include(a => a.ArchiveItem).FirstOrDefaultAsync(a => a.Id == id, ct);

    private async Task<IActionResult> FormAsync(ArchiveIndexEntryCreateInput model, bool fromItem, CancellationToken ct)
    {
        if (!await this.ItemFieldAsync(db, model.ArchiveItemId, fromItem, ct))
            return NotFound();
        return View(nameof(Create), model);
    }

    private IActionResult EditForm(ArchiveIndexEntry entry, ArchiveIndexEntryInput model)
    {
        ViewBag.RecordId = entry.Id;
        ViewBag.ArchiveItem = entry.ArchiveItem;
        return View(nameof(Edit), model);
    }
}
