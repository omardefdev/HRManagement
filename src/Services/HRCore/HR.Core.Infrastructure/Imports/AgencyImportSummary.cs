using HRManagement.SharedKernel.Imports;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HR.Core.Infrastructure.Imports;

/// <summary>How many employees of one unit, regime or grade the file brings.</summary>
public sealed record AgencyImportCount(string Label, int New, int Existing, int Refused);

/// <summary>PLAN-82 (P-5): what the second person approves. Counts and names of units, regimes and grades; nobody's name.</summary>
public sealed record AgencyImportSummary(
    IReadOnlyList<AgencyImportCount> ByUnit, IReadOnlyList<AgencyImportCount> ByRegime, IReadOnlyList<AgencyImportCount> ByGrade)
{
    public const string UnknownUnit = "وحدة غير معروفة";
    public const string Unread = "غير مقروء";

    public static AgencyImportSummary Of(
        IReadOnlyList<(AgencyImportLine Line, ImportRowResult Result)> units,
        IReadOnlyList<(AgencyImportLine Line, ImportRowResult Result)> employees,
        IReadOnlyDictionary<string, KnownUnit> present)
    {
        // The agency's tree with the file's new units under it: a code to its name and its parent's code.
        var tree = present.ToDictionary(u => u.Key, u => (Name: u.Value.NameAr, Parent: u.Value.ParentCode), StringComparer.OrdinalIgnoreCase);
        foreach (var (line, result) in units)
        {
            if (result is ImportRowResult.New && line.Content[UnitColumns.Code] is { } code)
                tree.TryAdd(code, (line.Content[UnitColumns.NameAr] ?? code, line.Content[UnitColumns.ParentCode]));
        }

        return new AgencyImportSummary(
            Count(line => FirstLevel(line.Content[EmployeeColumns.UnitCode])),
            Count(line => line.Content[EmployeeColumns.Regime] ?? Unread),
            Count(line => line.Content[EmployeeColumns.GradeCode] ?? Unread));

        IReadOnlyList<AgencyImportCount> Count(Func<AgencyImportLine, string> label) =>
            [.. employees.GroupBy(e => label(e.Line), StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCulture)
                .Select(g => new AgencyImportCount(g.Key, g.Count(e => e.Result == ImportRowResult.New),
                    g.Count(e => e.Result == ImportRowResult.Existing), g.Count(e => e.Result == ImportRowResult.Refused)))];

        // The unit right under the root, or the root itself for whoever stands in it.
        string FirstLevel(string? code)
        {
            for (var step = 0; code is not null && tree.TryGetValue(code, out var unit) && step <= OrgUnitPathService.MaxDepth; step++)
            {
                if (unit.Parent is null || !tree.TryGetValue(unit.Parent, out var parent) || parent.Parent is null)
                    return unit.Name;
                code = unit.Parent;
            }

            return UnknownUnit;
        }
    }
}
