using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HRManagement.SharedKernel.Entities;

namespace HR.Training.Domain.Entities;

[Display(Name = "مقدم التدريب")]
public class TrainingProvider : AuditableEntity, IArchivable
{
    [Required(ErrorMessage = "اسم المزود مطلوب")]
    [Display(Name = "الاسم")]
    public string Name { get; set; } = default!;

    [Display(Name = "معلومات الاتصال")]
    [Column(TypeName = "jsonb")]
    public string? ContactInfo { get; set; }

    [Display(Name = "الدولة")]
    public string? Country { get; set; }

    /// <summary>PLAN-80 (P-10): when it was archived (never deleted); null while it is in use.</summary>
    [Display(Name = "تاريخ الأرشفة")]
    public DateTime? ArchivedAt { get; set; }

    [Display(Name = "أرشفه")]
    public Guid? ArchivedBy { get; set; }
}
