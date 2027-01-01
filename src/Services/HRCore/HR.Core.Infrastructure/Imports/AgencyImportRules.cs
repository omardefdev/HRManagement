using System.Globalization;
using HR.Core.Domain.Services;
using HRManagement.Documents.Excel;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.Localization;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using EmploymentType = HRManagement.SharedKernel.Enums.EmploymentType;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HR.Core.Infrastructure.Imports;

/// <summary>A row of the file: Excel's number and what it holds.</summary>
public sealed record AgencyImportLine(int Number, ImportRowContent Content);

/// <summary>What the check says of one row.</summary>
public record ImportVerdict(ImportRowResult Result, IReadOnlyList<ImportRowNote> Notes, Guid? SubjectId = null);

/// <summary>An employee's row whose every cell was read and accepted.</summary>
public sealed record EmployeeDraft(
    string NationalId, string FirstName, string? MiddleName, string FamilyName, Gender Gender, MaritalStatus MaritalStatus,
    DateOnly BirthDate, DateOnly HireDate, string UnitCode, string JobCode, EmployeeCadre Cadre, EmploymentType EmploymentType,
    string RegimeId, string GradeCode, DateOnly GradeStart, bool LoginAccount)
{
    public string FullName => Join(FirstName, MiddleName, FamilyName);

    public static string Join(params string?[] parts) => string.Join(' ', parts.Where(p => !string.IsNullOrEmpty(p)));
}

public sealed record EmployeeVerdict(ImportRowResult Result, IReadOnlyList<ImportRowNote> Notes, Guid? SubjectId = null, EmployeeDraft? Draft = null)
    : ImportVerdict(Result, Notes, SubjectId);

/// <summary>
/// The units of a file, judged. <see cref="ByCode"/>: the first row of each code. <see cref="RootTakesName"/>: the present root's row names it
/// otherwise than today.
/// </summary>
public sealed record UnitsCheck(
    IReadOnlyDictionary<int, ImportVerdict> Verdicts, IReadOnlyDictionary<string, AgencyImportLine> ByCode, bool RootTakesName)
{
    public static readonly UnitsCheck None =
        new(new Dictionary<int, ImportVerdict>(), new Dictionary<string, AgencyImportLine>(), false);
}

/// <summary>
/// PLAN-82 (P-6): the rules of the units and the employees, as functions of a file's rows and of what the agency holds. The check runs them
/// over the whole file; each step of the application runs them again over its rows. A reason never repeats what a cell holds.
/// </summary>
public static class AgencyImportRules
{
    public const int YoungestHireAge = EmployeeDateRules.YoungestHireAge;
    public const int LateAge = 60;

    public const string ParentUnknown = "الوحدة الأم غير موجودة في الملف ولا في الجهة.";
    public const string Cycle = "الوحدة تقع تحت نفسها: سلسلة الوحدات الأم حلقة.";
    public const string RootNotMoved = "هذه وحدة الجهة العليا: لا تُجعل تحت وحدة أخرى.";
    public const string RootTakesNameNote = "تأخذ الجهة الاسم الوارد في الملف.";
    public const string OtherParentNote = "الوحدة موجودة تحت وحدة أخرى: لا ينقلها الملف.";
    public const string ServiceEnded = "انتهت خدمة هذا الشخص هنا: يعود بتعيين جديد، لا بملف.";
    public const string BirthInFuture = EmployeeDateRules.BirthInFuture;
    public const string HireInFuture = "تاريخ التعيين في المستقبل.";
    public const string HireTooEarly = EmployeeDateRules.HireTooEarly;
    public const string GradeBeforeHire = "بداية الدرجة قبل تاريخ التعيين.";
    public const string GradeInFuture = "بداية الدرجة في المستقبل.";
    public const string UnitUnknown = "الوحدة غير موجودة في الملف ولا في الجهة.";
    public const string JobUnknown = "الوظيفة غير موجودة في فهرس وظائف الجهة أو غير نشطة.";
    public const string GradeUnknown = "الدرجة غير موجودة في المرجع الوطني أو غير نشطة. تُضاف من «المرجع الوطني» ← «الدرجات».";
    public const string GradeNotInScale = "الدرجة ليست في سلّم الرواتب النافذ.";
    public const string NotInList = "القيمة ليست من قائمة القالب.";
    public const string LateAgeNote = "عمره فوق الستين.";
    public const string JobOfOtherGradeNote = "درجة الوظيفة في الفهرس غير هذه الدرجة.";
    public const string RegimeWithoutPayrollNote = "ليس لهذا النظام رمز في الرواتب: لا تحسب الرواتب صاحبه حتى يُعرَّف.";
    public const string AddedMeanwhile = "أُضيف أثناء التطبيق.";

