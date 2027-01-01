using System.ComponentModel.DataAnnotations;
using HR.Movements.Domain.Entities;
using HRManagement.SharedKernel.Input;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HR.Movements.Web.Models;

// PLAN-51 (P-8): the create and edit forms of HR.Movements bind these view models, never an entity. Each carries only the fields its form
// posts and its action uses, with the entity's validation; what the server owns (Id, TenantId, the audit stamps, Status, RequestedBy,
// IssuedBy, the approver, the cancellation, the source legal regime) cannot be set by a client. The views keep rendering the entity:
// ToEntity() rebuilds it for a form that fails validation. A transfer and a loan are rendered from their forms (PLAN-85): their pickers read
// the fields' declarations.

public sealed class MovementNoticeForm
{
    public Guid Id { get; set; }

    [Required(ErrorMessage = "العنوان مطلوب")]
    [Display(Name = "العنوان")]
    public string Title { get; set; } = string.Empty;

    [Required]
    [Display(Name = "تاريخ الإصدار")]
    public DateOnly IssueDate { get; set; }

    [Display(Name = "الفترة")]
    public string? Period { get; set; }

    [Display(Name = "البنود")]
    public string? Items { get; set; }

    public MovementNotice ToEntity() => new() { Title = Title, IssueDate = IssueDate, Period = Period, Items = Items };

    public MovementNotice ToEntity(Guid id)
    {
        var entity = ToEntity();
        entity.Id = id;
        return entity;
    }
}

public sealed class DistributionPlanForm
{
    public Guid Id { get; set; }

    [Required]
    [Display(Name = "الوحدة التنظيمية")]
    public Guid OrgUnitId { get; set; }

    [Required]
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly EffectiveDate { get; set; }

    [Display(Name = "الأماكن المخطط لها")]
    public string? PlannedPositions { get; set; }

    [Display(Name = "طلب النقل المرتبط")]
    public Guid? TransferRequestId { get; set; }

    public DistributionPlan ToEntity() => new()
    {
        OrgUnitId = OrgUnitId,
        EffectiveDate = EffectiveDate,
        PlannedPositions = PlannedPositions,
        TransferRequestId = TransferRequestId
    };

    public DistributionPlan ToEntity(Guid id)
    {
        var entity = ToEntity();
        entity.Id = id;
        return entity;
    }
}

public sealed class SecondmentRequestForm
{
    public Guid Id { get; set; }

    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required(ErrorMessage = "الجهة المستضيفة مطلوبة")]
    [Display(Name = "الجهة المستضيفة")]
    public string HostOrg { get; set; } = string.Empty;

    [Required]
    [Display(Name = "تاريخ البداية")]
    public DateOnly StartDate { get; set; }

    [Required]
    [Display(Name = "تاريخ النهاية")]
    [HrDateNotBefore(nameof(StartDate))]
    public DateOnly EndDate { get; set; }

    [Display(Name = "الشروط")]
    public string? Terms { get; set; }

    public SecondmentRequest ToEntity() => new()
    {
        EmployeeId = EmployeeId,
        HostOrg = HostOrg,
        StartDate = StartDate,
        EndDate = EndDate,
        Terms = Terms
    };

    public SecondmentRequest ToEntity(Guid id)
    {
        var entity = ToEntity();
        entity.Id = id;
        return entity;
    }
}

public sealed class LoanAssignmentRequestForm
{
    [Required]
    [Display(Name = "الموظف")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "الوحدة المُعيرة")]
    [HrLookup(HrLookupKind.OrgUnit, OfEmployee = nameof(EmployeeId))]
    public Guid LendingOrgUnitId { get; set; }

    [Required]
    [Display(Name = "الوحدة المستفيدة")]
    [HrLookup(HrLookupKind.OrgUnit, NotSameAs = nameof(LendingOrgUnitId))]
    public Guid BorrowingOrgUnitId { get; set; }

    [Required]
    [Display(Name = "تاريخ البداية")]
    public DateOnly StartDate { get; set; }

    [Required]
    [Display(Name = "تاريخ النهاية")]
    [HrDateNotBefore(nameof(StartDate))]
    public DateOnly EndDate { get; set; }

    [Display(Name = "الشروط")]
    public string? Terms { get; set; }

    public LoanAssignmentRequest ToEntity() => new()
    {
        EmployeeId = EmployeeId,
        LendingOrgUnitId = LendingOrgUnitId,
        BorrowingOrgUnitId = BorrowingOrgUnitId,
        StartDate = StartDate,
        EndDate = EndDate,
        Terms = Terms
    };
}

