using System.Diagnostics;
using System.Text.Json;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.AcceptanceTests;

/// <summary>PLAN-05: publish integration events to the live acceptance RabbitMQ broker.</summary>
public static class AcceptanceMessagingHelper
{
    public static async Task<Guid> PublishEmployeeCreatedAsync(
        Guid employeeId,
        Guid tenantId,
        string correlationId,
        Guid? messageId = null,
        int duplicateCount = 1,
        Guid? primaryOrgUnitId = null)
    {
        var (bus, provider) = await ConnectBusAsync();
        try
        {
            var publish = provider.GetRequiredService<IPublishEndpoint>();
            var mid = messageId ?? Guid.NewGuid();
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(employeeId.ToString("N")))).ToLowerInvariant();

            for (var i = 0; i < duplicateCount; i++)
            {
                await publish.Publish<IEmployeeCreated>(new
                {
                    EmployeeId = employeeId,
                    FullName = "AC Acceptance Employee",
                    NationalIdHash = hash,
                    EmploymentType = "Permanent",
                    TenantId = tenantId,
                    PrimaryOrgUnitId = primaryOrgUnitId,
                    CorrelationId = correlationId
                }, ctx =>
                {
                    ctx.MessageId = mid;
                    ctx.CorrelationId = mid;
                    ctx.Headers.Set(CorrelationIdMiddleware.HeaderName, correlationId);
                    ctx.Headers.Set(TenantIdMiddleware.HeaderName, tenantId.ToString("D"));
                });
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
            return mid;
        }
        finally
        {
            await bus.StopAsync();
            if (provider is IAsyncDisposable asyncDisposable)
                await asyncDisposable.DisposeAsync();
            else if (provider is IDisposable disposable)
                disposable.Dispose();
        }
    }

    /// <summary>
    /// PLAN-57 (AC-LVA-57g): an approved leave, as HR.Contracts publishes it. It is injected until LVA-A makes the leave's approval and
    /// its event one transaction on PostgreSQL; HR.Core, Payroll and the archive consume it as they consume the real one.
    /// </summary>
    public static Task<Guid> PublishLeaveApprovedAsync(
        Guid tenantId, Guid employeeId, Guid leaveRequestId, DateOnly start, DateOnly end, string leaveType, string correlationId,
        Guid? messageId = null, int duplicateCount = 1) =>
        PublishAsync<ILeaveApproved>(new
        {
            TransactionId = Guid.NewGuid(),
            LeaveRequestId = leaveRequestId,
            EmployeeId = employeeId,
            ApprovedBy = Guid.NewGuid(),
            OccurredAt = DateTime.UtcNow,
            CorrelationId = correlationId,
            SourceSystem = "HR.Contracts",
            LeaveType = leaveType,
            StartDate = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            EndDate = end.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            DurationDays = end.DayNumber - start.DayNumber + 1,
            TenantId = (Guid?)tenantId
        }, tenantId, correlationId, messageId, duplicateCount);

    /// <summary>PLAN-57 (AC-LVA-57g): the cancellation of that leave.</summary>
    public static Task<Guid> PublishLeaveCancelledAsync(
        Guid tenantId, Guid employeeId, Guid leaveRequestId, DateOnly start, DateOnly end, string leaveType, string correlationId,
        Guid? messageId = null, int duplicateCount = 1) =>
        PublishAsync<ILeaveCancelled>(new
        {
            TransactionId = Guid.NewGuid(),
            LeaveRequestId = leaveRequestId,
            EmployeeId = employeeId,
            CancelledBy = Guid.NewGuid(),
            OccurredAt = DateTime.UtcNow,
            CorrelationId = correlationId,
            SourceSystem = "HR.Contracts",
            LeaveType = leaveType,
            StartDate = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            EndDate = end.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            DurationDays = end.DayNumber - start.DayNumber + 1,
            TenantId = (Guid?)tenantId
        }, tenantId, correlationId, messageId, duplicateCount);

    /// <summary>
    /// PLAN-61 (AC-SEP-61e): an approved disciplinary action, as Compliance's <c>DisciplinaryApprovalOutcomeConsumer</c> publishes it — used
    /// to deliver one action again with a new message id (the source's index, not the inbox, keeps it to one separation Draft).
    /// </summary>
    public static Task<Guid> PublishDisciplinaryActionTakenAsync(
        Guid tenantId, Guid employeeId, Guid actionId, string actionType, DateTime issuedAt, string correlationId,
        Guid? messageId = null, int duplicateCount = 1) =>
        PublishAsync<IDisciplinaryActionTaken>(new
        {
            EmployeeId = employeeId,
            ActionType = actionType,
            IssuedAt = issuedAt,
            Notes = "AC-SEP-61e: إعادة تسليم الإجراء نفسه",
            ComplaintId = (Guid?)null,
            CorrelationId = (Guid?)null,
            SourceSystem = "Compliance",
            PenaltyDays = 0,
            ActionId = actionId,
            TenantId = (Guid?)tenantId
        }, tenantId, correlationId, messageId, duplicateCount);

    /// <summary>
    /// PLAN-61 (AC-SEP-61g): a judgment as Compliance's case close published it before PLAN-61 — with an empty employee. HR.Contracts
    /// refuses it for good and counts it (<c>separation_inbound_rejected_total</c>); no record is made.
    /// </summary>
    public static Task<Guid> PublishLegalJudgmentIssuedAsync(
        Guid tenantId, Guid employeeId, string judgmentRef, Guid caseId, string correlationId, Guid? messageId = null) =>
        PublishAsync<ILegalJudgmentIssued>(new
        {
            EmployeeId = employeeId,
            EffectiveDate = DateTime.UtcNow,
            JudgmentRef = judgmentRef,
            Notes = "AC-SEP-61g: حكم بلا موظف",
            SourceSystem = "Compliance",
            CorrelationId = caseId.ToString("D"),
            TenantId = (Guid?)tenantId
        }, tenantId, correlationId, messageId, 1);

    /// <summary>
    /// PLAN-57 (AC-LVA-57d): one version of an attendance summary, as HR.Core publishes it. Used to deliver a version again (a
    /// duplicate) and to deliver an older version after a newer one; the real versions come from the close and the corrections.
    /// </summary>
    public static Task<Guid> PublishAttendanceSummaryAsync(
        Guid tenantId, Guid summaryId, int version, Guid attendancePeriodId, DateOnly periodStart, DateOnly periodEnd, Guid employeeId,
        int workingDays, int presentDays, int absentDays, int onLeaveDays, int remoteDays, int unrecordedWorkingDays, string reason,
        string correlationId, Guid? messageId = null, int duplicateCount = 1) =>
        PublishAsync<IAttendanceSummaryPublished>(new
        {
            SummaryId = summaryId,
            Version = version,
            AttendancePeriodId = attendancePeriodId,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            EmployeeId = employeeId,
            WorkingDays = workingDays,
            PresentDays = presentDays,
            AbsentDays = absentDays,
            OnLeaveDays = onLeaveDays,
            RemoteDays = remoteDays,
            UnrecordedWorkingDays = unrecordedWorkingDays,
            Reason = reason,
            CorrectionId = (Guid?)null,
            TenantId = (Guid?)tenantId,
            OccurredAt = DateTime.UtcNow,
            CorrelationId = correlationId,
            SourceSystem = "HR.Core"
        }, tenantId, correlationId, messageId, duplicateCount);

    /// <summary>
    /// PLAN-73 (AC-MOV-73b, f): a movement message as the saga sends it — a party's command (a resume's resend, a compensation), the final
    /// event again, a late acknowledgement — with the agency's header and a message id of its own (the inbox does not stop it).
    /// </summary>
    public static Task<Guid> PublishMovementMessageAsync<T>(object values, Guid tenantId, Guid? messageId = null)
        where T : class =>
        PublishAsync<T>(values, tenantId, Guid.NewGuid().ToString("D"), messageId, 1);

    /// <summary>Publishes a message to the live broker with the tenant and correlation headers, the given number of times under one message id.</summary>
    private static async Task<Guid> PublishAsync<T>(object values, Guid tenantId, string correlationId, Guid? messageId, int duplicateCount)
        where T : class
    {
        var (bus, provider) = await ConnectBusAsync();
        try
        {
            var publish = provider.GetRequiredService<IPublishEndpoint>();
            var mid = messageId ?? Guid.NewGuid();
            for (var i = 0; i < duplicateCount; i++)
            {
                await publish.Publish<T>(values, ctx =>
                {
                    ctx.MessageId = mid;
                    ctx.CorrelationId = mid;
                    ctx.Headers.Set(CorrelationIdMiddleware.HeaderName, correlationId);
                    ctx.Headers.Set(TenantIdMiddleware.HeaderName, tenantId.ToString("D"));
                });
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
            return mid;
        }
        finally
        {
            await bus.StopAsync();
            if (provider is IAsyncDisposable asyncDisposable)
                await asyncDisposable.DisposeAsync();
            else if (provider is IDisposable disposable)
                disposable.Dispose();
        }
    }

    public static async Task<(IBusControl Bus, IServiceProvider Provider)> ConnectBusAsync()
    {
        var host = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
        var port = ushort.Parse(Environment.GetEnvironmentVariable("RABBITMQ_PORT") ?? "5673");
        var user = Environment.GetEnvironmentVariable("RABBITMQ_DEFAULT_USER")
            ?? Environment.GetEnvironmentVariable("RABBITMQ_USERNAME")
            ?? "guest";
        var pass = Environment.GetEnvironmentVariable("RABBITMQ_DEFAULT_PASS")
            ?? Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD")
            ?? "guest";

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RabbitMQ:Host"] = host,
            ["RabbitMQ:Port"] = port.ToString(),
            ["RabbitMQ:VirtualHost"] = "/",
            ["RabbitMQ:Username"] = user,
            ["RabbitMQ:Password"] = pass,
            ["RabbitMQ:UseQuorumQueues"] = "false",
            ["RabbitMQ:PublisherConfirmation"] = "false",
            ["MassTransit:RetryCount"] = "0"
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddServiceMassTransit(config, enableInboxFilter: false);

        var provider = services.BuildServiceProvider();
        var bus = provider.GetRequiredService<IBusControl>();
        await bus.StartAsync();
        return (bus, provider);
    }

    public static async Task<(int ExitCode, string Output)> RunScriptAsync(
        string scriptName,
        params (string Key, string Value)[] args)
    {
        var root = AcceptanceHarness.RepoRoot;
        var scriptPath = Path.Combine(root, "scripts", scriptName);
        var argList = string.Join(' ', args.Select(a => $"-{a.Key} \"{a.Value}\""));
        // PLAN-38 (P-2): PowerShell 7 when installed, else Windows PowerShell 5.1 (the scripts run under both).
        var psi = new ProcessStartInfo(PowerShellExecutable, $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\" {argList}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = root
        };
        using var p = Process.Start(psi)!;
        var output = await p.StandardOutput.ReadToEndAsync();
        var err = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, output + err);
    }

    private static readonly Lazy<string> PowerShell = new(() =>
    {
        var exe = OperatingSystem.IsWindows() ? "pwsh.exe" : "pwsh";
        var onPath = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, exe)));
        return onPath ? "pwsh" : "powershell";
    });

    private static string PowerShellExecutable => PowerShell.Value;

    public static async Task<string> ResolveAcceptanceContainerAsync(string service)
    {
        var (exitCode, output) = await RunProcessAsync(
            "docker",
            "ps",
            "--filter", "label=com.docker.compose.project=hrm-acceptance",
            "--filter", $"label=com.docker.compose.service={service}",
            "--format", "{{.Names}}");
        Assert.Equal(0, exitCode);
        var container = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        Assert.False(string.IsNullOrWhiteSpace(container), $"Acceptance container is not running: {service}");
        return container!;
    }

    public static async Task<(int ExitCode, string Output)> RunProcessAsync(
        string executable,
        params string[] args)
    {
        var psi = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // docker/psql write UTF-8; without this Windows decodes with the console code page (Arabic is mangled).
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            UseShellExecute = false,
            WorkingDirectory = AcceptanceHarness.RepoRoot
        };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)!;
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await outputTask + await errorTask);
    }

    public static async Task<long> QueryAcceptancePostgresScalarAsync(string database, string sql)
    {
        var output = await QueryAcceptancePostgresTextAsync(database, sql);
        Assert.True(long.TryParse(output, out var value), $"Expected scalar integer, got: {output}");
        return value;
    }

    public static async Task<string> QueryAcceptancePostgresTextAsync(string database, string sql)
    {
        var (exitCode, output) = await RunAcceptancePsqlAsync(database, sql);
        Assert.True(exitCode == 0, $"psql on {database} failed: {output}");
        return output.Trim();
    }

    /// <summary>
    /// PLAN-69 (P-9): the tests' own database access, never as the administrator. A read goes through <see cref="ReaderRole"/>
    /// (<c>hrm_backup</c>: read-only on every database, and it reads across agencies). A test's arrangement write — a state no
    /// interface makes on purpose, as the C# scenarios have always written it — goes through the database's <c>&lt;svc&gt;_migrator</c>
    /// (the owner of its tables) with <c>FORCE ROW LEVEL SECURITY</c> lifted for the tables it writes, inside the one transaction of
    /// the statement and restored before it commits, as scripts/acceptance-apply-fixture.ps1 applies a fixture. psql runs inside the
    /// stack's PostgreSQL container over its local socket. Returns the exit code and the output; the caller asserts.
    /// </summary>
    public static async Task<(int ExitCode, string Output)> RunAcceptancePsqlAsync(string database, string sql) =>
        await RunStackPsqlAsync(await ResolveAcceptanceContainerAsync("postgresql"), database, sql);

    /// <summary>
    /// <see cref="RunAcceptancePsqlAsync"/> on a given stack's PostgreSQL container (the least-privilege stack's, AC-OPS-38). A grant,
    /// a revoke or an ALTER of a table goes through the migrator too (the owner).
    /// </summary>
    public static async Task<(int ExitCode, string Output)> RunStackPsqlAsync(string postgres, string database, string sql)
    {
        var written = AcceptanceSqlWrites.TablesWrittenBy(sql);
        if (written.Count == 0 && !AcceptanceSqlWrites.NeedsOwner(sql))
        {
            return await RunProcessAsync(
                "docker", "exec", postgres,
                "psql", "-X", "-v", "ON_ERROR_STOP=1", "-U", ReaderRole, "-d", database,
                "-t", "-A", "-c", sql);
        }

        var forced = await ForcedTablesAsync(postgres, database, written);
        var args = new List<string>
        {
            "exec", postgres, "psql", "-X", "-v", "ON_ERROR_STOP=1", "-U", MigratorOf(database), "-d", database, "-t", "-A", "-1"
        };
        if (forced.Count > 0)
        {
            args.AddRange(["-c", @"\set QUIET on"]);
            foreach (var table in forced)
                args.AddRange(["-c", $"ALTER TABLE public.\"{table}\" NO FORCE ROW LEVEL SECURITY"]);
            args.AddRange(["-c", @"\set QUIET off"]);
        }

        args.AddRange(["-c", sql]);
        if (forced.Count > 0)
        {
            args.AddRange(["-c", @"\set QUIET on"]);
            foreach (var table in forced)
                args.AddRange(["-c", $"ALTER TABLE public.\"{table}\" FORCE ROW LEVEL SECURITY"]);
        }

        return await RunProcessAsync("docker", [.. args]);
    }

    /// <summary>PLAN-69 (P-9): the role the tests and the reading scripts read with (no write right; BYPASSRLS for its reads, PLAN-38).</summary>
    public const string ReaderRole = "hrm_backup";

    /// <summary>The database's migrator, from deploy/bootstrap/postgres-roles.conf (bundle|roleBase|database|passwordPrefix).</summary>
    public static string MigratorOf(string database)
    {
        foreach (var line in File.ReadAllLines(Path.Combine(AcceptanceHarness.RepoRoot, "deploy", "bootstrap", "postgres-roles.conf")))
        {
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line))
                continue;
            var parts = line.Split('|');
            if (parts.Length >= 3 && parts[2].Trim() == database)
                return parts[1].Trim() + "_migrator";
        }

        throw new InvalidOperationException($"{database} has no migrator in deploy/bootstrap/postgres-roles.conf");
    }

    private static async Task<List<string>> ForcedTablesAsync(string postgres, string database, IReadOnlyCollection<string> tables)
    {
        // A grant, a revoke or an ALTER names no written table: nothing to lift (an empty IN () is a syntax error, AC-OPS-38h).
        if (tables.Count == 0)
            return [];
        var names = string.Join(",", tables.Select(t => "'" + t.Replace("'", "''", StringComparison.Ordinal) + "'"));
        var (exit, output) = await RunProcessAsync(
            "docker", "exec", postgres, "psql", "-X", "-v", "ON_ERROR_STOP=1", "-U", ReaderRole, "-d", database, "-t", "-A", "-c",
            $"SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relforcerowsecurity AND c.relname IN ({names}) ORDER BY 1");
        Assert.True(exit == 0, $"reading the forced tables of {database} failed: {output}");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    public static JsonDocument? TryParseJson(string text)
    {
        var start = text.IndexOf('{');
        if (start < 0) return null;
        try
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(text[start..]);
            var reader = new Utf8JsonReader(bytes);
            if (!reader.Read()) return null;
            return JsonDocument.ParseValue(ref reader);
        }
        catch
        {
            return null;
        }
    }
}
