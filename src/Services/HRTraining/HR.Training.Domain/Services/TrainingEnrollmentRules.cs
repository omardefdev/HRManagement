using HR.Training.Domain.Enums;

namespace HR.Training.Domain.Services;

/// <summary>PLAN-80 (P-5, G-TBH-04): one way into a course, and one open enrollment per employee and course.</summary>
public static class TrainingEnrollmentRules
{
    /// <summary>The partial unique index over the open statuses (Enrolled, Attended) per agency, course and employee.</summary>
    public const string OpenIndexName = "IX_TrainingEnrollments_OpenPerEmployeeCourse";

    public const string OpenEnrollmentExists = "للموظف تسجيل مفتوح في هذه الدورة";
    public const string DirectReasonRequired = "سبب التسجيل المباشر مطلوب";
    public const string CourseNotFound = "الدورة غير موجودة";
    public const int DirectReasonMaxLength = 1000;

    /// <summary>The fixed evidence of the first step of an open enrollment that PLAN-80's migration found without one and no nomination.</summary>
    public const string BeforePlan80Evidence = "before-plan-80";

    /// <summary>An open enrollment holds the employee's place in the course: Enrolled or Attended.</summary>
    public static bool IsOpen(EnrollmentStatus status) => status is EnrollmentStatus.Enrolled or EnrollmentStatus.Attended;

    /// <summary>The first step's evidence for an enrollment from an approved nomination.</summary>
    public static string NominationEvidence(Guid nominationId) => $"nomination:{nominationId:D}";

    /// <summary>The first step's evidence for a direct enrollment: the approver's act; its reason is kept on the enrollment.</summary>
    public static string DirectEvidence(Guid approverId) => $"direct:{approverId:D}";
}
