using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-69 (P-10): the guards against a way around row-level security in the product code (src/, tests excluded).
/// <list type="bullet">
/// <item><c>IgnoreTenantFilterForSystem</c> is called only inside <c>NationalScopeQueryExtensions</c> (PLAN-48's one national read
/// path); <see cref="SystemTenantBypassPurpose"/> keeps <c>NationalSharedRead</c> alone — every purpose this plan emptied is gone;</item>
/// <item><c>IgnoreQueryFilters()</c> is called only inside <c>TenantFilterBypass</c>;</item>
/// <item>the two platform helpers are called only at their named sites: <c>IgnoreTenantFilter</c> (none today) and
/// <c>ForPublicCareers</c> (the careers portal's public reads);</item>
/// <item>every hosted service is in <c>tests/architecture/ops069-hosted-services.json</c>, either looping over the agencies (its file
/// runs it through TenantScope) or named global with its reason.</item>
/// </list>
/// Each guard has a planted negative: the scan reports a planted call by file and line.
/// </summary>
public class Ops069SystemBypassArchitectureTests
{
    private const string HostedServicesPath = "tests/architecture/ops069-hosted-services.json";

    /// <summary>Where each bypass may be called (repo-relative files).</summary>
    private static readonly IReadOnlyDictionary<string, string[]> AllowedSites = new Dictionary<string, string[]>
    {
        [@"\.IgnoreTenantFilterForSystem\s*[<(]"] = ["src/Shared/HRManagement.ServiceDefaults/NationalScopeQueryExtensions.cs"],
        [@"\.IgnoreQueryFilters\s*\("] = ["src/Shared/HRManagement.ServiceDefaults/TenantFilterBypass.cs"],
        [@"\.IgnoreTenantFilter\s*[<(]"] = [],
        [@"\.ForPublicCareers\s*\("] =
        [
            "src/Services/HRCore/HR.Core.Web/Controllers/PublicCareersController.cs",
            "src/Services/HRCore/HR.Core.Infrastructure/Services/Recruitment/Competitions/CompetitionIntakeService.cs",
            "src/Services/HRCore/HR.Core.Infrastructure/Services/Recruitment/Competitions/CompetitionResultsService.cs"
        ],
        // PLAN-69 (review): the declared public scope is entered only by the careers portal's public pages.
        [@"\bTenantIdFlow\.EnterPublicScope\s*\("] = ["src/Services/HRCore/HR.Core.Web/Controllers/PublicCareersController.cs"],
        // The raw-connection helper points a session at any agency: only the raw commands that own their agency use it.
        [@"\bTenantSession\.ApplyAsync\s*\("] =
        [
            "src/Shared/HRManagement.ServiceDefaults/Seeding/AcceptanceSeedReceiptStore.cs",
            "src/Services/HRCore/HR.Core.Infrastructure/Services/CodeGeneration/CodeCounterReseeder.cs",
            "src/Services/HRCore/HR.Core.Infrastructure/Services/CodeGeneration/CodeGeneratorService.cs"
        ]
    };

    /// <summary>
    /// PLAN-69 (review): a controller enters an agency only where the agency comes from a row it read (the careers portal) or from a
    /// platform administrator's quarantine decision — never from a route, a form or a header.
    /// </summary>
    private static readonly string[] ControllersEnteringAnAgency =
    [
        "src/Services/HRCore/HR.Core.Web/Controllers/PublicCareersController.cs",
        "src/Services/HRCore/HR.Core.Web/Controllers/TenantQuarantineController.cs"
    ];

    private const string EnterAnAgency = @"\bTenantIdFlow\.(?:Enter|Set|EnterAgencyOf)\s*\(";

    [Fact]
    public void A_controller_enters_an_agency_only_at_the_named_sites()
    {
        var found = ProductSources()
            .Where(s => s.Relative.Contains("/Controllers/", StringComparison.Ordinal))
            .SelectMany(s => CallsOutside(EnterAnAgency, ControllersEnteringAnAgency, s.Relative, s.Text))
            .ToList();
        Assert.True(found.Count == 0, "A controller enters an agency outside the named sites (PLAN-69):\n" + string.Join('\n', found));
        Assert.Equal(["src/Services/Planted/Controllers/PlantedController.cs:2"],
            CallsOutside(EnterAnAgency, ControllersEnteringAnAgency, "src/Services/Planted/Controllers/PlantedController.cs",
                "class C {\nusing var x = TenantIdFlow.Enter(routeId);\n}").ToList());
    }

