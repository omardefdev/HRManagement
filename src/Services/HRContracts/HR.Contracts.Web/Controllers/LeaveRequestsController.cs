using System.Security.Claims;
using FluentValidation;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Application.Models;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HR.Contracts.Web.ViewModels;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Enums;
using HRManagement.ServiceDefaults.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Contracts.Web.Controllers;

// PLAN-51 (§4, P-6): reads name the module policy (the management approver reads HR.Contracts); every write names HrContracts.Write or HrContracts.Approve.
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.LeaveRequest), OutOfScope = OrgScopeAnswer.Forbid)]
public class LeaveRequestsController : Controller
{
    private readonly IMediator _mediator;
    private readonly ContractsDbContext _db;
    private readonly IHrCoreLookupClient _hrCoreLookup;
    private readonly HR.Contracts.Application.Services.LeaveIntegrityService _integrity;

    public LeaveRequestsController(
        IMediator mediator,
        ContractsDbContext db,
        IHrCoreLookupClient hrCoreLookup,
        HR.Contracts.Application.Services.LeaveIntegrityService integrity)
    {
        _mediator = mediator;
        _db = db;
        _hrCoreLookup = hrCoreLookup;
        _integrity = integrity;
    }

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    /// <summary>PLAN-71 (§6, P-9): the list — filters, scope and page in one query, the total counted there; nothing filtered in memory.</summary>
    public async Task<IActionResult> Index(ApprovalStatus? status, LeaveType? leaveType, Guid? employeeId, DateOnly? from, DateOnly? to, int page = 1)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var result = await _mediator.Send(new GetLeaveRequestsQuery(
            new LeaveRequestFilter(status, leaveType, employeeId, from, to),
            scope.MustFilter ? scope.AllowedOrgUnitIds.ToList() : null,
            page,
            PageSize));

