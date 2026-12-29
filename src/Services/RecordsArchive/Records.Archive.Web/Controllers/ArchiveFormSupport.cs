using System.Security.Claims;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Web.Controllers;

/// <summary>PLAN-81 (P-10): what the archive's forms share.</summary>
internal static class ArchiveFormSupport
{
    public const string UploadElsewhereMessage =
        "رفع الملفات لمن يحمل صلاحية «مخزن الملفات». اطلب الرفع من زميل يحملها أو من مدير النظام.";

    public static Guid? UserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(value, out var id) ? id : null;
    }

    public static void Add(this ModelStateDictionary state, ArchiveFormRefusal refusal) => state.AddModelError(refusal.Field, refusal.Message);

    /// <summary>Every class of the agency: a class left out of the list could not be chosen.</summary>
    public static async Task<SelectList> ClassificationsAsync(ArchiveDbContext db, CancellationToken ct) =>
        new((await db.DocumentClassifications.AsNoTracking().OrderBy(c => c.NameAr).ThenBy(c => c.Code)
            .Select(c => new { c.Id, c.NameAr, c.Code }).ToListAsync(ct))
            .Select(c => new { c.Id, Text = $"{c.NameAr} ({c.Code})" }), "Id", "Text");

    /// <summary>The upload box is for who may upload (<c>FileStorage.Write</c>); no role is widened by the archive.</summary>
    public static async Task<bool> MayUploadAsync(this ControllerBase controller) =>
        (await controller.HttpContext.RequestServices.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(controller.User, HrManagementPolicies.FileStorageWrite)).Succeeded;

    /// <summary>
    /// PLAN-81 (P-12): the form's item: the picker with the item chosen so far, or — when the form was opened from an item's page — that item,
    /// fixed. False when the page names an item that is not there.
    /// </summary>
    public static async Task<bool> ItemFieldAsync(this Controller controller, ArchiveDbContext db, Guid? itemId, bool fromItem, CancellationToken ct)
    {
        var text = itemId is null
            ? null
            : await db.ArchiveItems.Where(i => i.Id == itemId).Select(i => i.ReferenceNumber + " — " + i.Title).FirstOrDefaultAsync(ct);
        controller.ViewBag.ArchiveItemId = text is null ? null : itemId;
        controller.ViewBag.ArchiveItemText = text;
        controller.ViewBag.FromItem = fromItem;
        return text is not null || !fromItem;
    }

    /// <summary>A form opened from an item's page returns there.</summary>
    public static IActionResult AfterCreate(this Controller controller, bool fromItem, Guid itemId, IActionResult otherwise) =>
        fromItem ? controller.RedirectToAction(nameof(ArchiveItemsController.Details), "ArchiveItems", new { id = itemId }) : otherwise;
}
