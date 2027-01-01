using System.Security.Claims;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Delegation;
using HRManagement.ServiceDefaults.Input;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web.Models;
using HRManagement.MessageContracts.Commands;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.SeparationOfDuties;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Movements.Web.Controllers;

// PLAN-50 (§7): a delegation scoped to another entity type does not reach these screens.
[ApprovalEntityType(EntityType)]
[OrgScoped(typeof(HR.Movements.Domain.Entities.TransferRequest), OutOfScope = OrgScopeAnswer.Forbid)]
public class TransferRequestsController : Controller
{
    public const string EntityType = "TransferRequest";

    private readonly MovementsDbContext _db;
    private readonly IPublishEndpoint _publish;
    private readonly IHrCoreActiveRegimeClient _activeRegimeClient;
    private readonly IApprovalActingContext? _acting;
    private readonly MovementConflictGuard _guard;

    public TransferRequestsController(
        MovementsDbContext db,
        IPublishEndpoint publish,
        IHrCoreActiveRegimeClient activeRegimeClient,
        MovementConflictGuard guard,
        IApprovalActingContext? acting = null,
        IMovementPayEstimateClient? payEstimates = null)
    {
        _db = db;
        _publish = publish;
        _activeRegimeClient = activeRegimeClient;
        _guard = guard;
        _acting = acting;
        _payEstimates = payEstimates;
    }

    /// <summary>PLAN-73 (P-8): Payroll's estimate of the pay effect. A host without it (a unit test) has no estimate: a transfer that
    /// names a target grade is then not approved, as when Payroll does not answer.</summary>
    private readonly IMovementPayEstimateClient? _payEstimates;

    private Task<MovementPayEstimate> EstimateAsync(TransferRequest t, CancellationToken ct) =>
        _payEstimates is null || string.IsNullOrWhiteSpace(t.TargetPayGradeCode)
            ? Task.FromResult(MovementPayEstimate.Unavailable)
            : _payEstimates.EstimateAsync(t.EmployeeId, t.TargetPayGradeCode.Trim(), t.EffectiveDate, t.ToOrgUnitId, ct);

    /// <summary>PLAN-73 (P-8): the grades in force for the create and edit pages' list (none when Payroll does not answer).</summary>
    private async Task LoadPayGradesAsync()
    {
        var grades = _payEstimates is null
            ? null
            : await _payEstimates.GradesAsync(DateOnly.FromDateTime(DateTime.UtcNow), HttpContext.RequestAborted);
        ViewBag.PayGrades = grades ?? [];
        ViewBag.PayGradesUnavailable = grades is null;
    }

    /// <summary>FUN-003: source AND target must both be in scope (closes IDOR OR-gap).</summary>
    private async Task<IActionResult?> EnsureTransferInScopeAsync(TransferRequest t)
    {
        // PLAN-50 (review 1): a reader admitted through a delegation stays inside the principal's stored scope as well.
        var principalScope = await MovementApprovalActing.PrincipalScopeAsync(MovementApprovalActing.AdmittedBy(HttpContext), _db.OrgUnitSnapshots);
        if (!MovementApprovalActing.Allows(principalScope, t.FromOrgUnitId, t.ToOrgUnitId)) return Forbid();
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        if (scope.IsUnrestricted) return null;
        if (!scope.CanAccess(t.FromOrgUnitId) || !scope.CanAccess(t.ToOrgUnitId))
            return Forbid();
        return null;
    }

