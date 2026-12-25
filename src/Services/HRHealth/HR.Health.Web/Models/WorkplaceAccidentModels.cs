using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;

namespace HR.Health.Web.Models;

/// <summary>
/// PLAN-79 (P-4, D-79-1): what the administrative pages of an accident read — its day, its place, its kind, what was done. It carries no
/// clinical field: the medical description is read by its own clinical page only, and the query never selects it.
/// </summary>
public sealed class WorkplaceAccidentView
{
    public Guid Id { get; init; }

    public Guid EmployeeId { get; init; }

    [Display(Name = "اسم الموظف")]
    public string? EmployeeName { get; init; }

    [Display(Name = "تاريخ الحادث")]
    public DateOnly AccidentDate { get; init; }

    [Display(Name = "موقع الحادث")]
    public string Location { get; init; } = string.Empty;

    /// <summary>Empty only for an accident whose old description moved whole into the clinical field (TBH079_AccidentMedicalDescription).</summary>
    [Display(Name = "وصف الحادث")]
    public string Description { get; init; } = string.Empty;

    [Display(Name = "درجة الخطورة")]
    public AccidentSeverity Severity { get; init; }

    [Display(Name = "أيام الإجازة المرضية الناتجة")]
    public int RelatedSickLeaveDays { get; init; }

    [Display(Name = "إجراءات التحقيق والوقاية")]
    public string? InvestigationNotes { get; init; }

    public bool IsCancelled { get; init; }

    [Display(Name = "سبب الإلغاء")]
    public string? CancellationReason { get; init; }

    /// <summary>The page's line where the description moved to the clinical section.</summary>
    public const string MovedDescriptionNote = "نُقل الوصف إلى القسم السريري";

    /// <summary>The projection the administrative queries use: SQL never reads the clinical column.</summary>
    public static readonly Expression<Func<WorkplaceAccident, WorkplaceAccidentView>> Projection = a => new WorkplaceAccidentView
    {
        Id = a.Id,
        EmployeeId = a.EmployeeId,
        EmployeeName = a.EmployeeName,
        AccidentDate = a.AccidentDate,
        Location = a.Location,
        Description = a.Description,
        Severity = a.Severity,
        RelatedSickLeaveDays = a.RelatedSickLeaveDays,
        InvestigationNotes = a.InvestigationNotes,
        IsCancelled = a.IsCancelled,
        CancellationReason = a.CancellationReason,
    };
}

/// <summary>
/// PLAN-79 (P-4, P-6): what the administrative form of an accident may change. No employee (an accident never moves to another
/// employee), no medical description (its own clinical page), no linked medical record.
/// </summary>
public class WorkplaceAccidentInput
{
    [Display(Name = "اسم الموظف")]
    [StringLength(300)]
    public string? EmployeeName { get; set; }

    [Required(ErrorMessage = "تاريخ الحادث مطلوب")]
    [Display(Name = "تاريخ الحادث")]
    public DateOnly? AccidentDate { get; set; }

    [Required(ErrorMessage = "الموقع مطلوب")]
    [Display(Name = "موقع الحادث")]
    [StringLength(200)]
    public string? Location { get; set; }

    [Required(ErrorMessage = "وصف الحادث مطلوب")]
    [Display(Name = "وصف الحادث")]
    [StringLength(4000)]
    public string? Description { get; set; }

    [Display(Name = "درجة الخطورة")]
    public AccidentSeverity Severity { get; set; } = AccidentSeverity.Minor;

    [Display(Name = "أيام الإجازة المرضية الناتجة")]
    [Range(0, 365)]
    public int RelatedSickLeaveDays { get; set; }

    [Display(Name = "إجراءات التحقيق والوقاية")]
    [StringLength(4000)]
    public string? InvestigationNotes { get; set; }

    public static WorkplaceAccidentInput From(WorkplaceAccidentView accident) => new()
    {
        EmployeeName = accident.EmployeeName,
        AccidentDate = accident.AccidentDate,
        Location = accident.Location,
        Description = accident.Description,
        Severity = accident.Severity,
        RelatedSickLeaveDays = accident.RelatedSickLeaveDays,
        InvestigationNotes = accident.InvestigationNotes,
    };

    public void ApplyTo(WorkplaceAccident accident)
    {
        accident.EmployeeName = string.IsNullOrWhiteSpace(EmployeeName) ? null : EmployeeName.Trim();
        accident.AccidentDate = AccidentDate!.Value;
        accident.Location = Location!.Trim();
        accident.Description = Description!.Trim();
        accident.Severity = Severity;
        accident.RelatedSickLeaveDays = RelatedSickLeaveDays;
        accident.InvestigationNotes = string.IsNullOrWhiteSpace(InvestigationNotes) ? null : InvestigationNotes.Trim();
    }
}

/// <summary>PLAN-79 (P-6): an accident's creation — its employee, then the administrative fields.</summary>
public class WorkplaceAccidentCreateInput : WorkplaceAccidentInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }
}

/// <summary>PLAN-79 (P-4, D-79-1): the accident's medical description, on its clinical page only.</summary>
public class WorkplaceAccidentMedicalInput
{
    /// <summary>Wide enough for an old description moved whole into this field (it had no limit), so its page saves it again.</summary>
    public const int MaxLength = 20000;

    [Display(Name = "الوصف الطبي")]
    [StringLength(MaxLength)]
    public string? MedicalDescription { get; set; }
}
