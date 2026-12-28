using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Services;

/// <summary>PLAN-81 (P-5): a class of the records matrix (SYR-015): its code, both names and its years of retention.</summary>
public sealed record ArchiveRecordClass(string Code, string NameAr, string NameEn, int RetentionYears);

/// <summary>
/// PLAN-81 (P-5, D-81-1): the four classes an automatic item can have, with the names and the retention the records matrix gives them
/// (<c>docs/syr/records-retention-matrix.json</c>; a unit test holds the two equal). Each is made in an agency when an event or an old item
/// first needs it — never at a start, or the seeds would find a classification and stop. An agency's own row with the code is used as it is.
/// </summary>
public static class ArchiveRecordClasses
{
    public static readonly ArchiveRecordClass EmployeeFile = new("employee-file", "ملف العامل", "Employee Personnel File", 75);

    public static readonly ArchiveRecordClass AdministrativeDecision = new("administrative-decision", "القرار الإداري", "Administrative Decision", 30);

    public static readonly ArchiveRecordClass InvestigationCase = new("investigation-case", "ملف التحقيق", "Investigation / Disciplinary Case", 20);

    public static readonly ArchiveRecordClass ComplaintGrievance = new("complaint-grievance", "الشكوى والتظلم", "Complaint and Grievance", 10);

    public static readonly IReadOnlyList<ArchiveRecordClass> All = [EmployeeFile, AdministrativeDecision, InvestigationCase, ComplaintGrievance];

    /// <summary>The index that keeps one classification per agency and code (<c>ArchiveDbContext</c>).</summary>
    public const string AgencyCodeIndex = "IX_DocumentClassifications_TenantId_Code";

    public static ArchiveRecordClass? Find(string? code) => All.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.Ordinal));

    /// <summary>The agency's row of the class, made if it is missing (its own save: a parallel maker's row is taken).</summary>
    public static async Task<DocumentClassification> EnsureAsync(ArchiveDbContext db, ArchiveRecordClass recordClass, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recordClass);
        var existing = await db.DocumentClassifications.FirstOrDefaultAsync(c => c.Code == recordClass.Code, ct);
        if (existing is not null)
            return existing;

        var created = new DocumentClassification
        {
            Code = recordClass.Code,
            NameAr = recordClass.NameAr,
            NameEn = recordClass.NameEn,
            RetentionYears = recordClass.RetentionYears,
            RetentionCode = recordClass.Code
        };
        db.DocumentClassifications.Add(created);
        try
        {
            await db.SaveChangesAsync(ct);
            return created;
        }
        catch (DbUpdateException ex) when (ArchiveUniqueViolations.IsViolationOf(ex, AgencyCodeIndex))
        {
            db.Entry(created).State = EntityState.Detached;
            var kept = await db.DocumentClassifications.FirstOrDefaultAsync(c => c.Code == recordClass.Code, ct);
            if (kept is null)
                throw;
            return kept;
        }
    }
}

/// <summary>Which index a refused save broke: a duplicate is one index's answer, and any other refusal is an error.</summary>
public static class ArchiveUniqueViolations
{
    /// <summary>
    /// A unique violation of <paramref name="index"/> alone (PostgreSQL names it); a store that names none (SQLite, in tests) by the code only.
    /// </summary>
    public static bool IsViolationOf(DbUpdateException exception, string index)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.InnerException is Npgsql.PostgresException postgres
            ? postgres.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation && string.Equals(postgres.ConstraintName, index, StringComparison.Ordinal)
            : HRManagement.ServiceDefaults.IntegrationMessageInboxExtensions.IsUniqueViolation(exception);
    }
}
