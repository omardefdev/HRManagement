using HR.Training.Domain.Entities;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-80 (P-10, G-TBH-07): nothing of training is erased. The context refuses the delete of every entity of its records — each kind of
/// the model — before anything is written; the unit snapshots and the bus's tables are outside the rule. The four catalogue kinds are
/// archived and restored instead; a free list's course ids are read for the archive's check.
/// </summary>
public class Tbh080RecordGuardTests
{
    private static TrainingDbContext Db() =>
        new(new DbContextOptionsBuilder<TrainingDbContext>().UseInMemoryDatabase($"tbh080-guard-{Guid.NewGuid():N}").Options);

    [Fact]
    public void Every_entity_of_the_services_records_is_a_record_the_guard_keeps()
    {
        using var db = Db();
        var types = db.Model.GetEntityTypes().Select(t => t.ClrType).ToList();
        var records = types.Where(TrainingRecordGuard.IsTrainingRecord).Select(t => t.Name).OrderBy(n => n).ToList();
        Assert.Equal(
            ["CourseModule", "ELearningCourse", "LearningCertificate", "LearningEnrollment", "Lesson", "MissionFile", "QualificationCode",
             "TrainingCertificate", "TrainingCertificateCode", "TrainingChecklist", "TrainingCourse", "TrainingEnrollment", "TrainingNomination",
             "TrainingPlan", "TrainingProvider", "TrainingResult"],
            records);
        Assert.DoesNotContain(types.Where(TrainingRecordGuard.IsTrainingRecord), t => t.Name.Contains("Snapshot", StringComparison.Ordinal));
    }

    public static TheoryData<string> Kinds() => new()
    {
        "course", "elearning", "qualification", "provider", "enrollment", "result", "nomination", "plan", "mission", "certificate", "code",
        "checklist"
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task The_context_refuses_the_delete_of_each_kind_of_record(string kind)
    {
        await using var db = Db();
        object record = kind switch
        {
            "course" => new TrainingCourse { Code = "C", TitleAr = "دورة" },
            "elearning" => new ELearningCourse { Code = "E", TitleAr = "دورة إلكترونية" },
            "qualification" => new QualificationCode { Code = "Q", TitleAr = "رمز" },
            "provider" => new TrainingProvider { Name = "مزوّد" },
            "enrollment" => new TrainingEnrollment { CourseId = Guid.NewGuid(), EmployeeId = Guid.NewGuid() },
            "result" => new TrainingResult { EnrollmentId = Guid.NewGuid(), Score = 70 },
            "nomination" => new TrainingNomination { EmployeeId = Guid.NewGuid(), CourseId = Guid.NewGuid() },
            "plan" => new TrainingPlan { Year = 2027 },
            "mission" => new MissionFile { EmployeeId = Guid.NewGuid(), Destination = "دمشق" },
            "certificate" => new TrainingCertificate { Code = CertificateCode.New(), CourseTitleAr = "دورة" },
            "code" => new TrainingCertificateCode { Code = CertificateCode.New(), AgencyId = Guid.NewGuid() },
            _ => new TrainingChecklist { EnrollmentId = Guid.NewGuid(), Step = TrainingChecklistStep.Enrolled },
        };
        db.Add(record);
        await db.SaveChangesAsync();

        db.Remove(record);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Contains("never deleted", refused.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());

        // Nothing was written: the record is still there.
        var key = db.Model.FindEntityType(record.GetType())!.FindPrimaryKey()!.Properties.Select(p => p.PropertyInfo!.GetValue(record)).ToArray();
        db.ChangeTracker.Clear();
        Assert.NotNull(await db.FindAsync(record.GetType(), key));
    }

    [Fact]
    public void An_item_is_archived_once_and_restored_once()
    {
        var course = new TrainingCourse { Code = "C", TitleAr = "دورة" };
        var actor = Guid.NewGuid();
        var now = new DateTime(2027, 1, 5, 8, 0, 0, DateTimeKind.Utc);

        Assert.Equal(TrainingArchive.NotArchived, TrainingArchive.TryRestore(course));
        Assert.Null(TrainingArchive.TryArchive(course, actor, now));
        Assert.Equal((now, actor), (course.ArchivedAt!.Value, course.ArchivedBy!.Value));
        Assert.Equal(TrainingArchive.AlreadyArchived, TrainingArchive.TryArchive(course, Guid.NewGuid(), now.AddDays(1)));
        Assert.Equal((now, actor), (course.ArchivedAt!.Value, course.ArchivedBy!.Value));
        Assert.Null(TrainingArchive.TryRestore(course));
        Assert.Equal(((DateTime?)null, (Guid?)null), (course.ArchivedAt, course.ArchivedBy));
    }

    [Fact]
    public void A_list_of_courses_is_read_in_both_its_shapes()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal([a, b], TrainingCourseList.Read($"[\"{a}\",\"{b:D}\",\"{a}\"]"));
        Assert.Equal([a], TrainingCourseList.Read($"[{{\"courseId\":\"{a}\",\"x\":1}}]"));
        Assert.Empty(TrainingCourseList.Read("not a list"));
        Assert.Empty(TrainingCourseList.Read(null));
    }
}
