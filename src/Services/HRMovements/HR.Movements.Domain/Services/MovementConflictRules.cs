using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HRManagement.SharedKernel.Enums;

namespace HR.Movements.Domain.Services;

/// <summary>PLAN-72: the state of a movement of any of the five kinds, in one vocabulary.</summary>
public enum MovementState
{
    Pending,
    Approved,
    Active,
    Executed,
    Rejected,
    Closed,
    Cancelled,
}

/// <summary>PLAN-72 (D-72-2): why two movements of one employee cannot both stand.</summary>
public enum MovementConflictRule
{
    /// <summary>Two transfers approved and not executed.</summary>
    TwoOpenTransfers,

    /// <summary>Two temporary movements (secondment, loan, delegation) whose periods overlap.</summary>
    OverlappingTemporaryPeriods,

    /// <summary>An open transfer whose effective date falls inside a temporary movement's period, or before its end.</summary>
    TransferMeetsTemporary,

    /// <summary>A pending promotion and an open transfer between two different service regimes.</summary>
    PromotionMeetsCrossRegimeTransfer,
}

/// <summary>
/// PLAN-72 (P-4): one movement of an employee as the conflict rules read it. Its period runs from
/// <see cref="PeriodStart"/> (its first day) to <see cref="PeriodEnd"/> (the day after its last day), so a period that ends on
/// a day and one that starts the next day do not overlap; a transfer's and a promotion's period has no end while it is open
/// (<see cref="PeriodEnd"/> is null).
/// </summary>
public sealed record OpenMovement(
    MovementKind Kind,
    Guid Id,
    Guid EmployeeId,
    MovementState State,
    DateOnly PeriodStart,
    DateOnly? PeriodEnd,
    string? SourceRegimeId = null,
    string? TargetRegimeId = null)
{
    /// <summary>The request's reference as the pages show it: the first eight characters of its id.</summary>
    public string Reference => MovementConflictRules.ReferenceOf(Id);

    public bool IsTemporary => MovementConflictRules.IsTemporary(Kind);

    /// <summary>A transfer whose target regime is set and differs from its source (SYR-008).</summary>
    public bool IsCrossRegimeTransfer =>
        Kind == MovementKind.Transfer && MovementConflictRules.IsCrossRegime(SourceRegimeId, TargetRegimeId);

    /// <summary>The last day of a period that ends, for messages and pages.</summary>
    public DateOnly? LastDay => PeriodEnd?.AddDays(-1);

    public static OpenMovement From(TransferRequest t) => new(
        MovementKind.Transfer, t.Id, t.EmployeeId,
        t.IsCancelled ? MovementState.Cancelled : t.Status switch
        {
            ApprovalStatus.Pending => MovementState.Pending,
            ApprovalStatus.Approved => MovementState.Approved,
            ApprovalStatus.Executed => MovementState.Executed,
            ApprovalStatus.Rejected => MovementState.Rejected,
            _ => MovementState.Cancelled,
        },
        t.EffectiveDate, null, t.SourceLegalRegimeId, t.TargetLegalRegimeId);

    public static OpenMovement From(SecondmentRequest s) =>
        Temporary(MovementKind.Secondment, s.Id, s.EmployeeId, s.IsCancelled, (int)s.Status, s.StartDate, s.EndDate);

    public static OpenMovement From(LoanAssignmentRequest l) =>
        Temporary(MovementKind.Loan, l.Id, l.EmployeeId, l.IsCancelled, (int)l.Status, l.StartDate, l.EndDate);

    /// <summary>PLAN-74 (P-10): a delegation's Rejected (4) and Cancelled (5) are closed states, never open.</summary>
    public static OpenMovement From(DelegationRequest d) =>
        d.Status switch
        {
            DelegationRequestStatus.Rejected => Closed(MovementKind.Delegation, d.Id, d.EmployeeId, MovementState.Rejected, d.StartDate, d.EndDate),
            DelegationRequestStatus.Cancelled => Closed(MovementKind.Delegation, d.Id, d.EmployeeId, MovementState.Cancelled, d.StartDate, d.EndDate),
            _ => Temporary(MovementKind.Delegation, d.Id, d.EmployeeId, d.IsCancelled, (int)d.Status, d.StartDate, d.EndDate),
        };

    private static OpenMovement Closed(MovementKind kind, Guid id, Guid employeeId, MovementState state, DateOnly start, DateOnly end) =>
        new(kind, id, employeeId, state, start, end == DateOnly.MaxValue ? null : end.AddDays(1));

    public static OpenMovement From(PromotionRequest p) => new(
        MovementKind.Promotion, p.Id, p.EmployeeId,
        p.IsCancelled ? MovementState.Cancelled : p.Status switch
        {
            PromotionRequestStatus.Pending => MovementState.Pending,
            PromotionRequestStatus.Approved => MovementState.Approved,
            PromotionRequestStatus.Executed => MovementState.Executed,
            // PLAN-74 (P-10): rejected is a closed state.
            PromotionRequestStatus.Rejected => MovementState.Rejected,
            _ => MovementState.Cancelled,
        },
        p.EffectiveDate, null, p.SourceLegalRegimeId, null);

    /// <summary>Secondment, loan and delegation share one status shape: Pending, Approved, Active, Closed.</summary>
    private static OpenMovement Temporary(
        MovementKind kind, Guid id, Guid employeeId, bool cancelled, int status, DateOnly start, DateOnly end) => new(
        kind, id, employeeId,
        cancelled ? MovementState.Cancelled : status switch
        {
            0 => MovementState.Pending,
            1 => MovementState.Approved,
            2 => MovementState.Active,
            _ => MovementState.Closed,
        },
        start, end == DateOnly.MaxValue ? null : end.AddDays(1));
}

