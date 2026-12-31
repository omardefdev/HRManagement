using System.Diagnostics;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Enums;
using HR.Core.Infrastructure.Imports;
using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Localization;
using HRManagement.TestSupport.Imports;
using Payroll.Application.Features.BankAccounts;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Imports;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using H = HRManagement.UnitTests.Iam053SalaryChangeHarness;
using PayColumns = HRManagement.Documents.Excel.AgencySheets.Pay;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-82 (P-15): the acceptance's agency against the product's own rules, without a stack: its good lines are all accepted, and each wrong
/// one is refused for exactly the reasons the class says.
/// </summary>
public sealed class Ops082SyntheticAgencyTests
{
    private const int Employees = 400;
    private const string Former = "99100000001";
    private static readonly DateOnly Today = new(2026, 12, 31);

    private static readonly PayGrade[] Scale =
    [
        new() { GradeCode = "G1", GradeNameAr = "الأولى", BaseSalary = 7000, MinSalary = 6000, MaxSalary = 9000.5m },
        new() { GradeCode = "G2", GradeNameAr = "الثانية", BaseSalary = 5000, MinSalary = 4000, MaxSalary = 5950 },
        new() { GradeCode = "G3", GradeNameAr = "الثالثة", BaseSalary = 3000 }
    ];

