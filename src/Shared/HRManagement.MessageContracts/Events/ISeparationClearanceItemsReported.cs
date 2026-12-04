namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-62 (§3, G-SEP-06): a clearance service (Admin.Logistics, IT.Infra) reports the leaver's open items — custody it holds, devices
/// assigned to him — when its separation party runs, empty or not (an empty report says «nothing open»). Nothing is returned or detached
/// by it: each item is closed later by its owner's own path, with evidence (<see cref="ISeparationClearanceItemClosed"/>).
/// </summary>
public interface ISeparationClearanceItemsReported
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }

    /// <summary>The reporting service: <c>Admin.Logistics</c> or <c>IT.Infra</c> (the saga's party names).</summary>
    string Service { get; }

    SeparationClearanceReportedItem[] Items { get; }
    DateTime ReportedAt { get; }
    Guid? TenantId { get; }

    int SchemaVersion => 1;
}

/// <summary>One open item of a clearance report. <see cref="ItemRef"/> is unique within its service for one separation.</summary>
public sealed class SeparationClearanceReportedItem
{
    /// <summary><c>Asset</c> or <c>Device</c>.</summary>
    public string ItemType { get; set; } = string.Empty;

    public string ItemRef { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsPrivileged { get; set; }
}
