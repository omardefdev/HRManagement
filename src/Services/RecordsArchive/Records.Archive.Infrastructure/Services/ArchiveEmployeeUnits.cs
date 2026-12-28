using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Services;

/// <summary>
/// PLAN-81 (P-6): HR.Core could not be asked for an employee's unit. The bus retries it, as it retries a missing number, and then parks the
/// message; a form says so and saves nothing. The message names no employee.
/// </summary>
public sealed class ArchiveEmployeeUnitUnavailableException(string reason, Exception? inner = null)
    : Exception($"HR.Core could not be asked for an employee's unit: {reason}.", inner);

/// <summary>PLAN-81 (P-6): what the archive knows of an employee: whether he exists, and his present unit if he has one.</summary>
public readonly record struct ArchiveEmployeeUnit(bool IsKnown, Guid? OrgUnitId);

/// <summary>
/// PLAN-81 (P-6): an employee's unit from the archive's own snapshot. An employee it has none of — everybody hired before this release — is
/// asked for once: HR.Core's by-ids lookup answers his unit, and the answer becomes his snapshot, in the caller's save. «No unit» is not kept as an
/// answer: HR.Core may give him one with no message, so he is asked for again until he has one.
/// </summary>
public sealed class ArchiveEmployeeUnits(ArchiveDbContext db, IHrCoreLookupClient lookup)
{
    public async Task<ArchiveEmployeeUnit> ResolveAsync(Guid employeeId, CancellationToken ct = default)
    {
        var snapshot = db.EmployeeOrgUnitSnapshots.Local.FirstOrDefault(s => s.EmployeeId == employeeId)
            ?? await db.EmployeeOrgUnitSnapshots.FirstOrDefaultAsync(s => s.EmployeeId == employeeId, ct);
        if (snapshot?.PrimaryOrgUnitId is { } unit)
            return new ArchiveEmployeeUnit(true, unit);

        HrCoreLookupItem? known;
        try
        {
            known = (await lookup.GetEmployeesByIdsAsync([employeeId], ct)).FirstOrDefault(i => i.Id == employeeId);
        }
        // Any failure of the lookup (a refusal, a time-out, an open circuit) is «could not ask»; only the caller's own cancellation propagates.
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw new ArchiveEmployeeUnitUnavailableException(ex.GetType().Name, ex);
        }

        if (known?.OrgUnitId is not { } answered)
            return new ArchiveEmployeeUnit(known is not null || snapshot is not null, null);

        if (snapshot is null)
            db.EmployeeOrgUnitSnapshots.Add(snapshot = new EmployeeOrgUnitSnapshot { EmployeeId = employeeId, TenantId = db.CurrentTenantId ?? Guid.Empty });
        snapshot.PrimaryOrgUnitId = answered;
        return new ArchiveEmployeeUnit(true, answered);
    }
}
