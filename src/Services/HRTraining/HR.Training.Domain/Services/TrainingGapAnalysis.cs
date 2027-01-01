namespace HR.Training.Domain.Services;

public record GapAnalysisResult(
    List<Guid> RequiredCourseIds,
    List<Guid> CompletedCourseIds,
    List<Guid> MissingCourseIds,
    decimal CompletionPercentage);

public static class TrainingGapAnalysis
{
    public static GapAnalysisResult AnalyzeGap(List<Guid> completedCourseIds, string? requiredCoursesJson)
    {
        var required = TrainingCourseList.Read(requiredCoursesJson).ToList();
        if (required.Count == 0)
            return new GapAnalysisResult(required, [], [], 100);

        var completed = required.Where(completedCourseIds.Contains).ToList();
        var missing = required.Where(r => !completedCourseIds.Contains(r)).ToList();
        var pct = required.Count > 0 ? Math.Round((decimal)completed.Count / required.Count * 100, 1) : 100;

        return new GapAnalysisResult(required, completed, missing, pct);
    }
}
