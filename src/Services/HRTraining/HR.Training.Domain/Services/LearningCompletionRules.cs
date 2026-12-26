using HR.Training.Domain.Enums;

namespace HR.Training.Domain.Services;

/// <summary>
/// قواعد تقدّم التعلّم الإلكتروني وإصدار الشهادة. دوال صرفة قابلة للاختبار.
/// </summary>
public static class LearningCompletionRules
{
    public const int CompletionThresholdPercent = 100;

    public static bool IsComplete(int progressPercent) => progressPercent >= CompletionThresholdPercent;

    public static LearningEnrollmentStatus StatusFor(int progressPercent)
    {
        if (progressPercent <= 0) return LearningEnrollmentStatus.Enrolled;
        return IsComplete(progressPercent) ? LearningEnrollmentStatus.Completed : LearningEnrollmentStatus.InProgress;
    }

    /// <summary>يقصُر النسبة على المجال 0..100.</summary>
    public static int ClampProgress(int progressPercent) => Math.Clamp(progressPercent, 0, 100);
}
