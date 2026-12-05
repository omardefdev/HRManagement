using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HRManagement.SharedKernel.Enums;

namespace HR.Core.Domain.Services;

/// <summary>
/// PLAN-63 (§4, D-SEP-7, G-SEP-14): who may be hired again through the hire's link of an existing employee in a terminal status.
/// <list type="bullet">
/// <item><see cref="RehireEligibility.Eligible"/>: rehired.</item>
/// <item><see cref="RehireEligibility.RequiresReview"/>, or no eligibility recorded (a separation before this release): only with a
/// review recorded for the last separation — a reason of 20 characters or more, by an <c>hr-management-approver</c> in his own session —
/// whose approver is not the hirer.</item>
/// <item><see cref="RehireEligibility.Ineligible"/>, Deceased (and Merged, Anonymized): refused, always.</item>
/// </list>
/// </summary>
public static class RehireRules
{
    public const int ReviewReasonMinLength = 20;

    public const string DeceasedMessage = "لا إعادة تعيين لموظف متوفى.";
    public const string NotRehireableMessage = "سجل هذا الموظف مدموج أو مُجهَّل — لا إعادة تعيين له.";
    public const string IneligibleMessage = "الموظف غير مؤهل لإعادة التعيين بحسب نوع فصله الأخير.";
    public const string ReviewMissingMessage =
        "إعادة تعيين هذا الموظف تتطلب مراجعة: يسجّلها معتمد إدارة الموارد البشرية من صفحة الموظف بسبب لا يقل عن 20 حرفاً، ثم يُعاد التعيين.";
    public const string ApproverIsHirerMessage = "معتمد مراجعة إعادة التعيين لا يكون هو المُعيِّن نفسه: يلزم معتمد آخر.";
    public const string HirerUnknownMessage = "تعذّر تحديد المستخدم المُعيِّن — لا تُقبل إعادة تعيين تتطلب مراجعة.";
    public const string ReviewReasonTooShortMessage = "سبب مراجعة إعادة التعيين لا يقل عن 20 حرفاً.";
    public const string NotSeparatedMessage = "لا تُسجَّل مراجعة إعادة التعيين إلا لموظف منتهية خدمته.";

    /// <summary>A rehire is needed when the linked employee's status is terminal.</summary>
    public static bool IsRehire(Employee employee) => EmploymentStatusRules.IsTerminal(employee.CurrentStatus);

    /// <summary>The eligibility the hire's link judges: the recorded one, or a review for a separation from before this release.</summary>
    public static RehireEligibility EffectiveEligibility(Employee employee) => employee.RehireEligibility ?? RehireEligibility.RequiresReview;

    /// <summary>A review recorded for the employee's last separation, with its reason and its approver.</summary>
    public static bool HasReview(Employee employee) =>
        employee.RehireApproverId is not null
        && employee.RehireReviewReason is { } reason && reason.Trim().Length >= ReviewReasonMinLength
        && employee.RehireReviewSeparationRecordId == employee.LastSeparationRecordId;

    /// <summary>Why the employee may not be rehired by <paramref name="hirer"/>; null when he may (or is not a rehire).</summary>
    public static string? RefusalFor(Employee employee, Guid? hirer)
    {
        ArgumentNullException.ThrowIfNull(employee);
        if (!IsRehire(employee))
            return null;
        if (employee.CurrentStatus == EmploymentStatus.Deceased)
            return DeceasedMessage;
        if (!EmployeeLifecycleService.CanRehireFrom(employee.CurrentStatus))
            return NotRehireableMessage;
        switch (EffectiveEligibility(employee))
        {
            case RehireEligibility.Eligible:
                return null;
            case RehireEligibility.Ineligible:
                return IneligibleMessage;
            default:
                if (!HasReview(employee))
                    return ReviewMissingMessage;
                if (hirer is not Guid by)
                    return HirerUnknownMessage;
                return employee.RehireApproverId == by ? ApproverIsHirerMessage : null;
        }
    }

    /// <summary>
    /// The review, recorded by <paramref name="approver"/> himself (the action's policy holds <c>hr-management-approver</c>): its reason
    /// and the separation it answers. Refused for an employee not separated, or a short reason.
    /// </summary>
    public static string? RecordReview(Employee employee, string? reason, Guid approver, DateTime at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        if (!IsRehire(employee) || !EmployeeLifecycleService.CanRehireFrom(employee.CurrentStatus))
            return employee.CurrentStatus == EmploymentStatus.Deceased ? DeceasedMessage : NotSeparatedMessage;
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < ReviewReasonMinLength)
            return ReviewReasonTooShortMessage;
        if (EffectiveEligibility(employee) == RehireEligibility.Ineligible)
            return IneligibleMessage;
        var trimmed = reason.Trim();
        employee.RehireReviewReason = trimmed.Length <= 1000 ? trimmed : trimmed[..1000];
        employee.RehireApproverId = approver;
        employee.RehireReviewedAt = at;
        employee.RehireReviewSeparationRecordId = employee.LastSeparationRecordId;
        return null;
    }
}
