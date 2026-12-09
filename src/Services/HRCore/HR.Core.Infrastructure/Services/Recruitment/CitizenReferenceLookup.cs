using System.Linq.Expressions;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Recruitment;

/// <summary>
/// PLAN-69 (P-7): a candidate's reference number comes from one national sequence and carries no agency, so the anonymous lookups
/// (the portal's one-time code, Track) look for it agency by agency — each read inside that agency (the agencies HR.Core knows, its
/// Tenants table), never across agencies. A reference is unique across agencies, so at most one agency answers; the caller then
/// works inside the agency of the row it found. Every agency is read every time (no stop at the first answer), so the work of a
/// request does not tell whether, or in which agency, a reference exists (the one-time code's constant-time rule).
/// </summary>
public static class CitizenReferenceLookup
{
    public static async Task<CitizenApplication?> FindAsync(
        HRCoreDbContext db,
        Expression<Func<CitizenApplication, bool>> match,
        CancellationToken ct = default)
    {
        // Tenants is global (no TenantId, excluded from row-level security).
        var agencies = await db.Tenants.AsNoTracking().OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(ct);
        CitizenApplication? found = null;
        foreach (var agency in agencies)
        {
            using var inAgency = TenantIdFlow.Enter(agency);
            var row = await db.CitizenApplications.AsNoTracking().FirstOrDefaultAsync(match, ct);
            found ??= row;
        }

        return found;
    }
}
