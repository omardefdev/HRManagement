using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HR.Training.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-80 (P-5, D-80-1): <see cref="TrainingEnrollmentService"/> is the one way into a course. Each basis writes its own evidence and
/// its actor on the first step, in one save with the four checklist rows; a direct enrollment with no reason is refused; a second open
/// enrollment of an employee in a course is refused and writes nothing. (The unique index behind it is proved on PostgreSQL:
/// Tbh080EnrollmentUniquenessTests.)
/// </summary>
public class Tbh080EnrollmentServiceTests
{
    private static TrainingDbContext Db() =>
        new(new DbContextOptionsBuilder<TrainingDbContext>().UseInMemoryDatabase($"tbh080-{Guid.NewGuid():N}").Options);

    private static async Task<TrainingCourse> CourseAsync(TrainingDbContext db)
    {
        var course = new TrainingCourse { Code = "T80", TitleAr = "دورة", DurationDays = 1 };
        db.TrainingCourses.Add(course);
        await db.SaveChangesAsync();
        return course;
    }

    private static async Task<TrainingChecklist> FirstStepAsync(TrainingDbContext db, Guid enrollmentId)
    {
        var steps = await db.TrainingChecklists.Where(c => c.EnrollmentId == enrollmentId).OrderBy(c => c.Step).ToListAsync();
        Assert.Equal(Enum.GetValues<TrainingChecklistStep>(), steps.Select(s => s.Step));
        Assert.True(TrainingChecklistDefaults.PreCompleteGate(steps));
        return steps[0];
    }

    [Fact]
    public async Task An_approved_nomination_enrolls_with_its_checklist_and_the_nomination_as_evidence()
    {
        await using var db = Db();
        var course = await CourseAsync(db);
        var approver = Guid.NewGuid();
        var nomination = new TrainingNomination { EmployeeId = Guid.NewGuid(), CourseId = course.Id, NominatedBy = Guid.NewGuid() };
        db.TrainingNominations.Add(nomination);
        await db.SaveChangesAsync();

        var outcome = await new TrainingEnrollmentService(db).EnrollFromNominationAsync(nomination, approver);

        Assert.True(outcome.Enrolled, outcome.Refusal);
        var enrollment = outcome.Enrollment!;
        Assert.Equal((EnrollmentBasis.Nomination, nomination.Id, approver, EnrollmentStatus.Enrolled),
            (enrollment.Basis!.Value, enrollment.NominationId!.Value, enrollment.EnrolledBy!.Value, enrollment.Status));
        var first = await FirstStepAsync(db, enrollment.Id);
        Assert.Equal(TrainingEnrollmentRules.NominationEvidence(nomination.Id), first.EvidenceRef);
        Assert.Equal(approver, first.CompletedBy);
    }

    [Fact]
    public async Task A_direct_enrollment_needs_a_written_reason_and_names_its_approver()
    {
        await using var db = Db();
        var course = await CourseAsync(db);
        var approver = Guid.NewGuid();
        var service = new TrainingEnrollmentService(db);

        foreach (var reason in new[] { null, "", "   " })
        {
            var refused = await service.EnrollDirectlyAsync(course.Id, Guid.NewGuid(), reason, approver);
            Assert.Equal(TrainingEnrollmentRules.DirectReasonRequired, refused.Refusal);
        }
        Assert.Equal(0, await db.TrainingEnrollments.CountAsync());

        var outcome = await service.EnrollDirectlyAsync(course.Id, Guid.NewGuid(), "  حاجة الإدارة الملحّة  ", approver);
        Assert.True(outcome.Enrolled, outcome.Refusal);
        Assert.Equal((EnrollmentBasis.Direct, "حاجة الإدارة الملحّة", approver),
            (outcome.Enrollment!.Basis!.Value, outcome.Enrollment.DirectReason, outcome.Enrollment.EnrolledBy!.Value));
        var first = await FirstStepAsync(db, outcome.Enrollment.Id);
        Assert.Equal(TrainingEnrollmentRules.DirectEvidence(approver), first.EvidenceRef);
        Assert.Equal(approver, first.CompletedBy);
    }

    [Theory]
    [InlineData(EnrollmentStatus.Enrolled, false)]
    [InlineData(EnrollmentStatus.Attended, false)]
    [InlineData(EnrollmentStatus.Completed, true)]
    [InlineData(EnrollmentStatus.Cancelled, true)]
    public async Task Only_an_open_enrollment_stands_in_the_way_of_a_new_one(EnrollmentStatus existing, bool enrolls)
    {
        await using var db = Db();
        var course = await CourseAsync(db);
        var employee = Guid.NewGuid();
        db.TrainingEnrollments.Add(new TrainingEnrollment { CourseId = course.Id, EmployeeId = employee, Status = existing });
        await db.SaveChangesAsync();

        var outcome = await new TrainingEnrollmentService(db).EnrollDirectlyAsync(course.Id, employee, "سبب", Guid.NewGuid());

        Assert.Equal(enrolls, outcome.Enrolled);
        Assert.Equal(enrolls ? null : TrainingEnrollmentRules.OpenEnrollmentExists, outcome.Refusal);
        Assert.Equal(enrolls ? 2 : 1, await db.TrainingEnrollments.CountAsync(e => e.EmployeeId == employee));
    }

    /// <summary>PLAN-80 (P-10): an archived course takes no nomination and no enrollment; restored, it takes them again.</summary>
    [Fact]
    public async Task An_archived_course_is_refused_and_a_restored_one_enrolls()
    {
        await using var db = Db();
        var course = await CourseAsync(db);
        TrainingArchive.TryArchive(course, Guid.NewGuid(), DateTime.UtcNow);
        await db.SaveChangesAsync();
        var service = new TrainingEnrollmentService(db);
        var nomination = new TrainingNomination { EmployeeId = Guid.NewGuid(), CourseId = course.Id };

        Assert.Equal(TrainingArchive.CourseArchived, (await service.EnrollFromNominationAsync(nomination, Guid.NewGuid())).Refusal);
        Assert.Equal(TrainingArchive.CourseArchived, (await service.EnrollDirectlyAsync(course.Id, Guid.NewGuid(), "سبب", Guid.NewGuid())).Refusal);
        Assert.Equal(0, await db.TrainingEnrollments.CountAsync());

        TrainingArchive.TryRestore(course);
        await db.SaveChangesAsync();
        Assert.True((await service.EnrollFromNominationAsync(nomination, Guid.NewGuid())).Enrolled);
    }

    [Fact]
    public void The_open_statuses_are_read_from_the_enum()
    {
        var open = Enum.GetValues<EnrollmentStatus>().Where(TrainingEnrollmentRules.IsOpen).ToArray();
        Assert.Equal([EnrollmentStatus.Enrolled, EnrollmentStatus.Attended], open);
        // The partial index names the same stored numbers.
        Assert.Equal([0, 1], open.Select(s => (int)s));
    }
}
