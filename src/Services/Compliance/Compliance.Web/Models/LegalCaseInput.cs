using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Input;

namespace Compliance.Web.Models;

/// <summary>
/// PLAN-85 (P-7): what the edit of a legal case takes. Its number and its status are the server's: the status changes by its own action on
/// the details page, never by a form that does not carry it.
/// </summary>
public sealed class LegalCaseInput
{
    [Display(Name = "الموضوع")]
    [Required(ErrorMessage = "الموضوع مطلوب")]
    public string? Subject { get; set; }

    [Display(Name = "الأطراف")]
    public string? Parties { get; set; }

    [Display(Name = "تفاصيل المحكمة")]
    public string? CourtDetails { get; set; }

    [Display(Name = "مسند إلى")]
    [HrLookup(HrLookupKind.Employee, InService = true)]
    public Guid? AssignedTo { get; set; }
}
