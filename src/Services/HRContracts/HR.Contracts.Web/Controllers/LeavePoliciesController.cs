using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Contracts.Web.Controllers;

// PLAN-51 (§4, P-6): reads name the module policy (the management approver reads HR.Contracts); every write names HrContracts.Write or HrContracts.Approve.
[Authorize(Policy = HrManagementPolicies.ModuleHrContracts)]
[OrgScopeNotApplicable("reference data: the leave policies")]
public class LeavePoliciesController : Controller
{
    private readonly IContractsRepository _repo;
    public LeavePoliciesController(IContractsRepository repo) => _repo = repo;

    public async Task<IActionResult> Index(LeaveType? leaveType)
    {
        var query = _repo.LeavePolicies.AsNoTracking();
        if (leaveType.HasValue)
            query = query.Where(p => p.LeaveType == leaveType.Value);

        var policies = await query.OrderBy(p => p.LeaveType).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.LeaveTypeFilter = leaveType;
        return View(policies);
    }

    public IActionResult Create() => View(new LeavePolicyCreateViewModel());

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LeavePolicyCreateViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var exists = await _repo.LeavePolicies.AnyAsync(p => p.LeaveType == vm.LeaveType);
        if (exists)
        {
            ModelState.AddModelError("LeaveType", "سياسة هذا النوع موجودة مسبقاً.");
            return View(vm);
        }

        await _repo.AddAsync(new LeavePolicy
        {
            LeaveType = vm.LeaveType,
            MaxDaysPerYear = vm.MaxDaysPerYear,
            RequiresMedicalCertificate = vm.RequiresMedicalCertificate,
            IsPaid = vm.IsPaid,
            MinNoticeDays = vm.MinNoticeDays,
            Description = vm.Description,
            UsesBalance = vm.UsesBalance,
            MaxDaysPerRequest = vm.MaxDaysPerRequest,
            CarryOverMaxDays = vm.CarryOverMaxDays
        }, default);
        await _repo.SaveChangesAsync(default);
        TempData["Success"] = "تم إضافة السياسة";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var policy = await _repo.LeavePolicies.FirstOrDefaultAsync(p => p.Id == id);
        if (policy is null) return NotFound();
        return View(new LeavePolicyEditViewModel
        {
            Id = policy.Id,
            LeaveType = policy.LeaveType,
            MaxDaysPerYear = policy.MaxDaysPerYear,
            RequiresMedicalCertificate = policy.RequiresMedicalCertificate,
            IsPaid = policy.IsPaid,
            MinNoticeDays = policy.MinNoticeDays,
            Description = policy.Description,
            UsesBalance = policy.UsesBalance,
            MaxDaysPerRequest = policy.MaxDaysPerRequest,
            CarryOverMaxDays = policy.CarryOverMaxDays
        });
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, LeavePolicyEditViewModel vm)
    {
        if (vm.Id != id) return BadRequest();
        if (!ModelState.IsValid) return View(vm);

        var entity = await _repo.LeavePolicies.FirstOrDefaultAsync(p => p.Id == id);
        if (entity is null) return NotFound();

        entity.MaxDaysPerYear = vm.MaxDaysPerYear;
        entity.RequiresMedicalCertificate = vm.RequiresMedicalCertificate;
        entity.IsPaid = vm.IsPaid;
        entity.MinNoticeDays = vm.MinNoticeDays;
        entity.Description = vm.Description;
        entity.UsesBalance = vm.UsesBalance;
        entity.MaxDaysPerRequest = vm.MaxDaysPerRequest;
        entity.CarryOverMaxDays = vm.CarryOverMaxDays;
        await _repo.SaveChangesAsync(default);
        TempData["Success"] = "تم التحديث";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = HrManagementPolicies.HrContractsWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var entity = await _repo.LeavePolicies.FirstOrDefaultAsync(p => p.Id == id);
        if (entity is null) return NotFound();
        _repo.Remove(entity);
        await _repo.SaveChangesAsync(default);
        TempData["Success"] = "تم الحذف";
        return RedirectToAction(nameof(Index));
    }
}
