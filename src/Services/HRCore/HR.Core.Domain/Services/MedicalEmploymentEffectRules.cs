namespace HR.Core.Domain.Services;

/// <summary>
/// What HR.Core does with a medical event. PLAN-61 (§2, D-TBH-1) and PLAN-78 (P-8): it writes one history row and nothing else — no status,
/// no employment record. The row's text is an Arabic line per code, never the code itself and never a text from the message: a separation,
/// an assignment or a compensation is decided in the service that owns it.
/// </summary>
public static class MedicalEmploymentEffectRules
{
    public const string CommitteeRetirementNote = "قرار طبي بالتقاعد — بانتظار إنهاء الخدمة";
    public const string LimitedDutiesNote = "قرار اللجنة الطبية بمهام محدودة — بانتظار قرار الحركة الوظيفية";
    public const string DeskWorkNote = "قرار اللجنة الطبية بعمل مكتبي — بانتظار قرار الحركة الوظيفية";
    public const string CompensationNote = "قرار اللجنة الطبية بتعويض — بانتظار اعتماد الرواتب";
    public const string ReturnToWorkNote = "قرار اللجنة الطبية بالعودة للعمل — لا يغيّر الحالة الوظيفية";
    public const string OtherDecisionNote = "قرار اللجنة الطبية";
    public const string RecommendationNote = "توصية طبية — بانتظار قرار اللجنة";
    public const string RevisionNote = "عُدّل القرار الطبي بقرار مراجعة من اللجنة الطبية";

    /// <summary>The history row's line of a committee decision, by its code.</summary>
    public static string DecisionNote(string? medicalRef) => medicalRef switch
    {
        "MEDICAL_RETIREMENT" => CommitteeRetirementNote,
        "LIMITED_DUTIES" => LimitedDutiesNote,
        "DESK_WORK" => DeskWorkNote,
        "COMPENSATION" => CompensationNote,
        "RETURN_TO_WORK" => ReturnToWorkNote,
        _ => OtherDecisionNote
    };

    /// <summary>The history row's line of a single doctor's recommendation (any type): the details never travel into it.</summary>
    public static string RecommendationHistoryNote() => RecommendationNote;

    public static string BuildHistoryMarker(string prefix, Guid referenceId) =>
        $"{prefix}:{referenceId}";

    public static string BuildReason(string marker, string detail, string? sourceSystem) =>
        string.IsNullOrWhiteSpace(sourceSystem)
            ? $"{marker} — {detail}"
            : $"{marker} Source={sourceSystem} — {detail}";
}
