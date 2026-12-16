using System.Collections.Concurrent;
using HRManagement.MessageContracts.Commands;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Payroll.Domain.Entities;
using Payroll.Domain.Services;
using Payroll.Infrastructure;
using Payroll.Infrastructure.Consumers;
using Payroll.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-73 (P-3 0.3, P-11): Payroll as it consumes a movement — its own party and final-event consumers on a real RabbitMQ, the
/// consumer outbox and the inbox receipt in one transaction (PLAN-40), the agency from the message's header (PLAN-69), and the
/// database as the non-superuser application role on a migrated database, so row security holds. The acknowledgements Payroll
/// publishes are caught by <see cref="Acks"/>.
/// </summary>
internal sealed class Mov073PayrollHost : IAsyncDisposable
{
    public static readonly Guid Agency = Guid.Parse("73000000-0000-4000-8000-00000000000a");
    public static readonly Guid UnitA = Guid.Parse("73000000-0000-4000-8000-0000000000a1");
    public static readonly Guid UnitB = Guid.Parse("73000000-0000-4000-8000-0000000000b1");

    private Mov073PayrollHost(ServiceProvider provider, IBusControl bus, string admin, string app)
    {
        Provider = provider;
        Bus = bus;
        Admin = admin;
        App = app;
    }

    public ServiceProvider Provider { get; }
    public IBusControl Bus { get; }
    public string Admin { get; }
    public string App { get; }

    /// <summary>The acknowledgements and faults Payroll published, by request id: «completed:{evidence}» or «faulted:{reason}».</summary>
    public sealed class Acks :
        IConsumer<ITransferPartyCompleted>, IConsumer<ITransferPartyFaulted>,
        IConsumer<ISecondmentPartyCompleted>, IConsumer<ISecondmentPartyFaulted>,
        IConsumer<IPromotionPartyCompleted>, IConsumer<IPromotionPartyFaulted>
    {
        // PLAN-74: a promotion's acknowledgements, by the execution attempt.
        public Task Consume(ConsumeContext<IPromotionPartyCompleted> context)
        {
            Add(context.Message.ExecutionId, $"completed:{context.Message.EvidenceRef}");
            return Task.CompletedTask;
        }

        public Task Consume(ConsumeContext<IPromotionPartyFaulted> context)
        {
            Add(context.Message.ExecutionId, $"faulted:{context.Message.Reason}");
            return Task.CompletedTask;
        }

        public static readonly ConcurrentDictionary<Guid, ConcurrentQueue<string>> Seen = new();

        private static void Add(Guid request, string value) => Seen.GetOrAdd(request, _ => new ConcurrentQueue<string>()).Enqueue(value);

        public Task Consume(ConsumeContext<ITransferPartyCompleted> context)
        {
            Add(context.Message.TransferRequestId, $"completed:{context.Message.EvidenceRef}");
            return Task.CompletedTask;
        }

        public Task Consume(ConsumeContext<ITransferPartyFaulted> context)
        {
            Add(context.Message.TransferRequestId, $"faulted:{context.Message.Reason}");
            return Task.CompletedTask;
        }

        public Task Consume(ConsumeContext<ISecondmentPartyCompleted> context)
        {
            Add(context.Message.SecondmentRequestId, $"completed:{context.Message.EvidenceRef}");
            return Task.CompletedTask;
        }

        public Task Consume(ConsumeContext<ISecondmentPartyFaulted> context)
        {
            Add(context.Message.SecondmentRequestId, $"faulted:{context.Message.Reason}");
            return Task.CompletedTask;
        }

        public static IReadOnlyList<string> For(Guid request) =>
            Seen.TryGetValue(request, out var queue) ? queue.ToList() : [];
    }

