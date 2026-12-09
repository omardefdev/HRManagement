using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics.Metrics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HRManagement.ServiceDefaults.Tenancy;

/// <summary>
/// PLAN-69 (P-4): the agency of a PostgreSQL session (<c>app.current_tenant</c>), applied on every command and cleared when there is
/// none. <see cref="NpgsqlTenantSessionInterceptor"/> uses it for every EF command; access outside EF (a raw connection, a command
/// built on <c>GetDbConnection()</c>) uses <see cref="ApplyAmbientAsync"/> so the same rule holds there.
/// <para>
/// What it remembers per connection (the value last applied) is forgotten when the connection opens or closes, when a transaction
/// it was applied in ends without a commit, and when a transaction or a savepoint rolls back: PostgreSQL undoes a session setting
/// made inside a transaction that rolls back, and a pooled connection is reset when it goes back to the pool.
/// </para>
/// </summary>
public static class TenantSession
{
    public const string SessionVariable = "app.current_tenant";

    /// <summary>The agency id travels as a parameter, never inside the command text.</summary>
    internal const string SetConfigSql = "SELECT set_config('app.current_tenant', @tenant, false)";

    /// <summary>The setting that makes a command on a tenant table without an agency fail by name (true on the test stacks).</summary>
    public const string ThrowOnMissingTenantKey = "Database:Rls:ThrowOnMissingTenant";

    public const string MissingTenantCounterName = "db_command_without_tenant_total";

    private static readonly Meter Meter = new(TenantResolution.MeterName);

    private static readonly Counter<long> MissingTenant = Meter.CreateCounter<long>(
        MissingTenantCounterName,
        description: "PLAN-69: database commands on a tenant table that ran with neither an agency nor the declared public scope, by service and table.");

    private static readonly string ServiceName =
        Assembly.GetEntryAssembly()?.GetName().Name ?? AppDomain.CurrentDomain.FriendlyName;

    private static readonly ConditionalWeakTable<DbConnection, SessionState> States = new();

    private static readonly ConcurrentDictionary<string, bool> ResetOnClose = new(StringComparer.Ordinal);

    /// <summary>The value the session should carry for the ambient context: the agency, or empty (none, or the public scope).</summary>
    public static string DesiredValue(ITenantContext? tenantContext)
    {
        if (TenantIdFlow.IsPublicScope)
            return "";
        var tenantId = tenantContext is null ? TenantIdFlow.Get() : tenantContext.TenantId;
        return ValueOf(tenantId);
    }

    public static string ValueOf(Guid? tenantId) =>
        tenantId is Guid id && id != Guid.Empty ? id.ToString("D") : "";

    /// <summary>
    /// For access outside EF's interceptor: applies the ambient agency (or clears it) on an open connection, with the same per-connection
    /// memory as the interceptor, so an earlier agency never stays on it.
    /// </summary>
    public static Task ApplyAmbientAsync(
        DbConnection connection,
        ITenantContext? tenantContext = null,
        DbTransaction? transaction = null,
        CancellationToken cancellationToken = default) =>
        EnsureAsync(connection, DesiredValue(tenantContext), transaction, cancellationToken);

    /// <summary>
    /// For a raw command whose rows belong to a known agency (a code counter of that agency): the session carries that agency for the
    /// command, so the policy's USING and WITH CHECK both hold. The interceptor applies the ambient agency again before the next EF
    /// command if it differs.
    /// </summary>
    public static Task ApplyAsync(
        DbConnection connection,
        Guid tenantId,
        DbTransaction? transaction = null,
        CancellationToken cancellationToken = default) =>
        EnsureAsync(connection, ValueOf(tenantId), transaction, cancellationToken);