/// <summary>
/// PLAN-74 (P-4): what the promotion's form posts. Nothing about the current grade is posted (the server reads it from Payroll); the
/// target is a grade code Payroll lists as higher; the step is an optional number HR.Core records, with no pay meaning.
/// </summary>
public sealed class PromotionRequestForm
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Display(Name = "الدرجة المستهدفة")]
    [MaxLength(PromotionRequest.GradeCodeMaxLength)]
    public string? ToGradeCode { get; set; }

    [Display(Name = "المرتبة (اختياري)")]
    [Range(0, 99, ErrorMessage = "المرتبة رقم من 0 إلى 99")]
    public int? ToStep { get; set; }

    [Required(ErrorMessage = "مرجع القرار مطلوب")]
    [Display(Name = "مرجع القرار")]
    [MaxLength(200)]
    public string TransitionDecisionRef { get; set; } = string.Empty;

    [Required]
    [Display(Name = "تاريخ النفاذ")]
    public DateOnly EffectiveDate { get; set; }

    public PromotionRequest ToEntity() => new()
    {
        EmployeeId = EmployeeId,
        ToGradeCode = string.IsNullOrWhiteSpace(ToGradeCode) ? null : ToGradeCode.Trim(),
        ToStep = ToStep ?? 0,
        TransitionDecisionRef = TransitionDecisionRef,
        EffectiveDate = EffectiveDate
    };
}

public sealed class DelegationRequestForm
{
    [Required]
    [Display(Name = "الموظف")]
    public Guid EmployeeId { get; set; }

    [Required(ErrorMessage = "الجهة المستضيفة مطلوبة")]
    [Display(Name = "الجهة المستضيفة")]
    [MaxLength(256)]
    public string HostOrg { get; set; } = string.Empty;

    [Required]
    [Display(Name = "تاريخ البداية")]
    public DateOnly StartDate { get; set; }

    [Required]
    [Display(Name = "تاريخ النهاية")]
    [HrDateNotBefore(nameof(StartDate))]
    public DateOnly EndDate { get; set; }

    [Display(Name = "الشروط")]
    public string? Terms { get; set; }

    public DelegationRequest ToEntity() => new()
    {
        EmployeeId = EmployeeId,
        HostOrg = HostOrg,
        StartDate = StartDate,
        EndDate = EndDate,
        Terms = Terms
    };
}

/// <summary>
/// What the transfer's form posts. PLAN-85 (P-10): the source is the unit of the employee's own record and the target another one; the target
/// regime is a change his present regime allows, and the condition that change carries is the server's to write.
/// </summary>
public sealed class TransferRequestForm
{
    public Guid Id { get; set; }

    [Required]
    [Display(Name = "الموظف")]
    [HrLookup(HrLookupKind.Employee)]
    public Guid EmployeeId { get; set; }

    [Required]
    [Display(Name = "الوحدة المصدر")]
    [HrLookup(HrLookupKind.OrgUnit, OfEmployee = nameof(EmployeeId))]
    public Guid FromOrgUnitId { get; set; }

    [Required]
    [Display(Name = "الوحدة المقصد")]
    [HrLookup(HrLookupKind.OrgUnit, NotSameAs = nameof(FromOrgUnitId))]
    public Guid ToOrgUnitId { get; set; }

    [Required]
    [Display(Name = "تاريخ الطلب")]
    public DateOnly RequestDate { get; set; }

    [Display(Name = "السبب")]
    public string? Reason { get; set; }

    [Display(Name = "تاريخ النفاذ")]
    public DateOnly EffectiveDate { get; set; }

    [MaxLength(50)]
    [Display(Name = "نظام الخدمة الهدف")]
    [HrLookup(HrLookupKind.RegimeTransition, OfEmployee = nameof(EmployeeId))]
    public string? TargetLegalRegimeId { get; set; }

    [MaxLength(200)]
    [Display(Name = "مرجع القرار/المرسوم")]
    public string? TransitionDecisionRef { get; set; }

    [MaxLength(1000)]
    [Display(Name = "ملاحظات المادة 159")]
    public string? ConflictNotes { get; set; }

    /// <summary>PLAN-73 (P-8): the pay grade the transfer moves the employee to; empty means «the same grade».</summary>
    [MaxLength(TransferRequest.PayEstimateCodeMaxLength)]
    [Display(Name = "الدرجة المطلوبة")]
    public string? TargetPayGradeCode { get; set; }

    /// <summary>Who asked for it: shown on the edit page, never posted.</summary>
    [BindNever]
    public Guid? RequestedBy { get; set; }

    public static string? NormalizeGrade(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim();

    public static TransferRequestForm From(TransferRequest request) => new()
    {
        Id = request.Id,
        EmployeeId = request.EmployeeId,
        FromOrgUnitId = request.FromOrgUnitId,
        ToOrgUnitId = request.ToOrgUnitId,
        RequestDate = request.RequestDate,
        Reason = request.Reason,
        EffectiveDate = request.EffectiveDate,
        TargetLegalRegimeId = request.TargetLegalRegimeId,
        TransitionDecisionRef = request.TransitionDecisionRef,
        ConflictNotes = request.ConflictNotes,
        TargetPayGradeCode = request.TargetPayGradeCode,
        RequestedBy = request.RequestedBy
    };

    public TransferRequest ToEntity() => new()
    {
        EmployeeId = EmployeeId,
        FromOrgUnitId = FromOrgUnitId,
        ToOrgUnitId = ToOrgUnitId,
        RequestDate = RequestDate,
        Reason = Reason,
        EffectiveDate = EffectiveDate,
        TargetLegalRegimeId = TargetLegalRegimeId,
        TransitionDecisionRef = TransitionDecisionRef,
        ConflictNotes = ConflictNotes,
        TargetPayGradeCode = NormalizeGrade(TargetPayGradeCode)
    };
}
