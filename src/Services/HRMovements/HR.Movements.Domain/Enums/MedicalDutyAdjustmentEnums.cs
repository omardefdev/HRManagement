using System.ComponentModel.DataAnnotations;

namespace HR.Movements.Domain.Enums;

/// <summary>PLAN-78 (P-8): the assignment a medical committee's approved decision asks for.</summary>
public enum MedicalDutyKind
{
    [Display(Name = "مهام محدودة")]
    LimitedDuties = 0,

    [Display(Name = "عمل مكتبي")]
    DeskWork = 1
}

/// <summary>PLAN-78 (P-8): the movements office's decision on a medical assignment request.</summary>
public enum MedicalDutyAdjustmentStatus
{
    [Display(Name = "بانتظار القرار")]
    Pending = 0,

    [Display(Name = "مقبول")]
    Approved = 1,

    [Display(Name = "مرفوض")]
    Rejected = 2,

    [Display(Name = "ملغى")]
    Cancelled = 3
}
