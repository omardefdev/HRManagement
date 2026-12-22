using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Services;
using Compliance.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Compliance.Web.Controllers;

/// <summary>One appeal row of the authority's list: the decision, and the appeal if recorded (an old pending one has none yet).</summary>
public sealed record DisciplinaryAppealRow(DisciplinaryAction Decision, DisciplinaryAppeal? Appeal);

/// <summary>PLAN-76 (P-6): a lighter type a typed decision may be modified to.</summary>
public sealed record DisciplinarySanctionTypeOption(Guid Id, string NameAr);

/// <summary>
/// PLAN-75 (P-8, G-ER-07): the final authority's pages — the appeals that wait for a decision, their details (the decision and its type,
/// the inquiry's conclusion, the notification, the grounds), and the decision itself, by a holder of <c>er-decision-authority</c> who took
/// no part in the decision. Pages are keyed by the decision's id. The class override lets the authority reach the list and the details
/// (<see cref="HrManagementPolicies.ComplianceAppealAccess"/>) without <c>Module.Compliance</c>; the decision names its own policy.
/// </summary>
[ModulePolicyOverride(HrManagementPolicies.ComplianceAppealAccess)]
[OrgScopeCentralOnly("PLAN-75: an appeal is decided centrally in the agency by its final disciplinary authority")]
public class DisciplinaryAppealsController(
    ComplianceDbContext db,
    DisciplinaryDecisionService decisions,
    IHrCoreLookupClient hrCoreLookup,
    ILogger<DisciplinaryAppealsController> logger) : Controller
{
    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var raw = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    /// <summary>The appeals waiting for a decision: recorded and undecided, and those pending under PLAN-46's flag before PLAN-75.</summary>
    public async Task<IActionResult> Index()
    {
        var waiting = await db.DisciplinaryAppeals.AsNoTracking()
            .Where(a => a.DecidedAt == null)
            .OrderBy(a => a.RecordedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        var ids = waiting.Select(a => a.DisciplinaryActionId).ToList();
        var decisionsById = await db.DisciplinaryActions.AsNoTracking().Where(d => ids.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
        var rows = waiting.Where(a => decisionsById.ContainsKey(a.DisciplinaryActionId))
            .Select(a => new DisciplinaryAppealRow(decisionsById[a.DisciplinaryActionId], a))
            .ToList();

        var appealed = db.DisciplinaryAppeals.Select(a => a.DisciplinaryActionId);
        var old = await db.DisciplinaryActions.AsNoTracking()
            .Where(d => d.DecisionState == DisciplinaryDecisionState.None && d.ApprovalStatus == DisciplinaryApprovalStatus.Approved
                && d.AppealStatus == AppealStatus.Pending && !appealed.Contains(d.Id))
            .OrderBy(d => d.IssuedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        rows.AddRange(old.Select(d => new DisciplinaryAppealRow(d, null)));

        ViewBag.EmployeeNames = await NamesAsync(rows.Select(r => r.Decision.EmployeeId));
        return View(rows);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var decision = await db.DisciplinaryActions.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
        if (decision is null) return NotFound();
        var appeal = await db.DisciplinaryAppeals.AsNoTracking().FirstOrDefaultAsync(a => a.DisciplinaryActionId == id);
        if (appeal is null && !DisciplinaryDecisionService.IsOldPendingAppeal(decision)) return NotFound();

        ViewBag.Appeal = appeal;
        ViewBag.Inquiry = decision.InquiryId is Guid inquiryId
            ? await db.DisciplinaryInquiries.AsNoTracking().FirstOrDefaultAsync(i => i.Id == inquiryId)
            : null;
        ViewBag.EmployeeName = (await NamesAsync([decision.EmployeeId])).GetValueOrDefault(decision.EmployeeId, "غير متاح");
        var (participants, verified) = await decisions.ParticipantsAsync(decision);
        var waiting = appeal is null || appeal.DecidedAt is null;
        var investigatorEmployee = ViewBag.Inquiry is DisciplinaryInquiry inquiry ? inquiry.InvestigatorEmployeeId : Guid.Empty;
        var participant = DisciplinaryDecisionRules.CheckAppealDecider(ParseUserId(User), participants) is not null
            || (HrOrgScopeVisibility.GetEmployeeId(User) is Guid mine && mine == investigatorEmployee);
        ViewBag.CanDecide = waiting && verified && User.IsInRole(HrManagementRoles.ErDecisionAuthority) && !participant;
        // PLAN-76 (P-6): a typed decision is modified to a lower rank of its own frozen version.
        var snapshot = SanctionEffectSnapshot.FromJson(decision.EffectSnapshotJson);
        ViewBag.Snapshot = snapshot;
        ViewBag.Lighter = snapshot is null
            ? new List<DisciplinarySanctionTypeOption>()
            : await db.DisciplinarySanctionTypes.AsNoTracking()
                .Where(t => t.CatalogVersionId == snapshot.VersionId && t.Rank < snapshot.Rank)
                .OrderBy(t => t.Rank)
                .Select(t => new DisciplinarySanctionTypeOption(t.Id, t.NameAr))
                .ToListAsync();
        ViewBag.IsParticipant = waiting && participant;
        return View(decision);
    }

    /// <summary>
    /// The appeal's decision: upheld, modified to a lighter type, or revoked, with its reasoning — never by anyone who took part in the
    /// decision (the service's rule, whatever the page showed).
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceAppealDecide)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(Guid id, DisciplinaryAppealDecisionInput input)
    {
        if (!await db.DisciplinaryActions.AnyAsync(d => d.Id == id)) return NotFound();
        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault()
                ?? DisciplinaryDecisionRules.ReasoningMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await decisions.DecideAppealAsync(id,
            new DisciplinaryAppealDecisionRequest(input.Outcome, input.SubstituteType, input.Reasoning, input.SubstituteSanctionTypeId), ParseUserId(User),
            HrOrgScopeVisibility.GetEmployeeId(User), HttpContext.RequestAborted);
        if (result.Success)
            TempData["Success"] = "صدر قرار الاستئناف.";
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid> ids)
    {
        var result = ids.Where(i => i != Guid.Empty).Distinct().ToDictionary(i => i, _ => "غير متاح");
        if (result.Count == 0)
            return result;
        try
        {
            foreach (var row in await hrCoreLookup.GetEmployeesByIdsAsync(result.Keys.ToList()))
                result[row.Id] = row.Label;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Employee name lookup failed for disciplinary appeals.");
        }

        return result;
    }
}