    private static readonly AgencyReference Reference = new(
        Today,
        new[] { new KnownUnit(Guid.NewGuid(), "HQ", "الإدارة", null, null, 1) }.ToDictionary(u => u.Code, StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, KnownJob>(StringComparer.OrdinalIgnoreCase) { ["J1"] = new("محاسب", "G2", null), ["J2"] = new("كاتب", null, null) },
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["law50"] = null, ["law53"] = null, ["special_judges"] = null },
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["G1"] = null, ["G2"] = null, ["G3"] = null, ["G99"] = AgencyImportRules.GradeNotInScale },
        new Dictionary<string, KnownPerson> { [ImportNationalId.Hash(Former)] = new(Guid.NewGuid(), InService: false) });

    private static readonly SyntheticTemplates Templates = new(
        Build((UnitColumns.Sheet, [(UnitColumns.ParentCode, [new("HQ", "الإدارة")])]),
            (EmployeeColumns.Sheet,
            [
                (EmployeeColumns.Gender, Names<Gender>()), (EmployeeColumns.MaritalStatus, Names<MaritalStatus>()),
                (EmployeeColumns.UnitCode, [new("HQ", "الإدارة")]), (EmployeeColumns.JobCode, [new("J1", "محاسب"), new("J2", "كاتب")]),
                (EmployeeColumns.Cadre, Names<EmployeeCadre>()), (EmployeeColumns.EmploymentType, Names<HRManagement.SharedKernel.Enums.EmploymentType>()),
                (EmployeeColumns.Regime, [new("special_judges", "القضاة"), new("law50", "القانون 50"), new("law53", "القانون 53")]),
                (EmployeeColumns.GradeCode, [.. Scale.Select(g => new ListValue(g.GradeCode, g.GradeNameAr))]),
                (EmployeeColumns.LoginAccount, [new(null, AgencySheets.Yes), new(null, AgencySheets.No)])
            ])),
        Build((PayColumns.Sheet, [(PayColumns.GradeCode, [.. Scale.Select(g => new ListValue(g.GradeCode, PayImportTemplate.NameWithBounds(g)))])])),
        LeaveOpeningSheet.BuildTemplate([LeaveType.Annual, LeaveType.Sick], Today.Year, ExcelSheetReader.DefaultMaxRows),
        PayImportTemplate.BuildBankConfirmation(ExcelSheetReader.DefaultMaxRows));

    private static readonly SyntheticAgency Agency = Create(withFaults: true);

    private static SyntheticAgency Create(bool withFaults) => SyntheticAgency.Create(Templates, new SyntheticOptions
    {
        Employees = Employees,
        Today = Today,
        WithFaults = withFaults,
        FormerNationalId = Former,
        GradeOutsideScale = "G99"
    });

    private static IReadOnlyList<ListValue> Names<T>() where T : struct, Enum =>
        [.. Enum.GetValues<T>().Select(v => new ListValue(null, EnumDisplayExtensions.GetDisplayName(v)))];

    private static byte[] Build(params (SheetDefinition Sheet, (string Column, IReadOnlyList<ListValue> Values)[] Lists)[] sheets) => ExcelTemplateBuilder.Build(
        [.. sheets.Select(s => new TemplateSheet(s.Sheet, s.Lists.ToDictionary(l => l.Column, l => l.Values)))], ["تعليمات."], ExcelSheetReader.DefaultMaxRows);

    private static IReadOnlyList<AgencyImportLine> Lines(byte[] file, SheetDefinition sheet) =>
        [.. Read(file).Sheet(sheet)!.Rows.Select(r => new AgencyImportLine(r.Number, r.ToContent()))];

    private static ExcelReadResult Read(byte[] file)
    {
        var read = ExcelSheetReader.Read(file, AgencySheets.All);
        Assert.Null(read.Refusal);
        return read;
    }

    private static IEnumerable<SyntheticFault> Said(string part, IEnumerable<KeyValuePair<int, ImportVerdict>> verdicts) => verdicts
        .Where(v => v.Value.Result == ImportRowResult.Refused)
        .SelectMany(v => v.Value.Notes.Where(n => !n.Warning).Select(n => new SyntheticFault(part, v.Key, n.Column!, n.Text)));

    private static void Same(IEnumerable<SyntheticFault> expected, IEnumerable<SyntheticFault> said)
    {
        static IEnumerable<string> Ordered(IEnumerable<SyntheticFault> faults) => faults.Select(f => f.ToString()).Order(StringComparer.Ordinal);
        Assert.Equal(Ordered(expected), Ordered(said));
    }

    [Fact]
    public void The_units_and_the_employees_are_refused_for_the_listed_reasons_and_no_other()
    {
        var file = Agency.AgencyFile();
        var units = AgencyImportRules.CheckUnits(Lines(file.Content, UnitColumns.Sheet), Reference.Units);
        var employees = AgencyImportRules.CheckEmployees(Lines(file.Content, EmployeeColumns.Sheet), units, Reference);

        Same(file.Faults, Said("الوحدات", units.Verdicts).Concat(
            Said("الموظفون", employees.Select(e => KeyValuePair.Create(e.Key, (ImportVerdict)e.Value)))));
        Assert.Equal(Agency.Units.Count, units.Verdicts.Values.Count(v => v.Result == ImportRowResult.New));
        Assert.Equal(120, Agency.Units.Count);

        var drafts = employees.Values.Where(e => e.Draft is not null).ToDictionary(e => e.Draft!.NationalId, e => e.Draft!);
        Assert.Equal(Employees, drafts.Count);
        Assert.All(Agency.Employees, e =>
        {
            var draft = drafts[e.NationalId];
            Assert.Equal(
                (e.FirstName, e.MiddleName, e.FamilyName, e.BirthDate, e.HireDate, e.UnitCode, e.JobCode, e.Regime, e.GradeCode, e.GradeStart, e.Login),
                (draft.FirstName, draft.MiddleName, draft.FamilyName, draft.BirthDate, draft.HireDate, draft.UnitCode, draft.JobCode, draft.RegimeId, draft.GradeCode, draft.GradeStart, draft.LoginAccount));
        });
    }

    [Fact]
    public void The_salaries_and_the_accounts_are_refused_for_the_listed_reasons_and_the_second_file_mends_them()
    {
        var people = Agency.Employees.ToDictionary(e => ImportNationalId.Hash(e.NationalId));
        var file = Agency.PayFile();

        // The two reasons of a second line are the batch's own; they are proved with the database.
        Same(file.Faults.Where(f => !f.Reason.Contains("مكرّر", StringComparison.Ordinal)), Judge(file.Content).Where(f => f.Row <= Employees + 1));
        Assert.Equal(3, file.Faults.Count(f => f.Reason.Contains("مكرّر", StringComparison.Ordinal)));
        Assert.Empty(Judge(Agency.CorrectedPayFile()));
        Assert.Equal(8, Agency.CorrectedInSecondPayFile.Count);

        List<SyntheticFault> Judge(byte[] content)
        {
            using var db = new H().Db();
            var rules = new H().Rules(db);
            var scale = Scale.ToDictionary(g => g.GradeCode, StringComparer.OrdinalIgnoreCase);
            var said = new List<SyntheticFault>();
            foreach (var row in Read(content).Sheet(PayColumns.Sheet)!.Rows)
            {
                var person = people.GetValueOrDefault(ImportNationalId.Hash(row[PayColumns.NationalId]!));
                var payee = person is null ? null : new Payee(Guid.NewGuid(), person.GradeCode, person.GradeStart, HasProfile: true, HasProfileInForce: false);
                // The upload keeps a line as two rows, each with the columns it is about.
                var pay = row.ToContent(PayColumns.NationalId, PayColumns.GradeCode, PayColumns.BaseSalary);
                var account = row.ToContent(PayColumns.NationalId, PayColumns.AccountNumber, PayColumns.Bank, PayColumns.HolderName);
                said.AddRange(Notes("الراتب", PayImportRules.JudgePay(pay, payee, scale, rules)));
                if (row[PayColumns.AccountNumber] is not null)
                    said.AddRange(Notes("الحساب المصرفي", PayImportRules.JudgeAccount(account, payee, new PayrollBankOptions(), [])));

                IEnumerable<SyntheticFault> Notes(string part, PayVerdict verdict) => verdict.Result == ImportRowResult.Refused
                    ? verdict.Notes.Where(n => !n.Warning).Select(n => new SyntheticFault(part, row.Number, n.Column!, n.Text))
                    : [];
            }

            return said;
        }
    }

    [Fact]
    public void The_balances_and_the_banks_answer_are_read_whole_and_nobody_shares_an_account()
    {
        var (rows, error) = LeaveOpeningSheet.Read(Agency.BalancesFile(Today.Year), ExcelSheetReader.DefaultMaxRows);
        Assert.Null(error);
        Assert.Equal(Employees, rows.Count);
        Assert.All(rows, r => Assert.True(r is { Fault: null, LeaveType: nameof(LeaveType.Annual) }));

        var accounts = Agency.Employees.Select(e => e.Account).OfType<string>().Append(Agency.UnknownAccount()).ToList();
        Assert.Equal(accounts.Count, accounts.Distinct().Count());
        var bank = Read(Agency.BankFile(accounts.Take(3).Select((a, i) => new SyntheticBankLine(a, "أحد الناس", i > 0)))).Sheet(AgencySheets.BankConfirmation.Sheet)!;
        Assert.Equal([AgencySheets.No, AgencySheets.Yes, AgencySheets.Yes], bank.Rows.Select(r => r[AgencySheets.BankConfirmation.Confirmed]));
    }

    [Fact]
    public void An_agency_without_faults_has_nothing_refused_and_two_series_share_nobody()
    {
        var clean = Create(withFaults: false);
        var units = AgencyImportRules.CheckUnits(Lines(clean.AgencyFile().Content, UnitColumns.Sheet), Reference.Units);
        var employees = AgencyImportRules.CheckEmployees(Lines(clean.AgencyFile().Content, EmployeeColumns.Sheet), units, Reference);
        Assert.All(units.Verdicts.Values, v => Assert.Equal(ImportRowResult.New, v.Result));
        Assert.All(employees.Values, v => Assert.Equal(ImportRowResult.New, v.Result));
        Assert.Empty(clean.PayFile().Faults);

        var other = SyntheticAgency.Create(Templates, new SyntheticOptions { Employees = 10, Units = 5, Series = 1, Prefix = "OTH", Today = Today });
        Assert.Empty(other.Employees.Select(e => e.NationalId).Intersect(clean.Employees.Select(e => e.NationalId)));
        Assert.Empty(other.Employees.Select(e => e.Account).OfType<string>().Intersect(clean.Employees.Select(e => e.Account).OfType<string>()));
    }

    [Fact]
    public void Two_thousand_employees_are_written_in_seconds()
    {
        var clock = Stopwatch.StartNew();
        var file = SyntheticAgency.Create(Templates, new SyntheticOptions { Today = Today }).AgencyFile();

        Assert.True(file.Content.Length < ExcelSheetReader.MaxBytes, $"The file is {file.Content.Length} bytes.");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), $"The file took {clock.Elapsed.TotalSeconds:0} seconds.");
    }
}
