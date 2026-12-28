using System.Linq.Expressions;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.SharedKernel.Archiving;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Infrastructure.Services;

/// <summary>PLAN-81 (P-9): the page's three views.</summary>
public enum ArchiveWaitingView
{
    /// <summary>Complete for more than a day with no answer: the default.</summary>
    Late = 0,

    /// <summary>Everything complete with no answer.</summary>
    All = 1,

    /// <summary>«مؤرشف» since before the archive's answer was asked for: its item may be there or not.</summary>
    Old = 2
}

/// <summary>A row of the page: what waits, since when, and the kind the archive knows it by.</summary>
public sealed record ArchiveWaitingRow(Guid TransactionId, Guid EmployeeId, string SourceType, DateTime? CompletedAt)
{
    public string KindAr => SourceType switch
    {
        ArchiveSourceCodes.Hire => "تعيين",
        ArchiveSourceCodes.Separation => "إنهاء خدمة",
        ArchiveSourceCodes.LeaveApproval => "إجازة",
        _ => "سلفة"
    };
}

/// <summary>
/// PLAN-81 (P-9, G-ARC-01): the transactions whose work is done and whose record the archive has not confirmed — each with its source: a hire whose
/// saga ended, a separation whose record is complete, a leave or an advance that was approved, cancelled since or not. A transaction that says
/// it is complete with no such source (a seed's row, one moved by hand) is counted and not listed: there is nothing to archive.
/// </summary>
public sealed class ArchiveWaitingTransactions(ContractsDbContext db, IEventPublisher publisher, TimeProvider clock)
{
    public static readonly TimeSpan LateAfter = TimeSpan.FromDays(1);

    public const string NotWaitingMessage = "لا تنتظر هذه المعاملة جواب الأرشيف، أو لا سجل مكتملاً وراءها. حدّث الصفحة.";

    public const string ResentHistoryNote = "أُعيد إرسال المعاملة إلى الأرشيف";

    /// <summary>The waiting transactions of a view, unordered; the caller narrows them to its scope.</summary>
    public IQueryable<ServiceTransaction> Query(ArchiveWaitingView view)
    {
        var unanswered = Unanswered(view == ArchiveWaitingView.Old ? ServiceTransactionState.Archived : ServiceTransactionState.Completed).Where(HasSource());
        if (view != ArchiveWaitingView.Late)
            return unanswered;
        var before = clock.GetUtcNow().UtcDateTime - LateAfter;
        return unanswered.Where(t => t.CompletedAt < before);
    }

    /// <summary>What says «مكتمل» with nothing behind it to archive.</summary>
    public IQueryable<ServiceTransaction> WithoutSource()
    {
        var withSource = Unanswered(ServiceTransactionState.Completed).Where(HasSource()).Select(t => t.Id);
        // A hire whose saga still runs says «مكتمل» too: it is neither waiting nor sourceless.
        return Unanswered(ServiceTransactionState.Completed)
            .Where(t => !withSource.Contains(t.Id) && !db.HireCaseSagaStates.Any(s => s.ServiceTransactionId == t.Id));
    }

    public IQueryable<ArchiveWaitingRow> Rows(IQueryable<ServiceTransaction> transactions) =>
        transactions.Select(t => new ArchiveWaitingRow(
            t.Id,
            t.EmployeeId,
            t.TransactionType == ServiceTransactionType.Appointment ? ArchiveSourceCodes.Hire
            : t.TransactionType == ServiceTransactionType.Separation ? ArchiveSourceCodes.Separation
            : db.AdvanceRequests.Any(a => a.ServiceTransactionId == t.Id) ? ArchiveSourceCodes.AdvanceApproval
            : ArchiveSourceCodes.LeaveApproval,
            t.CompletedAt));

