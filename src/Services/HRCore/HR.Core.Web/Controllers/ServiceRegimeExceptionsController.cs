using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Web.ViewModels;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>
/// The open exceptions of the service regime: who has none, and the conflicts of article 159. PLAN-82 (P-10): nobody sets a regime here; it is
/// proposed and decided by two people (<see cref="ServiceRegimeRequestsController"/>), and the exception stays open until the decision.
/// </summary>
[Authorize(Policy = HrManagementPolicies.HrCoreReadOnly)]
[OrgScoped(typeof(ServiceRegimeException))]
public class ServiceRegimeExceptionsController(
    HRCoreDbContext db, ServiceRegimeExceptionService exceptions, ILegislationRegisterProvider legislation) : Controller
{
    public async Task<IActionResult> Index(RegimeExceptionFilter filter, CancellationToken ct)
    {
        filter.NormalizePaging();
        // PLAN-52 (P0 finding): a restricted user lists his scope's exceptions only.
        var open = await db.ServiceRegimeExceptions.AsNoTracking()
            .Where(e => e.Status == ServiceRegimeExceptionStatus.Open).InOrgScopeAsync(HttpContext, db);
        if (filter.Kind is { } kind)
            open = open.Where(e => e.ExceptionType == kind);
        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.Trim();
            open = open.Where(e => e.Employee!.FullName.Contains(term));
        }

        if (filter.AwaitingProposal)
            open = open.Where(e => e.ExceptionType == ServiceRegimeExceptionType.UnclassifiedRegime
                && db.EmploymentRecords.Any(r => r.EmployeeId == e.EmployeeId && r.EndDate == null && r.LegalRegimeId == null)
                && !db.EmployeeRegimeClassificationRequests.Any(r => r.EmployeeId == e.EmployeeId && r.Status == RegimeRequestStatus.Pending));
        var page = await Rows(open.OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id)).ToPaginatedListAsync(filter.Page, filter.PageSize, ct);

        var sources = new Dictionary<string, string>();
        foreach (var id in page.Items.Select(r => r.Exception.LegalSourceId).OfType<string>().Distinct())
            sources[id] = await LegalSourceAsync(id, ct) ?? id;
        var requests = await db.EmployeeRegimeClassificationRequests.AsNoTracking().InOrgScopeAsync(HttpContext, db);
        return View(new RegimeExceptionListPage(filter, page, sources, await requests.CountAsync(r => r.Status == RegimeRequestStatus.Pending, ct)));
    }

    /// <summary>One exception, with what can be done about it.</summary>
    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var row = await Rows(db.ServiceRegimeExceptions.AsNoTracking().Where(e => e.Id == id && e.Status == ServiceRegimeExceptionStatus.Open))
            .FirstOrDefaultAsync(ct);
        if (row is null)
            return NotFound();
        return View(new RegimeExceptionPage(row, await LegalSourceAsync(row.Exception.LegalSourceId, ct), new SelectList(
            LegalDecisionRegisterProvider.ListAll().Select(d => new { d.DecisionId, Label = $"{d.DecisionId} — {d.OfficialSource}" }), "DecisionId", "Label")));
    }

    /// <summary>The decision and the note of a conflict of article 159. It changes no regime: that is a request.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public async Task<IActionResult> ResolveArticle159(Guid id, string legalDecisionId, string resolution, string? conflictNotes, CancellationToken ct) =>
        Answer(id, await exceptions.ResolveArticle159Async(id, legalDecisionId, resolution, ServerAssignedIdentity.ResolveActorEmployeeId(User), conflictNotes, ct),
            "سُجّل قرار المادة 159.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public async Task<IActionResult> Dismiss(Guid id, string resolution, CancellationToken ct) =>
        Answer(id, await exceptions.DismissAsync(id, resolution, ServerAssignedIdentity.ResolveActorEmployeeId(User), ct), "أُغلق الاستثناء.");

    private RedirectToActionResult Answer(Guid id, string? refusal, string done)
    {
        TempData[refusal is null ? "Success" : "Error"] = refusal ?? done;
        return refusal is null ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Details), new { id });
    }

    private IQueryable<RegimeExceptionRow> Rows(IQueryable<ServiceRegimeException> source) =>
        source.Include(e => e.Employee).Select(e => new RegimeExceptionRow(
            e,
            db.EmploymentRecords.Any(r => r.EmployeeId == e.EmployeeId && r.EndDate == null && r.LegalRegimeId == null),
            db.EmployeeRegimeClassificationRequests.Any(r => r.EmployeeId == e.EmployeeId && r.Status == RegimeRequestStatus.Pending)));

    private async Task<string?> LegalSourceAsync(string? id, CancellationToken ct) =>
        id is null ? null : (await legislation.GetByIdAsync(id, ct))?.DisplayLabel ?? id;
}
