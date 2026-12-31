using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Services;
using Compliance.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Compliance.Web.Controllers;

/// <summary>
/// PLAN-76 (P-4, P-5, G-ER-04): the governed catalogue of sanctions per agency and service regime. Compliance edits a draft
/// (<c>Compliance.Write</c>) and reviews it (<c>Compliance.Approve</c>); the disciplinary authority certifies it (its own policy, reached by
/// named paths: the version's details, its certification and its publication); the reviewer or the certifier publishes it through the
/// certification gate. Three different people, judged by the service whatever the page showed. A lab version says what it is. The class
/// override lets the authority reach the details (<see cref="HrManagementPolicies.ComplianceCatalogAccess"/>); the list keeps the module's
/// policy, and every write names its own.
/// </summary>
[ModulePolicyOverride(HrManagementPolicies.ComplianceCatalogAccess)]
[OrgScopeCentralOnly("PLAN-76: the catalogue of sanctions is the agency's, kept centrally")]
public class DisciplinaryCatalogController(
    ComplianceDbContext db,
    DisciplinaryCatalogService catalog,
    Compliance.Infrastructure.Legal.ILegislationRegister register,
    Compliance.Infrastructure.Legal.DisciplinaryLegalSourceValidator legalSources,
    IAuthorizationService authorization) : Controller
{
    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var raw = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    /// <summary>The agency's versions, by regime (the newest first), and a new draft's form: the module's users only.</summary>
    [Authorize(Policy = HrManagementPolicies.ModuleCompliance)]
    public async Task<IActionResult> Index(string? regime)
    {
        var query = db.DisciplinaryCatalogVersions.AsNoTracking().Include(v => v.Types).AsQueryable();
        if (!string.IsNullOrWhiteSpace(regime))
            query = query.Where(v => v.LegalRegimeId == regime);
        var versions = await query.OrderBy(v => v.LegalRegimeId).ThenByDescending(v => v.Number).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.Regimes = ServiceRegimeListRules.Regimes();
        ViewBag.Regime = regime;
        return View(versions);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var version = await db.DisciplinaryCatalogVersions.AsNoTracking().Include(v => v.Types).FirstOrDefaultAsync(v => v.Id == id);
        if (version is null) return NotFound();
        ViewBag.CanEdit = (await authorization.AuthorizeAsync(User, HrManagementPolicies.ComplianceWrite)).Succeeded;
        ViewBag.CanReview = (await authorization.AuthorizeAsync(User, HrManagementPolicies.ComplianceApprove)).Succeeded;
        ViewBag.CanCertify = (await authorization.AuthorizeAsync(User, HrManagementPolicies.ComplianceCatalogCertify)).Succeeded;
        ViewBag.CanPublish = (await authorization.AuthorizeAsync(User, HrManagementPolicies.ComplianceCatalogPublish)).Succeeded;
        ViewBag.RegimeName = ServiceRegimeListRules.NameOf(version.LegalRegimeId);
        ViewBag.SourceTitles = version.Types.Select(t => t.LegalSourceId).Distinct()
            .ToDictionary(s => s, s => register.Find(s)?.TitleAr ?? s);
        // PLAN-85 (P-7): the two lists of the type's form: what is offered is what the entry accepts.
        ViewBag.LegalSources = legalSources.ActiveSources().Select(s => new SelectListItem($"{s.TitleAr} ({s.LegalSourceId})", s.LegalSourceId)).ToList();
        ViewBag.Exceptions = legalSources.ActiveExceptions(catalog.Today())
            .Select(e => new SelectListItem($"{e.Title ?? e.ExceptionId} — حتى {e.ExpiresOn}", e.ExceptionId)).ToList();
        return View(version);
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CatalogDraftInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = FirstError() ?? "تعذّر إنشاء المسودة";
            return RedirectToAction(nameof(Index));
        }

        var result = await catalog.CreateDraftAsync(input.LegalRegimeId, input.MonthlyDeductionCapPercent, ParseUserId(User), HttpContext.RequestAborted);
        if (!result.Success)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "أُنشئت مسودة سلّم العقوبات.";
        return RedirectToAction(nameof(Details), new { id = result.Id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateCap(Guid id, CatalogCapInput input)
    {
        var result = ModelState.IsValid
            ? await catalog.UpdateCapAsync(id, input.MonthlyDeductionCapPercent, ParseUserId(User), HttpContext.RequestAborted)
            : CatalogResult.Refused(FirstError() ?? "سقف الحسم غير صالح");
        return Back(id, result, "عُدّل سقف الحسم الشهري؛ عادت النسخة مسودة.");
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddType(Guid id, SanctionTypeInput input)
    {
        var result = ModelState.IsValid
            ? await catalog.AddTypeAsync(id, ToRequest(input), ParseUserId(User), HttpContext.RequestAborted)
            : CatalogResult.Refused(FirstError() ?? "نوع العقوبة غير صالح");
        return Back(id, result, "أُضيف نوع العقوبة؛ النسخة مسودة.");
    }

    /// <summary><paramref name="id"/> is the type's.</summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditType(Guid id, SanctionTypeInput input)
    {
        var versionId = await VersionOfTypeAsync(id);
        if (versionId is null) return NotFound();
        var result = ModelState.IsValid
            ? await catalog.EditTypeAsync(id, ToRequest(input), ParseUserId(User), HttpContext.RequestAborted)
            : CatalogResult.Refused(FirstError() ?? "نوع العقوبة غير صالح");
        return Back(versionId.Value, result, "عُدّل نوع العقوبة؛ عادت النسخة مسودة.");
    }

    /// <summary><paramref name="id"/> is the type's.</summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveType(Guid id)
    {
        var versionId = await VersionOfTypeAsync(id);
        if (versionId is null) return NotFound();
        var result = await catalog.RemoveTypeAsync(id, ParseUserId(User), HttpContext.RequestAborted);
        return Back(versionId.Value, result, "حُذف نوع العقوبة من المسودة.");
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(Guid id) =>
        Back(id, await catalog.ReviewAsync(id, ParseUserId(User), HttpContext.RequestAborted), "رُوجع السلّم؛ ينتظر المصادقة من شخص ثالث.");

    [Authorize(Policy = HrManagementPolicies.ComplianceCatalogCertify)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Certify(Guid id) =>
        Back(id, await catalog.CertifyAsync(id, ParseUserId(User), HttpContext.RequestAborted), "صودق على السلّم؛ ينشره من راجعه أو من صادق عليه.");

    [Authorize(Policy = HrManagementPolicies.ComplianceCatalogPublish)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid id) =>
        Back(id, await catalog.PublishAsync(id, ParseUserId(User), HttpContext.RequestAborted), "نُشر السلّم وحلّ محل النسخة السابقة لنظام الخدمة.");

    private Task<Guid?> VersionOfTypeAsync(Guid typeId) =>
        db.DisciplinarySanctionTypes.AsNoTracking().Where(t => t.Id == typeId).Select(t => (Guid?)t.CatalogVersionId).FirstOrDefaultAsync();

    private IActionResult Back(Guid versionId, CatalogResult result, string success)
    {
        if (result.Success)
            TempData["Success"] = success;
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id = versionId });
    }

    private static SanctionTypeRequest ToRequest(SanctionTypeInput input) => new(
        input.Code, input.Rank, input.NameAr, input.Category, input.LegalSourceId, input.Article, input.Str002ExceptionId,
        input.DeductionPercent, input.DeductionMonths, input.SuspensionDays, input.SuspensionPayPercent,
        input.PromotionBlockMonths, input.RaiseBlockMonths, input.ErasureMonths);

    private string? FirstError() =>
        ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
}
