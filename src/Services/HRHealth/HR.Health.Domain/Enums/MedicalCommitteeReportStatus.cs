using System.ComponentModel.DataAnnotations;

namespace HR.Health.Domain.Enums;

/// <summary>PLAN-78 (P-7): a committee report's status. Only an approved report is a decision.</summary>
public enum MedicalCommitteeReportStatus
{
    [Display(Name = "مسودة")]
    Draft = 0,

    [Display(Name = "اكتمل النصاب")]
    QuorumReached = 1,

    [Display(Name = "معتمد")]
    Approved = 2,

    [Display(Name = "مرفوض")]
    Rejected = 3
}
