using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-71 (§3, P-7, D-71-4): an adjustment takes two people and a reason, on the server — the reason is not empty; the days are not zero
/// and not beyond the ceiling in either direction; the maker neither approves nor rejects his own; an approval that would take the
/// entitlement below the used days or below zero is refused with the numbers; a decided adjustment is never decided again; the approval
/// writes one Adjustment line, and the balance equals its lines.
/// </summary>
public sealed class Lva071AdjustmentRulesTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ContractsDbContext _db;
    private readonly ContractsRepository _repository;
    private readonly Guid _maker = Guid.NewGuid();
    private readonly Guid _checker = Guid.NewGuid();

    public Lva071AdjustmentRulesTests()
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

    private LeaveAdjustmentService Service(int maxDays = 30) =>
        new(_repository, Options.Create(new LeaveAdjustmentOptions { MaxDays = maxDays }), TimeProvider.System);

    private async Task<Guid> BalanceAsync(int entitlement, int used)
    {
        var balance = await LeaveBalanceLedger.CreateAsync(_repository, new LeaveBalanceOpening(Guid.NewGuid(), LeaveType.Annual, 2027, entitlement),
            LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, "test"), CancellationToken.None, usedDays: used);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return balance.Id;
    }

    private async Task<(int Total, int Used, int AdjustmentLines)> ReadAsync(Guid id)
    {
        _db.ChangeTracker.Clear();
        var b = await _db.LeaveBalances.AsNoTracking().SingleAsync(x => x.Id == id);
        var lines = await _db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == id).ToListAsync();
        Assert.Equal(b.TotalEntitlement, lines.Where(l => l.Side == LeaveBalanceSide.Entitlement).Sum(l => l.Days));
        Assert.Equal(b.Used, lines.Where(l => l.Side == LeaveBalanceSide.Used).Sum(l => l.Days));
        return (b.TotalEntitlement, b.Used, lines.Count(l => l.Kind == LeaveBalanceEntryKind.Adjustment));
    }

    [Theory]
    [InlineData(3, "", LeaveAdjustmentService.ReasonRequired)]
    [InlineData(3, "   ", LeaveAdjustmentService.ReasonRequired)]
    [InlineData(0, "تصحيح", LeaveAdjustmentService.ZeroDays)]
    public async Task A_reason_and_days_are_required(int days, string reason, string expected)
    {
        var balance = await BalanceAsync(30, 0);
        Assert.Equal((null, expected), await Service().RecordAsync(balance, days, reason, _maker, CancellationToken.None));
        Assert.Equal(0, await _db.LeaveBalanceAdjustments.CountAsync());
    }

    [Theory]
    [InlineData(31)]
    [InlineData(-31)]
    public async Task Beyond_the_ceiling_in_either_direction_is_refused(int days)
    {
        var balance = await BalanceAsync(30, 0);
        Assert.Equal((null, LeaveAdjustmentService.BeyondCeiling(30)), await Service().RecordAsync(balance, days, "تصحيح", _maker, CancellationToken.None));
        // The ceiling is a setting: 30 is allowed under it.
        Assert.NotNull((await Service().RecordAsync(balance, 30, "تصحيح", _maker, CancellationToken.None)).Id);
    }

    [Fact]
    public async Task The_maker_cannot_approve_or_reject_his_own_and_another_person_approves_it_once()
    {
        var balance = await BalanceAsync(30, 4);
        var (id, error) = await Service().RecordAsync(balance, 3, "خطأ في الرصيد المنقول", _maker, CancellationToken.None);
        Assert.Null(error);

        Assert.Equal((false, LeaveAdjustmentService.MakerCannotDecide), await Service().ApproveAsync(id!.Value, _maker, CancellationToken.None));
        Assert.Equal((false, LeaveAdjustmentService.MakerCannotDecide), await Service().RejectAsync(id.Value, _maker, null, CancellationToken.None));
        Assert.Equal((30, 4, 0), await ReadAsync(balance));

        Assert.Equal((true, (string?)null), await Service().ApproveAsync(id.Value, _checker, CancellationToken.None));
        Assert.Equal((33, 4, 1), await ReadAsync(balance));
        var line = await _db.LeaveBalanceEntries.AsNoTracking().SingleAsync(e => e.Kind == LeaveBalanceEntryKind.Adjustment);
        Assert.Equal((3, LeaveBalanceEntrySource.Adjustment, id.Value.ToString("D"), (Guid?)_checker), (line.Days, line.Source, line.SourceRef, line.ActorId));
        var adjustment = await _db.LeaveBalanceAdjustments.AsNoTracking().SingleAsync();
        Assert.Equal((LeaveAdjustmentState.Approved, (Guid?)_checker), (adjustment.State, adjustment.DeciderId));

        // Decided once: never again, by anyone.
        Assert.Equal((false, LeaveAdjustmentService.AlreadyDecided), await Service().ApproveAsync(id.Value, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal((false, LeaveAdjustmentService.AlreadyDecided), await Service().RejectAsync(id.Value, Guid.NewGuid(), "متأخر", CancellationToken.None));
        Assert.Equal((33, 4, 1), await ReadAsync(balance));
    }

    [Fact]
    public async Task An_approval_below_the_used_days_is_refused_with_the_numbers_and_nothing_moves()
    {
        var balance = await BalanceAsync(30, 15);
        var (id, _) = await Service().RecordAsync(balance, -20, "تصحيح زائد", _maker, CancellationToken.None);

        var refused = await Service().ApproveAsync(id!.Value, _checker, CancellationToken.None);

        Assert.Equal((false, LeaveAdjustmentService.BelowUsed(30, 15, -20)), refused);
        Assert.Contains("10", refused.Error!, StringComparison.Ordinal);
        Assert.Equal((30, 15, 0), await ReadAsync(balance));
        Assert.Equal(LeaveAdjustmentState.Pending, (await _db.LeaveBalanceAdjustments.AsNoTracking().SingleAsync()).State);
    }

    [Fact]
    public async Task A_rejection_moves_nothing_and_a_lowered_ceiling_refuses_an_older_adjustment()
    {
        var balance = await BalanceAsync(30, 0);
        var (rejected, _) = await Service().RecordAsync(balance, -5, "تصحيح", _maker, CancellationToken.None);
        Assert.Equal((true, (string?)null), await Service().RejectAsync(rejected!.Value, _checker, "لا مستند", CancellationToken.None));
        Assert.Equal((30, 0, 0), await ReadAsync(balance));

        var (big, _) = await Service().RecordAsync(balance, 20, "تصحيح", _maker, CancellationToken.None);
        Assert.Equal((false, LeaveAdjustmentService.BeyondCeiling(10)), await Service(maxDays: 10).ApproveAsync(big!.Value, _checker, CancellationToken.None));
        Assert.Equal((30, 0, 0), await ReadAsync(balance));
    }
}
