using System.Collections.Concurrent;
using System.Data.Common;
using System.Runtime.CompilerServices;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRManagement.ServiceDefaults;

/// <summary>
/// Sets PostgreSQL session variable <c>app.current_tenant</c> for RLS policies (TEN-002).
/// <para>
/// PLAN-69 (P-4): a connection, command and transaction interceptor. Before every command it compares the ambient agency with the
/// one last applied to that connection and applies it again only when they differ (no extra round trip otherwise); with no agency
/// it clears the setting, so an earlier agency never stays. A command on a tenant table with neither an agency nor the declared
/// public scope (<see cref="TenantIdFlow.EnterPublicScope"/>) returns nothing under the policy; it is counted
/// (<c>db_command_without_tenant_total{service,table}</c>), logged once per table and minute, and, with
/// <c>Database:Rls:ThrowOnMissingTenant=true</c> (the test stacks), refused by name. A platform operator's request with no agency
/// entered is refused on every stack (<see cref="AgencyNotEnteredException"/>, a 404) and not counted.
/// </para>
/// </summary>
public sealed class NpgsqlTenantSessionInterceptor : DbConnectionInterceptor, IDbCommandInterceptor, IDbTransactionInterceptor
{
    public const string SessionVariable = TenantSession.SessionVariable;

    private static readonly ConditionalWeakTable<IModel, string[]> TenantTablesByModel = new();
    private static readonly string[] DmlKeywords = ["SELECT", "INSERT", "UPDATE", "DELETE", "WITH", "MERGE"];

    private readonly ITenantContext _tenantContext;
    private readonly bool _throwOnMissingTenant;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, long> _lastLogged = new(StringComparer.Ordinal);

    public NpgsqlTenantSessionInterceptor(ITenantContext tenantContext)
        : this(tenantContext, throwOnMissingTenant: false, logger: null)
    {
    }

    public NpgsqlTenantSessionInterceptor(ITenantContext tenantContext, bool throwOnMissingTenant, ILogger<NpgsqlTenantSessionInterceptor>? logger)
    {
        _tenantContext = tenantContext;
        _throwOnMissingTenant = throwOnMissingTenant;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
    }

