namespace HR.Core.Domain.Services;

/// <summary>
/// PLAN-85 (P-9): the states of an employment record, whole: what the code writes. A form offers these three; any case of a stored one is
/// taken for its own.
/// </summary>
public static class EmploymentRecordStatuses
{
    public const string Active = "active";
    public const string Ended = "ended";
    public const string Closed = "closed";

    public const string NotInList = "الحالة: اختر حالة من القائمة.";

    public static readonly IReadOnlyList<string> All = [Active, Ended, Closed];

    /// <summary>The state as the code writes it; null when it is none of the three.</summary>
    public static string? Normalise(string? value) =>
        All.FirstOrDefault(s => string.Equals(s, value?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>What a form may store: one of the three, or what the record already holds, unchanged; null refuses it.</summary>
    public static string? Accept(string? posted, string? stored = null) =>
        Normalise(posted) ?? (!string.IsNullOrWhiteSpace(stored) && string.Equals(posted?.Trim(), stored.Trim(), StringComparison.Ordinal) ? stored : null);
}
