using HR.Health.Domain.Entities;
using HR.Health.Domain.Enums;

namespace HR.Health.Domain.Services;

/// <summary>The outcome of a session's closing: whether the quorum and the majority were reached, and what is missing.</summary>
public sealed record QuorumResult(bool Reached, int Members, int Present, int VotesFor, bool ChairPresent, string? Missing);

/// <summary>
/// PLAN-78 (P-7, D-TBH-2): a committee's decision. A confirmed member of a committee that can sit proposes it (for a record with an active
/// consent, a revision apart); each member records his own presence and vote once while it is a draft; its maker or the chair closes the
/// session — the quorum is more than half of the committee's sitting members, never fewer than three, with the chair present, and more than
/// half of those present vote for it; the director, who is neither its maker nor one who attended, approves it from that state. Only then
/// does it have an effect, and it never changes afterwards but by a revision decision.
/// </summary>
public static class MedicalCommitteeDecisionRules
{
    public const string PreGovernanceMark = "صدر قبل حوكمة اللجنة";
    public const string LockedMessage = "لا يُعدَّل تقرير بعد إغلاق جلسته؛ يُعدَّل بقرار مراجعة";
    public const string NotMakerMessage = "يعدّل التقرير صاحبه وحده ما دام مسودة";
    public const string AttendedMessage = "سجّل أعضاء حضورهم وأصواتهم على هذا التقرير: لا يُعدَّل بعد التصويت؛ يُرفض أو يُقترح تقرير جديد";
    public const string NotSittingMemberMessage = "لا يقترح التقرير ولا يحضر جلسته إلا عضو مثبَّت في لجنة تنعقد اليوم";
    public const string CommitteeCannotSitMessage = "اللجنة لا تنعقد اليوم: تحتاج ثلاثة أعضاء مثبّتين ضمن أيام عضويتهم بينهم رئيسها";
    public const string NoConsentMessage = "موافقة طبية سارية مطلوبة قبل قرار اللجنة";
    public const string AlreadyAttendedMessage = "سُجّل حضورك وصوتك في هذا التقرير من قبل";
    public const string NotDraftMessage = "لا يُسجَّل الحضور إلا والتقرير مسودة";
    public const string CloserMessage = "يغلق الجلسة صاحب التقرير أو رئيس اللجنة";
    public const string NotQuorumReachedMessage = "لا يُعتمد ولا يُرفض إلا تقرير اكتمل نصابه";
    public const string ApproverIsMakerMessage = "لا يعتمد التقرير صاحبه";
    public const string ApproverAttendedMessage = "لا يعتمد التقرير من حضر جلسته";
    public const string MissingRejectionReasonMessage = "سبب الرفض مطلوب";
    public const string MissingEffectiveDateMessage = "تاريخ نفاذ التقاعد مطلوب";
    public const string MissingFirstDayMessage = "أول يوم في المهام مطلوب";
    public const string ReviewBeforeFirstMessage = "يوم المراجعة يلي أول يوم في المهام";
    public const string MissingAmountMessage = "مبلغ التعويض مطلوب ويزيد على الصفر";
    public const string MissingLegalReferenceMessage = "السند القانوني للتعويض مطلوب";
    public const string MissingFindingsMessage = "نتائج اللجنة مطلوبة";

    /// <summary>The recommendations that have an effect: their approval publishes the decision.</summary>
    public static bool HasEffect(MedicalCommitteeRecommendation recommendation) =>
        recommendation is MedicalCommitteeRecommendation.Retirement
            or MedicalCommitteeRecommendation.LimitedDuties
            or MedicalCommitteeRecommendation.DeskWork
            or MedicalCommitteeRecommendation.Compensation;

    /// <summary>
    /// What each type carries, checked when the report is saved: a retirement its effective day; limited duties and desk work their first
    /// day and, optionally, a review day after it; a compensation an amount above zero and a legal reference; the others nothing more.
    /// </summary>
    public static string? CheckDecisionFields(
        MedicalCommitteeRecommendation recommendation, DateOnly? effectiveDate, DateOnly? firstDay, DateOnly? reviewDay,
        decimal? amount, string? legalReference) => recommendation switch
        {
            MedicalCommitteeRecommendation.Retirement when effectiveDate is null => MissingEffectiveDateMessage,
            MedicalCommitteeRecommendation.LimitedDuties or MedicalCommitteeRecommendation.DeskWork when firstDay is null => MissingFirstDayMessage,
            MedicalCommitteeRecommendation.LimitedDuties or MedicalCommitteeRecommendation.DeskWork
                when reviewDay is DateOnly review && review <= firstDay!.Value => ReviewBeforeFirstMessage,
            MedicalCommitteeRecommendation.Compensation when amount is not > 0m => MissingAmountMessage,
            MedicalCommitteeRecommendation.Compensation when string.IsNullOrWhiteSpace(legalReference) => MissingLegalReferenceMessage,
            _ => null
        };

