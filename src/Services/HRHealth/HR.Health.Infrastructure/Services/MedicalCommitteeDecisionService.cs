using HR.Health.Domain.Enums;
using HR.Health.Domain.Services;
using HR.Health.Infrastructure.Data;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace HR.Health.Infrastructure.Services;

/// <summary>
/// PLAN-78 (P-7): the director's approval and rejection of a committee's report. An approval, in one save: the status with who and when;
/// HR.Health's own rows (the retirement file, naming its report, and the status entry); and the decision's message, staged in the bus
/// outbox, for a retirement, limited duties, desk work and a compensation — with <c>Notes</c> empty and no clinical text. Twice, or twice
/// at once, gives one message: the status is checked and the report's concurrency token makes the second save fail. A rejection publishes
/// nothing. A revision's approval (P-10) also marks its original revised, withdraws the original's retirement file and stages
/// <c>IMedicalDecisionRevised</c> — and its own <c>IMedicalDecisionIssued</c> when its recommendation has an effect.
/// </summary>
public sealed class MedicalCommitteeDecisionService(HealthDbContext db, IPublishEndpoint publish, TimeProvider clock)
{
    public const string NotFoundMessage = "التقرير غير موجود";
    public const string ChangedMessage = "تغيّر التقرير أثناء القرار: أعد فتحه ثم حاول مجدداً";
    public const string SourceSystem = "HR.Health";

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public async Task<string?> ApproveAsync(Guid reportId, Guid? deciderId, string? deciderName, CancellationToken ct = default)
    {
        var report = await db.MedicalCommitteeReports
            .Include(r => r.Attendance)
            .Include(r => r.MedicalRecord)
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.Id == reportId, ct);
        if (report?.MedicalRecord is null)
            return NotFoundMessage;

        var now = UtcNow;
        var consents = await db.MedicalConsents.AsNoTracking().Where(c => c.MedicalRecordId == report.MedicalRecordId).ToListAsync(ct);
        var consentActive = HealthPrivacyRules.HasActiveConsent(report.MedicalRecord, consents, now);
        if (MedicalCommitteeDecisionRules.CheckDecider(report, deciderId, consentActive, approving: true) is { } refused)
            return refused;

        // PLAN-78 (P-10): a revision's approval marks its original revised (still approved and unrevised, or refused), withdraws the
        // retirement file the original made, and stages IMedicalDecisionRevised — all in this save.
        HR.Health.Domain.Entities.MedicalCommitteeReport? original = null;
        if (report.RevisesReportId is Guid originalId)
        {
            original = await db.MedicalCommitteeReports.FirstOrDefaultAsync(r => r.Id == originalId, ct);
            if (original is null || original.MedicalRecordId != report.MedicalRecordId)
                return MedicalCommitteeDecisionRules.RevisionTargetMessage;
            if (MedicalCommitteeDecisionRules.MarkRevised(original, report.Id, now) is { } notRevisable)
                return notRevisable;
            // A report from before PLAN-78 made its retirement file with no report id, dated by the session's day.
            var employeeOfOriginal = report.MedicalRecord.EmployeeId;
            var oldDay = original.CommitteeDate;
            var preGovernance = original.IssuedBeforeGovernance
                                && original.Recommendation == HR.Health.Domain.Enums.MedicalCommitteeRecommendation.Retirement;
            foreach (var file in await db.HealthRetirementRecords
                         .Where(f => f.WithdrawnAt == null
                                     && (f.ReportId == originalId
                                         || (preGovernance && f.ReportId == null && f.EmployeeId == employeeOfOriginal && f.EffectiveDate == oldDay)))
                         .ToListAsync(ct))
            {
                file.WithdrawnAt = now;
                file.WithdrawnByReportId = report.Id;
            }
        }

