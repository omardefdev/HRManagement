using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using Payroll.Application.Features.Movements;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-73 (P-4, P-5, P-7, P-11): idempotency by the request on PostgreSQL — by the unique index, not a marker. The same command twice at
/// once, a resume's resend, an earlier-version message with an amount, the compensation twice; and what the migration gives the table.
/// </summary>
public sealed partial class Mov073TransferPayEffectPostgresTests
{
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_same_party_command_twice_at_once_applies_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var request = Guid.NewGuid();

        // Two deliveries under two message ids (a resume and the original), consumed side by side: the inbox does not stop them.
        await Task.WhenAll(
            host.PublishAsync<IExecuteTransferParty>(PartyCommand(request, employee)),
            host.PublishAsync<IExecuteTransferParty>(PartyCommand(request, employee)));
        await host.WaitAcksAsync(request, 2);

        var pay = await host.PayAsync(employee);
        Assert.Equal((450_000m, 1L, 2L, 1L, 0L), (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments));
        Assert.Equal(1L, await host.ScalarAsync<long>($"""SELECT count(*) FROM "MovementPayEffects" WHERE "MovementRequestId" = '{request:D}'"""));
        var acks = Mov073PayrollHost.Acks.For(request);
        Assert.All(acks, ack => Assert.StartsWith("completed:payroll:transfer:", ack, StringComparison.Ordinal));
        Assert.Equal(acks[0], acks[1]);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_earlier_version_command_with_an_amount_applies_no_amount_and_is_counted()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var legacy = new ConcurrentQueue<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == MovementPayEffectMetrics.MeterName)
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
        {
            var labels = string.Join(",", tags.ToArray().Select(t => $"{t.Key}={t.Value}"));
            legacy.Enqueue($"{instrument.Name}|{labels}");
        });
        listener.Start();

        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, lowGrade, _) = await host.SeedAsync();
        var request = Guid.NewGuid();

        // Schema version 2: no decision date and no target grade, the executor's typed 50,000 — the date is the execution's day, the
        // amount is not read; the unit still moves (one version), the base does not.
        await host.PublishAsync<IExecuteTransferParty>(new
        {
            TransferRequestId = request,
            EmployeeId = employee,
            FromOrgUnitId = Mov073PayrollHost.UnitA,
            ToOrgUnitId = Mov073PayrollHost.UnitB,
            Party = ProcessParties.Payroll,
            ExecutedAt = DateTime.UtcNow,
            SalaryChange = 50_000m,
            AllowanceChange = 10_000m,
            CorrelationId = request.ToString("D"),
            TenantId = Mov073PayrollHost.Agency,
            Compensate = false,
        });
        await host.WaitAcksAsync(request, 1);

        var pay = await host.PayAsync(employee);
        Assert.Equal((400_000m, 1L, 2L, 1L, 0L), (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments));
        Assert.Equal((lowGrade, Mov073PayrollHost.UnitB), (
            await host.ScalarAsync<Guid>($"""SELECT "PayGradeId" FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}' AND "IsActive" """),
            await host.ScalarAsync<Guid>($"""SELECT "OrgUnitId" FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}' AND "IsActive" """)));
        Assert.True(await host.ScalarAsync<bool>($"""SELECT "FromEarlierVersion" FROM "MovementPayEffects" WHERE "MovementRequestId" = '{request:D}'"""));
        Assert.Contains("movement_legacy_message|kind=transfer,reason=amount-ignored", legacy);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_compensation_delivered_twice_restores_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();
        var request = Guid.NewGuid();

        await PartyStepAsync(host, request, employee, acks: 1);
        await Task.WhenAll(
            host.PublishAsync<IExecuteTransferParty>(PartyCommand(request, employee, compensate: true)),
            host.PublishAsync<IExecuteTransferParty>(PartyCommand(request, employee, compensate: true)));
        await host.WaitAcksAsync(request, 3);

        var pay = await host.PayAsync(employee);
        Assert.Equal((400_000m, 1L, 3L, 2L, 0L), (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments));
        var acks = Mov073PayrollHost.Acks.For(request);
        Assert.Equal(acks[1], acks[2]);
        Assert.StartsWith("completed:payroll:transfer-compensate:", acks[1], StringComparison.Ordinal);
        Assert.Equal(2, await host.ScalarAsync<int>($"""SELECT "Compensation" FROM "MovementPayEffects" WHERE "MovementRequestId" = '{request:D}'"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_final_event_of_a_request_without_a_row_applies_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);
        var (employee, _, _) = await host.SeedAsync();

        await FinalEventAsync(host, Guid.NewGuid(), employee);

        var pay = await host.PayAsync(employee);
        Assert.Equal((400_000m, 1L, 1L, 0L, 0L), (pay.Base, pay.Active, pay.Versions, pay.Requests, pay.Adjustments));
        Assert.Equal(0L, await host.ScalarAsync<long>("""SELECT count(*) FROM "MovementPayEffects" """));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_migration_gives_one_row_per_request_under_forced_row_security()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Mov073PayrollHost.StartAsync(fixture);

        Assert.True(await host.ScalarAsync<bool>("""SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = '"MovementPayEffects"'::regclass"""));
        Assert.Equal("CREATE UNIQUE INDEX \"IX_MovementPayEffects_OnePerRequest\" ON public.\"MovementPayEffects\" USING btree (\"TenantId\", \"MovementType\", \"MovementRequestId\")",
            await host.ScalarAsync<string>("""SELECT indexdef FROM pg_indexes WHERE indexname = 'IX_MovementPayEffects_OnePerRequest'"""));
        Assert.Equal(1L, await host.ScalarAsync<long>("""SELECT count(*) FROM pg_policies WHERE tablename = 'MovementPayEffects' AND policyname = 'tenant_isolation'"""));
    }
}
