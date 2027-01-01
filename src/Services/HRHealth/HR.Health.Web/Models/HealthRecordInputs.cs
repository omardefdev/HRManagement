using HRManagement.SharedKernel.Input;
using System.ComponentModel.DataAnnotations;
using HR.Health.Domain.Entities;

namespace HR.Health.Web.Models;

// PLAN-79 (P-6, G-TBH-10): what each form may change. No model carries the record's id, its status, its cancellation, its committee
// report or — on an edit — its employee: a record never moves to another employee. The create models add the employee.

/// <summary>A periodic check's clinical fields.</summary>
public class PeriodicMedicalCheckInput
{
    [Required(ErrorMessage = "تاريخ الفحص مطلوب")]
    [Display(Name = "تاريخ الفحص")]
    public DateOnly? CheckDate { get; set; }

    [Display(Name = "الملخص")]
    [StringLength(4000)]
    public string? Summary { get; set; }

    [Display(Name = "القياسات")]
    [StringLength(4000)]
    public string? Vitals { get; set; }

    [Display(Name = "الفحص التالي")]
    [HrDateNotBefore(nameof(CheckDate))]
    public DateOnly? NextDue { get; set; }

    public static PeriodicMedicalCheckInput From(PeriodicMedicalCheck check) => new()
    {
        CheckDate = check.CheckDate,
        Summary = check.Summary,
        Vitals = check.Vitals,
        NextDue = check.NextDue,
    };

    public void ApplyTo(PeriodicMedicalCheck check)
    {
        check.CheckDate = CheckDate!.Value;
        check.Summary = Summary;
        check.Vitals = Vitals;
        check.NextDue = NextDue;
    }
}

public class PeriodicMedicalCheckCreateInput : PeriodicMedicalCheckInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }
}

/// <summary>A health status entry's day, code and notes.</summary>
public class HealthStatusEntryInput
{
    [Required(ErrorMessage = "تاريخ التسجيل مطلوب")]
    [Display(Name = "تاريخ التسجيل")]
    [DataType(DataType.Date)]
    public DateTime? EntryDate { get; set; }

    [Display(Name = "كود الحالة")]
    [StringLength(100)]
    public string? StatusCode { get; set; }

    [Display(Name = "ملاحظات")]
    [StringLength(4000)]
    public string? Notes { get; set; }

    public static HealthStatusEntryInput From(HealthStatusEntry entry) => new()
    {
        EntryDate = entry.EntryDate,
        StatusCode = entry.StatusCode,
        Notes = entry.Notes,
    };

    public void ApplyTo(HealthStatusEntry entry)
    {
        entry.EntryDate = EntryDate!.Value;
        entry.StatusCode = string.IsNullOrWhiteSpace(StatusCode) ? null : StatusCode.Trim();
        entry.Notes = Notes;
    }
}

public class HealthStatusEntryCreateInput : HealthStatusEntryInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }
}

/// <summary>A health retirement file's day, reason and documents; never its committee report or its withdrawal.</summary>
public class HealthRetirementRecordInput
{
    [Required(ErrorMessage = "تاريخ النفاذ مطلوب")]
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly? EffectiveDate { get; set; }

    [Display(Name = "السبب")]
    [StringLength(4000)]
    public string? Reason { get; set; }

    [Display(Name = "المستندات")]
    [StringLength(2000)]
    public string? Documents { get; set; }

    public static HealthRetirementRecordInput From(HealthRetirementRecord record) => new()
    {
        EffectiveDate = record.EffectiveDate,
        Reason = record.Reason,
        Documents = record.Documents,
    };

    public void ApplyTo(HealthRetirementRecord record)
    {
        record.EffectiveDate = EffectiveDate!.Value;
        record.Reason = Reason;
        record.Documents = Documents;
    }
}

public class HealthRetirementRecordCreateInput : HealthRetirementRecordInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }
}

/// <summary>
/// An insurance card's draft. Its field names are the entity's (AcceptanceLeaverFixture posts them); its status changes only by its
/// lifecycle's actions, and only a draft is edited.
/// </summary>
public class InsuranceCardInput
{
    [Required(ErrorMessage = "رقم العضوية مطلوب")]
    [Display(Name = "رقم العضوية")]
    [StringLength(100)]
    public string? MemberNumber { get; set; }

    [Display(Name = "شركة التأمين")]
    [StringLength(200)]
    public string? Provider { get; set; }

    [Required(ErrorMessage = "تاريخ الإصدار مطلوب")]
    [Display(Name = "تاريخ الإصدار")]
    public DateOnly? IssueDate { get; set; }

    [Required(ErrorMessage = "تاريخ الانتهاء مطلوب")]
    [Display(Name = "تاريخ الانتهاء")]
    [HrDateNotBefore(nameof(IssueDate))]
    public DateOnly? ExpiryDate { get; set; }