    /// <summary>Only the fields of its type are kept: a type that carries nothing more stores nothing more.</summary>
    public static void ApplyDecisionFields(
        MedicalCommitteeReport report, DateOnly? effectiveDate, DateOnly? firstDay, DateOnly? reviewDay, decimal? amount, string? legalReference)
    {
        var duty = report.Recommendation is MedicalCommitteeRecommendation.LimitedDuties or MedicalCommitteeRecommendation.DeskWork;
        var compensation = report.Recommendation == MedicalCommitteeRecommendation.Compensation;
        report.EffectiveDate = report.Recommendation == MedicalCommitteeRecommendation.Retirement ? effectiveDate : null;
        report.DutyFirstDay = duty ? firstDay : null;
        report.DutyReviewDay = duty ? reviewDay : null;
        report.CompensationAmount = compensation ? decimal.Round(amount!.Value, 2) : null;
        report.CompensationLegalReference = compensation
            ? HealthPrivacyRules.Truncate(legalReference!.Trim(), MedicalCommitteeReport.LegalReferenceMaxLength)
            : null;
    }

    /// <summary>The decision's day for its message: the retirement's effective day, the duty's first day, else the session's day.</summary>
    public static DateOnly DecisionDay(MedicalCommitteeReport report) =>
        report.EffectiveDate ?? report.DutyFirstDay ?? report.CommitteeDate;

    /// <summary>A proposal: by a sitting member of a committee that can sit today.</summary>
    public static string? CheckProposer(MedicalCommittee? committee, IReadOnlyCollection<MedicalCommitteeMember> members, Guid? userId, bool isClinician, DateOnly today)
    {
        if (committee is null || !MedicalCommitteeRules.CanSit(committee, members, today))
            return CommitteeCannotSitMessage;
        if (!isClinician || userId is null || !members.Any(m => m.UserId == userId && MedicalCommitteeRules.IsSitting(m, today)))
            return NotSittingMemberMessage;
        return null;
    }

    /// <summary>
    /// Its maker, while it is a draft that nobody has voted on yet: a vote is cast on what the report says, so once a member recorded his
    /// presence and vote the report is not edited (the votes would count for a recommendation nobody voted on).
    /// </summary>
    public static string? CheckEdit(MedicalCommitteeReport report, Guid? userId)
    {
        if (report.Status != MedicalCommitteeReportStatus.Draft) return LockedMessage;
        if (userId is null || report.MakerId != userId) return NotMakerMessage;
        if (report.Attendance.Count > 0) return AttendedMessage;
        return null;
    }

    /// <summary>A member records his own presence and vote, once, while the report is a draft.</summary>
    public static string? CheckAttendance(
        MedicalCommitteeReport report, IReadOnlyCollection<MedicalCommitteeMember> members, Guid? userId, bool isClinician, DateOnly today)
    {
        if (report.Status != MedicalCommitteeReportStatus.Draft) return NotDraftMessage;
        if (!isClinician || userId is null || !members.Any(m => m.UserId == userId && MedicalCommitteeRules.IsSitting(m, today)))
            return NotSittingMemberMessage;
        if (report.Attendance.Any(a => a.UserId == userId)) return AlreadyAttendedMessage;
        return null;
    }

    /// <summary>
    /// The quorum: more than half of the committee's sitting members, never fewer than three, with the chair present; and more than half
    /// of those present vote for the recommendation. Only the presence of a sitting member counts.
    /// </summary>
    public static QuorumResult EvaluateQuorum(IReadOnlyCollection<MedicalCommitteeMember> members, IEnumerable<MedicalCommitteeAttendance> attendance, DateOnly day)
    {
        var sitting = MedicalCommitteeRules.SittingMembers(members, day);
        var sittingUsers = sitting.Select(m => m.UserId).ToHashSet();
        var present = attendance.Where(a => a.Present && sittingUsers.Contains(a.UserId)).GroupBy(a => a.UserId).Select(g => g.First()).ToList();
        var votesFor = present.Count(a => a.VotesFor);
        var chairPresent = sitting.Any(m => m.IsChair && present.Any(a => a.UserId == m.UserId));
        var needed = Math.Max(MedicalCommitteeRules.MinimumSitting, sitting.Count / 2 + 1);

        string? missing = null;
        if (present.Count < needed)
            missing = $"لم يكتمل النصاب: حضر {present.Count} من {sitting.Count} عضواً، والمطلوب {needed} على الأقل";
        else if (!chairPresent)
            missing = "لم يكتمل النصاب: رئيس اللجنة لم يحضر";
        else if (votesFor * 2 <= present.Count)
            missing = $"لم تنل التوصية أغلبية الحاضرين: أيّدها {votesFor} من {present.Count}";
        return new QuorumResult(missing is null, sitting.Count, present.Count, votesFor, chairPresent, missing);
    }

