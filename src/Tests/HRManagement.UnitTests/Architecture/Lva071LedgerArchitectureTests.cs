using System.Text.RegularExpressions;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-71 (§1, P-4): a leave balance moves only through <c>LeaveBalanceLedger</c>, so the balance always equals its ledger lines.
/// <list type="bullet">
/// <item>Product code (src/, tests and migrations excluded): no <c>new LeaveBalance</c> or <c>new LeaveBalanceEntry</c>, no assignment of
/// <c>Used</c> or <c>TotalEntitlement</c>, no <c>Add</c>/<c>Remove</c>/<c>Update</c>/<c>Attach</c> on either set, no
/// <c>ExecuteUpdate</c>/<c>ExecuteDelete</c> on either, no <c>Set&lt;LeaveBalance&gt;()</c> — outside the ledger's own file.</item>
/// <item>Test code: no database write of a balance or a line (the sets' <c>Add</c>/<c>Remove</c>, <c>ExecuteUpdate</c>, <c>AddAsync(new
/// LeaveBalance…)</c>); a test arranges a balance through the ledger, and builds the entity only where no database is involved.</item>
/// <item>Everywhere (C#, SQL, PowerShell, shell; migrations excluded): no SQL <c>INSERT</c>, <c>UPDATE</c> or <c>DELETE</c> on
/// <c>LeaveBalances</c> or <c>LeaveBalanceEntries</c>.</item>
/// </list>
/// Each rule has a planted negative, reported by file and line.
/// </summary>
public class Lva071LedgerArchitectureTests
{
    private const string LedgerFile = "src/Services/HRContracts/HR.Contracts.Application/Services/LeaveBalanceLedger.cs";
    private const string ThisFile = "src/Tests/HRManagement.UnitTests/Architecture/Lva071LedgerArchitectureTests.cs";

    /// <summary>
    /// The migration's own proof: it writes balances by SQL of the schema before the ledger (no ledger existed then), as the demo's seed
    /// did, and proves the migration explains each of them; and it writes, as the older images write after a rollback, a used day with no
    /// line, to prove the reconciliation and the repair see it. It belongs to «the migrations» of the rule; no other file is excepted.
    /// </summary>
    private const string MigrationProofFile = "src/Tests/HRManagement.IntegrationTests/Lva071LedgerMigrationPostgresTests.cs";

    private static readonly Regex Construction = new(@"\bnew\s+LeaveBalance(?:Entry)?\s*[({]", RegexOptions.Compiled);
    private static readonly Regex MemberAssignment = new(@"\.\s*(?:Used|TotalEntitlement)\s*(?:=(?![=>])|\+=|-=|\+\+|--)", RegexOptions.Compiled);
    private static readonly Regex SetWrite = new(@"\bLeaveBalance(?:s|Entries)\s*\.\s*(?:Add|AddAsync|AddRange|AddRangeAsync|Remove|RemoveRange|Update|UpdateRange|Attach)\s*\(", RegexOptions.Compiled);
    private static readonly Regex GenericSet = new(@"\bSet\s*<\s*(?:[\w.]+\.)?LeaveBalance(?:Entry)?\s*>\s*\(", RegexOptions.Compiled);
    private static readonly Regex AddNew = new(@"\bAdd(?:Async)?\s*\(\s*new\s+LeaveBalance(?:Entry)?\b", RegexOptions.Compiled);
    private static readonly Regex SetUse = new(@"\bLeaveBalance(?:s|Entries)\b", RegexOptions.Compiled);
    private static readonly Regex SetBulk = new(@"\bExecute(?:Update|Delete)(?:Async)?\s*\(", RegexOptions.Compiled);
    private static readonly Regex SqlWrite = new(@"(?:INSERT\s+INTO|UPDATE|DELETE\s+FROM|TRUNCATE(?:\s+TABLE)?(?:\s+ONLY)?|MERGE\s+INTO)\s+(?:public\.)?\\?""?(?:LeaveBalances|LeaveBalanceEntries)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>A tracked balance's numbers written through its entry: <c>Entry(b).Property("Used").CurrentValue = …</c> and the like.</summary>
    private static readonly Regex EntryPropertyWrite = new(
        @"\.Property(?:<[^>]+>)?\s*\(\s*(?:""(?:Used|TotalEntitlement)""|nameof\s*\(\s*(?:[\w.]+\.)?(?:Used|TotalEntitlement)\s*\)|\w+\s*=>\s*\w+\.(?:Used|TotalEntitlement))\s*\)\s*\.\s*(?:CurrentValue|IsModified)\s*=(?![=>])",
        RegexOptions.Compiled);

    private static bool IsExcluded(string relative) =>
        relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)
        || relative.Contains("/Migrations/", StringComparison.Ordinal) || relative.Contains("/.claude/", StringComparison.Ordinal)
        || relative.StartsWith("artifacts/", StringComparison.Ordinal);

