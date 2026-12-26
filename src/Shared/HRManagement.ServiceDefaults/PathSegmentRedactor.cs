using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Serilog.Core;
using Serilog.Events;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// PLAN-68 (§3, D-68-3): a request path whose next segment after a configured prefix grants access by itself (a File.Storage link's
/// token) is never stored or logged as it came. The segment after each prefix of <c>GatewayAudit:RedactedPathSegments</c> (default
/// <c>["/api/files/links/"]</c>) becomes <c>[redacted]</c>, wherever the prefix stands in the text (a path, a URL, a log line), in any
/// letter case, with an encoded slash (<c>%2F</c>) taken for a slash and any other character of the prefix percent-encoded. The
/// gateway's audit row, its log lines, its metrics, every host's Serilog events and its trace tags pass through it.
/// </summary>
public sealed class PathSegmentRedactor
{
    public const string ConfigurationKey = "GatewayAudit:RedactedPathSegments";
    public const string Placeholder = "[redacted]";
    /// <summary>
    /// A File.Storage link's token, and — PLAN-80 (P-9) — a training certificate's code on its public page: each opens something by itself.
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultPrefixes = ["/api/files/links/", "/verify/training/"];

    public static PathSegmentRedactor Default { get; } = new(DefaultPrefixes);

    private readonly Regex? _pattern;
    private readonly string[] _probes;

    public PathSegmentRedactor(IEnumerable<string> prefixes)
    {
        Prefixes = prefixes
            .Select(p => p?.Trim() ?? string.Empty)
            .Where(p => p.Trim('/').Length > 0)
            .Select(p => "/" + p.Trim('/') + "/")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        _probes = Prefixes.Select(p => p.Trim('/').Split('/')[^1]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (Prefixes.Count == 0)
            return;
        // Each character of a prefix may come percent-encoded (Kestrel decodes /api/files/link%73/<token> to the route; a raw URI, as an
        // edge or a client logs it, keeps the encoding), and a slash as %2F; the letter case of both is free.
        var alternatives = Prefixes.Select(p => string.Concat(p.Select(Encodable)));
        _pattern = new Regex(
            "(?<prefix>" + string.Join("|", alternatives) + ")(?<secret>[^/?#\\s\"'<>\\\\]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
            TimeSpan.FromMilliseconds(250));
    }

    private static string Encodable(char c) =>
        c == '/' ? "(?:/|%2F)" : $"(?:{Regex.Escape(c.ToString())}|%{(int)c:X2})";

    /// <summary>The prefixes, each with one leading and one trailing slash.</summary>
    public IReadOnlyList<string> Prefixes { get; }

    /// <summary>The prefixes of <c>GatewayAudit:RedactedPathSegments</c>, or <see cref="DefaultPrefixes"/> when none is set.</summary>
    public static PathSegmentRedactor FromConfiguration(IConfiguration? configuration)
    {
        var configured = configuration?.GetSection(ConfigurationKey).GetChildren()
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!)
            .ToList();
        return configured is { Count: > 0 } ? new PathSegmentRedactor(configured) : Default;
    }

    /// <summary>The text with the segment after each prefix replaced by <see cref="Placeholder"/>; the text itself when there is none.</summary>
    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text) || _pattern is null || !MayContain(text))
            return text ?? string.Empty;
        try
        {
            return _pattern.Replace(text, m => m.Groups["prefix"].Value + Placeholder);
        }
        catch (RegexMatchTimeoutException)
        {
            // Never keep what could not be checked.
            return Placeholder;
        }
    }

    /// <summary>
    /// A request text for a log line: redacted, and with no line break, so it cannot start a forged line (cs/log-forging).
    /// </summary>
    public string ForLog(string? text) =>
        Redact(text).Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);

    public bool HasSecretSegment(string? text) =>
        !string.IsNullOrEmpty(text) && _pattern is not null && MayContain(text) && _pattern.IsMatch(text);

    private bool MayContain(string text)
    {
        // A percent sign may stand for any letter of a prefix: the full pattern decides then.
        if (text.Contains('%', StringComparison.Ordinal))
            return true;
        foreach (var probe in _probes)
            if (text.Contains(probe, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}

/// <summary>
/// PLAN-68 (§3): every string property of a Serilog event passes through <see cref="PathSegmentRedactor"/>: the hosting log's
/// <c>Path</c>, the request scope's <c>RequestPath</c>, YARP's <c>targetUrl</c>, any line that names a path. The rendered message is
/// built from these properties, so the console, the file and Seq all receive the redacted value; no log level is lowered for it.
/// </summary>
public sealed class RedactedPathLogEnricher(PathSegmentRedactor redactor) : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        List<LogEventProperty>? replaced = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            // A string, or a Uri (an HttpClient's request URI is logged as one).
            var text = value is ScalarValue { Value: string s } ? s : value is ScalarValue { Value: Uri uri } ? uri.OriginalString : null;
            if (text is not null && redactor.HasSecretSegment(text))
                (replaced ??= []).Add(new LogEventProperty(name, new ScalarValue(redactor.Redact(text))));
        }

        if (replaced is null)
            return;
        foreach (var property in replaced)
            logEvent.AddOrUpdateProperty(property);
    }
}
