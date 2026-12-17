using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Messaging;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web.Models;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Delegation;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.ViewModels;
using MassTransit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HR.Movements.Web.Controllers;

public class MovementNoticesController(MovementsDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.MovementNotices.AsNoTracking().OrderByDescending(x => x.IssueDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());

    public IActionResult Create() => View(new MovementNotice { IssueDate = DateOnly.FromDateTime(DateTime.UtcNow) });

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(MovementNoticeForm form)
    {
        var model = form.ToEntity();
        if (!ModelState.IsValid) return View(model);
        model.IssuedBy = ServerAssignedIdentity.ResolveActorEmployeeId(User);
        db.MovementNotices.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء نشرة التنقلات";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var n = await db.MovementNotices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (n == null) return NotFound();
        return View(n);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var n = await db.MovementNotices.FindAsync(id);
        if (n == null) return NotFound();
        return View(n);
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, MovementNoticeForm model)
    {
        if (id != model.Id) return BadRequest();
        var n = await db.MovementNotices.FindAsync(id);
        if (n == null) return NotFound();
        if (!ModelState.IsValid) return View(model.ToEntity(id));
        n.Title = model.Title;
        n.IssueDate = model.IssueDate;
        n.Period = model.Period;
        n.Items = model.Items;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث نشرة التنقلات";
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(DateOnly from, DateOnly to)
    {
        var executed = await db.MovementExecutionRecords
            .Include(r => r.TransferRequest)
            .Where(r => r.TransferRequest != null
                && DateOnly.FromDateTime(r.ExecutedAt) >= from
                && DateOnly.FromDateTime(r.ExecutedAt) <= to)
            .AsNoTracking()
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();

        var items = executed.Select(r => new
        {
            r.EmployeeId,
            From = r.TransferRequest!.FromOrgUnitId,
            To = r.TransferRequest.ToOrgUnitId,
            Date = r.ExecutedAt.ToString("yyyy-MM-dd")
        });

        var notice = new MovementNotice
        {
            Title = $"نشرة تنقلات {from} — {to}",
            IssueDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Period = $"{from} — {to}",
            Items = System.Text.Json.JsonSerializer.Serialize(items),
            IssuedBy = ServerAssignedIdentity.ResolveActorEmployeeId(User)
        };
        db.MovementNotices.Add(notice);
        await db.SaveChangesAsync();
        TempData["Success"] = $"تم توليد نشرة تنقلات ({executed.Count} حركة)";
        return RedirectToAction(nameof(Details), new { id = notice.Id });
    }
}

public class DistributionPlansController(MovementsDbContext db) : Controller
{
    private async Task<IActionResult?> EnsurePlanInScopeAsync(Guid? orgUnitId)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        if (!scope.CanAccess(orgUnitId)) return Forbid();
        return null;
    }

    public async Task<IActionResult> Index()
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var query = db.DistributionPlans.AsNoTracking().AsQueryable();
        if (scope.MustFilter)
            query = query.Where(x => scope.AllowedOrgUnitIds.Contains(x.OrgUnitId));
        return View(await query.OrderByDescending(x => x.EffectiveDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    public async Task<IActionResult> Create()
    {
        ViewBag.TransferRequests = new SelectList(
            await db.TransferRequests.AsNoTracking().OrderByDescending(t => t.RequestDate).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(),
            "Id", "EmployeeId");
        return View(new DistributionPlan
        {
            EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = DistributionPlanStatus.Draft
        });
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DistributionPlanForm form)
    {
        var model = form.ToEntity();
        if (!ModelState.IsValid)
        {
            ViewBag.TransferRequests = new SelectList(await db.TransferRequests.AsNoTracking().Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(), "Id", "EmployeeId");
            return View(model);
        }
        if (await EnsurePlanInScopeAsync(model.OrgUnitId) is { } denied) return denied;
        model.Status = DistributionPlanStatus.Draft;
        db.DistributionPlans.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء خطة التوزيع";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var p = await db.DistributionPlans.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        if (await EnsurePlanInScopeAsync(p.OrgUnitId) is { } denied) return denied;
        return View(p);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var p = await db.DistributionPlans.FindAsync(id);
        if (p == null) return NotFound();
        if (await EnsurePlanInScopeAsync(p.OrgUnitId) is { } denied) return denied;
        if (p.Status != DistributionPlanStatus.Draft)
        {
            TempData["Error"] = "لا يمكن تعديل خطة غير مسودة";
            return RedirectToAction(nameof(Details), new { id });
        }
        ViewBag.TransferRequests = new SelectList(
            await db.TransferRequests.AsNoTracking().OrderByDescending(t => t.RequestDate).Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(),
            "Id", "EmployeeId", p.TransferRequestId);
        return View(p);
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, DistributionPlanForm model)
    {
        if (id != model.Id) return BadRequest();
        var p = await db.DistributionPlans.FindAsync(id);
        if (p == null) return NotFound();
        if (await EnsurePlanInScopeAsync(p.OrgUnitId) is { } denied) return denied;
        if (await EnsurePlanInScopeAsync(model.OrgUnitId) is { } assignDenied) return assignDenied;
        if (p.Status != DistributionPlanStatus.Draft)
        {
            TempData["Error"] = "لا يمكن تعديل خطة غير مسودة";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!ModelState.IsValid)
        {
            ViewBag.TransferRequests = new SelectList(await db.TransferRequests.AsNoTracking().Take(SearchFilterBase.LookupMaxPageSize).ToListAsync(), "Id", "EmployeeId", model.TransferRequestId);
            return View(model.ToEntity(id));
        }
        p.OrgUnitId = model.OrgUnitId;
        p.EffectiveDate = model.EffectiveDate;
        p.PlannedPositions = model.PlannedPositions;
        p.TransferRequestId = model.TransferRequestId;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم تحديث خطة التوزيع";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> GapAnalysis(Guid id, int? actualHeadcount)
    {
        var p = await db.DistributionPlans.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        if (await EnsurePlanInScopeAsync(p.OrgUnitId) is { } denied) return denied;

        var headcount = actualHeadcount ?? 0;
        var result = WorkforceGapAnalysisRules.Analyze(p.PlannedPositions, headcount);
        ViewBag.Plan = p;
        ViewBag.ActualHeadcount = headcount;
        return View(result);
    }

    [Authorize(Policy = HrManagementPolicies.ModuleHrMovements)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult GapAnalysis(Guid id, int actualHeadcount) =>
        RedirectToAction(nameof(GapAnalysis), new { id, actualHeadcount });

    [Authorize(Policy = HrManagementPolicies.HrMovementsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id)
    {
        var p = await db.DistributionPlans.FindAsync(id);
        if (p == null) return NotFound();
        if (await EnsurePlanInScopeAsync(p.OrgUnitId) is { } denied) return denied;
        if (p.Status != DistributionPlanStatus.Draft)
        {
            TempData["Error"] = "الخطة ليست مسودة";
            return RedirectToAction(nameof(Details), new { id });
        }
        p.Status = DistributionPlanStatus.Approved;
        await db.SaveChangesAsync();
        TempData["Success"] = "تم اعتماد خطة التوزيع";
        return RedirectToAction(nameof(Details), new { id });
    }
}

// PLAN-50 (§7): a delegation scoped to another entity type does not reach these screens.
[ApprovalEntityType("SecondmentRequest")]
[OrgScopeCentralOnly("only an employee and no employee snapshot in HR.Movements: central for a restricted user (P-9, G-MOV-10)")]
[CentralForScopedPrincipal]
public class SecondmentRequestsController(MovementsDbContext db, IPublishEndpoint publish, MovementConflictGuard guard, IApprovalActingContext? actingContext = null) : Controller
{
    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Index(string? show = null)
    {
        var query = db.SecondmentRequests.AsNoTracking();
        // PLAN-50 (D-IAM-1): the approver's list shows what awaits approval by default.
        if (MovementApprovalUi.PendingOnly(User, show, ViewData))
            query = query.Where(x => x.Status == SecondmentStatus.Pending && !x.IsCancelled);
        return View(await query.OrderByDescending(x => x.StartDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public IActionResult Create() => View(new SecondmentRequest
    {
        StartDate = DateOnly.FromDateTime(DateTime.UtcNow),
        EndDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(3)),
        Status = SecondmentStatus.Pending
    });

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create(SecondmentRequestForm form)
    {
        var model = form.ToEntity();
        // PLAN-72 (review): a period that ends before it starts is no period (G-MOV-14); the decision refuses it too.
        if (model.EndDate < model.StartDate)
            ModelState.AddModelError(nameof(model.EndDate), "فترة الحركة غير صالحة: تاريخ النهاية قبل تاريخ البداية");
        if (!ModelState.IsValid) return View(model);
        // PLAN-50: always the authenticated caller (as for transfers): a client-supplied value would skew the creator check of the approval.
        model.RequestedBy = ParseUserId(User);
        model.Status = SecondmentStatus.Pending;
        db.SecondmentRequests.Add(model);
        await db.SaveChangesAsync();

        foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Secondment, model.Id))
            db.MovementChecklists.Add(step);
        await db.SaveChangesAsync();
        var recorded = await db.MovementChecklists.FirstAsync(c =>
            c.CorrelationId == model.Id && c.Step == MovementChecklistStep.RequestRecorded);
        MovementWorkflowRules.MarkStep(recorded, ParseUserId(User), $"secondment:{model.Id}:recorded");
        await db.SaveChangesAsync();

        TempData["Success"] = "تم تسجيل طلب الانتداب";
        return RedirectToAction(nameof(Index));
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Details(Guid id)
    {
        var s = await db.SecondmentRequests
            .Include(x => x.ExecutionRecords)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        // PLAN-72 (P-7): what an approval or an execution would meet now (read without the lock; the decision checks again).
        if (!s.IsCancelled && s.Status is SecondmentStatus.Pending or SecondmentStatus.Approved)
            ViewBag.DecisionPanel = await MovementDecisionUi.PanelAsync(this, db, guard, OpenMovement.From(s));
        ViewBag.Checklist = await db.MovementChecklists.AsNoTracking()
            .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Secondment)
            .OrderBy(c => c.Step)
            .ToListAsync();
        return View(s);
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var s = await db.SecondmentRequests.FindAsync(id);
        if (s == null) return NotFound();
        if (s.IsCancelled || s.Status != SecondmentStatus.Pending)
        {
            TempData["Error"] = "لا يمكن تعديل طلب غير معلّق";
            return RedirectToAction(nameof(Details), new { id });
        }
        return View(s);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Edit(Guid id, SecondmentRequestForm model)
    {
        if (id != model.Id) return BadRequest();
        var s = await db.SecondmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (s.IsCancelled || s.Status != SecondmentStatus.Pending)
        {
            TempData["Error"] = "لا يمكن تعديل طلب غير معلّق";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (model.EndDate < model.StartDate)
            ModelState.AddModelError(nameof(model.EndDate), "فترة الحركة غير صالحة: تاريخ النهاية قبل تاريخ البداية");
        if (!ModelState.IsValid) return View(model.ToEntity(id));

        // PLAN-72 (review): an edit of a pending request takes the employee's lock and re-checks that it is still pending, so an
        // approval and an edit serialize: an edit never changes the employee or the period of a request approved meanwhile.
        SecondmentRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.SecondmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                return current is null || current.IsCancelled || current.Status != SecondmentStatus.Pending
                    ? MovementPreparation.Stop("لا يمكن تعديل طلب غير معلّق")
                    : MovementPreparation.ProceedClosing();
            },
            ct =>
            {
                current!.EmployeeId = model.EmployeeId;
                current.HostOrg = model.HostOrg;
                current.StartDate = model.StartDate;
                current.EndDate = model.EndDate;
                current.Terms = model.Terms;
                return Task.FromResult<string?>(null);
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم تحديث طلب الانتداب");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Approve(Guid id, string? shownConflicts = null)
    {
        var s = await db.SecondmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (s.IsCancelled || s.Status != SecondmentStatus.Pending)
        {
            TempData["Error"] = "الطلب ليس قيد الانتظار";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (§7): the direct role acts in its own name; a delegate on behalf of his principal, or not at all (fail-closed).
        var acting = await MovementApprovalActing.ResolveAsync(actingContext, User, "SecondmentRequest", HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();

        var by = acting.UserId;
        if (by == null)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.CreatorOrPrincipal(acting, s.RequestedBy) is { } onBehalfCreator)
        {
            TempData["Error"] = onBehalfCreator;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.Subject(acting, s.EmployeeId) is { } onBehalfSubject)
        {
            TempData["Error"] = onBehalfSubject;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (s.RequestedBy.HasValue && by.Value == s.RequestedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ اعتماد عمله الخاص.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var sod = new HRManagement.SharedKernel.SeparationOfDuties.SeparationOfDutiesService();
        var sodResult = sod.ValidateAction(
            by.Value, null, "SecondmentRequest", s.Id,
            HRManagement.SharedKernel.SeparationOfDuties.SodAction.Check, s.RequestedBy, null);
        if (sodResult.Allowed && acting.OnBehalfOf is { } principal)
            sodResult = sod.ValidateAction(
                principal.PrincipalUserId, null, "SecondmentRequest", s.Id,
                HRManagement.SharedKernel.SeparationOfDuties.SodAction.Check, s.RequestedBy, null);
        if (!sodResult.Allowed)
        {
            TempData["Error"] = sodResult.DenialReason;
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-72 (P-5): the request is re-read and decided under the employee's lock.
        SecondmentRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.SecondmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                return current is null || current.IsCancelled || current.Status != SecondmentStatus.Pending
                    ? MovementPreparation.Stop("الطلب ليس قيد الانتظار")
                    : MovementPreparation.Proceed(OpenMovement.From(current));
            },
            async ct =>
            {
                current!.Status = SecondmentStatus.Approved;
                var approved = await db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Approved, ct);
                if (approved is not null && !approved.IsCompleted)
                {
                    MovementWorkflowRules.MarkStep(approved, by, $"secondment:{current.Id}:approved");
                    MovementApprovalActing.Record(acting, approved);
                }
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم اعتماد الانتداب", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Activate(Guid id, string? shownConflicts = null)
    {
        var s = await db.SecondmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();

        var by = ParseUserId(User);
        var executedAt = DateTime.UtcNow;
        SecondmentRequest? current = null;
        List<MovementChecklist> checklist = [];
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.SecondmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled)
                    return MovementPreparation.Stop("الطلب ملغى");
                if (current.Status != SecondmentStatus.Approved)
                    return MovementPreparation.Stop("يجب اعتماد الطلب قبل التفعيل");
                if (!MovementWorkflowRules.IsEffectiveDateReached(current.StartDate))
                    return MovementPreparation.Stop($"لا يمكن تفعيل الانتداب قبل تاريخ البداية {current.StartDate:yyyy-MM-dd}");
                checklist = await db.MovementChecklists
                    .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Secondment)
                    .ToListAsync(ct);
                return MovementWorkflowRules.PreExecuteChecklistComplete(checklist)
                    ? MovementPreparation.Proceed(OpenMovement.From(current))
                    : MovementPreparation.Stop("أكمل خطوات الحوكمة الإلزامية قبل التفعيل");
            },
            async ct =>
            {
                current!.Status = SecondmentStatus.Active;
                db.MovementExecutionRecords.Add(new MovementExecutionRecord
                {
                    SecondmentRequestId = current.Id,
                    EmployeeId = current.EmployeeId,
                    ExecutedAt = executedAt,
                    Notes = $"تفعيل انتداب لدى {current.HostOrg}"
                });
                var executedStep = checklist.FirstOrDefault(c => c.Step == MovementChecklistStep.Executed);
                if (executedStep is not null && !executedStep.IsCompleted)
                    MovementWorkflowRules.MarkStep(executedStep, by, $"secondment:{current.Id}:executed");

                await publish.Publish<IStartSecondmentSaga>(new
                {
                    SecondmentRequestId = current.Id,
                    current.EmployeeId,
                    ActivatedAt = executedAt,
                    HostOrg = current.HostOrg,
                    EndDate = current.EndDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                    CorrelationId = CorrelationIdFlow.Get() ?? Guid.NewGuid().ToString("D"),
                    TenantId = TenantIdFlow.Get(),
                    // PLAN-73: the period's first day travels to the parties (Payroll records the secondment's «no change» on it).
                    current.StartDate
                }, ct);
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم بدء تنسيق تفعيل الانتداب عبر الأنظمة المرتبطة", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Close(Guid id)
    {
        var s = await db.SecondmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();

        // PLAN-72 (P-5): a close takes the employee's lock and skips the conflict check.
        SecondmentRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.SecondmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled)
                    return MovementPreparation.Stop("الطلب ملغى");
                return current.Status == SecondmentStatus.Closed
                    ? MovementPreparation.Stop("الطلب مغلق مسبقاً")
                    : MovementPreparation.ProceedClosing();
            },
            async ct =>
            {
                current!.Status = SecondmentStatus.Closed;
                var ended = await db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Ended, ct);
                if (ended is not null && !ended.IsCompleted)
                    MovementWorkflowRules.MarkStep(ended, ParseUserId(User), $"secondment:{current.Id}:ended");

                // FUN-003-D: light end restore via cancel/compensate for completed parties.
                await publish.Publish<ICancelSecondmentSaga>(new
                {
                    SecondmentRequestId = current.Id,
                    Reason = "إنهاء انتداب — استعادة أثر الأطراف",
                    CorrelationId = CorrelationIdFlow.Get(),
                    TenantId = TenantIdFlow.Get()
                }, ct);
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم إغلاق الانتداب واستعادة أثر الأطراف");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var s = await db.SecondmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();

        // PLAN-72 (P-5): a cancellation takes the employee's lock and skips the conflict check.
        SecondmentRequest? current = null;
        string? sagaReason = null;
        var success = "تم إلغاء طلب الانتداب";
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.SecondmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled)
                    return MovementPreparation.Stop("الطلب ملغى مسبقاً");
                if (current.Status is SecondmentStatus.Pending or SecondmentStatus.Approved)
                    return MovementPreparation.ProceedClosing();
                if (current.Status == SecondmentStatus.Active)
                {
                    var beforeStart = !MovementWorkflowRules.IsEffectiveDateReached(current.StartDate);
                    sagaReason = beforeStart ? "إلغاء" : "إلغاء نشط";
                    success = beforeStart ? "تم إلغاء الانتداب وتعويض الأطراف" : "تم إلغاء الانتداب النشط مع تعويض";
                    return MovementPreparation.ProceedClosing();
                }
                return MovementPreparation.Stop("لا يمكن إلغاء الطلب في حالته الحالية");
            },
            async ct =>
            {
                MovementWorkflowRules.SoftCancelSecondment(current!, reason);
                if (sagaReason is not null)
                {
                    await publish.Publish<ICancelSecondmentSaga>(new
                    {
                        SecondmentRequestId = current!.Id,
                        Reason = current.CancellationReason ?? sagaReason,
                        CorrelationId = CorrelationIdFlow.Get(),
                        TenantId = TenantIdFlow.Get()
                    }, ct);
                }
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, success);
        return RedirectToAction(nameof(Details), new { id });
    }
}

public class MovementExecutionsController(MovementsDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.MovementExecutionRecords
            .Include(x => x.TransferRequest)
            .Include(x => x.SecondmentRequest)
            .AsNoTracking()
            .OrderByDescending(x => x.ExecutedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var rec = await db.MovementExecutionRecords
            .Include(x => x.TransferRequest)
            .Include(x => x.SecondmentRequest)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (rec == null) return NotFound();
        return View(rec);
    }
}

/// <summary>
/// PLAN-73 (P-9): the transfers' financial impact — a read page. Since PLAN-73 its rows are what Payroll applied (the read model of
/// <c>IMovementPayEffectApplied</c>); nobody types one (the free entry's page and POST are gone: 404). The rows entered by hand before stay,
/// marked so. A row is shown when both units of its transfer are in the caller's scope, as the transfers' list does.
/// </summary>
[Authorize(Policy = HrManagementPolicies.ModuleHrMovements)]
[OrgScoped(typeof(TransferRequest), OutOfScope = OrgScopeAnswer.Forbid)]
public class TransferFinancialImpactsController(MovementsDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var transfers = db.TransferRequests.AsNoTracking();
        if (scope.MustFilter)
            transfers = transfers.Where(t => scope.AllowedOrgUnitIds.Contains(t.FromOrgUnitId) && scope.AllowedOrgUnitIds.Contains(t.ToOrgUnitId));
        var rows = await db.TransferFinancialImpacts.AsNoTracking()
            .Where(i => transfers.Any(t => t.Id == i.TransferRequestId))
            .OrderByDescending(x => x.CalculatedAt)
            .Take(SearchFilterBase.MaxPageSize)
            .ToListAsync();
        return View(rows);
    }
}

// PLAN-50 (§7): a delegation scoped to another entity type does not reach these screens.
[ApprovalEntityType("LoanAssignmentRequest")]
[OrgScoped(typeof(HR.Movements.Domain.Entities.LoanAssignmentRequest), OutOfScope = OrgScopeAnswer.Forbid)]
public class LoanAssignmentRequestsController(MovementsDbContext db, IPublishEndpoint publish, MovementConflictGuard guard, IApprovalActingContext? actingContext = null) : Controller
{
    private static Guid? ParseUserId(System.Security.Claims.ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    /// <summary>FUN-003: lending AND borrowing must both be in scope.</summary>
    private async Task<IActionResult?> EnsureLoanInScopeAsync(LoanAssignmentRequest s)
    {
        // PLAN-50 (review 1): a reader admitted through a delegation stays inside the principal's stored scope as well.
        var principalScope = await MovementApprovalActing.PrincipalScopeAsync(MovementApprovalActing.AdmittedBy(HttpContext), db.OrgUnitSnapshots);
        if (!MovementApprovalActing.Allows(principalScope, s.LendingOrgUnitId, s.BorrowingOrgUnitId)) return Forbid();
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        if (scope.IsUnrestricted) return null;
        if (!scope.CanAccess(s.LendingOrgUnitId) || !scope.CanAccess(s.BorrowingOrgUnitId))
            return Forbid();
        return null;
    }

    private async Task<IActionResult?> EnsureOrgIdsAssignableAsync(Guid lending, Guid borrowing)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        if (!scope.CanAccess(lending) || !scope.CanAccess(borrowing))
            return Forbid();
        return null;
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Index(string? show = null)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var query = db.LoanAssignmentRequests.AsNoTracking().AsQueryable();
        if (scope.MustFilter)
            query = query.Where(x => scope.AllowedOrgUnitIds.Contains(x.LendingOrgUnitId)
                && scope.AllowedOrgUnitIds.Contains(x.BorrowingOrgUnitId));
        // PLAN-50 (review 1): a reader admitted through a delegation lists inside the principal's stored scope as well.
        if (await MovementApprovalActing.PrincipalScopeAsync(MovementApprovalActing.AdmittedBy(HttpContext), db.OrgUnitSnapshots) is { } principalScope)
        {
            if (principalScope.IsDenied) return Forbid();
            if (principalScope.MustFilter)
                query = query.Where(x => principalScope.AllowedOrgUnitIds.Contains(x.LendingOrgUnitId)
                    && principalScope.AllowedOrgUnitIds.Contains(x.BorrowingOrgUnitId));
        }
        // PLAN-50 (D-IAM-1): the approver's list shows what awaits approval by default.
        if (MovementApprovalUi.PendingOnly(User, show, ViewData))
            query = query.Where(x => x.Status == LoanAssignmentStatus.Pending && !x.IsCancelled);
        return View(await query.OrderByDescending(x => x.StartDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public IActionResult Create() => View(new LoanAssignmentRequest
    {
        StartDate = DateOnly.FromDateTime(DateTime.UtcNow),
        EndDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(6)),
        Status = LoanAssignmentStatus.Pending
    });

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create(LoanAssignmentRequestForm form)
    {
        var model = form.ToEntity();
        // PLAN-72 (review): a period that ends before it starts is no period (G-MOV-14); the decision refuses it too.
        if (model.EndDate < model.StartDate)
            ModelState.AddModelError(nameof(model.EndDate), "فترة الحركة غير صالحة: تاريخ النهاية قبل تاريخ البداية");
        if (!ModelState.IsValid) return View(model);
        if (await EnsureOrgIdsAssignableAsync(model.LendingOrgUnitId, model.BorrowingOrgUnitId) is { } denied) return denied;
        // PLAN-50: always the authenticated caller (as for transfers): a client-supplied value would skew the creator check of the approval.
        model.RequestedBy = ParseUserId(User);
        model.Status = LoanAssignmentStatus.Pending;
        db.LoanAssignmentRequests.Add(model);
        await db.SaveChangesAsync();

        foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Loan, model.Id))
            db.MovementChecklists.Add(step);
        await db.SaveChangesAsync();
        var recorded = await db.MovementChecklists.FirstAsync(c =>
            c.CorrelationId == model.Id && c.Step == MovementChecklistStep.RequestRecorded);
        MovementWorkflowRules.MarkStep(recorded, ParseUserId(User), $"loan:{model.Id}:recorded");
        await db.SaveChangesAsync();

        TempData["Success"] = "تم تسجيل طلب الإعارة";
        return RedirectToAction(nameof(Index));
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Details(Guid id)
    {
        var s = await db.LoanAssignmentRequests
            .Include(x => x.ExecutionRecords)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (await EnsureLoanInScopeAsync(s) is { } denied) return denied;
        // PLAN-72 (P-7): what an approval or an execution would meet now (read without the lock; the decision checks again).
        if (!s.IsCancelled && s.Status is LoanAssignmentStatus.Pending or LoanAssignmentStatus.Approved)
            ViewBag.DecisionPanel = await MovementDecisionUi.PanelAsync(this, db, guard, OpenMovement.From(s));
        ViewBag.Checklist = await db.MovementChecklists.AsNoTracking()
            .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Loan)
            .OrderBy(c => c.Step)
            .ToListAsync();
        return View(s);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Approve(Guid id, string? shownConflicts = null)
    {
        var s = await db.LoanAssignmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (await EnsureLoanInScopeAsync(s) is { } denied) return denied;
        if (s.IsCancelled || s.Status != LoanAssignmentStatus.Pending)
        {
            TempData["Error"] = "الطلب ليس قيد الانتظار";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (§7): the direct role acts in its own name; a delegate on behalf of his principal, or not at all (fail-closed).
        var acting = await MovementApprovalActing.ResolveAsync(actingContext, User, "LoanAssignmentRequest", HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();

        var by = acting.UserId;
        if (by == null)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.CreatorOrPrincipal(acting, s.RequestedBy) is { } onBehalfCreator)
        {
            TempData["Error"] = onBehalfCreator;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.Subject(acting, s.EmployeeId) is { } onBehalfSubject)
        {
            TempData["Error"] = onBehalfSubject;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (s.RequestedBy.HasValue && by.Value == s.RequestedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ اعتماد عمله الخاص.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var sod = new HRManagement.SharedKernel.SeparationOfDuties.SeparationOfDutiesService();
        var sodResult = sod.ValidateAction(
            by.Value, null, "LoanAssignmentRequest", s.Id,
            HRManagement.SharedKernel.SeparationOfDuties.SodAction.Check, s.RequestedBy, null);
        if (sodResult.Allowed && acting.OnBehalfOf is { } principal)
            sodResult = sod.ValidateAction(
                principal.PrincipalUserId, null, "LoanAssignmentRequest", s.Id,
                HRManagement.SharedKernel.SeparationOfDuties.SodAction.Check, s.RequestedBy, null);
        if (!sodResult.Allowed)
        {
            TempData["Error"] = sodResult.DenialReason;
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (P-7): the principal's stored scope applies as well as the delegate's own.
        if (!await MovementApprovalActing.PrincipalScopeAllowsAsync(acting, db.OrgUnitSnapshots, s.LendingOrgUnitId, s.BorrowingOrgUnitId))
            return Forbid();

        // PLAN-72 (P-5): the request is re-read and decided under the employee's lock.
        LoanAssignmentRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.LoanAssignmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                return current is null || current.IsCancelled || current.Status != LoanAssignmentStatus.Pending
                    ? MovementPreparation.Stop("الطلب ليس قيد الانتظار")
                    : MovementPreparation.Proceed(OpenMovement.From(current));
            },
            async ct =>
            {
                current!.Status = LoanAssignmentStatus.Approved;
                var approved = await db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Approved, ct);
                if (approved is not null && !approved.IsCompleted)
                {
                    MovementWorkflowRules.MarkStep(approved, by, $"loan:{current.Id}:approved");
                    MovementApprovalActing.Record(acting, approved);
                }
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم اعتماد الإعارة", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Execute(Guid id, string? shownConflicts = null)
    {
        var s = await db.LoanAssignmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (await EnsureLoanInScopeAsync(s) is { } denied) return denied;

        var by = ParseUserId(User);
        var executedAt = DateTime.UtcNow;
        LoanAssignmentRequest? current = null;
        List<MovementChecklist> checklist = [];
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.LoanAssignmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled)
                    return MovementPreparation.Stop("الطلب ملغى");
                if (current.Status != LoanAssignmentStatus.Approved)
                    return MovementPreparation.Stop("يجب اعتماد الطلب قبل التنفيذ");
                if (!MovementWorkflowRules.IsEffectiveDateReached(current.StartDate))
                    return MovementPreparation.Stop($"لا يمكن تنفيذ الإعارة قبل تاريخ البداية {current.StartDate:yyyy-MM-dd}");
                checklist = await db.MovementChecklists
                    .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Loan)
                    .ToListAsync(ct);
                return MovementWorkflowRules.PreExecuteChecklistComplete(checklist)
                    ? MovementPreparation.Proceed(OpenMovement.From(current))
                    : MovementPreparation.Stop("أكمل خطوات الحوكمة الإلزامية قبل التنفيذ");
            },
            async ct =>
            {
                current!.Status = LoanAssignmentStatus.Active;
                db.MovementExecutionRecords.Add(new MovementExecutionRecord
                {
                    LoanAssignmentRequestId = current.Id,
                    EmployeeId = current.EmployeeId,
                    ExecutedAt = executedAt,
                    Notes = $"تفعيل إعارة من {current.LendingOrgUnitId} إلى {current.BorrowingOrgUnitId}"
                });
                var executedStep = checklist.FirstOrDefault(c => c.Step == MovementChecklistStep.Executed);
                if (executedStep is not null && !executedStep.IsCompleted)
                    MovementWorkflowRules.MarkStep(executedStep, by, $"loan:{current.Id}:executed");

                await publish.Publish<ILoanAssignmentExecuted>(new
                {
                    LoanAssignmentRequestId = current.Id,
                    current.EmployeeId,
                    current.LendingOrgUnitId,
                    current.BorrowingOrgUnitId,
                    StartDate = current.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                    EndDate = current.EndDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                    CorrelationId = Guid.NewGuid(),
                    SourceSystem = "HR.Movements"
                }, ct);
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم تنفيذ الإعارة ونشر الحدث", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Close(Guid id)
    {
        var s = await db.LoanAssignmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (await EnsureLoanInScopeAsync(s) is { } denied) return denied;

        // PLAN-72 (P-5): a close takes the employee's lock and skips the conflict check.
        LoanAssignmentRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.LoanAssignmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled)
                    return MovementPreparation.Stop("الطلب ملغى");
                return current.Status == LoanAssignmentStatus.Closed
                    ? MovementPreparation.Stop("الطلب مغلق مسبقاً")
                    : MovementPreparation.ProceedClosing();
            },
            async ct =>
            {
                current!.Status = LoanAssignmentStatus.Closed;
                var ended = await db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Ended, ct);
                if (ended is not null && !ended.IsCompleted)
                    MovementWorkflowRules.MarkStep(ended, ParseUserId(User), $"loan:{current.Id}:ended");

                await publish.Publish<ILoanAssignmentEnded>(new
                {
                    LoanAssignmentRequestId = current.Id,
                    current.EmployeeId,
                    current.LendingOrgUnitId,
                    current.BorrowingOrgUnitId,
                    EndedAt = DateTime.UtcNow,
                    CorrelationId = Guid.NewGuid(),
                    SourceSystem = "HR.Movements"
                }, ct);
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم إغلاق الإعارة واستعادة الحالة عبر ILoanAssignmentEnded");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var s = await db.LoanAssignmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (await EnsureLoanInScopeAsync(s) is { } denied) return denied;

        // PLAN-72 (P-5): a cancellation takes the employee's lock and skips the conflict check.
        LoanAssignmentRequest? current = null;
        var wasActive = false;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(s, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.LoanAssignmentRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled)
                    return MovementPreparation.Stop("الطلب ملغى مسبقاً");
                if (current.Status is LoanAssignmentStatus.Pending or LoanAssignmentStatus.Approved)
                    return MovementPreparation.ProceedClosing();
                if (current.Status == LoanAssignmentStatus.Active)
                {
                    wasActive = true;
                    return MovementPreparation.ProceedClosing();
                }
                return MovementPreparation.Stop("لا يمكن إلغاء الطلب في حالته الحالية");
            },
            async ct =>
            {
                MovementWorkflowRules.SoftCancelLoan(current!, reason);
                if (wasActive)
                {
                    current!.Status = LoanAssignmentStatus.Closed;
                    await publish.Publish<ILoanAssignmentEnded>(new
                    {
                        LoanAssignmentRequestId = current.Id,
                        current.EmployeeId,
                        current.LendingOrgUnitId,
                        current.BorrowingOrgUnitId,
                        EndedAt = DateTime.UtcNow,
                        CorrelationId = Guid.NewGuid(),
                        SourceSystem = "HR.Movements"
                    }, ct);
                }
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, wasActive
            ? "تم إلغاء الإعارة النشطة مع نشر نهاية الاستعادة"
            : "تم إلغاء طلب الإعارة");
        return RedirectToAction(nameof(Details), new { id });
    }
}

// PLAN-50 (§7): a delegation scoped to another entity type does not reach these screens.
[ApprovalEntityType("PromotionRequest")]
[OrgScopeCentralOnly("only an employee and no employee snapshot in HR.Movements: central for a restricted user (P-9, G-MOV-10)")]
[CentralForScopedPrincipal]
public class PromotionRequestsController(
    MovementsDbContext db,
    IPublishEndpoint publish,
    IHrCoreActiveRegimeClient activeRegimeClient,
    MovementConflictGuard guard,
    PromotionGradeSource grades,
    PromotionEligibilityEvaluator eligibility,
    IMovementPayEstimateClient payroll,
    IApprovalActingContext? actingContext = null) : Controller
{
    /// <summary>
    /// PLAN-74 (P-4, P-5): what refuses a promotion's decision — an old row, a grade that cannot be read or moved since the request, and every
    /// failed eligibility check (all of them, with the rule's measure and source on the panel). Null: the decision may go on.
    /// </summary>
    private async Task<string?> DecisionRefusalAsync(PromotionRequest current, CancellationToken ct)
    {
        var (read, gradeRefusal) = await grades.AtDecisionAsync(current, guard.Today, ct);
        if (gradeRefusal is not null)
            return gradeRefusal;
        var result = await eligibility.EvaluateAsync(current, guard.Today, read, ct);
        return result.Passed ? null : string.Join(" | ", result.Reasons);
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

    /// <summary>PLAN-74 (P-4): the employee's grade and the higher grades for the form (the GET and a refused POST).</summary>
    private async Task LoadGradeStandingAsync(Guid employeeId, DateOnly effectiveDate)
    {
        ViewBag.GradeRead = employeeId == Guid.Empty
            ? null
            : await grades.ReadAsync(employeeId, PromotionGradeSource.AsOf(effectiveDate, guard.Today), HttpContext.RequestAborted);
    }

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Index(string? show = null)
    {
        var query = db.PromotionRequests.AsNoTracking();
        // PLAN-50 (D-IAM-1): the approver's list shows what awaits approval by default.
        if (MovementApprovalUi.PendingOnly(User, show, ViewData))
            query = query.Where(x => x.Status == PromotionRequestStatus.Pending && !x.IsCancelled);
        return View(await query.OrderByDescending(x => x.EffectiveDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    /// <summary>PLAN-74 (P-4): the form shows the employee's grade read from Payroll and offers the higher grades; nothing is typed.</summary>
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create(Guid? employeeId = null)
    {
        var form = new PromotionRequestForm { EmployeeId = employeeId ?? Guid.Empty, EffectiveDate = guard.Today };
        await LoadGradeStandingAsync(form.EmployeeId, form.EffectiveDate);
        return View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create(PromotionRequestForm form)
    {
        var model = form.ToEntity();
        var regimes = await activeRegimeClient.GetActiveRegimesAsync([model.EmployeeId]);
        model.SourceLegalRegimeId = regimes.FirstOrDefault()?.LegalRegimeId;

        var regimeError = PromotionRegimeValidationService.Validate(model);
        if (regimeError is not null)
            ModelState.AddModelError(string.Empty, regimeError);

        // PLAN-74 (P-4): the current grade is read by the server from Payroll (a posted value is never read); the target must be one of
        // the grades Payroll lists as higher, never the employee's own.
        var read = await grades.ReadAsync(model.EmployeeId, PromotionGradeSource.AsOf(model.EffectiveDate, guard.Today), HttpContext.RequestAborted);
        ViewBag.GradeRead = read;
        if (!read.Usable)
        {
            ModelState.AddModelError(string.Empty, read.Refusal!);
        }
        else
        {
            var standing = read.Answer!;
            var higher = standing.HigherGrades.Select(g => g.GradeCode).ToList();
            if (PromotionGradeRules.ValidateTarget(standing.GradeCode!, higher, model.ToGradeCode) is { } targetError)
            {
                ModelState.AddModelError(nameof(PromotionRequestForm.ToGradeCode), targetError);
            }
            else
            {
                var target = standing.HigherGrades.First(g => string.Equals(g.GradeCode, model.ToGradeCode, StringComparison.OrdinalIgnoreCase));
                model.FromGradeCode = standing.GradeCode;
                model.FromGradeNameAr = Truncate(standing.GradeNameAr, PromotionRequest.GradeNameMaxLength);
                model.ToGradeCode = target.GradeCode;
                model.ToGradeNameAr = Truncate(target.GradeNameAr, PromotionRequest.GradeNameMaxLength);
            }
        }

        if (!ModelState.IsValid) return View(form);

        // PLAN-50: always the authenticated caller (as for transfers): a client-supplied value would skew the creator check of the approval.
        var by = ParseUserId(User);
        // PLAN-72 (D-72-1, review): a promotion is open from its submission, so recording one is an opening decision — the employee's
        // lock, his eligibility and the conflict table (a pending promotion meets an open transfer between two regimes).
        model.TenantId = db.CurrentTenantId ?? Guid.Empty;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(model, MovementDecisionMode.Opening),
            _ => Task.FromResult(MovementPreparation.Proceed(OpenMovement.From(model))),
            _ =>
            {
                model.RequestedBy = by;
                model.Status = PromotionRequestStatus.Pending;
                db.PromotionRequests.Add(model);
                foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Promotion, model.Id))
                {
                    if (step.Step == MovementChecklistStep.RequestRecorded)
                        MovementWorkflowRules.MarkStep(step, by, $"promotion:{model.Id}:recorded");
                    db.MovementChecklists.Add(step);
                }
                return Task.FromResult<string?>(null);
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم تسجيل طلب الترفيع");
        if (outcome.Applied)
        {
            // PLAN-74 (P-5): the creation shows the eligibility and does not refuse for it (a request may be recorded ahead of its date);
            // the approval and the execution refuse on any failed check.
            var checks = await eligibility.EvaluateAsync(model, guard.Today, read, HttpContext.RequestAborted);
            if (!checks.Passed)
                TempData["Warning"] = "سُجّل الطلب، وشروط الترفيع غير المستوفاة الآن: " + string.Join(" | ", checks.Reasons);
        }
        if (!outcome.Applied)
        {
            ModelState.AddModelError(string.Empty, TempData["Error"] as string ?? outcome.Message);
            TempData.Remove("Error");
            return View(form);
        }

        return RedirectToAction(nameof(Index));
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Details(Guid id)
    {
        var item = await db.PromotionRequests
            .Include(x => x.ExecutionRecords)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        // PLAN-72 (P-7): what an approval or an execution would meet now (read without the lock; the decision checks again).
        if (!item.IsCancelled && item.Status is PromotionRequestStatus.Pending or PromotionRequestStatus.Approved)
        {
            var panel = await MovementDecisionUi.PanelAsync(this, db, guard, OpenMovement.From(item));
            // PLAN-74 (P-5): each eligibility check, its measure and its source, beside the conflicts (an old row has none to show).
            if (item.CarriesGrades)
            {
                // PLAN-74 (P-8): the estimate — Payroll's live answer while pending, the one stored with the approval after.
                var live = item.Status == PromotionRequestStatus.Pending
                    ? await payroll.EstimatePromotionAsync(item.EmployeeId, item.FromGradeCode!, item.ToGradeCode!, item.EffectiveDate, HttpContext.RequestAborted)
                    : null;
                panel = panel with
                {
                    PromotionChecks = (await eligibility.EvaluateAsync(item, guard.Today, null, HttpContext.RequestAborted)).Outcomes,
                    HoldText = PromotionHoldTexts.Of(item),
                    PayEstimate = TransferPayEstimateView.ForPromotion(item, live),
                };
            }

            ViewBag.DecisionPanel = panel;
        }

        // PLAN-74 (P-7): the execution's attempt — its saga's state and, when it stopped, the reason Payroll gave (the intervention).
        var saga = await PromotionExecution.SagaAsync(db, item, HttpContext.RequestAborted);
        ViewBag.PromotionSaga = saga;
        ViewBag.PromotionRunning = item.Status == PromotionRequestStatus.Approved && await PromotionExecution.RunningAsync(db, item, HttpContext.RequestAborted);
        ViewBag.PromotionIntervention = item.ExecutionId is Guid execution
            ? await db.ProcessInterventions.AsNoTracking()
                .Where(i => i.SagaType == HRManagement.SharedKernel.Entities.SagaTypeNames.Promotion && i.CorrelationId == execution
                            && i.Status == HRManagement.SharedKernel.Entities.ProcessInterventionStatuses.Open)
                .Select(i => i.Reason)
                .FirstOrDefaultAsync(HttpContext.RequestAborted)
            : null;
        // PLAN-74 (P-4): an open request recorded before this plan carries no grade code: it is cancelled and recorded again.
        ViewBag.LegacyNotice = !item.IsCancelled && item.Status is PromotionRequestStatus.Pending or PromotionRequestStatus.Approved && !item.CarriesGrades
            ? PromotionGradeRules.Legacy
            : null;
        ViewBag.Checklist = await db.MovementChecklists.AsNoTracking()
            .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Promotion)
            .OrderBy(c => c.Step)
            .ToListAsync();
        return View(item);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Approve(Guid id, string? shownConflicts = null)
    {
        var item = await db.PromotionRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        if (item.IsCancelled || item.Status != PromotionRequestStatus.Pending)
        {
            TempData["Error"] = "الطلب ليس قيد الانتظار";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (§7): the direct role acts in its own name; a delegate on behalf of his principal, or not at all (fail-closed).
        var acting = await MovementApprovalActing.ResolveAsync(actingContext, User, "PromotionRequest", HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();

        var by = acting.UserId;
        if (by is null)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (MovementApprovalActing.CreatorOrPrincipal(acting, item.RequestedBy) is { } onBehalfCreator)
        {
            TempData["Error"] = onBehalfCreator;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.Subject(acting, item.EmployeeId) is { } onBehalfSubject)
        {
            TempData["Error"] = onBehalfSubject;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (item.RequestedBy.HasValue && by.Value == item.RequestedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ اعتماد عمله الخاص.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-72 (P-5): the request is re-read and decided under the employee's lock.
        PromotionRequest? current = null;
        MovementPayEstimate? estimate = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.PromotionRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled || current.Status != PromotionRequestStatus.Pending)
                    return MovementPreparation.Stop("الطلب ليس قيد الانتظار");
                if (PromotionRegimeValidationService.Validate(current) is { } regimeError)
                    return MovementPreparation.Stop(regimeError);
                // PLAN-74 (P-4, P-5): the grade read again from Payroll, and every eligibility check of the employee's regime.
                if (await DecisionRefusalAsync(current, ct) is { } refusal)
                    return MovementPreparation.Stop(refusal);
                // PLAN-74 (P-8): Payroll's estimate, read again inside the approval and stored with it; unavailable or refused → refused.
                estimate = await payroll.EstimatePromotionAsync(current.EmployeeId, current.FromGradeCode!, current.ToGradeCode!, current.EffectiveDate, ct);
                if (!estimate.Available)
                    return MovementPreparation.Stop(TransferPayEstimateView.UnavailableText);
                if (estimate.Refusal is { } payRefusal)
                    return MovementPreparation.Stop(payRefusal);
                return MovementPreparation.Proceed(OpenMovement.From(current));
            },
            async ct =>
            {
                current!.Status = PromotionRequestStatus.Approved;
                PromotionPayEstimate.StoreWithApproval(current, estimate!, DateTime.UtcNow);
                var approved = await db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Approved, ct);
                if (approved is not null && !approved.IsCompleted)
                {
                    MovementWorkflowRules.MarkStep(approved, by, $"promotion:{current.Id}:approved");
                    MovementApprovalActing.Record(acting, approved);
                }

                // PLAN-74 (P-6): where the regime asks for a vacancy, the position is held through the outbox, in the approval's own
                // transaction; HR.Core confirms or refuses it.
                if (ServiceRegimePromotionRules.GetRules(current.SourceLegalRegimeId) is { RequiresVacancy: true })
                {
                    current.HoldState = PromotionHoldState.Requested;
                    current.HeldPositionId = null;
                    current.HeldPositionCode = null;
                    current.HoldRefusal = null;
                    current.HoldUpdatedAt = DateTime.UtcNow;
                    await publish.Publish<IHoldPromotionPosition>(new
                    {
                        PromotionRequestId = current.Id,
                        current.EmployeeId,
                        ToGradeCode = current.ToGradeCode!,
                        current.EffectiveDate,
                        CorrelationId = CorrelationIdFlow.Get(),
                        TenantId = TenantIdFlow.Get(),
                    }, ct);
                }
                else
                {
                    current.HoldState = PromotionHoldState.None;
                }

                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم اعتماد الترفيع", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-74 (P-7): the execution starts a saga with Payroll as its party, through the outbox inside the guard, after the last checks (the
    /// status, the date reached, the hold confirmed, the grade unchanged, the eligibility, the checklist, no attempt running). The request
    /// stays «معتمد» while the saga runs; it is executed when Payroll has applied (<c>PromotionExecutedConsumer</c>).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Execute(Guid id, string? shownConflicts = null)
    {
        var item = await db.PromotionRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();

        var executedAt = DateTime.UtcNow;
        PromotionRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.PromotionRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled || current.Status != PromotionRequestStatus.Approved)
                    return MovementPreparation.Stop("يجب اعتماد الطلب قبل التنفيذ");
                // A second execution of a running or completed attempt does nothing.
                if (await PromotionExecution.BlockingAsync(db, current, ct) is { } blocking)
                    return MovementPreparation.Stop(blocking);
                if (!MovementWorkflowRules.IsEffectiveDateReached(current.EffectiveDate))
                    return MovementPreparation.Stop($"لا يمكن تنفيذ الترفيع قبل تاريخ النفاذ {current.EffectiveDate:yyyy-MM-dd}");
                // PLAN-74 (P-6): where the regime asks for a vacancy, the execution waits for HR.Core's confirmed hold.
                if (ServiceRegimePromotionRules.GetRules(current.SourceLegalRegimeId) is { RequiresVacancy: true }
                    && current.HoldState != PromotionHoldState.Held)
                    return MovementPreparation.Stop(PromotionHoldTexts.Waiting);
                // PLAN-74 (P-8): the estimate the approval stored is what Payroll compares; without it nothing is applied.
                if (current.PayEstimatedAt is null)
                    return MovementPreparation.Stop(PromotionExecution.NoEstimate);
                // PLAN-74 (P-4, P-5): the grade read again from Payroll, and every eligibility check of the employee's regime.
                if (await DecisionRefusalAsync(current, ct) is { } refusal)
                    return MovementPreparation.Stop(refusal);
                // Review L1: Payroll's estimate read again — a result other than the approved one (a month settled since the approval)
                // stops here, before Payroll is asked to apply it and refuses.
                var fresh = await payroll.EstimatePromotionAsync(current.EmployeeId, current.FromGradeCode!, current.ToGradeCode!, current.EffectiveDate, ct);
                if (!fresh.Available)
                    return MovementPreparation.Stop(TransferPayEstimateView.UnavailableText);
                if (fresh.Refusal is { } payRefusal)
                    return MovementPreparation.Stop(payRefusal);
                if (!PromotionPayEstimate.MatchesApproval(current, fresh))
                    return MovementPreparation.Stop(PromotionPayEstimate.ChangedSinceApproval);
                var checklist = await db.MovementChecklists
                    .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Promotion)
                    .ToListAsync(ct);
                return MovementWorkflowRules.PreExecuteChecklistComplete(checklist)
                    ? MovementPreparation.Proceed(OpenMovement.From(current))
                    : MovementPreparation.Stop("أكمل خطوات الحوكمة الإلزامية قبل التنفيذ");
            },
            async ct =>
            {
                PromotionExecution.NextAttempt(current!, executedAt);
                await publish.Publish<IStartPromotionSaga>(PromotionExecution.StartMessage(current!, executedAt), ct);
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, PromotionExecution.Started, shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-74 (P-10): the approver rejects a pending promotion with a required reason, stored with who and when — under the approval's policy
    /// and PLAN-50's acting rules (never the creator, never the subject), through the guard as a closing decision; a hold is released.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Reject(Guid id, string? reason)
    {
        var item = await db.PromotionRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        if (MovementWorkflowRules.DecisionReason(reason) is not { } stored)
        {
            TempData["Error"] = MovementWorkflowRules.RejectionReasonRequired;
            return RedirectToAction(nameof(Details), new { id });
        }

        var acting = await MovementApprovalActing.ResolveAsync(actingContext, User, "PromotionRequest", HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();
        if (acting.UserId is not Guid by)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن";
            return RedirectToAction(nameof(Details), new { id });
        }

        if ((MovementApprovalActing.CreatorOrPrincipal(acting, item.RequestedBy) ?? MovementApprovalActing.Subject(acting, item.EmployeeId)) is { } onBehalf)
        {
            TempData["Error"] = onBehalf;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (item.RequestedBy.HasValue && by == item.RequestedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ رفض عمله الخاص.";
            return RedirectToAction(nameof(Details), new { id });
        }

        PromotionRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.PromotionRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                return current is { IsCancelled: false, Status: PromotionRequestStatus.Pending }
                    ? MovementPreparation.ProceedClosing()
                    : MovementPreparation.Stop("الطلب ليس قيد الانتظار");
            },
            async ct =>
            {
                MovementWorkflowRules.Reject(current!, by, stored, DateTime.UtcNow);
                await PromotionClosing.ReleaseHoldAsync(current!, publish, "رُفض طلب الترفيع", ct);
                MovementWorkflowRules.CloseChecklist(await PromotionClosing.ChecklistAsync(db, current!.Id, ct), "أُغلق برفض الطلب");
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم رفض طلب الترفيع");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-74 (P-10): the recorder cancels a pending or approved promotion with a required reason, through the guard as a closing decision;
    /// its hold is released in the same transaction. An execution that runs is cancelled through its intervention (P-7); an executed
    /// promotion has no cancel (undoing it is a new decision).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var item = await db.PromotionRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        if (MovementWorkflowRules.DecisionReason(reason) is not { } stored)
        {
            TempData["Error"] = MovementWorkflowRules.CancellationReasonRequired;
            return RedirectToAction(nameof(Details), new { id });
        }

        var by = ParseUserId(User);
        PromotionRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.PromotionRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is not { IsCancelled: false, Status: PromotionRequestStatus.Pending or PromotionRequestStatus.Approved })
                    return MovementPreparation.Stop("لا يمكن إلغاء الطلب في حالته الحالية");
                return await PromotionExecution.BlockingAsync(db, current, ct) switch
                {
                    null => MovementPreparation.ProceedClosing(),
                    PromotionExecution.Applied => MovementPreparation.Stop(PromotionExecution.Applied),
                    _ => MovementPreparation.Stop(PromotionClosing.RunningCancelThroughIntervention),
                };
            },
            async ct =>
            {
                MovementWorkflowRules.Cancel(current!, by, stored, DateTime.UtcNow);
                await PromotionClosing.ReleaseHoldAsync(current!, publish, "أُلغي طلب الترفيع", ct);
                MovementWorkflowRules.CloseChecklist(await PromotionClosing.ChecklistAsync(db, current!.Id, ct), "أُغلق بإلغاء الطلب");
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم إلغاء طلب الترفيع");
        return RedirectToAction(nameof(Details), new { id });
    }
}

// PLAN-50 (§7): a delegation scoped to another entity type does not reach these screens.
[ApprovalEntityType("DelegationRequest")]
[OrgScopeCentralOnly("only an employee and no employee snapshot in HR.Movements: central for a restricted user (P-9, G-MOV-10)")]
[CentralForScopedPrincipal]
public class DelegationRequestsController(MovementsDbContext db, IPublishEndpoint publish, MovementConflictGuard guard, IApprovalActingContext? actingContext = null) : Controller
{
    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Index(string? show = null)
    {
        var query = db.DelegationRequests.AsNoTracking();
        // PLAN-50 (D-IAM-1): the approver's list shows what awaits approval by default.
        if (MovementApprovalUi.PendingOnly(User, show, ViewData))
            query = query.Where(x => x.Status == DelegationRequestStatus.Pending && !x.IsCancelled);
        return View(await query.OrderByDescending(x => x.StartDate).Take(SearchFilterBase.MaxPageSize).ToListAsync());
    }

    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public IActionResult Create() => View(new DelegationRequest
    {
        StartDate = DateOnly.FromDateTime(DateTime.UtcNow),
        EndDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(3)),
        Status = DelegationRequestStatus.Pending
    });

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Create(DelegationRequestForm form)
    {
        var model = form.ToEntity();
        // PLAN-72 (review): a period that ends before it starts is no period (G-MOV-14); the decision refuses it too.
        if (model.EndDate < model.StartDate)
            ModelState.AddModelError(nameof(model.EndDate), "فترة الحركة غير صالحة: تاريخ النهاية قبل تاريخ البداية");
        var regimeError = MovementRegimeValidationService.ValidatePreservingMovement("delegation", null);
        if (regimeError is not null)
            ModelState.AddModelError(string.Empty, regimeError);

        if (!ModelState.IsValid) return View(model);

        // PLAN-50: always the authenticated caller (as for transfers): a client-supplied value would skew the creator check of the approval.
        model.RequestedBy = ParseUserId(User);
        model.Status = DelegationRequestStatus.Pending;
        db.DelegationRequests.Add(model);
        await db.SaveChangesAsync();

        foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Delegation, model.Id))
            db.MovementChecklists.Add(step);
        await db.SaveChangesAsync();

        var recorded = await db.MovementChecklists.FirstAsync(c =>
            c.CorrelationId == model.Id && c.Step == MovementChecklistStep.RequestRecorded);
        MovementWorkflowRules.MarkStep(recorded, ParseUserId(User), $"delegation:{model.Id}:recorded");
        await db.SaveChangesAsync();

        TempData["Success"] = "تم تسجيل طلب الندب";
        return RedirectToAction(nameof(Index));
    }

    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Details(Guid id)
    {
        var item = await db.DelegationRequests
            .Include(x => x.ExecutionRecords)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        // PLAN-72 (P-7): what an approval or an execution would meet now (read without the lock; the decision checks again).
        if (!item.IsCancelled && item.Status is DelegationRequestStatus.Pending or DelegationRequestStatus.Approved)
            ViewBag.DecisionPanel = await MovementDecisionUi.PanelAsync(this, db, guard, OpenMovement.From(item));
        ViewBag.Checklist = await db.MovementChecklists.AsNoTracking()
            .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Delegation)
            .OrderBy(c => c.Step)
            .ToListAsync();
        return View(item);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Approve(Guid id, string? shownConflicts = null)
    {
        var item = await db.DelegationRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        if (item.IsCancelled || item.Status != DelegationRequestStatus.Pending)
        {
            TempData["Error"] = "الطلب ليس قيد الانتظار";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-50 (§7): the direct role acts in its own name; a delegate on behalf of his principal, or not at all (fail-closed).
        var acting = await MovementApprovalActing.ResolveAsync(actingContext, User, "DelegationRequest", HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();

        var by = acting.UserId;
        if (by is null)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (MovementApprovalActing.CreatorOrPrincipal(acting, item.RequestedBy) is { } onBehalfCreator)
        {
            TempData["Error"] = onBehalfCreator;
            return RedirectToAction(nameof(Details), new { id });
        }
        if (MovementApprovalActing.Subject(acting, item.EmployeeId) is { } onBehalfSubject)
        {
            TempData["Error"] = onBehalfSubject;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (item.RequestedBy.HasValue && by.Value == item.RequestedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ اعتماد عمله الخاص.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // PLAN-72 (P-5): the request is re-read and decided under the employee's lock.
        DelegationRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.DelegationRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                return current is null || current.IsCancelled || current.Status != DelegationRequestStatus.Pending
                    ? MovementPreparation.Stop("الطلب ليس قيد الانتظار")
                    : MovementPreparation.Proceed(OpenMovement.From(current));
            },
            async ct =>
            {
                current!.Status = DelegationRequestStatus.Approved;
                var approved = await db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Approved, ct);
                if (approved is not null && !approved.IsCompleted)
                {
                    MovementWorkflowRules.MarkStep(approved, by, $"delegation:{current.Id}:approved");
                    MovementApprovalActing.Record(acting, approved);
                }
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم اعتماد الندب", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Execute(Guid id, string? shownConflicts = null)
    {
        var item = await db.DelegationRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();

        var executedAt = DateTime.UtcNow;
        var by = ParseUserId(User);
        DelegationRequest? current = null;
        List<MovementChecklist> checklist = [];
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Opening),
            async ct =>
            {
                current = await db.DelegationRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled || current.Status != DelegationRequestStatus.Approved)
                    return MovementPreparation.Stop("يجب اعتماد الطلب قبل التنفيذ");
                if (!MovementWorkflowRules.IsEffectiveDateReached(current.StartDate))
                    return MovementPreparation.Stop($"لا يمكن تنفيذ الندب قبل تاريخ البداية {current.StartDate:yyyy-MM-dd}");
                checklist = await db.MovementChecklists
                    .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Delegation)
                    .ToListAsync(ct);
                return MovementWorkflowRules.PreExecuteChecklistComplete(checklist)
                    ? MovementPreparation.Proceed(OpenMovement.From(current))
                    : MovementPreparation.Stop("أكمل خطوات الحوكمة الإلزامية قبل التنفيذ");
            },
            async ct =>
            {
                current!.Status = DelegationRequestStatus.Active;
                db.MovementExecutionRecords.Add(new MovementExecutionRecord
                {
                    DelegationRequestId = current.Id,
                    EmployeeId = current.EmployeeId,
                    ExecutedAt = executedAt,
                    Notes = $"تفعيل ندب لدى {current.HostOrg}"
                });
                var executedStep = checklist.FirstOrDefault(c => c.Step == MovementChecklistStep.Executed);
                if (executedStep is not null && !executedStep.IsCompleted)
                    MovementWorkflowRules.MarkStep(executedStep, by, $"delegation:{current.Id}:executed");

                // PLAN-40 (class A): staged in the outbox, so the event commits with the execution in the guard's transaction.
                await MovementExecutedEvents.PublishDelegationExecutedAsync(db, publish, current, by, ct: ct);
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم تنفيذ الندب ونشر الحدث", shownConflicts);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Close(Guid id)
    {
        var item = await db.DelegationRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();

        // PLAN-72 (P-5): a close takes the employee's lock and skips the conflict check.
        DelegationRequest? current = null;
        var wasActive = false;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.DelegationRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is null || current.IsCancelled
                    || current.Status is DelegationRequestStatus.Closed or DelegationRequestStatus.Rejected or DelegationRequestStatus.Cancelled)
                    return MovementPreparation.Stop("الطلب مغلق أو ملغى");
                wasActive = current.Status == DelegationRequestStatus.Active;
                return MovementPreparation.ProceedClosing();
            },
            async ct =>
            {
                current!.Status = DelegationRequestStatus.Closed;
                // PLAN-74 (P-9): an active delegation's end reaches HR.Core (its record closes), staged with the close.
                if (wasActive)
                    await MovementExecutedEvents.PublishDelegationEndedAsync(db, publish, current, "Closed", ParseUserId(User), ct);
                var ended = await db.MovementChecklists.FirstOrDefaultAsync(c =>
                    c.CorrelationId == current.Id && c.Step == MovementChecklistStep.Ended, ct);
                if (ended is not null && !ended.IsCompleted)
                    MovementWorkflowRules.MarkStep(ended, ParseUserId(User), $"delegation:{current.Id}:ended");
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم إغلاق الندب");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-74 (P-10): the approver rejects a pending delegation with a required reason, stored with who and when — the approval's policy and
    /// PLAN-50's acting rules, through the guard as a closing decision.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrManagementApprove)]
    [ModulePolicyOverride(HrManagementPolicies.HrMovementsApprovalAccess)]
    public async Task<IActionResult> Reject(Guid id, string? reason)
    {
        var item = await db.DelegationRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        if (MovementWorkflowRules.DecisionReason(reason) is not { } stored)
        {
            TempData["Error"] = MovementWorkflowRules.RejectionReasonRequired;
            return RedirectToAction(nameof(Details), new { id });
        }

        var acting = await MovementApprovalActing.ResolveAsync(actingContext, User, "DelegationRequest", HttpContext.RequestAborted);
        if (!acting.MayAct)
            return Forbid();
        if (acting.UserId is not Guid by)
        {
            TempData["Error"] = "تعذر تحديد هوية المعتمد من التوكن";
            return RedirectToAction(nameof(Details), new { id });
        }

        if ((MovementApprovalActing.CreatorOrPrincipal(acting, item.RequestedBy) ?? MovementApprovalActing.Subject(acting, item.EmployeeId)) is { } onBehalf)
        {
            TempData["Error"] = onBehalf;
            return RedirectToAction(nameof(Details), new { id });
        }

        if (item.RequestedBy.HasValue && by == item.RequestedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ رفض عمله الخاص.";
            return RedirectToAction(nameof(Details), new { id });
        }

        DelegationRequest? current = null;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.DelegationRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                return current is { IsCancelled: false, Status: DelegationRequestStatus.Pending }
                    ? MovementPreparation.ProceedClosing()
                    : MovementPreparation.Stop("الطلب ليس قيد الانتظار");
            },
            async ct =>
            {
                MovementWorkflowRules.Reject(current!, by, stored, DateTime.UtcNow);
                MovementWorkflowRules.CloseChecklist(await db.MovementChecklists
                    .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Delegation).ToListAsync(ct), "أُغلق برفض الطلب");
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, "تم رفض طلب الندب");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-74 (P-10): the recorder cancels a pending, approved or active delegation with a required reason, through the guard as a closing
    /// decision; cancelling an active one publishes <c>IDelegationEnded</c> (HR.Core closes its record) in the same transaction.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrMovementsWrite)]
    public async Task<IActionResult> Cancel(Guid id, string? reason)
    {
        var item = await db.DelegationRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item is null) return NotFound();
        if (MovementWorkflowRules.DecisionReason(reason) is not { } stored)
        {
            TempData["Error"] = MovementWorkflowRules.CancellationReasonRequired;
            return RedirectToAction(nameof(Details), new { id });
        }

        var by = ParseUserId(User);
        DelegationRequest? current = null;
        var wasActive = false;
        var outcome = await guard.ExecuteAtomicAsync(
            MovementDecisionUi.Decision(item, MovementDecisionMode.Closing),
            async ct =>
            {
                current = await db.DelegationRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (current is not { IsCancelled: false, Status: DelegationRequestStatus.Pending or DelegationRequestStatus.Approved or DelegationRequestStatus.Active })
                    return MovementPreparation.Stop("لا يمكن إلغاء الطلب في حالته الحالية");
                wasActive = current.Status == DelegationRequestStatus.Active;
                return MovementPreparation.ProceedClosing();
            },
            async ct =>
            {
                MovementWorkflowRules.Cancel(current!, by, stored, DateTime.UtcNow);
                if (wasActive)
                    await MovementExecutedEvents.PublishDelegationEndedAsync(db, publish, current!, "Cancelled", by, ct);
                MovementWorkflowRules.CloseChecklist(await db.MovementChecklists
                    .Where(c => c.CorrelationId == id && c.MovementKind == MovementKind.Delegation).ToListAsync(ct), "أُغلق بإلغاء الطلب");
                return null;
            },
            HttpContext.RequestAborted);

        await MovementDecisionUi.AnswerAsync(this, db, outcome, wasActive ? "تم إلغاء الندب النشط وإغلاق سجله" : "تم إلغاء طلب الندب");
        return RedirectToAction(nameof(Details), new { id });
    }
}
