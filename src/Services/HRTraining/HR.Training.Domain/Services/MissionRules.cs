using HR.Training.Domain.Enums;

namespace HR.Training.Domain.Services;

/// <summary>
/// PLAN-80 (P-6, G-TBH-05): a mission is approved in two steps and by an administrative decision. The organiser reviews it (its creator
/// may review his own); the approver — neither its creator nor its reviewer — approves it with the decision's number and day, or rejects
/// it with a reason (final). A mission is edited only while proposed. Each step at each status is read from <see cref="MissionStatus"/>.
/// </summary>
public static class MissionRules
{
    public const string DecisionRequired = "رقم القرار الإداري وتاريخه مطلوبان لاعتماد الإيفاد";
    public const string DecisionDateInFuture = "تاريخ القرار الإداري لا يكون بعد اليوم";
    public const string RejectionReasonRequired = "سبب رفض الإيفاد مطلوب";
    public const string NotProposed = "لا يُعدَّل الإيفاد ولا يُراجَع إلا وهو مقترح";
    public const string NotReviewed = "لا يُبتّ في الإيفاد قبل مراجعته";
    public const int DecisionNumberMaxLength = 100;
    public const int RejectionReasonMaxLength = 1000;

    public static bool MayEdit(MissionStatus status) => status == MissionStatus.Proposed;

    public static bool MayReview(MissionStatus status) => status == MissionStatus.Proposed;

    public static bool MayDecide(MissionStatus status) => status == MissionStatus.Reviewed;

    public static bool MayMarkOngoing(MissionStatus status) => status == MissionStatus.Approved;

    public static bool MayComplete(MissionStatus status) => status == MissionStatus.Ongoing;

    /// <summary>The refusal of an approval's decision, or null: both its number and its day are required, the day not after today.</summary>
    public static string? DecisionRefusal(string? number, DateOnly? day, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(number) || day is null)
            return DecisionRequired;
        return day.Value > today ? DecisionDateInFuture : null;
    }
}