/// <summary>PLAN-72 (P-4): one conflict — the other movement, the rule that made it one, and its message in Arabic.</summary>
public sealed record MovementConflict(OpenMovement Other, MovementConflictRule Rule, string Message);

/// <summary>PLAN-72 (P-4): the one switch of the table (<c>Movements:Conflicts</c>).</summary>
public sealed class MovementConflictOptions
{
    public const string SectionName = "Movements:Conflicts";

    /// <summary>D-72-2: a pending promotion stops a transfer between two different service regimes, and such a transfer stops it.</summary>
    public bool PromotionBlocksCrossRegimeTransfer { get; set; } = true;
}

/// <summary>
/// PLAN-72 (§1, D-72-1, D-72-2): one definition of an open movement and one table of what conflicts with what, for the five
/// kinds. Pure: the guard (<c>MovementConflictGuard</c>) reads the employee's movements, takes the lock and decides; the
/// details pages show the same answer before the decision.
/// <list type="bullet">
/// <item>Open (D-72-1): a transfer approved and not executed; a secondment, loan or delegation approved or active whose period
/// has not ended; a promotion pending (submitted or approved) and not executed. An executed transfer is finished; a cancelled,
/// rejected or closed movement is not open.</item>
/// <item>Conflicts (D-72-2): two open transfers always; two temporary movements whose periods overlap; an open transfer and a
/// temporary movement whose period reaches the transfer's effective date (the transfer's period has no end while it is open);
/// a pending promotion and an open transfer between two different service regimes (a setting, on by default). A pending
/// promotion does not stop a temporary movement.</item>
/// </list>
/// A conflict is an overlap of periods between movements that are open on the decision's date. The decision's date is the
/// earlier of today and the candidate's first day (<see cref="DecisionDate"/>): a movement recorded for a past start meets what
/// was open then, so an expired temporary movement nobody closed blocks only a period that reaches back into its own — never a
/// movement that starts after its end.
/// </summary>
public static class MovementConflictRules
{
    public static bool IsTemporary(MovementKind kind) =>
        kind is MovementKind.Secondment or MovementKind.Loan or MovementKind.Delegation;

    public static bool IsCrossRegime(string? sourceRegimeId, string? targetRegimeId) =>
        !string.IsNullOrWhiteSpace(targetRegimeId)
        && !string.Equals(sourceRegimeId, targetRegimeId, StringComparison.OrdinalIgnoreCase);

    public static string ReferenceOf(Guid id) => id.ToString("N")[..8].ToUpperInvariant();

    /// <summary>D-72-1, on a date.</summary>
    public static bool IsOpen(OpenMovement movement, DateOnly onDate)
    {
        ArgumentNullException.ThrowIfNull(movement);
        return movement.Kind switch
        {
            MovementKind.Transfer => movement.State == MovementState.Approved,
            MovementKind.Promotion => movement.State is MovementState.Pending or MovementState.Approved,
            _ => movement.State is MovementState.Approved or MovementState.Active
                 && (movement.PeriodEnd is null || onDate < movement.PeriodEnd.Value),
        };
    }

    /// <summary>The date a decision on <paramref name="candidate"/> is checked on: the earlier of today and its first day.</summary>
    public static DateOnly DecisionDate(OpenMovement candidate, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return candidate.PeriodStart < today ? candidate.PeriodStart : today;
    }

