using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.TestSupport;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-69 (P-8, D-69-3): every consumer class of <c>src/</c> is in exactly one of two lists — bound to an agency
/// (<c>tests/architecture/ops069-agency-bound-consumers.json</c>: its messages carry X-Tenant-ID, it runs inside that agency, a
/// message without the header is refused) or national/platform (<see cref="ConsumerTenantBinding.PlatformConsumers"/>: it runs inside
/// the national tenant on purpose). A new consumer in neither list, or in both, fails by name; a stale entry fails too. And the SQL
/// of the careers portal's public read that the bootstrap applies equals the migration's (TenantRlsMigrationHelper).
/// </summary>
public class Ops069ConsumerTenantBindingTests
{
    private const string AgencyBoundPath = "tests/architecture/ops069-agency-bound-consumers.json";

    private static readonly Regex Namespace = new(@"namespace\s+([\w.]+)", RegexOptions.Compiled);
    private static readonly Regex ConsumerClass = new(@"class\s+(\w+)(?:<[^>]*>)?(?:\([^)]*\))?\s*:\s*([^{]*?)\{", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>The consumer classes a C# file declares (a class whose base list names IConsumer&lt;&gt;), by full name.</summary>
    public static IEnumerable<string> ConsumersIn(string source)
    {
        if (!source.Contains("IConsumer<", StringComparison.Ordinal))
            yield break;
        var ns = Namespace.Match(source) is { Success: true } m ? m.Groups[1].Value : "";
        foreach (Match c in ConsumerClass.Matches(source))
        {
            if (Regex.IsMatch(c.Groups[2].Value, @"\bIConsumer<"))
                yield return ns + "." + c.Groups[1].Value;
        }
    }

    private static HashSet<string> ConsumersOfTheCode()
    {
        var sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}Tests{sep}", StringComparison.Ordinal)
                        && !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal)
                        && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .SelectMany(f => ConsumersIn(global::System.IO.File.ReadAllText(f)))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> AgencyBound()
    {
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, AgencyBoundPath)));
        return doc.RootElement.GetProperty("consumers").EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
    }

    [Fact]
    public void Every_consumer_is_in_exactly_one_list_and_no_entry_is_stale()
    {
        var code = ConsumersOfTheCode();
        var agency = AgencyBound();
        var platform = ConsumerTenantBinding.PlatformConsumers.ToHashSet(StringComparer.Ordinal);
        Assert.True(code.Count > 100, $"the scan found only {code.Count} consumers");

        var neither = code.Where(c => !agency.Contains(c) && !platform.Contains(c)).OrderBy(c => c, StringComparer.Ordinal).ToList();
        Assert.True(neither.Count == 0,
            $"A consumer is bound to no list: add it to {AgencyBoundPath} (its messages carry the agency) or, for a national or platform " +
            "message, to ConsumerTenantBinding.PlatformConsumers and PlatformMessages:\n" + string.Join('\n', neither));
        var both = agency.Intersect(platform).ToList();
        Assert.True(both.Count == 0, "In both lists:\n" + string.Join('\n', both));
        var stale = agency.Union(platform).Where(c => !code.Contains(c)).ToList();
        Assert.True(stale.Count == 0, "Listed but no such consumer in src/:\n" + string.Join('\n', stale));
    }

    [Fact]
    public void The_scan_finds_a_planted_consumer_that_no_list_names()
    {
        const string planted = """
            namespace Planted.Consumers;
            public sealed class PlantedConsumer(IThing thing) : IConsumer<IEmployeeCreated>
            {
                public Task Consume(ConsumeContext<IEmployeeCreated> context) => Task.CompletedTask;
            }
            public sealed class NotAConsumer : IDisposable { public void Dispose() { } }
            """;
        var found = ConsumersIn(planted).ToList();
        Assert.Equal(["Planted.Consumers.PlantedConsumer"], found);
        Assert.DoesNotContain(found.Single(), AgencyBound());
        Assert.DoesNotContain(found.Single(), ConsumerTenantBinding.PlatformConsumers);
    }

    [Fact]
    public void The_bootstraps_careers_read_sql_equals_the_migrations()
    {
        static string Normalize(string sql) => Regex.Replace(sql, @"\s+", " ").Trim();
        var file = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "scripts", "sql", "ops069-public-careers-read.sql"));
        var start = file.IndexOf("DO $$\nBEGIN", StringComparison.Ordinal);
        var end = file.IndexOf("END $$;", start, StringComparison.Ordinal) + "END $$;".Length;
        Assert.True(start >= 0 && end > start, "the apply block of ops069-public-careers-read.sql is missing");
        Assert.Equal(Normalize(TenantRlsMigrationHelper.PublicCareersReadSql), Normalize(file[start..end]));
        foreach (var (table, _) in TenantRlsMigrationHelper.PublicCareersReadPolicies)
            Assert.Contains($"'{table}'", file[end..], StringComparison.Ordinal);
    }
}
