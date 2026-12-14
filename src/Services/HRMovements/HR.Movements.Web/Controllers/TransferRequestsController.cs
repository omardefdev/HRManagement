using System.Security.Claims;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Delegation;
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

    public TransferRequestsController(
        MovementsDbContext db,
        IPublishEndpoint publish,
        IHrCoreActiveRegimeClient activeRegimeClient,
        IApprovalActingContext? acting = null)
    {
        _db = db;
        _publish = publish;
        _activeRegimeClient = activeRegimeClient;
        _acting = acting;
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
    public IActionResult Create() => View(new TransferRequest
    {
        RequestDate = DateOnly.FromDateTime(DateTime.UtcNow),
        EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow),
        Status = ApprovalStatus.Pending
    });

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create(TransferRequestForm form)
    {
        var model = form.ToEntity();
        if (!ModelState.IsValid) return View(model);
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
            return View(model);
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
        return View(t);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Edit(Guid id, TransferRequestForm model)
    {
        if (id != model.Id) return BadRequest();
        var t = await _db.TransferRequests.FindAsync(id);
        if (t == null) return NotFound();
        if (!TransferWorkflowRules.CanEdit(t))
        {
            TempData["Error"] = "لا يمكن تعديل طلب غير معلّق";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!ModelState.IsValid) return View(model.ToEntity(id));
        if (await EnsureOrgIdsAssignableAsync(model.FromOrgUnitId, model.ToOrgUnitId) is { } orgDenied) return orgDenied;
        t.EmployeeId = model.EmployeeId;
        t.FromOrgUnitId = model.FromOrgUnitId;
        t.ToOrgUnitId = model.ToOrgUnitId;
        t.Reason = model.Reason;
        t.EffectiveDate = model.EffectiveDate == default ? t.EffectiveDate : model.EffectiveDate;
        t.TargetLegalRegimeId = model.TargetLegalRegimeId;
        t.TransitionDecisionRef = model.TransitionDecisionRef;
        t.ConditionCode = model.ConditionCode;
        t.ConflictNotes = model.ConflictNotes;
        if (string.IsNullOrWhiteSpace(t.SourceLegalRegimeId))
            await SnapshotSourceRegimeAsync(t);
        var regimeError = MovementRegimeValidationService.ValidateTransferRegimeFields(t);
        if (regimeError is not null)
        {
            TempData["Error"] = regimeError;
            return View(model.ToEntity(id));
        }
        await _db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث طلب النقل";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Approve(Guid id)
    {
        var t = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id);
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

        if (string.IsNullOrWhiteSpace(t.SourceLegalRegimeId))
            await SnapshotSourceRegimeAsync(t);
        var approveRegimeError = MovementRegimeValidationService.ValidateTransferRegimeFields(t);
        if (approveRegimeError is not null)
        {
            TempData["Error"] = approveRegimeError;
            return RedirectToAction(nameof(Details), new { id });
        }

        var now = DateTime.UtcNow;
        t.Status = ApprovalStatus.Approved;
        t.ApprovedBy = by;
        t.ApprovedDate = DateOnly.FromDateTime(now);
        var approval = new TransferApproval
        {
            TransferRequestId = t.Id,
            ApprovedBy = by.Value,
            ApprovedAt = now,
            Notes = "اعتماد طلب نقل"
        };
        MovementApprovalActing.Record(acting, approval);
        _db.TransferApprovals.Add(approval);

        var approved = await _db.MovementChecklists.FirstOrDefaultAsync(c =>
            c.CorrelationId == t.Id && c.Step == MovementChecklistStep.Approved);
        if (approved is not null && !approved.IsCompleted)
        {
            MovementWorkflowRules.MarkStep(approved, by, $"transfer:{t.Id}:approved");
            MovementApprovalActing.Record(acting, approved);
        }

        await _db.SaveChangesAsync();
        TempData["Success"] = "تم اعتماد طلب النقل";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Reject(Guid id, string? notes)
    {
        var t = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id);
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

        t.Status = ApprovalStatus.Rejected;
        t.ApprovedBy = by;
        t.ApprovedDate = DateOnly.FromDateTime(DateTime.UtcNow);
        await _db.SaveChangesAsync();
        TempData["Success"] = string.IsNullOrWhiteSpace(notes)
            ? "تم رفض طلب النقل"
            : $"تم رفض طلب النقل: {notes.Trim()}";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Idempotent]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Execute(Guid id, decimal? salaryChange, decimal? allowanceChange, string? financialNotes)
    {
        var t = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } denied) return denied;

        if (t.IsCancelled)
        {
            TempData["Error"] = "الطلب ملغى";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!MovementWorkflowRules.IsEffectiveDateReached(t.EffectiveDate))
        {
            TempData["Error"] = $"لا يمكن بدء النقل قبل تاريخ النفاذ {t.EffectiveDate:yyyy-MM-dd}";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (!TransferWorkflowRules.CanExecute(t))
        {
            TempData["Error"] = "يجب اعتماد الطلب وبلوغ تاريخ النفاذ قبل التنفيذ";
            return RedirectToAction(nameof(Details), new { id });
        }

        var checklist = await _db.MovementChecklists
            .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Transfer)
            .ToListAsync();
        if (!MovementWorkflowRules.PreExecuteChecklistComplete(checklist))
        {
            TempData["Error"] = "أكمل خطوات الحوكمة الإلزامية (تسجيل + اعتماد بدليل) قبل التنفيذ";
            return RedirectToAction(nameof(Details), new { id });
        }

        var transfers = await _db.TransferRequests.AsNoTracking()
            .Where(x => x.EmployeeId == t.EmployeeId && !x.IsCancelled).ToListAsync();
        var secondments = await _db.SecondmentRequests.AsNoTracking()
            .Where(x => x.EmployeeId == t.EmployeeId && !x.IsCancelled).ToListAsync();
        var loans = await _db.LoanAssignmentRequests.AsNoTracking()
            .Where(x => x.EmployeeId == t.EmployeeId && !x.IsCancelled).ToListAsync();
        var candidate = OpenMovement.From(t);
        var conflicts = MovementConflictRules.FindConflicts(
            candidate,
            transfers.Select(OpenMovement.From).Concat(secondments.Select(OpenMovement.From)).Concat(loans.Select(OpenMovement.From)),
            MovementConflictRules.DecisionDate(candidate, DateOnly.FromDateTime(DateTime.UtcNow)));
        if (conflicts.Count > 0)
        {
            TempData["Error"] = string.Join(" | ", conflicts.Select(c => c.Message));
            return RedirectToAction(nameof(Details), new { id });
        }

        if (TransferWorkflowRules.IsExecuted(t))
        {
            TempData["Warning"] = "تم تنفيذ هذا الطلب مسبقاً";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (string.IsNullOrWhiteSpace(t.SourceLegalRegimeId))
            await SnapshotSourceRegimeAsync(t);
        var regimeError = MovementRegimeValidationService.ValidateTransferRegimeFields(t);
        if (regimeError is not null)
        {
            TempData["Error"] = regimeError;
            return RedirectToAction(nameof(Details), new { id });
        }
        await _db.SaveChangesAsync();

        var executedAt = DateTime.UtcNow;
        var by = ParseUserId(User);

        // PLAN-40 (class B, D-40-2): the compare-and-set runs as its own statement (its row count is the concurrency guard),
        // so the transition, the execution records and the saga start commit in one explicit transaction.
        var transitioned = await OutboxUnitOfWork.ExecuteAsync(_db, async ct =>
        {
            var rows = await _db.TransferRequests
                .Where(x => x.Id == id && x.Status == ApprovalStatus.Approved && !x.IsCancelled)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, ApprovalStatus.Executed)
                    .SetProperty(x => x.UpdatedAt, executedAt), ct);
            if (rows == 0)
                return false;

            _db.MovementExecutionRecords.Add(new MovementExecutionRecord
            {
                TransferRequestId = t.Id,
                EmployeeId = t.EmployeeId,
                ExecutedAt = executedAt,
                ExecutedBy = by
            });

            if (salaryChange.GetValueOrDefault() != 0 || allowanceChange.GetValueOrDefault() != 0)
            {
                _db.TransferFinancialImpacts.Add(new TransferFinancialImpact
                {
                    TransferRequestId = t.Id,
                    EmployeeId = t.EmployeeId,
                    SalaryChange = salaryChange ?? 0,
                    AllowanceChange = allowanceChange ?? 0,
                    Notes = financialNotes,
                    CalculatedAt = executedAt
                });
            }

            var executedStep = checklist.FirstOrDefault(c => c.Step == MovementChecklistStep.Executed);
            if (executedStep is not null && !executedStep.IsCompleted)
                MovementWorkflowRules.MarkStep(executedStep, by, $"transfer:{t.Id}:executed");

            var correlation = CorrelationIdFlow.Get() ?? Guid.NewGuid().ToString("D");
            await _publish.Publish<IStartTransferSaga>(new
            {
                TransferRequestId = t.Id,
                t.EmployeeId,
                t.FromOrgUnitId,
                t.ToOrgUnitId,
                ExecutedAt = executedAt,
                SalaryChange = salaryChange,
                AllowanceChange = allowanceChange,
                t.SourceLegalRegimeId,
                t.TargetLegalRegimeId,
                t.TransitionDecisionRef,
                t.ConditionCode,
                t.ConflictNotes,
                CorrelationId = correlation,
                TenantId = TenantIdFlow.Get()
            }, ct);
            return true;
        });

        if (!transitioned)
        {
            TempData["Warning"] = "تم تنفيذ هذا الطلب مسبقاً أو حالته لم تعد تسمح بالتنفيذ";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Success"] = "تم بدء تنسيق النقل عبر الأنظمة المرتبطة";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var t = await _db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        if (await EnsureTransferInScopeAsync(t) is { } denied) return denied;

        if (MovementWorkflowRules.CanCancelTransfer(t))
        {
            MovementWorkflowRules.SoftCancelTransfer(t, reason);
            await _db.SaveChangesAsync();
            TempData["Success"] = "تم إلغاء طلب النقل (soft-cancel)";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (MovementWorkflowRules.CanCancelAfterExecutePreEffective(t))
        {
            MovementWorkflowRules.SoftCancelTransfer(t, reason);
            await _publish.Publish<ICancelTransferSaga>(new
            {
                TransferRequestId = t.Id,
                Reason = t.CancellationReason ?? "إلغاء قبل النفاذ",
                CorrelationId = CorrelationIdFlow.Get(),
                TenantId = TenantIdFlow.Get()
            });
            await _db.SaveChangesAsync();
            TempData["Success"] = "تم إلغاء النقل وتعويض الأطراف المكتملة";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Error"] = "لا يمكن إلغاء الطلب في حالته الحالية";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task SnapshotSourceRegimeAsync(TransferRequest transfer)
    {
        if (transfer.EmployeeId == Guid.Empty)
            return;

        var regimes = await _activeRegimeClient.GetActiveRegimesAsync([transfer.EmployeeId]);
        transfer.SourceLegalRegimeId = regimes.FirstOrDefault()?.LegalRegimeId;
    }
}
