using System.Globalization;
using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Imports;
using Payroll.Application.Features.BankAccounts;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Columns = HRManagement.Documents.Excel.AgencySheets.Pay;

namespace Payroll.Infrastructure.Imports;

/// <summary>
/// The employee a row names: his record's grade as HR.Core holds it, and what Payroll holds of him. <see cref="HasProfile"/> false: his
/// creation has not reached Payroll yet.
/// </summary>
public sealed record Payee(Guid Id, string? GradeCode, DateOnly? GradeStart, bool HasProfile, bool HasProfileInForce);

/// <summary>An account that is open (pending or active) in the agency.</summary>
public sealed record OpenAccount(Guid Id, Guid EmployeeId, BankAccountStatus Status, BankAccountKind Kind, string? BankCode, string Number);

/// <summary>What is said of a row. <see cref="Pay"/> or <see cref="Account"/>: what a new one writes.</summary>
public sealed record PayVerdict(ImportRowResult Result, IReadOnlyList<ImportRowNote> Notes, PayDraft? Pay = null, BankAccountDraft? Account = null, Guid? InForceAccountId = null);

public sealed record PayDraft(decimal BaseSalary, PayGrade Grade, DateOnly Start);

/// <summary>
/// PLAN-82 (P-7): the rules of a salary and of an account, as functions of the row and of what is known. The check runs them over the whole
/// file and each step of the application runs them again. A reason never repeats what a cell holds.
/// </summary>
public static class PayImportRules
{
    public const string NotInServiceNote = "لا موظف في الخدمة بهذا الرقم الوطني بعد: يُضاف في الموارد البشرية أولاً.";
    public const string NotArrivedNote = "الموظف معروف في الموارد البشرية، ولم يصل ملفه إلى الرواتب بعد.";
    public const string GradeNotInScale = "الدرجة ليست في سلّم الرواتب النافذ.";
    public const string GradeNotOfRecord = "الدرجة غير درجة الموظف في سجله الوظيفي: راجع السطر، فقد يكون لموظف آخر.";
    public const string RecordWithoutGrade = "لا درجة أو لا تاريخ بداية درجة في سجل الموظف الوظيفي.";
    public const string SalaryNotValid = "الراتب الأساسي رقم موجب بمنزلتين عشريتين على الأكثر.";
    public const string LeftSinceTheCheck = "انتهت خدمة الموظف بعد فحص الملف: لا يُسجَّل له راتب ولا حساب.";
    public const string AccountOfAnother = "هذا الحساب مسجَّل لموظف آخر.";

    /// <summary>The widest salary the ledger's columns hold.</summary>
    private const decimal LargestSalary = 9_999_999_999_999_999.99m;

    public static string NumberTwice(int first) => $"الرقم الوطني مكرّر: ورد في السطر {first}.";

    public static string AccountTwice(int first) => $"رقم الحساب مكرّر: ورد في السطر {first}.";

    public static ImportRowNote Note(string column, string text, bool warning = false) =>
        new(Columns.Sheet.Column(column).Heading, text, warning);

    public static PayVerdict Refused(string column, string reason) => new(ImportRowResult.Refused, [Note(column, reason)]);

    public static PayVerdict JudgePay(
        ImportRowContent content, Payee? payee, IReadOnlyDictionary<string, PayGrade> scale, PayProfileChangeRules salaryRules)
    {
        if (payee is { HasProfileInForce: true })
            return new PayVerdict(ImportRowResult.Existing, []);

        var notes = Readable(content);
        PayGrade? grade = null;
        var code = content[Columns.GradeCode];
        if (code is not null && !scale.TryGetValue(code, out grade))
            notes.Add(Note(Columns.GradeCode, GradeNotInScale));
        if (payee is { GradeCode: null } or { GradeStart: null })
            notes.Add(Note(Columns.GradeCode, RecordWithoutGrade));
        else if (payee is not null && code is not null && !string.Equals(payee.GradeCode, code, StringComparison.OrdinalIgnoreCase))
            notes.Add(Note(Columns.GradeCode, GradeNotOfRecord));

        decimal salary = 0;
        if (content[Columns.BaseSalary] is { } written)
        {
            if (!decimal.TryParse(written, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out salary)
                || salary <= 0 || salary > LargestSalary || decimal.Round(salary, 2) != salary)
                notes.Add(Note(Columns.BaseSalary, SalaryNotValid));
            else if (grade is not null && salaryRules.CheckBounds(salary, grade) is { } outside)
                notes.Add(Note(Columns.BaseSalary, outside));
        }

        if (notes.Count > 0)
            return new PayVerdict(ImportRowResult.Refused, notes);
        return Waiting(payee) ?? new PayVerdict(ImportRowResult.New, [], new PayDraft(salary, grade!, payee!.GradeStart!.Value));
    }

