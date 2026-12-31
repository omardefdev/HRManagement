using HR.Core.Domain.Entities;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HRManagement.SharedKernel.Legal;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Legal;

/// <summary>SYR-007: exception queue for unclassified service regimes.</summary>
public sealed class ServiceRegimeExceptionService(HRCoreDbContext db)
{
    public async Task<ServiceRegimeException?> EnqueueIfUnclassifiedAsync(
        Employee employee,
        EmploymentRecord? employmentRecord,
        ServiceRegimeExceptionSource sourceContext,
        string? legalSourceId,
        string? attemptedRegimeId = null,
        CancellationToken ct = default)
    {
        var regimeId = employmentRecord?.LegalRegimeId;
        if (!ServiceRegimeExceptionRules.ShouldEnqueueOnHire(regimeId))
            return null;

        var existing = await db.ServiceRegimeExceptions
            .FirstOrDefaultAsync(e =>
                e.EmployeeId == employee.Id
                && e.ExceptionType == ServiceRegimeExceptionType.UnclassifiedRegime
                && e.Status == ServiceRegimeExceptionStatus.Open, ct);

        if (existing is not null)
            return existing;

        var reason = sourceContext switch
        {
            ServiceRegimeExceptionSource.Backfill => ServiceRegimeExceptionRules.BuildBackfillReason(),
            ServiceRegimeExceptionSource.Transition => ServiceRegimeExceptionRules.BuildTransitionReason(),
            _ => ServiceRegimeExceptionRules.BuildHireReason(legalSourceId)
        };

        var entry = new ServiceRegimeException
        {
            EmployeeId = employee.Id,
            EmploymentRecordId = employmentRecord?.Id,
            ExceptionType = ServiceRegimeExceptionType.UnclassifiedRegime,
            Status = ServiceRegimeExceptionStatus.Open,
            SourceContext = sourceContext,
            LegalSourceId = legalSourceId,
            AttemptedRegimeId = attemptedRegimeId,
            Reason = reason
        };

        db.ServiceRegimeExceptions.Add(entry);
        await db.SaveChangesAsync(ct);
        return entry;
    }

    public async Task<ServiceRegimeException?> EnqueueArticle159Async(
        Guid employeeId,
        Guid? employmentRecordId,
        string fromRegimeId,
        string toRegimeId,
        string conflictingEntitlementsJson,
        ServiceRegimeExceptionSource sourceContext,
        CancellationToken ct = default)
    {
        var existing = await db.ServiceRegimeExceptions
            .FirstOrDefaultAsync(e =>
                e.EmployeeId == employeeId
                && e.ExceptionType == ServiceRegimeExceptionType.Article159Conflict
                && e.Status == ServiceRegimeExceptionStatus.Open, ct);

        if (existing is not null)
            return existing;

        var entry = new ServiceRegimeException
        {
            EmployeeId = employeeId,
            EmploymentRecordId = employmentRecordId,
            ExceptionType = ServiceRegimeExceptionType.Article159Conflict,
            Status = ServiceRegimeExceptionStatus.Open,
            SourceContext = sourceContext,
            AttemptedRegimeId = toRegimeId,
            Reason = ServiceRegimeExceptionRules.BuildArticle159Reason(fromRegimeId, toRegimeId),
            ConflictingEntitlementsJson = conflictingEntitlementsJson
        };

        db.ServiceRegimeExceptions.Add(entry);
        await db.SaveChangesAsync(ct);
        return entry;
    }

    /// <summary>
    /// The decision and the note of a conflict of article 159. PLAN-82 (P-10): it changes no regime; that is a request two people decide.
    /// </summary>
    public async Task<string?> ResolveArticle159Async(
        Guid exceptionId,
        string legalDecisionId,
        string resolution,
        Guid? resolvedBy,
        string? conflictNotes = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(legalDecisionId))
            return ServiceRegimeArticle159Rules.LegalDecisionRequiredMessage;

        if (string.IsNullOrWhiteSpace(resolution))
            return ServiceRegimeExceptionRules.ResolutionRequiredMessage;

        var entry = await db.ServiceRegimeExceptions
            .Include(e => e.EmploymentRecord)
            .FirstOrDefaultAsync(e => e.Id == exceptionId, ct);

        if (entry is null)
            return ServiceRegimeExceptionRules.NotFoundMessage;

        if (entry.ExceptionType != ServiceRegimeExceptionType.Article159Conflict)
            return "هذا الإجراء مخصص لاستثناءات المادة 159.";

        if (entry.Status != ServiceRegimeExceptionStatus.Open)
            return ServiceRegimeExceptionRules.AlreadyResolvedMessage;

        entry.Status = ServiceRegimeExceptionStatus.Resolved;
        entry.LegalDecisionId = legalDecisionId.Trim();
        entry.ConflictNotes = string.IsNullOrWhiteSpace(conflictNotes) ? null : conflictNotes.Trim();
        entry.Resolution = resolution.Trim();
        entry.ResolvedBy = resolvedBy;
        entry.ResolvedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<string?> DismissAsync(
        Guid exceptionId,
        string resolution,
        Guid? resolvedBy,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(resolution))
            return ServiceRegimeExceptionRules.ResolutionRequiredMessage;

        var entry = await db.ServiceRegimeExceptions.FindAsync([exceptionId], ct);
        if (entry is null)
            return ServiceRegimeExceptionRules.NotFoundMessage;

        if (entry.Status != ServiceRegimeExceptionStatus.Open)
            return ServiceRegimeExceptionRules.AlreadyResolvedMessage;

        // PLAN-82 (P-10): closing it would take him off the list while his record still stops the payroll.
        if (entry.ExceptionType == ServiceRegimeExceptionType.UnclassifiedRegime
            && await db.EmploymentRecords.AnyAsync(r => r.EmployeeId == entry.EmployeeId && r.EndDate == null && r.LegalRegimeId == null, ct))
            return ServiceRegimeExceptionRules.StillUnclassifiedMessage;

        entry.Status = ServiceRegimeExceptionStatus.Dismissed;
        entry.Resolution = resolution.Trim();
        entry.ResolvedBy = resolvedBy;
        entry.ResolvedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<bool> HasOpenExceptionAsync(Guid employeeId, CancellationToken ct = default) =>
        await db.ServiceRegimeExceptions.AsNoTracking()
            .AnyAsync(e =>
                e.EmployeeId == employeeId
                && e.Status == ServiceRegimeExceptionStatus.Open, ct);
}
