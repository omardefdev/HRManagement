using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Employment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

/// <summary>
/// PLAN-74 (P-5, P-6, D-74-2): whether a free funded position of a grade exists for an employee's promotion — the vacancy check of the
/// eligibility and the panel ask it. Beside PLAN-72's eligibility, under its policy (HR.Movements' service account alone; no new scope);
/// read-only. An employee of another agency answers 404 (row security, the agency in <c>X-Tenant-ID</c>).
/// </summary>
[ApiController]
[Route("api/internal/employees")]
[Authorize(Policy = ServicePolicies.HrCoreMovementEligibilityS2S)]
[OrgScopeNotApplicable("service-to-service: whether a vacant funded position exists for a promotion HR.Movements decides")]
public class PromotionVacancyInternalController(HRCoreDbContext db, PromotionPositionFinder positions) : ControllerBase
{
    /// <summary>
    /// PLAN-74 (P-5, P-6, D-74-2): whether a free funded position of <paramref name="gradeCode"/> exists for the employee's promotion — in
    /// his unit or an ancestor, the nearest first, then by code, in the budget year of <paramref name="onDate"/> — or the position already
    /// held for <paramref name="promotionRequestId"/>. Read-only: the hold takes one through the outbox.
    /// </summary>
    [HttpGet("{employeeId:guid}/promotion-vacancy")]
    public async Task<ActionResult<PromotionVacancyAnswer>> Get(
        Guid employeeId, [FromQuery] string gradeCode, [FromQuery] DateOnly onDate, [FromQuery] Guid? promotionRequestId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(gradeCode) || gradeCode.Length > 50 || onDate == default)
            return BadRequest();
        if (!await db.Employees.AsNoTracking().AnyAsync(e => e.Id == employeeId, ct))
            return NotFound();
        // The position already held for this request is its vacancy (the execution's check finds it held, not free) — while it is still
        // vacant with no occupant: a held position that changed under its hold answers «none», so the execution stops before Payroll acts
        // (review M1).
        if (promotionRequestId is Guid request
            && await db.PromotionPositionHolds.AsNoTracking()
                .Where(h => h.PromotionRequestId == request && h.State == HR.Core.Domain.Entities.PromotionPositionHoldState.Held)
                .Select(h => new
                {
                    h.FundedPositionId,
                    h.PositionCode,
                    h.FundedPosition!.OrgUnitId,
                    Usable = h.FundedPosition.Status == HR.Core.Domain.Entities.FundedPositionStatus.Vacant && h.FundedPosition.OccupantEmployeeId == null,
                })
                .FirstOrDefaultAsync(ct) is { } held)
            return Ok(held.Usable
                ? new PromotionVacancyAnswer(employeeId, gradeCode.Trim(), true, held.FundedPositionId, held.PositionCode, held.OrgUnitId, true)
                : new PromotionVacancyAnswer(employeeId, gradeCode.Trim(), false, null, null, null, true));
        var free = await positions.FreeAsync(employeeId, gradeCode, onDate.Year, ct);
        var first = free.FirstOrDefault();
        return Ok(new PromotionVacancyAnswer(employeeId, gradeCode.Trim(), first is not null, first?.Id, first?.PositionCode, first?.OrgUnitId, false));
    }
}
