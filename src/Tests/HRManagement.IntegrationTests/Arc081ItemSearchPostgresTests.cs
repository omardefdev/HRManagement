using HRManagement.ServiceDefaults.Localization;
using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-81 (P-12) on PostgreSQL: one expression decides an item's state for the list, the filter and the export; what a person types is looked
/// for as it is; the days of a filter are the user's calendar's; and two items of one moment never trade places between pages.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Arc081ItemSearchPostgresTests(PostgreSqlFixture fixture)
{
    private static ArchiveItem Item(string reference, Action<ArchiveItem>? change = null)
    {
        var item = new ArchiveItem { TenantId = Arc081Pg.Agency, Title = $"عنصر {reference}", ReferenceNumber = reference, CreatedAt = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc) };
        change?.Invoke(item);
        return item;
    }

    [SkippableFact]
    public async Task The_state_the_text_the_days_and_the_order()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await Arc081Pg.DatabaseAsync<ArchiveDbContext>(fixture, "search", o => new ArchiveDbContext(o));
        await using var db = Arc081Pg.Archive(app);
        var now = DateTime.UtcNow;
        LoanRecord Loan(bool back) => new() { TenantId = Arc081Pg.Agency, Borrower = "قسم", LoanDate = now, DueDate = now.AddDays(3), ReturnedDate = back ? now : null };
        var midnight = HrLocalTime.ToUtc(new DateTime(2027, 6, 2, 0, 0, 0), HrLocalTime.Zone);
        db.ArchiveItems.AddRange(
            Item("KEPT", i => i.LoanRecords.Add(Loan(back: true))),
            Item("LOANED", i => i.LoanRecords.Add(Loan(back: false))),
            Item("ASKED", i => { i.DisposeRequestedAt = now; i.LoanRecords.Add(Loan(back: false)); }),
            Item("WITHDRAWN", i => { i.DisposeRequestedAt = now; i.IsDisposeCancelled = true; }),
            Item("HELD", i => { i.IsOnLegalHold = true; i.DisposeRequestedAt = now; }),
            Item("GONE", i => { i.DisposeRequestedAt = now; i.DisposeApprovedAt = now; i.IsOnLegalHold = true; }),
            Item("50%_A\\B", i => { i.SourceType = HireSource; i.SourceId = Guid.NewGuid(); }),
            Item("50XYA-B"),
            Item("LAST-MINUTE", i => i.CreatedAt = midnight.AddSeconds(-1)),
            Item("FIRST-MINUTE", i => i.CreatedAt = midnight));
        await db.SaveChangesAsync();

        async Task<string[]> FindAsync(ArchiveItemFilter filter) => await db.ArchiveItems.Matching(filter).Select(i => i.ReferenceNumber).Order().ToArrayAsync();

        var states = await db.ArchiveItems.Rows().ToDictionaryAsync(r => r.ReferenceNumber, r => r.State);
        Assert.Equal(
            (ArchiveItemState.Kept, ArchiveItemState.OnLoan, ArchiveItemState.DisposalRequested, ArchiveItemState.Kept, ArchiveItemState.OnLegalHold, ArchiveItemState.Disposed),
            (states["KEPT"], states["LOANED"], states["ASKED"], states["WITHDRAWN"], states["HELD"], states["GONE"]));
        foreach (var state in Enum.GetValues<ArchiveItemState>())
            Assert.Equal(states.Where(s => s.Value == state).Select(s => s.Key).Order(StringComparer.Ordinal), (await FindAsync(new() { State = state })).Order(StringComparer.Ordinal));

        // %, _ and \ are what the person typed.
        Assert.Equal(["50%_A\\B"], await FindAsync(new() { SearchTerm = "50%_" }));
        Assert.Equal(["50%_A\\B"], await FindAsync(new() { SearchTerm = "a\\b" }));
        Assert.Equal(["50%_A\\B"], await FindAsync(new() { SourceType = HireSource }));
        Assert.Equal(9, (await FindAsync(new() { SourceType = ArchiveItemFilter.ManualSource })).Length);

        // Midnight is the user's: the second of June starts at his clock's midnight, not at UTC's.
        Assert.Equal(["LAST-MINUTE"], await FindAsync(new() { From = new DateOnly(2027, 6, 1), To = new DateOnly(2027, 6, 1) }));
        Assert.Equal(["FIRST-MINUTE"], await FindAsync(new() { From = new DateOnly(2027, 6, 2) }));

        // Eight items were archived at one moment: the pages hold each once.
        var filter = new ArchiveItemFilter { To = new DateOnly(2027, 1, 2) };
        var seen = new List<string>();
        for (var skip = 0; skip < 8; skip += 3)
            seen.AddRange(await db.ArchiveItems.Matching(filter).NewestFirst().Rows().Skip(skip).Take(3).Select(r => r.ReferenceNumber).ToListAsync());
        Assert.Equal(8, seen.Distinct().Count());
        Assert.Equal(8, seen.Count);
    }

    private const string HireSource = HRManagement.SharedKernel.Archiving.ArchiveSourceCodes.Hire;
}
