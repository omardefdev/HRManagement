using MediatR;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.ViewModels;
using Payroll.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.EndOfService;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using System.Security.Claims;
using Payroll.Web.Services;

namespace Payroll.Web.Controllers;

public class EndOfServiceController : Controller
{
    private readonly PayrollDbContext _db;
    private readonly IMediator _mediator;
    private readonly IEmployeeLookup _employeeLookup;

    public EndOfServiceController(
        PayrollDbContext db,
        IMediator mediator,
        IEmployeeLookup employeeLookup)
    {
        _db = db;
        _mediator = mediator;
        _employeeLookup = employeeLookup;
    }
    private Guid RequireUserId()
    {
        var v = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(v, out var g)
            ? g
            : throw new UnauthorizedAccessException("Missing user identity claim.");
    }

    public async Task<IActionResult> Index(Guid? employeeId, EosStatus? status, DateTime? calculatedFrom, DateTime? calculatedTo)
    {
        // QA-034 (IAM-002): branch scope. Payroll has no employee snapshots, so the employee's org unit is the one on
        // the active pay profile (PayrollEmployeeScope). A restricted user gets 403 for an employee outside the scope
        // and lists only employees inside it (no active profile = outside, fail-closed); unrestricted is unchanged.
        var scope = await OrgScopeResolver.GetAllowedOrgUnitIdsAsync(User, _db.OrgUnitSnapshots);
        if (this.ForbidIfOrgScopeDenied(scope) is { } scopeDenied)
            return scopeDenied;
        if (employeeId is { } scopedEmployeeId
            && await this.ForbidIfEmployeeOutOfScopeAsync(scope, scopedEmployeeId, _db.EmployeePayProfiles) is { } employeeDenied)
            return employeeDenied;

        var query = _db.EndOfServiceSettlements.AsNoTracking().AsQueryable();
        if (scope.MustFilter)
        {
            var inScope = _db.EmployeePayProfiles.EmployeeIdsInScope(scope);
            query = query.Where(e => inScope.Contains(e.EmployeeId));
        }
        if (employeeId.HasValue) query = query.Where(e => e.EmployeeId == employeeId.Value);
        if (status.HasValue) query = query.Where(e => e.Status == status.Value);
        if (calculatedFrom.HasValue) query = query.Where(e => e.CalculatedAt >= calculatedFrom.Value);
        if (calculatedTo.HasValue) query = query.Where(e => e.CalculatedAt <= calculatedTo.Value);

        var items = await query.OrderByDescending(e => e.CalculatedAt).Take(SearchFilterBase.MaxPageSize).ToListAsync();
        ViewBag.EmployeeId = employeeId;
        ViewBag.Status = status;
        ViewBag.CalculatedFrom = calculatedFrom;
        ViewBag.CalculatedTo = calculatedTo;
        ViewBag.EmployeeNames = await _employeeLookup.GetEmployeeDisplayNamesAsync(
            items.Select(e => e.EmployeeId).Append(employeeId ?? Guid.Empty).Where(id => id != Guid.Empty),
            HttpContext.RequestAborted);
        return View(items);
    }

    /// <summary>
    /// PLAN-64 (§3): the settlement — its lines with their explanations and references (every revision), the badges (interim, «بانتظار
    /// التصديق»), the hold's reason, the inputs' summary, its receivable and its batch; the actions by its status and the user's role.
    /// </summary>
    public async Task<IActionResult> Details(Guid id)
    {
        var e = await _db.EndOfServiceSettlements.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (e is null) return NotFound();
        ViewBag.EmployeeName = await _employeeLookup.GetEmployeeDisplayNameAsync(
            e.EmployeeId, HttpContext.RequestAborted) ?? "غير متاح";
        ViewBag.Lines = await _db.EndOfServiceSettlementLines.AsNoTracking()
            .Where(l => l.EndOfServiceSettlementId == id)
            .OrderByDescending(l => l.Revision).ThenBy(l => l.SortOrder)
            .ToListAsync();
        ViewBag.Receivables = await _db.EmployeeReceivables.AsNoTracking()
            .Where(r => r.EndOfServiceSettlementId == id)
            .OrderByDescending(r => r.Revision)
            .ToListAsync();
        ViewBag.Rule = e.EosRuleId is Guid ruleId
            ? await _db.EosRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == ruleId)
            : null;
        ViewBag.Inputs = Payroll.Domain.Services.EndOfService.EndOfServiceInputs.FromJson(e.InputsJson);
        ViewBag.Batch = e.PaymentBatchId is Guid batchId
            ? await _db.PaymentBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == batchId)
            : null;
        return View(e);
    }

    /// <summary>PLAN-64 (§3): the approval — never by whoever created, calculated or recalculated it; the approver is the signed-in user.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollApprove)]
    public async Task<IActionResult> Approve(Guid id)
    {
        var (success, error) = await _mediator.Send(new ApproveEosSettlementCommand(id, RequireUserId()));
        TempData[success ? "Success" : "Error"] = success ? "اعتُمدت التسوية" : error;
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PLAN-64 (§3, P-7): a recalculation of a draft with its reason (20 characters or more); the recalculator may not approve it.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollProcess)]
    public async Task<IActionResult> Recalculate(Guid id, string? reason)
    {
        var (success, error) = await _mediator.Send(new RecalculateEndOfServiceCommand(id, reason ?? "", RequireUserId()));
        TempData[success ? "Success" : "Error"] = success ? "أعيد حساب التسوية بمراجعة جديدة" : error;
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// PLAN-64 (§4, P-8): the payment request — an approved settlement, its clearance closed, the employee its payee, a verified account;
    /// never by its approver. It makes the settlement's batch on the single payment path; «مدفوعة» comes only from that batch's confirmed
    /// settlement.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = HrManagementPolicies.PayrollPost)]
    public async Task<IActionResult> RequestPayment(Guid id)
    {
        var (success, batchId, error) = await _mediator.Send(new RequestEosPaymentCommand(id, RequireUserId()));
        TempData[success ? "Success" : "Error"] = success ? $"طُلب صرف التسوية: دفعة الصرف {batchId}" : error;
        return RedirectToAction(nameof(Details), new { id });
    }
}
