using System.ComponentModel.DataAnnotations;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using Microsoft.AspNetCore.Authorization;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Web.ViewModels;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

[OrgScoped(typeof(ShiftRoster))]
public class RostersController(HRCoreDbContext db) : Controller
{
    private const decimal IndicativeHourlyWage = 100m;

    public async Task<IActionResult> Index([HrLookup(HrLookupKind.OrgUnit)] Guid? orgUnitId, DateOnly? periodFrom, DateOnly? periodTo, string? q)
    {
        var query = await db.ShiftRosters.AsNoTracking().Include(r => r.OrgUnit).AsQueryable().InOrgScopeAsync(HttpContext, db);
        if (orgUnitId is Guid ou)
            query = query.Where(r => r.OrgUnitId == ou);
        if (periodFrom is DateOnly pf)
            query = query.Where(r => r.PeriodEnd >= pf);
        if (periodTo is DateOnly pt)
            query = query.Where(r => r.PeriodStart <= pt);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(r => r.Title.Contains(term) || (r.Notes != null && r.Notes.Contains(term)));
        }

        var items = await query.OrderByDescending(r => r.PeriodStart).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        return View(new RostersIndexViewModel { Items = items, OrgUnitId = orgUnitId, PeriodFrom = periodFrom, PeriodTo = periodTo, Q = q });
    }

    public IActionResult Create() =>
        View(new ShiftRosterCreateViewModel
        {
            PeriodStart = DateOnly.FromDateTime(DateTime.UtcNow),
            PeriodEnd = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7)
        });

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ShiftRosterCreateViewModel vm)
    {
        if (!ModelState.IsValid)
            return View(vm);
        var model = new ShiftRoster
        {
            Title = vm.Title,
            // PLAN-52: a restricted user's roster without a unit takes his scope root; the filter refused a foreign one.
            OrgUnitId = vm.OrgUnitId ?? await HttpContext.GetRestrictedRootAsync(),
            PeriodStart = vm.PeriodStart,
            PeriodEnd = vm.PeriodEnd,
            Notes = vm.Notes
        };
        db.ShiftRosters.Add(model);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إنشاء جدول المناوبات";
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var roster = await db.ShiftRosters
            .Include(r => r.OrgUnit)
            .Include(r => r.Assignments).ThenInclude(a => a.Shift)
            .Include(r => r.Assignments).ThenInclude(a => a.Employee)
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id);
        if (roster == null) return NotFound();

        var breakdown = roster.Assignments
            .Where(a => a.Shift != null)
            .ToDictionary(
                a => a.Id,
                a => ShiftAllowanceRules.Compute(
                    a.Shift!.ShiftType, a.Shift.StartTime, a.Shift.EndTime, a.OvertimeHours, IndicativeHourlyWage));

        ViewBag.Allowances = breakdown;
        ViewBag.IndicativeHourlyWage = IndicativeHourlyWage;
        ViewBag.TotalAllowance = breakdown.Values.Sum(b => b.TotalAllowance);
        // The shifts are the agency's catalogue; the units and the people are asked for by the pickers.
        ViewBag.Shifts = await HrOptionList.ReadAsync(
            db.Shifts.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Code), s => s.Id, s => s.NameAr);
        return View(roster);
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAssignment(
        Guid rosterId, Guid shiftId, [Display(Name = "الموظف"), HrLookup(HrLookupKind.Employee)] Guid employeeId, DateOnly workDate, decimal overtimeHours)
    {
        var roster = await db.ShiftRosters.FindAsync(rosterId);
        if (roster == null) return NotFound();
        if (this.FormRefusal() is { } refusal)
        {
            TempData["Error"] = refusal;
            return RedirectToAction(nameof(Details), new { id = rosterId });
        }

        if (workDate < roster.PeriodStart || workDate > roster.PeriodEnd)
        {
            TempData["Error"] = "تاريخ العمل خارج فترة الجدول";
            return RedirectToAction(nameof(Details), new { id = rosterId });
        }

        db.ShiftAssignments.Add(new ShiftAssignment
        {
            ShiftRosterId = rosterId,
            ShiftId = shiftId,
            EmployeeId = employeeId,
            WorkDate = workDate,
            OvertimeHours = overtimeHours < 0 ? 0 : overtimeHours
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "تم إسناد الوردية";
        return RedirectToAction(nameof(Details), new { id = rosterId });
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    // PLAN-52: id is an assignment; the filter checked it (through its roster) and the roster.
    [OrgScopeId(typeof(ShiftAssignment))]
    public async Task<IActionResult> RemoveAssignment(Guid id, Guid rosterId)
    {
        var assignment = await db.ShiftAssignments.FindAsync(id);
        if (assignment != null && assignment.ShiftRosterId != rosterId)
            return NotFound();
        if (assignment != null)
        {
            db.ShiftAssignments.Remove(assignment);
            await db.SaveChangesAsync();
            TempData["Success"] = "تم حذف الإسناد";
        }
        return RedirectToAction(nameof(Details), new { id = rosterId });
    }

    [Authorize(Policy = HrManagementPolicies.HrCoreWrite)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var roster = await db.ShiftRosters.FindAsync(id);
        if (roster == null) return NotFound();
        db.ShiftRosters.Remove(roster);
        await db.SaveChangesAsync();
        TempData["Success"] = "تم حذف الجدول";
        return RedirectToAction(nameof(Index));
    }
}
