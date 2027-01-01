using Microsoft.AspNetCore.Authorization;
using IDCard.Domain.Entities;
using IDCard.Infrastructure.Data;
using IDCard.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace IDCard.Web.Controllers;

public class AccessPermissionsController(IDCardDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.AccessPermissions.AsNoTracking().Include(a => a.IssuedCard).OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.AccessPermissions.Include(a => a.IssuedCard).FirstOrDefaultAsync(a => a.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public IActionResult Create() => View(new AccessPermissionInput());

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AccessPermissionInput model)
    {
        await CheckCardAsync(model, stored: null);
        if (!ModelState.IsValid) return View(model);
        var permission = new AccessPermission();
        model.ApplyTo(permission);
        db.AccessPermissions.Add(permission);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تسجيل صلاحية الدخول";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await db.AccessPermissions.AsNoTracking().Include(a => a.IssuedCard).FirstOrDefaultAsync(a => a.Id == id);
        if (e is null) return NotFound();
        ViewBag.CardText = CardText(e.IssuedCard);
        return View(AccessPermissionInput.From(e));
    }

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, AccessPermissionInput model)
    {
        if (id != model.Id) return NotFound();
        var e = await db.AccessPermissions.FindAsync(id);
        if (e is null) return NotFound();
        await CheckCardAsync(model, e.IssuedCardId);
        if (!ModelState.IsValid) return View(model);
        model.ApplyTo(e);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-85 (P-10): a permission is written for a card in use; the card a permission already names passes while nobody changes it. For a
    /// form that comes back, the card's holder is read again: the page does not post him.
    /// </summary>
    private async Task CheckCardAsync(AccessPermissionInput model, Guid? stored)
    {
        if (model.IssuedCardId is not { } cardId) return;
        var card = await db.IssuedCards.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cardId);
        if (cardId != stored && !await IssuedCardLookupController.Usable(db.IssuedCards.AsNoTracking()).AnyAsync(c => c.Id == cardId))
            ModelState.AddModelError(nameof(model.IssuedCardId), "البطاقة: ليست بطاقة سارية. اختر من بطاقات الموظف.");
        model.HolderId = card?.EmployeeId;
        ViewBag.CardText = CardText(card);
    }

    private static string? CardText(IssuedCard? card) =>
        card is null ? null : $"{card.SerialNumber} — {IssuedCardLookupController.Description(card)}";

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var e = await db.AccessPermissions.FindAsync(id);
        if (e is null) return NotFound();
        db.AccessPermissions.Remove(e);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }
}

public class OfficialSealRecordsController(IDCardDbContext db, IFileReferenceClient fileRefs) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.OfficialSealRecords.AsNoTracking().OrderBy(x => x.Name).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.OfficialSealRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public IActionResult Create() => View(new OfficialSealRecord());

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(OfficialSealRecord model)
    {
        if (!ModelState.IsValid) return View(model);
        model.IssuedBy = ServerAssignedIdentity.ResolveActorName(User);
        db.OfficialSealRecords.Add(model);
        await db.SaveChangesAsync();
        if (model.SealFileId.HasValue)
        {
            await fileRefs.RegisterReferenceAsync(
                model.SealFileId.Value,
                FileReferenceClientExtensions.BuildHolderKey(
                    HrFileServices.IdCard, nameof(OfficialSealRecord), model.Id, nameof(OfficialSealRecord.SealFileId)));
        }
        TempData["Success"] = "تم تسجيل الختم";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await db.OfficialSealRecords.FindAsync(id);
        if (e is null) return NotFound();
        return View(e);
    }

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, OfficialSealRecord model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View(model);
        var e = await db.OfficialSealRecords.FindAsync(id);
        if (e is null) return NotFound();
        var oldFileId = e.SealFileId;
        e.Name = model.Name;
        e.SealFileId = model.SealFileId;
        e.ValidFrom = model.ValidFrom;
        e.ValidTo = model.ValidTo;
        await EntityFileReferenceHelper.ApplyFileIdChangeAsync(
            fileRefs,
            HrFileServices.IdCard,
            nameof(OfficialSealRecord),
            e.Id,
            nameof(OfficialSealRecord.SealFileId),
            oldFileId,
            model.SealFileId);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var e = await db.OfficialSealRecords.FindAsync(id);
        if (e is null) return NotFound();
        await EntityFileReferenceHelper.ReleaseEntityFileAsync(
            fileRefs,
            HrFileServices.IdCard,
            nameof(OfficialSealRecord),
            e.Id,
            nameof(OfficialSealRecord.SealFileId),
            e.SealFileId);
        db.OfficialSealRecords.Remove(e);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }
}

public class CardPermissionSetsController(IDCardDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.CardPermissionSets.AsNoTracking().OrderBy(x => x.Name).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var e = await db.CardPermissionSets.FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        return View(e);
    }

    public IActionResult Create() => View(new CardPermissionSet());

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CardPermissionSet model)
    {
        if (!ModelState.IsValid) return View(model);
        db.CardPermissionSets.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إضافة مجموعة الصلاحيات";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await db.CardPermissionSets.FindAsync(id);
        if (e is null) return NotFound();
        return View(e);
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, CardPermissionSet model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View(model);
        var e = await db.CardPermissionSets.FindAsync(id);
        if (e is null) return NotFound();
        e.Name = model.Name;
        e.Permissions = model.Permissions;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.IdCardWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var e = await db.CardPermissionSets.FindAsync(id);
        if (e is null) return NotFound();
        db.CardPermissionSets.Remove(e);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }
}
