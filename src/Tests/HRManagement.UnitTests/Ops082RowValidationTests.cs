using HR.Core.Infrastructure;
using HR.Core.Infrastructure.Imports;
using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Imports;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HRManagement.UnitTests;

/// <summary>PLAN-82 (P-6): the rules of a file's units and employees — each refusal with its own sentence, and what only warns.</summary>
public sealed class Ops082RowValidationTests
{
    private const string Number = "01010000017";
    private static readonly DateOnly Today = new(2026, 12, 31);
    private static readonly IReadOnlyDictionary<string, KnownUnit> NoUnits = new Dictionary<string, KnownUnit>(StringComparer.OrdinalIgnoreCase);

    private static readonly KnownUnit Root = new(Guid.NewGuid(), "ROOT", "الجهة", "Agency", null, 1);
    private static readonly KnownUnit Finance = new(Guid.NewGuid(), "FIN", "المالية", null, "ROOT", 2);
    private static readonly KnownUnit Legal = new(Guid.NewGuid(), "LEG", "القانونية", null, "ROOT", 2);

    private static readonly IReadOnlyDictionary<string, KnownUnit> Present =
        new[] { Root, Finance, Legal }.ToDictionary(u => u.Code, StringComparer.OrdinalIgnoreCase);

    // ---- The units ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_agency_without_units_takes_its_root_and_its_tree_in_any_order()
    {
        var check = AgencyImportRules.CheckUnits([Unit(2, "SEC", "FIN"), Unit(3, "FIN", "ROOT"), Unit(4, "ROOT", null)], NoUnits);

        Assert.All(check.Verdicts.Values, v => Assert.Equal(ImportRowResult.New, v.Result));
        Assert.False(check.RootTakesName);
    }

    [Fact]
    public void A_code_twice_refuses_the_second_row_and_names_the_first()
    {
        var check = AgencyImportRules.CheckUnits([Unit(2, "ROOT", null), Unit(3, "FIN", "ROOT"), Unit(4, "fin", "ROOT")], NoUnits);

        Assert.Equal(ImportRowResult.New, check.Verdicts[3].Result);
        Refused(check.Verdicts[4], "رمز الوحدة", AgencyImportRules.CodeTwice(3));
    }

    [Fact]
    public void An_unknown_parent_a_cycle_and_a_second_root_are_refused()
    {
        var check = AgencyImportRules.CheckUnits(
            [Unit(2, "ROOT", null), Unit(3, "A", "NOWHERE"), Unit(4, "B", "C"), Unit(5, "C", "B"), Unit(6, "OTHER", null), Unit(7, "SELF", "SELF")], NoUnits);

        Assert.Equal(ImportRowResult.New, check.Verdicts[2].Result);
        Refused(check.Verdicts[3], "رمز الوحدة الأم", AgencyImportRules.ParentUnknown);
        Assert.Equal(ImportRowResult.Refused, check.Verdicts[4].Result);
        Refused(check.Verdicts[5], "رمز الوحدة الأم", AgencyImportRules.Cycle);
        Refused(check.Verdicts[6], "رمز الوحدة الأم", AgencyImportRules.SecondRoot(2));
        Refused(check.Verdicts[7], "رمز الوحدة الأم", AgencyImportRules.Cycle);
    }

    [Fact]
    public void A_new_unit_without_a_parent_is_refused_where_the_agency_has_a_root()
    {
        var check = AgencyImportRules.CheckUnits([Unit(2, "NEW", null)], Present);

        Refused(check.Verdicts[2], "رمز الوحدة الأم", AgencyImportRules.RootExists);
    }

