using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Entities;

namespace HR.Health.Web.Models;

/// <summary>
/// PLAN-78 (P-4): what the medical record's edit may change — the clinical fields, nothing else. It carries no consent field and no
/// employee: a record never moves to another employee, and a consent is written only by its own two actions.
/// </summary>
public class MedicalRecordInput
{
    [Display(Name = "التاريخ الطبي")]
    [MaxLength(4000)]
    public string? MedicalHistory { get; set; }

    [Display(Name = "الحالات الحالية")]
    [MaxLength(4000)]
    public string? CurrentConditions { get; set; }

    [Display(Name = "الحساسيات")]
    [MaxLength(2000)]
    public string? Allergies { get; set; }

    [Display(Name = "الإعاقات")]
    [MaxLength(2000)]
    public string? Disabilities { get; set; }

    [Display(Name = "تاريخ آخر فحص")]
    public DateOnly? LastExamDate { get; set; }

    public static MedicalRecordInput From(MedicalRecord record) => new()
    {
        MedicalHistory = record.MedicalHistory,
        CurrentConditions = record.CurrentConditions,
        Allergies = record.Allergies,
        Disabilities = record.Disabilities,
        LastExamDate = record.LastExamDate
    };

    public void ApplyTo(MedicalRecord record)
    {
        record.MedicalHistory = MedicalHistory;
        record.CurrentConditions = CurrentConditions;
        record.Allergies = Allergies;
        record.Disabilities = Disabilities;
        record.LastExamDate = LastExamDate;
    }
}

/// <summary>PLAN-78 (P-4): the record's creation — its employee, then the clinical fields.</summary>
public class MedicalRecordCreateInput : MedicalRecordInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }
}

/// <summary>PLAN-78 (P-4): the consent form on the record's page. Its start is the moment it is recorded, never a date from the form.</summary>
public class MedicalConsentInput
{
    [Display(Name = "غرض الموافقة")]
    [MaxLength(MedicalConsent.PurposeMaxLength)]
    public string? Purpose { get; set; }

    [Display(Name = "آخر يوم للموافقة")]
    public DateOnly? LastDay { get; set; }

    [Display(Name = "المستند الموقّع")]
    public Guid? DocumentFileId { get; set; }
}
