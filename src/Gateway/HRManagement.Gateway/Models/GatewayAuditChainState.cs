namespace HRManagement.Gateway.Models;

/// <summary>Cluster-wide monotonic sequence allocator per audit hash chain (HA-DR).</summary>
public sealed class GatewayAuditChainState
{
    public string ChainKey { get; set; } = "default";
    public long LastSequence { get; set; }

    /// <summary>
    /// PLAN-69 (P-5): the hash of the chain's last entry. Under row-level security the next batch cannot read the last entry of
    /// another agency, so the chain's head is kept here, in this global table, under the chain's lock.
    /// </summary>
    public string? LastEventHash { get; set; }
}
