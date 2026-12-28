using System.Globalization;
using HRManagement.SharedKernel.Archiving;

namespace Records.Archive.Domain.Services;

/// <summary>
/// PLAN-81 (P-4): one kind of record the archive keeps by itself — its code (<c>ArchiveItem.SourceType</c>), its Arabic name, the words its
/// title starts with, the prefix of its reference and the place of its record.
/// </summary>
/// <param name="Code">The value of <c>ArchiveItem.SourceType</c>, unique with the source's id in the agency.</param>
/// <param name="NameAr">The source's name on a page.</param>
/// <param name="TitleAr">What the item's title says before its date.</param>
/// <param name="ReferencePrefix">The prefix HR.Core numbers the reference with (<c>ARC-HIRE-2026-00001</c>).</param>
/// <param name="StorageLocation">The storage location every item of the kind has had since its consumer was written.</param>
/// <param name="BelongsToEmployee">False for a complaint, whose event names no employee.</param>
/// <param name="AnswersTransaction">True for the four kinds HR.Contracts waits for: the archive answers with <c>ITransactionArchived</c>.</param>
public sealed record ArchiveSourceType(
    string Code,
    string NameAr,
    string TitleAr,
    string ReferencePrefix,
    string StorageLocation,
    bool BelongsToEmployee,
    bool AnswersTransaction)
{
    /// <summary>PLAN-81 (P-4): what and when — no person's id, no raw id, no free text.</summary>
    public string TitleOn(DateTime date) => $"{TitleAr} — {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
}

/// <summary>PLAN-81 (P-4): the kinds of record the archive keeps by itself.</summary>
public static class ArchiveSourceTypes
{
    public static readonly ArchiveSourceType Hire =
        new(ArchiveSourceCodes.Hire, "تعيين", "ملف تعيين", "HIRE", "HR.Contracts/Appointments", BelongsToEmployee: true, AnswersTransaction: true);

    public static readonly ArchiveSourceType Separation =
        new(ArchiveSourceCodes.Separation, "إنهاء خدمة", "ملف إنهاء خدمة", "SEP", "HRContracts/Separations", BelongsToEmployee: true, AnswersTransaction: true);

    public static readonly ArchiveSourceType LeaveApproval =
        new(ArchiveSourceCodes.LeaveApproval, "اعتماد إجازة", "قرار اعتماد إجازة", "LEAVE", "HRContracts/LeaveApprovals", BelongsToEmployee: true, AnswersTransaction: true);

    public static readonly ArchiveSourceType AdvanceApproval =
        new(ArchiveSourceCodes.AdvanceApproval, "اعتماد سلفة", "قرار اعتماد سلفة", "ADV", "HRContracts/AdvanceApprovals", BelongsToEmployee: true, AnswersTransaction: true);

    public static readonly ArchiveSourceType Complaint =
        new("complaint", "شكوى", "ملف شكوى", "CMP", "Compliance/Complaints", BelongsToEmployee: false, AnswersTransaction: false);

    public static readonly ArchiveSourceType MedicalRecommendation =
        new("medical-recommendation", "توصية طبية", "توصية طبية", "MEDREC", "HR.Health/Recommendations", BelongsToEmployee: true, AnswersTransaction: false);

    public static readonly ArchiveSourceType MedicalDecision =
        new("medical-decision", "قرار لجنة طبية", "قرار لجنة طبية", "MEDDEC", "HR.Health/CommitteeReports", BelongsToEmployee: true, AnswersTransaction: false);

    public static readonly ArchiveSourceType DisciplinaryDecision =
        new("disciplinary-decision", "قرار تأديبي", "قرار تأديبي", "DISC", "Compliance/Discipline", BelongsToEmployee: true, AnswersTransaction: false);

    public static readonly IReadOnlyList<ArchiveSourceType> All =
        [Hire, Separation, LeaveApproval, AdvanceApproval, Complaint, MedicalRecommendation, MedicalDecision, DisciplinaryDecision];

    public static ArchiveSourceType? Find(string? code) =>
        code is null ? null : All.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.Ordinal));

    /// <summary>The source's Arabic name; an unknown code is not printed.</summary>
    public static string NameOf(string? code) => code is null ? "—" : Find(code)?.NameAr ?? "مصدر آخر";
}
