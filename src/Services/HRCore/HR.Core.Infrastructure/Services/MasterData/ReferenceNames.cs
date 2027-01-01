using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.MasterData;

/// <summary>
/// PLAN-85 (P-9): the Arabic names of the codes some records carry, for a page that prints them: the agency's own name of a code, else the
/// national one; a code that has ended or was stopped keeps its name. A code the reference does not know has none.
/// </summary>
public static class ReferenceNames
{
    public static async Task<IReadOnlyDictionary<string, string>> OfAsync(
        HRCoreDbContext db, CatalogKind kind, IEnumerable<string?> codes, CancellationToken ct = default)
    {
        var wanted = codes.OfType<string>().Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0)
            return new Dictionary<string, string>();
        var agency = db.CurrentTenantId ?? TenantDefaults.DefaultTenantId;
        var rows = await db.ReferenceCatalogEntries.OwnOrNational(agency).AsNoTracking()
            .Where(e => e.CatalogKind == kind && wanted.Contains(e.Code))
            .Select(e => new { e.Code, e.NameAr, Own = e.TenantId == agency })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.Code, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Own).First().NameAr, StringComparer.Ordinal);
    }
}