    /// <summary>Applies <paramref name="value"/> unless this connection already carries it.</summary>
    internal static async Task EnsureAsync(DbConnection connection, string value, DbTransaction? transaction, CancellationToken cancellationToken)
    {
        if (connection is not NpgsqlConnection npgsql || connection.State != ConnectionState.Open)
            return;
        var state = StateOf(connection);
        state.ForgetIfTransactionEnded(transaction);
        if (state.Applied == value)
            return;
        await using var cmd = npgsql.CreateCommand();
        cmd.CommandText = SetConfigSql;
        cmd.Transaction = transaction as NpgsqlTransaction;
        cmd.Parameters.AddWithValue("tenant", value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        state.Remember(value, transaction);
    }

    internal static void Ensure(DbConnection connection, string value, DbTransaction? transaction)
    {
        if (connection is not NpgsqlConnection npgsql || connection.State != ConnectionState.Open)
            return;
        var state = StateOf(connection);
        state.ForgetIfTransactionEnded(transaction);
        if (state.Applied == value)
            return;
        using var cmd = npgsql.CreateCommand();
        cmd.CommandText = SetConfigSql;
        cmd.Transaction = transaction as NpgsqlTransaction;
        cmd.Parameters.AddWithValue("tenant", value);
        cmd.ExecuteNonQuery();
        state.Remember(value, transaction);
    }

    /// <summary>
    /// A connection that has just opened: a pooled connection was reset when it went back to the pool (Npgsql's default), so it carries
    /// no agency; one whose pool does not reset is treated as unknown and gets the value on its first command.
    /// </summary>
    internal static void Opened(DbConnection connection)
    {
        var state = StateOf(connection);
        state.Forget();
        if (connection is NpgsqlConnection && PoolResetsOnClose(connection.ConnectionString))
            state.Remember("", null);
    }

    /// <summary>A committed transaction makes a value applied inside it durable (Npgsql detaches the connection on commit, so the caller names it).</summary>
    internal static void Committed(DbConnection? connection, DbTransaction transaction)
    {
        if (connection is not null && States.TryGetValue(connection, out var state))
            state.TransactionCommitted(transaction);
    }

    internal static void Forget(DbConnection? connection)
    {
        if (connection is not null && States.TryGetValue(connection, out var state))
            state.Forget();
    }

    /// <summary>The value this process last applied on the connection (null: unknown). For tests.</summary>
    internal static string? AppliedValue(DbConnection connection) =>
        States.TryGetValue(connection, out var state) ? state.Applied : null;

    internal static void CountMissingTenant(string table) =>
        MissingTenant.Add(1,
            new KeyValuePair<string, object?>("service", ServiceName),
            new KeyValuePair<string, object?>("table", table));

    public static bool ThrowOnMissingTenant(IConfiguration? configuration) =>
        configuration?.GetValue(ThrowOnMissingTenantKey, false) ?? false;

    private static SessionState StateOf(DbConnection connection) =>
        States.GetValue(connection, static c =>
        {
            var state = new SessionState();
            // Every close, through EF or not, ends the session as this process knew it.
            c.StateChange += (_, e) =>
            {
                if (e.CurrentState != ConnectionState.Open)
                    state.Forget();
            };
            return state;
        });

    private static bool PoolResetsOnClose(string? connectionString)
    {
        if (string.IsNullOrEmpty(connectionString))
            return false;
        return ResetOnClose.GetOrAdd(connectionString, static cs =>
        {
            try
            {
                // No pooling: every open is a new session. Pooling: Npgsql resets the session (DISCARD ALL) unless told not to.
                var builder = new NpgsqlConnectionStringBuilder(cs);
                return !builder.Pooling || !builder.NoResetOnClose;
            }
            catch (ArgumentException)
            {
                return false;
            }
        });
    }

    private sealed class SessionState
    {
        private readonly object _gate = new();
        private WeakReference<DbTransaction>? _appliedIn;

        public string? Applied { get; private set; }

        public void Remember(string value, DbTransaction? transaction)
        {
            lock (_gate)
            {
                Applied = value;
                _appliedIn = transaction is null ? null : new WeakReference<DbTransaction>(transaction);
            }
        }

        public void Forget()
        {
            lock (_gate)
            {
                Applied = null;
                _appliedIn = null;
            }
        }

        public void TransactionCommitted(DbTransaction transaction)
        {
            lock (_gate)
            {
                if (_appliedIn is not null && _appliedIn.TryGetTarget(out var tx) && ReferenceEquals(tx, transaction))
                    _appliedIn = null;
            }
        }

        /// <summary>
        /// A value applied inside a transaction holds only once that transaction commits; a command outside it (or in another one)
        /// means the transaction ended without our seeing a commit (a rollback, a dispose): the value is unknown again.
        /// </summary>
        public void ForgetIfTransactionEnded(DbTransaction? current)
        {
            lock (_gate)
            {
                if (_appliedIn is null)
                    return;
                if (current is not null && _appliedIn.TryGetTarget(out var tx) && ReferenceEquals(tx, current))
                    return;
                Applied = null;
                _appliedIn = null;
            }
        }
    }
}
