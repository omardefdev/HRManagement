using System.Linq.Expressions;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.ServiceDefaults.Input;

/// <summary>
/// PLAN-85 (P-11): the options of a drop-down, whole. Up to <see cref="Limit"/> rows in the order of the query; a list that holds more says so
/// under its field, and the value the record holds already stays in it. A select of <see cref="SearchFrom"/> options or more gets a search box
/// (<c>HrOptionListTagHelper</c>). Units, employees, jobs, contracts and cards grow with the agency: they are pickers, never a list of the page.
/// </summary>
public sealed class HrOptionList : SelectList
{
    public const int Limit = 500;

    public const int SearchFrom = 15;

    private static readonly string LimitNote = $"القائمة تعرض أول {Limit}";

    private HrOptionList(IReadOnlyList<SelectListItem> options, string? selected, string? note)
        : base(options, nameof(SelectListItem.Value), nameof(SelectListItem.Text), selected)
    {
        Count = options.Count;
        Note = note;
    }

    public int Count { get; }

    /// <summary>What the field says when the list does not hold everything; null when it does.</summary>
    public string? Note { get; }

    /// <summary>Every row of the query, up to <see cref="Limit"/>.</summary>
    public static Task<HrOptionList> ReadAsync<T>(
        IQueryable<T> ordered, Expression<Func<T, Guid>> id, Expression<Func<T, string>> text, Guid? selected = null, CancellationToken ct = default) =>
        ReadAsync(ordered, id, text, selected, Limit, LimitNote, ct);

    /// <summary>The newest rows of a list that only grows — the runs of the payroll; <paramref name="note"/> says how many it shows.</summary>
    public static Task<HrOptionList> ReadNewestAsync<T>(
        IQueryable<T> newestFirst, Expression<Func<T, Guid>> id, Expression<Func<T, string>> text, int count, string note, Guid? selected = null,
        CancellationToken ct = default) =>
        ReadAsync(newestFirst, id, text, selected, count, note, ct);

    /// <summary>The values a column holds — a filter by category, by country.</summary>
    public static async Task<HrOptionList> ReadTextAsync(IQueryable<string> ordered, string? selected = null, CancellationToken ct = default)
    {
        var rows = await ordered.Take(Limit + 1).ToListAsync(ct);
        var cut = rows.Count > Limit;
        if (cut)
            rows.RemoveAt(Limit);
        if (cut && !string.IsNullOrEmpty(selected) && !rows.Contains(selected) && await ordered.AnyAsync(v => v == selected, ct))
            rows.Add(selected);
        return new([.. rows.Select(v => new SelectListItem(v, v))], selected, cut ? LimitNote : null);
    }

    /// <summary>Rows whose text needs an answer from elsewhere, a person's name: <paramref name="texts"/> gets the rows that stay.</summary>
    public static async Task<HrOptionList> ReadNamedAsync<T>(
        IQueryable<T> ordered, Func<T, Guid> id, Func<IReadOnlyList<T>, Task<Func<T, string>>> texts, Guid? selected = null, CancellationToken ct = default)
    {
        var rows = await ordered.Take(Limit + 1).ToListAsync(ct);
        var cut = rows.Count > Limit;
        if (cut)
            rows.RemoveAt(Limit);
        var text = await texts(rows);
        return new([.. rows.Select(r => new SelectListItem(text(r), id(r).ToString()))], selected?.ToString(), cut ? LimitNote : null);
    }

    /// <summary>The options the page built itself, every one of them.</summary>
    public static HrOptionList Of(IEnumerable<SelectListItem> options, string? selected = null) =>
        new([.. options], selected, note: null);

    private static async Task<HrOptionList> ReadAsync<T>(
        IQueryable<T> ordered, Expression<Func<T, Guid>> id, Expression<Func<T, string>> text, Guid? selected, int limit, string note, CancellationToken ct)
    {
        var option = Option(id, text);
        var rows = await ordered.Take(limit + 1).Select(option).ToListAsync(ct);
        var cut = rows.Count > limit;
        if (cut)
            rows.RemoveAt(limit);
        if (cut && selected is { } present && rows.All(r => r.Id != present))
        {
            var isPresent = Expression.Lambda<Func<T, bool>>(Expression.Equal(id.Body, Expression.Constant(present)), id.Parameters);
            rows.AddRange(await ordered.Where(isPresent).Select(option).ToListAsync(ct));
        }

        return new([.. rows.Select(r => new SelectListItem(r.Text, r.Id.ToString()))], selected?.ToString(), cut ? note : null);
    }

    private sealed record Row(Guid Id, string Text);

    private static Expression<Func<T, Row>> Option<T>(Expression<Func<T, Guid>> id, Expression<Func<T, string>> text)
    {
        var textOfSameRow = new Rename(text.Parameters[0], id.Parameters[0]).Visit(text.Body);
        return Expression.Lambda<Func<T, Row>>(
            Expression.New(typeof(Row).GetConstructor([typeof(Guid), typeof(string)])!, id.Body, textOfSameRow), id.Parameters);
    }

    private sealed class Rename(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
