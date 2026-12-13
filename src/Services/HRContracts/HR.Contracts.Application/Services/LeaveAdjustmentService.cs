using System.Globalization;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Application.Services;

/// <summary>PLAN-71 (D-71-4): the adjustments' ceiling (<c>Leave:Adjustments:MaxDays</c>, 30 days in either direction).</summary>
public sealed class LeaveAdjustmentOptions
{
    public const string SectionName = "Leave:Adjustments";

    public int MaxDays { get; set; } = 30;
}

/// <summary>
/// PLAN-71 (§3, P-7, D-71-4): a balance is corrected by two people. The rules hold on the server, whatever channel calls them:
/// <list type="bullet">
/// <item>the reason is not empty; the days are not zero and not beyond <see cref="LeaveAdjustmentOptions.MaxDays"/> in either direction;</item>
/// <item>the approver (or the one who rejects) is not the maker;</item>
/// <item>an approval that would take the entitlement below the used days, or below zero, is refused with the numbers;</item>
/// <item>a decided adjustment cannot be decided again — the decision is a claim by row count (Pending → Approved or Rejected);</item>
/// <item>the approval writes one <c>Adjustment</c> line through the ledger in the same transaction as its claim.</item>
/// </list>
/// </summary>
public sealed class LeaveAdjustmentService(IContractsRepository repository, IOptions<LeaveAdjustmentOptions> options, TimeProvider clock)
{
    public const string ReasonRequired = "سبب التعديل مطلوب.";
    public const string ZeroDays = "عدد أيام التعديل لا يكون صفراً.";
    public const string MakerCannotDecide = "لا يبتّ في التعديل من سجّله؛ يعتمده أو يرفضه موظف آخر.";
    public const string AlreadyDecided = "تم البتّ في هذا التعديل من قبل.";
    public const string BalanceNotFound = "الرصيد غير موجود.";

    public static string BeyondCeiling(int max) =>
        string.Create(CultureInfo.InvariantCulture, $"لا يتجاوز التعديل الواحد {max} يوماً زيادةً أو نقصاً.");

    public static string BelowUsed(int entitlement, int used, int days) =>
        string.Create(CultureInfo.InvariantCulture,
            $"التعديل يجعل الاستحقاق {entitlement + days} يوماً، وهو أقل من المستخدم ({used} يوماً) أو من الصفر؛ لا يُعتمد.");

    private string? CheckDaysAndReason(int days, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return ReasonRequired;
        if (days == 0)
            return ZeroDays;
        var max = Math.Max(0, options.Value.MaxDays);
        return Math.Abs(days) > max ? BeyondCeiling(max) : null;
    }

    /// <summary>Records an adjustment (Pending). The caller has checked the balance's employee is in its scope.</summary>
    public async Task<(Guid? Id, string? Error)> RecordAsync(Guid balanceId, int days, string? reason, Guid makerId, CancellationToken ct)
    {
        var error = CheckDaysAndReason(days, reason);
        if (error is not null)
            return (null, error);
        var balance = await repository.LeaveBalances.AsNoTracking().FirstOrDefaultAsync(b => b.Id == balanceId, ct);
        if (balance is null)
            return (null, BalanceNotFound);

        var adjustment = new LeaveBalanceAdjustment
        {
            LeaveBalanceId = balance.Id,
            EmployeeId = balance.EmployeeId,
            LeaveType = balance.LeaveType,
            Year = balance.Year,
            Days = days,
            Reason = reason!.Trim() is { Length: > LeaveBalanceAdjustment.ReasonMaxLength } longReason
                ? longReason[..LeaveBalanceAdjustment.ReasonMaxLength]
                : reason.Trim(),
            MakerId = makerId,
            State = LeaveAdjustmentState.Pending
        };
        await repository.AddAsync(adjustment, ct);
        await repository.SaveChangesAsync(ct);
        return (adjustment.Id, null);
    }

    /// <summary>Approves an adjustment: its claim and its ledger line in one transaction, or nothing.</summary>
    public Task<(bool Success, string? Error)> ApproveAsync(Guid adjustmentId, Guid approverId, CancellationToken ct) =>
        DecideAsync(adjustmentId, approverId, approve: true, note: null, ct);

