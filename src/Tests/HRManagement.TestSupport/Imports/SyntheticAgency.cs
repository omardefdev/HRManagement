using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Legal;
using BalanceColumns = HRManagement.Documents.Excel.AgencySheets.OpeningBalances;
using BankColumns = HRManagement.Documents.Excel.AgencySheets.BankConfirmation;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using PayColumns = HRManagement.Documents.Excel.AgencySheets.Pay;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HRManagement.TestSupport.Imports;

/// <summary>The templates as the system issued them: every code in the files is taken from their lists.</summary>
public sealed record SyntheticTemplates(byte[] Agency, byte[] Pay, byte[] Balances, byte[] Bank);

public sealed record SyntheticOptions
{
    public int Employees { get; init; } = 2000;

    public int Units { get; init; } = 120;

    /// <summary>What the units' codes begin with. A second file on the same agency takes another.</summary>
    public string Prefix { get; init; } = "SYN";

    /// <summary>0 to 9: files of two series share no national number and no account.</summary>
    public int Series { get; init; }

    /// <summary>The unit the new ones stand under; the first of the template's list when empty (a new agency has its root alone).</summary>
    public string? Under { get; init; }

    public required DateOnly Today { get; init; }

    /// <summary>One in how many employees is marked «حساب دخول».</summary>
    public int LoginEvery { get; init; } = 100;

    /// <summary>With the wrong rows, whose reasons are in <see cref="SyntheticFile.Faults"/>.</summary>
    public bool WithFaults { get; init; }

    /// <summary>The number of a person whose service ended in the agency.</summary>
    public string? FormerNationalId { get; init; }

    /// <summary>An account that another employee of the agency has.</summary>
    public string? AccountOfAnother { get; init; }
}

public sealed record SyntheticUnit(string Code, string NameAr, string? NameEn, string ParentCode);

public sealed record SyntheticEmployee(
    int Index, string NationalId, string FirstName, string? MiddleName, string FamilyName, string Gender, string? MaritalStatus,
    DateOnly BirthDate, DateOnly HireDate, string UnitCode, string JobCode, string? Cadre, string? EmploymentType, string Regime,
    string GradeCode, DateOnly GradeStart, bool Login, decimal BaseSalary, string? Account, int Entitlement, int Used)
{
    public string FullName => string.Join(' ', new[] { FirstName, MiddleName, FamilyName }.Where(p => !string.IsNullOrEmpty(p)));
}

/// <summary>A reason the report must give: the sheet as the report names it, Excel's row, the column's heading and the sentence.</summary>
public sealed record SyntheticFault(string Part, int Row, string Column, string Reason);

public sealed record SyntheticFile(byte[] Content, IReadOnlyList<SyntheticFault> Faults);

/// <summary>One line of a bank's file.</summary>
public sealed record SyntheticBankLine(string Account, string? HolderName, bool Confirmed);

/// <summary>
/// PLAN-82 (P-15): an agency that does not exist, as the files an agency would fill: units, employees, salaries with accounts, opening
/// balances and a bank's answer, written into the templates the system issued. The names are <see cref="DemoNameBank"/>'s, the national
/// numbers begin with 0820 (no seed has them), the accounts are nobody's and pass the check digits. The same options give the same people.
/// The wrong rows' reasons are written here as sentences, not taken from the product: the acceptance reads them on the pages.
/// </summary>
public sealed partial class SyntheticAgency
{
    public const string BankName = "المصرف التجاري السوري";

    /// <summary>The deepest level a unit may have, and the units of the chain that reaches it from the fourth level.</summary>
    private const int DeepestLevel = 32;
    private const int ChainFromLevel = 4;
    private const int ChainLength = DeepestLevel - ChainFromLevel;

    private const string UnitsPart = "الوحدات";
    private const string EmployeesPart = "الموظفون";
    private const string PayPart = "الراتب";
    private const string AccountPart = "الحساب المصرفي";

