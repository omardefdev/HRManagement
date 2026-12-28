using Microsoft.EntityFrameworkCore;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.Services;

/// <summary>PLAN-81 (P-10): one way a loan is made, for the item's page and the general form; refused under a legal hold in both.</summary>
public sealed class ArchiveLoans(ArchiveDbContext db)
{
    public const string UnderHoldMessage = "العنصر تحت حجز قانوني: لا يُعار.";
    public const string BorrowerRequiredMessage = "المستعير مطلوب.";
    public const string DatesMessage = "تاريخ الاستحقاق لا يسبق تاريخ الإعارة.";

    public async Task<(LoanRecord? Loan, ArchiveFormRefusal? Refusal)> LendAsync(
        Guid archiveItemId, string? borrower, DateTime loanDate, DateTime dueDate, CancellationToken ct)
    {
        var onHold = await db.ArchiveItems.Where(i => i.Id == archiveItemId).Select(i => (bool?)i.IsOnLegalHold).FirstOrDefaultAsync(ct);
        if (onHold is null)
            return (null, new ArchiveFormRefusal(nameof(LoanRecord.ArchiveItemId), "عنصر الأرشيف مطلوب."));
        if (onHold.Value)
            return (null, new ArchiveFormRefusal(nameof(LoanRecord.ArchiveItemId), UnderHoldMessage));
        if (string.IsNullOrWhiteSpace(borrower))
            return (null, new ArchiveFormRefusal(nameof(LoanRecord.Borrower), BorrowerRequiredMessage));
        if (DatesRefusal(loanDate, dueDate) is { } refusal)
            return (null, refusal);

        var loan = new LoanRecord
        {
            ArchiveItemId = archiveItemId,
            Borrower = borrower.Trim(),
            LoanDate = loanDate,
            DueDate = dueDate,
            Status = LoanStatus.OnLoan
        };
        db.LoanRecords.Add(loan);
        await db.SaveChangesAsync(ct);
        return (loan, null);
    }

    /// <summary>The loan's own facts; its item never changes. The state follows the dates: returned, late, or on loan.</summary>
    public async Task<ArchiveFormRefusal?> EditAsync(
        LoanRecord loan, string borrower, DateTime loanDate, DateTime dueDate, DateTime? returnedDate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(loan);
        if (DatesRefusal(loanDate, dueDate) is { } refusal)
            return refusal;
        if (returnedDate < loanDate)
            return new ArchiveFormRefusal(nameof(LoanRecord.ReturnedDate), "تاريخ الإعادة لا يسبق تاريخ الإعارة.");

        loan.Borrower = borrower.Trim();
        loan.LoanDate = loanDate;
        loan.DueDate = dueDate;
        loan.ReturnedDate = returnedDate;
        loan.Status = returnedDate is not null ? LoanStatus.Returned
            : ArchiveRetentionRules.IsOverdue(loan) ? LoanStatus.Overdue
            : LoanStatus.OnLoan;
        await db.SaveChangesAsync(ct);
        return null;
    }

    private static ArchiveFormRefusal? DatesRefusal(DateTime loanDate, DateTime dueDate) =>
        loanDate == default || dueDate == default || dueDate < loanDate ? new ArchiveFormRefusal(nameof(LoanRecord.DueDate), DatesMessage) : null;
}
