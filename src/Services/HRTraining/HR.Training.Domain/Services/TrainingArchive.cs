using System.Text.RegularExpressions;
using HR.Training.Domain.Entities;

namespace HR.Training.Domain.Services;

/// <summary>PLAN-80 (P-10): the archive's texts and the reading of course ids in a free list (a plan's courses, a code's required courses).</summary>
public static partial class TrainingArchive
{
    public const string ArchivedMark = "مؤرشف";
    public const string NotEditable = "العنصر مؤرشف ولا يُعدَّل؛ أعده من الأرشيف أولاً";
    public const string CourseArchived = "الدورة مؤرشفة ولا تقبل ترشيحاً ولا تسجيلاً";
    public const string ProviderArchived = "مقدم التدريب مؤرشف ولا يُختار لدورة";
    public const string ArchivedCourseNamed = "القائمة تذكر دورة مؤرشفة";
    public const string AlreadyArchived = "العنصر مؤرشف من قبل";
    public const string NotArchived = "العنصر غير مؤرشف";

    /// <summary>Archives the item by <paramref name="actor"/>; the refusal when it is archived already (nothing changed).</summary>
    public static string? TryArchive(IArchivable item, Guid actor, DateTime now)
    {
        if (item.ArchivedAt is not null)
            return AlreadyArchived;
        item.ArchivedAt = now;
        item.ArchivedBy = actor;
        return null;
    }

    /// <summary>Brings the item back into use; the refusal when it is not archived (nothing changed).</summary>
    public static string? TryRestore(IArchivable item)
    {
        if (item.ArchivedAt is null)
            return NotArchived;
        item.ArchivedAt = null;
        item.ArchivedBy = null;
        return null;
    }

    /// <summary>Every id written in a free text (JSON or not): the courses a plan or a qualification code names.</summary>
    public static IReadOnlyList<Guid> IdsIn(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];
        return GuidPattern().Matches(text).Select(m => Guid.Parse(m.Value)).Distinct().ToList();
    }

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.CultureInvariant, 250)]
    private static partial Regex GuidPattern();
}
