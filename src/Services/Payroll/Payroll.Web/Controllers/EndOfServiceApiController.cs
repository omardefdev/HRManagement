using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-64 (P-14, P-16): the end-of-service settlements over the API, read-only. A settlement with its current lines and its receivables,
/// and the legacy report: the settlements older than PLAN-64 (typed, or with no inputs' snapshot) and every older
/// <c>AdvanceFinalRecovery</c> deduction (applied or not; covered by a settlement the migration marked, or left for a person to review).
/// Nothing here writes; the acts are the settlement page's (approve, recalculate, request payment). A settlement belongs to the agency.
/// </summary>
[ApiController]
[Route("api/payroll/end-of-service")]
[Authorize(Policy = HrManagementPolicies.ModulePayroll)]
[OrgScopeCentralOnly("an agency's end-of-service settlements and their legacy report, read by its payroll people, not by a unit")]
public sealed class EndOfServiceApiController(PayrollDbContext db) : ControllerBase
{
    private const string AdvanceFinalRecovery = "AdvanceFinalRecovery";

    [HttpGet("settlements/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var s = await db.EndOfServiceSettlements.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (s is null)
            return NotFound(new { error = "تسوية نهاية الخدمة غير موجودة." });
        var lines = await db.EndOfServiceSettlementLines.AsNoTracking()
            .Where(l => l.EndOfServiceSettlementId == id && l.Revision == s.Revision)
            .OrderBy(l => l.SortOrder)
            .Select(l => new { kind = l.Kind.ToString(), l.Basis, l.Quantity, l.Rate, l.Amount, l.ExplanationAr, l.LegalSourceId, l.SourceReference })
            .ToListAsync(ct);
        var receivables = await db.EmployeeReceivables.AsNoTracking()
            .Where(r => r.EndOfServiceSettlementId == id)
            .Select(r => new { r.Id, r.Amount, status = r.Status.ToString(), r.Reason })
            .ToListAsync(ct);
        return Ok(new
        {
            s.Id,
            s.EmployeeId,
            s.SeparationRecordId,
            s.SeparationType,
            s.EffectiveDate,
            status = s.Status.ToString(),
            stage = s.Stage.ToString(),
            s.HoldReason,
            payee = s.PayeeKind.ToString(),
            s.ClearanceStatus,
            s.Revision,
            s.ServiceYears,
            s.NetSettlement,
            s.NetPayable,
            s.ReceivableAmount,
            s.InputsHash,
            s.IsLegacy,
            s.PaymentBatchId,
            s.PaidAt,
            lines,
            receivables
        });
    }

    [HttpGet("legacy-report")]
    public async Task<IActionResult> LegacyReport(CancellationToken ct)
    {
        var settlements = await db.EndOfServiceSettlements.AsNoTracking()
            .Where(e => e.IsLegacy || e.InputsHash == null)
            .OrderBy(e => e.CreatedAt)
            .Select(e => new
            {
                e.Id,
                e.EmployeeId,
                e.SeparationRecordId,
                status = e.Status.ToString(),
                e.NetSettlement,
                e.NetPayable,
                e.IsLegacy,
                hasSnapshot = e.InputsHash != null,
                e.CreatedAt
            })
            .ToListAsync(ct);
        var recoveries = await db.DeductionRecords.AsNoTracking()
            .Where(d => d.DeductionType == AdvanceFinalRecovery)
            .OrderBy(d => d.CreatedAt)
            .Select(d => new
            {
                d.Id,
                d.EmployeeId,
                d.Amount,
                applied = d.AppliedInRunId != null,
                d.SettledBySettlementId,
                review = d.AppliedInRunId == null && d.SettledBySettlementId == null,
                d.SourceReference,
                d.CreatedAt
            })
            .ToListAsync(ct);
        return Ok(new
        {
            generatedAt = DateTime.UtcNow,
            legacySettlements = settlements,
            finalRecoveries = recoveries,
            counts = new
            {
                legacy = settlements.Count,
                legacyByStatus = settlements.GroupBy(s => s.status).ToDictionary(g => g.Key, g => g.Count()),
                finalRecoveries = recoveries.Count,
                marked = recoveries.Count(r => r.SettledBySettlementId != null),
                applied = recoveries.Count(r => r.applied),
                review = recoveries.Count(r => r.review)
            }
        });
    }
}
