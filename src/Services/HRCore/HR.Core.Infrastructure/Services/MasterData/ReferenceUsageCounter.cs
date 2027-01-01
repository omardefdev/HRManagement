using HR.Core.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.MasterData;

/// <summary>
/// How many records of the session's agency carry a code: the counts <see cref="HR.Core.Domain.Services.ReferenceImpactAnalyzer"/> asks for,
/// one body for the reference's page and its API.
/// </summary>
public static class ReferenceUsageCounter
{
    public static Task<int> CountAsync(HRCoreDbContext db, string entity, string code, CancellationToken ct = default) => entity switch
    {
        "JobCatalogEntry.GradeCode" => db.JobCatalogEntries.CountAsync(e => e.GradeCode == code, ct),
        "JobCatalogEntry.OccupationalGroup" => db.JobCatalogEntries.CountAsync(e => e.OccupationalGroup == code, ct),
        "EmploymentRecord" => db.EmploymentRecords.CountAsync(r => r.JobClassificationCode == code, ct),
        "CareerPathStep" => db.CareerPathSteps.CountAsync(s => s.JobClassificationCode == code, ct),
        // PLAN-85 (P-9): the forms take these two from the reference.
        "Qualification" => db.Qualifications.CountAsync(q => q.QualificationCode == code, ct),
        "RecruitmentRequisition.MinQualificationCode" => db.RecruitmentRequisitions.CountAsync(r => r.MinQualificationCode == code, ct),
        _ => Task.FromResult(0)
    };
}
