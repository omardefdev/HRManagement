using System.Net;
using System.Text.RegularExpressions;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-65 (§1): what the hardened AC-01..37 read instead of writing constants — rows of the acceptance databases (psql through the
/// stack's PostgreSQL container), the gateway's audit rows of a request, and the employee export the scope rules apply to.
/// </summary>
internal static class V1Evidence
{
    public const string CoreDb = "hr_core_db";
    public const string AuditDb = "gateway_audit_db";

    public static Task<string> TextAsync(string database, string sql) =>
        AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(database, sql);

    public static Task<long> CountAsync(string database, string sql) =>
        AcceptanceMessagingHelper.QueryAcceptancePostgresScalarAsync(database, sql);

    /// <summary>The ids a query returns as one comma-separated text (<c>string_agg(id::text, ',')</c>).</summary>
    public static async Task<HashSet<Guid>> IdsAsync(string database, string sql)
    {
        var text = await TextAsync(database, sql);
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Guid.Parse).ToHashSet();
    }

    /// <summary>The tenant an employee row belongs to, read from hr_core_db (empty when there is no such row).</summary>
    public static Task<string> EmployeeTenantAsync(Guid employee) =>
        TextAsync(CoreDb, $"SELECT COALESCE((SELECT \"TenantId\"::text FROM \"Employees\" WHERE \"Id\"='{employee:D}'), '');");

    public static Task<string> EmployeeNameAsync(Guid employee) =>
        TextAsync(CoreDb, $"SELECT COALESCE((SELECT \"FullName\" FROM \"Employees\" WHERE \"Id\"='{employee:D}'), '');");

    /// <summary>
    /// The employees a branch scope covers, as the service computes it (OrgScopeResolver): the employees of the tenant whose unit's
    /// materialized path starts with the root unit's.
    /// </summary>
    public static Task<HashSet<Guid>> SubtreeEmployeesAsync(Guid tenant, Guid rootUnit) =>
        IdsAsync(CoreDb,
            "SELECT COALESCE(string_agg(e.\"Id\"::text, ',' ORDER BY e.\"Id\"), '') FROM \"Employees\" e " +
            "JOIN \"OrgUnits\" o ON o.\"Id\" = e.\"PrimaryOrgUnitId\" " +
            $"WHERE e.\"TenantId\"='{tenant:D}' AND o.\"TenantId\"='{tenant:D}' " +
            $"AND o.\"MaterializedPath\" LIKE (SELECT COALESCE(NULLIF(\"MaterializedPath\", ''), '/' || \"Id\"::text || '/') FROM \"OrgUnits\" WHERE \"Id\"='{rootUnit:D}') || '%';");

    public static Task<HashSet<Guid>> TenantEmployeesAsync(Guid tenant) =>
        IdsAsync(CoreDb, $"SELECT COALESCE(string_agg(\"Id\"::text, ',' ORDER BY \"Id\"), '') FROM \"Employees\" WHERE \"TenantId\"='{tenant:D}';");

    /// <summary>HR.Core's employee export (Reports/ExportEmployeesCsv, antiforgery from the Reports page): its status and the ids of its rows.</summary>
    public static async Task<(HttpStatusCode Status, HashSet<Guid> Ids)> ExportEmployeesAsync(AcceptanceUi ui, string step)
    {
        var (status, csv) = await ui.PostWithStatusAsync(step, "ui/hr-core/Reports/ExportEmployeesCsv", "ui/hr-core/Reports", []);
        return (status, CsvIds(csv));
    }

    /// <summary>The ids of the first column of an export (header line skipped).</summary>
    public static HashSet<Guid> CsvIds(string csv) =>
        csv.Split('\n').Skip(1)
            .Select(line => line.Split(',', 2)[0].Trim().TrimStart('\uFEFF'))
            .Where(cell => Guid.TryParse(cell, out _))
            .Select(Guid.Parse).ToHashSet();

    /// <summary>
    /// The gateway's audit row of one request (by correlation id and a path fragment), once its queue has written it, within 30 s:
    /// status, decision, tenant, scope unit, reason, resource type and id, user. Empty when no row came.
    /// </summary>
    public static async Task<Dictionary<string, string>> GatewayAuditAsync(string correlationId, string pathFragment, int? status = null)
    {
        var started = DateTime.UtcNow;
        var where = $"\"CorrelationId\"='{correlationId}' AND \"Path\" LIKE '%{pathFragment.Replace("'", "''")}%'" +
                    (status is null ? "" : $" AND \"StatusCode\"={status}");
        while (true)
        {
            var row = await TextAsync(AuditDb,
                "SELECT COALESCE((SELECT \"StatusCode\"::text || '|' || \"Decision\" || '|' || COALESCE(\"TenantId\"::text,'') || '|' || " +
                "COALESCE(\"ScopeOrgUnitId\"::text,'') || '|' || COALESCE(\"Reason\",'') || '|' || COALESCE(\"ResourceType\",'') || '|' || " +
                $"COALESCE(\"ResourceId\",'') || '|' || COALESCE(\"UserName\",'') || '|' || \"Path\" FROM gateway_audit_entries WHERE {where} ORDER BY \"Id\" DESC LIMIT 1), '');");
            if (row.Length > 0)
            {
                var p = row.Split('|');
                return new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["status"] = p[0],
                    ["decision"] = p[1],
                    ["tenantId"] = p[2],
                    ["scopeOrgUnitId"] = p[3],
                    ["reason"] = p[4],
                    ["resourceType"] = p[5],
                    ["resourceId"] = p[6],
                    ["user"] = p[7],
                    ["path"] = p[8]
                };
            }
            if (DateTime.UtcNow - started > TimeSpan.FromSeconds(30))
                return new Dictionary<string, string>(StringComparer.Ordinal);
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>
    /// A query run as a service's own database role under the tenant row security (<c>app.current_tenant</c>), as the service's
    /// connections are. PLAN-69 (P-9): connected as that role itself (the stack's PostgreSQL container, local socket), no longer
    /// SET ROLE from the administrator. Returns the query's last line.
    /// </summary>
    public static async Task<string> AsTenantAsync(string database, string role, Guid tenant, string select)
    {
        var postgres = await AcceptanceMessagingHelper.ResolveAcceptanceContainerAsync("postgresql");
        var sql = $"SELECT set_config('app.current_tenant', '{tenant:D}', false); {select}";
        var (exitCode, output) = await AcceptanceMessagingHelper.RunProcessAsync(
            "docker", "exec", postgres, "psql", "-X", "-q", "-v", "ON_ERROR_STOP=1", "-U", role, "-d", database, "-t", "-A", "-c", sql);
        Assert.True(exitCode == 0, $"psql as {role}: {output}");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
    }

    /// <summary>A short text unique to this run, letters only (an approval title must hold no long number, PLAN-60).</summary>
    public static string RunTag(string prefix) =>
        prefix + "-" + new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(6).ToArray()).PadRight(6, 'x');

    /// <summary>Whether a page shows a link to an employee's details.</summary>
    public static bool ListsEmployee(string html, Guid employee) =>
        Regex.IsMatch(html, $"/Employees/Details/{employee:D}", RegexOptions.IgnoreCase);
}
