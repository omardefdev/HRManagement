using System.ComponentModel.DataAnnotations;

namespace HR.Movements.Domain.Enums;

public enum DelegationRequestStatus
{
    [Display(Name = "قيد الانتظار")]
    Pending,
    [Display(Name = "معتمد")]
    Approved,
    [Display(Name = "نشط")]
    Active,
    [Display(Name = "مغلق")]
    Closed,

    /// <summary>PLAN-74 (P-10): added at the end, so no stored value moves; neither is an open state.</summary>
    [Display(Name = "مرفوض")]
    Rejected,

    [Display(Name = "ملغى")]
    Cancelled
}