    [Fact]
    public void The_tree_is_not_deeper_than_the_units_page_allows()
    {
        var lines = new List<AgencyImportLine> { Unit(1, "L1", null) };
        for (var level = 2; level <= OrgUnitPathService.MaxDepth + 1; level++)
            lines.Add(Unit(level, $"L{level}", $"L{level - 1}"));

        var check = AgencyImportRules.CheckUnits(lines, NoUnits);

        Assert.Equal(ImportRowResult.New, check.Verdicts[OrgUnitPathService.MaxDepth].Result);
        Refused(check.Verdicts[OrgUnitPathService.MaxDepth + 1], "رمز الوحدة الأم", AgencyImportRules.TooDeep);
    }

    [Fact]
    public void A_refused_unit_refuses_what_stands_under_it_and_its_employees_naming_its_row()
    {
        var units = AgencyImportRules.CheckUnits(
            [Unit(2, "BAD", "NOWHERE"), Unit(3, "UNDER", "BAD"), Unit(4, "DEEPER", "UNDER"), Unit(5, "GOOD", "FIN")], Present);

        Refused(units.Verdicts[3], "رمز الوحدة الأم", AgencyImportRules.ParentRefused(2));
        Refused(units.Verdicts[4], "رمز الوحدة الأم", AgencyImportRules.ParentRefused(3));
        var employees = AgencyImportRules.CheckEmployees(
            [Employee(2, (EmployeeColumns.UnitCode, "DEEPER")), Employee(3, (EmployeeColumns.UnitCode, "GOOD"), (EmployeeColumns.NationalId, "01010000018"))],
            units, Reference());
        Refused(employees[2], "رمز الوحدة", AgencyImportRules.UnitRefused(4));
        Assert.Equal(ImportRowResult.New, employees[3].Result);
    }

    [Fact]
    public void A_present_unit_is_not_changed_whatever_its_row_says_and_the_root_takes_the_files_name()
    {
        var check = AgencyImportRules.CheckUnits(
            [Unit(2, "root", null, "المديرية العامة"), Unit(3, "FIN", "LEG", "اسم آخر"), Unit(4, "LEG", null)], Present);

        Assert.All(check.Verdicts.Values, v => Assert.Equal(ImportRowResult.Existing, v.Result));
        Assert.Equal([Root.Id, Finance.Id, Legal.Id], check.Verdicts.Values.Select(v => v.SubjectId!.Value));
        Assert.True(check.RootTakesName);
        Assert.Equal(AgencyImportRules.RootTakesNameNote, Assert.Single(check.Verdicts[2].Notes).Text);
        var moved = Assert.Single(check.Verdicts[3].Notes);
        Assert.True(moved.Warning);
        Assert.Equal(AgencyImportRules.OtherParentNote, moved.Text);
        Assert.Empty(check.Verdicts[4].Notes);
    }

    [Fact]
    public void The_root_that_has_the_files_name_already_is_not_renamed_and_never_moved()
    {
        Assert.False(AgencyImportRules.CheckUnits([Unit(2, "ROOT", null, Root.NameAr)], Present).RootTakesName);
        var moved = AgencyImportRules.CheckUnits([Unit(2, "ROOT", "FIN", "اسم آخر")], Present);
        Assert.False(moved.RootTakesName);
        Assert.Equal(AgencyImportRules.RootNotMoved, Assert.Single(moved.Verdicts[2].Notes).Text);
    }

    [Fact]
    public void A_text_longer_than_its_column_is_refused_before_the_database_sees_it()
    {
        var check = AgencyImportRules.CheckUnits([Unit(2, new string('x', 51), "FIN"), Unit(3, "OK", "FIN", new string('ا', 201))], Present);

        Refused(check.Verdicts[2], "رمز الوحدة", AgencyImportRules.TooLong(50));
        Refused(check.Verdicts[3], "الاسم بالعربية", AgencyImportRules.TooLong(200));
    }

