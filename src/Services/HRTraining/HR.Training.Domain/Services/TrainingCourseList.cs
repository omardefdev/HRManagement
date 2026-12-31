using System.Text.Json;

namespace HR.Training.Domain.Services;

/// <summary>
/// PLAN-85 (P-7): the list of courses a plan or a qualification code holds, stored as a JSON list of ids. Rows an approved nomination wrote
/// before this plan hold objects: their <c>courseId</c> is read, and never the ids of the nomination or of the employee beside it.
/// </summary>
public static class TrainingCourseList
{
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
