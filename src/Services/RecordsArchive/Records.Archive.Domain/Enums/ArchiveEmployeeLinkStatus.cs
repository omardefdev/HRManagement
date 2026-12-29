using System.ComponentModel.DataAnnotations;

namespace Records.Archive.Domain.Enums;

/// <summary>PLAN-81 (P-13): a link request waits for another person, who approves or refuses it. Stored as a number; a new value is appended.</summary>
public enum ArchiveEmployeeLinkStatus
{
    [Display(Name = "بانتظار قرار شخص آخر")]
    Pending = 0,

    [Display(Name = "مقبول")]
    Approved = 1,

    [Display(Name = "مرفوض")]
    Rejected = 2
}
