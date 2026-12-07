using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-65 (§2, G-QA-09, G-PAY-22, G-SEP-19, AC-V1-65d): an acceptance script proves behaviour through the system's API, so it
/// writes no SQL. It reads the PowerShell code of every <c>scripts/**/acceptance-*.ps1</c> (comment lines and comment blocks
/// left out, here-strings kept, because the SQL a script sends lives in them) and fails on an INSERT, UPDATE, DELETE or
/// TRUNCATE statement that <c>tests/acceptance/sql-write-allowlist.json</c> does not name by its file and the exact content
/// of its line. An entry that matches nothing fails too, so the list cannot keep a write that is gone. Every entry carries a
/// reason, an owner and a review date that <c>docs/qa/dated-obligations.json</c> registers (rule 2).
/// </summary>
public class AcceptanceScriptSqlWriteTests
{
    private const string AllowlistPath = "tests/acceptance/sql-write-allowlist.json";
    private const string ObligationsPath = "docs/qa/dated-obligations.json";
    private const string PlantedDir = "testdata/qa/false-evidence";

    private static readonly Regex[] Statements =
    [
        new(@"\binsert\s+into\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        // UPDATE <table> [alias] [newline] SET: the table may be quoted ("x" or `"x`"), carry an alias after a quoted name (UPDATE "T" e SET), and the
        // SET may open the next line.
        new(@"\bupdate\s+(?:[`""]+[\w.]+[`""]+(?:\s+(?:as\s+)?(?!set\b)\w+)?|[\w.]+)\s*(?:\r?\n\s*)?set\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bdelete\s+from\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\btruncate\s+(?:table\s+)?[`""\w]", RegexOptions.IgnoreCase | RegexOptions.Compiled),
    ];

    internal sealed record SqlWrite(string File, int Line, string Statement, string Content);

    internal sealed record AllowedWrite(string Id, string File, string Statement, string Line, string Reason, string Owner, string ReviewBy);

    [Fact]
    public void Acceptance_scripts_write_no_sql_but_the_named_allowances()
    {
        var allowed = ReadAllowlist(Path.Combine(RepoPaths.Root, AllowlistPath));
        var writes = ScriptFiles().SelectMany(f => FindSqlWrites(Relative(f), global::System.IO.File.ReadAllText(f))).ToList();

        var unlisted = writes
            .Where(w => !allowed.Any(a => Matches(a, w)))
            .Select(w => $"{w.File}:{w.Line} {w.Statement}: {w.Content}")
            .ToList();
        Assert.True(unlisted.Count == 0,
            "An acceptance script writes SQL that tests/acceptance/sql-write-allowlist.json does not name. Make the state through the " +
            "system's API (or data unique to the run) instead:\n" + string.Join('\n', unlisted));

        var stale = allowed
            .Where(a => !writes.Any(w => Matches(a, w)))
            .Select(a => $"{a.Id}: {a.File} '{a.Line}'")
            .ToList();
        Assert.True(stale.Count == 0, "An allowance matches no SQL write any more; remove it:\n" + string.Join('\n', stale));
    }

