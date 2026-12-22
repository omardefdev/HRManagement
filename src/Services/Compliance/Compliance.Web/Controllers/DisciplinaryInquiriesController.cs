using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Web.Models;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Compliance.Web.Controllers;

/// <summary>
/// PLAN-75 (P-4, P-5, G-ER-01): the inquiry before a disciplinary decision. Compliance opens it and assigns an investigator (an employee,
/// never the subject); the investigator alone closes it, with the record of the hearing or of the written waiver (a file File.Storage
/// accepts for this inquiry) and a conclusion. The class override lets the investigator reach the list, the details and the close
/// (<see cref="HrManagementPolicies.ComplianceInquiryAccess"/>) without <c>Module.Compliance</c>; every write names its own policy.
/// An investigator sees the inquiries assigned to his employee only.
/// </summary>
[ModulePolicyOverride(HrManagementPolicies.ComplianceInquiryAccess)]
[OrgScopeCentralOnly("PLAN-75: discipline is decided centrally in the agency; the investigator's reach is his own inquiries, by his employee")]
public class DisciplinaryInquiriesController(
    ComplianceDbContext db,
    IFileReferenceClient fileRefs,
    IHrCoreLookupClient hrCoreLookup,
    ILogger<DisciplinaryInquiriesController> logger) : Controller
{
    public const string RefusedFileMessage = "رفض مخزن الملفات المحضر: ارفعه أولاً ثم أعد المحاولة (FILE-002).";

    private bool IsModuleUser => User.IsInRole(HrManagementRoles.Admin) || User.IsInRole(HrManagementRoles.Compliance);

    private Guid? CallerEmployeeId => HrOrgScopeVisibility.GetEmployeeId(User);

    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var raw = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    /// <summary>The module's users see the agency's inquiries; an investigator those assigned to his employee (none without one).</summary>
    private IQueryable<DisciplinaryInquiry> Visible()
    {
        var query = db.DisciplinaryInquiries.AsNoTracking();
        if (IsModuleUser)
            return query;
        var mine = CallerEmployeeId ?? Guid.Empty;
        return query.Where(i => mine != Guid.Empty && i.InvestigatorEmployeeId == mine);
    }

    public async Task<IActionResult> Index()
    {
        var items = await Visible()
            .OrderBy(i => i.Status)
            .ThenByDescending(i => i.AssignedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        ViewBag.EmployeeNames = await NamesAsync(items.SelectMany(i => new[] { i.EmployeeId, i.InvestigatorEmployeeId }));
        ViewBag.IsModuleUser = IsModuleUser;
        return View(items);
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var inquiry = await Visible().FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return NotFound();

        ViewBag.EmployeeNames = await NamesAsync([inquiry.EmployeeId, inquiry.InvestigatorEmployeeId]);
        ViewBag.IsModuleUser = IsModuleUser;
        ViewBag.CanClose = User.IsInRole(HrManagementRoles.ErInvestigator)
            && DisciplinaryInquiryRules.CheckCloser(inquiry, CallerEmployeeId) is null;
        ViewBag.DecisionId = IsModuleUser
            ? await db.DisciplinaryActions.AsNoTracking().Where(a => a.InquiryId == id).Select(a => (Guid?)a.Id).FirstOrDefaultAsync()
            : null;
        return View(inquiry);
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    public IActionResult Create(Guid? complaintId)
    {
        LoadComplaints();
        return View(new DisciplinaryInquiryInput { ComplaintId = complaintId });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DisciplinaryInquiryInput input)
    {
        var error = ModelState.IsValid
            ? DisciplinaryInquiryRules.CheckAssignment(input.EmployeeId ?? Guid.Empty, input.InvestigatorEmployeeId ?? Guid.Empty)
            : null;
        if (error is not null)
            ModelState.AddModelError(string.Empty, error);
        if (input.ComplaintId is Guid complaintId && !await db.Complaints.AnyAsync(c => c.Id == complaintId && !c.IsCancelled))
            ModelState.AddModelError(nameof(input.ComplaintId), "الشكوى غير موجودة أو ملغاة.");
        if (ModelState.IsValid && await UnknownEmployeesAsync(input.EmployeeId!.Value, input.InvestigatorEmployeeId!.Value) is { } unknown)
            ModelState.AddModelError(string.Empty, unknown);
        if (!ModelState.IsValid)
        {
            LoadComplaints();
            return View(input);
        }

        var inquiry = new DisciplinaryInquiry
        {
            EmployeeId = input.EmployeeId!.Value,
            Subject = input.Subject!.Trim(),
            InvestigatorEmployeeId = input.InvestigatorEmployeeId!.Value,
            ComplaintId = input.ComplaintId,
            AssignedBy = ParseUserId(User),
            AssignedAt = DateTime.UtcNow,
            Status = DisciplinaryInquiryStatus.Open
        };
        db.DisciplinaryInquiries.Add(inquiry);
        await db.SaveChangesAsync();
        TempData["Success"] = "فُتح التحقيق وكُلّف المحقق: يُغلقه المحقق وحده بمحضر سماع الأقوال أو التنازل.";
        return RedirectToAction(nameof(Details), new { id = inquiry.Id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(Guid id, DisciplinaryInquiryAssignInput input)
    {
        var inquiry = await db.DisciplinaryInquiries.FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return NotFound();

        var error = inquiry.Status != DisciplinaryInquiryStatus.Open
            ? DisciplinaryInquiryRules.NotOpenMessage
            : DisciplinaryInquiryRules.CheckAssignment(inquiry.EmployeeId, input.InvestigatorEmployeeId ?? Guid.Empty)
              ?? await UnknownEmployeesAsync(inquiry.EmployeeId, input.InvestigatorEmployeeId!.Value);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        inquiry.InvestigatorEmployeeId = input.InvestigatorEmployeeId!.Value;
        inquiry.AssignedBy = ParseUserId(User);
        inquiry.AssignedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Success"] = "كُلّف محقق جديد بالتحقيق.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.ComplianceInquiryClose)]
    public async Task<IActionResult> Close(Guid id)
    {
        var inquiry = await Visible().FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return NotFound();
        if (DisciplinaryInquiryRules.CheckCloser(inquiry, CallerEmployeeId) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        ViewBag.Inquiry = inquiry;
        ViewBag.EmployeeNames = await NamesAsync([inquiry.EmployeeId]);
        return View(new DisciplinaryInquiryCloseInput());
    }

    /// <summary>
    /// The close: the assigned investigator only (by his employee), the hearing or the waiver, a conclusion, and the record's file, which
    /// File.Storage must accept as a reference of this inquiry before anything is saved.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.ComplianceInquiryClose)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(Guid id, DisciplinaryInquiryCloseInput input)
    {
        var inquiry = await db.DisciplinaryInquiries.FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null || !IsVisibleTo(inquiry)) return NotFound();

        var error = DisciplinaryInquiryRules.CheckCloser(inquiry, CallerEmployeeId)
            ?? DisciplinaryInquiryRules.CheckClosing(input.Hearing, input.RecordFileId, input.Conclusion);
        if (error is null && !ModelState.IsValid)
            error = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault() ?? DisciplinaryInquiryRules.NoRecordMessage;
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            await fileRefs.RegisterReferenceAsync(
                input.RecordFileId!.Value,
                FileReferenceClientExtensions.BuildHolderKey(
                    HrFileServices.Compliance, nameof(DisciplinaryInquiry), inquiry.Id, nameof(DisciplinaryInquiry.RecordFileId)),
                HttpContext.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "File.Storage refused the record of disciplinary inquiry {InquiryId}.", inquiry.Id);
            TempData["Error"] = RefusedFileMessage;
            return RedirectToAction(nameof(Details), new { id });
        }

        inquiry.Hearing = input.Hearing;
        inquiry.RecordFileId = input.RecordFileId;
        inquiry.Conclusion = input.Conclusion!.Trim();
        inquiry.Status = DisciplinaryInquiryStatus.Closed;
        inquiry.ClosedBy = ParseUserId(User);
        inquiry.ClosedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Success"] = "أُغلق التحقيق بمحضره: يمكن الآن بناء القرار التأديبي عليه.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public const string UnknownEmployeeMessage = "الموظف المحقَّق معه أو المحقق غير موجود في سجل الموظفين.";
    public const string LookupUnavailableMessage = "تعذّر التحقق من الموظفين في سجل الموظفين؛ أعد المحاولة.";

    /// <summary>PLAN-75 (P-4, review): the subject and the investigator are employees of HR.Core's register, checked by its lookup.</summary>
    private async Task<string?> UnknownEmployeesAsync(Guid subject, Guid investigator)
    {
        try
        {
            var found = (await hrCoreLookup.GetEmployeesByIdsAsync([subject, investigator])).Select(e => e.Id).ToHashSet();
            return found.Contains(subject) && found.Contains(investigator) ? null : UnknownEmployeeMessage;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Employee lookup failed while assigning a disciplinary inquiry.");
            return LookupUnavailableMessage;
        }
    }

    private bool IsVisibleTo(DisciplinaryInquiry inquiry) =>
        IsModuleUser || (CallerEmployeeId is Guid mine && mine == inquiry.InvestigatorEmployeeId);

    private void LoadComplaints() =>
        ViewBag.Complaints = new SelectList(db.Complaints.AsNoTracking().Where(c => !c.IsCancelled)
            .OrderByDescending(c => c.CreatedAt).Take(SearchFilterBase.LookupMaxPageSize).ToList(), "Id", "Subject");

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
            logger.LogWarning(ex, "Employee name lookup failed for disciplinary inquiries.");
        }

        return result;
    }
}
