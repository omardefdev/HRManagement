using System.Collections.Concurrent;
using HR.Contracts.Infrastructure.Sagas;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using IdCardSeparationConsumer = IDCard.Infrastructure.Consumers.SeparationCompletedConsumer;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-62 (§4, P-10): <c>ISeparationCompleted</c> as the real <see cref="SeparationStateMachine"/> publishes it, through MassTransit's test
/// harness (serialized on the in-memory transport), read by a real consumer. It settles the study's «يحتاج تحقق»: what an interface's default
/// member (<c>int SchemaVersion => 3</c>) carries on the wire when the publisher's anonymous object does not set it.
/// </summary>
[Collection("IntegrationSerial")]
public sealed class Sep062SeparationCompletedVersionTests
{
    /// <summary>Records the version each <c>ISeparationCompleted</c> carries when it reaches a consumer.</summary>
    private sealed class VersionProbe : IConsumer<ISeparationCompleted>
    {
        public static readonly ConcurrentDictionary<Guid, int> Seen = new();

        public Task Consume(ConsumeContext<ISeparationCompleted> context)
        {
            if (context.Message.SeparationRecordId is Guid id)
                Seen[id] = context.Message.SchemaVersion;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeParty : IConsumer<IExecuteSeparationParty>
    {
        public Task Consume(ConsumeContext<IExecuteSeparationParty> context) =>
            context.Publish<ISeparationPartyCompleted>(new
            {
                context.Message.SeparationRecordId,
                context.Message.EmployeeId,
                context.Message.Party,
                EvidenceRef = "test:ack",
                context.Message.CorrelationId,
                context.Message.TenantId
            });
    }

    private sealed class Env : IAsyncDisposable
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public Env()
        {
            _connection.Open();
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
            services.AddSingleton<SagaMetrics>();
            services.Configure<SeparationSagaOptions>(o => o.MandatoryParties = [ProcessParties.Payroll]);
            IntegrationTestHelpers.AddSqliteDbContext<IDCardDbContext>(services, _connection);
            services.AddMassTransitTestHarness(cfg =>
            {
                cfg.AddSagaStateMachine<SeparationStateMachine, SeparationSagaState>().InMemoryRepository();
                cfg.AddConsumer<FakeParty>();
                cfg.AddConsumer<VersionProbe>();
                cfg.AddConsumer<IdCardSeparationConsumer>();
                cfg.UsingInMemory((context, bus) =>
                {
                    bus.UseDelayedMessageScheduler();
                    bus.ConfigureEndpoints(context);
                });
            });
            Provider = services.BuildServiceProvider(true);
            Harness = Provider.GetRequiredService<ITestHarness>();
        }

        public ServiceProvider Provider { get; }
        public ITestHarness Harness { get; }

        public async Task StartAsync()
        {
            using (var scope = Provider.CreateScope())
                await scope.ServiceProvider.GetRequiredService<IDCardDbContext>().Database.EnsureCreatedAsync();
            await Harness.Start();
        }

        public async ValueTask DisposeAsync()
        {
            await Harness.Stop();
            await Provider.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private static async Task<int> SeenAsync(Guid separation)
    {
        for (var i = 0; i < 200; i++)
        {
            if (VersionProbe.Seen.TryGetValue(separation, out var version))
                return version;
            await Task.Delay(50);
        }

        throw new Xunit.Sdk.XunitException("ISeparationCompleted never reached the probe");
    }

    [Fact]
    public async Task The_saga_publishes_version_3_and_a_real_consumer_processes_it()
    {
        await using var env = new Env();
        await env.StartAsync();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        using (var scope = env.Provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IDCardDbContext>();
            var design = new CardDesign { Name = "Standard", ValidityDays = 365 };
            db.CardDesigns.Add(design);
            db.IssuedCards.Add(new IssuedCard
            {
                EmployeeId = employee,
                CardDesignId = design.Id,
                IssuedAt = DateTime.UtcNow,
                Status = CardStatus.Active,
                SerialNumber = "SEP062-" + separation.ToString("N")[..8]
            });
            await db.SaveChangesAsync();
        }

        await env.Harness.Bus.Publish<IStartSeparationSaga>(new
        {
            SeparationRecordId = separation,
            EmployeeId = employee,
            SeparationType = "Termination",
            EffectiveDate = DateTime.UtcNow.Date,
            ContractId = (Guid?)null,
            CorrelationId = "sep062",
            TenantId = (Guid?)null
        });

        Assert.Equal(3, await SeenAsync(separation));
        // The IDCard consumer itself has consumed the event, and the bus is idle: the one SQLite connection is read only then (a read
        // beside the consumer's context raced on it: «unable to delete/modify user-function due to active statements»).
        Assert.True(await env.Harness.GetConsumerHarness<IdCardSeparationConsumer>().Consumed
            .Any<ISeparationCompleted>(m => m.Context.Message.SeparationRecordId == separation));
        await env.Harness.InactivityTask;
        IssuedCard card;
        using (var scope = env.Provider.CreateScope())
            card = await scope.ServiceProvider.GetRequiredService<IDCardDbContext>().IssuedCards.AsNoTracking().SingleAsync(c => c.EmployeeId == employee);

        // IDCard accepts version 3 (supportedMax: 3): it was not skipped, the leaver's card is revoked.
        Assert.Equal(CardStatus.Revoked, card.Status);
    }

    /// <summary>
    /// The study's «يحتاج تحقق», settled: an anonymous object that does not set <c>SchemaVersion</c> carries none on the wire, and the
    /// consumer's message reads the CLR default 0 — not the interface's default 3. Before PLAN-62 the saga published exactly that, so the
    /// four consumers' version check never saw 3; the saga now sets it, and they accept 3.
    /// </summary>
    [Fact]
    public async Task A_message_whose_publisher_omits_the_version_reads_0_on_the_wire_not_the_interface_default()
    {
        await using var env = new Env();
        await env.StartAsync();
        var separation = Guid.NewGuid();
        await env.Harness.Bus.Publish<ISeparationCompleted>(new
        {
            EmployeeId = Guid.NewGuid(),
            SeparationType = "Termination",
            EffectiveDate = DateTime.UtcNow.Date,
            OccurredAt = DateTime.UtcNow,
            SourceSystem = "test",
            SeparationRecordId = (Guid?)separation
        });

        Assert.Equal(0, await SeenAsync(separation));
    }
}
