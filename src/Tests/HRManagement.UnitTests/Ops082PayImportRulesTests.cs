using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Imports;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.BankAccounts;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Imports;
using Columns = HRManagement.Documents.Excel.AgencySheets.Pay;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;

namespace HRManagement.UnitTests;

/// <summary>PLAN-82 (P-7): the rules of a file's salaries and accounts, and the applier's one new door.</summary>
public sealed class Ops082PayImportRulesTests
{
    private const string Number = "01010000017";
    private static readonly DateOnly GradeStart = new(2021, 5, 12);
    private static readonly Payee Known = new(Guid.NewGuid(), "G5", GradeStart, HasProfile: true, HasProfileInForce: false);

    private static readonly PayGrade G5 = new() { GradeCode = "G5", GradeNameAr = "الخامسة", BaseSalary = 4500, MinSalary = 4000, MaxSalary = 6000 };
    private static readonly PayGrade G6 = new() { GradeCode = "G6", GradeNameAr = "السادسة", BaseSalary = 6500, MinSalary = 6000, MaxSalary = 8000 };
    private static readonly IReadOnlyDictionary<string, PayGrade> Scale =
        new[] { G5, G6 }.ToDictionary(g => g.GradeCode, StringComparer.OrdinalIgnoreCase);

    private static readonly PayrollBankOptions Banks = new() { Banks = [new() { Code = "RE", NameAr = "المصرف العقاري", AccountRegex = "^[0-9]{10}$" }] };

    private static string Iban(string bban) => "SY" + BankAccountNumberValidator.ComputeIbanCheckDigits("SY", bban) + bban;

    private static readonly string AnIban = Iban("00010000000000OPS0820001");

