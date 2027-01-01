using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using HR.Contracts.Application.Features.CommencementRecords;
using HR.Contracts.Application.Features.Lookup;
using HR.Contracts.Application.Models;
using Microsoft.AspNetCore.Mvc;
using HR.Contracts.Web.ViewModels;
using MediatR;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Input;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Web.Controllers;

// PLAN-51 (§4, P-6): reads name the module policy (the management approver reads HR.Contracts); every write names HrContracts.Write or HrContracts.Approve.
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.CommencementRecord), OutOfScope = OrgScopeAnswer.Forbid)]
public class CommencementRecordsController : Controller
{
    private readonly IMediator _mediator;
    private readonly IHrCoreLookupClient _hrCoreLookup;
    private readonly ContractsDbContext _db;

    public CommencementRecordsController(IMediator mediator, IHrCoreLookupClient hrCoreLookup, ContractsDbContext db)
    {
        _mediator = mediator;
        _hrCoreLookup = hrCoreLookup;
        _db = db;
    }

    public async Task<IActionResult> Index(
        Guid? employeeId, DateOnly? startFrom, DateOnly? startTo,
        [HrLookup(HrLookupKind.Contract, OfEmployee = nameof(employeeId))] Guid? contractId)
    {
        // QA-034 (IAM-002): branch scope. A restricted user gets 403 for an employee outside the scope and lists only
        // employees inside it (no snapshot = outside, fail-closed); an unrestricted user is unchanged.
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;
        if (employeeId is { } scopedEmployeeId
            && await this.ForbidIfEmployeeOutOfScopeAsync(
                User, scopedEmployeeId, _db.EmployeeOrgUnitSnapshots, _db.OrgUnitSnapshots) is { } employeeDenied)
            return employeeDenied;

        // The in-scope employees go into the query, so the page limit applies to the branch's own rows (review E-1).
        var inScope = scope.MustFilter
            ? await _db.EmployeeOrgUnitSnapshots.EmployeeIdsInScope(scope).ToListAsync()
            : null;
        var items = await _mediator.Send(new GetCommencementRecordsQuery(inScope));
        if (employeeId.HasValue)
            items = items.Where(x => x.EmployeeId == employeeId.Value).ToList();
        if (contractId.HasValue)
            items = items.Where(x => x.ContractId == contractId.Value).ToList();
        if (startFrom.HasValue)
            items = items.Where(x => x.StartDate >= startFrom.Value).ToList();
        if (startTo.HasValue)
            items = items.Where(x => x.StartDate <= startTo.Value).ToList();

        ViewBag.EmployeeId = employeeId;
        ViewBag.StartFrom = startFrom;
        ViewBag.StartTo = startTo;
        ViewBag.ContractId = contractId;
        ViewBag.ContractText = employeeId is { } holder && contractId is { } chosen
            ? (await _mediator.Send(new GetEmployeeContractsLookupQuery(holder, await ContractPickList.InScopeAsync(HttpContext), IncludeEnded: true)))
                .FirstOrDefault(c => c.Id == chosen)?.Label
            : null;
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
            HttpContext.RequestServices.GetRequiredService<ILogger<CommencementRecordsController>>()
                .LogWarning(ex, "Employee name lookup failed for commencement records.");
        }
        return result;
    }

    /// <summary>PLAN-85 (P-10): the picker lists the employee's contracts; the page writes only how the one it holds reads.</summary>
    private async Task NameContractAsync(CommencementRecordViewModel vm)
    {
        if (vm.EmployeeId is not { } employeeId || vm.ContractId is not { } contractId)
            return;
        var contracts = await _mediator.Send(new GetEmployeeContractsLookupQuery(employeeId, await ContractPickList.InScopeAsync(HttpContext), IncludeEnded: true));
        vm.ContractText = contracts.FirstOrDefault(c => c.Id == contractId)?.Label;
    }

    public IActionResult Create() => View(new CommencementRecordViewModel());

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CommencementRecordViewModel vm)
    {
        if (!ModelState.IsValid) return await FormAsync(vm);
        try
        {
            await _mediator.Send(new CreateCommencementRecordCommand(Map(vm)));
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(nameof(vm.ContractId), ex.Sentence());
            return await FormAsync(vm);
        }

        TempData["Success"] = "تم تسجيل إذن المباشرة";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await _mediator.Send(new GetCommencementRecordByIdQuery(id));
        if (e == null) return NotFound();

        var vm = new CommencementRecordViewModel
        {
            Id = e.Id,
            EmployeeId = e.EmployeeId,
            ContractId = e.ContractId,
            StartDate = e.StartDate,
            NotifiedBy = e.NotifiedBy,
            NotificationDate = e.NotificationDate
        };
        return await FormAsync(vm);
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, CommencementRecordViewModel vm)
    {
        if (vm.Id != id) return BadRequest();
        if (!ModelState.IsValid) return await FormAsync(vm);
        try
        {
            if (!await _mediator.Send(new UpdateCommencementRecordCommand(id, Map(vm)))) return NotFound();
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(nameof(vm.ContractId), ex.Sentence());
            return await FormAsync(vm);
        }

        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var deleted = await _mediator.Send(new DeleteCommencementRecordCommand(id));
        if (!deleted) return NotFound();
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> FormAsync(CommencementRecordViewModel vm)
    {
        await NameContractAsync(vm);
        return View(vm);
    }

    private static CommencementRecordDto Map(CommencementRecordViewModel vm) =>
        new(vm.Id, vm.EmployeeId!.Value, vm.ContractId, vm.StartDate, vm.NotifiedBy, vm.NotificationDate);
}