    // ---- The employees ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_complete_row_is_new_and_its_empty_optional_cells_take_the_forms_defaults()
    {
        var verdict = Check(Employee(2, (EmployeeColumns.MaritalStatus, null), (EmployeeColumns.Cadre, null), (EmployeeColumns.EmploymentType, null)));

        Assert.Equal(ImportRowResult.New, verdict.Result);
        Assert.Empty(verdict.Notes);
        var draft = verdict.Draft!;
        Assert.Equal((MaritalStatus.Single, EmployeeCadre.Executive, EmploymentType.Permanent, false), (draft.MaritalStatus, draft.Cadre, draft.EmploymentType, draft.LoginAccount));
        Assert.Equal("سامر الأحمد", draft.FullName);
        Assert.Equal(new DateOnly(2010, 5, 1), draft.HireDate);
    }

    [Fact]
    public void The_lists_values_are_read_by_the_names_the_pages_show()
    {
        var draft = Check(Employee(2, (EmployeeColumns.Gender, "أنثى"), (EmployeeColumns.Cadre, "كادر إشرافي"), (EmployeeColumns.LoginAccount, "نعم"),
            (EmployeeColumns.MiddleName, "أحمد"))).Draft!;

        Assert.Equal((Gender.Female, EmployeeCadre.Supervisory, true, "سامر أحمد الأحمد"), (draft.Gender, draft.Cadre, draft.LoginAccount, draft.FullName));
    }

    [Theory]
    [InlineData("1010000017", ImportNationalId.TenDigitsMessage)]
    [InlineData("101000001", ImportNationalId.NotElevenDigitsMessage)]
    [InlineData("0101000001A", ImportNationalId.NotElevenDigitsMessage)]
    [InlineData("010100000170", ImportNationalId.NotElevenDigitsMessage)]
    public void A_number_that_is_not_eleven_digits_is_refused_and_ten_say_why(string number, string reason) =>
        Refused(Check(Employee(2, (EmployeeColumns.NationalId, number))), "الرقم الوطني", reason);

    [Fact]
    public void A_number_twice_refuses_the_second_row_and_names_the_first()
    {
        var verdicts = AgencyImportRules.CheckEmployees([Employee(7), Employee(9)], UnitsCheck.None, Reference());

        Assert.Equal(ImportRowResult.New, verdicts[7].Result);
        Refused(verdicts[9], "الرقم الوطني", AgencyImportRules.NumberTwice(7));
    }

    [Fact]
    public void Somebody_in_service_is_present_whatever_his_row_says_and_somebody_who_left_is_refused()
    {
        var id = Guid.NewGuid();
        var broken = Employee(2, (EmployeeColumns.UnitCode, "NOWHERE"), (EmployeeColumns.Regime, "none"));

        var present = AgencyImportRules.CheckEmployees([broken], UnitsCheck.None, Reference(person: new KnownPerson(id, InService: true)))[2];
        Assert.Equal((ImportRowResult.Existing, id), (present.Result, present.SubjectId!.Value));
        Assert.Empty(present.Notes);

        var left = AgencyImportRules.CheckEmployees([Employee(2)], UnitsCheck.None, Reference(person: new KnownPerson(id, InService: false)))[2];
        Refused(left, "الرقم الوطني", AgencyImportRules.ServiceEnded);
    }

