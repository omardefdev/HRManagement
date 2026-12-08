using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HRManagement.TestSupport;

/// <summary>
/// PLAN-65 (AC-V1-65d), PLAN-68 (D-68-4, AC-V1T-68d): the reading of the acceptance scripts' SQL writes that
/// <c>AcceptanceScriptSqlWriteTests</c> (unit) and AC-V1T-68d (acceptance) both use: the statements, the temporary-table rule, the
/// allowlist and the fixtures' hash.
/// </summary>
public static class AcceptanceSqlWriteGuard
{
    // An identifier as a script writes it: plain, quoted ("x"), PowerShell-escaped (`"x`"), optionally schema-qualified.
    private static readonly Regex[] Statements =
    [
        new(@"\binsert\s+into\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        // UPDATE <table> [alias] [newline] SET: the table may be quoted ("x" or `"x`"), carry an alias after a quoted name (UPDATE "T" e SET), and the
        // SET may open the next line.
        new(@"\bupdate\s+(?:[`""]+[\w.]+[`""]+(?:\s+(?:as\s+)?(?!set\b)\w+)?|[\w.]+)\s*(?:\r?\n\s*)?set\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bdelete\s+from\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\btruncate\s+(?:table\s+)?[`""\w]", RegexOptions.IgnoreCase | RegexOptions.Compiled),
    ];

    // An identifier as a script writes it: plain, quoted ("x"), PowerShell-escaped (`"x`"), optionally schema-qualified.
    private const string Identifier = @"(?:[`""]*[\w$]+[`""]*\.)?[`""]*[\w$]+[`""]*";

    private static readonly Regex WriteTarget = new(
        @"\G(?:insert\s+into|update|delete\s+from|truncate(?:\s+table)?)\s+(?<t>" + Identifier + ")",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CreateTempTable = new(
        @"\bcreate\s+(?:temp|temporary)\s+table\s+(?:if\s+not\s+exists\s+)?(?<t>" + Identifier + ")",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public sealed record SqlWrite(string File, int Line, string Statement, string Content, bool IntoOwnTempTable = false);

    public sealed record AllowedWrite(
        string Id, string File, string Statement, string Line, string Reason, string Owner, string ReviewBy, string Status,
        string ClosedOn, string ClosedReason)
    {
        public bool IsOpen => Status == "Open";
    }

    public static IEnumerable<string> ScriptFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "scripts"), "acceptance-*.ps1", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.Ordinal);

    public static string Relative(string path) => Path.GetRelativePath(RepoPaths.Root, path).Replace('\\', '/');

