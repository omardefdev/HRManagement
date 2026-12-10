namespace HRManagement.ServiceDefaults.Tenancy;

/// <summary>
/// PLAN-69 (P-4, D-68-2): a platform operator's request reached a tenant table with no agency entered. A platform admin's agency comes
/// only from the session he enters with a reason (AC-05); outside one his request reads nothing of any agency. Under row-level
/// security the command would see nothing; it is refused by name before the database is asked, answered 404 by
/// <see cref="TenantIdMiddleware"/>, and not counted in <c>db_command_without_tenant_total</c> (that counter is for code that forgot an
/// agency, not for a person who has none).
/// </summary>
public sealed class AgencyNotEnteredException(string table)
    : InvalidOperationException(
        $"PLAN-69: a platform operator's request reached the tenant table \"{table}\" with no agency entered; enter an agency " +
        "(/api/platform/enter-tenant, with a reason) to read it.")
{
    public string Table { get; } = table;
}
