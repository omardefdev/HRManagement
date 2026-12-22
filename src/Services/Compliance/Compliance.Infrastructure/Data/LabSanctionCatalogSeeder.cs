using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using HRManagement.ServiceDefaults.Seeding;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Compliance.Infrastructure.Data;

/// <summary>
/// PLAN-76 (P-5): the lab catalogue of sanctions — «مختبري — ليست قيماً قانونية». Run by Compliance's start under the seed profiles
/// <c>Demo</c> and <c>Acceptance</c> only, at every start, inside each seeded agency (every acceptance agency; the default agency for the
/// demo): it adds a lab version, already published, for a regime of the pack that has no version yet. Being seeded is the only way past
/// the three people and the certification gate. Its values are a lab's, cite <c>SYR-LAW-50-2004</c> article 137 as a lab reference, and
/// exist nowhere else in product code.
/// </summary>
public static class LabSanctionCatalogSeeder
{
    public const string LabSourceId = "SYR-LAW-50-2004";
    public const string LabArticle = "137";
    public const decimal LabCapPercent = 25m;

    private sealed record LabType(
        string Code, int Rank, string NameAr, SanctionCategory Category,
        decimal? DeductionPercent = null, int? DeductionMonths = null,
        int? SuspensionDays = null, decimal? SuspensionPayPercent = null,
        int? PromotionBlockMonths = null, int? ErasureMonths = null);

    private static readonly LabType[] Types =
    [
        new("LAB-WARN", 1, "تنبيه", SanctionCategory.Minor, ErasureMonths: 12),
        new("LAB-DED-10x3", 2, "حسم 10 % لثلاثة أشهر", SanctionCategory.Minor, DeductionPercent: 10m, DeductionMonths: 3, ErasureMonths: 12),
        new("LAB-DED-20x2", 3, "حسم 20 % لشهرين", SanctionCategory.Minor, DeductionPercent: 20m, DeductionMonths: 2, ErasureMonths: 12),
        new("LAB-PROMO-12", 4, "حجب الترفيع سنة", SanctionCategory.Minor, PromotionBlockMonths: 12, ErasureMonths: 24),
        new("LAB-SUSP-10", 5, "وقف عن العمل عشرة أيام بلا أجر", SanctionCategory.Major, SuspensionDays: 10, SuspensionPayPercent: 0m, ErasureMonths: 24),
        new("LAB-DISMISS", 6, "تسريح تأديبي", SanctionCategory.Dismissal),
    ];

    /// <summary>The step for the profile: every acceptance agency inside its own frame, or the default agency for the demo.</summary>
    public static async Task SeedAsync(ComplianceDbContext db, SeedProfile profile, CancellationToken ct = default)
    {
        if (profile == SeedProfile.Acceptance)
        {
            foreach (var agency in AcceptanceSeedCatalog.Agencies)
            {
                using var frame = AcceptanceSeedExecution.Push(agency);
                await SeedAgencyAsync(db, agency.Id, DateTime.UtcNow, ct);
            }

            return;
        }

        if (profile == SeedProfile.Demo)
        {
            using var frame = TenantIdFlow.Enter(TenantDefaults.DefaultTenantId);
            await SeedAgencyAsync(db, TenantDefaults.DefaultTenantId, DateTime.UtcNow, ct);
        }
    }

    /// <summary>One agency (the caller's frame): a lab version for each regime of the pack that has none. Returns how many it added.</summary>
    public static async Task<int> SeedAgencyAsync(ComplianceDbContext db, Guid tenantId, DateTime now, CancellationToken ct = default)
    {
        var known = await db.Set<DisciplinaryCatalogVersion>().AsNoTracking().Select(v => v.LegalRegimeId).Distinct().ToListAsync(ct);
        var versions = new List<DisciplinaryCatalogVersion>();
        foreach (var regime in ServiceRegimeListRules.Regimes().Where(r => !known.Contains(r.LegalRegimeId)))
        {
            var version = new DisciplinaryCatalogVersion
            {
                TenantId = tenantId,
                LegalRegimeId = regime.LegalRegimeId,
                Number = 1,
                MonthlyDeductionCapPercent = LabCapPercent,
                IsLab = true,
                State = CatalogVersionState.Published,
                PublishedAt = now
            };
            foreach (var t in Types)
            {
                version.Types.Add(new DisciplinarySanctionType
                {
                    TenantId = tenantId,
                    CatalogVersionId = version.Id,
                    Code = t.Code,
                    Rank = t.Rank,
                    NameAr = t.NameAr,
                    Category = t.Category,
                    LegalSourceId = LabSourceId,
                    Article = LabArticle,
                    DeductionPercent = t.DeductionPercent,
                    DeductionMonths = t.DeductionMonths,
                    SuspensionDays = t.SuspensionDays,
                    SuspensionPayPercent = t.SuspensionPayPercent,
                    PromotionBlockMonths = t.PromotionBlockMonths,
                    ErasureMonths = t.ErasureMonths
                });
            }

            db.Set<DisciplinaryCatalogVersion>().Add(version);
            versions.Add(version);
        }

        if (versions.Count == 0)
            return 0;

        try
        {
            await db.SaveChangesAsync(ct);
            return versions.Count;
        }
        catch (DbUpdateException)
        {
            // Another replica seeded the same regime at the same moment: the unique indexes keep one; the next start adds what is missing.
            return 0;
        }
        finally
        {
            // Only the seed's own rows leave the tracker: whatever the caller tracks stays.
            foreach (var version in versions)
            {
                foreach (var type in version.Types)
                    db.Entry(type).State = EntityState.Detached;
                db.Entry(version).State = EntityState.Detached;
            }
        }
    }
}
