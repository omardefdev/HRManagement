using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Data;
using HRManagement.ServiceDefaults.Input;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HR.Training.Web.Models;

/// <summary>PLAN-85 (P-7): the courses a plan or a qualification code chooses — the list the form offers, the names a page prints, the refusal.</summary>
public static class CourseChoices
{
    /// <summary>Every course in use, and the ones already chosen whatever became of them.</summary>
    public static async Task<List<SelectListItem>> OptionsAsync(TrainingDbContext db, IReadOnlyCollection<Guid> chosen, CancellationToken ct = default)
    {
        var courses = await db.TrainingCourses.AsNoTracking()
            .Where(c => c.ArchivedAt == null || chosen.Contains(c.Id))
            .OrderBy(c => c.TitleAr).ThenBy(c => c.Code)
            .Select(c => new { c.Id, c.Code, c.TitleAr, Archived = c.ArchivedAt != null })
            .ToListAsync(ct);
        var options = courses
            .Select(c => new SelectListItem(Name(c.TitleAr, c.Code, c.Archived), c.Id.ToString("D"), chosen.Contains(c.Id)))
            .ToList();
        options.AddRange(chosen.Except(courses.Select(c => c.Id)).Select(id => new SelectListItem("قيمة قديمة", id.ToString("D"), true)));
        return options;
    }

    /// <summary>The courses one of which a nomination or an enrollment names: every course in use.</summary>
    public static Task<HrOptionList> OneAsync(TrainingDbContext db, CancellationToken ct = default) =>
        HrOptionList.ReadAsync(db.TrainingCourses.AsNoTracking().Where(c => c.ArchivedAt == null).OrderBy(c => c.Code), c => c.Id, c => c.TitleAr, ct: ct);

    /// <summary>The names of a stored list, in its order; the old names nobody can match to a course stand last, as they were typed.</summary>
    public static async Task<IReadOnlyList<string>> NamesAsync(TrainingDbContext db, string? stored, CancellationToken ct = default)
    {
        var ids = TrainingCourseList.Read(stored);
        var old = TrainingCourseList.Unread(stored).Select(text => $"{text} — قيمة قديمة");
        if (ids.Count == 0)
            return [.. old];
        var names = await db.TrainingCourses.AsNoTracking().Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, c.Code, c.TitleAr, Archived = c.ArchivedAt != null })
            .ToDictionaryAsync(c => c.Id, c => Name(c.TitleAr, c.Code, c.Archived), ct);
        return [.. ids.Select(id => names.GetValueOrDefault(id, "قيمة قديمة")), .. old];
    }

    /// <summary>
    /// Why the chosen courses are not taken: one is no course of the agency, or is archived (PLAN-80, P-10). What the record names already
    /// is not asked again.
    /// </summary>
    public static async Task<string?> RefusalAsync(TrainingDbContext db, IReadOnlyCollection<Guid> chosen, string? stored, CancellationToken ct = default)
    {
        var added = chosen.Except(TrainingCourseList.Read(stored)).ToList();
        if (added.Count == 0)
            return null;
        var found = await db.TrainingCourses.AsNoTracking().Where(c => added.Contains(c.Id))
            .Select(c => new { Archived = c.ArchivedAt != null }).ToListAsync(ct);
        if (found.Count < added.Count)
            return TrainingArchive.UnknownCourseNamed;
        return found.Any(c => c.Archived) ? TrainingArchive.ArchivedCourseNamed : null;
    }

    private static string Name(string title, string code, bool archived) =>
        archived ? $"{title} ({code}) — {TrainingArchive.ArchivedMark}" : $"{title} ({code})";
}