    private static ImportRowContent Row(string? grade = "G5", string? salary = "4500", string? account = null, string? bank = null, string? holder = null, string number = Number) =>
        new SheetRow(2, new (string Key, string? Value)[]
            {
                (Columns.NationalId, number), (Columns.GradeCode, grade), (Columns.BaseSalary, salary),
                (Columns.AccountNumber, account), (Columns.Bank, bank), (Columns.HolderName, holder)
            }.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => c.Value!), []).ToContent();

    private static PayVerdict Pay(ImportRowContent row, Payee? payee)
    {
        using var db = new H().Db();
        return PayImportRules.JudgePay(row, payee, Scale, new H().Rules(db));
    }

    private static PayVerdict Account(ImportRowContent row, Payee? payee, params OpenAccount[] open) => PayImportRules.JudgeAccount(row, payee, Banks, open);

    private static void Refused(PayVerdict verdict, string column, string reason)
    {
        Assert.Equal(ImportRowResult.Refused, verdict.Result);
        Assert.Contains(verdict.Notes, n => n.Column == Columns.Sheet.Column(column).Heading && n.Text == reason);
    }

    // ---- The salary ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_salary_starts_on_the_day_the_record_gives_for_the_grade()
    {
        var verdict = Pay(Row(grade: "g5", salary: "4500.50"), Known);

        Assert.Equal(ImportRowResult.New, verdict.Result);
        Assert.Equal((4500.50m, "G5", GradeStart), (verdict.Pay!.BaseSalary, verdict.Pay.Grade.GradeCode, verdict.Pay.Start));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-4500")]
    [InlineData("4500.555")]
    [InlineData("4,500")]
    [InlineData("99999999999999999999999")]
    public void A_salary_that_is_no_amount_is_refused(string salary) => Refused(Pay(Row(salary: salary), Known), Columns.BaseSalary, PayImportRules.SalaryNotValid);

    [Fact]
    public void A_salary_outside_its_grade_is_refused_and_the_reason_does_not_repeat_it()
    {
        var verdict = Pay(Row(salary: "6543.21"), Known);

        Assert.Equal(ImportRowResult.Refused, verdict.Result);
        Assert.DoesNotContain("6543", Assert.Single(verdict.Notes).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_grade_that_is_not_the_records_is_a_row_that_slipped()
    {
        Refused(Pay(Row(grade: "G6", salary: "6500"), Known), Columns.GradeCode, PayImportRules.GradeNotOfRecord);
        Refused(Pay(Row(grade: "G9"), Known), Columns.GradeCode, PayImportRules.GradeNotInScale);
        Refused(Pay(Row(), Known with { GradeCode = null }), Columns.GradeCode, PayImportRules.RecordWithoutGrade);
        Refused(Pay(Row(), Known with { GradeStart = null }), Columns.GradeCode, PayImportRules.RecordWithoutGrade);
    }

    [Fact]
    public void An_employee_who_is_not_here_yet_waits_and_a_faulty_row_of_his_is_refused_at_once()
    {
        Assert.Equal(ImportRowResult.Waiting, Pay(Row(), null).Result);
        Assert.Equal(PayImportRules.NotInServiceNote, Assert.Single(Pay(Row(), null).Notes).Text);
        Assert.Equal(PayImportRules.NotArrivedNote, Assert.Single(Pay(Row(), Known with { HasProfile = false }).Notes).Text);
        Assert.Equal(ImportRowResult.Refused, Pay(Row(salary: "0"), null).Result);
        Assert.Equal(ImportRowResult.Refused, Pay(Row(number: "123"), null).Result);
    }

    [Fact]
    public void A_profile_in_force_is_never_changed_whatever_the_row_says()
    {
        var verdict = Pay(Row(grade: "G6", salary: "0"), Known with { HasProfileInForce = true });

        Assert.Equal(ImportRowResult.Existing, verdict.Result);
        Assert.Null(verdict.Pay);
    }

    // ---- The account --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_account_is_an_iban_or_a_local_number_of_a_defined_bank()
    {
        var iban = Account(Row(account: AnIban.ToLowerInvariant(), bank: "مصرف لم يُعرَّف", holder: "سامر الأحمد"), Known);
        Assert.Equal((ImportRowResult.New, BankAccountKind.Iban, AnIban, null, "مصرف لم يُعرَّف"),
            (iban.Result, iban.Account!.Kind, iban.Account.Number, iban.Account.BankCode, iban.Account.BankNameAr));

        // The bank by its name or by its code.
        foreach (var bank in new[] { "المصرف العقاري", "RE" })
        {
            var local = Account(Row(account: "0123456789", bank: bank), Known);
            Assert.Equal((ImportRowResult.New, BankAccountKind.Local, "0123456789", "RE"), (local.Result, local.Account!.Kind, local.Account.Number, local.Account.BankCode));
        }

        Refused(Account(Row(account: "0123456789"), Known), Columns.Bank, BankAccountMessages.BankRequired);
        Refused(Account(Row(account: "0123456789", bank: "مصرف لم يُعرَّف"), Known), Columns.Bank, BankAccountMessages.UnknownBank);
        Refused(Account(Row(account: AnIban), Known), Columns.Bank, BankAccountMessages.BankNameRequired);
        Refused(Account(Row(account: "SY00" + AnIban[4..], bank: "مصرف الاختبار"), Known), Columns.AccountNumber, BankAccountMessages.IbanCheckDigits);
        Assert.Equal(ImportRowResult.Refused, Account(Row(bank: "RE"), Known).Result);
    }

    [Fact]
    public void An_account_of_another_is_refused_his_own_is_present_and_a_second_one_waits_for_the_first()
    {
        var row = Row(account: AnIban, bank: "مصرف الاختبار");
        OpenAccount Open(Guid owner, BankAccountStatus status, string number) => new(Guid.NewGuid(), owner, status, BankAccountKind.Iban, null, number);
        var other = Iban("00010000000000OPS0820002");

        Refused(Account(row, Known, Open(Guid.NewGuid(), BankAccountStatus.PendingVerification, AnIban)), Columns.AccountNumber, PayImportRules.AccountOfAnother);
        // Also while the employee is not here yet.
        Refused(Account(row, null, Open(Guid.NewGuid(), BankAccountStatus.Active, AnIban)), Columns.AccountNumber, PayImportRules.AccountOfAnother);
        Assert.Equal(ImportRowResult.Existing, Account(row, Known, Open(Known.Id, BankAccountStatus.PendingVerification, AnIban)).Result);
        Assert.Equal(ImportRowResult.Existing, Account(row, Known, Open(Known.Id, BankAccountStatus.Active, AnIban)).Result);
        Refused(Account(row, Known, Open(Known.Id, BankAccountStatus.PendingVerification, other)), Columns.AccountNumber, BankAccountMessages.PendingExists);

        // Beside one in force the new one waits, and names it.
        var inForce = Open(Known.Id, BankAccountStatus.Active, other);
        var verdict = Account(row, Known, inForce);
        Assert.Equal((ImportRowResult.New, (Guid?)inForce.Id), (verdict.Result, verdict.InForceAccountId));
    }

    // ---- The applier's door -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_migration_writes_the_first_version_in_force_with_what_the_placeholder_held()
    {
        var h = await new H().SeedAsync();
        await using (var db = h.Db())
        {
            db.EmployeePayProfiles.Add(new EmployeePayProfile
            {
                EmployeeId = H.OtherEmployee,
                EffectiveFrom = new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc),
                OrgUnitId = H.Unit,
                RegimeCode = "LAW_50_2004",
                IsActive = false,
            });
            await db.SaveChangesAsync();
        }

        await using (var db = h.Db())
        {
            var staged = await h.Applier(db).StageMigrationAsync(H.OtherEmployee, 5000m, h.GradeId, new DateOnly(2021, 5, 12), "استيراد الجهة — الدفعة 1");
            Assert.True(staged.Success, staged.Result.Error);
            Assert.Equal((PayProfileChangeSource.Migration, PayProfileChangeState.Applied), (staged.Request!.Source, staged.Request.State));
            await db.SaveChangesAsync();
        }

        var active = (await h.ProfilesAsync(H.OtherEmployee)).Single(p => p.IsActive);
        Assert.Equal((5000m, (Guid?)h.GradeId, new DateTime(2021, 5, 12, 0, 0, 0, DateTimeKind.Utc), (Guid?)H.Unit, "LAW_50_2004"),
            (active.BaseSalary, active.PayGradeId, active.EffectiveFrom, active.OrgUnitId, active.RegimeCode));
        Assert.Single(h.Events.Published.OfType<PayProfileChangeAppliedEvent>());
    }

    [Fact]
    public async Task A_migration_never_touches_a_profile_in_force()
    {
        var h = await new H().SeedAsync();
        await using var db = h.Db();

        var staged = await h.Applier(db).StageMigrationAsync(H.Employee, 5000m, h.GradeId, new DateOnly(2021, 5, 12), "استيراد الجهة — الدفعة 1");
        await db.SaveChangesAsync();

        Assert.Equal((false, PayProfileChangeMessages.MigrationOverProfile), (staged.Success, staged.Result.Error));
        await h.AssertProfileUntouchedAsync();
        Assert.Empty(h.Events.Published);
    }

    [Fact]
    public async Task No_other_way_in_takes_the_source_or_its_terms()
    {
        var h = await new H().SeedAsync();

        // The source without its own method, and the terms with a source that is neither the contract's nor the import's.
        var bare = await h.SystemChangeAsync(PayProfileChangeSource.Migration, PayProfileChangeKind.BaseSalaryAndGrade, 5000m, h.GradeId);
        Assert.Equal((false, PayProfileChangeMessages.MigrationNeedsSalaryAndGrade), (bare.Success, bare.Error));
        foreach (var source in Enum.GetValues<PayProfileChangeSource>().Except([PayProfileChangeSource.ContractActivated, PayProfileChangeSource.Migration]))
        {
            await using var db = h.Db();
            var refused = await h.Applier(db).ApplySystemChangeAsync(
                H.OtherEmployee, PayProfileChangeKind.BaseSalaryAndGrade, source, "قرار", 5000m, h.GradeId, new DateOnly(2026, 1, 1), new PayProfileContractActivation(true, "قرار"));
            Assert.False(refused.Success, source.ToString());
        }

        // A person cannot ask for it by hand.
        Assert.False((await h.SubmitAsync(source: PayProfileChangeSource.Migration)).Success);
        await h.AssertProfileUntouchedAsync();
    }
}