    public static async Task<Mov073PayrollHost> StartAsync(
        PgRabbitFixture fixture, Action<IServiceCollection>? configure = null, Action<IBusRegistrationConfigurator>? consumers = null)
    {
        var name = TestDatabaseNames.Unique("mov073_");
        var admin = await fixture.Postgres.CreateDatabaseAsync(name);
        await using (var db = Context(admin))
            await db.Database.MigrateAsync();
        var app = await fixture.Postgres.CreateAppConnectionAsync(name);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RabbitMQ:Host"] = fixture.Rabbit.Hostname,
            ["RabbitMQ:Port"] = fixture.Rabbit.Port.ToString(),
            ["RabbitMQ:VirtualHost"] = "/",
            ["RabbitMQ:Username"] = RabbitMqFixture.Username,
            ["RabbitMQ:Password"] = RabbitMqFixture.Password,
            ["RabbitMQ:UseQuorumQueues"] = "false",
            ["RabbitMQ:PublisherConfirmation"] = "false",
            ["MassTransit:RetryCount"] = "2",
            ["MassTransit:RetryIntervalSeconds"] = "1",
            ["MassTransit:EndpointPrefix"] = $"mov073-{Guid.NewGuid():N}",
            [TenantSession.ThrowOnMissingTenantKey] = "true",
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<PayrollDbContext>((sp, o) => o
            .UseNpgsql(app, n => n.MigrationsAssembly(typeof(PayrollDbContext).Assembly.GetName().Name))
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<PayrollDbContext>());
        configure?.Invoke(services);
        services.AddPayrollInfrastructure();
        services.AddServiceMassTransit(
            configuration,
            configureConsumers: x =>
            {
                x.AddConsumer<TransferPartyConsumer>();
                x.AddConsumer<TransferExecutedConsumer>();
                x.AddConsumer<SecondmentPartyConsumer>();
                x.AddConsumer<SecondmentExecutedConsumer>();
                x.AddConsumer<Acks>();
                consumers?.Invoke(x);
            },
            configureOutbox: x => x.AddPostgresOutbox<PayrollDbContext>(consumerOutbox: true));

        var provider = services.BuildServiceProvider();
        var bus = provider.GetRequiredService<IBusControl>();
        await bus.StartAsync();
        return new Mov073PayrollHost(provider, bus, admin, app);
    }

