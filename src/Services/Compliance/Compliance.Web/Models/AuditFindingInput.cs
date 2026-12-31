using System.ComponentModel.DataAnnotations;
using Compliance.Domain.Enums;

namespace Compliance.Web.Models;

/// <summary>
/// PLAN-85 (P-7): what a finding's form takes. The audit it once asked for by an id has no record to choose from: the column keeps what is
/// there, and no form writes it. The day of the resolution is the server's.
/// </summary>
public sealed class AuditFindingInput
{
    [Display(Name = "الوصف")]
    [Required(ErrorMessage = "الوصف مطلوب")]
    public string? Description { get; set; }

    [Display(Name = "الخطورة")]
    public FindingSeverity Severity { get; set; } = FindingSeverity.Medium;

    [Display(Name = "التوصية")]
    public string? Recommendation { get; set; }

    [Display(Name = "الحالة")]
    public FindingStatus Status { get; set; }
}