    [Display(Name = "أفراد الأسرة")]
    [StringLength(2000)]
    public string? FamilyMembers { get; set; }

    [Display(Name = "عقد التأمين")]
    public Guid? InsuranceContractId { get; set; }

    public static InsuranceCardInput From(InsuranceCard card) => new()
    {
        MemberNumber = card.MemberNumber,
        Provider = card.Provider,
        IssueDate = card.IssueDate,
        ExpiryDate = card.ExpiryDate,
        FamilyMembers = card.FamilyMembers,
        InsuranceContractId = card.InsuranceContractId,
    };

    public void ApplyTo(InsuranceCard card)
    {
        card.MemberNumber = MemberNumber!.Trim();
        card.Provider = string.IsNullOrWhiteSpace(Provider) ? null : Provider.Trim();
        card.IssueDate = IssueDate!.Value;
        card.ExpiryDate = ExpiryDate!.Value;
        card.FamilyMembers = FamilyMembers;
        card.InsuranceContractId = InsuranceContractId;
    }
}

public class InsuranceCardCreateInput : InsuranceCardInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }
}

/// <summary>An insurance contract's provider, coverage and days.</summary>
public class InsuranceContractInput
{
    [Required(ErrorMessage = "اسم المزود مطلوب")]
    [Display(Name = "المزود")]
    [StringLength(200)]
    public string? Provider { get; set; }

    [Display(Name = "تفاصيل التغطية")]
    [StringLength(4000)]
    public string? CoverageDetails { get; set; }

    [Required(ErrorMessage = "تاريخ البداية مطلوب")]
    [Display(Name = "تاريخ البداية")]
    public DateOnly? StartDate { get; set; }

    [Display(Name = "تاريخ النهاية")]
    [HrDateNotBefore(nameof(StartDate))]
    public DateOnly? EndDate { get; set; }

    public static InsuranceContractInput From(InsuranceContract contract) => new()
    {
        Provider = contract.Provider,
        CoverageDetails = contract.CoverageDetails,
        StartDate = contract.StartDate,
        EndDate = contract.EndDate,
    };

    public void ApplyTo(InsuranceContract contract)
    {
        contract.Provider = Provider!.Trim();
        contract.CoverageDetails = CoverageDetails;
        contract.StartDate = StartDate!.Value;
        contract.EndDate = EndDate;
    }
}

/// <summary>A safety inspection: a place, not a person (administrative).</summary>
public class SafetyInspectionInput
{
    [Required(ErrorMessage = "الموقع مطلوب")]
    [Display(Name = "الموقع المُفتَّش")]
    [StringLength(200)]
    public string? Location { get; set; }

    [Required(ErrorMessage = "تاريخ التفتيش مطلوب")]
    [Display(Name = "تاريخ التفتيش")]
    public DateOnly? InspectionDate { get; set; }

    [Display(Name = "المُفتِّش")]
    [StringLength(200)]
    public string? Inspector { get; set; }

    [Display(Name = "مطابِق للمعايير")]
    public bool Passed { get; set; } = true;

    [Display(Name = "الملاحظات والمخالفات")]
    [StringLength(4000)]
    public string? Findings { get; set; }

    [Display(Name = "موعد التفتيش التالي")]
    public DateOnly? NextDue { get; set; }

    public SafetyInspection ToEntity() => new()
    {
        Location = Location!.Trim(),
        InspectionDate = InspectionDate!.Value,
        Inspector = Inspector,
        Passed = Passed,
        Findings = Findings,
        NextDue = NextDue,
    };
}

/// <summary>A first-aid training of an employee.</summary>
public class FirstAidTrainingInput
{
    [Required(ErrorMessage = "الموظف مطلوب")]
    [Display(Name = "الموظف")]
    public Guid? EmployeeId { get; set; }

    [Display(Name = "اسم الموظف")]
    [StringLength(300)]
    public string? EmployeeName { get; set; }

    [Required(ErrorMessage = "تاريخ التدريب مطلوب")]
    [Display(Name = "تاريخ التدريب")]
    public DateOnly? TrainingDate { get; set; }

    [Display(Name = "الجهة المدرِّبة")]
    [StringLength(200)]
    public string? Provider { get; set; }

    [Display(Name = "رقم الشهادة")]
    [StringLength(100)]
    public string? CertificateNo { get; set; }

    [Display(Name = "تاريخ انتهاء الصلاحية")]
    public DateOnly? ExpiryDate { get; set; }

    public FirstAidTrainingRecord ToEntity() => new()
    {
        EmployeeId = EmployeeId!.Value,
        EmployeeName = EmployeeName,
        TrainingDate = TrainingDate!.Value,
        Provider = Provider,
        CertificateNo = CertificateNo,
        ExpiryDate = ExpiryDate,
    };
}
