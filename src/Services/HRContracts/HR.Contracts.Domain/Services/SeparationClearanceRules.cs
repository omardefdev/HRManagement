using System.Text.RegularExpressions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;

namespace HR.Contracts.Domain.Services;

/// <summary>
/// PLAN-62 (§3): the clearance's rules, whatever the order of events.
/// <list type="bullet">
/// <item>The status: <c>NotStarted</c> until a service reports; <c>Closed</c> when both clearance services reported and every item is
/// closed or withdrawn (no item at all included); <c>Open</c> otherwise.</item>
/// <item>PLAN-60's rule changes for two items: <see cref="SeparationStep.AssetsReturned"/> and <see cref="SeparationStep.ItAccessRevoked"/>
/// complete when every item of their service is closed or withdrawn — the acknowledgement alone no longer completes them.</item>
/// </list>
/// </summary>
public static class SeparationClearanceRules
{
    public const string AdminLogistics = SeparationChecklistDefaults.PartyAdminLogistics;
    public const string ItInfra = SeparationChecklistDefaults.PartyItInfra;

    /// <summary>The services whose report the clearance waits for.</summary>
    public static readonly IReadOnlyList<string> Services = [AdminLogistics, ItInfra];

    public static string? ServiceFor(SeparationStep step) => step switch
    {
        SeparationStep.AssetsReturned => AdminLogistics,
        SeparationStep.ItAccessRevoked => ItInfra,
        _ => null
    };

    public static SeparationStep? StepFor(string? service) =>
        string.Equals(service, AdminLogistics, StringComparison.OrdinalIgnoreCase) ? SeparationStep.AssetsReturned
        : string.Equals(service, ItInfra, StringComparison.OrdinalIgnoreCase) ? SeparationStep.ItAccessRevoked
        : null;

    public static IReadOnlyList<string> ReportedServices(SeparationRecord record) =>
        string.IsNullOrWhiteSpace(record.ClearanceReportedServices)
            ? []
            : record.ClearanceReportedServices.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Records that <paramref name="service"/> reported; returns false when it had already.</summary>
    public static bool MarkReported(SeparationRecord record, string service)
    {
        var reported = ReportedServices(record).ToList();
        if (reported.Contains(service, StringComparer.OrdinalIgnoreCase))
            return false;
        reported.Add(service);
        record.ClearanceReportedServices = string.Join(',', reported.OrderBy(s => s, StringComparer.Ordinal));
        return true;
    }

    public static SeparationClearanceStatus Compute(IReadOnlyCollection<string> reportedServices, IReadOnlyCollection<SeparationClearanceItem> items)
    {
        if (reportedServices.Count == 0)
            return SeparationClearanceStatus.NotStarted;
        var allReported = Services.All(s => reportedServices.Contains(s, StringComparer.OrdinalIgnoreCase));
        return allReported && items.All(i => i.IsSettled) ? SeparationClearanceStatus.Closed : SeparationClearanceStatus.Open;
    }

    /// <summary>A clearance service's part is clear: it reported, and each of its items is closed or withdrawn.</summary>
    public static bool IsServiceClear(string service, IReadOnlyCollection<string> reportedServices, IReadOnlyCollection<SeparationClearanceItem> items) =>
        reportedServices.Contains(service, StringComparer.OrdinalIgnoreCase)
        && items.Where(i => string.Equals(i.Service, service, StringComparison.OrdinalIgnoreCase)).All(i => i.IsSettled);

    public static int OpenCount(IReadOnlyCollection<SeparationClearanceItem> items, string? service = null) =>
        items.Count(i => !i.IsSettled && (service is null || string.Equals(i.Service, service, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The open count an acknowledgement carries: <c>…:open={n}</c> → n, <c>…:clear</c> → 0, anything else → null.</summary>
    public static int? OpenInEvidence(string? evidence)
    {
        if (string.IsNullOrWhiteSpace(evidence))
            return null;
        var match = Regex.Match(evidence, @":open=(\d+)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (match.Success)
            return int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        return evidence.EndsWith(":clear", StringComparison.Ordinal) ? 0 : null;
    }

    public static string OpenItemsNote(int open) => $"بنود مفتوحة: {open}";
}