    /// <summary>A temporary movement whose last day precedes its first is no period at all; null when the period is sound.</summary>
    public static string? PeriodError(OpenMovement candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return candidate.PeriodEnd is { } end && end <= candidate.PeriodStart
            ? "فترة الحركة غير صالحة: تاريخ النهاية قبل تاريخ البداية"
            : null;
    }

    /// <summary>
    /// The conflicts of <paramref name="candidate"/> — the movement a decision would open or carry out, whatever its own state —
    /// with the employee's other movements that are open on <paramref name="onDate"/>. Empty means no conflict.
    /// </summary>
    public static IReadOnlyList<MovementConflict> FindConflicts(
        OpenMovement candidate,
        IEnumerable<OpenMovement> others,
        DateOnly onDate,
        MovementConflictOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(others);
        options ??= new MovementConflictOptions();

        var conflicts = new List<MovementConflict>();
        foreach (var other in others)
        {
            if (other.Id == candidate.Id || other.EmployeeId != candidate.EmployeeId || !IsOpen(other, onDate))
                continue;
            if (RuleFor(candidate, other, options) is { } rule)
                conflicts.Add(new MovementConflict(other, rule, MessageFor(rule, other)));
        }

        return conflicts;
    }

    private static MovementConflictRule? RuleFor(OpenMovement a, OpenMovement b, MovementConflictOptions options)
    {
        if (a.Kind == MovementKind.Transfer && b.Kind == MovementKind.Transfer)
            return MovementConflictRule.TwoOpenTransfers;

        if (a.IsTemporary && b.IsTemporary)
            return Overlap(a, b) ? MovementConflictRule.OverlappingTemporaryPeriods : null;

        if ((a.Kind == MovementKind.Transfer && b.IsTemporary) || (a.IsTemporary && b.Kind == MovementKind.Transfer))
            return Overlap(a, b) ? MovementConflictRule.TransferMeetsTemporary : null;

        if (options.PromotionBlocksCrossRegimeTransfer
            && ((a.Kind == MovementKind.Promotion && b.IsCrossRegimeTransfer)
                || (a.IsCrossRegimeTransfer && b.Kind == MovementKind.Promotion)))
            return MovementConflictRule.PromotionMeetsCrossRegimeTransfer;

        // A promotion and a temporary movement, a promotion and a same-regime transfer, two promotions: D-72-2 names no rule.
        return null;
    }

    /// <summary>Half-open periods [start, end): they overlap when each starts before the other ends.</summary>
    private static bool Overlap(OpenMovement a, OpenMovement b) =>
        (b.PeriodEnd is null || a.PeriodStart < b.PeriodEnd.Value)
        && (a.PeriodEnd is null || b.PeriodStart < a.PeriodEnd.Value);

    public static string KindName(MovementKind kind) => kind switch
    {
        MovementKind.Transfer => "طلب النقل",
        MovementKind.Secondment => "طلب الانتداب",
        MovementKind.Loan => "طلب الإعارة",
        MovementKind.Delegation => "طلب الندب",
        _ => "طلب الترفيع",
    };

    public static string StateName(MovementState state) => state switch
    {
        MovementState.Pending => "قيد الانتظار",
        MovementState.Approved => "معتمد",
        MovementState.Active => "نشط",
        MovementState.Executed => "منفّذ",
        MovementState.Rejected => "مرفوض",
        MovementState.Closed => "مغلق",
        _ => "ملغى",
    };

    /// <summary>The other movement as a message names it: its kind, reference, state and period.</summary>
    public static string Describe(OpenMovement m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var period = m.LastDay is { } last
            ? $"من {m.PeriodStart:yyyy-MM-dd} إلى {last:yyyy-MM-dd}"
            : $"نافذ من {m.PeriodStart:yyyy-MM-dd}";
        return $"{KindName(m.Kind)} {m.Reference} ({StateName(m.State)}، {period})";
    }

    public static string ReasonOf(MovementConflictRule rule) => rule switch
    {
        MovementConflictRule.TwoOpenTransfers => "للموظف نقل آخر معتمد لم يُنفّذ",
        MovementConflictRule.OverlappingTemporaryPeriods => "تتداخل الفترة مع حركة مؤقتة أخرى للموظف",
        MovementConflictRule.TransferMeetsTemporary => "النقل المفتوح يقع ضمن فترة حركة مؤقتة للموظف أو قبل نهايتها",
        _ => "ترفيع قيد الاعتماد لا يجتمع مع نقل بين نظامي خدمة مختلفين",
    };

    private static string MessageFor(MovementConflictRule rule, OpenMovement other) => $"{ReasonOf(rule)}: {Describe(other)}";
}
