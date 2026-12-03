using HRManagement.SharedKernel.Enums;

namespace HR.Core.Domain.Services;

/// <summary>
/// Maps medical recommendations/decisions (DFD P2.3 → P1.1) to their effect on the employee's record. PLAN-61 (§2, D-TBH-1): no medical
/// event sets a terminal status. A medical committee's retirement opens a separation Draft in HR.Contracts and leaves a history row here,
/// the employee still in service until the separation completes; a single doctor's recommendation opens nothing and changes no status.
/// A committee's return to work is the one status a medical event sets (<c>Active</c>, not terminal).
/// </summary>
public static class MedicalEmploymentEffectRules
{
    public const string CommitteeRetirementNote = "قرار طبي بالتقاعد — بانتظار إنهاء الخدمة";
    public const string RecommendationNote = "توصية طبية — بانتظار قرار اللجنة";

    /// <summary>A committee decision's status, if it sets one: only <c>RETURN_TO_WORK</c> → <c>Active</c>.</summary>
    public static EmploymentStatus? ResolveStatusFromMedicalRef(string medicalRef) =>
        medicalRef switch
        {
            "RETURN_TO_WORK" => EmploymentStatus.Active,
            _ => null
        };

    /// <summary>The history row's text of a committee decision that sets no status.</summary>
    public static string DecisionNote(string medicalRef, string? detail) =>
        medicalRef == "MEDICAL_RETIREMENT"
            ? string.IsNullOrWhiteSpace(detail) || detail == medicalRef ? CommitteeRetirementNote : $"{CommitteeRetirementNote} — {detail}"
            : detail ?? medicalRef;

    /// <summary>The history row's text of a single doctor's recommendation (any type).</summary>
    public static string RecommendationHistoryNote(string? detail) =>
        string.IsNullOrWhiteSpace(detail) ? RecommendationNote : $"{RecommendationNote} — {detail}";

    public static bool RequiresLimitedDutiesRecord(string recommendationType) =>
        recommendationType == "LimitedDuties";

    public static bool RequiresLimitedDutiesRecordFromRef(string medicalRef) =>
        medicalRef == "LIMITED_DUTIES";

    public static string BuildHistoryMarker(string prefix, Guid referenceId) =>
        $"{prefix}:{referenceId}";

    public static string BuildReason(string marker, string detail, string? sourceSystem) =>
        string.IsNullOrWhiteSpace(sourceSystem)
            ? $"{marker} — {detail}"
            : $"{marker} Source={sourceSystem} — {detail}";
}
