using HR.Core.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Establishment;

/// <summary>A grade code in use that the establishment's check refuses, with how many active jobs and positions carry it.</summary>
public sealed record UnreferencedGradeCode(string Code, int JobCount, int PositionCount);

/// <summary>
/// PLAN-84 (P-4): every grade code that an active job of the catalogue or a funded position carries and that
/// <see cref="EstablishmentReferenceValidator"/> refuses today. It reads through the validator, so the card on the reference's page and the
/// position's form cannot disagree.
/// </summary>
public sealed class UnreferencedGradeCodeReport(HRCoreDbContext db, EstablishmentReferenceValidator validator)
{
    public async Task<IReadOnlyList<UnreferencedGradeCode>> ListAsync(CancellationToken ct = default)
    {
        var jobs = await db.JobCatalogEntries.AsNoTracking()
            .Where(e => e.IsActive)
            .GroupBy(e => e.GradeCode)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var positions = await db.FundedPositions.AsNoTracking()
            .GroupBy(p => p.GradeCode)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var jobCounts = jobs.Where(j => !string.IsNullOrWhiteSpace(j.Code)).ToDictionary(j => j.Code, j => j.Count, StringComparer.Ordinal);
        var positionCounts = positions.Where(p => !string.IsNullOrWhiteSpace(p.Code)).ToDictionary(p => p.Code, p => p.Count, StringComparer.Ordinal);

        var result = new List<UnreferencedGradeCode>();
        foreach (var code in jobCounts.Keys.Union(positionCounts.Keys, StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal))
        {
            if (await validator.ValidateGradeCodeAsync(code, ct: ct) is null)
                continue;
            result.Add(new UnreferencedGradeCode(
                code,
                jobCounts.GetValueOrDefault(code),
                positionCounts.GetValueOrDefault(code)));
        }

        return result;
    }
}
