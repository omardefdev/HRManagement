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
        int duplicateCount = 1)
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
                    PrimaryOrgUnitId = (Guid?)null,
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
        var postgres = await ResolveAcceptanceContainerAsync("postgresql");
        var (exitCode, output) = await RunProcessAsync(
            "docker", "exec", postgres,
            "psql", "-X", "-v", "ON_ERROR_STOP=1", "-U", "hrm_ci", "-d", database,
            "-t", "-A", "-c", sql);
        Assert.Equal(0, exitCode);
        return output.Trim();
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
