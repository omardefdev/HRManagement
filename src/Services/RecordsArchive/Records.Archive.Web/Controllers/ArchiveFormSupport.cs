using System.Security.Claims;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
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

    public static async Task<SelectList> ItemsAsync(HttpContext http, ArchiveDbContext db, Guid? selected, CancellationToken ct)
    {
        var items = await (await db.ArchiveItems.AsNoTracking().InOrgScopeAsync(http, db)).OrderByDescending(i => i.Id == selected).ThenByDescending(i => i.CreatedAt)
            .Take(SearchFilterBase.LookupMaxPageSize).Select(i => new { i.Id, Text = i.ReferenceNumber + " — " + i.Title }).ToListAsync(ct);
        return new SelectList(items, "Id", "Text", selected);
    }
}