    private static IEnumerable<(string Relative, string Text)> ProductSources()
    {
        var sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}Tests{sep}", StringComparison.Ordinal)
                        && !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal)
                        && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .Select(f => (Path.GetRelativePath(RepoPaths.Root, f).Replace('\\', '/'), global::System.IO.File.ReadAllText(f)));
    }

    /// <summary>Calls of <paramref name="pattern"/> outside its allowed files, as "file:line" (comment lines left out).</summary>
    public static IEnumerable<string> CallsOutside(string pattern, IReadOnlyCollection<string> allowed, string relative, string text)
    {
        if (allowed.Contains(relative))
            yield break;
        foreach (Match m in Regex.Matches(text, pattern))
        {
            var lineStart = text.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
            var line = text[lineStart..m.Index].TrimStart();
            if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("*", StringComparison.Ordinal))
                continue;
            // Text inside a string literal (an error message naming the API) is not a call: an odd number of quotes before it.
            if (line.Count(c => c == '"') % 2 == 1)
                continue;
            yield return $"{relative}:{text[..m.Index].Count(c => c == '\n') + 1}";
        }
    }

    [Fact]
    public void Each_bypass_is_called_only_at_its_named_sites()
    {
        var sources = ProductSources().ToList();
        var found = AllowedSites
            .SelectMany(rule => sources.SelectMany(s => CallsOutside(rule.Key, rule.Value, s.Relative, s.Text)).Select(site => $"{rule.Key} at {site}"))
            .ToList();
        Assert.True(found.Count == 0, "A tenant-filter bypass outside its named sites (PLAN-69 P-10):\n" + string.Join('\n', found));
    }

    [Fact]
    public void The_bypass_purposes_are_the_national_read_alone()
    {
        Assert.Equal(["NationalSharedRead"], Enum.GetNames<SystemTenantBypassPurpose>());
    }

    [Theory]
    [InlineData("var x = db.Employees.IgnoreTenantFilterForSystem(SystemTenantBypassPurpose.NationalSharedRead);", @"\.IgnoreTenantFilterForSystem\s*[<(]")]
    [InlineData("var x = await db.Files\n    .IgnoreQueryFilters()\n    .ToListAsync();", @"\.IgnoreQueryFilters\s*\(")]
    [InlineData("var x = db.Employees.IgnoreTenantFilter(tenantContext);", @"\.IgnoreTenantFilter\s*[<(]")]
    [InlineData("var x = db.Employees.ForPublicCareers();", @"\.ForPublicCareers\s*\(")]
    [InlineData("using var s = TenantIdFlow.EnterPublicScope();", @"\bTenantIdFlow\.EnterPublicScope\s*\(")]
    [InlineData("await TenantSession.ApplyAsync(connection, routeTenant, null, ct);", @"\bTenantSession\.ApplyAsync\s*\(")]
    public void A_planted_bypass_is_reported_by_file_and_line(string planted, string pattern)
    {
        var text = "namespace Planted;\n// .IgnoreQueryFilters() in a comment is not a call\nclass C {\n" + planted +
                   "\nvar m = \"use TenantIdFlow.EnterPublicScope() or .IgnoreQueryFilters() at a named site\";\n}";
        var found = CallsOutside(pattern, AllowedSites[pattern], "src/Services/Planted/Planted.cs", text).ToList();
        var line = 4 + planted[..Regex.Match(planted, pattern).Index].Count(c => c == '\n');
        Assert.Equal([$"src/Services/Planted/Planted.cs:{line}"], found);
    }

    private static readonly Regex Namespace = new(@"namespace\s+([\w.]+)", RegexOptions.Compiled);
    private static readonly Regex HostedClass = new(@"class\s+(\w+)(?:<[^>]*>)?(?:\([^)]*\))?\s*:\s*([^{]*?)\{", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly string[] AgencyLoopMarks = ["TenantScope.RunForEachAsync", "TenantScope.RunForTenantsAsync", "GatewayAuditAgencies.ReadAllAsync"];

    public static IEnumerable<(string Name, bool Loops)> HostedServicesIn(string text)
    {
        if (!text.Contains("BackgroundService", StringComparison.Ordinal) && !text.Contains("IHostedService", StringComparison.Ordinal))
            yield break;
        var ns = Namespace.Match(text) is { Success: true } m ? m.Groups[1].Value : "";
        var loops = AgencyLoopMarks.Any(mark => text.Contains(mark, StringComparison.Ordinal));
        foreach (Match c in HostedClass.Matches(text))
        {
            if (Regex.IsMatch(c.Groups[2].Value, @"\bBackgroundService\b|\bIHostedService\b"))
                yield return (ns + "." + c.Groups[1].Value, loops);
        }
    }

    [Fact]
    public void Every_hosted_service_loops_over_the_agencies_or_is_named_global_with_its_reason()
    {
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, HostedServicesPath)));
        var loop = doc.RootElement.GetProperty("agencyLoop").EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
        var global = doc.RootElement.GetProperty("global").EnumerateArray()
            .ToDictionary(e => e.GetProperty("service").GetString()!, e => e.GetProperty("reason").GetString()!, StringComparer.Ordinal);
        Assert.All(global, g => Assert.False(string.IsNullOrWhiteSpace(g.Value), $"{g.Key}: no reason"));

        var code = ProductSources().SelectMany(s => HostedServicesIn(s.Text)).ToList();
        Assert.True(code.Count > 50, $"the scan found only {code.Count} hosted services");
        var problems = new List<string>();
        foreach (var (name, loops) in code)
        {
            var inLoop = loop.Contains(name);
            var inGlobal = global.ContainsKey(name);
            if (inLoop == inGlobal)
                problems.Add($"{name}: in {(inLoop ? "both lists" : "neither list")} of {HostedServicesPath}");
            else if (inLoop && !loops)
                problems.Add($"{name}: listed as an agency loop but its file runs nothing through TenantScope");
        }

        var names = code.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        problems.AddRange(loop.Concat(global.Keys).Where(n => !names.Contains(n)).Select(n => $"{n}: listed, but no such hosted service in src/"));
        Assert.True(problems.Count == 0, "PLAN-69 (P-10) hosted services:\n" + string.Join('\n', problems));
    }

    [Fact]
    public void A_planted_hosted_service_in_no_list_and_one_without_the_loop_are_found()
    {
        const string planted = """
            namespace Planted.Jobs;
            public sealed class PlantedSweepJob(IServiceScopeFactory scopes) : BackgroundService
            {
                protected override Task ExecuteAsync(CancellationToken ct) => Task.CompletedTask;
            }
            """;
        var found = HostedServicesIn(planted).ToList();
        Assert.Equal([("Planted.Jobs.PlantedSweepJob", false)], found);
        Assert.Contains(HostedServicesIn(planted.Replace("=> Task.CompletedTask;", "=> TenantScope.RunForEachAsync(scopes, \"x\", (_, _, _) => Task.CompletedTask, ct);")),
            s => s.Loops);
    }
}
