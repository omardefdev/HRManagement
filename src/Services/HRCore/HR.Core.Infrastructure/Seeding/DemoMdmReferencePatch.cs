using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HR.Core.Infrastructure.Seeding;

/// <summary>
/// PLAN-84 (P-4, D-84-1): the demo's jobs and positions carry the grade codes <c>G1</c>..<c>G6</c> and Payroll's demo grades
/// <c>G1</c>..<c>G10</c>, while the national pack holds <c>GR-01</c>..<c>GR-15</c> and <c>GR-EX</c>; the establishment's check refused the demo's
/// own catalogue. This patch adds to the default agency's reference each of <c>G1</c>..<c>G10</c> that it does not hold. A code that is there —
/// active or not, under any name, the owner's or a seed's — is left exactly as it is: the patch adds rows and edits, deactivates or deletes
/// none, and touches no other kind. Reached only from <see cref="DemoSeedOrchestrator"/> (the Demo seed profile), at every start.
/// </summary>
public static class DemoMdmReferencePatch
{
    public const string SourceAuthority = "بيانات العرض";

    /// <summary>The demo's grade codes and their names, in order.</summary>
    public static readonly IReadOnlyList<(string Code, string NameAr)> Grades =
    [
        ("G1", "الدرجة الأولى"),
        ("G2", "الدرجة الثانية"),
        ("G3", "الدرجة الثالثة"),
        ("G4", "الدرجة الرابعة"),
        ("G5", "الدرجة الخامسة"),
        ("G6", "الدرجة السادسة"),
        ("G7", "الدرجة السابعة"),
        ("G8", "الدرجة الثامنة"),
        ("G9", "الدرجة التاسعة"),
        ("G10", "الدرجة العاشرة"),
    ];

    /// <summary>Adds the missing codes in one save; returns the codes it added (none on a second run).</summary>
    public static async Task<IReadOnlyList<string>> ApplyAsync(HRCoreDbContext db, ILogger? logger = null, CancellationToken ct = default)
    {
        var agencyId = TenantDefaults.DefaultTenantId;
        // Every grade row of the default agency, active or not: a code the owner added by hand under another name stays his.
        var existing = await db.ReferenceCatalogEntries
            .OwnOrNational(agencyId)
            .AsNoTracking()
            .Where(e => e.TenantId == agencyId && e.CatalogKind == CatalogKind.Grade)
            .Select(e => e.Code)
            .ToListAsync(ct);
        var held = new HashSet<string>(existing, StringComparer.Ordinal);

        var added = new List<string>();
        foreach (var (code, nameAr) in Grades)
        {
            if (held.Contains(code))
                continue;
            db.ReferenceCatalogEntries.Add(new ReferenceCatalogEntry
            {
                TenantId = agencyId,
                CatalogKind = CatalogKind.Grade,
                Code = code,
                NameAr = nameAr,
                IsActive = true,
                Version = 1,
                SourceAuthority = SourceAuthority
            });
            added.Add(code);
        }

        if (added.Count == 0)
            return added;

        await db.SaveChangesAsync(ct);
        logger?.LogInformation(
            "Demo reference patch added {Count} grade code(s) to the default agency: {Codes}",
            added.Count,
            string.Join(", ", added));
        return added;
    }
}