    public static string TooLong(int limit) => $"النص أطول من {limit} حرفاً.";

    public static string CodeTwice(int first) => $"رمز الوحدة مكرّر: ورد في السطر {first}.";

    public static string SecondRoot(int first) => $"للجهة وحدة عليا واحدة، وهي في السطر {first}. اكتب رمز الوحدة الأم.";

    public static string NumberTwice(int first) => $"الرقم الوطني مكرّر: ورد في السطر {first}.";

    public static string ParentRefused(int row) => $"الوحدة الأم مرفوضة (السطر {row} من «الوحدات»).";

    public static string UnitRefused(int row) => $"وحدته مرفوضة (السطر {row} من «الوحدات»).";

    public const string RootExists = "للجهة وحدة عليا قائمة. اكتب رمز الوحدة الأم، أو رمز الجهة نفسه لهذا السطر.";

    public static readonly string TooDeep = $"الوحدة أعمق من {OrgUnitPathService.MaxDepth} مستوى.";

    public static UnitsCheck CheckUnits(IReadOnlyList<AgencyImportLine> lines, IReadOnlyDictionary<string, KnownUnit> present)
    {
        var byCode = new Dictionary<string, AgencyImportLine>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            if (line.Content[UnitColumns.Code] is { } code)
                byCode.TryAdd(code, line);
        }

        var hasRoot = present.Values.Any(u => u.ParentCode is null);
        // Without a root here, the first row that names no parent is the agency's.
        var fileRoot = hasRoot
            ? null
            : lines.FirstOrDefault(l => l.Content[UnitColumns.ParentCode] is null && l.Content.Faults.Count == 0 && OwnFaults(l).Count == 0);

        var verdicts = new Dictionary<int, ImportVerdict>();
        var depths = new Dictionary<int, int>();
        var underWay = new HashSet<int>();
        var rootTakesName = false;
        foreach (var line in lines)
            Judge(line);
        return new UnitsCheck(verdicts, byCode, rootTakesName);

        ImportVerdict Judge(AgencyImportLine line)
        {
            if (verdicts.TryGetValue(line.Number, out var known))
                return known;
            underWay.Add(line.Number);
            var verdict = Decide(line);
            underWay.Remove(line.Number);
            return verdicts[line.Number] = verdict;
        }

        ImportVerdict Decide(AgencyImportLine line)
        {
            var code = line.Content[UnitColumns.Code];
            if (code is not null && byCode[code] is var first && first.Number != line.Number)
                return Refuse(UnitColumns.Code, CodeTwice(first.Number));
            if (code is not null && present.TryGetValue(code, out var unit))
                return Existing(line, unit);

            var faults = line.Content.Faults.Concat(OwnFaults(line)).ToList();
            if (faults.Count > 0)
                return new ImportVerdict(ImportRowResult.Refused, faults);

            if (line.Content[UnitColumns.ParentCode] is not { } parentCode)
            {
                if (hasRoot)
                    return Refuse(UnitColumns.ParentCode, RootExists);
                if (fileRoot!.Number != line.Number)
                    return Refuse(UnitColumns.ParentCode, SecondRoot(fileRoot.Number));
                depths[line.Number] = 1;
                return new ImportVerdict(ImportRowResult.New, []);
            }

            int depth;
            if (present.TryGetValue(parentCode, out var presentParent))
                depth = presentParent.Depth + 1;
            else if (!byCode.TryGetValue(parentCode, out var parentLine))
                return Refuse(UnitColumns.ParentCode, ParentUnknown);
            else if (underWay.Contains(parentLine.Number))
                return Refuse(UnitColumns.ParentCode, Cycle);
            else if (Judge(parentLine).Result == ImportRowResult.Refused)
                return Refuse(UnitColumns.ParentCode, ParentRefused(parentLine.Number));
            else
                depth = depths[parentLine.Number] + 1;

            if (depth > OrgUnitPathService.MaxDepth)
                return Refuse(UnitColumns.ParentCode, TooDeep);
            depths[line.Number] = depth;
            return new ImportVerdict(ImportRowResult.New, []);
        }

