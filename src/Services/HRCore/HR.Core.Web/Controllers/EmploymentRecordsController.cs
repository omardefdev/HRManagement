using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Web.ViewModels;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Core.Web.Controllers;

[Authorize(Policy = HrManagementPolicies.HrCoreReadOnly)]
[OrgScoped(typeof(EmploymentRecord), OutOfScope = OrgScopeAnswer.Forbid)]
public class EmploymentRecordsController : Controller
{
    private readonly HRCoreDbContext _context;
    private readonly OrgScopeService _orgScope;
    private readonly IServiceRegimeProvider _serviceRegimeProvider;
    private readonly ServiceRegimeValidator _regimes;
    private readonly ServiceRegimeExceptionService _regimeExceptions;

    public EmploymentRecordsController(
        HRCoreDbContext context,
        OrgScopeService orgScope,
        IServiceRegimeProvider serviceRegimeProvider,
        ServiceRegimeValidator regimes,
        ServiceRegimeExceptionService regimeExceptions)
    {
        _context = context;
        _orgScope = orgScope;
        _serviceRegimeProvider = serviceRegimeProvider;
        _regimes = regimes;
        _regimeExceptions = regimeExceptions;
    }

    public async Task<IActionResult> Index(Guid employeeId)
    {
        var employee = await _context.Employees.FindAsync(employeeId);
        if (employee == null) return NotFound();

        var scope = await _orgScope.GetAllowedOrgUnitIdsAsync(User);
        if (this.ForbidIfOrgUnitOutOfScope(scope, employee.PrimaryOrgUnitId) is { } denied)
            return denied;

        var records = await _context.EmploymentRecords
            .Include(r => r.OrgUnit)
            .Where(r => r.EmployeeId == employeeId)
            .OrderByDescending(r => r.StartDate)
            .Take(SearchFilterBase.MaxPageSize)
            .AsNoTracking()
            .ToListAsync();

        var regimeLabels = new Dictionary<string, string>();
        foreach (var regimeId in records.Select(r => r.LegalRegimeId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct())
        {
            var regime = await _serviceRegimeProvider.GetByIdAsync(regimeId!);
            regimeLabels[regimeId!] = regime?.DisplayLabel ?? regimeId!;
        }

        ViewBag.Employee = employee;
        ViewBag.RegimeLabels = regimeLabels;
        return View(records);
    }

    private async Task PopulateListsAsync(EmploymentRecordCreateViewModel vm) =>
        vm.LegalRegimes = [.. (await _regimes.AssignableAsync()).Select(r => new SelectListItem(r.Name, r.Id))];

    /// <summary>
    /// PLAN-85 (P-10): a new or changed code names a position of the record's unit. The code a record holds already passes while nobody changes
    /// it: a closed record keeps the code of a position that is there no more.
    /// </summary>
    private async Task CheckPositionAsync(EmploymentRecordCreateViewModel vm, string? stored)
    {
        var code = vm.PositionCode?.Trim();
        vm.PositionCode = string.IsNullOrEmpty(code) ? null : code;
        if (vm.PositionCode is null || vm.PositionCode == stored?.Trim())
            return;
        if (vm.OrgUnitId is not { } unit)
            ModelState.AddModelError(nameof(vm.PositionCode), "المنصب: اختر الوحدة التنظيمية أولاً، فالمنصب من مناصبها.");
        else if (!await _context.FundedPositions.AsNoTracking().AnyAsync(p => p.PositionCode == vm.PositionCode && p.OrgUnitId == unit))
            ModelState.AddModelError(nameof(vm.PositionCode), "المنصب: ليس من مناصب الوحدة المختارة.");
    }

    /// <summary>The regime of the employee's open record, the latest one; null when he has none.</summary>
    private Task<string?> PresentRegimeAsync(Guid employeeId) =>
        _context.EmploymentRecords.AsNoTracking().Where(r => r.EmployeeId == employeeId && r.EndDate == null)
            .OrderByDescending(r => r.StartDate).Select(r => r.LegalRegimeId).FirstOrDefaultAsync();

    /// <summary>PLAN-82 (P-10): one person gives nobody a new regime — an open record names the one the employee has, or none.</summary>
    private async Task<string?> RegimeRefusalAsync(EmploymentRecordCreateViewModel vm) =>
        vm.EndDate is null && vm.LegalRegimeId != await PresentRegimeAsync(vm.EmployeeId)
            ? "ليس هذا نظام الموظف الحالي: اختر «غير مصنّف بعد» واقترح النظام ليعتمده شخص آخر."
            : await _regimes.ValidateAssignableAsync(vm.LegalRegimeId);

    /// <summary>
    /// A closed record may name any regime, so opening it again is no way round the second person: only one of the employee's present regime.
    /// </summary>
    private async Task<string?> ReopeningRefusalAsync(EmploymentRecord record, DateTime? endDate) =>
        record.EndDate is not null && endDate is null && record.LegalRegimeId is not null
        && record.LegalRegimeId != await PresentRegimeAsync(record.EmployeeId)
            ? "يحمل هذا السجل المغلق نظام خدمة غير نظام الموظف الحالي، فلا يُفتح من هنا: أضف سجلاً مفتوحاً «غير مصنّف بعد» واقترح النظام ليعتمده شخص آخر."
            : null;

    /// <summary>An open record without a regime stops the agency's payroll run: its exception is opened at once, and the page says so.</summary>
    private async Task OpenExceptionIfUnclassifiedAsync(EmploymentRecord record)
    {
        if (record.EndDate is not null || record.LegalRegimeId is not null)
            return;
        var employee = await _context.Employees.FirstAsync(e => e.Id == record.EmployeeId);
        await _regimeExceptions.EnqueueIfUnclassifiedAsync(employee, record, ServiceRegimeExceptionSource.Hire, legalSourceId: null);
        TempData["Warning"] = "السجل المفتوح بلا نظام خدمة: يتوقف مسير رواتب الجهة حتى يُصنَّف الموظف. اقترح نظامه من «استثناءات نظام الخدمة».";
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public async Task<IActionResult> Create(Guid employeeId)
    {
        var employee = await _context.Employees.FindAsync(employeeId);
        if (employee == null) return NotFound();

        var scope = await _orgScope.GetAllowedOrgUnitIdsAsync(User);
        if (this.ForbidIfOrgUnitOutOfScope(scope, employee.PrimaryOrgUnitId) is { } denied)
            return denied;

        var vm = new EmploymentRecordCreateViewModel
        {
            EmployeeId = employeeId,
            EmployeeName = employee.FullName,
            LegalRegimeId = await PresentRegimeAsync(employeeId)
        };
        await PopulateListsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public async Task<IActionResult> Create(EmploymentRecordCreateViewModel vm)
    {
        await PopulateListsAsync(vm);
        if (!string.IsNullOrWhiteSpace(vm.LegalRegimeId) && await RegimeRefusalAsync(vm) is { } refusal)
            ModelState.AddModelError(nameof(vm.LegalRegimeId), refusal);
        await CheckPositionAsync(vm, stored: null);
        if (AcceptedStatus(vm, stored: null) is { } status)
            vm.Status = status;
        if (!ModelState.IsValid) return View(vm);

        var record = new EmploymentRecord
        {
            LegalRegimeId = string.IsNullOrWhiteSpace(vm.LegalRegimeId) ? null : vm.LegalRegimeId,
            EmployeeId = vm.EmployeeId,
            PositionTitle = vm.PositionTitle,
            PositionCode = vm.PositionCode,
            OrgUnitId = vm.OrgUnitId,
            StartDate = vm.StartDate,
            EndDate = vm.EndDate,
            EmploymentType = vm.EmploymentType,
            Status = vm.Status,
            Notes = vm.Notes
        };
        _context.EmploymentRecords.Add(record);
        await _context.SaveChangesAsync();

        _context.EmploymentStatusHistories.Add(new EmploymentStatusHistory
        {
            EmployeeId = record.EmployeeId,
            NewStatus = record.Status,
            EmploymentRecordId = record.Id,
            ChangedAt = DateTime.UtcNow,
            ChangedBy = ParseUserId(User),
            Reason = "إنشاء سجل توظيف"
        });
        await _context.SaveChangesAsync();
        await OpenExceptionIfUnclassifiedAsync(record);

        TempData["Success"] = "تم إضافة السجل الوظيفي";
        return RedirectToAction(nameof(Index), new { employeeId = vm.EmployeeId });
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var record = await _context.EmploymentRecords.Include(r => r.Employee).FirstOrDefaultAsync(r => r.Id == id);
        if (record == null) return NotFound();

        var vm = new EmploymentRecordEditViewModel
        {
            Id = record.Id,
            EmployeeId = record.EmployeeId,
            EmployeeName = record.Employee?.FullName,
            PositionTitle = record.PositionTitle,
            PositionCode = record.PositionCode,
            OrgUnitId = record.OrgUnitId,
            StartDate = record.StartDate,
            EndDate = record.EndDate,
            EmploymentType = record.EmploymentType,
            Status = record.Status,
            Notes = record.Notes
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    public async Task<IActionResult> Edit(Guid id, EmploymentRecordEditViewModel vm)
    {
        if (id != vm.Id) return BadRequest();
        var record = await _context.EmploymentRecords.Include(r => r.Employee).FirstOrDefaultAsync(r => r.Id == id);
        if (record == null) return NotFound();
        vm.EmployeeName = record.Employee?.FullName;
        await CheckPositionAsync(vm, record.PositionCode);
        if (AcceptedStatus(vm, record.Status) is { } status)
            vm.Status = status;
        if (!ModelState.IsValid) return View(vm);

        if (await ReopeningRefusalAsync(record, vm.EndDate) is { } refusal)
        {
            ModelState.AddModelError(nameof(vm.EndDate), refusal);
            return View(vm);
        }

        var oldStatus = record.Status;

        record.PositionTitle = vm.PositionTitle;
        record.PositionCode = vm.PositionCode;
        record.OrgUnitId = vm.OrgUnitId;
        record.StartDate = vm.StartDate;
        record.EndDate = vm.EndDate;
        record.EmploymentType = vm.EmploymentType;
        record.Status = vm.Status;
        record.Notes = vm.Notes;

        // PLAN-85 (P-9): an old «Active» read as the list's «active» is the same state, not a change of it.
        if (!string.Equals(oldStatus, vm.Status, StringComparison.OrdinalIgnoreCase))
        {
            _context.EmploymentStatusHistories.Add(new EmploymentStatusHistory
            {
                EmployeeId = record.EmployeeId,
                OldStatus = oldStatus,
                NewStatus = vm.Status,
                EmploymentRecordId = record.Id,
                ChangedAt = DateTime.UtcNow,
                ChangedBy = ParseUserId(User),
                Reason = "تحديث حالة سجل التوظيف"
            });
        }

        await _context.SaveChangesAsync();
        await OpenExceptionIfUnclassifiedAsync(record);
        TempData["Success"] = "تم تحديث السجل الوظيفي";
        return RedirectToAction(nameof(Index), new { employeeId = vm.EmployeeId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreApprove)]
    public async Task<IActionResult> Approve(Guid id)
    {
        var record = await _context.EmploymentRecords.FindAsync(id);
        if (record == null) return NotFound();

        // PLAN-50 (verification): the approver reaches this action through the gateway since PLAN-50; he acts only on an employee he may
        // read: in his org scope and, if restricted, of his cadre (as Index checks the scope).
        var employee = await _context.Employees.AsNoTracking()
            .Where(e => e.Id == record.EmployeeId)
            .Select(e => new { e.PrimaryOrgUnitId, e.Cadre })
            .FirstOrDefaultAsync();
        if (employee == null) return NotFound();
        var scope = await _orgScope.GetAllowedOrgUnitIdsAsync(User);
        if (this.ForbidIfOrgUnitOutOfScope(scope, employee.PrimaryOrgUnitId) is { } outOfScope)
            return outOfScope;
        if (HrCadreVisibility.GetRestrictedCadre(User) is { } approverCadre && employee.Cadre != approverCadre)
            return Forbid();

        if (record.ApprovedBy != null)
        {
            TempData["Error"] = "السجل معتمد مسبقاً";
            return RedirectToAction(nameof(Index), new { employeeId = record.EmployeeId });
        }

        var by = ParseUserId(User);
        if (by == null)
        {
            TempData["Error"] = "تعذر تحديد المعتمد من التوكن";
            return RedirectToAction(nameof(Index), new { employeeId = record.EmployeeId });
        }

        if (record.CreatedBy.HasValue && by.Value == record.CreatedBy.Value)
        {
            TempData["Error"] = "لا يمكن للمنشئ اعتماد عمله الخاص.";
            return RedirectToAction(nameof(Index), new { employeeId = record.EmployeeId });
        }

        record.ApprovedBy = by;
        await _context.SaveChangesAsync();
        TempData["Success"] = "تم اعتماد السجل الوظيفي في السيرة المركزية";
        return RedirectToAction(nameof(Index), new { employeeId = record.EmployeeId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.HrCoreDelete)]
    public async Task<IActionResult> Delete(Guid id)
    {
        var record = await _context.EmploymentRecords.FindAsync(id);
        if (record == null) return NotFound();

        var employeeId = record.EmployeeId;
        _context.EmploymentRecords.Remove(record);
        await _context.SaveChangesAsync();
        TempData["Success"] = "تم حذف السجل الوظيفي";
        return RedirectToAction(nameof(Index), new { employeeId });
    }

    /// <summary>PLAN-85 (P-9): the posted state as the code writes it; a word that is not in the list is refused, unless the record holds it.</summary>
    private string? AcceptedStatus(EmploymentRecordCreateViewModel vm, string? stored)
    {
        if (string.IsNullOrWhiteSpace(vm.Status))
            return null; // [Required] has said it.
        var accepted = EmploymentRecordStatuses.Accept(vm.Status, stored);
        if (accepted is null)
            ModelState.AddModelError(nameof(vm.Status), EmploymentRecordStatuses.NotInList);
        return accepted;
    }

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }
}
