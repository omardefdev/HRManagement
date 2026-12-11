using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.TestSupport.Wiring;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using YamlDotNet.RepresentationModel;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-70 (P-8, AC-OPS-70f): a restore drill reaches nothing outside its own project. The list of outward effects and
/// background jobs (deploy/vps/restore-drill-isolation.json) and the drill overlay (docker-compose.restore-drill.yml) say the
/// same thing; a new background job, or a new URL in the chain that points outside the project, fails here until it is
/// listed. The shared hold (RestoreDrillJobHold) can never stay on by mistake: the production guard refuses it by name.
/// </summary>
[Trait("Plan", "70")]
public sealed class Ops070RestoreDrillIsolationTests
{
    private static readonly string Root = Ops070BackupCatalogTests.RepoRoot;

    private static readonly string[] DemoChain =
    [
        "docker-compose.yml", "docker-compose.services.yml", "docker-compose.images.yml", "docker-compose.production.yml",
        "docker-compose.vps.yml", "docker-compose.vps-demo.yml", "docker-compose.posture-db-demo.yml",
    ];

    private static readonly string[] DrillChain = [.. DemoChain, "docker-compose.restore-drill.yml"];

    private static JsonElement Isolation()
    {
        using var doc = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(Root, "deploy", "vps", "restore-drill-isolation.json")));
        return doc.RootElement.Clone();
    }

    private static YamlMappingNode Services(string file)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(global::System.IO.File.ReadAllText(Path.Combine(Root, file))));
        var root = (YamlMappingNode)stream.Documents[0].RootNode;
        return root.Children.TryGetValue(new YamlScalarNode("services"), out var s) ? (YamlMappingNode)s : new YamlMappingNode();
    }

    [Fact]
    public void Every_outward_effect_is_switched_off_in_the_drill_on_every_service_it_names()
    {
        var env = ComposeEffectiveEnvironment.Load(Root, DrillChain);
        var problems = new List<string>();
        foreach (var effect in Isolation().GetProperty("effects").EnumerateArray())
        {
            var key = effect.GetProperty("key").GetString()!;
            var want = effect.GetProperty("drillValue").GetString()!;
            foreach (var service in effect.GetProperty("services").EnumerateArray().Select(s => s.GetString()!))
            {
                if (!env.TryGetValue(service, out var vars) || !vars.TryGetValue(key, out var got))
                    problems.Add($"{effect.GetProperty("id").GetString()}: {service} does not set {key} in the drill");
                else if (got != want)
                    problems.Add($"{effect.GetProperty("id").GetString()}: {service} sets {key}={got}, the list says {want}");
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Every_background_job_of_the_source_is_classified_and_held_in_the_drill()
    {
        var classRx = new Regex(@"class\s+(?<name>\w+)(?:<[^>{]*>)?\s*(?:\((?:[^()]|\([^()]*\))*\))?\s*:\s*(?:[\w.]+\s*,\s*)*BackgroundService\b",
            RegexOptions.Singleline);
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Root, file).Replace('\\', '/');
            if (rel.Contains("/Tests/", StringComparison.Ordinal) || rel.Contains("/bin/", StringComparison.Ordinal) || rel.Contains("/obj/", StringComparison.Ordinal))
                continue;
            var text = global::System.IO.File.ReadAllText(file);
            foreach (Match m in classRx.Matches(text))
                found[m.Groups["name"].Value] = text;
        }

        var jobs = Isolation().GetProperty("jobs").EnumerateArray().ToDictionary(j => j.GetProperty("class").GetString()!, j => j);
        var unlisted = found.Keys.Where(k => !jobs.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.True(unlisted.Count == 0,
            "background job(s) not in deploy/vps/restore-drill-isolation.json (classify each: switch, shared, in-project): " + string.Join(", ", unlisted));
        var stale = jobs.Keys.Where(k => !found.ContainsKey(k)).ToList();
        Assert.True(stale.Count == 0, "listed job(s) that no longer exist: " + string.Join(", ", stale));

        var env = ComposeEffectiveEnvironment.Load(Root, DrillChain);
        var apps = env.Keys.Where(s => s.EndsWith("-web", StringComparison.Ordinal) || s == "hr-gateway").ToList();
        var problems = new List<string>();
        foreach (var (name, job) in jobs)
        {
            switch (job.GetProperty("hold").GetString())
            {
                case "shared":
                    if (!found[name].Contains("RestoreDrillJobHold.SkipCycle(", StringComparison.Ordinal))
                        problems.Add($"{name}: listed as held by the shared switch, but its source never calls RestoreDrillJobHold.SkipCycle");
                    break;
                case "switch":
                    var key = job.GetProperty("key").GetString()!;
                    var service = job.GetProperty("service").GetString()!;
                    foreach (var s in service == "*" ? apps : [service])
                        if (!env.TryGetValue(s, out var vars) || !vars.TryGetValue(key, out var value) || value != "false")
                            problems.Add($"{name}: {s} must set {key}=false in the drill");
                    break;
                case "in-project":
                case "abstract":
                    if (string.IsNullOrWhiteSpace(job.TryGetProperty("reason", out var r) ? r.GetString() : null))
                        problems.Add($"{name}: an in-project job needs its reason");
                    break;
                default:
                    problems.Add($"{name}: unknown hold '{job.GetProperty("hold").GetString()}'");
                    break;
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void No_url_in_the_drill_chain_points_outside_the_project()
    {
        var env = ComposeEffectiveEnvironment.Load(Root, DrillChain);
        var services = env.Keys.ToHashSet(StringComparer.Ordinal);
        var urlRx = new Regex(@"(?:https?|amqps?|s3|smtps?)://(?<host>\$\{[^}]+\}|[^/:;\s""]+)", RegexOptions.CultureInvariant);
        var outside = new List<string>();
        foreach (var (service, vars) in env)
            foreach (var (key, value) in vars)
                foreach (Match m in urlRx.Matches(value))
                {
                    var host = m.Groups["host"].Value;
                    var ok = services.Contains(host) || host is "localhost" or "127.0.0.1"
                             || host.StartsWith("${APP_DOMAIN", StringComparison.Ordinal) || host.StartsWith("${SSO_DOMAIN", StringComparison.Ordinal);
                    if (!ok)
                        outside.Add($"{service}: {key} -> {host}");
                }

        Assert.True(outside.Count == 0, "URLs outside the drill's project (list them in restore-drill-isolation.json and switch them off in the overlay):\n"
                                        + string.Join("\n", outside));
    }

    [Fact]
    public void The_drill_has_no_fixed_name_no_public_port_and_never_starts_seq_or_the_backup()
    {
        var named = DemoChain.SelectMany(f => Services(f).Children)
            .Where(s => s.Value is YamlMappingNode m && m.Children.ContainsKey(new YamlScalarNode("container_name")))
            .Select(s => ((YamlScalarNode)s.Key).Value!).Distinct().ToList();
        Assert.NotEmpty(named);
        var overlay = Services("docker-compose.restore-drill.yml");
        foreach (var service in named)
        {
            Assert.True(overlay.Children.TryGetValue(new YamlScalarNode(service), out var node), $"the drill overlay does not reset {service}'s container_name");
            var reset = ((YamlMappingNode)node).Children.TryGetValue(new YamlScalarNode("container_name"), out var cn) ? (YamlScalarNode)cn : null;
            Assert.True(reset is not null && reset.Tag.Value == "!reset", $"{service}: container_name must be '!reset null' in the drill");
        }

        var text = global::System.IO.File.ReadAllText(Path.Combine(Root, "docker-compose.restore-drill.yml"));
        var edge = (YamlMappingNode)overlay.Children[new YamlScalarNode("edge")];
        var ports = (YamlSequenceNode)edge.Children[new YamlScalarNode("ports")];
        Assert.Equal("!override", ports.Tag.Value);
        Assert.All(ports.Children.Cast<YamlScalarNode>(), p => Assert.StartsWith("127.0.0.1:", p.Value));
        foreach (var never in new[] { "seq", "hrm-backup" })
        {
            var profiles = (YamlSequenceNode)((YamlMappingNode)overlay.Children[new YamlScalarNode(never)]).Children[new YamlScalarNode("profiles")];
            Assert.Equal(["never-in-a-restore-drill"], profiles.Children.Cast<YamlScalarNode>().Select(p => p.Value));
        }

        Assert.Contains("subnet: ${HRM_DRILL_EDGE_SUBNET:-172.29.0.0/24}", text);
        Assert.DoesNotContain("network_mode: host", text);
        Assert.DoesNotContain("external:", text);
    }

    [Fact]
    public void Only_the_drill_overlay_sets_the_shared_hold()
    {
        var setters = Directory.EnumerateFiles(Root, "docker-compose*.yml")
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "src"), "appsettings*.json", SearchOption.AllDirectories))
            .Concat([Path.Combine(Root, "deploy", "vps", ".env.vps.example")])
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => Regex.IsMatch(global::System.IO.File.ReadAllText(f), @"RestoreDrill(__|"":\s*\{\s*""|:)HoldJobsUntilUtc"))
            .Select(f => Path.GetFileName(f))
            .Order(StringComparer.Ordinal)
            .ToList();
        // The two drill overlays (the single host's and the acceptance chain's second project), each from the required variable.
        Assert.Equal(["docker-compose.acceptance-restore-drill.yml", "docker-compose.restore-drill.yml"], setters);
        foreach (var overlay in setters)
            Assert.Matches(@"RestoreDrill__HoldJobsUntilUtc: \$\{HRM_DRILL_HOLD_JOBS_UNTIL:\?", global::System.IO.File.ReadAllText(Path.Combine(Root, overlay)));
    }

    [Theory]
    [InlineData("", false, null)]
    [InlineData("2026-12-11T18:00:00Z", true, null)]
    [InlineData("2026-12-11T08:00:00Z", false, null)]
    [InlineData("2026-12-12T13:00:00Z", false, "more than 24 hours")]
    [InlineData("2026-12-11 18:00", false, "not a UTC time")]
    [InlineData("tomorrow", false, "not a UTC time")]
    public void The_hold_holds_until_its_utc_time_and_the_guard_refuses_a_long_or_unreadable_one(string value, bool held, string? problem)
    {
        var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [RestoreDrillJobHold.HoldUntilKey] = value }).Build();
        Assert.Equal(held && problem is null, RestoreDrillJobHold.IsHeld(config, now, out _));
        var found = RestoreDrillJobHold.Problem(value, now);
        if (problem is null)
            Assert.Null(found);
        else
            Assert.Contains(problem, found!.Value.En, StringComparison.Ordinal);
    }

    [Fact]
    public void The_production_guard_names_the_hold_when_it_would_last_more_than_a_day()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [RestoreDrillJobHold.HoldUntilKey] = DateTimeOffset.UtcNow.AddDays(3).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
        }).Build();
        var report = ProductionConfigurationGuard.Evaluate(config, new TestHostEnvironment("Production"), new ProductionConfigurationGuardOptions());
        var failure = Assert.Single(report.Failures, f => f.Key == RestoreDrillJobHold.HoldUntilKey);
        Assert.Contains("more than 24 hours", failure.ReasonEn, StringComparison.Ordinal);

        var ok = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [RestoreDrillJobHold.HoldUntilKey] = DateTimeOffset.UtcNow.AddHours(6).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
        }).Build();
        Assert.DoesNotContain(ProductionConfigurationGuard.Evaluate(ok, new TestHostEnvironment("Production"), new ProductionConfigurationGuardOptions()).Failures,
            f => f.Key == RestoreDrillJobHold.HoldUntilKey);
    }

    [Fact]
    public void A_held_job_skips_its_cycle_and_says_why()
    {
        var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var held = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [RestoreDrillJobHold.HoldUntilKey] = "2026-12-11T13:00:00Z" }).Build();
        var clock = new FixedClock(now);
        Assert.True(RestoreDrillJobHold.SkipCycle(held, clock, NullLogger.Instance, "test-job"));
        Assert.False(RestoreDrillJobHold.SkipCycle(new ConfigurationBuilder().Build(), clock, NullLogger.Instance, "test-job"));
        Assert.False(RestoreDrillJobHold.SkipCycle(null, clock, NullLogger.Instance, "test-job"));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
