using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Payroll.Application.Abstractions;
using Payroll.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using System.Security.Claims;
using Payroll.Web.Services;
using MediatR;
using Payroll.Application.Features.ManualInputs;
using Payroll.Web.ViewModels;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-54 (§4): what the three manual input controllers share. A person enters an input (<c>Payroll.Process</c>); a second person,
/// who holds <c>Payroll.Approve</c> and did not enter it, approves or rejects it. A refused decision renders the list with the Arabic
/// message and the refusal's status (403 one's own input, 409 not pending, 400 a missing note, 404 no such input); nothing changes.
/// </summary>
internal static class ManualInputActions
{
    public static async Task StampAsync(Controller controller, IAuthorizationService authorization)
    {
        controller.ViewData[ManualInputPage.CanApproveKey] =
            (await authorization.AuthorizeAsync(controller.User, HrManagementPolicies.PayrollApprove)).Succeeded;
        var id = controller.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? controller.User.FindFirstValue("sub");
        controller.ViewData[ManualInputPage.UserIdKey] = Guid.TryParse(id, out var user) ? user : (Guid?)null;
    }

    public static Task<ManualInputResult> DecideAsync(
        Controller controller, IMediator mediator, ManualInputKind kind, Guid id, ManualInputDecision decision, string? note) =>
        mediator.Send(new DecideManualInputCommand(kind, id, decision, note, PayProfileChangeHttp.RequireUserId(controller.User)));
}

public class AllowanceRecordsController(PayrollDbContext db, IEmployeeLookup employeeLookup, IMediator mediator, IAuthorizationService authorization) : Controller
{
    public async Task<IActionResult> Index(Guid? employeeId, Guid? allowanceTypeId, DateTime? effectiveFrom, DateTime? effectiveTo)
    {
        // QA-034 (IAM-002): branch scope. Payroll has no employee snapshots, so the employee's org unit is the one on
        // the active pay profile (PayrollEmployeeScope). A restricted user gets 403 for an employee outside the scope
        // and lists only employees inside it (no active profile = outside, fail-closed); unrestricted is unchanged.
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;
        if (employeeId is { } scopedEmployeeId
            && await this.ForbidIfEmployeeOutOfScopeAsync(scope, scopedEmployeeId, db.EmployeePayProfiles) is { } employeeDenied)
            return employeeDenied;

        var query = db.AllowanceRecords.AsNoTracking().Include(a => a.AllowanceType).AsQueryable();
        if (scope.MustFilter)
        {
            var inScope = db.EmployeePayProfiles.EmployeeIdsInScope(scope);
            query = query.Where(x => inScope.Contains(x.EmployeeId));
        }
        if (employeeId.HasValue) query = query.Where(x => x.EmployeeId == employeeId.Value);
        if (allowanceTypeId.HasValue) query = query.Where(x => x.AllowanceTypeId == allowanceTypeId.Value);
        if (effectiveFrom.HasValue) query = query.Where(x => x.EffectiveFrom >= effectiveFrom.Value);
        if (effectiveTo.HasValue) query = query.Where(x => x.EffectiveFrom <= effectiveTo.Value);

        var items = await query.OrderByDescending(x => x.EffectiveFrom).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.EmployeeId = employeeId;
        ViewBag.AllowanceTypeId = allowanceTypeId;
        ViewBag.EffectiveFrom = effectiveFrom;
        ViewBag.EffectiveTo = effectiveTo;
        ViewBag.AllowanceTypes = new SelectList(
            await db.CompensationTypes.AsNoTracking().OrderBy(x => x.Code).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(),
            "Id", "NameAr", allowanceTypeId);
        ViewBag.EmployeeNames = await employeeLookup.GetEmployeeDisplayNamesAsync(
            items.Select(x => x.EmployeeId).Append(employeeId ?? Guid.Empty).Where(id => id != Guid.Empty),
            HttpContext.RequestAborted);
        await ManualInputActions.StampAsync(this, authorization);
        return View(nameof(Index), items);
    }

