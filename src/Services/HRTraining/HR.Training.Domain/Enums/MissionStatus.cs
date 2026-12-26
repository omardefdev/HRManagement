using System.ComponentModel.DataAnnotations;

namespace HR.Training.Domain.Enums;

/// <summary>
/// A mission's status, stored as a number: the four of before PLAN-80 keep theirs, and PLAN-80 (P-6) appends <see cref="Reviewed"/> and
/// <see cref="Rejected"/>. The path: Proposed → Reviewed → Approved → Ongoing → Completed; a reviewed mission may be Rejected (final).
/// </summary>
public enum MissionStatus
{
    [Display(Name = "مقترح")]
    Proposed = 0,
    [Display(Name = "معتمد")]
    Approved = 1,
    [Display(Name = "جاري")]
    Ongoing = 2,
    [Display(Name = "مكتمل")]
    Completed = 3,
    [Display(Name = "تمت المراجعة")]
    Reviewed = 4,
    [Display(Name = "مرفوض")]
    Rejected = 5,
}
