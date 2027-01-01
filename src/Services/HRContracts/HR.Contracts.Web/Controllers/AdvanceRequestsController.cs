using System.Security.Claims;
using FluentValidation;
using HR.Contracts.Application.Features.AdvanceRequests;
using HR.Contracts.Application.Models;
using HR.Contracts.Infrastructure.Data;
using HRManagement.SharedKernel.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HR.Contracts.Web.ViewModels;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Web.Controllers;

// PLAN-51 (§4, P-6): reads name the module policy (the management approver reads HR.Contracts); every write names HrContracts.Write or HrContracts.Approve.
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.AdvanceRequest), OutOfScope = OrgScopeAnswer.Forbid)]
public class AdvanceRequestsController : Controller
{
    private readonly IMediator _mediator;
    private readonly ContractsDbContext _db;
    private readonly IHrCoreLookupClient _hrCoreLookup;

    public AdvanceRequestsController(
        IMediator mediator,
        ContractsDbContext db,
        IHrCoreLookupClient hrCoreLookup)
    {
        _mediator = mediator;
        _db = db;
        _hrCoreLookup = hrCoreLookup;
    }

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }

    public async Task<IActionResult> Index(ApprovalStatus? status, Guid? employeeId)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var items = await _mediator.Send(new GetAdvanceRequestsQuery());
        if (scope.MustFilter)
            items = items.Where(x => x.OrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(x.OrgUnitId.Value)).ToList();
        if (status.HasValue)
            items = items.Where(x => x.Status == status.Value).ToList();
        if (employeeId.HasValue)
            items = items.Where(x => x.EmployeeId == employeeId.Value).ToList();

        ViewBag.StatusFilter = status;
        ViewBag.EmployeeId = employeeId;
        var nameIds = items.Select(x => x.EmployeeId).ToList();
        if (employeeId.HasValue)
            nameIds.Add(employeeId.Value);
        ViewBag.EmployeeNames = await ResolveEmployeeNamesAsync(nameIds);
        return View(items);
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
            HttpContext.RequestServices.GetRequiredService<ILogger<AdvanceRequestsController>>()
                .LogWarning(ex, "Employee name lookup failed for advance requests.");
        }
        return result;
    }

    public IActionResult Create() => View(new AdvanceRequestViewModel());

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AdvanceRequestViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        try
        {
            await _mediator.Send(new CreateAdvanceRequestCommand(Map(vm)));
            TempData["Success"] = "تم تسجيل طلب السلفة";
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
        if (await EnsureAdvanceInScopeAsync(id) is { } denied) return denied;
        var e = await _mediator.Send(new GetAdvanceRequestByIdQuery(id));
        if (e == null) return NotFound();

        return View(new AdvanceRequestViewModel
        {
            Id = e.Id,
            EmployeeId = e.EmployeeId,
            Amount = e.Amount,
            Reason = e.Reason,
            Status = e.Status,
            ApprovedBy = e.ApprovedBy
        });
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, AdvanceRequestViewModel vm)
    {
        if (vm.Id != id) return BadRequest();
        if (await EnsureAdvanceInScopeAsync(id) is { } denied) return denied;
        if (!ModelState.IsValid) return View(vm);
        try
        {
            var updated = await _mediator.Send(new UpdateAdvanceRequestCommand(id, Map(vm)));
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

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (await EnsureAdvanceInScopeAsync(id) is { } denied) return denied;
        var deleted = await _mediator.Send(new DeleteAdvanceRequestCommand(id));
        if (!deleted) return NotFound();
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    public async Task<IActionResult> Approve(Guid id)
    {
        if (await EnsureAdvanceInScopeAsync(id) is { } denied) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new ApproveAdvanceRequestCommand(id, by));
        if (!result.Success)
        {
            if (result.Error is null) return NotFound();
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = "تم اعتماد طلب السلفة";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(Guid id)
    {
        if (await EnsureAdvanceInScopeAsync(id) is { } denied) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new RejectAdvanceRequestCommand(id, by));
        if (!result.Success)
        {
            if (result.Error is null) return NotFound();
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        TempData["Success"] = "تم رفض طلب السلفة";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveAjax([FromBody] AjaxIdRequest req)
    {
        if (await EnsureAdvanceInScopeAsync(req.Id) is { } denied) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new ApproveAdvanceRequestCommand(req.Id, by));
        if (!result.Success)
            return result.Error is null ? NotFound() : BadRequest(new { message = result.Error });
        return Ok(new { success = true, message = "تم اعتماد طلب السلفة" });
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsApprove)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectAjax([FromBody] AjaxIdRequest req)
    {
        if (await EnsureAdvanceInScopeAsync(req.Id) is { } denied) return denied;
        var by = ParseUserId(User);
        var result = await _mediator.Send(new RejectAdvanceRequestCommand(req.Id, by));
        if (!result.Success)
            return result.Error is null ? NotFound() : BadRequest(new { message = result.Error });
        return Ok(new { success = true, message = "تم رفض طلب السلفة" });
    }


    private async Task<IActionResult?> EnsureAdvanceInScopeAsync(Guid id)
    {
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (scope.IsDenied) return Forbid();
        var e = await _mediator.Send(new GetAdvanceRequestByIdQuery(id));
        if (e is null) return NotFound();
        if (!scope.CanAccess(e.OrgUnitId)) return Forbid();
        return null;
    }

    private static AdvanceRequestDto Map(AdvanceRequestViewModel vm) =>
        new(vm.Id, vm.EmployeeId, vm.Amount, vm.Reason, vm.Status, vm.ApprovedBy);
}
