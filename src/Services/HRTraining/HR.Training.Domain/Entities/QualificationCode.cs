using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HRManagement.SharedKernel.Entities;

namespace HR.Training.Domain.Entities;

[Display(Name = "رمز التأهيل المهني")]
public class QualificationCode : AuditableEntity, IArchivable
{
    [Required(ErrorMessage = "الكود مطلوب")]
    [Display(Name = "الكود")]
    public string Code { get; set; } = default!;

    [Required]
    [Display(Name = "الاسم بالعربي")]
    public string TitleAr { get; set; } = default!;

    [Display(Name = "الاسم بالإنكليزي")]
    public string? TitleEn { get; set; }

    [Display(Name = "الدورات المطلوبة")]
    [Column(TypeName = "jsonb")]
    public string? RequiredCourses { get; set; }

    /// <summary>PLAN-80 (P-10): when it was archived (never deleted); null while it is in use.</summary>
    [Display(Name = "تاريخ الأرشفة")]
    public DateTime? ArchivedAt { get; set; }

    [Display(Name = "أرشفه")]
    public Guid? ArchivedBy { get; set; }
}