        ImportVerdict Existing(AgencyImportLine line, KnownUnit unit)
        {
            var notes = new List<ImportRowNote>();
            var parentCode = line.Content[UnitColumns.ParentCode];
            if (unit.ParentCode is null)
            {
                if (parentCode is not null)
                    notes.Add(Note(UnitColumns.ParentCode, RootNotMoved, warning: true));
                else if (OwnFaults(line).Count == 0 && line.Content[UnitColumns.NameAr] is { } name
                         && (name != unit.NameAr || (line.Content[UnitColumns.NameEn] ?? unit.NameEn) != unit.NameEn))
                {
                    rootTakesName = true;
                    notes.Add(Note(UnitColumns.NameAr, RootTakesNameNote, warning: true));
                }
            }
            else if (parentCode is not null && !string.Equals(parentCode, unit.ParentCode, StringComparison.OrdinalIgnoreCase))
            {
                notes.Add(Note(UnitColumns.ParentCode, OtherParentNote, warning: true));
            }

            return new ImportVerdict(ImportRowResult.Existing, notes, unit.Id);
        }

        static ImportVerdict Refuse(string key, string reason) => new(ImportRowResult.Refused, [Note(key, reason)]);

        static List<ImportRowNote> OwnFaults(AgencyImportLine line)
        {
            var faults = new List<ImportRowNote>();
            Limit(UnitColumns.Code, 50);
            Limit(UnitColumns.NameAr, 200);
            Limit(UnitColumns.NameEn, 200);
            return faults;

            void Limit(string key, int limit)
            {
                if (line.Content[key] is { } value && value.Length > limit)
                    faults.Add(Note(key, TooLong(limit)));
            }
        }

