using System.ComponentModel.DataAnnotations;

namespace Compliance.Web.Models;

/// <summary>
/// PLAN-75 (P-9, G-ER-08): what a complaint's form takes. The status, the investigator (<c>AssignedTo</c>, set by <c>Assign</c> with its
/// guard), the protected reporter's id, the resolution and the cancellation fields are the server's, and never read from a form.
/// </summary>
public sealed class ComplaintInput
{
    [Display(Name = "مقدم الشكوى")]
    [Required(ErrorMessage = "مقدم الشكوى مطلوب")]
    [StringLength(300, ErrorMessage = "مقدم الشكوى 300 حرف على الأكثر")]
    public string? FiledBy { get; set; }

    [Display(Name = "ضد")]
    [StringLength(300, ErrorMessage = "300 حرف على الأكثر")]
    public string? Against { get; set; }

    [Display(Name = "الموضوع")]
    [Required(ErrorMessage = "الموضوع مطلوب")]
    [StringLength(500, ErrorMessage = "الموضوع 500 حرف على الأكثر")]
    public string? Subject { get; set; }

    [Display(Name = "الوصف")]
    [StringLength(4000, ErrorMessage = "الوصف 4000 حرف على الأكثر")]
    public string? Description { get; set; }

    [Display(Name = "تاريخ التقديم")]
    public DateTime FiledAt { get; set; }

    /// <summary>FUN-004: a whistleblower's complaint; the reporter's protected id is the signed-in user's, set by the server.</summary>
    [Display(Name = "بلاغ سري")]
    public bool IsAnonymous { get; set; }
}
