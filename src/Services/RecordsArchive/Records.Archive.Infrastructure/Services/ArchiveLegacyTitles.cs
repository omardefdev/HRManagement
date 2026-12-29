using Records.Archive.Infrastructure.Consumers;

namespace Records.Archive.Infrastructure.Services;

/// <summary>
/// PLAN-81 (P-7): every title a consumer wrote before the archive kept an event's source, as a pattern. An item is recognised by one of them
/// together with that consumer's storage location, and by nothing else: the first group is the employee's id (empty for a complaint, which names
/// none), the second the source's own reference where the title had one. The «bare» forms are the first release's (before 2026-10-21), which
/// wrote no reference. The migration ARC081_BackfillSource is compiled against these constants: they stay as they are.
/// </summary>
public static class ArchiveLegacyTitles
{
    /// <summary>An id as <c>Guid.ToString()</c> writes it.</summary>
    public const string Id = "[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}";

    /// <summary>An id as <c>Guid.ToString("N")</c> writes it: the reference in brackets at a title's end.</summary>
    public const string CompactId = "[0-9a-fA-F]{32}";

    public const string Hire = $"^ملف تعيين الموظف ({Id}) \\[({CompactId})\\]$";
    public const string HireBare = $"^ملف تعيين الموظف ({Id})$";

    /// <summary>The reference in the brackets is the employee's id again, not the separation's: it is no group.</summary>
    public const string Separation = $"^ملف فصل الموظف ({Id}) — [^\\[\\]]* \\[{CompactId}\\]$";
    public const string SeparationBare = $"^ملف فصل الموظف ({Id}) — [^\\[\\]]*$";

    public const string LeaveApproval = $"^قرار اعتماد إجازة للموظف ({Id}) \\[({CompactId})\\]$";
    public const string LeaveApprovalBare = $"^قرار اعتماد إجازة للموظف ({Id})$";

    public const string AdvanceApproval = $"^قرار اعتماد سلفة للموظف ({Id}) \\[({CompactId})\\]$";
    public const string AdvanceApprovalBare = $"^قرار اعتماد سلفة للموظف ({Id})$";

    /// <summary>The subject and the resolution, written by people, stood between the dash and the brackets.</summary>
    public const string Complaint = $"^ملف شكوى — ().*: .* \\[({CompactId})\\]$";
    public const string ComplaintBare = "^ملف شكوى — ().*: .*$";

    /// <summary>As TBH079_ScrubClinicalText left them: the text a person wrote is gone already.</summary>
    public const string MedicalRecommendation = $"^{MedicalArchiveTitles.RecommendationPrefix}\\S+ للموظف ({Id}) \\[({CompactId})\\]$";
    public const string MedicalRecommendationBare = $"^{MedicalArchiveTitles.RecommendationPrefix}\\S+ للموظف ({Id})$";

    /// <summary>The reference was the message's correlation (the approved report's id), or the decision's code where it had none.</summary>
    public const string MedicalDecision = $"^{MedicalArchiveTitles.DecisionPrefix}\\S+ للموظف ({Id}) \\[([^\\[\\]]*)\\]$";
    public const string MedicalDecisionBare = $"^{MedicalArchiveTitles.DecisionPrefix}\\S+ للموظف ({Id})$";
}
