using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.TestSupport;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-69 (P-8): the publisher's guard. Every publication of an agency-bound event goes through the one bus configuration that puts
/// the agency (TenantIdFlow) on publications and on sends — the EF outbox stores the header with the message at publish time — and no
/// service configures a bus of its own; a job inside <see cref="TenantScope"/> therefore publishes with the agency it is working in.
/// </summary>
public class Ops069PublisherGuardTests
{
    private static readonly Regex OwnBus = new(@"\.AddMassTransit\s*[<(]|\bUsingRabbitMq\s*\(|\bUsingInMemory\s*\(", RegexOptions.Compiled);

    public static IEnumerable<string> OwnBusConfigurations(string relativePath, string source) =>
        relativePath.EndsWith("HRManagement.ServiceDefaults/MassTransitExtensions.cs", StringComparison.Ordinal)
            ? []
            : OwnBus.Matches(source).Select(m => $"{relativePath}:{source[..m.Index].Count(c => c == '\n') + 1}");

    [Fact]
    public void Every_bus_is_the_shared_one_that_puts_the_agency_on_publications_and_sends()
    {
        var sep = Path.DirectorySeparatorChar;
        var src = Path.Combine(RepoPaths.Root, "src");
        var own = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}Tests{sep}", StringComparison.Ordinal)
                        && !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal)
                        && !f.Contains($"{sep}Migrations{sep}", StringComparison.Ordinal))
            .SelectMany(f => OwnBusConfigurations(Path.GetRelativePath(RepoPaths.Root, f).Replace('\\', '/'), global::System.IO.File.ReadAllText(f)))
            .ToList();
        Assert.True(own.Count == 0, "A bus configured outside ServiceDefaults' AddHrMassTransit would publish without the agency:\n" + string.Join('\n', own));

        var shared = global::System.IO.File.ReadAllText(Path.Combine(src, "Shared", "HRManagement.ServiceDefaults", "MassTransitExtensions.cs"));
        Assert.Matches(new Regex(@"ConfigurePublish\(pub => pub\.UseExecute\(ctx =>\s*\{[^}]*ApplyOutboundTenantId\(ctx\);", RegexOptions.Singleline), shared);
        Assert.Contains("cfg.ConfigureSend(send => send.UseExecute(ApplyOutboundTenantId));", shared, StringComparison.Ordinal);
    }

    [Fact]
    public void The_scan_finds_a_planted_bus_of_its_own()
    {
        Assert.Single(OwnBusConfigurations("src/Services/Planted/Program.cs", "builder.Services.AddMassTransit(x => x.UsingInMemory());").Take(1));
        Assert.Empty(OwnBusConfigurations("src/Shared/HRManagement.ServiceDefaults/MassTransitExtensions.cs", "services.AddMassTransit(x => {});"));
    }

    [Fact]
    public async Task A_job_inside_the_agency_loop_publishes_with_the_agency_it_is_working_in()
    {
        var a = Guid.Parse("a0000001-0000-4000-8000-000000000001");
        var b = Guid.Parse("a0000002-0000-4000-8000-000000000001");
        var headers = new List<string?>();
        await using var provider = new ServiceCollection().BuildServiceProvider();

        var run = await TenantScope.RunForTenantsAsync(provider.GetRequiredService<IServiceScopeFactory>(), "ops069-publish-probe", [a, b],
            (_, _, _) =>
            {
                var sent = new StubSendHeaders();
                var context = new Mock<SendContext>();
                context.SetupGet(c => c.Headers).Returns(sent);
                MassTransitExtensions.ApplyOutboundTenantId(context.Object);
                headers.Add(sent.TryGetHeader(TenantIdMiddleware.HeaderName, out var value) ? (string)value : null);
                return Task.CompletedTask;
            }, CancellationToken.None);

        Assert.Empty(run.Failed);
        Assert.Equal([a.ToString("D"), b.ToString("D")], headers);

        // Outside any agency nothing is stamped (and an agency-bound message without its header is refused by its consumer).
        var none = new StubSendHeaders();
        var outside = new Mock<SendContext>();
        outside.SetupGet(c => c.Headers).Returns(none);
        MassTransitExtensions.ApplyOutboundTenantId(outside.Object);
        Assert.False(none.TryGetHeader(TenantIdMiddleware.HeaderName, out _));
    }

    private sealed class StubSendHeaders : SendHeaders
    {
        private readonly Dictionary<string, object> _values = new(StringComparer.OrdinalIgnoreCase);

        public void Set(string key, string? value) => Set(key, value, true);

        public void Set(string key, object? value, bool overwrite = true)
        {
            if (!overwrite && _values.ContainsKey(key))
                return;
            if (value is null)
                _values.Remove(key);
            else
                _values[key] = value;
        }

        public IEnumerable<KeyValuePair<string, object>> GetAll() => _values;

        public bool TryGetHeader(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out object? value) =>
            _values.TryGetValue(key, out value);

        public T? Get<T>(string key, T? defaultValue = null) where T : class =>
            _values.TryGetValue(key, out var value) && value is T typed ? typed : defaultValue;

        public T? Get<T>(string key, T? defaultValue = null) where T : struct => defaultValue;

        public IEnumerator<HeaderValue> GetEnumerator() =>
            _values.Select(kv => new HeaderValue(kv.Key, kv.Value)).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