    /// <summary>
    /// «إعادة الإرسال إلى الأرشيف»: the transaction and its source are read again now, and the request goes out with a row in the transaction's
    /// history that names who asked. Answers the refusal, or null.
    /// </summary>
    public async Task<string?> ResendAsync(Guid transactionId, Guid? byUserId, CancellationToken ct)
    {
        var tx = await db.ServiceTransactions
            .Where(t => t.ArchiveReference == null && (t.State == ServiceTransactionState.Completed || t.State == ServiceTransactionState.Archived))
            .Where(HasSource())
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct);
        if (tx is null)
            return NotWaitingMessage;

        var (sourceType, sourceId, endedAt) = await SourceAsync(tx, ct);
        await publisher.PublishArchiveTransactionRequestedAsync(tx.Id, tx.EmployeeId, sourceType, sourceId, endedAt ?? tx.CompletedAt ?? tx.UpdatedAt, ct);
        db.ServiceTransactionStateHistories.Add(new ServiceTransactionStateHistory
        {
            TransactionId = tx.Id,
            FromState = tx.State,
            ToState = tx.State,
            ChangedBy = byUserId,
            Reason = ResentHistoryNote
        });
        await db.SaveChangesAsync(ct);
        return null;
    }

    private IQueryable<ServiceTransaction> Unanswered(ServiceTransactionState state) =>
        db.ServiceTransactions.AsNoTracking().Where(t => t.State == state
            && t.ArchiveReference == null
            && (t.TransactionType == ServiceTransactionType.Appointment
                || t.TransactionType == ServiceTransactionType.Separation
                || t.TransactionType == ServiceTransactionType.LeaveAdvance));

    /// <summary>
    /// The record behind the transaction, complete. A leave approved and then cancelled is a source: its approval is a record the archive keeps.
    /// One refused, still waiting, or withdrawn by a separation before anyone approved it is none — whatever a person moved its transaction to.
    /// </summary>
    private Expression<Func<ServiceTransaction, bool>> HasSource() => t =>
        (t.TransactionType == ServiceTransactionType.Appointment
            && db.HireCaseSagaStates.Any(s => s.ServiceTransactionId == t.Id && s.CurrentState == "Completed"))
        || (t.TransactionType == ServiceTransactionType.Separation
            && db.SeparationRecords.Any(r => r.Id == t.SeparationRecordId && r.Status == SeparationStatus.Completed))
        || (t.TransactionType == ServiceTransactionType.LeaveAdvance
            && (db.LeaveRequests.Any(l => l.ServiceTransactionId == t.Id && l.Status != ApprovalStatus.Pending && l.Status != ApprovalStatus.Rejected
                    && l.StatusBeforeSeparation != ApprovalStatus.Pending)
                || db.AdvanceRequests.Any(a => a.ServiceTransactionId == t.Id && a.Status != ApprovalStatus.Pending && a.Status != ApprovalStatus.Rejected
                    && a.CancelledBySeparationId == null)));

    private async Task<(string Type, Guid Id, DateTime? EndedAt)> SourceAsync(ServiceTransaction tx, CancellationToken ct)
    {
        switch (tx.TransactionType)
        {
            case ServiceTransactionType.Appointment:
                return (ArchiveSourceCodes.Hire, tx.Id, null);
            case ServiceTransactionType.Separation:
                var record = await db.SeparationRecords.AsNoTracking().SingleAsync(r => r.Id == tx.SeparationRecordId, ct);
                return (ArchiveSourceCodes.Separation, record.Id, record.CompletedAt);
            default:
                var advance = await db.AdvanceRequests.AsNoTracking().Where(a => a.ServiceTransactionId == tx.Id).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct);
                return advance is { } advanceId
                    ? (ArchiveSourceCodes.AdvanceApproval, advanceId, null)
                    : (ArchiveSourceCodes.LeaveApproval, await db.LeaveRequests.AsNoTracking().Where(l => l.ServiceTransactionId == tx.Id).Select(l => l.Id).FirstAsync(ct), null);
        }
    }
}
