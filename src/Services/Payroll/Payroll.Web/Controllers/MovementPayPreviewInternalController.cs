using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Payroll.Application.Features.Movements;
using Payroll.Application.Services;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-73 (P-8, D-MOV-5): what a transfer would do to an employee's pay, asked by HR.Movements before the approval (and the grades in force,
/// for its pages' list). Read-only, computed by the rules the saga's party step applies (<see cref="MovementPayPlanner"/>): the approver sees
/// the number Payroll will apply, and Payroll computes it again at the execution. HR.Movements' service account alone, with a scope of its
/// own (<see cref="ServicePolicies.PayrollMovementPreviewS2S"/>); one agency (row security, <c>X-Tenant-ID</c>).
/// </summary>
[ApiController]
[Route("api/internal/movement-pay-preview")]
[Authorize(Policy = ServicePolicies.PayrollMovementPreviewS2S)]
[OrgScopeNotApplicable("service-to-service: the pay effect of a transfer HR.Movements asks before its approval; HR.Movements scopes the request itself")]
public sealed class MovementPayPreviewInternalController(MovementPayPlanner planner, IPayrollCalendar calendar) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<MovementPayPreviewAnswer>> Get(
        [FromQuery] Guid employeeId, [FromQuery] string? targetGradeCode, [FromQuery] DateOnly effectiveDate, [FromQuery] Guid? toOrgUnitId,
        CancellationToken ct)
    {
        if (employeeId == Guid.Empty || effectiveDate == default)
            return BadRequest();
        var plan = await planner.PlanTransferAsync(employeeId, effectiveDate, targetGradeCode, toOrgUnitId, null, forExecution: false, ct);
        return Ok(plan.Refused
            ? new MovementPayPreviewAnswer(employeeId, plan.Refusal, null, null, null, null, null, false, null, false, null, null, null)
            : new MovementPayPreviewAnswer(
                employeeId, null, plan.CurrentGradeCode, plan.CurrentBase, plan.NewGradeCode, plan.NewBase, plan.Difference, plan.ChangesGrade,
                plan.StartsFrom, plan.SkipsSettledMonth, plan.Pending?.Amount, plan.Pending?.From, plan.Pending?.To));
    }

    [HttpGet("grades")]
    public async Task<ActionResult<IReadOnlyList<MovementPayGradeOption>>> Grades([FromQuery] DateOnly? asOf, CancellationToken ct)
    {
        var grades = await planner.GradesInForceAsync(asOf ?? calendar.Today, ct);
        return Ok(grades.Select(g => new MovementPayGradeOption(g.GradeCode, g.GradeNameAr, g.BaseSalary, g.MinSalary, g.MaxSalary)).ToList());
    }
}