    [Theory]
    [InlineData(EmployeeColumns.HireDate, "2027-01-01", "تاريخ التعيين", AgencyImportRules.HireInFuture)]
    [InlineData(EmployeeColumns.BirthDate, "2027-01-01", "تاريخ الميلاد", AgencyImportRules.BirthInFuture)]
    [InlineData(EmployeeColumns.BirthDate, "1995-05-02", "تاريخ التعيين", AgencyImportRules.HireTooEarly)]
    [InlineData(EmployeeColumns.GradeStart, "2027-01-01", "تاريخ بداية الدرجة", AgencyImportRules.GradeInFuture)]
    [InlineData(EmployeeColumns.GradeStart, "2010-04-30", "تاريخ بداية الدرجة", AgencyImportRules.GradeBeforeHire)]
    [InlineData(EmployeeColumns.UnitCode, "NOWHERE", "رمز الوحدة", AgencyImportRules.UnitUnknown)]
    [InlineData(EmployeeColumns.JobCode, "NOJOB", "رمز الوظيفة", AgencyImportRules.JobUnknown)]
    [InlineData(EmployeeColumns.Regime, "law99", "نظام الخدمة", "نظام الخدمة غير موجود.")]
    [InlineData(EmployeeColumns.GradeCode, "G99", "رمز الدرجة", AgencyImportRules.GradeUnknown)]
    [InlineData(EmployeeColumns.GradeCode, "G-OUT", "رمز الدرجة", AgencyImportRules.GradeNotInScale)]
    [InlineData(EmployeeColumns.Gender, "رجل", "الجنس", AgencyImportRules.NotInList)]
    [InlineData(EmployeeColumns.LoginAccount, "ربما", "حساب دخول", AgencyImportRules.NotInList)]
    public void Each_wrong_cell_has_its_own_sentence(string key, string value, string column, string reason)
    {
        var verdict = Check(Employee(2, (key, value)));

        Assert.Equal(ImportRowResult.Refused, verdict.Result);
        Assert.Contains(verdict.Notes, n => n.Column == column && n.Text == reason && !n.Warning);
        Assert.Null(verdict.Draft);
    }

    [Fact]
    public void A_hire_on_the_fifteenth_birthday_is_accepted()
    {
        Assert.Equal(ImportRowResult.New, Check(Employee(2, (EmployeeColumns.BirthDate, "1995-05-01"))).Result);
    }

    [Fact]
    public void Every_fault_of_a_row_is_named_at_once_the_readers_among_them()
    {
        var line = Employee(2, (EmployeeColumns.UnitCode, "NOWHERE"), (EmployeeColumns.JobCode, "NOJOB"), (EmployeeColumns.FirstName, null));
        line = line with { Content = line.Content with { Faults = [new ImportRowNote("الاسم الأول", "القيمة مطلوبة.")] } };

        Assert.Equal(["الاسم الأول", "رمز الوحدة", "رمز الوظيفة"], Check(line).Notes.Select(n => n.Column));
    }

    [Fact]
    public void Late_age_a_job_of_another_grade_and_a_regime_without_a_payroll_code_only_warn()
    {
        var verdict = Check(Employee(2, (EmployeeColumns.BirthDate, "1960-01-01"), (EmployeeColumns.JobCode, "JOB-G2"), (EmployeeColumns.Regime, "special_banking")));

        Assert.Equal(ImportRowResult.New, verdict.Result);
        Assert.NotNull(verdict.Draft);
        Assert.All(verdict.Notes, n => Assert.True(n.Warning));
        Assert.Equal([AgencyImportRules.LateAgeNote, AgencyImportRules.RegimeWithoutPayrollNote, AgencyImportRules.JobOfOtherGradeNote], verdict.Notes.Select(n => n.Text));
    }

    [Fact]
    public void No_reason_repeats_what_a_cell_holds()
    {
        const string written = "98765432109";
        var line = Employee(2, [.. EmployeeColumns.Sheet.Columns.Where(c => c.Kind == SheetColumnKind.Text && c.Key != EmployeeColumns.NationalId)
            .Select(c => (c.Key, (string?)written))]);

        var verdict = Check(line);

        Assert.Equal(ImportRowResult.Refused, verdict.Result);
        Assert.DoesNotContain(verdict.Notes, n => n.Text.Contains(written, StringComparison.Ordinal));
        Assert.Null(ImportNationalId.ShownCode(written));
        Assert.Equal("2109", ImportNationalId.LastFour(written));
    }

