using System.ComponentModel.DataAnnotations;

namespace HR.Contracts.Domain.Enums;

/// <summary>PLAN-62 (§3): a separation record's clearance («براءة الذمة»), shown apart from the record's status (D-SEP-5).</summary>
public enum SeparationClearanceStatus
{
    /// <summary>No clearance service has reported yet.</summary>
    [Display(Name = "لم تبدأ")]
    NotStarted,

    [Display(Name = "مفتوحة")]
    Open,

    /// <summary>Both services reported, and every item is closed or withdrawn (no item at all included).</summary>
    [Display(Name = "مغلقة")]
    Closed
}

/// <summary>PLAN-62 (§3): one clearance item's state.</summary>
public enum SeparationClearanceItemStatus
{
    [Display(Name = "مفتوح")]
    Open,

    [Display(Name = "مغلق")]
    Closed,

    /// <summary>The separation's compensation gave the item back (the employee is not leaving).</summary>
    [Display(Name = "مسحوب")]
    Withdrawn
}
