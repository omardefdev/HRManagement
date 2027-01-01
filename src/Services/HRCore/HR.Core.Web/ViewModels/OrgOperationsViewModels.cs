using System.ComponentModel.DataAnnotations;
using HR.Core.Domain.Enums;
using HRManagement.SharedKernel.Input;

namespace HR.Core.Web.ViewModels;

public class WorkforcePlanCreateViewModel
{
    [Required]
    [Display(Name = "العنوان")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "السنة المالية")]
    [HrYear]
    public int FiscalYear { get; set; }

    [Display(Name = "الوحدة التنظيمية")]
    [HrLookup(HrLookupKind.OrgUnit)]
    public Guid? OrgUnitId { get; set; }

    [Display(Name = "ملخص")]
    public string? Summary { get; set; }
}

public class HrStatisticReportCreateViewModel
{
    [Required]
    [Display(Name = "العنوان")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "بداية الفترة")]
    public DateOnly PeriodStart { get; set; }

    [Display(Name = "نهاية الفترة")]
    [HrDateNotBefore(nameof(PeriodStart))]
    public DateOnly PeriodEnd { get; set; }

    [Display(Name = "الوحدة التنظيمية")]
    [HrLookup(HrLookupKind.OrgUnit)]
    public Guid? OrgUnitId { get; set; }

    [Display(Name = "ملخص المؤشرات")]
    public string? MetricsSummary { get; set; }
}

public class DailyAttendanceRecordCreateViewModel
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "اليوم")]
    public DateOnly AttendanceDate { get; set; }

    [Display(Name = "الحالة")]
    public DailyAttendanceStatus Status { get; set; }

    [Display(Name = "ملاحظات")]
    public string? Notes { get; set; }
}

/// <summary>
/// PLAN-57 (§2, rule 2): what an edit of an attendance record binds: the status and the note. It holds no employee and no date, so a
/// posted <c>EmployeeId</c> or <c>AttendanceDate</c> reaches nothing and an edit cannot move a record to another employee or day.
/// </summary>
public class DailyAttendanceRecordEditViewModel
{
    public Guid Id { get; set; }

    [Display(Name = "الحالة")]
    public DailyAttendanceStatus Status { get; set; }

    [Display(Name = "ملاحظات")]
    public string? Notes { get; set; }
}

public class FieldInspectionVisitCreateViewModel
{
    [Required]
    [Display(Name = "العنوان")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "الموقع")]
    public string? Location { get; set; }

    [Display(Name = "تاريخ الزيارة")]
    public DateOnly VisitDate { get; set; }

    // PLAN-85 (P-7, P-8): an employee in service, chosen from the list the caller's scope allows (the registry's leadInspectorId).
    [HrLookup(HrLookupKind.Employee, InService = true)]
    [Display(Name = "قائد التفتيش")]
    public Guid? LeadInspectorId { get; set; }

    [Display(Name = "الملخص")]
    public string? Summary { get; set; }

    /// <summary>PLAN-52 (D-52-2): a restricted creator's visit takes his scope root; a central user chooses (empty = central).</summary>
    [Display(Name = "الوحدة التنظيمية")]
    [HrLookup(HrLookupKind.OrgUnit)]
    public Guid? OrgUnitId { get; set; }
}

public class DiwanCorrespondenceCreateViewModel
{
    [Required]
    [Display(Name = "المرجع")]
    public string ReferenceNumber { get; set; } = string.Empty;

    [Required]
    [Display(Name = "الموضوع")]
    public string Subject { get; set; } = string.Empty;

    [Display(Name = "الاتجاه")]
    public CorrespondenceDirection Direction { get; set; }

    [Display(Name = "الجهة")]
    public string? ExternalParty { get; set; }

    [Display(Name = "نص / ملخص")]
    public string? Body { get; set; }

    [Display(Name = "موظف مرتبط")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid? RelatedEmployeeId { get; set; }

    /// <summary>PLAN-52 (D-52-2): the related employee's unit, else a restricted creator's scope root, else this choice (empty = central).</summary>
    [Display(Name = "الوحدة التنظيمية")]
    [HrLookup(HrLookupKind.OrgUnit)]
    public Guid? OrgUnitId { get; set; }
}