    /// <summary>Rejects an adjustment (nothing moves). A rejection is a decision too: not its maker's.</summary>
    public Task<(bool Success, string? Error)> RejectAsync(Guid adjustmentId, Guid deciderId, string? note, CancellationToken ct) =>
        DecideAsync(adjustmentId, deciderId, approve: false, note, ct);

    private async Task<(bool Success, string? Error)> DecideAsync(Guid adjustmentId, Guid deciderId, bool approve, string? note, CancellationToken ct)
    {
        try
        {
            return await repository.ExecuteAtomicAsync(async token =>
            {
                var adjustment = await repository.LeaveBalanceAdjustments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == adjustmentId, token);
                if (adjustment is null)
                    return (false, (string?)null);
                if (adjustment.MakerId == deciderId)
                    return (false, MakerCannotDecide);
                if (adjustment.State != LeaveAdjustmentState.Pending)
                    return (false, AlreadyDecided);

                if (approve)
                {
                    // The ceiling and the reason are checked again: the setting may have changed since it was recorded.
                    var error = CheckDaysAndReason(adjustment.Days, adjustment.Reason);
                    if (error is not null)
                        return (false, error);
                    var balance = await repository.LeaveBalances.AsNoTracking().FirstOrDefaultAsync(b => b.Id == adjustment.LeaveBalanceId, token);
                    if (balance is null)
                        return (false, BalanceNotFound);
                    if (balance.TotalEntitlement + adjustment.Days < 0 || balance.TotalEntitlement + adjustment.Days < balance.Used)
                        return (false, BelowUsed(balance.TotalEntitlement, balance.Used, adjustment.Days));
                }

                var now = clock.GetUtcNow().UtcDateTime;
                var target = approve ? LeaveAdjustmentState.Approved : LeaveAdjustmentState.Rejected;
                var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim() is { Length: > LeaveBalanceAdjustment.ReasonMaxLength } n
                    ? n[..LeaveBalanceAdjustment.ReasonMaxLength] : note.Trim();
                var claimed = await repository.LeaveBalanceAdjustments
                    .Where(a => a.Id == adjustmentId && a.State == LeaveAdjustmentState.Pending && a.MakerId != deciderId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(a => a.State, target)
                        .SetProperty(a => a.DeciderId, deciderId)
                        .SetProperty(a => a.DecidedAt, now)
                        .SetProperty(a => a.DecisionNote, trimmedNote)
                        .SetProperty(a => a.UpdatedAt, now), token);
                if (claimed == 0)
                    return (false, AlreadyDecided);

                if (approve && !await LeaveBalanceLedger.TryMoveEntitlementAsync(repository, adjustment.LeaveBalanceId, adjustment.Days,
                        LeaveBalanceEntryKind.Adjustment,
                        new LeaveBalanceMovement(LeaveBalanceEntrySource.Adjustment, adjustment.Id.ToString("D"), deciderId, adjustment.Reason), token))
                {
                    // The balance moved since it was read (an approval beside this one): nothing of this decision is kept.
                    throw new LeaveAdjustmentRefusedException(AlreadyDecided);
                }

                return (true, (string?)null);
            }, ct);
        }
        catch (LeaveAdjustmentRefusedException)
        {
            var balance = await repository.LeaveBalanceAdjustments.AsNoTracking().Where(a => a.Id == adjustmentId)
                .Join(repository.LeaveBalances.AsNoTracking(), a => a.LeaveBalanceId, b => b.Id, (a, b) => new { b.TotalEntitlement, b.Used, a.Days })
                .FirstOrDefaultAsync(ct);
            return (false, balance is null ? AlreadyDecided : BelowUsed(balance.TotalEntitlement, balance.Used, balance.Days));
        }
    }
}

/// <summary>An approval whose ledger move was refused after its claim: thrown so the transaction rolls the claim back.</summary>
public sealed class LeaveAdjustmentRefusedException(string message) : Exception(message);