    /// <summary>A context of the agency on <paramref name="connection"/>, with the tenant stamp and the session variable.</summary>
    public static PayrollDbContext Context(string connection)
    {
        var tenant = new PayrollPostgresTestSupport.FixedTenant(Agency);
        return new PayrollDbContext(
            new DbContextOptionsBuilder<PayrollDbContext>()
                .UseNpgsql(connection, n => n.MigrationsAssembly(typeof(PayrollDbContext).Assembly.GetName().Name))
                .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant))
                .Options,
            tenant);
    }

    /// <summary>Payroll's «today»: the calendar date in Damascus (UTC+3 all year).</summary>
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    public static DateOnly FirstOfThisMonth => new(Today.Year, Today.Month, 1);

    /// <summary>
    /// The agency's scale (active, from a year before this month) with two grades, an employee's active profile in the lower one, and
    /// the active configuration (with a secondment percent, so the old handler's payment shows). As the application role.
    /// </summary>
    public async Task<(Guid Employee, Guid LowGrade, Guid HighGrade)> SeedAsync(
        decimal baseSalary = 400_000m, decimal highGradeBase = 450_000m, decimal secondmentPercent = 10m, string regime = "law50")
    {
        await using var db = Context(App);
        var since = FirstOfThisMonth.AddMonths(-12);
        var scale = new SalaryScale
        {
            Code = $"MOV073-{Guid.NewGuid():N}"[..20],
            NameAr = "سلم اختبار النقل",
            EffectiveFrom = EmployeePayProfileVersioning.ToStoredDate(since),
            IsActive = true,
        };
        db.SalaryScales.Add(scale);
        var low = new PayGrade
        {
            SalaryScaleId = scale.Id,
            GradeCode = "G-LOW",
            GradeNameAr = "الدنيا",
            BaseSalary = 400_000m,
            MinSalary = 300_000m,
            MaxSalary = 500_000m,
        };
        var high = new PayGrade
        {
            SalaryScaleId = scale.Id,
            GradeCode = "G-UP",
            GradeNameAr = "العليا",
            BaseSalary = highGradeBase,
            MinSalary = 400_000m,
            MaxSalary = 600_000m,
        };
        db.PayGrades.AddRange(low, high);
        var employee = Guid.NewGuid();
        db.EmployeePayProfiles.Add(new EmployeePayProfile
        {
            EmployeeId = employee,
            PayGradeId = low.Id,
            BaseSalary = baseSalary,
            OrgUnitId = UnitA,
            RegimeCode = regime,
            EffectiveFrom = EmployeePayProfileVersioning.ToStoredDate(since),
            IsActive = true,
        });
        if (!await db.PayrollConfigurations.AnyAsync(c => c.IsActive))
        {
            var configuration = PayrollRegimeSeed.CreateLaw50Configuration();
            configuration.SecondmentAllowancePercent = secondmentPercent;
            db.PayrollConfigurations.Add(configuration);
        }

        await db.SaveChangesAsync();
        return (employee, low.Id, high.Id);
    }

    /// <summary>Publishes as HR.Movements' saga does: the agency in the header, a message id of the caller's or a new one.</summary>
    public Task PublishAsync<T>(object values, Guid? messageId = null) where T : class =>
        Bus.Publish<T>(values, context =>
        {
            context.MessageId = messageId ?? Guid.NewGuid();
            context.Headers.Set(TenantIdMiddleware.HeaderName, Agency.ToString("D"));
        });

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(Admin);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)value;
    }

    /// <summary>Waits until the message was consumed by every endpoint that took it (the consumer outbox's inbox rows).</summary>
    public async Task WaitConsumedAsync(Guid messageId, int consumers = 1, int seconds = 45)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            var delivered = await ScalarAsync<long>(
                $"""SELECT count(*) FROM "InboxState" WHERE "MessageId" = '{messageId:D}' AND "Delivered" IS NOT NULL""");
            if (delivered >= consumers)
                return;
            await Task.Delay(250);
        }

        throw new TimeoutException($"message {messageId} was not consumed by {consumers} endpoint(s) in {seconds} s");
    }

    public async Task WaitAcksAsync(Guid request, int count, int seconds = 45)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (Acks.For(request).Count < count && DateTime.UtcNow < deadline)
            await Task.Delay(250);
        Assert.True(Acks.For(request).Count >= count, $"expected {count} acknowledgement(s) for {request}, saw: {string.Join(" | ", Acks.For(request))}");
    }

    /// <summary>The employee's pay as the database holds it: the active base, the versions, the change requests, the adjustments.</summary>
    public async Task<(decimal Base, long Active, long Versions, long Requests, long Adjustments, decimal AdjustmentSum)> PayAsync(Guid employee) =>
        (await ScalarAsync<decimal>($"""SELECT coalesce(max("BaseSalary"), 0) FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}' AND "IsActive" """),
         await ScalarAsync<long>($"""SELECT count(*) FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}' AND "IsActive" """),
         await ScalarAsync<long>($"""SELECT count(*) FROM "EmployeePayProfiles" WHERE "EmployeeId" = '{employee:D}'"""),
         await ScalarAsync<long>($"""SELECT count(*) FROM "PayProfileChangeRequests" WHERE "EmployeeId" = '{employee:D}'"""),
         await ScalarAsync<long>($"""SELECT count(*) FROM "PayrollAdjustments" WHERE "EmployeeId" = '{employee:D}'"""),
         await ScalarAsync<decimal>($"""SELECT coalesce(sum("Amount"), 0) FROM "PayrollAdjustments" WHERE "EmployeeId" = '{employee:D}'"""));

    public async ValueTask DisposeAsync()
    {
        await Bus.StopAsync();
        await Provider.DisposeAsync();
    }
}