    /// <summary>The session's closing: by the maker or the chair, from a draft.</summary>
    public static string? CheckCloser(MedicalCommitteeReport report, IReadOnlyCollection<MedicalCommitteeMember> members, Guid? userId, DateOnly today)
    {
        if (report.Status != MedicalCommitteeReportStatus.Draft) return LockedMessage;
        var isChair = members.Any(m => m.UserId == userId && m.IsChair && MedicalCommitteeRules.IsSitting(m, today));
        if (userId is null || (report.MakerId != userId && !isChair)) return CloserMessage;
        return null;
    }

    /// <summary>
    /// The director's approval or rejection: from <see cref="MedicalCommitteeReportStatus.QuorumReached"/> only, by one who is neither its
    /// maker nor one who attended. An approval needs the record's consent still active, except for a revision (it reviews a decision that
    /// was taken under one).
    /// </summary>
    public static string? CheckDecider(MedicalCommitteeReport report, Guid? deciderId, bool consentActive, bool approving)
    {
        if (report.Status != MedicalCommitteeReportStatus.QuorumReached) return NotQuorumReachedMessage;
        if (deciderId is null || report.MakerId == deciderId) return ApproverIsMakerMessage;
        if (report.Attendance.Any(a => a.UserId == deciderId)) return ApproverAttendedMessage;
        if (approving && report.RevisesReportId is null && !consentActive) return NoConsentMessage;
        return null;
    }

    // ---- PLAN-78 (P-10): a decision changes only by a revision decision.

    public const string RevisionTargetMessage = "لا يُراجَع إلا قرار معتمد للملف الطبي نفسه";
    public const string AlreadyRevisedMessage = "رُوجع هذا القرار من قبل؛ تُراجَع مراجعته لا هو";
    public const string OpenRevisionMessage = "لهذا القرار مراجعة قائمة لم يُرفض: لا تُقترح مراجعة ثانية";
    public const string MissingRevisionReasonMessage = "سبب المراجعة مطلوب";

    /// <summary>
    /// A revision names an approved report of the same record, with a reason. One revision at a time: an original with a revision that is
    /// not rejected takes no second one, and a revised report is not revised again — its revision is. It needs no new consent: it reviews a
    /// decision that was taken under one.
    /// </summary>
    public static string? CheckRevision(MedicalCommitteeReport? original, Guid recordId, bool hasOpenRevision, string? reason)
    {
        if (original is null || original.Status != MedicalCommitteeReportStatus.Approved || original.MedicalRecordId != recordId)
            return RevisionTargetMessage;
        if (original.RevisedByReportId is not null) return AlreadyRevisedMessage;
        if (hasOpenRevision) return OpenRevisionMessage;
        if (string.IsNullOrWhiteSpace(reason)) return MissingRevisionReasonMessage;
        return null;
    }

    /// <summary>On the revision's approval, the original is marked revised by it (it is still approved and unrevised, or the approval fails).</summary>
    public static string? MarkRevised(MedicalCommitteeReport original, Guid revisionId, DateTime utcNow)
    {
        if (original.Status != MedicalCommitteeReportStatus.Approved) return RevisionTargetMessage;
        if (original.RevisedByReportId is not null) return AlreadyRevisedMessage;
        original.RevisedByReportId = revisionId;
        original.RevisedAt = utcNow;
        return null;
    }

    public static string StatusText(MedicalCommitteeReport report) =>
        report.RevisedByReportId is not null ? "معتمد — عُدّل بقرار مراجعة" :
        report.IssuedBeforeGovernance ? $"معتمد — {PreGovernanceMark}" : report.Status switch
        {
            MedicalCommitteeReportStatus.Draft => "مسودة",
            MedicalCommitteeReportStatus.QuorumReached => "اكتمل النصاب — بانتظار المدير",
            MedicalCommitteeReportStatus.Approved => "معتمد",
            _ => "مرفوض"
        };
}
