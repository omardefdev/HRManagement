using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using HR.Health.Domain.Services;
using HRManagement.ServiceDefaults;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HR.Health.Infrastructure.Data;

/// <summary>The clinical columns, by table, as the database names them (one table per set of <see cref="HealthDbContext"/>).</summary>
public static class ClinicalColumns
{
    public static IReadOnlyList<(string Table, string Column)> All { get; } = Build();

    private static IReadOnlyList<(string, string)> Build()
    {
        var sets = typeof(HealthDbContext).GetProperties()
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(Microsoft.EntityFrameworkCore.DbSet<>))
            .ToDictionary(p => p.PropertyType.GetGenericArguments()[0], p => p.Name);
        return ClinicalDataCatalog.Entities.SelectMany(e => e.ClinicalFields.Select(f => (sets[e.EntityType], f))).ToList();
    }
}

/// <summary>
/// PLAN-79 (P-9, D-TBH-4): HR.Health refuses to start when its Data Protection key ring cannot read the clinical values already protected,
/// instead of making a new ring over protected data and breaking every clinical page. On the model of HR.Core's
/// <c>EmployeePiiKeyRingCanary</c>: an <see cref="IHrStartupCheck"/>, before the migrations and the seeds; it reads one protected value with
/// raw SQL, agency by agency (the agencies of <c>KnownTenants</c>, each probe inside its agency under forced row security), from the clinical
/// columns that exist. Protected data with no <c>key-*.xml</c> in the ring's folder is a lost ring without trying to decrypt (an unprotect on
/// an empty ring would make a key). No protected data: nothing to check.
/// <para>
/// Enforced where the key ring is required to persist (Production, or <c>DataProtection:RequirePersistentKeyRing=true</c>), as HR.Core's;
/// the same emergency switch <c>DataProtection:AllowKeyRingReset=true</c> lets the start go on with a <c>Critical</c> log and the counter
/// <c>dataprotection_key_ring_reset_total</c>. Messages name the service and the ring's path, never a key, a text or a protected value.
/// </para>
/// </summary>
public sealed class ClinicalKeyRingCanary(
    IConfiguration configuration,
    IHostEnvironment environment,
    IDataProtectionProvider dataProtectionProvider,
    HrDataProtectionRegistration registration,
    ILogger<ClinicalKeyRingCanary> logger) : IHrStartupCheck
{
    public const string ConnectionStringName = "HealthDb";

    private static readonly Meter Meter = new("HRManagement.DataProtection");
    private static readonly Counter<long> Resets = Meter.CreateCounter<long>(
        "dataprotection_key_ring_reset_total",
        description: "Starts that went on although the Data Protection key ring did not match the protected data (AllowKeyRingReset)");

    public string Name => "clinical-key-ring-canary";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var enforced = DataProtectionStartupGuard.IsEnforced(configuration, environment);
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString) || ProductionConfigurationGuard.IsPlaceholder(connectionString))
        {
            if (enforced)
                Refuse("ConnectionStrings:HealthDb غير مضبوط فلا يمكن فحص البيانات السريرية المحمية / is not set, the protected clinical data cannot be checked");
            return;
        }

        Outcome outcome;
        try
        {
            outcome = await ProbeAsync(connectionString, configuration.GetValue("Database:RunMigrationsAtStartup", true), cancellationToken);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or ArgumentException)
        {
            if (enforced)
                Refuse($"قاعدة HR.Health غير مقروءة للفحص / the HR.Health database cannot be read for the check ({ex.GetType().Name})");
            logger.LogWarning("Key-ring canary of HR.Health skipped ({Environment}): the database is not reachable ({Error})", environment.EnvironmentName, ex.GetType().Name);
            return;
        }

        switch (outcome.Kind)
        {
            case Kind.NoProtectedData:
                logger.LogInformation("Key-ring canary of HR.Health: {Detail}", outcome.Detail);
                return;
            case Kind.Readable:
                logger.LogInformation("Key-ring canary of HR.Health: a protected clinical value decrypts with the key ring at {Path}", registration.KeyRingPath);
                return;
        }

        var message =
            $"حلقة مفاتيح حماية البيانات لا تطابق البيانات السريرية المخزنة في HR.Health (المسار {registration.KeyRingPath ?? "(none)"}): {outcome.DetailAr}. "
            + $"The Data Protection key ring does not match the protected clinical data of HR.Health (path {registration.KeyRingPath ?? "(none)"}): {outcome.Detail}. "
            + "Restore the key ring (backup of the dp_hr_health volume); DataProtection:AllowKeyRingReset=true is the emergency switch.";

        if (configuration.GetValue(DataProtectionExtensions.AllowKeyRingResetKey, false))
        {
            Resets.Add(1, new KeyValuePair<string, object?>("service", "HR.Health"));
            logger.LogCritical("Key-ring canary: {Message} Start goes on because DataProtection:AllowKeyRingReset=true; protected clinical values stay unreadable.", message);
            return;
        }

        if (!enforced)
        {
            logger.LogError("Key-ring canary (not enforced in {Environment}): {Message}", environment.EnvironmentName, message);
            return;
        }

        Refuse(message);
    }

    private void Refuse(string message)
    {
        logger.LogCritical("Key-ring canary: {Message}", message);
        throw new InvalidOperationException(message);
    }

    private async Task<Outcome> ProbeAsync(string connectionString, bool migrationsAtStartup, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using (var exists = new NpgsqlCommand("SELECT to_regclass('public.\"KnownTenants\"') IS NOT NULL", connection))
        {
            if (!(bool)(await exists.ExecuteScalarAsync(cancellationToken))!)
            {
                return migrationsAtStartup
                    ? new Outcome(Kind.NoProtectedData, "KnownTenants does not exist yet (migrated at this start)", "")
                    : new Outcome(Kind.Mismatch, "KnownTenants does not exist although migrations run before the start", "جدول KnownTenants غير موجود رغم أن الترحيلات تسبق الإقلاع");
            }
        }

        // The clinical columns that exist now (a column a later migration adds is not there before it runs).
        var columns = new List<(string Table, string Column)>();
        await using (var list = new NpgsqlCommand(
                         "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = 'public'", connection))
        await using (var reader = await list.ExecuteReaderAsync(cancellationToken))
        {
            var present = new HashSet<(string, string)>();
            while (await reader.ReadAsync(cancellationToken))
                present.Add((reader.GetString(0), reader.GetString(1)));
            columns.AddRange(ClinicalColumns.All.Where(present.Contains));
        }

        var tenants = new List<string>();
        await using (var list = new NpgsqlCommand("SELECT \"Id\"::text FROM \"KnownTenants\" ORDER BY \"Id\"", connection))
        await using (var reader = await list.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                tenants.Add(reader.GetString(0));
        }

        string? sample = null;
        foreach (var tenant in tenants)
        {
            sample = await SampleAsync(connection, columns, tenant, cancellationToken);
            if (sample is not null)
                break;
        }

        if (sample is null)
            return new Outcome(Kind.NoProtectedData, "no protected clinical value stored", "");

        var directory = registration.KeyRingPath;
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory) || Directory.GetFiles(directory, "key-*.xml").Length == 0)
        {
            return new Outcome(Kind.Mismatch,
                "protected clinical values are stored but the key ring holds no key (a new ring would be generated)",
                "توجد بيانات سريرية محمية وحلقة المفاتيح فارغة (كانت ستُولَّد حلقة جديدة)");
        }

        try
        {
            _ = dataProtectionProvider.CreateProtector(ClinicalDataCatalog.ProtectionPurpose).Unprotect(sample);
            return new Outcome(Kind.Readable, "", "");
        }
        catch (CryptographicException ex)
        {
            return new Outcome(Kind.Mismatch,
                $"a stored clinical value does not decrypt with this key ring ({ex.GetType().Name})",
                "قيمة سريرية مخزنة لا تُفك بهذه الحلقة");
        }
    }

    /// <summary>One protected value of the agency, from the first clinical column that holds one, inside a transaction whose agency is local to it.</summary>
    private static async Task<string?> SampleAsync(NpgsqlConnection connection, IReadOnlyList<(string Table, string Column)> columns, string tenant, CancellationToken ct)
    {
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @tenant, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("tenant", tenant);
            await set.ExecuteScalarAsync(ct);
        }

        string? value = null;
        foreach (var (table, column) in columns)
        {
            await using var query = new NpgsqlCommand(
                $"SELECT \"{column}\" FROM \"{table}\" WHERE \"{column}\" LIKE '{ClinicalFieldProtection.ProtectedPrefix}%' LIMIT 1", connection, transaction);
            value = await query.ExecuteScalarAsync(ct) as string;
            if (value is not null)
                break;
        }

        await transaction.RollbackAsync(ct);
        return value;
    }

    private enum Kind { NoProtectedData, Readable, Mismatch }

    private sealed record Outcome(Kind Kind, string Detail, string DetailAr);
}

/// <summary>PLAN-79 (P-9): HR.Health's host does not start without the clinical field protector set (ClinicalFieldProtection.Configure).</summary>
public sealed class ClinicalFieldProtectionStartupCheck : IHrStartupCheck
{
    public string Name => "clinical-field-protector";

    public Task RunAsync(CancellationToken cancellationToken) =>
        ClinicalFieldProtection.IsConfigured
            ? Task.CompletedTask
            : throw new InvalidOperationException("HR.Health will not start: the clinical field protector is not set (ClinicalFieldProtection.Configure).");
}
