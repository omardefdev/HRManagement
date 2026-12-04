namespace Admin.Logistics.Domain.Services;

public static class AssetHandoverRules
{
    /// <summary>
    /// A return needs proof (an evidence reference or a file) for a privileged asset and, PLAN-62 (§3, rule 1), for a leaver's custody
    /// whatever the asset: its return closes a clearance item, and an item closes with evidence.
    /// </summary>
    public static bool ReturnNeedsProof(bool isPrivileged, Guid? pendingSeparationRecordId) =>
        isPrivileged || pendingSeparationRecordId is not null;

    public static bool HasProof(string? evidenceRef, Guid? fileId)
    {
        if (fileId.HasValue) return true;
        if (string.IsNullOrWhiteSpace(evidenceRef)) return false;
        var s = evidenceRef.Trim();
        if (string.Equals(s, "موقّع", StringComparison.Ordinal) ||
            string.Equals(s, "موقع", StringComparison.OrdinalIgnoreCase))
            return false;
        return s.Length >= 2;
    }
}
