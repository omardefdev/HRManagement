using System.Diagnostics;
using HRManagement.Gateway.Middleware;
using HRManagement.Gateway.Models;
using HRManagement.Gateway.Services;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Serilog.Events;
using Serilog.Parsing;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-68 (§3, D-68-3, AC-V1T-68c): the segment after a configured prefix (default <c>/api/files/links/</c>) is replaced by
/// <c>[redacted]</c> wherever a request path is kept: the gateway's audit row and its security events, its log lines, its metrics,
/// every host's Serilog events and the trace tags. Lab values below are made up and grant nothing.
/// </summary>
public class GatewayAuditPathRedactionTests
{
    private const string LinkValue = "AbcLinkValue001.SigPart_02";

    private static readonly PathSegmentRedactor Redactor = PathSegmentRedactor.Default;

    [Theory]
    [InlineData("/api/files/links/" + LinkValue, "/api/files/links/[redacted]")]
    [InlineData("/api/files/links/" + LinkValue + "/", "/api/files/links/[redacted]/")]
    [InlineData("/API/Files/LINKS/" + LinkValue, "/API/Files/LINKS/[redacted]")]
    [InlineData("/api/files/links%2F" + LinkValue, "/api/files/links%2F[redacted]")]
    [InlineData("/api/files/links%2f" + LinkValue + "?download=1", "/api/files/links%2f[redacted]?download=1")]
    // PLAN-68 review: a percent-encoded letter of the prefix (Kestrel decodes it to the route; a raw URI keeps it), an encoded slash anywhere.
    [InlineData("/api/files/link%73/" + LinkValue, "/api/files/link%73/[redacted]")]
    [InlineData("/%61pi/FILES/%6C%69nks/" + LinkValue, "/%61pi/FILES/%6C%69nks/[redacted]")]
    [InlineData("/api%2Ffiles%2Flinks%2F" + LinkValue, "/api%2Ffiles%2Flinks%2F[redacted]")]
    [InlineData("http://file-storage-web:8080/api/files/links/" + LinkValue, "http://file-storage-web:8080/api/files/links/[redacted]")]
    [InlineData("Request starting HTTP/1.1 GET http://hr-gateway:8080/api/files/links/" + LinkValue + " - - -",
        "Request starting HTTP/1.1 GET http://hr-gateway:8080/api/files/links/[redacted] - - -")]
    public void The_segment_after_the_prefix_is_redacted(string text, string expected)
    {
        Assert.Equal(expected, Redactor.Redact(text));
        Assert.DoesNotContain(LinkValue, Redactor.Redact(text), StringComparison.Ordinal);
        Assert.True(Redactor.HasSecretSegment(text));
    }

    [Theory]
    [InlineData("/api/files/links/")]
    [InlineData("/api/files/links")]
    [InlineData("/api/files/linksets/keep-this")]
    [InlineData("/api/files/xlinks/keep-this")]
    [InlineData("/api/files/00000000-0000-0000-0000-000000000001/references")]
    [InlineData("/ui/hr-core/Employees")]
    [InlineData("")]
    public void A_path_that_only_looks_alike_or_ends_at_the_prefix_is_kept(string text)
    {
        Assert.Equal(text, Redactor.Redact(text));
        Assert.False(Redactor.HasSecretSegment(text));
    }

