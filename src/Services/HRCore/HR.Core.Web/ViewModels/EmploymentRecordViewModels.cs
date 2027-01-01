using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel.Enums;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HR.Core.Web.ViewModels;

public class EmploymentRecordCreateViewModel
{
    public Guid EmployeeId { get; set; }
    public string? EmployeeName { get; set; }

    [Display(Name = "المسمى الوظيفي")]
    [Required(ErrorMessage = "المسمى الوظيفي مطلوب")]
    [StringLength(200)]
    public string PositionTitle { get; set; } = string.Empty;

    [Display(Name = "كود الوظيفة")]
    [StringLength(50)]
    public string? PositionCode { get; set; }

    [Display(Name = "الوحدة التنظيمية")]
    public Guid? OrgUnitId { get; set; }

    [Display(Name = "تاريخ البداية")]
    [Required(ErrorMessage = "تاريخ البداية مطلوب")]
    [DataType(DataType.Date)]
    public DateTime StartDate { get; set; } = DateTime.UtcNow.Date;

    [Display(Name = "تاريخ النهاية")]
    [DataType(DataType.Date)]
    public DateTime? EndDate { get; set; }

    [Display(Name = "نوع التوظيف")]
    public EmploymentType EmploymentType { get; set; }

    /// <summary>PLAN-85 (P-9): one of <see cref="HR.Core.Domain.Services.EmploymentRecordStatuses"/>.</summary>
    [Display(Name = "الحالة")]
    [Required(ErrorMessage = HR.Core.Domain.Services.EmploymentRecordStatuses.NotInList)]
    [StringLength(20)]
    public string Status { get; set; } = "active";

    [Display(Name = "ملاحظات")]
    public string? Notes { get; set; }

    /// <summary>PLAN-82 (P-10): empty is «not classified yet». An open record takes the employee's present regime or none; another one is a request.</summary>
    [Display(Name = "نظام الخدمة")]
    public string? LegalRegimeId { get; set; }

    public SelectList? OrgUnits { get; set; }

    public IReadOnlyList<SelectListItem> LegalRegimes { get; set; } = [];
}

public class EmploymentRecordEditViewModel : EmploymentRecordCreateViewModel
{
    public Guid Id { get; set; }
}
