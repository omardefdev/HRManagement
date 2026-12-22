using System.ComponentModel.DataAnnotations;

namespace Compliance.Domain.Enums;

/// <summary>PLAN-75 (P-4): an inquiry is open until its investigator closes it with the record.</summary>
public enum DisciplinaryInquiryStatus
{
    [Display(Name = "مفتوح")]
    Open,
    [Display(Name = "مغلق")]
    Closed
}
