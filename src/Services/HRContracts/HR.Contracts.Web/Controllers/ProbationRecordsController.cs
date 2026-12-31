using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using HR.Contracts.Application.Features.Lookup;
using HR.Contracts.Application.Features.ProbationRecords;
using HR.Contracts.Application.Models;
using HR.Contracts.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using HR.Contracts.Web.ViewModels;
using MediatR;
using HRManagement.ServiceDefaults.Integration;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Web.Controllers;

// PLAN-51 (§4, P-6): reads name the module policy (the management approver reads HR.Contracts); every write names HrContracts.Write or HrContracts.Approve.
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[OrgScoped(typeof(HR.Contracts.Domain.Entities.ProbationRecord), OutOfScope = OrgScopeAnswer.Forbid)]
public class ProbationRecordsController : Controller
{
    private readonly IMediator _mediator;
    private readonly IHrCoreLookupClient _hrCoreLookup;
    private readonly ContractsDbContext _db;

    public ProbationRecordsController(IMediator mediator, IHrCoreLookupClient hrCoreLookup, ContractsDbContext db)
    {
        _mediator = mediator;
        _hrCoreLookup = hrCoreLookup;
        _db = db;
    }

    public async Task<IActionResult> Index(ProbationResult? result, Guid? employeeId)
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
        var items = await _mediator.Send(new GetProbationRecordsQuery(inScope));
        if (result.HasValue)
            items = items.Where(x => x.Result == result.Value).ToList();
        if (employeeId.HasValue)
            items = items.Where(x => x.EmployeeId == employeeId.Value).ToList();

        ViewBag.ResultFilter = result;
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
            HttpContext.RequestServices.GetRequiredService<ILogger<ProbationRecordsController>>()
                .LogWarning(ex, "Employee name lookup failed for probation records.");
        }
        return result;
    }

    /// <summary>PLAN-85 (P-10): the picker lists the employee's contracts; the page writes only how the one it holds reads.</summary>
    private async Task NameContractAsync(ProbationRecordViewModel vm)
    {
        if (vm.EmployeeId is not { } employeeId || vm.ContractId is not { } contractId)
            return;
        var contracts = await _mediator.Send(new GetEmployeeContractsLookupQuery(employeeId, await ContractPickList.InScopeAsync(HttpContext), IncludeEnded: true));
        vm.ContractText = contracts.FirstOrDefault(c => c.Id == contractId)?.Label;
    }

    public IActionResult Create() => View(new ProbationRecordViewModel());

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ProbationRecordViewModel vm)
    {
        if (!ModelState.IsValid) return await FormAsync(vm);
        try
        {
            await _mediator.Send(new CreateProbationRecordCommand(Map(vm)));
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(nameof(vm.ContractId), ex.Sentence());
            return await FormAsync(vm);
        }

        TempData["Success"] = "تم تسجيل فترة الاختبار";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var e = await _mediator.Send(new GetProbationRecordByIdQuery(id));
        if (e == null) return NotFound();

        var vm = new ProbationRecordViewModel
        {
            Id = e.Id,
            ContractId = e.ContractId,
            EmployeeId = e.EmployeeId,
            StartDate = e.StartDate,
            EndDate = e.EndDate,
            Result = e.Result,
            DecisionBy = e.DecisionBy,
            DecisionDate = e.DecisionDate,
            Notes = e.Notes
        };
        return await FormAsync(vm);
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ProbationRecordViewModel vm)
    {
        if (vm.Id != id) return BadRequest();
        if (!ModelState.IsValid) return await FormAsync(vm);
        try
        {
            if (!await _mediator.Send(new UpdateProbationRecordCommand(id, Map(vm)))) return NotFound();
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
        var deleted = await _mediator.Send(new DeleteProbationRecordCommand(id));
        if (!deleted) return NotFound();
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> FormAsync(ProbationRecordViewModel vm)
    {
        await NameContractAsync(vm);
        return View(vm);
    }

    private static ProbationRecordDto Map(ProbationRecordViewModel vm) =>
        new(vm.Id, vm.ContractId!.Value, vm.EmployeeId!.Value, vm.StartDate, vm.EndDate, vm.Result, vm.DecisionBy, vm.DecisionDate, vm.Notes);
}
