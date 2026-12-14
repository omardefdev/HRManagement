using System.ComponentModel.DataAnnotations;
using HR.Contracts.Domain.Enums;
using HRManagement.SharedKernel.Entities;

namespace HR.Contracts.Domain.Entities;

/// <summary>
/// PLAN-71 (§3, P-7, D-71-4): a correction of a balance's entitlement by two people — recorded with a reason by one, approved (or rejected)
/// by another who is not its maker. Its approval writes one <c>Adjustment</c> line through the ledger in the same transaction; a decided
/// adjustment is never decided again.
/// </summary>
[Display(Name = "تعديل رصيد الإجازة")]
public class LeaveBalanceAdjustment : BaseEntity
{
    public const int ReasonMaxLength = 500;

    [Display(Name = "الرصيد")]
    public Guid LeaveBalanceId { get; set; }

    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "نوع الإجازة")]
    public LeaveType LeaveType { get; set; }

    [Display(Name = "السنة")]
    public int Year { get; set; }

    /// <summary>Days with their sign: added to the entitlement, or taken from it.</summary>
    [Display(Name = "الأيام")]
    public int Days { get; set; }

    [Display(Name = "السبب")]
    [MaxLength(ReasonMaxLength)]
    public string Reason { get; set; } = string.Empty;

    [Display(Name = "المسجِّل")]
    public Guid MakerId { get; set; }

    [Display(Name = "الحالة")]
    public LeaveAdjustmentState State { get; set; }

    [Display(Name = "صاحب القرار")]
    public Guid? DeciderId { get; set; }

    [Display(Name = "تاريخ القرار")]
    public DateTime? DecidedAt { get; set; }

    [Display(Name = "ملاحظة القرار")]
    [MaxLength(ReasonMaxLength)]
    public string? DecisionNote { get; set; }
}

/// <summary>
/// PLAN-71 (§4, P-7, D-LVA-6): an opening file — its SHA-256, its rows and year, the dry run's errors, the uploader, and the apply by a
/// second person. Applied once per agency and year (a unique index).
/// </summary>
[Display(Name = "ملف الأرصدة الافتتاحية")]
public class LeaveOpeningImport : BaseEntity
{
    public const int ErrorsMaxLength = 8000;

    [Display(Name = "اسم الملف")]
    [MaxLength(200)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>The SHA-256 of the file's bytes, lower-case hexadecimal: the apply takes only the same file.</summary>
    [Display(Name = "بصمة الملف")]
    [MaxLength(64)]
    public string FileSha256 { get; set; } = string.Empty;

    [Display(Name = "السنة")]
    public int Year { get; set; }

    [Display(Name = "عدد الأسطر")]
    public int RowCount { get; set; }

    [Display(Name = "عدد الأخطاء")]
    public int ErrorCount { get; set; }

    [Display(Name = "الأخطاء")]
    [MaxLength(ErrorsMaxLength)]
    public string? Errors { get; set; }

    [Display(Name = "الحالة")]
    public LeaveOpeningImportState State { get; set; }

    [Display(Name = "رافع الملف")]
    public Guid UploadedBy { get; set; }

    [Display(Name = "تاريخ الرفع")]
    public DateTime UploadedAt { get; set; }

    [Display(Name = "المطبِّق")]
    public Guid? AppliedBy { get; set; }

    [Display(Name = "تاريخ التطبيق")]
    public DateTime? AppliedAt { get; set; }

    [Display(Name = "أرصدة أُنشئت")]
    public int Made { get; set; }

    [Display(Name = "أرصدة عُدّلت")]
    public int Adjusted { get; set; }
}
