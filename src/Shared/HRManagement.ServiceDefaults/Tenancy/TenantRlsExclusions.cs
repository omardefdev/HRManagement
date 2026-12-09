namespace HRManagement.ServiceDefaults.Tenancy;

/// <summary>
/// TEN-002C's tables excluded from row-level security by name (global by design), and MassTransit's own tables. The same list as
/// the SQL of <see cref="TenantRlsMigrationHelper"/> and <c>scripts/sql/ten002c-harden-tenant-rls.sql</c> (a unit test compares
/// them). PLAN-69 adds nothing to it.
/// </summary>
public static class TenantRlsExclusions
{
    public static readonly IReadOnlyList<string> Tables =
    [
        "Tenants",
        "TenantAssignmentRules",
        "TenantQuarantineEntries",
        "SodRules",
        "ConflictingRolePairs",
        "AuditLogs",
        "EntityAuditLogs"
    ];

    public static readonly IReadOnlyList<string> TablePrefixes = ["InboxState", "OutboxState", "OutboxMessage"];

    public static bool IsExcluded(string table)
    {
        if (Tables.Contains(table, StringComparer.Ordinal))
            return true;
        foreach (var prefix in TablePrefixes)
        {
            if (table.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
