using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.SharedKernel.Imports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;

namespace Payroll.Web.Controllers;

/// <summary>
/// PLAN-82 (P-11): what Payroll holds of an imported batch's employees and units, for HR.Core's reconciliation alone, with a scope of its own.
/// Read-only, one agency (row security, <c>X-Tenant-ID</c>); numbers and the ids that are missing, never a salary, an account or a name.
/// </summary>
[ApiController]
[Route("api/internal/agency-import")]
[Authorize(Policy = ServicePolicies.PayrollAgencyImportS2S)]
[ValidateAntiForgeryToken]
[OrgScopeNotApplicable("service-to-service: the reconciliation of an agency's import, which HR.Core shows to its central users alone")]
public sealed class AgencyImportInternalController(PayrollDbContext db, ImportBatches batches) : ControllerBase
{
    /// <summary>Reads. No form and no session reach it: the policy takes the service's own token alone, so there is no antiforgery token to check.</summary>
    [HttpPost("presence")]
    [IgnoreAntiforgeryToken]
    public async Task<ActionResult<PayrollPresence>> Presence([FromBody] AgencyPresenceQuestion question, CancellationToken ct)
    {
        if (!question.IsAnswerable)
            return BadRequest();
        var asked = question.EmployeeIds.Distinct().ToList();
        var profiles = await db.EmployeePayProfiles.AsNoTracking().Where(p => asked.Contains(p.EmployeeId))
            .GroupBy(p => p.EmployeeId)
            .Select(g => new { g.Key, Paid = g.Any(p => p.IsActive && p.BaseSalary > 0 && p.PayGradeId != null) })
            .ToDictionaryAsync(p => p.Key, p => p.Paid, ct);
        var accounts = await db.EmployeeBankAccounts.AsNoTracking()
            .Where(a => asked.Contains(a.EmployeeId) && (a.Status == BankAccountStatus.Active || a.Status == BankAccountStatus.PendingVerification))
            .GroupBy(a => a.EmployeeId)
            .Select(g => g.Any(a => a.Status == BankAccountStatus.Active))
            .ToListAsync(ct);
        return new PayrollPresence(
            [.. asked.Where(id => !profiles.ContainsKey(id))],
            [.. asked.Where(id => !profiles.GetValueOrDefault(id))],
            accounts.Count(verified => verified),
            accounts.Count(verified => !verified),
            await db.OrgUnitSnapshots.CountAsync(u => question.UnitIds.Contains(u.Id), ct),
            question.WithFiles ? await FilesAsync(ct) : []);
    }

    /// <summary>The latest files that were applied, a line for each part.</summary>
    private async Task<IReadOnlyList<AppliedPayFile>> FilesAsync(CancellationToken ct)
    {
        var applied = await batches.ListAsync(
            [ImportBatchKind.PayAndAccounts, ImportBatchKind.BankConfirmation], new ImportBatchFilter { Status = ImportBatchStatus.Applied }, ct);
        return
        [
            .. applied.Items.SelectMany(line => line.Totals.Select(t => new AppliedPayFile(
                line.Batch.Kind, line.Batch.Number, line.Batch.EndedAt, t.Part, t.Source, t.Made, t.Existing, t.Refused, t.Waiting)))
        ];
    }
}