    private async Task FillTypesAsync(Guid? selected) =>
        ViewBag.Types = new SelectList(
            await db.CompensationTypes.AsNoTracking().OrderBy(x => x.Code).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(), "Id", "NameAr", selected);

    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public async Task<IActionResult> Create()
    {
        await FillTypesAsync(null);
        return View(new ManualAllowanceCreateViewModel { EffectiveFrom = DateOnly.FromDateTime(DateTime.UtcNow) });
    }

    /// <summary>A manual allowance is entered pending: it counts in no calculation before a second person approves it (PLAN-54 §4).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public async Task<IActionResult> Create(ManualAllowanceCreateViewModel model)
    {
        var result = ModelState.IsValid
            ? await mediator.Send(new CreateManualInputCommand(
                ManualInputKind.Allowance, model.EmployeeId!.Value, model.Amount!.Value, model.Reason, PayProfileChangeHttp.RequireUserId(User),
                AllowanceTypeId: model.AllowanceTypeId, EffectiveFrom: model.EffectiveFrom, EffectiveTo: model.EffectiveTo))
            : null;
        if (result is not { Success: true })
        {
            if (result is not null) ModelState.AddModelError(string.Empty, result.Error!);
            await FillTypesAsync(model.AllowanceTypeId);
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(model);
        }

        TempData["Success"] = ManualInputPage.Created(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Approve(Guid id) => DecideAsync(id, ManualInputDecision.Approved, null);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Reject(Guid id, string? note) => DecideAsync(id, ManualInputDecision.Rejected, note);

    private async Task<IActionResult> DecideAsync(Guid id, ManualInputDecision decision, string? note)
    {
        var result = await ManualInputActions.DecideAsync(this, mediator, ManualInputKind.Allowance, id, decision, note);
        if (result.Success)
        {
            TempData["Success"] = decision == ManualInputDecision.Approved ? "اعتُمد البدل: يدخل الحساب التالي." : "رُفض البدل.";
            return RedirectToAction(nameof(Index));
        }

        ViewData[ManualInputPage.ErrorKey] = result.Error;
        Response.StatusCode = result.StatusCode;
        return await Index(null, null, null, null);
    }
}

public class DeductionRecordsController(PayrollDbContext db, IEmployeeLookup employeeLookup, IMediator mediator, IAuthorizationService authorization) : Controller
{
    public async Task<IActionResult> Index(Guid? employeeId, string? deductionType, Guid? appliedInRunId, DateOnly? dueFrom, DateOnly? dueTo)
    {
        // QA-034 (IAM-002): branch scope. Payroll has no employee snapshots, so the employee's org unit is the one on
        // the active pay profile (PayrollEmployeeScope). A restricted user gets 403 for an employee outside the scope
        // and lists only employees inside it (no active profile = outside, fail-closed); unrestricted is unchanged.
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;
        if (employeeId is { } scopedEmployeeId
            && await this.ForbidIfEmployeeOutOfScopeAsync(scope, scopedEmployeeId, db.EmployeePayProfiles) is { } employeeDenied)
            return employeeDenied;

        var query = db.DeductionRecords.AsNoTracking().AsQueryable();
        if (scope.MustFilter)
        {
            var inScope = db.EmployeePayProfiles.EmployeeIdsInScope(scope);
            query = query.Where(x => inScope.Contains(x.EmployeeId));
        }
        if (employeeId.HasValue) query = query.Where(x => x.EmployeeId == employeeId.Value);
        var types = await db.DeductionTypes.AsNoTracking().ToListAsync();
        var choices = DeductionTypeChoices.ForFilter(types);
        if (!string.IsNullOrWhiteSpace(deductionType))
        {
            var wanted = deductionType.Trim();
            var stored = choices.FirstOrDefault(c => string.Equals(c.Value, wanted, StringComparison.Ordinal))?.Stored ?? [wanted];
            query = query.Where(x => stored.Contains(x.DeductionType));
        }
        if (appliedInRunId.HasValue) query = query.Where(x => x.AppliedInRunId == appliedInRunId.Value);
        if (dueFrom.HasValue) query = query.Where(x => x.DueDate >= dueFrom.Value);
        if (dueTo.HasValue) query = query.Where(x => x.DueDate <= dueTo.Value);

        var items = await query.OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.EmployeeId = employeeId;
        ViewBag.DeductionTypes = choices.Select(c => new SelectListItem(c.NameAr, c.Value, c.Value == deductionType?.Trim()))
            .Concat(string.IsNullOrWhiteSpace(deductionType) || choices.Any(c => c.Value == deductionType.Trim())
                ? []
                : [new SelectListItem($"{DeductionTypeChoices.NameOf(deductionType, types)} — قيمة قديمة", deductionType, selected: true)])
            .ToList();
        ViewBag.DeductionTypeNames = items.Select(x => x.DeductionType).Distinct().ToDictionary(t => t, t => DeductionTypeChoices.NameOf(t, types));
        ViewBag.AppliedInRunId = appliedInRunId;
        ViewBag.DueFrom = dueFrom;
        ViewBag.DueTo = dueTo;
        ViewBag.PayrollRuns = new SelectList(
            await db.PayrollRuns.AsNoTracking().OrderByDescending(r => r.RunDate).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(),
            "Id", "RunDate", appliedInRunId);
        ViewBag.EmployeeNames = await employeeLookup.GetEmployeeDisplayNamesAsync(
            items.Select(x => x.EmployeeId).Append(employeeId ?? Guid.Empty).Where(id => id != Guid.Empty),
            HttpContext.RequestAborted);
        await ManualInputActions.StampAsync(this, authorization);
        return View(nameof(Index), items);
    }

    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public async Task<IActionResult> Create()
    {
        await StampDeductionTypesAsync(null);
        return View(new ManualDeductionCreateViewModel());
    }

    /// <summary>PLAN-85 (P-9): the types a person may enter, whole; the handler refuses any other.</summary>
    private async Task StampDeductionTypesAsync(string? selected) =>
        ViewBag.DeductionTypes = DeductionTypeChoices.Offered(await db.DeductionTypes.AsNoTracking().ToListAsync())
            .Select(name => new SelectListItem(name, name, name == selected))
            .ToList();

    /// <summary>
    /// A manual deduction is entered pending: it counts in no calculation before a second person approves it (PLAN-54 §4). The form
    /// names no run: which run charges it is the calculation's matter, never the client's.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public async Task<IActionResult> Create(ManualDeductionCreateViewModel model)
    {
        var result = ModelState.IsValid
            ? await mediator.Send(new CreateManualInputCommand(
                ManualInputKind.Deduction, model.EmployeeId!.Value, model.Amount!.Value, model.Reason, PayProfileChangeHttp.RequireUserId(User),
                DeductionType: model.DeductionType, DueDate: model.DueDate))
            : null;
        if (result is not { Success: true })
        {
            if (result is not null) ModelState.AddModelError(string.Empty, result.Error!);
            Response.StatusCode = StatusCodes.Status400BadRequest;
            await StampDeductionTypesAsync(model.DeductionType);
            return View(model);
        }

        SecurityAudit.Log(
            HttpContext,
            SecurityAudit.EventTypes.PayrollOverride,
            resource: $"Deduction:{result.InputId}",
            detailJson: "{\"action\":\"DeductionCreate\"}");
        TempData["Success"] = ManualInputPage.Created(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Approve(Guid id) => DecideAsync(id, ManualInputDecision.Approved, null);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Reject(Guid id, string? note) => DecideAsync(id, ManualInputDecision.Rejected, note);

    private async Task<IActionResult> DecideAsync(Guid id, ManualInputDecision decision, string? note)
    {
        var result = await ManualInputActions.DecideAsync(this, mediator, ManualInputKind.Deduction, id, decision, note);
        if (result.Success)
        {
            TempData["Success"] = decision == ManualInputDecision.Approved ? "اعتُمد الخصم: يدخل الحساب التالي." : "رُفض الخصم.";
            return RedirectToAction(nameof(Index));
        }

        ViewData[ManualInputPage.ErrorKey] = result.Error;
        Response.StatusCode = result.StatusCode;
        return await Index(null, null, null, null, null);
    }
}

public class PayrollAdjustmentsController(PayrollDbContext db, IEmployeeLookup employeeLookup, IMediator mediator, IAuthorizationService authorization) : Controller
{
    public async Task<IActionResult> Index(Guid? employeeId, Guid? payrollRunId, DateTime? createdFrom, DateTime? createdTo)
    {
        // QA-034 (IAM-002): branch scope. Payroll has no employee snapshots, so the employee's org unit is the one on
        // the active pay profile (PayrollEmployeeScope). A restricted user gets 403 for an employee outside the scope
        // and lists only employees inside it (no active profile = outside, fail-closed); unrestricted is unchanged.
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;
        if (employeeId is { } scopedEmployeeId
            && await this.ForbidIfEmployeeOutOfScopeAsync(scope, scopedEmployeeId, db.EmployeePayProfiles) is { } employeeDenied)
            return employeeDenied;

        var query = db.PayrollAdjustments.AsNoTracking().AsQueryable();
        if (scope.MustFilter)
        {
            var inScope = db.EmployeePayProfiles.EmployeeIdsInScope(scope);
            query = query.Where(x => inScope.Contains(x.EmployeeId));
        }
        if (employeeId.HasValue) query = query.Where(x => x.EmployeeId == employeeId.Value);
        if (payrollRunId.HasValue) query = query.Where(x => x.PayrollRunId == payrollRunId.Value);
        if (createdFrom.HasValue) query = query.Where(x => x.CreatedAt >= createdFrom.Value);
        if (createdTo.HasValue) query = query.Where(x => x.CreatedAt <= createdTo.Value);

        var items = await query.OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.EmployeeId = employeeId;
        ViewBag.PayrollRunId = payrollRunId;
        ViewBag.CreatedFrom = createdFrom;
        ViewBag.CreatedTo = createdTo;
        ViewBag.PayrollRuns = new SelectList(
            await db.PayrollRuns.AsNoTracking().OrderByDescending(r => r.RunDate).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(),
            "Id", "RunDate", payrollRunId);
        ViewBag.EmployeeNames = await employeeLookup.GetEmployeeDisplayNamesAsync(
            items.Select(x => x.EmployeeId).Append(employeeId ?? Guid.Empty).Where(id => id != Guid.Empty),
            HttpContext.RequestAborted);
        // PLAN-56 (G-PAY-03): the posted run each targeted adjustment corrects, by its period (never an id on the page).
        var targetIds = items.Where(x => x.TargetSourceRunId.HasValue).Select(x => x.TargetSourceRunId!.Value).Distinct().ToList();
        ViewBag.TargetRuns = (await db.PayrollRuns.AsNoTracking()
                .Where(r => targetIds.Contains(r.Id))
                .Select(r => new { r.Id, r.PeriodStart, r.RunType })
                .ToListAsync())
            .ToDictionary(r => r.Id, r => PostedRunLabel(r.PeriodStart, r.RunType));
        await ManualInputActions.StampAsync(this, authorization);
        return View(nameof(Index), items);
    }

    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public async Task<IActionResult> Create()
    {
        await StampPostedRunsAsync(null);
        return View(new ManualAdjustmentCreateViewModel());
    }

    /// <summary>
    /// PLAN-56 (G-PAY-03): the posted runs an adjustment may be aimed at, for the form's list: each by its period and its type.
    /// </summary>
    private async Task StampPostedRunsAsync(Guid? selected)
    {
        var posted = await db.PayrollRuns.AsNoTracking()
            .Where(r => r.Status == PayrollRunStatus.Posted)
            .OrderByDescending(r => r.PeriodStart)
            .Take(SearchFilterBase.LookupMaxPageSize)
            .Select(r => new { r.Id, r.PeriodStart, r.RunType })
            .ToListAsync();
        ViewBag.PostedRuns = new SelectList(
            posted.Select(r => new { r.Id, Label = PostedRunLabel(r.PeriodStart, r.RunType) }), "Id", "Label", selected);
    }

    internal static string PostedRunLabel(DateTime periodStart, PayrollRunType runType) =>
        $"{periodStart:yyyy-MM} — {HRManagement.SharedKernel.Localization.EnumDisplayExtensions.GetDisplayName(runType)}";

    /// <summary>
    /// A manual adjustment is entered pending: it counts in no calculation before a second person approves it (PLAN-54 §4). The form
    /// names no run that applies it: which run applies it is the calculation's matter, never the client's. PLAN-56: it may name the
    /// posted run it corrects; then only that run's correction takes it.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public async Task<IActionResult> Create(ManualAdjustmentCreateViewModel model)
    {
        var result = ModelState.IsValid
            ? await mediator.Send(new CreateManualInputCommand(
                ManualInputKind.Adjustment, model.EmployeeId!.Value, model.Amount!.Value, model.AdjustmentReason, PayProfileChangeHttp.RequireUserId(User),
                TargetSourceRunId: model.TargetSourceRunId))
            : null;
        if (result is not { Success: true })
        {
            if (result is not null) ModelState.AddModelError(string.Empty, result.Error!);
            Response.StatusCode = StatusCodes.Status400BadRequest;
            await StampPostedRunsAsync(model.TargetSourceRunId);
            return View(model);
        }

        SecurityAudit.Log(
            HttpContext,
            SecurityAudit.EventTypes.PayrollOverride,
            resource: $"Adjustment:{result.InputId}",
            detailJson: "{\"action\":\"AdjustmentCreate\"}");
        TempData["Success"] = ManualInputPage.Created(result);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Approve(Guid id) => DecideAsync(id, ManualInputDecision.Approved, null);

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public Task<IActionResult> Reject(Guid id, string? note) => DecideAsync(id, ManualInputDecision.Rejected, note);

    private async Task<IActionResult> DecideAsync(Guid id, ManualInputDecision decision, string? note)
    {
        var result = await ManualInputActions.DecideAsync(this, mediator, ManualInputKind.Adjustment, id, decision, note);
        if (result.Success)
        {
            TempData["Success"] = decision == ManualInputDecision.Approved ? "اعتُمدت التسوية: تدخل الحساب التالي." : "رُفضت التسوية.";
            return RedirectToAction(nameof(Index));
        }

        ViewData[ManualInputPage.ErrorKey] = result.Error;
        Response.StatusCode = result.StatusCode;
        return await Index(null, null, null, null);
    }
}

/// <summary>
/// PLAN-58 (§4, D-PAY-3): the independent review before a posting. The reviewer (<c>Payroll.AuditReview</c>: <c>auditor</c> by default)
/// reaches these screens, and through the gateway no other payroll screen: the list, a run's summary for the review, and the review
/// record's opening and closing. One auditor opens, another closes; neither made, approved or posts the run. The attendance gate's warning
/// is not a review and is never closed here. The override replaces the module's policy for the controller; each write names its own.
/// </summary>
[ModulePolicyOverride(HrManagementPolicies.PayrollAuditReview)]
[OrgScopeCentralOnly("a payroll run's review belongs to the whole agency, not to a unit")]
public class PayrollAuditRecordsController(PayrollDbContext db, IMediator mediator) : Controller
{
    private Guid RequireUserId()
    {
        var v = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(v, out var g)
            ? g
            : throw new UnauthorizedAccessException("Missing user identity claim.");
    }

    public async Task<IActionResult> Index(Guid? payrollRunId, AuditStatus? status, DateTime? createdFrom, DateTime? createdTo)
    {
        var query = db.PayrollAuditRecords.AsNoTracking().Include(a => a.PayrollRun).AsQueryable();
        if (payrollRunId.HasValue) query = query.Where(x => x.PayrollRunId == payrollRunId.Value);
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        if (createdFrom.HasValue) query = query.Where(x => x.CreatedAt >= createdFrom.Value);
        if (createdTo.HasValue) query = query.Where(x => x.CreatedAt <= createdTo.Value);

        var items = await query.OrderByDescending(x => x.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.PayrollRunId = payrollRunId;
        ViewBag.Status = status;
        ViewBag.CreatedFrom = createdFrom;
        ViewBag.CreatedTo = createdTo;
        ViewBag.PayrollRuns = new SelectList(
            await db.PayrollRuns.AsNoTracking().OrderByDescending(r => r.RunDate).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(),
            "Id", "RunDate", payrollRunId);
        ViewBag.UserId = RequireUserId();
        return View(items);
    }

    /// <summary>What the reviewer reads of a run: its period, state, totals, approvals and review records (no line, no account).</summary>
    public async Task<IActionResult> RunSummary(Guid id)
    {
        var run = await db.PayrollRuns.AsNoTracking().Include(r => r.Approvals).FirstOrDefaultAsync(r => r.Id == id);
        if (run is null) return NotFound();
        ViewBag.LineCount = await db.SalaryLines.AsNoTracking().CountAsync(l => l.PayrollRunId == id);
        ViewBag.Records = await db.PayrollAuditRecords.AsNoTracking().Where(a => a.PayrollRunId == id).OrderBy(a => a.CreatedAt).ToListAsync();
        ViewBag.ActiveHolds = await db.PaymentHolds.AsNoTracking()
            .CountAsync(h => h.Status == Payroll.Domain.Constants.PaymentHoldStatus.Active && h.PayrollRunId == id);
        return View(run);
    }

    public async Task<IActionResult> Create()
    {
        ViewBag.Runs = await ReviewableRunsAsync();
        return View(new PayrollAuditRecord { Status = AuditStatus.Open });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollAuditReview)]
    public async Task<IActionResult> Create([Bind("PayrollRunId,Findings")] PayrollAuditRecord model)
    {
        var result = await mediator.Send(new Payroll.Application.Features.PayrollRuns.Review.OpenPayrollAuditRecordCommand(
            model.PayrollRunId, model.Findings, RequireUserId()));
        if (!result.Success)
        {
            ModelState.AddModelError(nameof(model.PayrollRunId), result.Error ?? "تعذر فتح سجل المراجعة.");
            ViewBag.Runs = await ReviewableRunsAsync();
            return View(model);
        }

        TempData["Success"] = "تم فتح سجل المراجعة؛ يغلقه مدقق آخر";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollAuditReview)]
    public async Task<IActionResult> CloseAudit(Guid id)
    {
        var result = await mediator.Send(new Payroll.Application.Features.PayrollRuns.Review.ClosePayrollAuditRecordCommand(id, RequireUserId()));
        if (result.Outcome == Payroll.Application.Features.PayrollRuns.Lifecycle.RunActOutcome.NotFound)
            return NotFound();
        TempData[result.Success ? "Success" : "Error"] = result.Success ? "تم إغلاق سجل المراجعة." : result.Error;
        return RedirectToAction(nameof(Index));
    }

    private async Task<SelectList> ReviewableRunsAsync() =>
        new(await db.PayrollRuns.AsNoTracking()
                .Where(r => r.Status == PayrollRunStatus.UnderReview || r.Status == PayrollRunStatus.Approved)
                .OrderByDescending(r => r.RunDate)
                .Take(SearchFilterBase.LookupMaxPageSize)
                .Select(r => new { r.Id, Label = r.PeriodStart.ToString("yyyy-MM") })
                .ToListAsync(),
            "Id", "Label");
}