    [Fact]
    public void The_second_person_sees_the_counts_by_first_level_unit_by_regime_and_by_grade()
    {
        var summary = AgencyImportSummary.Of(
            [(Unit(2, "SEC", "FIN", "شعبة"), ImportRowResult.New)],
            [
                (Employee(2, (EmployeeColumns.UnitCode, "SEC")), ImportRowResult.New),
                (Employee(3, (EmployeeColumns.UnitCode, "FIN")), ImportRowResult.Existing),
                (Employee(4, (EmployeeColumns.UnitCode, "ROOT"), (EmployeeColumns.GradeCode, "G2")), ImportRowResult.New),
                (Employee(5, (EmployeeColumns.UnitCode, "NOWHERE"), (EmployeeColumns.Regime, null)), ImportRowResult.Refused),
            ], Present);

        Assert.Equal([new("الجهة", 1, 0, 0), new("المالية", 1, 1, 0), new(AgencyImportSummary.UnknownUnit, 0, 0, 1)], summary.ByUnit.OrderBy(c => c.Label, StringComparer.Ordinal));
        Assert.Contains(new AgencyImportCount("law50", 2, 1, 0), summary.ByRegime);
        Assert.Contains(new AgencyImportCount(AgencyImportSummary.Unread, 0, 0, 1), summary.ByRegime);
        Assert.Contains(new AgencyImportCount("G2", 1, 0, 0), summary.ByGrade);
    }

    // ---- The rows of the tests ----------------------------------------------------------------------------------------------------------

    private static EmployeeVerdict Check(AgencyImportLine line) =>
        AgencyImportRules.CheckEmployees([line], UnitsCheck.None, Reference())[line.Number];

    private static void Refused(ImportVerdict verdict, string column, string reason)
    {
        Assert.Equal(ImportRowResult.Refused, verdict.Result);
        var note = Assert.Single(verdict.Notes);
        Assert.Equal((column, reason, false), (note.Column, note.Text, note.Warning));
    }

    private static AgencyReference Reference(KnownPerson? person = null) => new(
        Today,
        Present,
        new Dictionary<string, KnownJob>(StringComparer.OrdinalIgnoreCase) { ["JOB"] = new("محاسب", "G1", "ACC"), ["JOB-G2"] = new("مدقق", "G2", "ACC") },
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["law50"] = null, ["special_banking"] = null },
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["G1"] = null, ["G2"] = null, ["G-OUT"] = AgencyImportRules.GradeNotInScale },
        person is null ? new Dictionary<string, KnownPerson>() : new Dictionary<string, KnownPerson> { [ImportNationalId.Hash(Number)] = person });

    private static AgencyImportLine Unit(int number, string code, string? parent, string name = "وحدة") =>
        Line(number, (UnitColumns.Code, code), (UnitColumns.NameAr, name), (UnitColumns.ParentCode, parent));

    private static AgencyImportLine Employee(int number, params (string Key, string? Value)[] cells)
    {
        var values = new Dictionary<string, string?>
        {
            [EmployeeColumns.NationalId] = Number,
            [EmployeeColumns.FirstName] = "سامر",
            [EmployeeColumns.FamilyName] = "الأحمد",
            [EmployeeColumns.Gender] = "ذكر",
            [EmployeeColumns.MaritalStatus] = "متزوج",
            [EmployeeColumns.BirthDate] = "1980-03-15",
            [EmployeeColumns.HireDate] = "2010-05-01",
            [EmployeeColumns.UnitCode] = "FIN",
            [EmployeeColumns.JobCode] = "JOB",
            [EmployeeColumns.Cadre] = "موظف تنفيذي",
            [EmployeeColumns.EmploymentType] = "دائم",
            [EmployeeColumns.Regime] = "law50",
            [EmployeeColumns.GradeCode] = "G1",
            [EmployeeColumns.GradeStart] = "2020-01-01",
        };
        foreach (var (key, value) in cells)
            values[key] = value;
        return Line(number, [.. values.Select(v => (v.Key, v.Value))]);
    }

    private static AgencyImportLine Line(int number, params (string Key, string? Value)[] cells) =>
        new(number, new ImportRowContent(cells.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => c.Value!), []));
}
