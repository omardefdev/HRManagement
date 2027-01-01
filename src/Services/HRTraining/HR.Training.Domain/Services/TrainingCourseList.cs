using System.Text.Json;

namespace HR.Training.Domain.Services;

/// <summary>
/// PLAN-85 (P-7): the list of courses a plan or a qualification code holds, stored as a JSON list of ids. Rows an approved nomination wrote
/// before this plan hold objects: their <c>courseId</c> is read, and never the ids of the nomination or of the employee beside it.
/// </summary>
public static class TrainingCourseList
{
    /// <summary>A row that names nothing a person wrote; what it holds may be the ids of people, so it is not printed.</summary>
    private const string Nameless = "بلا اسم";

    public static IReadOnlyList<Guid> Read(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return [];
        try
        {
            using var document = JsonDocument.Parse(stored);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return [];
            return document.RootElement.EnumerateArray().Select(CourseId).OfType<Guid>().Distinct().ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// What a stored list says without naming a course by its id: the names somebody typed while the field was a text. D-85-3: shown as old
    /// values, never dropped in silence.
    /// </summary>
    public static IReadOnlyList<string> Unread(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return [];
        try
        {
            using var document = JsonDocument.Parse(stored);
            if (document.RootElement.ValueKind is JsonValueKind.Null)
                return [];
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return [Nameless];
            return document.RootElement.EnumerateArray()
                .Where(item => CourseId(item) is null && item.ValueKind != JsonValueKind.Null)
                .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString()! : Nameless)
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .Distinct(StringComparer.Ordinal).ToList();
        }
        catch (JsonException)
        {
            return [stored.Trim()];
        }
    }

    /// <summary>The stored form after a save: a list with old names stays as it is while the chosen courses are the ones it named.</summary>
    public static string? Write(IEnumerable<Guid>? courseIds, string? stored)
    {
        var chosen = (courseIds ?? []).Where(id => id != Guid.Empty).ToHashSet();
        return Unread(stored).Count > 0 && chosen.SetEquals(Read(stored)) ? stored : Write(chosen);
    }

    /// <summary>The stored form of the chosen courses; null for none.</summary>
    public static string? Write(IEnumerable<Guid>? courseIds)
    {
        var ids = (courseIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        return ids.Count == 0 ? null : JsonSerializer.Serialize(ids);
    }

    private static Guid? CourseId(JsonElement item)
    {
        if (item.ValueKind == JsonValueKind.Object)
        {
            if (!item.TryGetProperty("courseId", out var named))
                return null;
            item = named;
        }

        return item.ValueKind == JsonValueKind.String && Guid.TryParse(item.GetString(), out var id) ? id : null;
    }
}
