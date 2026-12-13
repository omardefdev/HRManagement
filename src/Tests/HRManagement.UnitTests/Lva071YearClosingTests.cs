using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-71 (P-6, D-71-3): the year's closing by the policy's <c>CarryOverMaxDays</c> — empty: nothing written and the old year as it is;
/// 0: what remains expires; n: up to n days carried into the new year (a line out, a line in) and the rest expires; no new-year balance:
/// everything left expires. A second closing writes nothing more, and every balance equals its lines.
/// </summary>
public sealed class Lva071YearClosingTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ContractsDbContext _db;
    private readonly ContractsRepository _repository;

    public Lva071YearClosingTests()
    {
        _connection.Open();
        _db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _repository = new ContractsRepository(_db);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task PolicyAsync(int? carryOver)
    {
        _db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true, CarryOverMaxDays = carryOver });
        await _db.SaveChangesAsync();
    }

    private async Task<Guid> BalanceAsync(Guid employee, int year, int entitlement, int used)
    {
        var balance = await LeaveBalanceLedger.CreateAsync(_repository, new LeaveBalanceOpening(employee, LeaveType.Annual, year, entitlement),
            LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, $"test-{year}"), CancellationToken.None, usedDays: used);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return balance.Id;
    }

    private async Task<(int Total, int Used, int Lines)> ReadAsync(Guid id)
    {
        var b = await _db.LeaveBalances.AsNoTracking().SingleAsync(x => x.Id == id);
        var lines = await _db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == id).ToListAsync();
        Assert.Equal(b.TotalEntitlement, lines.Where(l => l.Side == LeaveBalanceSide.Entitlement).Sum(l => l.Days));
        Assert.Equal(b.Used, lines.Where(l => l.Side == LeaveBalanceSide.Used).Sum(l => l.Days));
        return (b.TotalEntitlement, b.Used, lines.Count);
    }

    private LeaveYearClosingService Service => new(_repository, TimeProvider.System);

    [Fact]
    public async Task An_empty_value_writes_nothing_and_the_old_year_stays_as_it_is()
    {
        await PolicyAsync(null);
        var employee = Guid.NewGuid();
        var old = await BalanceAsync(employee, 2026, 30, 18);
        var next = await BalanceAsync(employee, 2027, 30, 0);

        var result = await Service.CloseYearAsync(2026, null, CancellationToken.None);

        Assert.Equal(LeaveYearClosingService.NoValueNote, result.Note);
        Assert.Null(result.RunId);
        Assert.Equal((30, 18, 2), await ReadAsync(old));
        Assert.Equal((30, 0, 1), await ReadAsync(next));
        Assert.Equal(0, await _db.LeaveBalanceEntries.CountAsync(e => e.Kind == LeaveBalanceEntryKind.CarryOver || e.Kind == LeaveBalanceEntryKind.Expiry));
        Assert.Equal(0, await _db.LeaveYearRuns.CountAsync());
    }

    [Fact]
    public async Task A_value_carries_up_to_it_into_the_new_year_and_the_rest_expires_once()
    {
        await PolicyAsync(5);
        var employee = Guid.NewGuid();
        var old = await BalanceAsync(employee, 2026, 30, 18);
        var next = await BalanceAsync(employee, 2027, 30, 0);

        var result = await Service.CloseYearAsync(2026, null, CancellationToken.None);
        Assert.Equal((1, 5, 7), (result.Closed, result.CarriedDays, result.ExpiredDays));
        // The old year: 30 − 5 carried − 7 expired = 18 = its used days; the new year: 30 + 5.
        Assert.Equal((18, 18, 4), await ReadAsync(old));
        Assert.Equal((35, 0, 2), await ReadAsync(next));
        var run = await _db.LeaveYearRuns.AsNoTracking().SingleAsync();
        Assert.Equal((LeaveYearStep.Closing, LeaveYearRunOutcome.Completed, 2026, 1), (run.Step, run.Outcome, run.Year, run.Made));

        // A second closing (the job runs daily): nothing more.
        var again = await Service.CloseYearAsync(2026, null, CancellationToken.None);
        Assert.Equal(0, again.Closed);
        Assert.Equal((18, 18, 4), await ReadAsync(old));
        Assert.Equal((35, 0, 2), await ReadAsync(next));
    }

    [Fact]
    public async Task Zero_expires_what_remains_and_no_new_year_balance_expires_everything()
    {
        await PolicyAsync(0);
        var stays = Guid.NewGuid();
        var left = Guid.NewGuid();
        var stayOld = await BalanceAsync(stays, 2026, 30, 10);
        var stayNew = await BalanceAsync(stays, 2027, 30, 0);
        var leftOld = await BalanceAsync(left, 2026, 30, 25);

        var result = await Service.CloseYearAsync(2026, null, CancellationToken.None);
        Assert.Equal((2, 0, 25), (result.Closed, result.CarriedDays, result.ExpiredDays));
        Assert.Equal((10, 10, 3), await ReadAsync(stayOld));
        Assert.Equal((30, 0, 1), await ReadAsync(stayNew));
        Assert.Equal((25, 25, 3), await ReadAsync(leftOld));

        // With a carry-over value but no new-year balance (no longer in service): everything left expires too.
        _db.LeavePolicies.RemoveRange(_db.LeavePolicies);
        await _db.SaveChangesAsync();
        await PolicyAsync(10);
        var gone = await BalanceAsync(Guid.NewGuid(), 2026, 30, 5);
        await Service.CloseYearAsync(2026, null, CancellationToken.None);
        Assert.Equal((5, 5, 3), await ReadAsync(gone));
    }
}