    private async Task<IActionResult?> EnsureOrgIdsAssignableAsync(Guid fromId, Guid toId)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        if (!scope.CanAccess(fromId) || !scope.CanAccess(toId))
            return Forbid();
        return null;
    }

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Index(string? show = null)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var query = _db.TransferRequests.AsNoTracking();
        if (scope.MustFilter)
            query = query.Where(x => scope.AllowedOrgUnitIds.Contains(x.FromOrgUnitId)
                                     && scope.AllowedOrgUnitIds.Contains(x.ToOrgUnitId));
        // PLAN-50 (review 1): a reader admitted through a delegation lists inside the principal's stored scope as well.
        if (await MovementApprovalActing.PrincipalScopeAsync(MovementApprovalActing.AdmittedBy(HttpContext), _db.OrgUnitSnapshots) is { } principalScope)
        {
            if (principalScope.IsDenied) return Forbid();
            if (principalScope.MustFilter)
                query = query.Where(x => principalScope.AllowedOrgUnitIds.Contains(x.FromOrgUnitId)
                                         && principalScope.AllowedOrgUnitIds.Contains(x.ToOrgUnitId));
        }
        // PLAN-50 (D-IAM-1): the approver's list shows what awaits approval by default.
        if (MovementApprovalUi.PendingOnly(User, show, ViewData))
            query = query.Where(x => x.Status == ApprovalStatus.Pending && !x.IsCancelled);
        return View(await query.OrderByDescending(x => x.RequestDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create()
    {
        await LoadPayGradesAsync();
        return View(new TransferRequestForm
        {
            RequestDate = DateOnly.FromDateTime(DateTime.UtcNow),
            EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create(TransferRequestForm form)
    {
        var model = form.ToEntity();
        // PLAN-85 (P-10): the condition is the chosen change's own, from the answer that accepted it.
        model.ConditionCode = this.PickedCondition(form, f => f.TargetLegalRegimeId);
        if (!ModelState.IsValid)
        {
            await LoadPayGradesAsync();
            return View(form);
        }
        if (await EnsureOrgIdsAssignableAsync(model.FromOrgUnitId, model.ToOrgUnitId) is { } denied) return denied;
        if (model.EffectiveDate == default)
            model.EffectiveDate = model.RequestDate;
        // Always the authenticated caller. The null-coalescing form kept a client-supplied value,
        // which let a request be attributed to someone else and skew the four-eyes check that
        // compares approver against requester.
        model.RequestedBy = ParseUserId(User);
        model.Status = ApprovalStatus.Pending;
        await SnapshotSourceRegimeAsync(model);
        var regimeError = MovementRegimeValidationService.ValidateTransferRegimeFields(model);
        if (regimeError is not null)
        {
            ModelState.AddModelError(string.Empty, regimeError);
            await LoadPayGradesAsync();
            return View(form);
        }
        _db.TransferRequests.Add(model);
        await _db.SaveChangesAsync();

        var by = ParseUserId(User);
        foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Transfer, model.Id))
            _db.MovementChecklists.Add(step);
        await _db.SaveChangesAsync();

        var recorded = await _db.MovementChecklists.FirstAsync(c =>
            c.CorrelationId == model.Id && c.Step == MovementChecklistStep.RequestRecorded);
        MovementWorkflowRules.MarkStep(recorded, by, $"transfer:{model.Id}:recorded");
        await _db.SaveChangesAsync();

        TempData["Success"] = "تم تسجيل طلب النقل";
        return RedirectToAction(nameof(Index));
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Details(Guid id)
    {
        var t = await _db.TransferRequests
            .Include(x => x.ExecutionRecords)
            .Include(x => x.Approvals.OrderByDescending(a => a.ApprovedAt))
            .Include(x => x.FinancialImpacts)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } denied) return denied;
        // PLAN-73 (P-8): the pay effect — Payroll's estimate while the request is pending, the estimate stored with the approval after.
        var payEstimate = t.Status == ApprovalStatus.Pending && !t.IsCancelled
            ? TransferPayEstimateView.Live(t, await EstimateAsync(t, HttpContext.RequestAborted))
            : TransferPayEstimateView.Stored(t);
        // PLAN-72 (P-7): what an approval or an execution would meet now (read without the lock; the decision checks again).
        if (!t.IsCancelled && t.Status is ApprovalStatus.Pending or ApprovalStatus.Approved)
            ViewBag.DecisionPanel = await MovementDecisionUi.PanelAsync(this, _db, _guard, OpenMovement.From(t), payEstimate);
        else
            ViewBag.PayEstimate = payEstimate;
        ViewBag.Checklist = await _db.MovementChecklists.AsNoTracking()
            .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Transfer)
            .OrderBy(c => c.Step)
            .ToListAsync();
        return View(t);
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var t = await _db.TransferRequests.FindAsync(id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } editDenied) return editDenied;
        if (!TransferWorkflowRules.CanEdit(t))
        {
            TempData["Error"] = "لا يمكن تعديل طلب غير معلّق";
            return RedirectToAction(nameof(Details), new { id });
        }
        await LoadPayGradesAsync();
        return View(TransferRequestForm.From(t));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Edit(Guid id, TransferRequestForm model)
    {
        if (id != model.Id) return BadRequest();
        var t = await _db.TransferRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (!TransferWorkflowRules.CanEdit(t))
        {
            TempData["Error"] = "لا يمكن تعديل طلب غير معلّق";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!ModelState.IsValid)
        {
            await LoadPayGradesAsync();
            return View(model);
        }
        if (await EnsureOrgIdsAssignableAsync(model.FromOrgUnitId, model.ToOrgUnitId) is { } orgDenied) return orgDenied;

        // HR.Core's regime is read before the lock: for the edited employee when the request has none yet, and when it now names another
        // employee (PLAN-85: the first one's regime is not his).
        var regime = string.IsNullOrWhiteSpace(t.SourceLegalRegimeId) || t.EmployeeId != model.EmployeeId
            ? await SourceRegimeAsync(new TransferRequest { EmployeeId = model.EmployeeId })
            : t.SourceLegalRegimeId;
        // PLAN-85 (P-10): the condition is the chosen change's own, from the answer that accepted it.
        var condition = this.PickedCondition(model, f => f.TargetLegalRegimeId);
        // PLAN-72 (review): an edit of a pending request takes the employee's lock and re-checks that it is still pending, so an
        // approval and an edit serialize: an edit never changes the employee or the date of a request approved meanwhile.
        string? regimeError = null;
        TransferRequest? current = null;
        var outcome = await _guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(t, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || !TransferWorkflowRules.CanEdit(current))
                    return MovementPreparation.Stop("لا يمكن تعديل طلب غير معلّق");
                if (string.IsNullOrWhiteSpace(current.SourceLegalRegimeId) || current.EmployeeId != model.EmployeeId)
                    current.SourceLegalRegimeId = regime;
                current.EmployeeId = model.EmployeeId;
                current.FromOrgUnitId = model.FromOrgUnitId;
                current.ToOrgUnitId = model.ToOrgUnitId;
                current.Reason = model.Reason;
                current.EffectiveDate = model.EffectiveDate == default ? current.EffectiveDate : model.EffectiveDate;
                current.TargetLegalRegimeId = model.TargetLegalRegimeId;
                current.TransitionDecisionRef = model.TransitionDecisionRef;
                current.ConditionCode = condition;
                current.ConflictNotes = model.ConflictNotes;
                // PLAN-73 (P-8): the target grade changes only while the request is pending, under the guard like any edit.
                current.TargetPayGradeCode = TransferRequestForm.NormalizeGrade(model.TargetPayGradeCode);
                regimeError = MovementRegimeValidationService.ValidateTransferRegimeFields(current);
                return regimeError is null ? MovementPreparation.ProceedClosing() : MovementPreparation.Stop(regimeError);
            },
            _ => Task.FromResult<string?>(null),
            HttpContext.RequestAborted);

        if (regimeError is not null)
        {
            TempData["Error"] = regimeError;
            await LoadPayGradesAsync();
            return View(model);
        }
        await MovementDecisionUi.AnswerAsync(this, _db, outcome, "تم تحديث طلب النقل");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Approve(Guid id, string? shownConflicts = null)
    {
        var t = await _db.TransferRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } denied) return denied;

        if (!TransferWorkflowRules.CanApprove(t))
        {
            TempData["Error"] = "لا يمكن اعتماد الطلب في حالته الحالية";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (§7): the direct role acts in its own name; a delegate on behalf of his principal, or not at all (fail-closed).
        var acting = await MovementApprovalActing.ResolveAsync(_acting, User, EntityType, HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();

        var by = acting.UserId;
        if (by == null)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن؛ سجّل الدخول بمستخدم يحمل معرفاً GUID";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (MovementApprovalActing.CreatorOrPrincipal(acting, t.RequestedBy) is { } onBehalfCreator)
        {
            TempData["Error"] = onBehalfCreator;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.Subject(acting, t.EmployeeId) is { } onBehalfSubject)
        {
            TempData["Error"] = onBehalfSubject;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (t.RequestedBy.HasValue && by.Value == t.RequestedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ اعتماد عمله الخاص.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var sod = new SeparationOfDutiesService();
        var sodResult = sod.ValidateAction(
            by.Value, null, EntityType, t.Id, SodAction.Check, t.RequestedBy, null);
        if (sodResult.Allowed && acting.OnBehalfOf is { } principal)
            sodResult = sod.ValidateAction(principal.PrincipalUserId, null, EntityType, t.Id, SodAction.Check, t.RequestedBy, null);
        if (!sodResult.Allowed)
        {
            TempData["Error"] = sodResult.DenialReason;
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (P-7): the principal's stored scope applies as well as the delegate's own.
        if (!await MovementApprovalActing.PrincipalScopeAllowsAsync(acting, _db.OrgUnitSnapshots, t.FromOrgUnitId, t.ToOrgUnitId))
            return Forbid();

        // HR.Core's regime is read before the lock; the request is re-read and decided under it (PLAN-72, P-5).
        var sourceRegime = await SourceRegimeAsync(t);
        TransferRequest? current = null;
        MovementPayEstimate? estimate = null;
        var outcome = await _guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(t, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || !TransferWorkflowRules.CanApprove(current))
                    return MovementPreparation.Stop("لا يمكن اعتماد الطلب في حالته الحالية");
                if (string.IsNullOrWhiteSpace(current.SourceLegalRegimeId))
                    current.SourceLegalRegimeId = sourceRegime;
                if (MovementRegimeValidationService.ValidateTransferRegimeFields(current) is { } regimeError)
                    return MovementPreparation.Stop(regimeError);
                // PLAN-73 (P-8): a transfer that names a grade is approved only with Payroll's estimate, read again here; Payroll not
                // answering refuses (no guess), and a refusal (the grade's bounds) refuses with its reason. Without a grade the base
                // does not change and no estimate is needed.
                if (!string.IsNullOrWhiteSpace(current.TargetPayGradeCode))
                {
                    estimate = await EstimateAsync(current, ct);
                    if (!estimate.Available)
                        return MovementPreparation.Stop(TransferPayEstimateView.UnavailableText);
                    if (estimate.Refusal is { } refusal)
                        return MovementPreparation.Stop(refusal);
                }
                return MovementPreparation.Proceed(OpenMovement.From(current));
            },
            async ct =>
            {
                var now = DateTime.UtcNow;
                TransferPayEstimateView.StoreWithApproval(current!, estimate, now);
                current!.Status = ApprovalStatus.Approved;
                current.ApprovedBy = by;
                current.ApprovedDate = DateOnly.FromDateTime(now);
                var approval = new TransferApproval
                {
                    TransferRequestId = current.Id,
                    ApprovedBy = by.Value,
                    ApprovedAt = now,
                    Notes = "اعتماد طلب نقل"
                };
                MovementApprovalActing.Record(acting, approval);
                _db.TransferApprovals.Add(approval);

                var approved = await _db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Approved, ct);
                if (approved is not null && !approved.IsCompleted)
                {
                    MovementWorkflowRules.MarkStep(approved, by, $"transfer:{current.Id}:approved");
                    MovementApprovalActing.Record(acting, approved);
                }
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, _db, outcome, "تم اعتماد طلب النقل", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Reject(Guid id, string? notes)
    {
        var t = await _db.TransferRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } denied) return denied;

        if (!TransferWorkflowRules.CanReject(t))
        {
            TempData["Error"] = "لا يمكن رفض الطلب في حالته الحالية";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (§7): a reject follows the same rules of who acts.
        var acting = await MovementApprovalActing.ResolveAsync(_acting, User, EntityType, HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();

        var by = acting.UserId;
        if (by == null)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (MovementApprovalActing.CreatorOrPrincipal(acting, t.RequestedBy) is { } onBehalfCreator)
        {
            TempData["Error"] = onBehalfCreator;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.Subject(acting, t.EmployeeId) is { } onBehalfSubject)
        {
            TempData["Error"] = onBehalfSubject;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!await MovementApprovalActing.PrincipalScopeAllowsAsync(acting, _db.OrgUnitSnapshots, t.FromOrgUnitId, t.ToOrgUnitId))
            return Forbid();

        // PLAN-72 (P-5): a rejection takes the employee's lock and skips the conflict check.
        TransferRequest? current = null;
        var outcome = await _guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(t, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                return current is null || !TransferWorkflowRules.CanReject(current)
                    ? MovementPreparation.Stop("لا يمكن رفض الطلب في حالته الحالية")
                    : MovementPreparation.ProceedClosing();
            },
            ct =>
            {
                current!.Status = ApprovalStatus.Rejected;
                current.ApprovedBy = by;
                current.ApprovedDate = DateOnly.FromDateTime(DateTime.UtcNow);
                return Task.FromResult<string?>(null);
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, _db, outcome, string.IsNullOrWhiteSpace(notes)
            ? "تم رفض طلب النقل"
            : $"تم رفض طلب النقل: {notes.Trim()}");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Idempotent]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Execute(Guid id, string? shownConflicts = null)
    {
        var t = await _db.TransferRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } denied) return denied;

        if (t.IsCancelled)
        {
            TempData["Error"] = "الطلب ملغى";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (TransferWorkflowRules.IsExecuted(t))
        {
            TempData["Warning"] = "تم تنفيذ هذا الطلب مسبقاً";
            return RedirectToAction(nameof(Details), new { id });
        }

        // HR.Core's regime is read before the lock; every check below is made again under it (PLAN-72, P-5).
        var sourceRegime = await SourceRegimeAsync(t);
        var executedAt = DateTime.UtcNow;
        var by = ParseUserId(User);
        TransferRequest? current = null;
        List<MovementChecklist> checklist = [];
        var outcome = await _guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(t, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled)
                    return MovementPreparation.Stop("الطلب ملغى");
                if (TransferWorkflowRules.IsExecuted(current))
                    return MovementPreparation.Stop("تم تنفيذ هذا الطلب مسبقاً", warning: true);
                if (!MovementWorkflowRules.IsEffectiveDateReached(current.EffectiveDate))
                    return MovementPreparation.Stop($"لا يمكن بدء النقل قبل تاريخ النفاذ {current.EffectiveDate:yyyy-MM-dd}");
                if (!TransferWorkflowRules.CanExecute(current))
                    return MovementPreparation.Stop("يجب اعتماد الطلب وبلوغ تاريخ النفاذ قبل التنفيذ");

                checklist = await _db.MovementChecklists
                    .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Transfer)
                    .ToListAsync(ct);
                if (!MovementWorkflowRules.PreExecuteChecklistComplete(checklist))
                    return MovementPreparation.Stop("أكمل خطوات الحوكمة الإلزامية (تسجيل + اعتماد بدليل) قبل التنفيذ");

                if (string.IsNullOrWhiteSpace(current.SourceLegalRegimeId))
                    current.SourceLegalRegimeId = sourceRegime;
                if (MovementRegimeValidationService.ValidateTransferRegimeFields(current) is { } regimeError)
                    return MovementPreparation.Stop(regimeError);
                // The regime's snapshot is written before the claim: the claim's own statement moves the row's version.
                await _db.SaveChangesAsync(ct);
                return MovementPreparation.Proceed(OpenMovement.From(current));
            },
            async ct =>
            {
                // PLAN-40 (class B, D-40-2): the compare-and-set runs as its own statement (its row count is the concurrency
                // guard); the transition, the execution records and the saga start commit in the guard's one transaction.
                var rows = await _db.TransferRequests
                    .Where(x => x.Id == id && x.Status == ApprovalStatus.Approved && !x.IsCancelled)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, ApprovalStatus.Executed)
                        .SetProperty(x => x.UpdatedAt, executedAt), ct);
                if (rows == 0)
                    return "تم تنفيذ هذا الطلب مسبقاً أو حالته لم تعد تسمح بالتنفيذ";

                _db.MovementExecutionRecords.Add(new MovementExecutionRecord
                {
                    TransferRequestId = current!.Id,
                    EmployeeId = current.EmployeeId,
                    ExecutedAt = executedAt,
                    ExecutedBy = by
                });

                // PLAN-73 (P-9): the execution types no amount and writes no financial impact: Payroll computes the effect from the
                // target grade (again, against the estimate stored with the approval), and its answer fills the read model.

                var executedStep = checklist.FirstOrDefault(c => c.Step == MovementChecklistStep.Executed);
                if (executedStep is not null && !executedStep.IsCompleted)
                    MovementWorkflowRules.MarkStep(executedStep, by, $"transfer:{current.Id}:executed");

                var correlation = CorrelationIdFlow.Get() ?? Guid.NewGuid().ToString("D");
                await _publish.Publish<IStartTransferSaga>(new
                {
                    TransferRequestId = current.Id,
                    current.EmployeeId,
                    current.FromOrgUnitId,
                    current.ToOrgUnitId,
                    ExecutedAt = executedAt,
                    // PLAN-73: sent empty — the contract keeps them for the earlier versions; nobody reads them.
                    SalaryChange = (decimal?)null,
                    AllowanceChange = (decimal?)null,
                    current.SourceLegalRegimeId,
                    current.TargetLegalRegimeId,
                    current.TransitionDecisionRef,
                    current.ConditionCode,
                    current.ConflictNotes,
                    CorrelationId = correlation,
                    TenantId = TenantIdFlow.Get(),
                    // PLAN-73 (P-5, P-9): the decision's date, the target grade, and what the approver approved (Payroll compares it).
                    current.EffectiveDate,
                    TargetPayGradeCode = TransferRequestForm.NormalizeGrade(current.TargetPayGradeCode),
                    ApprovedPayGradeCode = current.PayEstimateNewGradeCode,
                    ApprovedBaseSalary = current.PayEstimateNewBase,
                    ApprovedPayStartsFrom = current.PayEstimateStartsFrom
                }, ct);
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, _db, outcome, "تم بدء تنسيق النقل عبر الأنظمة المرتبطة", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var t = await _db.TransferRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } denied) return denied;

        // PLAN-72 (P-5): a cancellation takes the employee's lock and skips the conflict check.
        TransferRequest? current = null;
        var afterExecution = false;
        var outcome = await _guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(t, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is not null && MovementWorkflowRules.CanCancelTransfer(current))
                    return MovementPreparation.ProceedClosing();
                if (current is not null && MovementWorkflowRules.CanCancelAfterExecutePreEffective(current))
                {
                    afterExecution = true;
                    return MovementPreparation.ProceedClosing();
                }
                return MovementPreparation.Stop("لا يمكن إلغاء الطلب في حالته الحالية");
            },
            async ct =>
            {
                MovementWorkflowRules.SoftCancelTransfer(current!, reason);
                if (afterExecution)
                {
                    await _publish.Publish<ICancelTransferSaga>(new
                    {
                        TransferRequestId = current!.Id,
                        Reason = current.CancellationReason ?? "إلغاء قبل النفاذ",
                        CorrelationId = CorrelationIdFlow.Get(),
                        TenantId = TenantIdFlow.Get()
                    }, ct);
                }
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, _db, outcome, afterExecution
            ? "تم إلغاء النقل وتعويض الأطراف المكتملة"
            : "تم إلغاء طلب النقل (soft-cancel)");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>The source regime a decision snapshots: the request's own, or HR.Core's active regime (read before the lock).</summary>
    private async Task<string?> SourceRegimeAsync(TransferRequest transfer)
    {
        if (!string.IsNullOrWhiteSpace(transfer.SourceLegalRegimeId) || transfer.EmployeeId == Guid.Empty)
            return transfer.SourceLegalRegimeId;
        var regimes = await _activeRegimeClient.GetActiveRegimesAsync([transfer.EmployeeId]);
        return regimes.FirstOrDefault()?.LegalRegimeId;
    }

    private async Task SnapshotSourceRegimeAsync(TransferRequest transfer)
    {
        if (transfer.EmployeeId == Guid.Empty)
            return;

        var regimes = await _activeRegimeClient.GetActiveRegimesAsync([transfer.EmployeeId]);
        transfer.SourceLegalRegimeId = regimes.FirstOrDefault()?.LegalRegimeId;
    }
}