    private const string MissingValue = "القيمة مطلوبة.";
    private const string NotInList = "القيمة ليست من قائمة القالب.";
    private const string GradeNotInScale = "الدرجة ليست في سلّم الرواتب النافذ.";

    private static readonly string[] Divisions =
        ["الموارد البشرية", "الشؤون المالية", "الشؤون القانونية", "تقانة المعلومات", "التخطيط", "الرقابة الداخلية", "الخدمات الإدارية", "التدريب"];

    private readonly SyntheticTemplates _templates;
    private readonly SyntheticOptions _options;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _lists;
    private readonly IReadOnlyDictionary<string, (decimal Min, decimal Max)> _scale;
    private readonly IReadOnlyList<PayFault> _payFaults;

    private SyntheticAgency(SyntheticTemplates templates, SyntheticOptions options)
    {
        _templates = templates;
        _options = options;
        _lists = new[] { templates.Agency, templates.Pay, templates.Balances, templates.Bank }
            .SelectMany(ReadLists).GroupBy(l => l.Heading).ToDictionary(g => g.Key, g => g.First().Values);
        _scale = List(PayColumns.Sheet, PayColumns.GradeCode).ToDictionary(CodeOf, BoundsOf, StringComparer.OrdinalIgnoreCase);
        Under = options.Under ?? CodeOf(List(EmployeeColumns.Sheet, EmployeeColumns.UnitCode)[0]);
        Units = [.. MakeUnits()];
        Employees = [.. Enumerable.Range(0, options.Employees).Select(MakeEmployee)];
        _payFaults = options.WithFaults ? [.. MakePayFaults()] : [];
    }

    public string Under { get; }

    public IReadOnlyList<SyntheticUnit> Units { get; }

    /// <summary>The employees of the good rows: those an import makes.</summary>
    public IReadOnlyList<SyntheticEmployee> Employees { get; }

    /// <summary>The employees whose row in the first salary file is wrong, and who are put right in the second.</summary>
    public IReadOnlyList<SyntheticEmployee> CorrectedInSecondPayFile => [.. _payFaults.Select(f => f.Employee)];

    public static SyntheticAgency Create(SyntheticTemplates templates, SyntheticOptions options) => new(templates, options);

    /// <summary>«الوحدات» and «الموظفون».</summary>
    public SyntheticFile AgencyFile()
    {
        var faults = new List<SyntheticFault>();
        var units = Units.Select(u => new Row
        {
            [UnitColumns.Code] = u.Code,
            [UnitColumns.NameAr] = u.NameAr,
            [UnitColumns.NameEn] = u.NameEn,
            [UnitColumns.ParentCode] = u.ParentCode
        }).ToList();
        // A file lists what is under a unit before the unit itself, too.
        if (units.Count > 8)
            (units[0], units[8]) = (units[8], units[0]);
        var refusedUnit = _options.WithFaults ? AddUnitFaults(units, faults) : null;

        var employees = Employees.Select(Cells).ToList();
        if (_options.WithFaults)
            AddEmployeeFaults(employees, faults, refusedUnit!.Value);
        return new SyntheticFile(Fill(_templates.Agency, (UnitColumns.Sheet, units), (EmployeeColumns.Sheet, employees)), faults);
    }

