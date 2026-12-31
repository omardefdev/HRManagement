using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Privacy;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Localization;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.BankAccounts;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Data;
using Columns = HRManagement.Documents.Excel.AgencySheets.BankConfirmation;

namespace Payroll.Infrastructure.Imports;

/// <summary>
/// PLAN-82 (P-7): the bank's word on the accounts that wait for it, from one file under one letter. Each account it confirms is verified by the
/// body of the verification page, with every rule that has: whoever confirms the file is the second person of each account, so an account he
/// registered himself is refused, row by row.
/// </summary>
public sealed class BankFileImport(
    PayrollDbContext db, ImportBatches batches, BankAccountRules accounts, IPayrollCalendar calendar, IPiiFieldEncryptionService protection)
{
    public const int RowsPerStep = 200;

    public const string NoKnownSheet = "لا يحوي الملف ورقة «تأكيد المصرف». نزّل القالب واملأه ثم ارفعه.";
    public const string NoRows = "لا يحوي الملف أي سطر في «تأكيد المصرف».";
    public const string NotInList = "القيمة «نعم» أو «لا».";
    public const string NotConfirmed = "لم يؤكّده المصرف: يبقى بانتظار التحقق.";
    public const string DeniedInForce = "نفى المصرف حساباً نافذاً: راجعه في صفحة حسابات الموظف.";
    public const string NotHere = "لا حساب بهذا الرقم بانتظار التحقق.";
    public const string SeveralHere = "بهذا الرقم أكثر من حساب بانتظار التحقق: افتح كلاً منها وتحقق منه في صفحته.";
    public const string OtherHolder = "اسم صاحب الحساب عند المصرف غير الاسم المسجَّل.";

    public static string NumberTwice(int first) => $"رقم الحساب مكرّر: ورد في السطر {first}.";

    public async Task<ImportUpload> UploadAsync(ImportFile file, ExcelReadResult workbook, string? reference, ImportActor? uploader, CancellationToken ct)
    {
        var letter = reference?.Trim();
        if (string.IsNullOrEmpty(letter))
            return new ImportUpload(null, BankAccountMessages.ReferenceRequired);
        if (letter.Length > EmployeeBankAccount.ReferenceMaxLength)
            return new ImportUpload(null, BankAccountMessages.ReferenceTooLong);
        if (workbook.Refusal is { } refusal)
            return new ImportUpload(null, refusal);
        if (workbook.Sheet(Columns.Sheet) is not { } sheet)
            return new ImportUpload(null, NoKnownSheet);

        var rows = sheet.Rows.Select(line => new ImportRow
        {
            Part = ImportRowPart.BankConfirmation,
            Number = line.Number,
            KeyShown = EmployeeBankAccount.Mask(BankAccountNumberValidator.Normalize(line[Columns.AccountNumber])) is { Length: > 0 and <= 64 } shown ? shown : null,
            Content = protection.Protect(line.ToContent().ToJson())
        }).ToList();
        return rows.Count == 0
            ? new ImportUpload(null, NoRows)
            : await batches.UploadAsync(ImportBatchKind.BankConfirmation, file, workbook.Notes, letter, uploader, rows, ct);
    }

    /// <summary>One step of the batch, as its state asks. Nothing for a batch that ended, waits for a person, or is held by a sentence.</summary>
    public Task RunStepAsync(Guid batchId, CancellationToken ct) => OutboxUnitOfWork.ExecuteAsync(db, async token =>
    {
        if (await batches.HoldAsync(batchId, token) is not { IsMoving: true } batch)
            return;
        using var actingFor = ActingUserScope.Begin(batch.AppliedBy ?? batch.UploadedBy);
        if (batch.Status == ImportBatchStatus.Checking)
        {
            await CheckAsync(batch, token);
        }
        else if (await ApplyAsync(batch, token))
        {
            batch.LastMovedAt = DateTime.UtcNow;
            await batches.RequestStepAsync(batch.Id, token);
        }
        else
        {
            await batches.EndAsync(batch, ImportBatchStatus.Applied, cancelledBy: null, token);
        }
    }, ct);

    /// <summary>How many accounts wait for the bank and are not named in the file. None is said of a batch that ended: its numbers are gone.</summary>
    public async Task<int> CountNotInFileAsync(Guid batchId, CancellationToken ct)
    {
        var rows = await batches.Rows.AsNoTracking().Where(r => r.BatchId == batchId && r.Content != null).ToListAsync(ct);
        var numbers = rows.Select(r => Number(Content(r))).Distinct().ToList();
        return await db.EmployeeBankAccounts.CountAsync(a => a.Status == BankAccountStatus.PendingVerification && !numbers.Contains(a.AccountNumber), ct);
    }

    private async Task CheckAsync(ImportBatch batch, CancellationToken ct)
    {
        var rows = await batches.Rows.Where(r => r.BatchId == batch.Id).OrderBy(r => r.Number).ToListAsync(ct);
        var contents = rows.ToDictionary(r => r.Id, Content);
        var open = await OpenAsync(contents.Values, ct);
        var first = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var number = Number(contents[row.Id]);
            if (number.Length > 0 && !first.TryAdd(number, row.Number))
                row.Conclude(ImportRowResult.Refused, [Note(Columns.AccountNumber, NumberTwice(first[number]))]);
            else
                Judge(row, contents[row.Id], open[number], batch.Reference, batch.UploadedBy);
        }

        batch.LastMovedAt = DateTime.UtcNow;
        if (rows.Any(r => r.Result == ImportRowResult.New))
            batch.Status = ImportBatchStatus.Ready;
        else
            await batches.EndAsync(batch, ImportBatchStatus.Rejected, cancelledBy: null, ct);
    }

    private async Task<bool> ApplyAsync(ImportBatch batch, CancellationToken ct)
    {
        var rows = await batches.Rows.Where(r => r.BatchId == batch.Id && r.Result == ImportRowResult.New)
            .OrderBy(r => r.Number).Take(RowsPerStep).ToListAsync(ct);
        if (rows.Count == 0)
            return false;

        var verifier = batch.AppliedBy!.Value;
        var contents = rows.ToDictionary(r => r.Id, Content);
        var open = await OpenAsync(contents.Values, ct);
        foreach (var row in rows)
        {
            if (Judge(row, contents[row.Id], open[Number(contents[row.Id])], batch.Reference, verifier) is not { } account)
                continue;
            var verified = await accounts.VerifyAsync(account, batch.Reference, verifier, calendar.UtcNow, ct);
            row.Conclude(verified.Success ? ImportRowResult.Made : ImportRowResult.Refused,
                verified.Success ? null : [Note(Columns.AccountNumber, verified.Error!)]);
            row.MadeId = verified.Success ? account.Id : null;
        }

        return true;
    }

    /// <summary>The account a row verifies when nothing refuses it; what refuses it otherwise stands in the row.</summary>
    private static EmployeeBankAccount? Judge(
        ImportRow row, ImportRowContent content, IEnumerable<EmployeeBankAccount> withNumber, string? reference, Guid verifier)
    {
        var numbered = withNumber.ToList();
        var waiting = numbered.Where(a => a.Status == BankAccountStatus.PendingVerification).ToList();
        row.SubjectId = waiting is [var only] ? only.EmployeeId : null;
        var refusals = content.Faults.ToList();
        var confirmed = content[Columns.Confirmed];
        if (confirmed is not (null or AgencySheets.Yes or AgencySheets.No))
            refusals.Add(Note(Columns.Confirmed, NotInList));
        if (refusals.Count == 0 && waiting.Count == 0 && numbered.Count > 0)
        {
            // It is in force already: a file sent twice changes nothing, and a denial is for a person to look at.
            if (confirmed == AgencySheets.Yes)
                row.Conclude(ImportRowResult.Existing);
            else
                row.Conclude(ImportRowResult.Refused, [Note(Columns.Confirmed, DeniedInForce)]);
            return null;
        }

        if (refusals.Count == 0 && confirmed == AgencySheets.No)
            refusals.Add(Note(Columns.Confirmed, NotConfirmed));
        if (content[Columns.AccountNumber] is not null && waiting.Count != 1)
            refusals.Add(Note(Columns.AccountNumber, waiting.Count == 0 ? NotHere : SeveralHere));
        if (waiting is [var account])
        {
            if (content[Columns.HolderName] is { } holder && !string.IsNullOrWhiteSpace(account.HolderNameAr)
                && !ArabicTextNormalizer.AreEquivalent(holder, account.HolderNameAr))
                refusals.Add(Note(Columns.HolderName, OtherHolder));
            if (BankAccountRules.VerificationRefusal(account, reference, verifier) is { } refusal)
                refusals.Add(Note(Columns.AccountNumber, refusal.Error!));
        }

        row.Conclude(refusals.Count == 0 ? ImportRowResult.New : ImportRowResult.Refused, refusals);
        return refusals.Count == 0 ? waiting[0] : null;
    }

    /// <summary>The open accounts the rows name, by their whole number.</summary>
    private async Task<ILookup<string, EmployeeBankAccount>> OpenAsync(IEnumerable<ImportRowContent> contents, CancellationToken ct)
    {
        var numbers = contents.Select(Number).Where(n => n.Length > 0).Distinct().ToList();
        return (await db.EmployeeBankAccounts
                .Where(a => (a.Status == BankAccountStatus.PendingVerification || a.Status == BankAccountStatus.Active) && numbers.Contains(a.AccountNumber))
                .ToListAsync(ct))
            .ToLookup(a => a.AccountNumber, StringComparer.Ordinal);
    }

    private static string Number(ImportRowContent content) => BankAccountNumberValidator.Normalize(content[Columns.AccountNumber]);

    private static ImportRowNote Note(string column, string text) => new(Columns.Sheet.Column(column).Heading, text);

    private ImportRowContent Content(ImportRow row) => ImportRowContent.FromJson(protection.Unprotect(row.Content!));
}
