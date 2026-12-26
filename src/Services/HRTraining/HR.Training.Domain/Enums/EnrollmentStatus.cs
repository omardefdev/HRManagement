using System.ComponentModel.DataAnnotations;

namespace HR.Training.Domain.Enums;

/// <summary>
/// A classroom enrollment's status, stored as a number: the four of before PLAN-80 keep theirs, and PLAN-80 (P-8) appends <see cref="Failed"/>
/// — a score below the course's pass mark. Enrolled and Attended are the open statuses (one per employee and course).
/// </summary>
public enum EnrollmentStatus
{
    [Display(Name = "مسجّل")]
    Enrolled = 0,
    [Display(Name = "حاضر")]
    Attended = 1,
    [Display(Name = "مكتمل")]
    Completed = 2,
    [Display(Name = "ملغى")]
    Cancelled = 3,
    [Display(Name = "راسب")]
    Failed = 4,
}
