using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

namespace HR.Training.Infrastructure.Services;

/// <summary>The outcome of an enrollment: the enrollment saved, or the refusal (nothing was written).</summary>
public sealed record EnrollmentOutcome(TrainingEnrollment? Enrollment, string? Refusal)
{
    public bool Enrolled => Enrollment is not null;

    public static EnrollmentOutcome Refused(string reason) => new(null, reason);
}

/// <summary>
/// PLAN-80 (P-5, G-TBH-04, D-80-1): the only code that adds a classroom enrollment. Each enrollment is saved with its basis (an approved
/// nomination, or a direct enrollment by the approver with its written reason), its four checklist rows, and its first step marked with the
/// evidence of that basis and the acting user — in one save, together with whatever the caller staged (the nomination's approval). An
/// employee holds one open enrollment per course: the partial unique index refuses a second one, two approvals at once included, and the
/// refusal leaves everything as it was (the nomination stays pending). The seeders insert rows of their own by the same rules.
/// </summary>
public sealed class TrainingEnrollmentService(TrainingDbContext db)
{
    /// <summary>Enrolls the nomination's employee; the caller has staged the nomination's approval, which is saved with the enrollment.</summary>
    public Task<EnrollmentOutcome> EnrollFromNominationAsync(TrainingNomination nomination, Guid actor, CancellationToken ct = default) =>
        EnrollAsync(nomination.CourseId, nomination.EmployeeId, actor, EnrollmentBasis.Nomination, nomination.Id, null,
            TrainingEnrollmentRules.NominationEvidence(nomination.Id), ct);

    /// <summary>The approver's direct enrollment, with its written reason.</summary>
    public Task<EnrollmentOutcome> EnrollDirectlyAsync(Guid courseId, Guid employeeId, string? reason, Guid actor, CancellationToken ct = default)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return Task.FromResult(EnrollmentOutcome.Refused(TrainingEnrollmentRules.DirectReasonRequired));
        if (trimmed.Length > TrainingEnrollmentRules.DirectReasonMaxLength)
            trimmed = trimmed[..TrainingEnrollmentRules.DirectReasonMaxLength];
        return EnrollAsync(courseId, employeeId, actor, EnrollmentBasis.Direct, null, trimmed, TrainingEnrollmentRules.DirectEvidence(actor), ct);
    }

    private async Task<EnrollmentOutcome> EnrollAsync(
        Guid courseId, Guid employeeId, Guid actor, EnrollmentBasis basis, Guid? nominationId, string? reason, string evidence, CancellationToken ct)
    {
        var course = await db.TrainingCourses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == courseId, ct);
        if (course is null)
            return EnrollmentOutcome.Refused(TrainingEnrollmentRules.CourseNotFound);
        // PLAN-80 (P-10): an archived course takes no nomination and no enrollment.
        if (course.ArchivedAt is not null)
            return EnrollmentOutcome.Refused(TrainingArchive.CourseArchived);
        if (await db.TrainingEnrollments.AsNoTracking().AnyAsync(e => e.CourseId == courseId && e.EmployeeId == employeeId
                && (e.Status == EnrollmentStatus.Enrolled || e.Status == EnrollmentStatus.Attended), ct))
            return EnrollmentOutcome.Refused(TrainingEnrollmentRules.OpenEnrollmentExists);

        var now = DateTime.UtcNow;
        var enrollment = new TrainingEnrollment
        {
            CourseId = courseId,
            EmployeeId = employeeId,
            EnrolledAt = now,
            Status = EnrollmentStatus.Enrolled,
            Basis = basis,
            NominationId = nominationId,
            DirectReason = reason,
            EnrolledBy = actor,
        };
        var checklist = TrainingChecklistDefaults.CreateFor(enrollment.Id).ToList();
        TrainingChecklistDefaults.Mark(checklist.Single(c => c.Step == TrainingChecklistStep.Enrolled), actor, evidence);
        db.TrainingEnrollments.Add(enrollment);
        db.TrainingChecklists.AddRange(checklist);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ConcurrencyExtensions.IsUniqueViolation(ex, TrainingEnrollmentRules.OpenIndexName))
        {
            // Another approval enrolled the employee meanwhile: nothing of this save was written.
            db.Entry(enrollment).State = EntityState.Detached;
            foreach (var step in checklist)
                db.Entry(step).State = EntityState.Detached;
            return EnrollmentOutcome.Refused(TrainingEnrollmentRules.OpenEnrollmentExists);
        }

        return new EnrollmentOutcome(enrollment, null);
    }
}
