using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HRManagement.SharedKernel.MasterData;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Establishment;

/// <summary>A qualification code in use that the forms' check refuses, with how many employees and requisitions carry it.</summary>
public sealed record UnreferencedQualificationCode(string Code, int EmployeeCount, int RequisitionCount);

/// <summary>
/// PLAN-85 (P-9): PLAN-84's list of the grades' tab, for the qualifications: one act makes a code right that a hundred employees carry,
/// instead of a hundred forms. The id of a course, which the training system writes on a completed training, is not such a code.
/// </summary>
public sealed class UnreferencedQualificationCodeReport(HRCoreDbContext db, IReferenceDataProvider referenceData)
{
    public async Task<IReadOnlyList<UnreferencedQualificationCode>> ListAsync(CancellationToken ct = default)
    {
        var employees = await db.Qualifications.AsNoTracking()
            .Where(q => q.QualificationCode != null)
            .GroupBy(q => q.QualificationCode!)
            .Select(g => new { Code = g.Key, Count = g.Select(q => q.EmployeeId).Distinct().Count() })
            .ToListAsync(ct);
        var requisitions = await db.RecruitmentRequisitions.AsNoTracking()
            .Where(r => r.MinQualificationCode != null)
            .GroupBy(r => r.MinQualificationCode!)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var employeeCounts = employees.Where(e => IsTypedCode(e.Code)).ToDictionary(e => e.Code, e => e.Count, StringComparer.Ordinal);
        var requisitionCounts = requisitions.Where(r => IsTypedCode(r.Code)).ToDictionary(r => r.Code, r => r.Count, StringComparer.Ordinal);

        var result = new List<UnreferencedQualificationCode>();
        foreach (var code in employeeCounts.Keys.Union(requisitionCounts.Keys, StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal))
        {
            // A code the reference holds and has ended is defined: it was right when it was written.
            if (await referenceData.GetByCodeAsync(CatalogKind.Qualification, code, ct) is not null)
                continue;
            result.Add(new UnreferencedQualificationCode(code, employeeCounts.GetValueOrDefault(code), requisitionCounts.GetValueOrDefault(code)));
        }

        return result;
    }

    private static bool IsTypedCode(string code) => !string.IsNullOrWhiteSpace(code) && !Qualification.IsCourseCode(code);
}