        ViewBag.StatusFilter = status;
        ViewBag.LeaveTypeFilter = leaveType;
        ViewBag.EmployeeId = employeeId;
        ViewBag.From = from;
        ViewBag.To = to;
        var nameIds = result.Items.Select(x => x.EmployeeId).ToList();
        if (employeeId.HasValue)
            nameIds.Add(employeeId.Value);
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(nameIds);
        return View(result);
    }

    /// <summary>The list's page size.</summary>
    public const int PageSize = 50;

    /// <summary>
    /// PLAN-71 (§6, P-9): «بانتظار اعتمادي» — the pending requests in the caller's scope that he may decide (not his own leave, not one he
    /// recorded), oldest first, paged in the query.
    /// </summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    public async Task<IActionResult> Pending(int page = 1)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var result = await _mediator.Send(new GetPendingForApproverQuery(
            ParseUserId(User),
            HrOrgScopeVisibility.GetEmployeeId(User),
            scope.MustFilter ? scope.AllowedOrgUnitIds.ToList() : null,
            page,
            PageSize));
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(result.Items.Select(x => x.EmployeeId));
        return View(result);
    }

    // ---- PLAN-71 (§1, P-10): the integrity report, and repairs by two people ----

    /// <summary>The approved requests with a broken transaction or no Debit line, in the caller's scope, oldest start first.</summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    public async Task<IActionResult> Integrity(int page = 1, CancellationToken ct = default)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var report = await _integrity.ReportAsync(scope.MustFilter ? scope.AllowedOrgUnitIds.ToList() : null, page, PageSize, ct);
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(report.Items.Select(i => i.EmployeeId));
        return View(report);
    }

    /// <summary>Records the repair of one request's problem (Pending), with a reason; another person decides it.</summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordRepair(Guid id, LeaveIntegrityKind kind, string? reason, CancellationToken ct)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(id);
        if (denied is not null) return denied;
        if (ParseUserId(User) is not Guid maker) return Forbid();
        var (repairId, error) = await _integrity.RecordAsync(id, kind, reason, maker, ct);
        if (repairId is null && error is null) return NotFound();
        TempData[error is null ? "Success" : "Error"] = error ?? "سُجّل الإصلاح وهو بانتظار اعتماد موظف آخر";
        return RedirectToAction(nameof(Integrity));
    }

    /// <summary>The repairs that wait, in the caller's scope, without the caller's own, oldest first.</summary>
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    public async Task<IActionResult> Repairs(CancellationToken ct)
    {
        var me = ParseUserId(User);
        var rows = await (await _db.LeaveRequestRepairs.AsNoTracking()
                .Where(r => r.State == LeaveAdjustmentState.Pending && r.MakerId != me)
                .InOrgScopeAsync(HttpContext, _db))
            .OrderBy(r => r.CreatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync(ct);
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(rows.Select(r => r.EmployeeId));
        return View(rows);
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeId(typeof(HR.Contracts.Domain.Entities.LeaveRequestRepair))]
    public async Task<IActionResult> ApproveRepair(Guid id, CancellationToken ct)
    {
        if (ParseUserId(User) is not Guid approver) return Forbid();
        var (ok, error) = await _integrity.ApproveAsync(id, approver, ct);
        if (!ok && error is null) return NotFound();
        TempData[ok ? "Success" : "Error"] = ok ? "اعتُمد الإصلاح ونُفّذ" : error;
        return RedirectToAction(nameof(Repairs));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [OrgScopeId(typeof(HR.Contracts.Domain.Entities.LeaveRequestRepair))]
    public async Task<IActionResult> RejectRepair(Guid id, CancellationToken ct)
    {
        if (ParseUserId(User) is not Guid decider) return Forbid();
        var (ok, error) = await _integrity.RejectAsync(id, decider, ct);
        if (!ok && error is null) return NotFound();
        TempData[ok ? "Success" : "Error"] = ok ? "رُفض الإصلاح" : error;
        return RedirectToAction(nameof(Repairs));
    }

    private async Task<Dictionary<Guid, string>> ResolveEmployeeNamesAsync(IEnumerable<Guid> ids)
    {
        var result = ids.Distinct().ToDictionary(id => id, _ => "غير متاح");
        try
        {
            foreach (var row in await _hrCoreLookup.GetEmployeesByIdsAsync(result.Keys.ToList()))
                result[row.Id] = row.Label;
        }
        catch (Exception ex)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<LeaveRequestsController>>()
                .LogWarning(ex, "Employee name lookup failed for leave requests.");
        }
        return result;
    }

    public IActionResult Create() => View(new LeaveRequestViewModel());

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LeaveRequestViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        try
        {
            await _mediator.Send(new CreateLeaveRequestCommand(Map(vm)));
            TempData["Success"] = "تم تسجيل طلب الإجازة";
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Sentence());
            return View(vm);
        }
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(id);
        if (denied is not null) return denied;
        var e = await _mediator.Send(new GetLeaveRequestByIdQuery(id));
        if (e == null) return NotFound();

        return View(new LeaveRequestViewModel
        {
            Id = e.Id,
            EmployeeId = e.EmployeeId,
            LeaveType = e.LeaveType,
            StartDate = e.StartDate,
            EndDate = e.EndDate,
            DurationDays = e.DurationDays,
            Status = e.Status,
            ApprovedBy = e.ApprovedBy,
            Notes = e.Notes
        });
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, LeaveRequestViewModel vm)
    {
        if (vm.Id != id) return BadRequest();
        var (denied, _) = await EnsureLeaveInScopeAsync(id);
        if (denied is not null) return denied;
        if (!ModelState.IsValid) return View(vm);
        try
        {
            var updated = await _mediator.Send(new UpdateLeaveRequestCommand(id, Map(vm)));
            if (!updated) return NotFound();
            TempData["Success"] = "تم التحديث";
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Sentence());
            return View(vm);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    public async Task<IActionResult> Cancel(Guid id)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(id);
        if (denied is not null) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new CancelLeaveRequestCommand(id, by));
        if (!result.Success)
        {
            if (result.Error is null) return NotFound();
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = "تم إلغاء طلب الإجازة وإعادة الرصيد";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(id);
        if (denied is not null) return denied;
        var deleted = await _mediator.Send(new DeleteLeaveRequestCommand(id));
        if (!deleted) return NotFound();
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [Idempotent]
    public async Task<IActionResult> Approve(Guid id)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(id);
        if (denied is not null) return denied;
        var by = ParseUserId(User);
        // PLAN-49: the approver's own employee record, for the policy fact isSelfApproval (a leave recorded for him by somebody else).
        var result = await _mediator.Send(new ApproveLeaveRequestCommand(id, by, HrOrgScopeVisibility.GetEmployeeId(User)));
        if (!result.Success)
        {
            if (result.Error is null) return NotFound();
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = "تم اعتماد طلب الإجازة";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(Guid id)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(id);
        if (denied is not null) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new RejectLeaveRequestCommand(id, by));
        if (!result.Success)
        {
            if (result.Error is null) return NotFound();
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = "تم رفض طلب الإجازة";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveAjax([FromBody] AjaxIdRequest req)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(req.Id);
        if (denied is not null) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new ApproveLeaveRequestCommand(req.Id, by, HrOrgScopeVisibility.GetEmployeeId(User)));
        if (!result.Success)
            return result.Error is null ? NotFound() : BadRequest(new { message = result.Error });
        return Ok(new { success = true, message = "تم اعتماد طلب الإجازة" });
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectAjax([FromBody] AjaxIdRequest req)
    {
        var (denied, _) = await EnsureLeaveInScopeAsync(req.Id);
        if (denied is not null) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new RejectLeaveRequestCommand(req.Id, by));
        if (!result.Success)
            return result.Error is null ? NotFound() : BadRequest(new { message = result.Error });
        return Ok(new { success = true, message = "تم رفض طلب الإجازة" });
    }


    private async Task<(IActionResult? Denied, Guid? OrgUnitId)> EnsureLeaveInScopeAsync(Guid id)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return (Forbid(), null);
        var e = await _mediator.Send(new GetLeaveRequestByIdQuery(id));
        if (e is null) return (NotFound(), null);
        if (!scope.CanAccess(e.OrgUnitId)) return (Forbid(), e.OrgUnitId);
        return (null, e.OrgUnitId);
    }

    private static LeaveRequestDto Map(LeaveRequestViewModel vm) =>
        new(vm.Id, vm.EmployeeId, vm.LeaveType, vm.StartDate, vm.EndDate, vm.DurationDays, vm.Status, vm.ApprovedBy, vm.Notes);
}

public record AjaxIdRequest(Guid Id);