    /// <summary>«الرواتب والحسابات» of every employee.</summary>
    public SyntheticFile PayFile()
    {
        var rows = new List<Row>();
        var faults = new List<SyntheticFault>();
        var wrong = _payFaults.ToDictionary(f => f.Employee.Index);
        foreach (var employee in Employees)
        {
            var row = PayCells(employee);
            if (wrong.TryGetValue(employee.Index, out var fault))
            {
                fault.Spoil(row);
                faults.AddRange(fault.Reasons.Select(r => new SyntheticFault(r.Part, rows.Count + FirstRow, Heading(PayColumns.Sheet, r.Column), r.Reason)));
            }

            rows.Add(row);
        }

        if (_options.WithFaults)
        {
            // The first employee a second time: neither his salary nor an account is taken from the later line.
            var again = PayCells(Employees[0]);
            again[PayColumns.AccountNumber] = AccountOf(_options.Employees + 1);
            foreach (var part in new[] { PayPart, AccountPart })
                faults.Add(new SyntheticFault(part, rows.Count + FirstRow, Heading(PayColumns.Sheet, PayColumns.NationalId), $"الرقم الوطني مكرّر: ورد في السطر {FirstRow}."));
            rows.Add(again);
            // A person nobody added yet: no fault, his line waits.
            var unknown = PayCells(Employees[1]);
            unknown[PayColumns.NationalId] = NumberOf(_options.Employees + 900);
            unknown[PayColumns.AccountNumber] = AccountOf(_options.Employees + 2);
            rows.Add(unknown);
        }

        return new SyntheticFile(Fill(_templates.Pay, (PayColumns.Sheet, rows)), faults);
    }

    /// <summary>The lines the first salary file had wrong, as they should have been.</summary>
    public byte[] CorrectedPayFile() => Fill(_templates.Pay, (PayColumns.Sheet, [.. CorrectedInSecondPayFile.Select(PayCells)]));

    /// <summary>«الأرصدة الافتتاحية»: the annual balance of every employee, for one year.</summary>
    public byte[] BalancesFile(int year)
    {
        var annual = List(BalanceColumns.Sheet, BalanceColumns.LeaveType).First(t => t.Contains("سنوي", StringComparison.Ordinal));
        return Fill(_templates.Balances, (BalanceColumns.Sheet, [.. Employees.Select(e => new Row
        {
            [BalanceColumns.NationalId] = e.NationalId,
            [BalanceColumns.LeaveType] = annual,
            [BalanceColumns.Year] = year.ToString(CultureInfo.InvariantCulture),
            [BalanceColumns.Entitlement] = (decimal)e.Entitlement,
            [BalanceColumns.Used] = (decimal)e.Used
        })]));
    }

    public byte[] BankFile(IEnumerable<SyntheticBankLine> lines) => Fill(_templates.Bank, (BankColumns.Sheet, [.. lines.Select(l => new Row
    {
        [BankColumns.AccountNumber] = l.Account,
        [BankColumns.HolderName] = l.HolderName,
        [BankColumns.Confirmed] = l.Confirmed ? AgencySheets.Yes : AgencySheets.No
    })]));

    /// <summary>An account of the series that no row of its files has.</summary>
    public string UnknownAccount() => AccountOf(_options.Employees + 3);

    // ---------------------------------------------------------------- people and units

    private IEnumerable<SyntheticUnit> MakeUnits()
    {
        var chain = _options.WithFaults && _options.Units >= 100 ? ChainLength : 0;
        var tree = _options.Units - chain;
        for (var i = 0; i < tree; i++)
        {
            var division = Divisions[i % Divisions.Length];
            var name = i < 8 ? $"مديرية {division}" : i < 40 ? $"قسم {division} {i}" : $"شعبة {division} {i}";
            yield return new SyntheticUnit(UnitCode(i), name, i % 3 == 0 ? $"Unit {i}" : null, i < 8 ? Under : UnitCode((i - 8) / 4));
        }

        // The first unit of the fourth level (the agency's root is the first) and a line of units under it, down to the deepest level.
        for (var i = 0; i < chain; i++)
            yield return new SyntheticUnit(UnitCode(tree + i), $"شعبة متسلسلة {i + 1}", null, UnitCode(i == 0 ? 40 : tree + i - 1));
    }