    [Fact]
    public void Every_allowance_has_a_reason_an_owner_and_a_registered_review_date()
    {
        var allowed = ReadAllowlist(Path.Combine(RepoPaths.Root, AllowlistPath));
        Assert.NotEmpty(allowed);
        Assert.Equal(allowed.Count, allowed.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (var a in allowed)
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Reason), $"{a.Id}: no reason");
            Assert.False(string.IsNullOrWhiteSpace(a.Owner), $"{a.Id}: no owner");
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", a.ReviewBy);
            Assert.Contains(a.Statement, new[] { "INSERT", "UPDATE", "DELETE", "TRUNCATE" });
            Assert.StartsWith("scripts/", a.File, StringComparison.Ordinal);
        }

        using var registry = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, ObligationsPath)));
        var obligation = registry.RootElement.GetProperty("obligations").EnumerateArray()
            .SingleOrDefault(o => o.GetProperty("file").GetString() == AllowlistPath);
        Assert.True(obligation.ValueKind == JsonValueKind.Object, $"{ObligationsPath} does not register {AllowlistPath}");
        Assert.Equal("entries[*]", obligation.GetProperty("selector").GetString());
        Assert.Equal("reviewBy", obligation.GetProperty("dateField").GetString());
    }

    [Fact]
    public void The_payroll_scripts_stay_clean()
    {
        // PLAN-59 rewrote them on the API (CancelRun) and they may not come back with SQL. (PLAN-58's deleted fixture is held out by
        // scripts/pay058-validate.ps1, which also refuses any file that names it.)
        var payroll = ScriptFiles().Where(f => Path.GetFileName(f).StartsWith("acceptance-payroll", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(payroll);
        Assert.All(payroll, f => Assert.Empty(FindSqlWrites(Relative(f), global::System.IO.File.ReadAllText(f))));
    }

    [Fact]
    public void The_guard_is_red_on_the_planted_script()
    {
        // AC-V1-65d negative: a scenario script that resets a state with UPDATE, beside a comment and a block comment that
        // only mention SQL. The comments are not code; the UPDATE and the DELETE are.
        var planted = Path.Combine(RepoPaths.Root, PlantedDir, "acceptance-planted-sql-write.ps1.txt");
        var writes = FindSqlWrites("scripts/acceptance-planted-sql-write.ps1", global::System.IO.File.ReadAllText(planted));

        Assert.Equal(["UPDATE", "DELETE", "UPDATE"], writes.Select(w => w.Statement).ToArray());
        var allowed = ReadAllowlist(Path.Combine(RepoPaths.Root, AllowlistPath));
        Assert.All(writes, w => Assert.DoesNotContain(allowed, a => Matches(a, w)));
    }

    [Fact]
    public void The_reader_finds_each_statement_shape_and_skips_comments()
    {
        const string script = """
            # UPDATE "Employees" SET nothing: a comment line
            <#
              DELETE FROM "X" in a block comment
            #>
            Invoke-PgNonQuery @"
            UPDATE "ReadModels"
            SET "LastFingerprint" = 'x'
            "@
            Invoke-PgNonQuery "UPDATE `"Employees`" SET `"TenantId`" = '1'"
            $sql = "insert into t values (1)"
            psql -c 'TRUNCATE TABLE "Runs"'
            psql -c "delete from x"
            # A here-string keeps a line that starts with #:
            $q = @'
            # not a comment inside a here-string
            delete from y
            '@
            find /tmp -name '*.dump' -delete
            Write-Host "the update of the set"
            """;

        var writes = FindSqlWrites("scripts/acceptance-sample.ps1", script);

        Assert.Equal(["UPDATE", "UPDATE", "INSERT", "TRUNCATE", "DELETE", "DELETE"], writes.Select(w => w.Statement).ToArray());
        Assert.Equal("UPDATE \"ReadModels\"", writes[0].Content);
        Assert.Equal(6, writes[0].Line);
    }

    internal static IEnumerable<string> ScriptFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "scripts"), "acceptance-*.ps1", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.Ordinal);

    private static string Relative(string path) => Path.GetRelativePath(RepoPaths.Root, path).Replace('\\', '/');

    private static bool Matches(AllowedWrite allowed, SqlWrite write) =>
        allowed.File == write.File && allowed.Statement == write.Statement && allowed.Line == write.Content;

    internal static List<AllowedWrite> ReadAllowlist(string path)
    {
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(path));
        return doc.RootElement.GetProperty("entries").EnumerateArray().Select(e => new AllowedWrite(
            e.GetProperty("id").GetString()!,
            e.GetProperty("file").GetString()!,
            e.GetProperty("statement").GetString()!,
            e.GetProperty("line").GetString()!,
            e.TryGetProperty("reason", out var reason) ? reason.GetString() ?? "" : "",
            e.TryGetProperty("owner", out var owner) ? owner.GetString() ?? "" : "",
            e.TryGetProperty("reviewBy", out var reviewBy) ? reviewBy.GetString() ?? "" : "")).ToList();
    }

    /// <summary>
    /// The SQL write statements of a PowerShell script's code: comment lines (<c>#</c>) and comment blocks (<c>&lt;# … #&gt;</c>)
    /// outside here-strings are not code; here-strings and quoted strings are kept, because the SQL a script sends lives in them.
    /// </summary>
    internal static List<SqlWrite> FindSqlWrites(string file, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var code = new string[lines.Length];
        var inHere = false;
        var inBlock = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();
            if (inHere)
            {
                code[i] = line;
                if (trimmed.StartsWith("\"@", StringComparison.Ordinal) || trimmed.StartsWith("'@", StringComparison.Ordinal))
                    inHere = false;
                continue;
            }
            if (inBlock)
            {
                code[i] = "";
                if (trimmed.Contains("#>", StringComparison.Ordinal))
                    inBlock = false;
                continue;
            }
            if (trimmed.StartsWith("<#", StringComparison.Ordinal))
            {
                code[i] = "";
                inBlock = !trimmed.Contains("#>", StringComparison.Ordinal);
                continue;
            }
            if (trimmed.StartsWith('#'))
            {
                code[i] = "";
                continue;
            }
            code[i] = line;
            if (trimmed.EndsWith("@\"", StringComparison.Ordinal) || trimmed.EndsWith("@'", StringComparison.Ordinal))
                inHere = true;
        }

        var joined = string.Join('\n', code);
        var writes = new List<SqlWrite>();
        foreach (var regex in Statements)
        {
            foreach (Match m in regex.Matches(joined))
            {
                var lineIndex = joined[..m.Index].Count(c => c == '\n');
                var statement = m.Value.Split([' ', '\t', '\n'], 2)[0].ToUpperInvariant();
                writes.Add(new SqlWrite(file, lineIndex + 1, statement, lines[lineIndex].Trim()));
            }
        }
        return writes.OrderBy(w => w.Line).ToList();
    }
}
