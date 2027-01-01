using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Input;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HR.Contracts.Web.ViewModels;

public class CommencementRecordViewModel
{
    public Guid? Id { get; set; }

    [Display(Name = "الموظف")]
    [Required(ErrorMessage = "الموظف مطلوب")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid? EmployeeId { get; set; }

    [Display(Name = "العقد")]
    [HrLookup(HrLookupKind.Contract, OfEmployee = nameof(EmployeeId))]
    public Guid? ContractId { get; set; }

    [Display(Name = "تاريخ البداية")]
    [Required]
    [DataType(DataType.Date)]
    public DateOnly StartDate { get; set; }

    [Display(Name = "المُبلغ")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid? NotifiedBy { get; set; }

    [Display(Name = "تاريخ الإبلاغ")]
    [DataType(DataType.Date)]
    public DateTime? NotificationDate { get; set; }

    /// <summary>How the contract the record holds reads; the picker lists the others by itself.</summary>
    [BindNever]
    public string? ContractText { get; set; }
}

public class ProbationRecordViewModel
{
    public Guid? Id { get; set; }

    [Display(Name = "الموظف")]
    [Required(ErrorMessage = "الموظف مطلوب")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid? EmployeeId { get; set; }

    [Display(Name = "العقد")]
    [Required(ErrorMessage = "العقد مطلوب")]
    [HrLookup(HrLookupKind.Contract, OfEmployee = nameof(EmployeeId))]
    public Guid? ContractId { get; set; }

    [Display(Name = "تاريخ البداية")]
    [Required]
    [DataType(DataType.Date)]
    public DateOnly StartDate { get; set; }

    [Display(Name = "تاريخ النهاية")]
    [Required]
    [DataType(DataType.Date)]
    [HrDateNotBefore(nameof(StartDate))]
    public DateOnly EndDate { get; set; }

    [Display(Name = "النتيجة")]
    public ProbationResult Result { get; set; }

    [Display(Name = "صاحب القرار")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid? DecisionBy { get; set; }

    [Display(Name = "تاريخ القرار")]
    [DataType(DataType.Date)]
    public DateOnly? DecisionDate { get; set; }

    [Display(Name = "ملاحظات")]
    public string? Notes { get; set; }

    /// <summary>How the contract the record holds reads; the picker lists the others by itself.</summary>
    [BindNever]
    public string? ContractText { get; set; }
}