    private SyntheticEmployee MakeEmployee(int i)
    {
        var person = DemoNameBank.BuildPerson(i + (_options.Series * 317));
        var age = 24 + (i % 33);
        // One of the first file is above sixty: that is said, and he is added.
        var birth = _options.WithFaults && i == 5 ? _options.Today.AddYears(-61) : _options.Today.AddYears(-age).AddDays(-(i % 300) - 1);
        var hire = birth.AddYears(22 + (i % (age - 23)));
        var served = _options.Today.DayNumber - hire.DayNumber;
        var grades = List(EmployeeColumns.Sheet, EmployeeColumns.GradeCode).Select(CodeOf).Where(_scale.ContainsKey).ToList();
        if (grades.Count == 0)
            throw new InvalidOperationException("The templates offer no grade that both the reference and the salary scale have.");
        var regimes = List(EmployeeColumns.Sheet, EmployeeColumns.Regime).Where(r => ServiceRegimeToPayrollMapper.MapToPayrollCode(CodeOf(r)) is not null).ToList();
        var genders = List(EmployeeColumns.Sheet, EmployeeColumns.Gender);
        var grade = grades[i % grades.Count];
        var (min, max) = _scale[grade];
        return new SyntheticEmployee(
            i, NumberOf(i), person.First, person.Middle, person.Last,
            genders.First(g => g == (person.IsFemale ? "أنثى" : "ذكر")),
            i % 9 == 0 ? null : Pick(EmployeeColumns.Sheet, EmployeeColumns.MaritalStatus, i),
            birth, hire,
            Units[i % Units.Count].Code,
            CodeOf(Pick(EmployeeColumns.Sheet, EmployeeColumns.JobCode, i)),
            i % 15 == 0 ? Pick(EmployeeColumns.Sheet, EmployeeColumns.Cadre, i / 15) : null,
            null,
            CodeOf(regimes[i % 20 == 19 ? regimes.Count - 1 : 0]),
            grade,
            hire.AddDays(served / 4 * (i % 4)),
            i % _options.LoginEvery == 0,
            Salary(min, max, i),
            i % 10 == 9 ? null : AccountOf(i),
            Entitlement: 30, Used: i % 21);
    }

    /// <summary>A salary inside the grade's limits, on whole hundreds where the limits leave room for them.</summary>
    private static decimal Salary(decimal min, decimal max, int i)
    {
        if (max <= 0)
            max = Math.Max(min, 1_000_000m);
        var salary = decimal.Round((min + ((max - min) * (i % 7) / 7m)) / 100m, 0) * 100m;
        return salary >= min && salary <= max && salary > 0 ? salary : Math.Max(min, 1m);
    }

    private string UnitCode(int i) => $"{_options.Prefix}-{(i + 1).ToString("D3", CultureInfo.InvariantCulture)}";

    private string NumberOf(int i) => string.Create(CultureInfo.InvariantCulture, $"0820{_options.Series}{i:D6}");

    /// <summary>«SY», two check digits (ISO 7064, mod 97-10) and twenty digits that begin with 8200: no bank has given one of these.</summary>
    private string AccountOf(int i)
    {
        var number = string.Create(CultureInfo.InvariantCulture, $"8200{_options.Series}{i:D15}");
        var remainder = 0;
        foreach (var c in number + "283400")
            remainder = ((remainder * 10) + (c - '0')) % 97;
        return string.Create(CultureInfo.InvariantCulture, $"SY{98 - remainder:D2}{number}");
    }

    // ---------------------------------------------------------------- the rows

    private const int FirstRow = 2;

    /// <summary>A formula, where a value belongs.</summary>
    private sealed record Formula(string Text);

    /// <summary>A line's cells by the column's key: a text, a <see cref="DateOnly"/>, a <see cref="decimal"/>, a <see cref="Formula"/> or nothing.</summary>
    private sealed class Row : Dictionary<string, object?>
    {
        public Row With(string key, object? value) => new(this) { [key] = value };

        public Row()
        {
        }

        private Row(Row other) : base(other)
        {
        }
    }