        static ImportRowNote Note(string key, string text, bool warning = false) => new(UnitColumns.Sheet.Column(key).Heading, text, warning);
    }

    /// <summary>The employees' rows: each with everything that refuses it, so one look at the report mends the row.</summary>
    public static IReadOnlyDictionary<int, EmployeeVerdict> CheckEmployees(
        IReadOnlyList<AgencyImportLine> lines, UnitsCheck units, AgencyReference reference)
    {
        var firstRows = new Dictionary<string, int>(StringComparer.Ordinal);
        return lines.ToDictionary(l => l.Number, Decide);

        EmployeeVerdict Decide(AgencyImportLine line)
        {
            var content = line.Content;
            var notes = content.Faults.ToList();
            if (content[EmployeeColumns.NationalId] is { } nationalId)
            {
                if (ImportNationalId.Refusal(nationalId) is { } refusal)
                {
                    Refuse(EmployeeColumns.NationalId, refusal);
                }
                else
                {
                    var hash = ImportNationalId.Hash(nationalId);
                    if (!firstRows.TryAdd(hash, line.Number))
                        return Only(NumberTwice(firstRows[hash]));
                    if (reference.People.TryGetValue(hash, out var person))
                        return person.InService ? new EmployeeVerdict(ImportRowResult.Existing, [], person.Id) : Only(ServiceEnded);
                }
            }

            Limit(EmployeeColumns.FirstName, 100);
            Limit(EmployeeColumns.MiddleName, 100);
            Limit(EmployeeColumns.FamilyName, 100);
            if (EmployeeDraft.Join(content[EmployeeColumns.FirstName], content[EmployeeColumns.MiddleName], content[EmployeeColumns.FamilyName]).Length > 300)
                Refuse(EmployeeColumns.FirstName, TooLong(300));
            var gender = OneOf<Gender>(EmployeeColumns.Gender, null);
            var marital = OneOf<MaritalStatus>(EmployeeColumns.MaritalStatus, MaritalStatus.Single);
            var cadre = OneOf<EmployeeCadre>(EmployeeColumns.Cadre, EmployeeCadre.Executive);
            var type = OneOf<EmploymentType>(EmployeeColumns.EmploymentType, EmploymentType.Permanent);
            var login = content[EmployeeColumns.LoginAccount];
            if (login is not (null or AgencySheets.Yes or AgencySheets.No))
                Refuse(EmployeeColumns.LoginAccount, NotInList);

            var (birth, hire, gradeStart) = (Date(EmployeeColumns.BirthDate), Date(EmployeeColumns.HireDate), Date(EmployeeColumns.GradeStart));
            if (EmployeeDateRules.BirthRefusal(birth, reference.Today) is { } birthRefusal)
                Refuse(EmployeeColumns.BirthDate, birthRefusal);
            if (hire > reference.Today)
                Refuse(EmployeeColumns.HireDate, HireInFuture);
            else if (EmployeeDateRules.HireRefusal(birth, hire, reference.Today) is { } hireRefusal)
                Refuse(EmployeeColumns.HireDate, hireRefusal);
            if (gradeStart > reference.Today)
                Refuse(EmployeeColumns.GradeStart, GradeInFuture);
            else if (gradeStart < hire)
                Refuse(EmployeeColumns.GradeStart, GradeBeforeHire);
            if (birth is { } birthDate && birthDate < reference.Today.AddYears(-LateAge))
                Warn(EmployeeColumns.BirthDate, LateAgeNote);

            var unitCode = content[EmployeeColumns.UnitCode];
            if (unitCode is not null && !reference.Units.ContainsKey(unitCode))
            {
                if (!units.ByCode.TryGetValue(unitCode, out var unitLine))
                    Refuse(EmployeeColumns.UnitCode, UnitUnknown);
                else if (units.Verdicts[unitLine.Number].Result == ImportRowResult.Refused)
                    Refuse(EmployeeColumns.UnitCode, UnitRefused(unitLine.Number));
            }

            var jobCode = content[EmployeeColumns.JobCode];
            KnownJob? job = null;
            if (jobCode is not null && !reference.Jobs.TryGetValue(jobCode, out job))
                Refuse(EmployeeColumns.JobCode, JobUnknown);

            var regime = content[EmployeeColumns.Regime];
            if (regime is not null)
            {
                if (!reference.Regimes.TryGetValue(regime, out var regimeRefusal))
                    regimeRefusal = ServiceRegimeRules.NotFoundMessage;
                if (regimeRefusal is not null)
                    Refuse(EmployeeColumns.Regime, regimeRefusal);
                else if (ServiceRegimeToPayrollMapper.MapToPayrollCode(regime.ToLowerInvariant()) is null)
                    Warn(EmployeeColumns.Regime, RegimeWithoutPayrollNote);
            }

            var gradeCode = content[EmployeeColumns.GradeCode];
            if (gradeCode is not null)
            {
                if (!reference.Grades.TryGetValue(gradeCode, out var gradeRefusal))
                    gradeRefusal = GradeUnknown;
                if (gradeRefusal is not null)
                    Refuse(EmployeeColumns.GradeCode, gradeRefusal);
                else if (job is { GradeCode: { Length: > 0 } jobGrade } && !string.Equals(jobGrade, gradeCode, StringComparison.OrdinalIgnoreCase))
                    Warn(EmployeeColumns.GradeCode, JobOfOtherGradeNote);
            }

            if (notes.Any(n => !n.Warning))
                return new EmployeeVerdict(ImportRowResult.Refused, notes);

            var draft = new EmployeeDraft(
                content[EmployeeColumns.NationalId]!, content[EmployeeColumns.FirstName]!, content[EmployeeColumns.MiddleName],
                content[EmployeeColumns.FamilyName]!, gender!.Value, marital!.Value, birth!.Value, hire!.Value, unitCode!, jobCode!,
                cadre!.Value, type!.Value, regime!, gradeCode!, gradeStart!.Value, login == AgencySheets.Yes);
            return new EmployeeVerdict(ImportRowResult.New, notes, null, draft);

            EmployeeVerdict Only(string reason) =>
                new(ImportRowResult.Refused, [new(Heading(EmployeeColumns.NationalId), reason)]);

            void Refuse(string key, string reason) => notes.Add(new(Heading(key), reason));

            void Warn(string key, string text) => notes.Add(new(Heading(key), text, Warning: true));

            void Limit(string key, int limit)
            {
                if (content[key] is { } value && value.Length > limit)
                    Refuse(key, TooLong(limit));
            }

            DateOnly? Date(string key) =>
                content[key] is { } value ? DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

            // The value as the lists of the product name it. An unreadable or missing mandatory cell already has its own fault.
            T? OneOf<T>(string key, T? whenEmpty) where T : struct, Enum
            {
                if (content[key] is not { } name)
                    return whenEmpty;
                if (EnumNames<T>.ByName.TryGetValue(name, out var value))
                    return value;
                Refuse(key, NotInList);
                return null;
            }
        }

        static string Heading(string key) => EmployeeColumns.Sheet.Column(key).Heading;
    }
}

/// <summary>A list's Arabic names back to their values: the names a template offers are the ones the pages show.</summary>
public static class EnumNames<T> where T : struct, Enum
{
    public static readonly IReadOnlyDictionary<string, T> ByName =
        Enum.GetValues<T>().ToDictionary(v => EnumDisplayExtensions.GetDisplayName(v), StringComparer.Ordinal);
}