    private static IEnumerable<(string Relative, string Text)> Files(string directory, params string[] patterns)
    {
        var root = Path.Combine(RepoPaths.Root, directory);
        if (!Directory.Exists(root))
            yield break;
        foreach (var pattern in patterns)
        {
            foreach (var file in Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(RepoPaths.Root, file).Replace('\\', '/');
                if (!IsExcluded(relative))
                    yield return (relative, global::System.IO.File.ReadAllText(file));
            }
        }
    }

    private static bool IsTest(string relative) => relative.StartsWith("src/Tests/", StringComparison.Ordinal);

    /// <summary>The C# rules for one file, as "file:line rule".</summary>
    public static IEnumerable<string> CodeFindings(string relative, string text)
    {
        if (relative is LedgerFile or ThisFile)
            yield break;
        var test = IsTest(relative);
        // A test builds a balance in memory only where no database is involved: a test method that saves to a database (or adds to a
        // context) arranges its balances through the ledger.
        var rules = test
            ? new List<(Regex Rx, string Name)>
            {
                (SetWrite, "set write"), (AddNew, "add of a new balance"), (GenericSet, "generic set"), (Construction, "construction in a test that saves"),
                (EntryPropertyWrite, "entry write")
            }
            : [(Construction, "construction"), (MemberAssignment, "assignment"), (SetWrite, "set write"), (GenericSet, "generic set"), (EntryPropertyWrite, "entry write")];
        foreach (var (rx, name) in rules)
        {
            foreach (Match m in rx.Matches(text))
            {
                if (IsCommentOrString(text, m.Index))
                    continue;
                if (test && rx == Construction && !MethodWritesToADatabase(text, m.Index))
                    continue;
                // The context's own set declarations (DbSet<LeaveBalance> LeaveBalances => Set<LeaveBalance>()) are the sets themselves.
                if (rx == GenericSet && LineText(text, m.Index).Contains("DbSet<", StringComparison.Ordinal))
                    continue;
                yield return $"{relative}:{LineOf(text, m.Index)} {name}";
            }
        }

        // ExecuteUpdate / ExecuteDelete in a statement that starts from either set.
        foreach (Match m in SetUse.Matches(text))
        {
            if (IsCommentOrString(text, m.Index))
                continue;
            var end = text.IndexOf(';', m.Index);
            var statement = end < 0 ? text[m.Index..] : text[m.Index..end];
            if (SetBulk.IsMatch(statement))
                yield return $"{relative}:{LineOf(text, m.Index)} bulk write";
        }
    }