    [Fact]
    public void The_prefixes_come_from_the_setting_and_the_default_is_the_file_link()
    {
        // PLAN-80 (P-9): and a training certificate's code on its public page.
        Assert.Equal(["/api/files/links/", "/verify/training/"], PathSegmentRedactor.FromConfiguration(new ConfigurationBuilder().Build()).Prefixes);

        var configured = PathSegmentRedactor.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [PathSegmentRedactor.ConfigurationKey + ":0"] = "/api/files/links/",
                [PathSegmentRedactor.ConfigurationKey + ":1"] = "api/portal/invite"
            })
            .Build());
        Assert.Equal(["/api/files/links/", "/api/portal/invite/"], configured.Prefixes);
        // A new compiled pattern's first match can pass its 250 ms timeout on a loaded machine, and the redactor then returns the
        // placeholder alone (by design: never keep what could not be checked); this test is about the prefixes, so the pattern is
        // warmed first (PLAN-71: it failed two full unit runs in three on the local CI of a loaded machine).
        configured.Redact("/api/portal/invite/warm");
        Assert.Equal("/api/portal/invite/[redacted]", configured.Redact("/api/portal/invite/OneTimeValue9"));
    }

    /// <summary>PLAN-80 (P-9): a certificate's code on the public page is kept neither in a path nor in a log line (a made-up code).</summary>
    [Theory]
    [InlineData("/verify/training/ABCD-EFGH-JKMN-PQRS", "/verify/training/[redacted]")]
    [InlineData("/Verify/Training/abcdefghjkmnpqrs", "/Verify/Training/[redacted]")]
    [InlineData("Request starting HTTP/1.1 GET http://hr-gateway:8080/verify/training/ABCD-EFGH-JKMN-PQRS - - -",
        "Request starting HTTP/1.1 GET http://hr-gateway:8080/verify/training/[redacted] - - -")]
    public void The_public_verification_drops_the_certificates_code(string text, string expected)
    {
        // A compiled pattern's first match can pass its 250 ms timeout on a loaded machine (the placeholder alone, by design): warm both.
        var gateway = GatewayAuditPathRedactor.FromConfiguration(GatewayConfiguration());
        Redactor.Redact("/verify/training/warm");
        gateway.Redact("/verify/training/warm");
        Assert.Equal(expected, Redactor.Redact(text));
        Assert.Equal(expected, gateway.Redact(text));
    }

    /// <summary>The gateway's own settings file names both prefixes.</summary>
    private static IConfiguration GatewayConfiguration() => new ConfigurationBuilder()
        .AddJsonFile(HRManagement.TestSupport.RepoPaths.Resolve("src", "Gateway", "HRManagement.Gateway", "appsettings.json"))
        .Build();

    [Fact]
    public void A_log_text_has_no_line_break()
    {
        Assert.Equal("GET /api/files/links/[redacted]x", Redactor.ForLog("GET /api/files/links/" + LinkValue + "\r\nx"));
    }

    [Fact]
    public async Task The_audit_row_and_its_security_event_keep_the_redacted_path()
    {
        var queue = new CapturingQueue();
        var security = new CapturingSecurity();
        var middleware = new GatewayAuditMiddleware(ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        });
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.Path = "/api/files/links/" + LinkValue;
        ctx.Items[CorrelationIdMiddleware.ItemKey] = "corr-68c";

        await middleware.InvokeAsync(ctx, queue, security, NullLogger<GatewayAuditMiddleware>.Instance, GatewayAuditPathRedactor.Default);

        Assert.Equal("/api/files/links/[redacted]", queue.Last!.Path);
        var privileged = Assert.Single(security.Events, e => e.EventType == SecurityAuditEventTypes.PrivilegedGateway);
        Assert.Equal("/api/files/links/[redacted]", privileged.Resource);
        Assert.DoesNotContain(LinkValue, System.Text.Json.JsonSerializer.Serialize(queue.Last), StringComparison.Ordinal);
        Assert.All(security.Events, e => Assert.DoesNotContain(LinkValue, e.Resource ?? "", StringComparison.Ordinal));
    }

    [Fact]
    public void The_metrics_keep_no_token_in_their_recent_errors()
    {
        var store = new GatewayRequestMetricsStore(GatewayAuditPathRedactor.Default);
        store.Record("/api/files/links/" + LinkValue, 502, 12);
        var errors = store.Snapshot().RecentErrors;
        Assert.Contains(errors, e => e.Contains("/api/files/links/[redacted] => 502", StringComparison.Ordinal));
        Assert.All(errors, e => Assert.DoesNotContain(LinkValue, e, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_string_property_of_a_log_event_is_redacted_so_the_rendered_line_is_too()
    {
        // The hosting log's Path, the request scope's RequestPath, YARP's targetUrl.
        var template = new MessageTemplateParser().Parse("Request starting {Method} {Path} -> {targetUrl}");
        var logEvent = new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null, template,
        [
            new LogEventProperty("Method", new ScalarValue("GET")),
            new LogEventProperty("Path", new ScalarValue("/api/files/links/" + LinkValue)),
            new LogEventProperty("targetUrl", new ScalarValue("http://file-storage-web:8080/api/files/links/" + LinkValue)),
            new LogEventProperty("RequestPath", new ScalarValue("/api/files/links/" + LinkValue)),
            new LogEventProperty("StatusCode", new ScalarValue(200)),
            // PLAN-68 review: an HttpClient's request URI is logged as a Uri, not a string.
            new LogEventProperty("Uri", new ScalarValue(new Uri("http://file-storage-web:8080/api/files/links/" + LinkValue)))
        ]);

        new RedactedPathLogEnricher(Redactor).Enrich(logEvent, null!);

        var rendered = logEvent.RenderMessage();
        Assert.Equal("Request starting \"GET\" \"/api/files/links/[redacted]\" -> \"http://file-storage-web:8080/api/files/links/[redacted]\"", rendered);
        Assert.Equal("\"/api/files/links/[redacted]\"", logEvent.Properties["RequestPath"].ToString());
        Assert.Equal("200", logEvent.Properties["StatusCode"].ToString());
        Assert.Equal("\"http://file-storage-web:8080/api/files/links/[redacted]\"", logEvent.Properties["Uri"].ToString());
    }

    [Fact]
    public void A_trace_keeps_the_url_tags_with_the_segment_redacted()
    {
        using var activity = new Activity("plan68").Start();
        activity.SetTag("url.path", "/api/files/links/" + LinkValue);
        activity.SetTag("url.full", "http://file-storage-web:8080/api/files/links/" + LinkValue + "?x=1");
        activity.SetTag("http.route", "api/files/links/{token}");

        new PiiScrubActivityProcessor().OnEnd(activity);

        Assert.Equal("/api/files/links/[redacted]", activity.GetTagItem("url.path"));
        Assert.Equal("http://file-storage-web:8080/api/files/links/[redacted]?x=1", activity.GetTagItem("url.full"));
        Assert.Equal("api/files/links/{token}", activity.GetTagItem("http.route"));
    }

    [Fact]
    public void The_hash_chain_seals_the_time_as_the_table_keeps_it()
    {
        var at = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero).AddTicks(1234567);
        var entry = new GatewayAuditEntry { OccurredAtUtc = at, Method = "GET", Path = "/api/files/links/[redacted]", ChainKey = AuditHashChain.DefaultChainKey, SequenceNumber = 7 };

        AuditHashChain.Seal(entry, AuditHashChain.GenesisPrevHash);

        Assert.Equal(at.UtcTicks - 7, entry.OccurredAtUtc.UtcTicks);
        // Read back from PostgreSQL (microseconds), the row verifies.
        var readBack = new GatewayAuditEntry
        {
            OccurredAtUtc = new DateTimeOffset(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero),
            Method = entry.Method,
            Path = entry.Path,
            ChainKey = entry.ChainKey,
            SequenceNumber = entry.SequenceNumber,
            PrevHash = entry.PrevHash,
            EventHash = entry.EventHash
        };
        Assert.True(AuditHashChain.Verify(readBack));
    }

    private sealed class CapturingQueue : IGatewayAuditQueue
    {
        public GatewayAuditEntry? Last { get; private set; }
        public int OverflowFileCount => 0;
        public int DlqFileCount => 0;
        public long PeekNextSequenceNumber() => 1;

        public bool TryEnqueue(GatewayAuditEntry entry)
        {
            Last = entry;
            return true;
        }
    }

    private sealed class CapturingSecurity : ISecurityAuditPublisher
    {
        public List<SecurityAuditEvent> Events { get; } = [];

        public Task PublishAsync(SecurityAuditEvent evt, CancellationToken ct = default)
        {
            lock (Events)
                Events.Add(evt);
            return Task.CompletedTask;
        }

        public void RecordLookupHit(string? actorSub, string correlationId) { }
    }
}
