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

    /// <summary>
    /// PLAN-74 (P-8): a promotion's pay effect, the same answer as a transfer's with the promotion's checks (the grade still the request's,
    /// the target higher), computed by the rules Payroll's party step applies.
    /// </summary>
    [HttpGet("promotion")]
    public async Task<ActionResult<MovementPayPreviewAnswer>> Promotion(
        [FromQuery] Guid employeeId, [FromQuery] string? fromGradeCode, [FromQuery] string? toGradeCode, [FromQuery] DateOnly effectiveDate,
        CancellationToken ct)
    {
        if (employeeId == Guid.Empty || effectiveDate == default || string.IsNullOrWhiteSpace(fromGradeCode) || string.IsNullOrWhiteSpace(toGradeCode))
            return BadRequest();
        var plan = await planner.PlanPromotionAsync(employeeId, effectiveDate, fromGradeCode, toGradeCode, forExecution: false, ct);
        return Ok(plan.Refused
            ? new MovementPayPreviewAnswer(employeeId, plan.Refusal, null, null, null, null, null, false, null, false, null, null, null)
            : new MovementPayPreviewAnswer(
                employeeId, null, plan.CurrentGradeCode, plan.CurrentBase, plan.NewGradeCode, plan.NewBase, plan.Difference, plan.ChangesGrade,
                plan.StartsFrom, plan.SkipsSettledMonth, plan.Pending?.Amount, plan.Pending?.From, plan.Pending?.To));
    }

    /// <summary>
    /// PLAN-74 (P-4): the employee's grade for a promotion — its code and name, the day he entered it and whether that day is reliable,
    /// and the higher grades of the scale in force on <paramref name="asOf"/>. No pay amount of the employee is in the answer.
    /// </summary>
    [HttpGet("grade-standing")]
    public async Task<ActionResult<MovementGradeStandingAnswer>> GradeStanding([FromQuery] Guid employeeId, [FromQuery] DateOnly? asOf, CancellationToken ct)
    {
        if (employeeId == Guid.Empty)
            return BadRequest();
        var standing = await planner.GradeStandingAsync(employeeId, asOf ?? calendar.Today, ct);
        return Ok(new MovementGradeStandingAnswer(
            employeeId,
            standing.Refusal,
            standing.Grade?.GradeCode,
            standing.Grade?.GradeNameAr,
            standing.EnteredOn,
            standing.EnteredOnReliable,
            standing.HigherGrades.Select(g => new MovementPayGradeOption(g.GradeCode, g.GradeNameAr, g.BaseSalary, g.MinSalary, g.MaxSalary)).ToList()));
    }

    [HttpGet("grades")]
    public async Task<ActionResult<IReadOnlyList<MovementPayGradeOption>>> Grades([FromQuery] DateOnly? asOf, CancellationToken ct)
    {
        var grades = await planner.GradesInForceAsync(asOf ?? calendar.Today, ct);
        return Ok(grades.Select(g => new MovementPayGradeOption(g.GradeCode, g.GradeNameAr, g.BaseSalary, g.MinSalary, g.MaxSalary)).ToList());
    }
}
