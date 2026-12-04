namespace HRManagement.MessageContracts.Events;

/// <summary>
/// PLAN-62 (§3): an item of a leaver's clearance closed by its owner's own path — the custody returned with its evidence, a loss
/// approved, the device received — or withdrawn when the separation's compensation gives its mark back.
/// </summary>
public interface ISeparationClearanceItemClosed
{
    Guid SeparationRecordId { get; }
    Guid EmployeeId { get; }
    string Service { get; }
    string ItemRef { get; }

    /// <summary><see cref="SeparationClearanceResolutions"/>.</summary>
    string Resolution { get; }

    string? EvidenceRef { get; }
    Guid? ClosedByUserId { get; }

    /// <summary>A loss's book value (the asset's <c>Value</c>; PLAN-64 decides a charge).</summary>
    decimal? LiabilityAmount { get; }

    DateTime ClosedAt { get; }
    Guid? TenantId { get; }

    int SchemaVersion => 1;
}

/// <summary>PLAN-62: how a clearance item was closed.</summary>
public static class SeparationClearanceResolutions
{
    public const string Returned = "Returned";
    public const string Lost = "Lost";
    public const string WrittenOff = "WrittenOff";

    /// <summary>The separation's compensation withdrew the item (the employee is not leaving).</summary>
    public const string Withdrawn = "Withdrawn";

    public static readonly IReadOnlyList<string> All = [Returned, Lost, WrittenOff, Withdrawn];
}

/// <summary>PLAN-62: the item types of a clearance report.</summary>
public static class SeparationClearanceItemTypes
{
    public const string Asset = "Asset";
    public const string Device = "Device";
}