    // ---- connections -----------------------------------------------------------------------------------------------------------

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        TenantSession.Opened(connection);
        TenantSession.Ensure(connection, Desired(), transaction: null);
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        TenantSession.Opened(connection);
        await TenantSession.EnsureAsync(connection, Desired(), transaction: null, cancellationToken);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData)
    {
        TenantSession.Forget(connection);
        base.ConnectionClosed(connection, eventData);
    }

    public override Task ConnectionClosedAsync(DbConnection connection, ConnectionEndEventData eventData)
    {
        TenantSession.Forget(connection);
        return base.ConnectionClosedAsync(connection, eventData);
    }

    // ---- commands --------------------------------------------------------------------------------------------------------------

    InterceptionResult<DbDataReader> IDbCommandInterceptor.ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        BeforeCommand(command, eventData);
        return result;
    }

    async ValueTask<InterceptionResult<DbDataReader>> IDbCommandInterceptor.ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken)
    {
        await BeforeCommandAsync(command, eventData, cancellationToken);
        return result;
    }

    InterceptionResult<int> IDbCommandInterceptor.NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        BeforeCommand(command, eventData);
        return result;
    }

    async ValueTask<InterceptionResult<int>> IDbCommandInterceptor.NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken)
    {
        await BeforeCommandAsync(command, eventData, cancellationToken);
        return result;
    }

    InterceptionResult<object> IDbCommandInterceptor.ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        BeforeCommand(command, eventData);
        return result;
    }

    async ValueTask<InterceptionResult<object>> IDbCommandInterceptor.ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken)
    {
        await BeforeCommandAsync(command, eventData, cancellationToken);
        return result;
    }

    // ---- transactions ----------------------------------------------------------------------------------------------------------

    void IDbTransactionInterceptor.TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        TenantSession.Committed(ConnectionOf(transaction, eventData), transaction);

    Task IDbTransactionInterceptor.TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        TenantSession.Committed(ConnectionOf(transaction, eventData), transaction);
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        TenantSession.Forget(ConnectionOf(transaction, eventData));

    Task IDbTransactionInterceptor.TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        TenantSession.Forget(ConnectionOf(transaction, eventData));
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.RolledBackToSavepoint(DbTransaction transaction, TransactionEventData eventData) =>
        TenantSession.Forget(ConnectionOf(transaction, eventData));

    Task IDbTransactionInterceptor.RolledBackToSavepointAsync(
        DbTransaction transaction, TransactionEventData eventData, CancellationToken cancellationToken)
    {
        TenantSession.Forget(ConnectionOf(transaction, eventData));
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) =>
        TenantSession.Forget(ConnectionOf(transaction, eventData));

    Task IDbTransactionInterceptor.TransactionFailedAsync(
        DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken)
    {
        TenantSession.Forget(ConnectionOf(transaction, eventData));
        return Task.CompletedTask;
    }

    // ---- the rule --------------------------------------------------------------------------------------------------------------

    private string Desired() => TenantSession.DesiredValue(_tenantContext);

    private void BeforeCommand(DbCommand command, CommandEventData eventData)
    {
        var desired = Desired();
        if (command.Connection is { } connection)
            TenantSession.Ensure(connection, desired, command.Transaction);
        if (desired.Length == 0)
            CheckMissingTenant(command, eventData);
    }

    private async Task BeforeCommandAsync(DbCommand command, CommandEventData eventData, CancellationToken cancellationToken)
    {
        var desired = Desired();
        if (command.Connection is { } connection)
            await TenantSession.EnsureAsync(connection, desired, command.Transaction, cancellationToken);
        if (desired.Length == 0)
            CheckMissingTenant(command, eventData);
    }

    /// <summary>
    /// The accident of P-4: a data command on a tenant table with neither an agency nor the public scope. Checked only on this path;
    /// the table comes from the model's tenant tables found (quoted) in the command text. DDL and other statements are not checked.
    /// </summary>
    private void CheckMissingTenant(DbCommand command, CommandEventData eventData)
    {
        if (TenantIdFlow.IsPublicScope || eventData.Context is not { } context)
            return;
        // A migration's own commands (its data steps on every agency's rows) are the owner's work, not code that forgot an agency: a
        // host that migrates at start-up (the developer and E2E stacks) would otherwise have its whole batch rolled back.
        if (eventData.CommandSource == CommandSource.Migrations)
            return;
        var text = command.CommandText;
        if (string.IsNullOrEmpty(text) || !IsDataCommand(text))
            return;
        foreach (var table in TenantTablesOf(context.Model))
        {
            if (!text.Contains("\"" + table + "\"", StringComparison.Ordinal))
                continue;
            // D-68-2: a platform admin's agency comes only from an entered session; outside one his request is refused by name
            // (TenantIdMiddleware answers 404), on every stack, and is not counted: the counter is for code that forgot an agency.
            if (_tenantContext.IsPlatformOperator)
                throw new AgencyNotEnteredException(table);
            TenantSession.CountMissingTenant(table);
            LogOncePerMinute(table);
            if (_throwOnMissingTenant)
            {
                throw new InvalidOperationException(
                    $"PLAN-69: a database command on the tenant table \"{table}\" ran with no agency (app.current_tenant is empty) and " +
                    "outside the declared public scope; under row-level security it sees and writes nothing. Run it inside its agency " +
                    "(TenantIdFlow.Enter / TenantScope.RunForEachAsync) or, for a public read, inside TenantIdFlow.EnterPublicScope().");
            }
            return;
        }
    }

    private void LogOncePerMinute(string table)
    {
        var now = Environment.TickCount64;
        var last = _lastLogged.GetOrAdd(table, long.MinValue);
        if (last != long.MinValue && now - last < 60_000)
            return;
        _lastLogged[table] = now;
        _logger.LogWarning(
            "A database command on the tenant table {Table} ran with no agency and outside the public scope: under row-level security it sees and writes nothing (counted in db_command_without_tenant_total).",
            table);
    }

    internal static bool IsDataCommand(string text)
    {
        var span = text.AsSpan();
        while (true)
        {
            span = span.TrimStart();
            if (span.StartsWith("--", StringComparison.Ordinal))
            {
                var end = span.IndexOf('\n');
                if (end < 0)
                    return false;
                span = span[(end + 1)..];
                continue;
            }
            if (span.StartsWith("(", StringComparison.Ordinal))
            {
                span = span[1..];
                continue;
            }
            break;
        }
        foreach (var keyword in DmlKeywords)
        {
            if (span.Length >= keyword.Length
                && span[..keyword.Length].Equals(keyword, StringComparison.OrdinalIgnoreCase)
                && (span.Length == keyword.Length || !char.IsLetterOrDigit(span[keyword.Length])))
                return true;
        }
        return false;
    }

    /// <summary>The model's tables that carry a <c>TenantId</c> column and are not excluded by name (TEN-002C's rule).</summary>
    internal static string[] TenantTablesOf(IModel model) =>
        TenantTablesByModel.GetValue(model, static m =>
        {
            var tables = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entityType in m.GetEntityTypes())
            {
                var table = entityType.GetTableName();
                if (table is null || TenantRlsExclusions.IsExcluded(table))
                    continue;
                var store = StoreObjectIdentifier.Table(table, entityType.GetSchema());
                if (entityType.GetProperties().Any(p => p.GetColumnName(store) == "TenantId"))
                    tables.Add(table);
            }
            // Longest first, so a table whose name contains another's is named exactly.
            return tables.OrderByDescending(t => t.Length).ThenBy(t => t, StringComparer.Ordinal).ToArray();
        });

    private static DbConnection? ConnectionOf(DbTransaction transaction, TransactionEventData eventData)
    {
        if (transaction.Connection is { } connection)
            return connection;
        try
        {
            return eventData.Context?.Database.GetDbConnection();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
