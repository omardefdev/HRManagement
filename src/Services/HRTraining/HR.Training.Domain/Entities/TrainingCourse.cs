using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HRManagement.SharedKernel.Entities;

namespace HR.Training.Domain.Entities;

[Display(Name = "الدورة التدريبية")]
public class TrainingCourse : AuditableEntity, IArchivable
{
    [Required(ErrorMessage = "كود الدورة مطلوب")]
    [Display(Name = "كود الدورة")]
    public string Code { get; set; } = default!;

    [Required(ErrorMessage = "اسم الدورة بالعربي مطلوب")]
    [Display(Name = "الاسم بالعربي")]
    public string TitleAr { get; set; } = default!;

    [Display(Name = "الاسم بالإنكليزي")]
    public string? TitleEn { get; set; }

    [Display(Name = "الوصف")]
    public string? Description { get; set; }

    [Display(Name = "المدة بالأيام")]
    public int DurationDays { get; set; }

    [Display(Name = "مقدم التدريب")]
    public Guid? ProviderId { get; set; }

    /// <summary>PLAN-80 (P-8, D-TBH-10): the course's pass mark out of 100; <c>TrainingPassMark.Default</c> (60) where it sets none.</summary>
    [Display(Name = "درجة النجاح")]
    [Range(0, 100)]
    public int? PassMark { get; set; }

    [ForeignKey(nameof(ProviderId))]
    public virtual TrainingProvider? Provider { get; set; }

    public virtual ICollection<TrainingEnrollment> Enrollments { get; set; } = new List<TrainingEnrollment>();
    public virtual ICollection<TrainingNomination> Nominations { get; set; } = new List<TrainingNomination>();

    /// <summary>PLAN-80 (P-10): when it was archived (never deleted); null while it is in use.</summary>
    [Display(Name = "تاريخ الأرشفة")]
    public DateTime? ArchivedAt { get; set; }

    [Display(Name = "أرشفه")]
    public Guid? ArchivedBy { get; set; }
}
