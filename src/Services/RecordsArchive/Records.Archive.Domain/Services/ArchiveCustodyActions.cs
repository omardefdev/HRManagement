using Records.Archive.Domain.Entities;

namespace Records.Archive.Domain.Services;

/// <summary>PLAN-81 (P-12): the custody events' actions by their Arabic names, and what of an event's evidence a person wrote.</summary>
public static class ArchiveCustodyActions
{
    public const string OtherAr = "إجراء آخر";

    /// <summary>P-13: two people tied the item to its employee; the actor is who decided, the evidence names who asked.</summary>
    public const string EmployeeLinked = "EmployeeLinked";

    private const string RequestedByPrefix = "requested-by:";

    private static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Ingested"] = "أُدخل إلى الأرشيف",
        ["Created"] = "أُنشئ",
        ["CheckedIn"] = "أُودع في المستودع",
        ["CheckedOut"] = "أُخرج من المستودع",
        ["Transferred"] = "نُقل",
        ["Inspected"] = "جُرد",
        ["Returned"] = "أُعيد",
        ["Held"] = "وُضع حجز قانوني",
        ["Released"] = "رُفع الحجز القانوني",
        ["DisposeRequested"] = "طُلب إتلافه",
        ["DisposeCancelled"] = "أُلغي طلب إتلافه",
        ["Disposed"] = "أُتلف",
        ["CompletenessAttested"] = "أُثبت اكتماله",
        ["DigitalFileLinked"] = "أُضيف ملف رقمي",
        ["DigitalFileReplaced"] = "استُبدل ملف رقمي",
        ["DigitalFileRemoved"] = "أُزيل ملف رقمي",
        [EmployeeLinked] = "رُبط بموظف",
    };

    /// <summary>The actions whose evidence is a person's own words; the others' is a technical reference, which a page does not print.</summary>
    private static readonly IReadOnlySet<string> WithNote = new HashSet<string>(["Held", "DisposeRequested", "DisposeCancelled"], StringComparer.Ordinal);

    /// <summary>The action's Arabic name; an action this release does not know says so, and is never printed as it is.</summary>
    public static string NameOf(string? action) => action is not null && Names.TryGetValue(action, out var name) ? name : OtherAr;

    public static string RequestedBy(Guid user) => $"{RequestedByPrefix}{user:D}";

    /// <summary>Who asked for the link another person approved.</summary>
    public static Guid? RequesterOf(CustodyEvent custody)
    {
        ArgumentNullException.ThrowIfNull(custody);
        return custody.Action == EmployeeLinked && custody.EvidenceRef?.StartsWith(RequestedByPrefix, StringComparison.Ordinal) == true
            && Guid.TryParse(custody.EvidenceRef[RequestedByPrefix.Length..], out var user) ? user : null;
    }

    public static string? NoteOf(CustodyEvent custody)
    {
        ArgumentNullException.ThrowIfNull(custody);
        return WithNote.Contains(custody.Action) && !string.IsNullOrWhiteSpace(custody.EvidenceRef) ? custody.EvidenceRef : null;
    }
}