    private Row Cells(SyntheticEmployee e)
    {
        // Half of the people chose from the lists, the others typed the code; one in seven dates is a text.
        var typed = e.Index % 2 == 0;
        return new Row
        {
            [EmployeeColumns.NationalId] = e.NationalId,
            [EmployeeColumns.FirstName] = e.FirstName,
            [EmployeeColumns.MiddleName] = e.MiddleName,
            [EmployeeColumns.FamilyName] = e.FamilyName,
            [EmployeeColumns.Gender] = e.Gender,
            [EmployeeColumns.MaritalStatus] = e.MaritalStatus,
            [EmployeeColumns.BirthDate] = e.Index % 7 == 3 ? e.BirthDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : e.BirthDate,
            [EmployeeColumns.HireDate] = e.Index % 7 == 4 ? e.HireDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : e.HireDate,
            [EmployeeColumns.UnitCode] = e.UnitCode,
            [EmployeeColumns.JobCode] = typed ? e.JobCode : Listed(EmployeeColumns.JobCode, e.JobCode),
            [EmployeeColumns.Cadre] = e.Cadre,
            [EmployeeColumns.EmploymentType] = e.EmploymentType,
            [EmployeeColumns.Regime] = typed ? e.Regime : Listed(EmployeeColumns.Regime, e.Regime),
            [EmployeeColumns.GradeCode] = typed ? e.GradeCode : Listed(EmployeeColumns.GradeCode, e.GradeCode),
            [EmployeeColumns.GradeStart] = e.GradeStart,
            [EmployeeColumns.LoginAccount] = e.Login ? AgencySheets.Yes : null
        };

        string Listed(string column, string code) =>
            List(EmployeeColumns.Sheet, column).First(v => string.Equals(CodeOf(v), code, StringComparison.OrdinalIgnoreCase));
    }

    private static Row PayCells(SyntheticEmployee e) => new()
    {
        [PayColumns.NationalId] = e.NationalId,
        [PayColumns.GradeCode] = e.GradeCode,
        [PayColumns.BaseSalary] = e.BaseSalary,
        [PayColumns.AccountNumber] = e.Account,
        [PayColumns.Bank] = e.Account is null ? null : BankName,
        [PayColumns.HolderName] = e.Account is null ? null : e.FullName
    };

    // ---------------------------------------------------------------- what is wrong in them

    /// <summary>The units' wrong lines; answers the refused unit an employee stands in, with its line.</summary>
    private (string Code, int Row)? AddUnitFaults(List<Row> units, List<SyntheticFault> faults)
    {
        void Add(Row row, string column, string reason)
        {
            faults.Add(new SyntheticFault(UnitsPart, units.Count + FirstRow, Heading(UnitColumns.Sheet, column), reason));
            units.Add(row);
        }

        Row Unit(string code, string? parent) => new()
        {
            [UnitColumns.Code] = $"{_options.Prefix}-{code}",
            [UnitColumns.NameAr] = $"وحدة خاطئة {code}",
            [UnitColumns.ParentCode] = parent
        };

        var firstRow = units.FindIndex(u => (string)u[UnitColumns.Code]! == Units[0].Code) + FirstRow;
        Add(Unit("X1", Under).With(UnitColumns.Code, Units[0].Code), UnitColumns.Code, $"رمز الوحدة مكرّر: ورد في السطر {firstRow}.");
        Add(Unit("X2", Under).With(UnitColumns.NameAr, null), UnitColumns.NameAr, MissingValue);
        Add(Unit("X3", null), UnitColumns.ParentCode, "للجهة وحدة عليا قائمة. اكتب رمز الوحدة الأم، أو رمز الجهة نفسه لهذا السطر.");
        Add(Unit("X4", $"{_options.Prefix}-X4"), UnitColumns.ParentCode, "الوحدة تقع تحت نفسها: سلسلة الوحدات الأم حلقة.");
        Add(Unit("X5", $"{_options.Prefix}-NONE"), UnitColumns.ParentCode, "الوحدة الأم غير موجودة في الملف ولا في الجهة.");
        var orphan = units.Count - 1 + FirstRow;
        Add(Unit("X6", $"{_options.Prefix}-X5"), UnitColumns.ParentCode, $"الوحدة الأم مرفوضة (السطر {orphan} من «الوحدات»).");
        if (_options.Units >= 100)
            Add(Unit("X7", Units[^1].Code), UnitColumns.ParentCode, $"الوحدة أعمق من {DeepestLevel} مستوى.");
        return ($"{_options.Prefix}-X5", orphan);
    }