        report.Status = MedicalCommitteeReportStatus.Approved;
        report.DecidedBy = deciderId;
        report.DecidedByName = HealthPrivacyRules.Truncate(deciderName, HR.Health.Domain.Entities.MedicalCommitteeReport.NameMaxLength);
        report.DecidedAt = now;

        var employeeId = report.MedicalRecord.EmployeeId;
        if (original is not null)
            await PublishRevisedAsync(report, original, employeeId, now, ct);
        if (MedicalDecisionWorkflow.RequiresRetirement(report.Recommendation))
            db.HealthRetirementRecords.Add(MedicalDecisionWorkflow.CreateRetirementRecord(
                employeeId, report.EffectiveDate ?? report.CommitteeDate, report.Id));
        if (MedicalDecisionWorkflow.RequiresStatusUpdate(report.Recommendation))
            db.HealthStatusEntries.Add(MedicalDecisionWorkflow.CreateStatusEntry(employeeId, report.Recommendation));

        if (MedicalDecisionWorkflow.ShouldPublishDecision(report.Recommendation))
            await PublishIssuedAsync(report, employeeId, ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ChangedMessage;
        }

        return null;
    }

    public async Task<string?> RejectAsync(Guid reportId, Guid? deciderId, string? deciderName, string? reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return MedicalCommitteeDecisionRules.MissingRejectionReasonMessage;
        var report = await db.MedicalCommitteeReports.Include(r => r.Attendance).FirstOrDefaultAsync(r => r.Id == reportId, ct);
        if (report is null)
            return NotFoundMessage;
        if (MedicalCommitteeDecisionRules.CheckDecider(report, deciderId, consentActive: true, approving: false) is { } refused)
            return refused;

        report.Status = MedicalCommitteeReportStatus.Rejected;
        report.DecidedBy = deciderId;
        report.DecidedByName = HealthPrivacyRules.Truncate(deciderName, HR.Health.Domain.Entities.MedicalCommitteeReport.NameMaxLength);
        report.DecidedAt = UtcNow;
        report.RejectionReason = HealthPrivacyRules.Truncate(reason.Trim(), HR.Health.Domain.Entities.MedicalCommitteeReport.ReasonMaxLength);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ChangedMessage;
        }

        return null;
    }

    /// <summary>PLAN-78 (P-10): the revision's message — the revision, the original and its code, the employee, the time; no free text.</summary>
    [StagesOutboxMessages]
    private Task PublishRevisedAsync(
        HR.Health.Domain.Entities.MedicalCommitteeReport revision, HR.Health.Domain.Entities.MedicalCommitteeReport original, Guid employeeId,
        DateTime now, CancellationToken ct) =>
        publish.Publish<IMedicalDecisionRevised>(new
        {
            RevisionId = revision.Id,
            OriginalDecisionId = original.Id,
            OriginalMedicalRef = MedicalDecisionWorkflow.MapRecommendationToMedicalRef(original.Recommendation),
            EmployeeId = employeeId,
            RevisedAt = now,
            SourceSystem
        }, ct);

    /// <summary>The decision's message: its code, its day, and the members its consumers read. No findings and no free text.</summary>
    [StagesOutboxMessages]
    private Task PublishIssuedAsync(HR.Health.Domain.Entities.MedicalCommitteeReport report, Guid employeeId, CancellationToken ct) =>
        publish.Publish<IMedicalDecisionIssued>(new
        {
            EmployeeId = employeeId,
            EffectiveDate = MedicalCommitteeDecisionRules.DecisionDay(report).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            MedicalRef = MedicalDecisionWorkflow.MapRecommendationToMedicalRef(report.Recommendation),
            Notes = string.Empty,
            SourceSystem,
            CorrelationId = report.Id.ToString(),
            DecisionId = (Guid?)report.Id,
            ReviewDate = report.DutyReviewDay is DateOnly review ? review.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : (DateTime?)null,
            report.CompensationAmount,
            LegalReference = report.CompensationLegalReference
        }, ct);
}
