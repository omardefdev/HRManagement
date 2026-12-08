using System.Text.RegularExpressions;

namespace HRManagement.TestSupport;

/// <summary>One server check as its source shows it: its attributes, its body, where it starts.</summary>
public sealed record VpsCheckSource(string File, int Line, string Method, string Attributes, string Body);

/// <summary>A server check's declaration: its kind, its scope, and the tables it names (<c>database.Table</c>).</summary>
public sealed record VpsWriteDeclaration(string Kind, string Scope, IReadOnlyList<string> Tables);

/// <summary>
/// PLAN-68 (§6, D-68-6, AC-V1T-68h): every server check that writes on the demo server carries a <c>[VpsWrites(...)]</c> declaration —
/// its kind (data, audit rows only, the stack), its scope and its tables. This reads the source of the server-check files
/// (<c>src/Tests/HRManagement.AcceptanceTests/*Vps*.cs</c>): a check whose code posts, puts, patches or deletes over HTTP, clicks a form,
/// writes SQL, or changes the stack through SSH without a declaration is reported, and so is a SQL write into a table its declaration
/// does not name. Sign-ins and GETs are not writes; a statement rolled back on its own line is not one either.
/// </summary>
public static class VpsWriteDeclarationGuard
{
    private static readonly Regex Signature = new(@"^    public (?:async Task|void) (\w+)\(", RegexOptions.Compiled);
    private static readonly Regex MemberStart = new(@"^    (?:\[|public |private |internal |protected |static |///)|^}", RegexOptions.Compiled);

    /// <summary>The helpers of the server checks that write, by name (they live in the same partial class).</summary>
    public static readonly IReadOnlyList<string> WritingHelpers =
    [
        "Pay55CloseAsync", "Pay55RestoreAsync", "Pay56CreateRunAsync", "Pay56CloseAsync", "Lva57CloseAsync", "Iam50CreateTransferAsync",
        "Iam50CancelAsync", "Pol49CancelOpenAsync", "Wf45AssetAsync", "Iam51SendAsync", "Sep60ApproveAsync", "Ux67Sql"
    ];

    private static readonly Regex[] HttpWrites =
    [
        new(@"\b\w*Post\w*Async\s*\(", RegexOptions.Compiled),
        new(@"\b(?:Put|Patch|Delete)\w*Async\s*\(", RegexOptions.Compiled),
        new(@"HttpMethod\.(?:Post|Put|Patch|Delete)\b", RegexOptions.Compiled),
        new(@"\.ClickAsync\s*\(", RegexOptions.Compiled),
    ];

    private static readonly Regex StackWrite = new(
        @"\bdocker\s+(?:start|restart|stop|rm|run|compose\s+(?:up|run|restart|stop))\b|\bCompose\(\s*\$?""(?:up|run)\b|\bcompose\s+(?:up|run)\b|remote-deploy\.sh\s+deploy|kcadm\.sh\s+(?:create|update|delete)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex SqlWrite = new(
        @"\b(?:insert\s+into\s+\\?""?(?<t>[A-Za-z_]\w*)|delete\s+from\s+\\?""?(?<t>[A-Za-z_]\w*)|truncate\s+(?:table\s+)?\\?""?(?<t>[A-Za-z_]\w*)|update\s+\\?""?(?<t>[A-Za-z_]\w*)\\?""?(?:\s+\w+)?\s+set)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex Declaration = new(
        @"\[VpsWrites\(\s*VpsWriteKind\.(?<kind>\w+)\s*,\s*""(?<scope>[^""]*)""(?<tables>(?:\s*,\s*""[^""]*"")*)\s*\)\]",
        RegexOptions.Compiled | RegexOptions.Singleline);

    public static IEnumerable<string> ServerCheckFiles(string repoRoot) =>
        Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "Tests", "HRManagement.AcceptanceTests"), "*Vps*.cs")
            .OrderBy(f => f, StringComparer.Ordinal);

    /// <summary>The <c>[SkippableFact]</c> methods of a file, each with its attribute block and its body.</summary>
    public static IReadOnlyList<VpsCheckSource> Checks(string file, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var checks = new List<VpsCheckSource>();
        for (var i = 0; i < lines.Length; i++)
        {
            var signature = Signature.Match(lines[i]);
            if (!signature.Success)
                continue;
            var first = i;
            while (first > 0 && lines[first - 1].TrimStart().StartsWith('['))
                first--;
            var attributes = string.Join('\n', lines[first..i]);
            if (!attributes.Contains("[SkippableFact", StringComparison.Ordinal))
                continue;
            var end = i + 1;
            while (end < lines.Length && !MemberStart.IsMatch(lines[end]))
                end++;
            checks.Add(new VpsCheckSource(file, i + 1, signature.Groups[1].Value, attributes, string.Join('\n', lines[i..end])));
        }
        return checks;
    }

    /// <summary>What in a body writes: each call or statement, as found.</summary>
    public static IReadOnlyList<string> Writes(string body)
    {
        var found = new List<string>();
        foreach (var regex in HttpWrites)
            found.AddRange(regex.Matches(body).Select(m => m.Value.TrimEnd('(', ' ')));
        foreach (var helper in WritingHelpers)
            if (Regex.IsMatch(body, $@"\b{helper}\s*\("))
                found.Add(helper);
        found.AddRange(StackWrite.Matches(body).Select(m => m.Value));
        found.AddRange(SqlWrites(body).Select(t => "SQL write into " + t));
        return found.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>The tables a body's SQL writes into, a statement rolled back on its own line left out.</summary>
    public static IReadOnlyList<string> SqlWrites(string body) =>
        body.Split('\n')
            .Where(line => !line.Contains("rollback;", StringComparison.OrdinalIgnoreCase))
            .SelectMany(line => SqlWrite.Matches(line).Select(m => m.Groups["t"].Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    public static VpsWriteDeclaration? DeclarationOf(VpsCheckSource check)
    {
        var m = Declaration.Match(check.Attributes);
        if (!m.Success)
            return null;
        var tables = Regex.Matches(m.Groups["tables"].Value, @"""([^""]*)""").Select(t => t.Groups[1].Value).ToList();
        return new VpsWriteDeclaration(m.Groups["kind"].Value, m.Groups["scope"].Value, tables);
    }

    /// <summary>Each check that writes without a declaration, or writes SQL into a table its declaration does not name.</summary>
    public static IReadOnlyList<string> Problems(string file, string text)
    {
        var problems = new List<string>();
        foreach (var check in Checks(file, text))
        {
            var writes = Writes(check.Body);
            if (writes.Count == 0)
                continue;
            var declaration = DeclarationOf(check);
            if (declaration is null)
            {
                problems.Add($"{check.File}:{check.Line} {check.Method} writes ({string.Join(", ", writes)}) and declares nothing: add [VpsWrites(...)]");
                continue;
            }
            if (string.IsNullOrWhiteSpace(declaration.Scope) || declaration.Tables.Count == 0)
                problems.Add($"{check.File}:{check.Line} {check.Method}: its declaration names no scope or no table");
            var declared = declaration.Tables.Select(t => t.Split('.')[^1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var table in SqlWrites(check.Body).Where(t => !declared.Contains(t)))
                problems.Add($"{check.File}:{check.Line} {check.Method} writes the table {table}, which its declaration does not name");
        }
        return problems;
    }
}
