using System.Globalization;
using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Privacy;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Imports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Payroll.Application.Features.BankAccounts;
using Payroll.Application.Features.Movements;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using Columns = HRManagement.Documents.Excel.AgencySheets.Pay;

namespace Payroll.Infrastructure.Imports;

/// <summary>What the second person approves of the salaries, grade by grade.</summary>
public sealed record PayImportGrade(string Grade, int New, int Existing, int Refused, int Waiting, decimal NewSalaries);

/// <summary>
/// PLAN-82 (P-7): the salaries and the bank accounts of an agency's employees from a file. A line of the sheet is two rows of the batch, so a
/// wrong account does not stop the salary. The check asks HR.Core who is in service, once, and keeps the answer in the row; an application step
/// looks only at Payroll's own tables. The salary is written by the applier, the account waits for a second person as any other.
/// </summary>
public sealed class PayImport(
    PayrollDbContext db,
    ImportBatches batches,
    IHrCoreServiceRecordClient hrCore,
    MovementPayPlanner scales,
    PayProfileChangeRules salaryRules,
    IPayProfileChangeApplier applier,
    IOptions<PayrollBankOptions> banks,
    IPayrollCalendar calendar,
    IPiiFieldEncryptionService protection)
{
    public const int RowsPerStep = 200;
    private const int PeoplePerPage = 1000;

    public const string NoKnownSheet = "لا يحوي الملف ورقة «الرواتب والحسابات». نزّل القالب واملأه ثم ارفعه.";
    public const string NoRows = "لا يحوي الملف أي سطر في «الرواتب والحسابات».";
    public const string HrCoreSilent = "تعذّرت قراءة الموظفين من الموارد البشرية، فتوقّف الفحص. اضغط «متابعة» لإعادته.";

    // What HR.Core said of the employee, kept beside the row's own cells for the application.
    private const string RecordGrade = "recordGrade";
    private const string RecordGradeStart = "recordGradeStart";
    private const string AskedAt = "askedAt";

    private static readonly string[] PayColumns = [Columns.NationalId, Columns.GradeCode, Columns.BaseSalary];
    private static readonly string[] AccountColumns = [Columns.AccountNumber, Columns.Bank, Columns.HolderName];

    /// <summary>What a batch's salaries are found under in the changes of pay.</summary>
    public static string Reference(ImportBatch batch) => $"استيراد الجهة — الدفعة {batch.Number}";

    public async Task<ImportUpload> UploadAsync(ImportFile file, ExcelReadResult workbook, ImportActor? uploader, CancellationToken ct)
    {
        if (workbook.Refusal is { } refusal)
            return new ImportUpload(null, refusal);
        if (workbook.Sheet(Columns.Sheet) is not { } sheet)
            return new ImportUpload(null, NoKnownSheet);

        var accountHeadings = AccountColumns.Select(c => Columns.Sheet.Column(c).Heading).ToHashSet();
        var rows = new List<ImportRow>();
        foreach (var line in sheet.Rows)
        {
            rows.Add(Stored(line, ImportRowPart.Pay, PayColumns));
            if (AccountColumns.Any(c => line[c] is not null) || line.Faults.Any(f => accountHeadings.Contains(f.Heading)))
                rows.Add(Stored(line, ImportRowPart.Account, [Columns.NationalId, .. AccountColumns]));
        }

        return rows.Count == 0
            ? new ImportUpload(null, NoRows)
            : await batches.UploadAsync(ImportBatchKind.PayAndAccounts, file, workbook.Notes, reference: null, uploader, rows, ct);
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

    public async Task<IReadOnlyList<PayImportGrade>> SummarizeAsync(Guid batchId, CancellationToken ct)
    {
        var rows = await batches.Rows.AsNoTracking()
            .Where(r => r.BatchId == batchId && r.Part == ImportRowPart.Pay && r.Content != null).ToListAsync(ct);
        return
        [
            .. rows.Select(r => (r.Result, Content: Content(r)))
                .GroupBy(r => ImportNationalId.ShownCode(r.Content[Columns.GradeCode]) ?? "—", StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new PayImportGrade(
                    g.Key,
                    g.Count(r => r.Result == ImportRowResult.New),
                    g.Count(r => r.Result == ImportRowResult.Existing),
                    g.Count(r => r.Result == ImportRowResult.Refused),
                    g.Count(r => r.Result == ImportRowResult.Waiting),
                    g.Where(r => r.Result == ImportRowResult.New)
                        .Sum(r => decimal.Parse(r.Content[Columns.BaseSalary]!, CultureInfo.InvariantCulture))))
        ];
    }

    private async Task CheckAsync(ImportBatch batch, CancellationToken ct)
    {
        var asked = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        if (await PeopleAsync(ct) is not { } people)
        {
            batch.Halt = HrCoreSilent;
            return;
        }

        var rows = await batches.Rows.Where(r => r.BatchId == batch.Id).OrderBy(r => r.Number).ThenBy(r => r.Part).ToListAsync(ct);
        var contents = new Dictionary<Guid, ImportRowContent>();
        foreach (var row in rows)
        {
            var person = row.Key is null ? null : people.GetValueOrDefault(row.Key);
            row.SubjectId = person?.EmployeeId;
            contents[row.Id] = Content(row).With(
                (RecordGrade, person?.PayGradeCode), (RecordGradeStart, person?.GradeEffectiveFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                (AskedAt, asked));
        }

        var known = await ReadAsync(rows, contents, ct);
        var firstOfPerson = new Dictionary<string, int>(StringComparer.Ordinal);
        var firstOfAccount = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var content = contents[row.Id];
            var verdict = Repeated(row, content) ?? known.Judge(row, content);
            row.Conclude(verdict.Result, verdict.Notes);
            if (verdict.Result == ImportRowResult.New)
                row.Content = protection.Protect(content.ToJson());
        }

        batch.LastMovedAt = DateTime.UtcNow;
        // A row that waits for its employee keeps the batch: it is checked again once he is added.
        if (rows.Any(r => r.Result is ImportRowResult.New or ImportRowResult.Waiting))
            batch.Status = ImportBatchStatus.Ready;
        else
            await batches.EndAsync(batch, ImportBatchStatus.Rejected, cancelledBy: null, ct);

        // A person or an account that an earlier line of the file already has.
        PayVerdict? Repeated(ImportRow row, ImportRowContent content)
        {
            if (row.Key is { } person && ImportNationalId.Refusal(content[Columns.NationalId]!) is null
                && !firstOfPerson.TryAdd(person, row.Number) && firstOfPerson[person] != row.Number)
                return PayImportRules.Refused(Columns.NationalId, PayImportRules.NumberTwice(firstOfPerson[person]));
            return row.Part == ImportRowPart.Account && PayImportRules.ReadAccount(content, banks.Value).Draft is { } draft
                   && PayImportRules.Identity(draft.Kind, draft.BankCode, draft.Number) is var account && !firstOfAccount.TryAdd(account, row.Number)
                ? PayImportRules.Refused(Columns.AccountNumber, PayImportRules.AccountTwice(firstOfAccount[account]))
                : null;
        }
    }

    /// <summary>
    /// The next rows, judged again on what the database holds now and written. A row somebody else overtakes between this reading and the save
    /// meets a unique index: the step is undone whole and comes again, and finds it.
    /// </summary>
    private async Task<bool> ApplyAsync(ImportBatch batch, CancellationToken ct)
    {
        var rows = await batches.Rows.Where(r => r.BatchId == batch.Id && r.Result == ImportRowResult.New)
            .OrderBy(r => r.Number).ThenBy(r => r.Part).Take(RowsPerStep).ToListAsync(ct);
        if (rows.Count == 0)
            return false;

        var contents = rows.ToDictionary(r => r.Id, Content);
        var known = await ReadAsync(rows, contents, ct);
        foreach (var row in rows)
        {
            var verdict = known.Judge(row, contents[row.Id]);
            row.Conclude(verdict.Result, verdict.Notes);
            if (verdict.Pay is { } pay)
            {
                var staged = await applier.StageMigrationAsync(row.SubjectId!.Value, pay.BaseSalary, pay.Grade.Id, pay.Start, Reference(batch), ct);
                if (staged.Success)
                    Made(row, staged.Request!.Id);
                else
                    row.Conclude(ImportRowResult.Refused, [new(null, staged.Result.Error!)]);
            }
            else if (verdict.Account is { } draft)
            {
                var account = draft.ToPendingAccount(row.SubjectId!.Value, verdict.InForceAccountId, registrar: batch.UploadedBy, calendar.UtcNow);
                db.EmployeeBankAccounts.Add(account);
                Made(row, account.Id);
            }
        }

        return true;

        static void Made(ImportRow row, Guid id)
        {
            row.Conclude(ImportRowResult.Made);
            row.MadeId = id;
        }
    }

    /// <summary>The agency's employees in service by their national number's hash, or null when HR.Core does not answer.</summary>
    private async Task<Dictionary<string, InServiceEmployee>?> PeopleAsync(CancellationToken ct)
    {
        var people = new Dictionary<string, InServiceEmployee>(StringComparer.Ordinal);
        for (var skip = 0; ; skip += PeoplePerPage)
        {
            if ((await hrCore.ListInServiceAsync(skip, PeoplePerPage, ct)).Page is not { } page)
                return null;
            foreach (var person in page.Items.Where(p => p.NationalIdHash is not null))
                people[person.NationalIdHash!] = person;
            if (page.Items.Count == 0 || skip + page.Items.Count >= page.Total)
                return people;
        }
    }

    /// <summary>What Payroll's own tables hold of the rows' employees and accounts.</summary>
    private async Task<Known> ReadAsync(List<ImportRow> rows, Dictionary<Guid, ImportRowContent> contents, CancellationToken ct)
    {
        var employees = rows.Select(r => r.SubjectId).OfType<Guid>().Distinct().ToList();
        var profiles = (await db.EmployeePayProfiles.AsNoTracking().Where(p => employees.Contains(p.EmployeeId))
                .Select(p => new { p.EmployeeId, p.IsActive }).ToListAsync(ct))
            .GroupBy(p => p.EmployeeId).ToDictionary(g => g.Key, g => g.Any(p => p.IsActive));
        // A separation that was cancelled ends nothing: its settlement is cancelled with it.
        var settled = (await db.EndOfServiceSettlements.AsNoTracking()
                .Where(s => employees.Contains(s.EmployeeId) && s.Status != EosStatus.Cancelled)
                .Select(s => new { s.EmployeeId, s.CreatedAt }).ToListAsync(ct))
            .GroupBy(s => s.EmployeeId).ToDictionary(g => g.Key, g => g.Max(s => s.CreatedAt));
        var numbers = rows.Where(r => r.Part == ImportRowPart.Account)
            .Select(r => PayImportRules.ReadAccount(contents[r.Id], banks.Value).Draft?.Number).OfType<string>().Distinct().ToList();
        var open = await db.EmployeeBankAccounts.AsNoTracking()
            .Where(a => (a.Status == BankAccountStatus.PendingVerification || a.Status == BankAccountStatus.Active)
                        && (employees.Contains(a.EmployeeId) || numbers.Contains(a.AccountNumber)))
            .Select(a => new OpenAccount(a.Id, a.EmployeeId, a.Status, a.AccountKind, a.BankCode, a.AccountNumber))
            .ToListAsync(ct);
        var scale = (await scales.GradesInForceAsync(calendar.Today, ct)).ToDictionary(g => g.GradeCode, StringComparer.OrdinalIgnoreCase);
        return new Known(profiles, settled, open.ToLookup(a => a.EmployeeId), open.ToLookup(a => a.Number), scale, salaryRules, banks.Value);
    }

    private sealed record Known(
        IReadOnlyDictionary<Guid, bool> Profiles, IReadOnlyDictionary<Guid, DateTime> SettledAt, ILookup<Guid, OpenAccount> AccountsOf,
        ILookup<string, OpenAccount> AccountsNumbered,
        IReadOnlyDictionary<string, PayGrade> Scale, PayProfileChangeRules SalaryRules, PayrollBankOptions Banks)
    {
        public PayVerdict Judge(ImportRow row, ImportRowContent content)
        {
            Payee? payee = null;
            if (row.SubjectId is { } id)
            {
                // The file may wait for days: whoever left after HR.Core named him in service is not put on the payroll by his row.
                if (SettledAt.TryGetValue(id, out var settled) && content[AskedAt] is { } asked
                    && settled >= DateTime.Parse(asked, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind))
                    return PayImportRules.Refused(Columns.NationalId, PayImportRules.LeftSinceTheCheck);
                var start = content[RecordGradeStart] is { } day ? DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture) : (DateOnly?)null;
                var hasProfile = Profiles.TryGetValue(id, out var inForce);
                payee = new Payee(id, content[RecordGrade], start, hasProfile, inForce);
            }

            return row.Part == ImportRowPart.Pay
                ? PayImportRules.JudgePay(content, payee, Scale, SalaryRules)
                : PayImportRules.JudgeAccount(content, payee, Banks,
                    [.. row.SubjectId is { } own ? AccountsOf[own] : [], .. AccountsNumbered[BankAccountNumber(content)].Where(a => a.EmployeeId != row.SubjectId)]);
        }

        private static string BankAccountNumber(ImportRowContent content) =>
            Domain.Services.BankAccountNumberValidator.Normalize(content[Columns.AccountNumber]);
    }

    private ImportRow Stored(SheetRow line, ImportRowPart part, string[] columns)
    {
        var nationalId = line[Columns.NationalId];
        return new ImportRow
        {
            Part = part,
            Number = line.Number,
            Key = nationalId is null ? null : ImportNationalId.Hash(nationalId),
            KeyShown = ImportNationalId.LastFour(nationalId),
            Content = protection.Protect(line.ToContent(columns).ToJson())
        };
    }

    private ImportRowContent Content(ImportRow row) => ImportRowContent.FromJson(protection.Unprotect(row.Content!));
}
