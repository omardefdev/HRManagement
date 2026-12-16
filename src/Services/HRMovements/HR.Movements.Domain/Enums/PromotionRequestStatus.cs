using System.ComponentModel.DataAnnotations;

namespace HR.Movements.Domain.Enums;

public enum PromotionRequestStatus
{
    [Display(Name = "قيد الانتظار")]
    Pending,
    [Display(Name = "معتمد")]
    Approved,
    [Display(Name = "منفّذ")]
    Executed,
    [Display(Name = "ملغى")]
    Cancelled,

    /// <summary>PLAN-74 (P-10): added at the end, so no stored value moves; not an open state.</summary>
    [Display(Name = "مرفوض")]
    Rejected
}

/// <summary>PLAN-74 (P-6): the funded position held for an approved promotion in HR.Core.</summary>
public enum PromotionHoldState
{
    [Display(Name = "لا حجز")]
    None = 0,

    [Display(Name = "بانتظار تأكيد حجز المنصب")]
    Requested = 1,

    [Display(Name = "محجوز")]
    Held = 2,

    [Display(Name = "رُفض الحجز")]
    Refused = 3,

    [Display(Name = "أُفرج عن الحجز")]
    Released = 4,

    [Display(Name = "شُغل المنصب")]
    Occupied = 5,
}
