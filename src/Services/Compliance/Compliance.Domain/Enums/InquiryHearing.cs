using System.ComponentModel.DataAnnotations;

namespace Compliance.Domain.Enums;

/// <summary>PLAN-75 (P-4): how the employee's side was taken at the inquiry's close.</summary>
public enum InquiryHearing
{
    [Display(Name = "سُمعت أقواله")]
    Heard,
    [Display(Name = "تنازل خطياً عن سماع أقواله")]
    WaivedInWriting
}
