using HRManagement.SharedKernel.ViewModels;

namespace HRManagement.SharedKernel.Imports;

/// <summary>The search of a page of batches: by the batch's number or a part of the file's name, and by state.</summary>
public sealed class ImportBatchFilter : SearchFilterBase
{
    public ImportBatchStatus? Status { get; set; }
}

/// <summary>The search of a batch's rows: by the row's number, the unit's code or the number's last four digits; by part and by result.</summary>
public sealed class ImportRowFilter : SearchFilterBase
{
    public ImportRowPart? Part { get; set; }

    public ImportRowResult? Result { get; set; }
}

public static class ImportQueries
{
    public static IQueryable<ImportBatch> Matching(this IQueryable<ImportBatch> batches, ImportBatchFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.SearchTerm?.Trim() is { Length: > 0 } text)
        {
            var name = text.ToLowerInvariant();
            batches = int.TryParse(text, out var number)
                ? batches.Where(b => b.Number == number || b.FileName.ToLower().Contains(name))
                : batches.Where(b => b.FileName.ToLower().Contains(name));
        }

        return filter.Status is { } status ? batches.Where(b => b.Status == status) : batches;
    }

    public static IQueryable<ImportRow> Matching(this IQueryable<ImportRow> rows, ImportRowFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.SearchTerm?.Trim() is { Length: > 0 } text)
        {
            var code = text.ToLowerInvariant();
            rows = int.TryParse(text, out var number)
                ? rows.Where(r => r.Number == number || r.KeyShown!.ToLower().Contains(code) || r.UnitCode!.ToLower().Contains(code))
                : rows.Where(r => r.KeyShown!.ToLower().Contains(code) || r.UnitCode!.ToLower().Contains(code));
        }

        if (filter.Part is { } part)
            rows = rows.Where(r => r.Part == part);
        return filter.Result is { } result ? rows.Where(r => r.Result == result) : rows;
    }
}

/// <summary>How many rows of a part ended in a result.</summary>
public sealed record ImportCount(Guid BatchId, ImportRowPart Part, ImportRowResult Result, int Count);

/// <summary>The numbers of one part. New and made are one thing at two moments: source = new + existing + refused + waiting.</summary>
public sealed record ImportPartTotals(ImportRowPart Part, int Source, int New, int Made, int Existing, int Refused, int Waiting, int Unchecked)
{
    /// <summary>Nothing of the file is unaccounted for: what came in, what was there and what was refused are the whole of it.</summary>
    public bool AddsUp => Source == New + Made + Existing + Refused + Waiting;

    public static IReadOnlyList<ImportPartTotals> From(IEnumerable<ImportCount> counts) =>
        [.. counts.GroupBy(c => c.Part).OrderBy(g => g.Key).Select(g =>
        {
            int Of(ImportRowResult result) => g.Where(c => c.Result == result).Sum(c => c.Count);
            return new ImportPartTotals(g.Key, g.Sum(c => c.Count), Of(ImportRowResult.New), Of(ImportRowResult.Made),
                Of(ImportRowResult.Existing), Of(ImportRowResult.Refused), Of(ImportRowResult.Waiting), Of(ImportRowResult.Unchecked));
        })];
}

public sealed record ImportBatchLine(ImportBatch Batch, IReadOnlyList<ImportPartTotals> Totals);

/// <summary>The list of a page's batches (the shared partial <c>_ImportBatches</c>).</summary>
public sealed record ImportBatchListPage(ImportBatchFilter Filter, PaginatedList<ImportBatchLine> Batches);

/// <summary>A page of a batch's rows (the shared partial <c>_ImportRows</c>). <paramref name="Parts"/>: the parts its filter offers.</summary>
public sealed record ImportRowsPage(ImportRowFilter Filter, PaginatedList<ImportRow> Rows, IReadOnlyList<ImportRowPart> Parts, string SearchHint);

/// <summary>One batch with its rows (the shared partials <c>_ImportBatchCard</c> and <c>_ImportRows</c>).</summary>
public sealed record ImportBatchPage(ImportBatchLine Line, ImportRowsPage Rows)
{
    /// <summary>A step that has not moved for this long may have been parked: the page offers «متابعة».</summary>
    public static readonly TimeSpan StepShouldEnd = TimeSpan.FromMinutes(2);

    public ImportBatch Batch => Line.Batch;

    public bool StandsStill => Batch.Halt is not null || (Batch.IsMoving && DateTime.UtcNow - Batch.LastMovedAt > StepShouldEnd);

    /// <summary>While a step runs the page reloads itself (<c>ViewData["RefreshSeconds"]</c>, read by the shared layout's head).</summary>
    public int? RefreshSeconds => Batch.IsMoving && !StandsStill ? 5 : null;

    public int Count(ImportRowResult result) => Line.Totals.Sum(t => result switch
    {
        ImportRowResult.New => t.New,
        ImportRowResult.Made => t.Made,
        ImportRowResult.Existing => t.Existing,
        ImportRowResult.Refused => t.Refused,
        ImportRowResult.Waiting => t.Waiting,
        _ => t.Unchecked
    });

    public int New(ImportRowPart part) => Line.Totals.FirstOrDefault(t => t.Part == part)?.New ?? 0;
}