    private void AddEmployeeFaults(List<Row> employees, List<SyntheticFault> faults, (string Code, int Row) refusedUnit)
    {
        var today = _options.Today;
        var next = _options.Employees;

        void Add(string column, object? value, params (string Column, string Reason)[] reasons)
        {
            // A good line of a person nobody has, spoiled in one cell.
            var number = next++;
            var good = MakeEmployee(number) with { Login = false };
            faults.AddRange(reasons.Select(r => new SyntheticFault(EmployeesPart, employees.Count + FirstRow, Heading(EmployeeColumns.Sheet, r.Column), r.Reason)));
            employees.Add(Cells(good).With(column, value));
        }

        void Spoil(string column, object? value, string reason) => Add(column, value, (column, reason));

        Spoil(EmployeeColumns.NationalId, Employees[0].NationalId, $"الرقم الوطني مكرّر: ورد في السطر {FirstRow}.");
        Spoil(EmployeeColumns.NationalId, NumberOf(next)[1..], "الرقم الوطني عشر خانات: يحذف Excel الصفر من أول العمود الرقمي. اجعل العمود نصاً واكتب الرقم كاملاً.");
        Spoil(EmployeeColumns.NationalId, NumberOf(next)[..8] + "ABC", "الرقم الوطني إحدى عشرة خانة من الأرقام.");
        if (_options.FormerNationalId is { } former)
            Spoil(EmployeeColumns.NationalId, former, "انتهت خدمة هذا الشخص هنا: يعود بتعيين جديد، لا بملف.");
        Spoil(EmployeeColumns.FamilyName, null, MissingValue);
        Spoil(EmployeeColumns.FirstName, new Formula("1+1"), "الخلية معادلة: ألصق قيمتها.");
        Spoil(EmployeeColumns.MiddleName, new string('ن', 101), "النص أطول من 100 حرفاً.");
        Spoil(EmployeeColumns.Gender, "غير ذلك", NotInList);
        Spoil(EmployeeColumns.BirthDate, "31-12-1990", "التاريخ غير مقروء: اكتبه بالشكل 2001-12-31 أو 31/12/2001.");
        Spoil(EmployeeColumns.BirthDate, today.AddDays(30), "تاريخ الميلاد في المستقبل.");
        Add(EmployeeColumns.HireDate, today.AddDays(30),
            (EmployeeColumns.HireDate, "تاريخ التعيين في المستقبل."), (EmployeeColumns.GradeStart, "بداية الدرجة قبل تاريخ التعيين."));
        Spoil(EmployeeColumns.HireDate, MakeEmployee(next).BirthDate.AddYears(14), "تاريخ التعيين قبل بلوغ خمس عشرة سنة: راجع تاريخي الميلاد والتعيين.");
        Spoil(EmployeeColumns.GradeStart, MakeEmployee(next).HireDate.AddDays(-1), "بداية الدرجة قبل تاريخ التعيين.");
        Spoil(EmployeeColumns.GradeStart, today.AddDays(30), "بداية الدرجة في المستقبل.");
        Spoil(EmployeeColumns.UnitCode, $"{_options.Prefix}-NONE", "الوحدة غير موجودة في الملف ولا في الجهة.");
        Spoil(EmployeeColumns.UnitCode, refusedUnit.Code, $"وحدته مرفوضة (السطر {refusedUnit.Row} من «الوحدات»).");
        Spoil(EmployeeColumns.JobCode, "NO-SUCH-JOB", "الوظيفة غير موجودة في فهرس وظائف الجهة أو غير نشطة.");
        Spoil(EmployeeColumns.Regime, "no-such-regime", "نظام الخدمة غير موجود.");
        Spoil(EmployeeColumns.GradeCode, "NO-GRADE", "الدرجة غير موجودة في المرجع الوطني أو غير نشطة. تُضاف من «المرجع الوطني» ← «الدرجات».");
        // The reference can hold a grade that no salary scale has.
        if (List(EmployeeColumns.Sheet, EmployeeColumns.GradeCode).Select(CodeOf).FirstOrDefault(g => !_scale.ContainsKey(g)) is { } unscaled)
            Spoil(EmployeeColumns.GradeCode, unscaled, GradeNotInScale);
    }

