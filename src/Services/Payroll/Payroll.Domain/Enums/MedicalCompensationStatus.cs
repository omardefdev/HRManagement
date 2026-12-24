using System.ComponentModel.DataAnnotations;

namespace Payroll.Domain.Enums;

/// <summary>PLAN-78 (P-9): Payroll's approver's decision on a medical compensation request.</summary>
public enum MedicalCompensationStatus
{
    [Display(Name = "بانتظار الاعتماد")]
    Pending = 0,

    [Display(Name = "معتمد")]
    Approved = 1,

    [Display(Name = "مرفوض")]
    Rejected = 2,

    [Display(Name = "ملغى")]
    Cancelled = 3
}