    /// <summary>The SHA-256 of a fixture's text with LF line ends, as the runner computes it.</summary>
    public static string FixtureSha(string path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(global::System.IO.File.ReadAllText(path).Replace("\r\n", "\n"))))
            .ToLowerInvariant();

    public static bool Matches(AllowedWrite allowed, SqlWrite write) =>
        allowed.File == write.File && allowed.Statement == write.Statement && allowed.Line == write.Content;

    /// <summary>Each write that is neither into the script's own temporary table nor named by an open entry, as "file:line STATEMENT: line".</summary>
    public static List<string> Unlisted(IEnumerable<SqlWrite> writes, IReadOnlyList<AllowedWrite> allowed) =>
        writes
            .Where(w => !w.IntoOwnTempTable && !allowed.Any(a => a.IsOpen && Matches(a, w)))
            .Select(w => $"{w.File}:{w.Line} {w.Statement}: {w.Content}")
            .ToList();

    public static List<AllowedWrite> ReadAllowlist(string path)
    {
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(path));
        static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
        return doc.RootElement.GetProperty("entries").EnumerateArray().Select(e => new AllowedWrite(
            Text(e, "id"),
            Text(e, "file"),
            Text(e, "statement"),
            Text(e, "line"),
            Text(e, "reason"),
            Text(e, "owner"),
            Text(e, "reviewBy"),
            Text(e, "status"),
            Text(e, "closedOn"),
            Text(e, "closedReason"))).ToList();
    }

    /// <summary>
    /// The SQL write statements of a PowerShell script's code: comment lines (<c>#</c>) and comment blocks (<c>&lt;# … #&gt;</c>)
    /// outside here-strings are not code; here-strings and quoted strings are kept, because the SQL a script sends lives in them.
    /// A write is <see cref="SqlWrite.IntoOwnTempTable"/> when its table, unqualified or in <c>pg_temp</c>, is one the same SQL text
    /// (the here-string, or the line outside one) created earlier with <c>create temp table</c>: psql runs that text as one session.
    /// </summary>
    public static List<SqlWrite> FindSqlWrites(string file, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var code = new string[lines.Length];
        // The SQL text a line belongs to: the first line of its here-string, or the line itself outside one.
        var unit = new int[lines.Length];
        var inHere = false;
        var inBlock = false;
        var hereStart = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();
            unit[i] = i;
            if (inHere)
            {
                code[i] = line;
                unit[i] = hereStart;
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
            {
                inHere = true;
                hereStart = i + 1;
            }
        }

        var joined = string.Join('\n', code);
        var lineStarts = new int[lines.Length];
        for (int i = 0, offset = 0; i < lines.Length; offset += code[i].Length + 1, i++)
            lineStarts[i] = offset;

        var writes = new List<SqlWrite>();
        foreach (var regex in Statements)
        {
            foreach (Match m in regex.Matches(joined))
            {
                var lineIndex = joined[..m.Index].Count(c => c == '\n');
                var statement = m.Value.Split([' ', '\t', '\n'], 2)[0].ToUpperInvariant();
                var start = lineStarts[unit[lineIndex]];
                var own = IntoOwnTempTable(joined, start, m.Index);
                writes.Add(new SqlWrite(file, lineIndex + 1, statement, lines[lineIndex].Trim(), own));
            }
        }
        return writes.OrderBy(w => w.Line).ToList();
    }

    /// <summary>A complete SQL string literal (kept, as two quotes) or comment (dropped), in the text before a write.</summary>
    private static readonly Regex LiteralOrComment = new(@"'(?:[^']|'')*'|--[^\n]*|/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>A change of the search path: after it an unqualified name may resolve to a permanent table first.</summary>
    private static readonly Regex SearchPath = new(@"\bsearch_path\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DropTable = new(
        @"\bdrop\s+table\s+(?:if\s+exists\s+)?(?<t>" + Identifier + ")", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The write goes into a temporary table the same SQL text created before it: an unqualified or <c>pg_temp</c> name, created by
    /// <c>create temp table</c> outside any SQL comment or string literal (PLAN-68 review: a commented or quoted create made a write
    /// into a permanent table pass), not dropped again before the write, and no change of <c>search_path</c> anywhere before it.
    /// </summary>
    private static bool IntoOwnTempTable(string joined, int unitStart, int writeIndex)
    {
        var target = WriteTarget.Match(joined, writeIndex);
        if (!target.Success)
            return false;
        var (schema, name) = Split(target.Groups["t"].Value);
        if (schema is not null && schema != "pg_temp")
            return false;
        var before = joined[unitStart..writeIndex];
        if (SearchPath.IsMatch(before))
            return false;
        var code = LiteralOrComment.Replace(before, m => m.Value.StartsWith('\'') ? "''" : " ");
        var createdAt = -1;
        foreach (Match created in CreateTempTable.Matches(code))
        {
            var (_, createdName) = Split(created.Groups["t"].Value);
            if (createdName == name)
                createdAt = created.Index;
        }
        if (createdAt < 0)
            return false;
        foreach (Match dropped in DropTable.Matches(code, createdAt))
        {
            var (_, droppedName) = Split(dropped.Groups["t"].Value);
            if (droppedName == name)
                return false;
        }
        return true;
    }

    /// <summary>A written identifier as PostgreSQL reads it: a quoted part keeps its case, a plain one is folded to lower case.</summary>
    private static (string? Schema, string Name) Split(string identifier)
    {
        static string Fold(string part) =>
            part.Contains('"', StringComparison.Ordinal) ? part.Replace("`", "", StringComparison.Ordinal).Trim('"') : part.ToLowerInvariant();
        var parts = identifier.Split('.');
        return parts.Length == 2 ? (Fold(parts[0]), Fold(parts[1])) : (null, Fold(parts[0]));
    }
}