    /// <summary><paramref name="open"/>: the open accounts of the row's employee, and those with the row's number whoever has them.</summary>
    public static PayVerdict JudgeAccount(ImportRowContent content, Payee? payee, PayrollBankOptions banks, IReadOnlyCollection<OpenAccount> open)
    {
        var notes = Readable(content);
        var (draft, column, error) = ReadAccount(content, banks);
        if (draft is null && !content.Faults.Any(f => f.Column == Columns.Sheet.Column(column!).Heading))
            notes.Add(Note(column!, error!));
        if (draft is not null && open.Any(a => a.EmployeeId != payee?.Id && IsSame(draft, a)))
            notes.Add(Note(Columns.AccountNumber, AccountOfAnother));
        if (notes.Count > 0)
            return new PayVerdict(ImportRowResult.Refused, notes);
        if (Waiting(payee) is { } waiting)
            return waiting;

        var own = open.Where(a => a.EmployeeId == payee!.Id).ToList();
        if (own.Any(a => IsSame(draft!, a)))
            return new PayVerdict(ImportRowResult.Existing, []);
        return own.Any(a => a.Status == BankAccountStatus.PendingVerification)
            ? Refused(Columns.AccountNumber, BankAccountMessages.PendingExists)
            : new PayVerdict(ImportRowResult.New, [], Account: draft, InForceAccountId: own.FirstOrDefault()?.Id);
    }

    /// <summary>
    /// The account a row writes, by the form's own rules. A number that starts with two letters is an IBAN. The bank is a code of
    /// <c>Payroll:Bank:Banks</c> or its Arabic name; beside an IBAN a name nobody defined stays the name, as on the form.
    /// </summary>
    public static (BankAccountDraft? Draft, string? Column, string? Error) ReadAccount(ImportRowContent content, PayrollBankOptions banks)
    {
        var number = BankAccountNumberValidator.Normalize(content[Columns.AccountNumber]);
        var kind = number.Length > 1 && char.IsAsciiLetter(number[0]) && char.IsAsciiLetter(number[1]) ? BankAccountKind.Iban : BankAccountKind.Local;
        var written = content[Columns.Bank];
        var bank = banks.Find(written) ?? banks.Banks.FirstOrDefault(b => string.Equals(b.NameAr.Trim(), written, StringComparison.Ordinal));
        var code = bank?.Code ?? (kind == BankAccountKind.Iban ? null : written);
        var (draft, error) = BankAccountDraft.Read(banks, kind, number, code, written, content[Columns.HolderName]);
        var column = error switch
        {
            null => null,
            BankAccountMessages.BankRequired or BankAccountMessages.UnknownBank or BankAccountMessages.BankNameRequired or BankAccountMessages.BankNameTooLong => Columns.Bank,
            BankAccountMessages.HolderNameTooLong => Columns.HolderName,
            _ => Columns.AccountNumber
        };
        return (draft, column, error);
    }

    /// <summary>What tells two accounts apart: the number, and for a local one its bank.</summary>
    public static string Identity(BankAccountKind kind, string? bankCode, string number) =>
        kind == BankAccountKind.Iban ? number : $"{bankCode?.Trim().ToUpperInvariant()}|{number}";

    private static bool IsSame(BankAccountDraft draft, OpenAccount account) =>
        Identity(draft.Kind, draft.BankCode, draft.Number) == Identity(account.Kind, account.BankCode, account.Number);

    /// <summary>What the reader could not read of the row, and what is wrong with its national number.</summary>
    private static List<ImportRowNote> Readable(ImportRowContent content)
    {
        var notes = content.Faults.ToList();
        if (content[Columns.NationalId] is { } nationalId && ImportNationalId.Refusal(nationalId) is { } refusal)
            notes.Add(Note(Columns.NationalId, refusal));
        return notes;
    }

    private static PayVerdict? Waiting(Payee? payee) => payee switch
    {
        null => new PayVerdict(ImportRowResult.Waiting, [Note(Columns.NationalId, NotInServiceNote, warning: true)]),
        { HasProfile: false } => new PayVerdict(ImportRowResult.Waiting, [Note(Columns.NationalId, NotArrivedNote, warning: true)]),
        _ => null
    };
}