    /// <summary>What is wrong in one employee's salary line, in the parts it is wrong for.</summary>
    private sealed record PayFault(SyntheticEmployee Employee, Action<Row> Spoil, (string Part, string Column, string Reason)[] Reasons);

    /// <summary>One line for each reason, of the last employees that have an account.</summary>
    private IEnumerable<PayFault> MakePayFaults()
    {
        var paid = Employees.Reverse().Where(e => e.Account is not null).ToList();
        // Only a grade with an upper limit has a salary above it.
        var limited = paid.Find(e => _scale[e.GradeCode].Max > 0) ?? throw new InvalidOperationException("No grade of the template's list has an upper limit.");
        var people = new Queue<SyntheticEmployee>(paid.Where(e => e != limited));

        PayFault Fault(string column, Func<SyntheticEmployee, object?> value, params (string Part, string Column, string Reason)[] reasons)
        {
            var employee = people.Dequeue();
            return new PayFault(employee, row => row[column] = value(employee), reasons);
        }

        var (min, max) = _scale[limited.GradeCode];
        yield return new PayFault(limited, row => row[PayColumns.BaseSalary] = max + 1, [(PayPart, PayColumns.BaseSalary,
            string.Create(CultureInfo.InvariantCulture, $"الراتب المقترح خارج حدود الدرجة {limited.GradeCode}: الحد الأدنى {min:0.##} والحد الأعلى {max:0.##}"))]);
        yield return Fault(PayColumns.BaseSalary, _ => -5m, (PayPart, PayColumns.BaseSalary, "الراتب الأساسي رقم موجب بمنزلتين عشريتين على الأكثر."));
        yield return Fault(PayColumns.BaseSalary, _ => "راتب", (PayPart, PayColumns.BaseSalary, "القيمة ليست رقماً."));
        yield return Fault(PayColumns.GradeCode, _ => "NO-GRADE", (PayPart, PayColumns.GradeCode, GradeNotInScale), (PayPart, PayColumns.GradeCode, NotHisGrade));

        // Another grade of the scale: the line that slipped by one. Its salary is inside that grade's limits, so only the grade is wrong.
        var slipped = people.Dequeue();
        var other = _scale.Keys.First(g => !string.Equals(g, slipped.GradeCode, StringComparison.OrdinalIgnoreCase));
        yield return new PayFault(slipped, row =>
        {
            row[PayColumns.GradeCode] = other;
            row[PayColumns.BaseSalary] = Salary(_scale[other].Min, _scale[other].Max, 0);
        }, [(PayPart, PayColumns.GradeCode, NotHisGrade)]);

        yield return Fault(PayColumns.AccountNumber, e => e.Account![..3] + (e.Account[3] == '9' ? '8' : (char)(e.Account[3] + 1)) + e.Account[4..],
            (AccountPart, PayColumns.AccountNumber, "رقم IBAN غير صحيح: خانتا التحقق لا تطابقان الرقم"));
        yield return Fault(PayColumns.AccountNumber, _ => Employees[0].Account, (AccountPart, PayColumns.AccountNumber, $"رقم الحساب مكرّر: ورد في السطر {FirstRow}."));
        yield return Fault(PayColumns.Bank, _ => null, (AccountPart, PayColumns.Bank, "اسم المصرف إلزامي"));
        if (_options.AccountOfAnother is { } taken)
            yield return Fault(PayColumns.AccountNumber, _ => taken, (AccountPart, PayColumns.AccountNumber, "هذا الحساب مسجَّل لموظف آخر."));
    }

