using System.Linq.Expressions;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.ViewModels;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;

namespace Records.Archive.Infrastructure.Services;

/// <summary>PLAN-81 (P-12): what the item list may be asked, the same on the page and in the export. <see cref="SearchFilterBase.SearchTerm"/> is
/// the text: the reference, the title, and the keywords and summary of the item's index entries.</summary>
public sealed class ArchiveItemFilter : SearchFilterBase
{
    /// <summary>The value of <see cref="SourceType"/> for the items a person made by hand.</summary>
    public const string ManualSource = "manual";

    public Guid? EmployeeId { get; set; }

    public Guid? ClassificationId { get; set; }

    public string? SourceType { get; set; }

    public ArchiveFormat? Format { get; set; }

    public ArchiveItemState? State { get; set; }

    /// <summary>The first and the last day of archiving, on the user's calendar, both included.</summary>
    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }
}

/// <summary>An item as the lists and the export show it.</summary>
public sealed record ArchiveItemRow
{
    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string ReferenceNumber { get; init; } = string.Empty;

    public string? ClassNameAr { get; init; }

    public Guid? EmployeeId { get; init; }

    public string? SourceType { get; init; }

    public ArchiveFormat Format { get; init; }

    public ArchiveItemState State { get; init; }

    public DateTime CreatedAt { get; init; }

    public int? RetentionPeriodYears { get; init; }
}

/// <summary>PLAN-81 (P-12, G-ARC-02): the one search of the archive's items, and the one expression of an item's state.</summary>
public static class ArchiveItemSearch
{
    /// <summary>«مُتلف», else «حجز قانوني», else «طلب إتلاف», else «معار», else «محفوظ».</summary>
    public static readonly Expression<Func<ArchiveItem, ArchiveItemState>> StateOf = i =>
        i.DisposeApprovedAt != null ? ArchiveItemState.Disposed
        : i.IsOnLegalHold ? ArchiveItemState.OnLegalHold
        : i.DisposeRequestedAt != null && !i.IsDisposeCancelled ? ArchiveItemState.DisposalRequested
        : i.LoanRecords.Any(l => l.ReturnedDate == null) ? ArchiveItemState.OnLoan
        : ArchiveItemState.Kept;

    private static readonly Expression<Func<ArchiveItem, ArchiveItemRow>> Row = WithState((i, state) => new ArchiveItemRow
    {
        Id = i.Id,
        Title = i.Title,
        ReferenceNumber = i.ReferenceNumber,
        ClassNameAr = i.Classification!.NameAr,
        EmployeeId = i.EmployeeId,
        SourceType = i.SourceType,
        Format = i.Format,
        State = state,
        CreatedAt = i.CreatedAt,
        RetentionPeriodYears = i.RetentionPeriodYears
    });

    /// <summary>The items the filter names; the caller limits the query to his own reach first.</summary>
    public static IQueryable<ArchiveItem> Matching(this IQueryable<ArchiveItem> items, ArchiveItemFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.SearchTerm?.Trim() is { Length: > 0 } text)
        {
            // Npgsql sends Contains as LIKE with the user's %, _ and \ escaped: they are looked for, not obeyed.
            var term = text.ToLowerInvariant();
            items = items.Where(i => i.ReferenceNumber.ToLower().Contains(term) || i.Title.ToLower().Contains(term)
                || i.IndexEntries.Any(e => e.Keywords!.ToLower().Contains(term) || e.Summary!.ToLower().Contains(term)));
        }

        if (filter.EmployeeId is { } employee)
            items = items.Where(i => i.EmployeeId == employee);
        if (filter.ClassificationId is { } classification)
            items = items.Where(i => i.ClassificationId == classification);
        if (filter.SourceType == ArchiveItemFilter.ManualSource)
            items = items.Where(i => i.SourceType == null);
        else if (!string.IsNullOrWhiteSpace(filter.SourceType))
            items = items.Where(i => i.SourceType == filter.SourceType);
        if (filter.Format is { } format)
            items = items.Where(i => i.Format == format);
        if (filter.State is { } state)
            items = items.Where(Expression.Lambda<Func<ArchiveItem, bool>>(Expression.Equal(StateOf.Body, Expression.Constant(state)), StateOf.Parameters));
        if (filter.From is { } from)
        {
            var start = DayStart(from);
            items = items.Where(i => i.CreatedAt >= start);
        }

        if (filter.To is { } to && to < DateOnly.MaxValue)
        {
            var end = DayStart(to.AddDays(1));
            items = items.Where(i => i.CreatedAt < end);
        }

        return items;
    }

    /// <summary>Newest first; the id settles two items of one moment, so no page repeats or skips one.</summary>
    public static IQueryable<ArchiveItem> NewestFirst(this IQueryable<ArchiveItem> items) => items.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id);

    public static IQueryable<ArchiveItemRow> Rows(this IQueryable<ArchiveItem> items) => items.Select(Row);

    private static DateTime DayStart(DateOnly day) => HrLocalTime.ToUtc(day.ToDateTime(TimeOnly.MinValue), HrLocalTime.Zone);

    private static Expression<Func<ArchiveItem, T>> WithState<T>(Expression<Func<ArchiveItem, ArchiveItemState, T>> row)
    {
        var item = row.Parameters[0];
        var state = new Replace(StateOf.Parameters[0], item).Visit(StateOf.Body);
        return Expression.Lambda<Func<ArchiveItem, T>>(new Replace(row.Parameters[1], state).Visit(row.Body), item);
    }

    private sealed class Replace(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
