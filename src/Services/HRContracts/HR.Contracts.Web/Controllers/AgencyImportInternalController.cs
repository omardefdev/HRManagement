using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Imports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Web.Controllers;

/// <summary>
/// PLAN-82 (P-11): what HR.Contracts holds of an imported batch's employees and units, for HR.Core's reconciliation alone. Read-only, one
/// agency (row security, <c>X-Tenant-ID</c>); numbers and the ids that are missing, never a balance or a name.
/// </summary>
[ApiController]
[Route("api/internal/agency-import")]
[Authorize(Policy = ServicePolicies.ContractsAgencyImportS2S)]
[ValidateAntiForgeryToken]
[OrgScopeNotApplicable("service-to-service: the reconciliation of an agency's import, which HR.Core shows to its central users alone")]
public sealed class AgencyImportInternalController(ContractsDbContext db, TimeProvider clock) : ControllerBase
{
    private const int LatestFiles = 25;

    /// <summary>Reads. No form and no session reach it: the policy takes the service's own token alone, so there is no antiforgery token to check.</summary>
    [HttpPost("presence")]
    [IgnoreAntiforgeryToken]
    public async Task<ActionResult<ContractsPresence>> Presence([FromBody] AgencyPresenceQuestion question, CancellationToken ct)
    {
        if (!question.IsAnswerable)
            return BadRequest();
        var asked = question.EmployeeIds.Distinct().ToList();
        var year = LeaveYearClock.Today(clock).Year;
        var withUnit = (await db.EmployeeOrgUnitSnapshots.AsNoTracking()
            .Where(s => asked.Contains(s.EmployeeId) && s.PrimaryOrgUnitId != null).Select(s => s.EmployeeId).ToListAsync(ct)).ToHashSet();
        var withBalance = (await db.LeaveBalances.AsNoTracking()
            .Where(b => asked.Contains(b.EmployeeId) && b.Year == year).Select(b => b.EmployeeId).Distinct().ToListAsync(ct)).ToHashSet();
        return new ContractsPresence(
            [.. asked.Where(id => !withUnit.Contains(id))],
            [.. asked.Where(id => !withBalance.Contains(id))],
            await db.OrgUnitSnapshots.CountAsync(u => question.UnitIds.Contains(u.Id), ct),
            question.WithFiles
                ? await db.LeaveOpeningImports.AsNoTracking().Where(i => i.State == LeaveOpeningImportState.Applied)
                    .OrderByDescending(i => i.AppliedAt).Take(LatestFiles)
                    .Select(i => new AppliedBalancesFile(i.Year, i.AppliedAt, i.RowCount, i.Made, i.Adjusted)).ToListAsync(ct)
                : []);
    }
}
