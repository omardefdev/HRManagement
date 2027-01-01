using System.Text.RegularExpressions;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-33 (AC-HCM-33a): an acceptance test may not pass without checking. Textual scan of
/// <c>src/Tests/HRManagement.AcceptanceTests/*.cs</c>: no <c>WriteResult("Skip"…)</c>, no Pass/Fail/Blocked result
/// followed by <c>return;</c>, Blocked only through <c>AcceptanceGate</c>, and every test method of an <c>Ac*</c>
/// class asserts something.
/// PLAN-65 (§2, AC-V1-65d) adds, over every file of the project (subfolders included): (a) no db-check, after or audit
/// value that is a literal boolean or a fixed seed id; (b) no tautology in any test project, read from the C# code only
/// (strings and comments are not code); (c) <c>tests/acceptance/ci-scope.json</c> and <c>[RequiredAcceptance]</c> agree;
/// (d) every acceptance class names its plan, and the classes of PLAN-34..65 their wave. Each rule is red on the files
/// planted under <c>testdata/qa/false-evidence/</c>.
/// </summary>
public class AcceptanceSkipPatternArchitectureTests
{
    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !global::System.IO.File.Exists(Path.Combine(dir.FullName, "HRManagement.slnx")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("repo root not found");
        }
    }

    private static string AcceptanceDir => Path.Combine(RepoRoot, "src", "Tests", "HRManagement.AcceptanceTests");

    /// <summary>
    /// Helpers that assert on behalf of the test method (each throws on a failed check). A test method whose body
    /// calls one of these counts as asserting.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> AssertingHelpers = new Dictionary<string, string>
    {
        ["Assert."] = "xUnit assertion",
        ["AcceptanceGate.RequireData("] = "fails or skips — never passes — when the precondition is false",
        ["E2eHttp.EnsureNotServerError("] = "throws on a 5xx response",
        [".EnsureSuccessStatusCode("] = "throws on a non-success response",
        ["Should()"] = "assertion library",
    };

    /// <summary>Test methods that legitimately contain no assertion of their own, with the reason.</summary>
    internal static readonly IReadOnlyDictionary<string, string> NoAssertAllowList = new Dictionary<string, string>();

    private static readonly Regex TestAttribute = new(
        @"\[(?:Fact|SkippableFact|Theory|SkippableTheory)\b[^\]]*\]", RegexOptions.Compiled);

    private static readonly Regex MethodName = new(
        @"\b(?:public|internal|private|protected)\s+(?:static\s+)?(?:async\s+)?[\w<>\[\],\s?]+?\s+(\w+)\s*\(",
        RegexOptions.Compiled);

    private static readonly Regex SkipResult = new(@"WriteResult\s*\([^;]*""Skip""", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex BlockedResult = new(@"WriteResult\s*\(\s*""Blocked""", RegexOptions.Compiled);
    private static readonly Regex TerminalResult = new(@"WriteResult\s*\(\s*""(Pass|Fail|Blocked)""", RegexOptions.Compiled);
    private static readonly Regex RawSkip = new(@"\bSkip\.If(?:Not)?\s*\(", RegexOptions.Compiled);

    [Fact]
    public void Acceptance_tests_never_record_skip_results()
    {
        var offenders = Scan(f => FindSkipResults(f.Text).Select(l => $"{f.Name}:{l}"));
        Assert.True(offenders.Count == 0,
            "Use AcceptanceGate.RequireData (Blocked + Skip) instead of WriteResult(\"Skip\"):\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Acceptance_tests_never_return_after_a_result()
    {
        var offenders = Scan(f => FindResultThenReturn(f.Text).Select(l => $"{f.Name}:{l}"));
        Assert.True(offenders.Count == 0,
            "A Pass/Fail/Blocked result followed by return lets the test pass without checking:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Only_the_gate_records_blocked()
    {
        var offenders = Scan(f => f.Name == "AcceptanceGate.cs"
            ? []
            : FindBlockedResults(f.Text).Select(l => $"{f.Name}:{l}"));
        Assert.True(offenders.Count == 0,
            "Record Blocked through AcceptanceGate.RequireData so the test is skipped or failed:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Acceptance_tests_skip_only_through_the_gate()
    {
        var offenders = Scan(f => f.Name == "AcceptanceGate.cs"
            ? []
            : FindRawSkips(f.Text).Select(l => $"{f.Name}:{l}"));
        Assert.True(offenders.Count == 0,
            "A raw Skip.If writes no Blocked evidence and ignores ACCEPTANCE_REQUIRE_ALL; use AcceptanceGate.RequireData:\n" +
            string.Join('\n', offenders));
    }

    [Fact]
    public void Every_acceptance_scenario_method_asserts()
    {
        var offenders = Scan(f => f.Name.StartsWith("Ac", StringComparison.Ordinal) && !f.Name.StartsWith("Acceptance", StringComparison.Ordinal)
            ? FindTestMethodsWithoutAssertion(f.Text)
                .Where(m => !NoAssertAllowList.ContainsKey($"{Path.GetFileNameWithoutExtension(f.Name)}.{m}"))
                .Select(m => $"{f.Name}: {m}")
            : []);
        Assert.True(offenders.Count == 0,
            "Acceptance test methods must contain an assertion (Assert.* or a documented asserting helper):\n" +
            string.Join('\n', offenders));
    }

    [Fact]
    public void Scanner_flags_each_forbidden_pattern()
    {
        const string skip = """
            recorder.WriteResult("Skip", "no data");
            return;
            """;
        const string ternarySkip = """
            recorder.WriteResult(found
                ? "Pass"
                : "Skip");
            """;
        const string passReturn = """
            if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                recorder.WriteResult("Pass", "not seeded");
                return;
            }
            """;
        const string blockedReturn = """
            recorder.WriteResult("Blocked", "no data");

            return;
            """;
        const string noAssert = """
            public class AcSample
            {
                [SkippableFact]
                public async Task Looks_but_never_checks()
                {
                    AcceptanceEnv.RequireEnabled();
                    var body = await http.GetStringAsync("x");
                    recorder.WriteResult("Pass");
                }

                [Fact]
                public void Checks() => Assert.True(true);

                [SkippableFact]
                public async Task Gated()
                {
                    AcceptanceGate.RequireData(recorder, ok, "ar", "en");
                    recorder.WriteResult("Pass");
                }
            }
            """;

        Assert.Single(FindSkipResults(skip));
        Assert.Single(FindSkipResults(ternarySkip));
        Assert.Single(FindResultThenReturn(passReturn));
        Assert.Single(FindResultThenReturn(blockedReturn));
        Assert.Single(FindBlockedResults(blockedReturn));
        Assert.Single(FindRawSkips("Skip.If(positionId is null, \"none left\");"));
        Assert.Single(FindRawSkips("Skip.IfNot(ok, \"x\");"));
        Assert.Equal(["Looks_but_never_checks"], FindTestMethodsWithoutAssertion(noAssert));
    }

    [Fact]
    public void Scanner_accepts_the_gate_pattern()
    {
        const string gated = """
            AcceptanceGate.RequireData(recorder, resp.StatusCode != HttpStatusCode.NotFound, "ar", "en");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            recorder.WriteResult("Pass");
            }
            """;
        Assert.Empty(FindSkipResults(gated));
        Assert.Empty(FindResultThenReturn(gated));
        Assert.Empty(FindBlockedResults(gated));
        Assert.Empty(FindRawSkips(gated));
    }

    // ---- PLAN-65 (§2, G-QA-09, AC-V1-65d): no evidence written from a constant, no tautology, every required class tagged. ----

    private static string TestsDir => Path.Combine(RepoRoot, "src", "Tests");
    private static string PlantedDir => Path.Combine(RepoRoot, "testdata", "qa", "false-evidence");
    private static string ScopePath => Path.Combine(RepoRoot, "tests", "acceptance", "ci-scope.json");

    /// <summary>
    /// The recorder calls whose values are claims about the system (db-checks.json, after.json, audit.json), and the recruitment
    /// session's <c>Checks</c>, which writes after.json and the db-checks of its scenario.
    /// </summary>
    private static readonly Regex EvidenceCall = new(
        @"(?<!\bvoid\s)(?:\b(?:WriteDbChecks|WriteScenarioDbChecks|WriteAfter|WriteAudit)|\.Checks)\s*\(", RegexOptions.Compiled);

    // A member (anonymous object, initializer or indexer) whose value is a literal boolean: «denied = true».
    private static readonly Regex LiteralBooleanMember = new(
        @"(?<![=!<>])(?:\b\w+|\])\s*=\s*(?:true|false)\s*(?=[,})\]])", RegexOptions.Compiled);

    // A member whose value is a fixed id of the seed and nothing the test read: «tenantId = AcceptanceSeedIds.AgencyAId».
    private static readonly Regex SeedIdMember = new(
        @"(?:(?<![=!<>])(?:\b\w+|\])\s*=\s*|[{,]\s*)AcceptanceSeedIds\.\w+(?:\.ToString\([^()]*\))?\s*(?=[,})\]])", RegexOptions.Compiled);

    private static readonly Regex[] Tautologies =
    [
        new(@"\|\|\s*true\b", RegexOptions.Compiled),
        // «true || x» and the non-short-circuit «x | true»: true whatever x is.
        new(@"(?<!(?:==|!=)\s*)\btrue\s*\|\|", RegexOptions.Compiled),
        new(@"(?<!\|)\|(?!\|)\s*true\b", RegexOptions.Compiled),
        new(@"\|\|\s*(?:\(int\)\s*)?[\w.!]*Status(?:Code)?\s*==\s*(?:200|HttpStatusCode\.OK)\b", RegexOptions.Compiled),
        // «Ok || Status is >= 200 and < 500»: any answer but a 5xx passes.
        new(@"\|\|\s*[\w.!]*Status(?:Code)?\s+is\s*>=\s*200\s+and\s*<\s*500\b", RegexOptions.Compiled),
        new(@"\bConsumed\b[^;|]*\|\|[^;]*\bPublished\b", RegexOptions.Compiled),
        new(@"\bPublished\b[^;|]*\|\|[^;]*\bConsumed\b", RegexOptions.Compiled),
    ];

    private static readonly Regex ClassDeclaration = new(
        @"((?:\[[^\[\]]*(?:\[[^\[\]]*\][^\[\]]*)*\]\s*)*)(?:public|internal)\s+(?:(?:sealed|static|partial|abstract)\s+)*class\s+(\w+)",
        RegexOptions.Compiled);

    // A numbered plan (two digits), or a named task that is not a plan (DEMO-PAY's tool).
    private static readonly Regex PlanTrait = new(@"\bTrait\(\s*""Plan""\s*,\s*""(\d{2}|[A-Z][A-Z0-9]*(?:-[A-Z0-9]+)+)""\s*\)", RegexOptions.Compiled);
    private static readonly Regex WaveTrait = new(@"\bTrait\(\s*""Wave""\s*,\s*""1""\s*\)", RegexOptions.Compiled);

    [Fact]
    public void Evidence_values_come_from_what_the_test_read()
    {
        var offenders = ScanAll(AcceptanceDir, f => FindConstantEvidence(f.Text).Select(l => $"{f.Name}:{l}"));
        Assert.True(offenders.Count == 0,
            "A db-check, after or audit value is a literal true/false or a fixed seed id: write what the test read (a query, a " +
            "response, the asserted value) instead:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void No_test_project_asserts_a_tautology()
    {
        var offenders = ScanAll(TestsDir, f => FindTautologies(f.Text).Select(l => $"{f.Name}:{l}"));
        Assert.True(offenders.Count == 0,
            "An expression that is true whatever the system did («|| true», «|| response.Status == 200», «Consumed || Published»):\n" +
            string.Join('\n', offenders));
    }

    [Fact]
    public void Required_classes_and_the_attribute_agree_with_the_ci_scope()
    {
        var offenders = FindRequiredMismatches(global::System.IO.File.ReadAllText(ScopePath), AcceptanceSources());
        Assert.True(offenders.Count == 0,
            "tests/acceptance/ci-scope.json and [RequiredAcceptance] disagree:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Every_acceptance_class_names_its_plan_and_wave_one_classes_their_wave()
    {
        var sources = AcceptanceSources().Concat(ScopedE2eSources(global::System.IO.File.ReadAllText(ScopePath))).ToList();
        var offenders = FindTraitGaps(sources);
        Assert.True(offenders.Count == 0,
            "Each acceptance class carries [Trait(\"Plan\", \"NN\")], and the classes of PLAN-34..65 also [Trait(\"Wave\", \"1\")]:\n" +
            string.Join('\n', offenders));
    }

    [Fact]
    public void The_new_rules_are_red_on_the_planted_files()
    {
        // AC-V1-65d negatives: files planted under testdata/qa/false-evidence, never compiled.
        var constant = global::System.IO.File.ReadAllText(Path.Combine(PlantedDir, "ConstantDbCheckSample.cs.txt"));
        Assert.Equal(7, FindConstantEvidence(constant).Count);

        var tautology = global::System.IO.File.ReadAllText(Path.Combine(PlantedDir, "TautologySample.cs.txt"));
        Assert.Equal(7, FindTautologies(tautology).Count);

        var untagged = new SourceFile("UntaggedRequiredSample.cs.txt",
            global::System.IO.File.ReadAllText(Path.Combine(PlantedDir, "UntaggedRequiredSample.cs.txt")));
        var scope = global::System.IO.File.ReadAllText(Path.Combine(PlantedDir, "ci-scope-planted.json"));
        var required = FindRequiredMismatches(scope, [untagged]);
        Assert.Contains(required, m => m.Contains("AcPlantedUntaggedTests", StringComparison.Ordinal) && m.Contains("lacks", StringComparison.Ordinal));
        Assert.Contains(required, m => m.Contains("AcPlantedUnlistedTests", StringComparison.Ordinal) && m.Contains("not listed", StringComparison.Ordinal));
        var traits = FindTraitGaps([untagged]);
        Assert.Contains(traits, m => m.Contains("AcPlantedUntaggedTests", StringComparison.Ordinal) && m.Contains("Plan", StringComparison.Ordinal));
        Assert.Contains(traits, m => m.Contains("AcPlantedUnlistedTests", StringComparison.Ordinal) && m.Contains("Wave", StringComparison.Ordinal));
    }

    [Fact]
    public void The_new_rules_accept_what_the_test_read_and_shell_text_in_strings()
    {
        const string honest = """
            r.WriteScenarioDbChecks(new { denied = response.StatusCode == HttpStatusCode.Forbidden, rows, tenantId = row.TenantId });
            r.WriteAfter(new { stage = "after", domainSnapshot = "explicit", same = before == after });
            var ok = await RunAsync("grep -c x log || true");
            Assert.True(found == true);
            """;
        Assert.Empty(FindConstantEvidence(honest));
        Assert.Empty(FindTautologies(honest));
    }

    internal static IReadOnlyList<int> FindConstantEvidence(string text)
    {
        var raw = Normalize(text);
        var code = CSharpSourceText.CodeOnly(raw);
        var hits = new List<int>();
        foreach (Match call in EvidenceCall.Matches(code))
        {
            var argument = Arguments(code, call.Index + call.Length);
            var bare = Regex.Match(argument, @"^\s*(\w+)\s*$");
            if (bare.Success)
            {
                // r.WriteDbChecks(checks): the object built before the call — the nearest declaration of that name before it, so
                // a later method that reuses the name is read on its own.
                var declared = Regex.Matches(code[..call.Index], $@"\b(?:var|object)\s+{bare.Groups[1].Value}\s*=\s*new\b[^{{;]*\{{")
                    .LastOrDefault() ?? Match.Empty;
                if (declared.Success)
                    argument = Braced(code, declared.Index + declared.Length - 1);
            }
            if (LiteralBooleanMember.IsMatch(argument) || SeedIdMember.IsMatch(argument))
                hits.Add(LineOf(raw, call.Index));
        }
        return hits;
    }

    internal static IReadOnlyList<int> FindTautologies(string text)
    {
        var raw = Normalize(text);
        var code = CSharpSourceText.CodeOnly(raw);
        return Tautologies.SelectMany(t => t.Matches(code).Select(m => LineOf(raw, m.Index))).Distinct().Order().ToList();
    }

    /// <summary>
    /// Rule (c): a class the scope lists as required (in this project) carries [RequiredAcceptance]; a class that carries it is
    /// listed as required, or excluded with its owner and review date (a drill or a server check run outside CI).
    /// </summary>
    internal static List<string> FindRequiredMismatches(string scopeJson, IReadOnlyList<SourceFile> sources)
    {
        using var scope = global::System.Text.Json.JsonDocument.Parse(scopeJson);
        var root = scope.RootElement;
        var required = new HashSet<string>(StringComparer.Ordinal);
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in new[] { "lab", "prodLike" })
        {
            if (!root.TryGetProperty(part, out var entries))
                continue;
            foreach (var entry in entries.EnumerateArray())
            {
                var name = entry.GetProperty("class").GetString()!;
                listed.Add(name);
                // A class of another project (the E2E journeys) cannot carry this project's attribute: its own harness fails it.
                if (entry.GetProperty("required").GetBoolean() && !entry.TryGetProperty("project", out _))
                    required.Add(name);
            }
        }
        var excluded = root.TryGetProperty("excluded", out var ex)
            ? ex.EnumerateArray().Where(e => !e.TryGetProperty("status", out var status) || status.GetString() != "Renewed")
                .Select(e => e.GetProperty("class").GetString()!.Split('.')[0]).ToHashSet(StringComparer.Ordinal)
            : [];

        var declarations = sources.SelectMany(Declarations).ToList();
        var tagged = declarations.Where(d => d.Attributes.Contains("RequiredAcceptance", StringComparison.Ordinal))
            .Select(d => d.Class).ToHashSet(StringComparer.Ordinal);
        var declared = declarations.Select(d => d.Class).ToHashSet(StringComparer.Ordinal);

        var result = new List<string>();
        foreach (var name in required.Order(StringComparer.Ordinal))
        {
            if (declared.Contains(name) && !tagged.Contains(name))
                result.Add($"{name}: required in ci-scope.json, lacks [RequiredAcceptance]");
        }
        foreach (var name in tagged.Order(StringComparer.Ordinal))
        {
            if (!required.Contains(name) && !excluded.Contains(name))
                result.Add($"{name}: carries [RequiredAcceptance] but is not listed as required in ci-scope.json" +
                    (listed.Contains(name) ? " (listed as not required)" : ""));
        }
        return result;
    }

    /// <summary>Rule (d): each declaration of a test class names its plan; the plans 34..65 (wave 1) also their wave.</summary>
    internal static List<string> FindTraitGaps(IReadOnlyList<SourceFile> sources)
    {
        var result = new List<string>();
        foreach (var d in sources.SelectMany(Declarations).Where(d => d.HasTests))
        {
            var plan = PlanTrait.Match(d.Attributes);
            if (!plan.Success)
            {
                result.Add($"{d.File}: class {d.Class} has no [Trait(\"Plan\", \"NN\")]");
                continue;
            }
            var wave = WaveTrait.IsMatch(d.Attributes);
            if (!int.TryParse(plan.Groups[1].Value, global::System.Globalization.CultureInfo.InvariantCulture, out var number))
            {
                if (wave)
                    result.Add($"{d.File}: class {d.Class} ({plan.Groups[1].Value}) is not a plan of wave 1 but carries [Trait(\"Wave\", \"1\")]");
                continue;
            }
            if (number is >= 34 and <= 65 && !wave)
                result.Add($"{d.File}: class {d.Class} (PLAN-{number}) has no [Trait(\"Wave\", \"1\")]");
            if (number is < 34 or > 65 && wave)
                result.Add($"{d.File}: class {d.Class} (PLAN-{number}) is not of wave 1 but carries [Trait(\"Wave\", \"1\")]");
        }
        return result;
    }

    internal sealed record Declaration(string File, string Class, string Attributes, bool HasTests);

    /// <summary>The class declarations of a file, each with its attributes and whether its body holds a test method.</summary>
    private static IEnumerable<Declaration> Declarations(SourceFile file)
    {
        var text = CSharpSourceText.WithoutComments(Normalize(file.Text));
        var code = CSharpSourceText.CodeOnly(Normalize(file.Text));
        foreach (Match m in ClassDeclaration.Matches(text))
        {
            var open = code.IndexOf('{', m.Index + m.Length);
            var body = open < 0 ? "" : Braced(code, open);
            // A nested class's tests belong to it, not to the outer class: the outer body is read without nested classes.
            var own = Regex.Replace(body.Length > 1 ? body[1..] : body, @"\bclass\s+\w+[^{]*\{(?:[^{}]|\{(?:[^{}]|\{[^{}]*\})*\})*\}", "");
            yield return new Declaration(file.Name, m.Groups[2].Value, m.Groups[1].Value, TestAttribute.IsMatch(own));
        }
    }

    private static List<SourceFile> AcceptanceSources() =>
        Directory.EnumerateFiles(AcceptanceDir, "*.cs", SearchOption.AllDirectories)
            .Where(IsSource)
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new SourceFile(Path.GetRelativePath(AcceptanceDir, f).Replace('\\', '/'), global::System.IO.File.ReadAllText(f)))
            .ToList();

    /// <summary>The classes of another project that the scope runs as acceptance classes (the recruitment journeys).</summary>
    private static IEnumerable<SourceFile> ScopedE2eSources(string scopeJson)
    {
        using var scope = global::System.Text.Json.JsonDocument.Parse(scopeJson);
        var projects = new[] { "lab", "prodLike" }
            .SelectMany(p => scope.RootElement.GetProperty(p).EnumerateArray())
            .Where(e => e.TryGetProperty("project", out _))
            .Select(e => (Class: e.GetProperty("class").GetString()!, Project: e.GetProperty("project").GetString()!))
            .ToList();
        foreach (var dir in projects.Select(p => Path.GetDirectoryName(Path.Combine(RepoRoot, p.Project))!).Distinct())
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories).Where(IsSource))
            {
                var text = global::System.IO.File.ReadAllText(file);
                var names = projects.Select(p => p.Class).Where(c => Regex.IsMatch(text, $@"\bclass\s+{c}\b")).ToList();
                if (names.Count > 0)
                    yield return new SourceFile(Path.GetFileName(file), KeepClasses(text, names));
            }
        }
    }

    // Only the named classes of a shared file count: the E2E project's other classes are not acceptance classes.
    private static string KeepClasses(string text, IReadOnlyList<string> names)
    {
        var withoutComments = CSharpSourceText.WithoutComments(Normalize(text));
        var code = CSharpSourceText.CodeOnly(Normalize(text));
        var kept = new List<string>();
        foreach (Match m in ClassDeclaration.Matches(withoutComments))
        {
            if (!names.Contains(m.Groups[2].Value))
                continue;
            var open = code.IndexOf('{', m.Index + m.Length);
            kept.Add(withoutComments[m.Index..(open < 0 ? m.Index + m.Length : open)] + Braced(withoutComments, open));
        }
        return string.Join('\n', kept);
    }

    private static bool IsSource(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        return !parts.Contains("bin") && !parts.Contains("obj");
    }

    private static List<string> ScanAll(string dir, Func<SourceFile, IEnumerable<string>> check)
    {
        Assert.True(Directory.Exists(dir), $"Missing {dir}");
        return Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(IsSource)
            .OrderBy(f => f, StringComparer.Ordinal)
            .SelectMany(f => check(new SourceFile(Path.GetRelativePath(TestsDir, f).Replace('\\', '/'), global::System.IO.File.ReadAllText(f))))
            .ToList();
    }

    /// <summary>The argument list of a call, from just after its opening parenthesis to the matching one.</summary>
    private static string Arguments(string code, int from)
    {
        var depth = 1;
        var i = from;
        while (i < code.Length && depth > 0)
        {
            if (code[i] == '(') depth++;
            else if (code[i] == ')') depth--;
            i++;
        }
        return code[from..Math.Max(from, i - 1)];
    }

    /// <summary>A braced block from its opening brace to the matching one, both included.</summary>
    private static string Braced(string code, int open)
    {
        if (open < 0 || open >= code.Length)
            return "";
        var depth = 0;
        for (var k = open; k < code.Length; k++)
        {
            if (code[k] == '{') depth++;
            else if (code[k] == '}' && --depth == 0)
                return code[open..(k + 1)];
        }
        return code[open..];
    }

    internal sealed record SourceFile(string Name, string Text);

    private static List<string> Scan(Func<SourceFile, IEnumerable<string>> check)
    {
        // PLAN-33's rules read the scenario files of the project's folder; DemoTools holds an opt-in tool (excluded in the scope).
        Assert.True(Directory.Exists(AcceptanceDir), $"Missing {AcceptanceDir}");
        return Directory.EnumerateFiles(AcceptanceDir, "*.cs", SearchOption.TopDirectoryOnly)
            .OrderBy(f => f, StringComparer.Ordinal)
            .SelectMany(f => check(new SourceFile(Path.GetFileName(f), global::System.IO.File.ReadAllText(f).Replace("\r\n", "\n"))))
            .ToList();
    }

    internal static IReadOnlyList<int> FindSkipResults(string text) =>
        SkipResult.Matches(Normalize(text)).Select(m => LineOf(text, m.Index)).ToList();

    internal static IReadOnlyList<int> FindRawSkips(string text) =>
        RawSkip.Matches(Normalize(text)).Select(m => LineOf(text, m.Index)).ToList();

    internal static IReadOnlyList<int> FindBlockedResults(string text) =>
        BlockedResult.Matches(Normalize(text)).Select(m => LineOf(text, m.Index)).ToList();

    internal static IReadOnlyList<int> FindResultThenReturn(string text)
    {
        var lines = Normalize(text).Split('\n');
        var hits = new List<int>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!TerminalResult.IsMatch(lines[i]))
                continue;
            for (var j = i + 1; j <= Math.Min(i + 3, lines.Length - 1); j++)
            {
                if (Regex.IsMatch(lines[j], @"^\s*return\s*;"))
                {
                    hits.Add(i + 1);
                    break;
                }
            }
        }
        return hits;
    }

    internal static IReadOnlyList<string> FindTestMethodsWithoutAssertion(string text)
    {
        text = Normalize(text);
        var result = new List<string>();
        foreach (Match attr in TestAttribute.Matches(text))
        {
            var sig = MethodName.Match(text, attr.Index + attr.Length);
            if (!sig.Success)
                continue;
            var name = sig.Groups[1].Value;
            var body = MethodBody(text, sig.Index + sig.Length);
            if (!AssertingHelpers.Keys.Any(h => body.Contains(h, StringComparison.Ordinal)))
                result.Add(name);
        }
        return result;
    }

    /// <summary>The method body from the end of its signature: a braced block or an expression body up to ';'.</summary>
    private static string MethodBody(string text, int from)
    {
        var parens = 1;
        var i = from;
        while (i < text.Length && parens > 0)
        {
            if (text[i] == '(') parens++;
            else if (text[i] == ')') parens--;
            i++;
        }

        var brace = text.IndexOf('{', i);
        var arrow = text.IndexOf("=>", i, StringComparison.Ordinal);
        if (arrow >= 0 && (brace < 0 || arrow < brace))
        {
            var end = text.IndexOf(";\n", arrow, StringComparison.Ordinal);
            return end < 0 ? text[arrow..] : text[arrow..end];
        }
        if (brace < 0)
            return string.Empty;

        var depth = 0;
        for (var k = brace; k < text.Length; k++)
        {
            if (text[k] == '{') depth++;
            else if (text[k] == '}' && --depth == 0)
                return text[brace..(k + 1)];
        }
        return text[brace..];
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");

    private static int LineOf(string text, int index) =>
        Normalize(text)[..index].Count(c => c == '\n') + 1;
}