    private const string NotHisGrade = "الدرجة غير درجة الموظف في سجله الوظيفي: راجع السطر، فقد يكون لموظف آخر.";

    // ---------------------------------------------------------------- the templates

    private IReadOnlyList<string> List(SheetDefinition sheet, string column) =>
        _lists.TryGetValue(ListHeading(sheet, column), out var values) && values.Count > 0
            ? values
            : throw new InvalidOperationException($"The template's list «{ListHeading(sheet, column)}» is empty.");

    private string Pick(SheetDefinition sheet, string column, int i) => List(sheet, column) is var values ? values[i % values.Count] : "";

    private static string Heading(SheetDefinition sheet, string column) => sheet.Column(column).Heading;

    private static string ListHeading(SheetDefinition sheet, string column) => $"{sheet.Name}: {Heading(sheet, column)}";

    /// <summary>What a cell of a list means: what stands before the long dash.</summary>
    private static string CodeOf(string listed) =>
        listed.IndexOf(ListValue.Separator, StringComparison.Ordinal) is var at and > 0 ? listed[..at].TrimEnd() : listed;

    [GeneratedRegex(@"\((?:من (?<min>\d+(?:\.\d+)?))? ?(?:إلى (?<max>\d+(?:\.\d+)?))?\)$")]
    private static partial Regex Bounds();

    private static (decimal Min, decimal Max) BoundsOf(string listed)
    {
        var match = Bounds().Match(listed);
        return (Read("min"), Read("max"));

        decimal Read(string name) => match.Groups[name] is { Success: true } g ? decimal.Parse(g.Value, CultureInfo.InvariantCulture) : 0m;
    }

    private static IEnumerable<(string Heading, IReadOnlyList<string> Values)> ReadLists(byte[] template)
    {
        using var workbook = new XLWorkbook(new MemoryStream(template, writable: false));
        var lists = workbook.Worksheet(ExcelTemplateBuilder.ListsSheetName);
        return [.. lists.ColumnsUsed(XLCellsUsedOptions.Contents).Select(c =>
            (c.Cell(1).GetText(), (IReadOnlyList<string>)[.. c.CellsUsed(XLCellsUsedOptions.Contents).Skip(1).Select(x => x.GetText())]))];
    }

    /// <summary>The template with the rows written under its headings.</summary>
    private static byte[] Fill(byte[] template, params (SheetDefinition Sheet, List<Row> Rows)[] sheets)
    {
        using var workbook = new XLWorkbook(new MemoryStream(template, writable: false));
        foreach (var (definition, rows) in sheets)
        {
            var sheet = workbook.Worksheet(definition.Name);
            var columns = definition.Columns.ToDictionary(c => c.Key,
                c => sheet.Row(1).CellsUsed(XLCellsUsedOptions.Contents).Single(cell => cell.GetText() == c.TemplateHeading).Address.ColumnNumber);
            for (var i = 0; i < rows.Count; i++)
            {
                foreach (var (key, value) in rows[i])
                {
                    var cell = sheet.Cell(i + FirstRow, columns[key]);
                    switch (value)
                    {
                        case null:
                            break;
                        case Formula formula:
                            cell.FormulaA1 = formula.Text;
                            break;
                        case DateOnly date:
                            cell.Value = date.ToDateTime(TimeOnly.MinValue);
                            break;
                        case decimal number:
                            cell.Value = number;
                            break;
                        default:
                            cell.Value = (string)value;
                            break;
                    }
                }
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