    /// <summary>The SQL rule for one file (any language), as "file:line sql write".</summary>
    public static IEnumerable<string> SqlFindings(string relative, string text)
    {
        if (relative is ThisFile or MigrationProofFile)
            yield break;
        foreach (Match m in SqlWrite.Matches(text))
        {
            var lineStart = text.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
            var line = text[lineStart..m.Index].TrimStart();
            if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("--", StringComparison.Ordinal) || line.StartsWith('#'))
                continue;
            yield return $"{relative}:{LineOf(text, m.Index)} sql write";
        }
    }

    private static readonly Regex MemberStart = new(@"\n    (?:\[|public |private |internal |protected )", RegexOptions.Compiled);
    private static readonly Regex DatabaseWrite = new(@"SaveChanges|\bAddRange(?:Async)?\s*\(|\.Add(?:Async)?\s*\(", RegexOptions.Compiled);

    /// <summary>Whether the member around <paramref name="index"/> (a test method, at the class's indentation) writes to a database.</summary>
    private static bool MethodWritesToADatabase(string text, int index)
    {
        var start = 0;
        foreach (Match m in MemberStart.Matches(text))
        {
            if (m.Index < index)
                start = m.Index;
            else
                break;
        }

        var next = MemberStart.Match(text, index);
        var end = next.Success ? next.Index : text.Length;
        // A method's attributes start a member too: take the body up to the member after the one that holds the index.
        var region = text[start..end];
        return DatabaseWrite.IsMatch(region);
    }

    private static int LineOf(string text, int index) => text[..index].Count(c => c == '\n') + 1;

    private static string LineText(string text, int index)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
        var end = text.IndexOf('\n', index);
        return end < 0 ? text[start..] : text[start..end];
    }

    private static bool IsCommentOrString(string text, int index)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
        var before = text[lineStart..index];
        var trimmed = before.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal))
            return true;
        if (before.Contains("//", StringComparison.Ordinal) && !before.Contains('"'))
            return true;
        // Inside a string literal on this line (an odd number of quotes before it): a message, not a call.
        return before.Count(c => c == '"') % 2 == 1;
    }

    [Fact]
    public void No_code_moves_a_balance_outside_the_ledger()
    {
        var found = Files("src", "*.cs").SelectMany(f => CodeFindings(f.Relative, f.Text)).ToList();
        Assert.True(found.Count == 0, "A leave balance or ledger line written outside LeaveBalanceLedger (PLAN-71 P-4):\n" + string.Join('\n', found));
    }

    [Fact]
    public void No_sql_writes_a_balance_or_a_line_outside_the_migrations()
    {
        var found = new[] { "src", "scripts", "tests", "deploy", "docker" }
            .SelectMany(d => Files(d, "*.cs", "*.sql", "*.ps1", "*.psm1", "*.sh"))
            .SelectMany(f => SqlFindings(f.Relative, f.Text))
            .ToList();
        Assert.True(found.Count == 0, "SQL writes a leave balance or ledger line (PLAN-71 P-4: only the ledger and its migration):\n" + string.Join('\n', found));
    }

    [Fact]
    public void The_ledger_is_where_the_rules_say_it_is()
    {
        var ledger = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, LedgerFile));
        Assert.Contains("public static class LeaveBalanceLedger", ledger, StringComparison.Ordinal);
        Assert.Contains("ExecuteUpdateAsync", ledger, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/Services/Planted/Planted.cs", "var b = new LeaveBalance { EmployeeId = e };", "construction")]
    [InlineData("src/Services/Planted/Planted.cs", "balance.Used = 3;", "assignment")]
    [InlineData("src/Services/Planted/Planted.cs", "balance.TotalEntitlement += 3;", "assignment")]
    [InlineData("src/Services/Planted/Planted.cs", "db.LeaveBalances.Add(balance);", "set write")]
    [InlineData("src/Services/Planted/Planted.cs", "db.LeaveBalanceEntries.Remove(line);", "set write")]
    [InlineData("src/Services/Planted/Planted.cs", "db.Set<LeaveBalance>().Add(b);", "generic set")]
    [InlineData("src/Services/Planted/Planted.cs", "await repository.LeaveBalances\n    .Where(b => b.Id == id)\n    .ExecuteUpdateAsync(s => s.SetProperty(b => b.Used, 0));", "bulk write")]
    [InlineData("src/Tests/Planted/PlantedTests.cs", "db.LeaveBalances.Add(balance);", "set write")]
    [InlineData("src/Tests/Planted/PlantedTests.cs", "await repo.AddAsync(new LeaveBalance { TotalEntitlement = 30 }, ct);", "add of a new balance")]
    [InlineData("src/Tests/Planted/PlantedTests.cs", "await db.LeaveBalances.Where(b => true).ExecuteDeleteAsync();", "bulk write")]
    [InlineData("src/Services/Planted/Planted.cs", "db.Entry(balance).Property(\"Used\").CurrentValue = 0;", "entry write")]
    [InlineData("src/Services/Planted/Planted.cs", "db.Entry(balance).Property(nameof(LeaveBalance.TotalEntitlement)).CurrentValue = 40;", "entry write")]
    [InlineData("src/Tests/Planted/PlantedTests.cs", "db.Entry(b).Property(x => x.Used).CurrentValue = 2;", "entry write")]
    public void A_planted_write_is_reported_by_file_and_line(string file, string planted, string rule)
    {
        var text = "namespace Planted;\n// db.LeaveBalances.Add(x) in a comment is not a call\nclass C {\n" + planted +
                   "\nvar m = \"new LeaveBalance { } in a message\";\n}";
        var found = CodeFindings(file, text).ToList();
        Assert.Contains($"{file}:4 {rule}", found);
    }

    [Fact]
    public void In_memory_balances_in_a_test_are_not_reported_and_a_test_write_is()
    {
        Assert.Empty(CodeFindings("src/Tests/Planted/PlantedTests.cs", "var b = new LeaveBalance { TotalEntitlement = 30, Used = 5 };\nb.Used += 1;"));
        Assert.Equal(["src/Tests/Planted/PlantedTests.cs:1 construction in a test that saves"],
            CodeFindings("src/Tests/Planted/PlantedTests.cs", "var rows = new List<BaseEntity> { new LeaveBalance { TotalEntitlement = 30 } };\ndb.AddRange(rows);\nawait db.SaveChangesAsync();").ToList());
        Assert.NotEmpty(CodeFindings("src/Services/Planted/Planted.cs", "var b = new LeaveBalance { TotalEntitlement = 30, Used = 5 };"));
    }

    [Theory]
    [InlineData("scripts/planted.sql", "UPDATE \"LeaveBalances\" SET \"Used\" = 0;")]
    [InlineData("scripts/planted.ps1", "psql -c 'INSERT INTO \"LeaveBalanceEntries\" VALUES (1)'")]
    [InlineData("src/Tests/Planted/PlantedTests.cs", "await Sql(\"DELETE FROM public.\\\"LeaveBalances\\\" WHERE 1=1\");")]
    [InlineData("scripts/planted.sql", "TRUNCATE TABLE \"LeaveBalanceEntries\";")]
    [InlineData("scripts/planted.sql", "MERGE INTO \"LeaveBalances\" b USING x ON true WHEN MATCHED THEN UPDATE SET \"Used\" = 0;")]
    public void A_planted_sql_write_is_reported_by_file_and_line(string file, string planted)
    {
        var text = "-- UPDATE \"LeaveBalances\" in a comment is not a write\n" + planted + "\n";
        Assert.Equal([$"{file}:2 sql write"], SqlFindings(file, text).ToList());
    }
}
