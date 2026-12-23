using HR.Health.Domain.Entities;

namespace HR.Health.Domain.Services;

/// <summary>
/// PLAN-78 (P-6, D-TBH-2): how a committee is formed and when it can sit. No user directory is needed: a clinician asks to join, and his
/// request is what proves he is one; the director confirms him with his days and names one chair among the confirmed.
/// </summary>
public static class MedicalCommitteeRules
{
    public const int MinimumSitting = 3;

    public const string NotClinicianMessage = "لا ينضم إلى اللجنة إلا طبيب يحمل الدور السريري بنفسه";
    public const string AlreadyMemberMessage = "لك طلب أو عضوية قائمة في هذه اللجنة";
    public const string ClosedCommitteeMessage = "اللجنة مغلقة";
    public const string NotPendingMessage = "لا يُثبَّت إلا طلب انضمام لم يُبتّ فيه";
    public const string NotConfirmedMessage = "لا يرأس اللجنة إلا عضو مثبَّت فيها";
    public const string AlreadyRemovedMessage = "أُنهيت هذه العضوية من قبل";
    public const string DaysOrderMessage = "آخر يوم في العضوية لا يسبق أولها";
    public const string MissingNameMessage = "اسم اللجنة مطلوب";

    /// <summary>A membership that is confirmed, not removed, and within its days on <paramref name="day"/>.</summary>
    public static bool IsSitting(MedicalCommitteeMember member, DateOnly day) =>
        member.ConfirmedAt is not null
        && member.RemovedAt is null
        && member.FirstDay is DateOnly first && first <= day
        && (member.LastDay is null || day <= member.LastDay.Value);

    public static IReadOnlyList<MedicalCommitteeMember> SittingMembers(IEnumerable<MedicalCommitteeMember> members, DateOnly day) =>
        members.Where(m => IsSitting(m, day)).ToList();

    /// <summary>The committee can sit on <paramref name="day"/>: open, at least three sitting members, one of them the chair.</summary>
    public static bool CanSit(MedicalCommittee committee, IEnumerable<MedicalCommitteeMember> members, DateOnly day)
    {
        if (committee.ClosedAt is not null) return false;
        var sitting = SittingMembers(members, day);
        return sitting.Count >= MinimumSitting && sitting.Any(m => m.IsChair);
    }

    /// <summary>An open membership (asked, or confirmed, and not removed) of this user in this committee.</summary>
    public static bool HasOpenMembership(IEnumerable<MedicalCommitteeMember> members, Guid userId) =>
        members.Any(m => m.UserId == userId && m.RemovedAt is null);

    public static string? CheckJoin(MedicalCommittee committee, IEnumerable<MedicalCommitteeMember> members, bool isClinician, Guid? userId)
    {
        if (!isClinician || userId is null) return NotClinicianMessage;
        if (committee.ClosedAt is not null) return ClosedCommitteeMessage;
        if (HasOpenMembership(members, userId.Value)) return AlreadyMemberMessage;
        return null;
    }

    public const string OwnMembershipMessage = "لا يثبّت المدير عضويته هو";

    public static string? Confirm(MedicalCommitteeMember member, DateOnly firstDay, DateOnly? lastDay, Guid? by, string? byName, DateTime utcNow,
        bool committeeClosed = false)
    {
        if (committeeClosed) return ClosedCommitteeMessage;
        if (by is null || by == member.UserId) return OwnMembershipMessage;
        if (member.RemovedAt is not null) return AlreadyRemovedMessage;
        if (member.ConfirmedAt is not null) return NotPendingMessage;
        if (lastDay is DateOnly last && last < firstDay) return DaysOrderMessage;
        member.FirstDay = firstDay;
        member.LastDay = lastDay;
        member.ConfirmedBy = by;
        member.ConfirmedByName = HealthPrivacyRules.Truncate(byName, MedicalCommitteeMember.NameMaxLength);
        member.ConfirmedAt = utcNow;
        return null;
    }

    /// <summary>One chair: the named confirmed member chairs, and no other open membership does.</summary>
    public static string? SetChair(IEnumerable<MedicalCommitteeMember> members, MedicalCommitteeMember chair)
    {
        if (chair.RemovedAt is not null || chair.ConfirmedAt is null) return NotConfirmedMessage;
        foreach (var m in members.Where(m => m.IsChair && m.Id != chair.Id))
            m.IsChair = false;
        chair.IsChair = true;
        return null;
    }

    public static string? Remove(MedicalCommitteeMember member, Guid? by, string? byName, DateTime utcNow)
    {
        if (member.RemovedAt is not null) return AlreadyRemovedMessage;
        member.RemovedAt = utcNow;
        member.RemovedBy = by;
        member.RemovedByName = HealthPrivacyRules.Truncate(byName, MedicalCommitteeMember.NameMaxLength);
        member.IsChair = false;
        return null;
    }
}
