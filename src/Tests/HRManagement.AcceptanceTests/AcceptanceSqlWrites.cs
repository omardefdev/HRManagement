using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-69 (P-9): the tables a test's SQL writes (INSERT INTO, UPDATE ... SET, DELETE FROM, TRUNCATE), the temporary tables the same
/// SQL creates left out. A SQL text that writes none is a read and goes through the reader role; one that writes goes through the
/// database's migrator with FORCE lifted for exactly these tables (<see cref="AcceptanceMessagingHelper.RunAcceptancePsqlAsync"/>).
/// </summary>
public static class AcceptanceSqlWrites
{
    private const string Name = @"(?:public\.)?""?(?<t>[A-Za-z_][A-Za-z0-9_]*)""?";

    private static readonly Regex[] Writes =
    [
        new(@"\binsert\s+into\s+(?:only\s+)?" + Name, RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bupdate\s+(?:only\s+)?" + Name + @"(?:\s+(?:as\s+)?(?!set\b)[A-Za-z_]\w*)?\s+set\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bdelete\s+from\s+(?:only\s+)?" + Name, RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\btruncate\s+(?:table\s+)?(?:only\s+)?" + Name, RegexOptions.IgnoreCase | RegexOptions.Compiled),
    ];

    private static readonly Regex TempTable = new(
        @"\bcreate\s+(?:temp|temporary)\s+table\s+(?:if\s+not\s+exists\s+)?" + Name, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex OwnerStatement = new(@"^\s*(?:grant|revoke|alter\s+table)\b|;\s*(?:grant|revoke|alter\s+table)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A grant, a revoke or an ALTER TABLE: only the tables' owner (the migrator) may run it.</summary>
    public static bool NeedsOwner(string sql) => OwnerStatement.IsMatch(sql);

    public static IReadOnlyList<string> TablesWrittenBy(string sql)
    {
        var temporary = TempTable.Matches(sql).Select(m => m.Groups["t"].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Writes
            .SelectMany(r => r.Matches(sql))
            .Select(m => m.Groups["t"].Value)
            .Where(t => !temporary.Contains(t))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal)
            .ToList();
    }
}
