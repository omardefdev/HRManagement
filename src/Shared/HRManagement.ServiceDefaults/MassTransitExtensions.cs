using System.Data;
using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HRManagement.ServiceDefaults;

public static class MassTransitExtensions
{
    public const int DefaultConcurrentMessageLimit = 8;

    public static IServiceCollection AddServiceMassTransit(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IBusRegistrationConfigurator>? configureConsumers = null,
        Action<IBusRegistrationConfigurator>? configureOutbox = null,
        bool enableInboxFilter = true,
        Assembly? consumerAssembly = null)
    {
        services.AddSingleton<MassTransitFaultLogger>();
        services.AddSingleton<IConsumeObserver>(sp => sp.GetRequiredService<MassTransitFaultLogger>());
        services.AddSingleton<InboxMetrics>();
        services.AddSingleton<SagaMetrics>();
        services.Configure<InboxOptions>(configuration.GetSection(InboxOptions.SectionName));
        services.AddHostedService<InboxRetentionHostedService>();

        if (consumerAssembly is not null)
        {
            var opts = new ConsumerRegistrationOptions { FailOnUnregistered = true };
            opts.AssembliesToScan.Add(consumerAssembly);
            foreach (var t in ConsumerRegistrationHostedService.DiscoverConsumers(consumerAssembly))
                opts.RegisteredConsumerTypes.Add(t);
            services.AddSingleton(opts);
            services.AddHostedService<ConsumerRegistrationHostedService>();
        }

        services.AddMassTransit(x =>
        {
            var endpointPrefix = ResolveEndpointPrefix(configuration);
            x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(endpointPrefix, includeNamespace: false));

            if (consumerAssembly is not null)
            {
                x.AddConsumers(t => !IsPerInstanceConsumer(t), consumerAssembly);

                // PLAN-47: a per-instance consumer gets its own temporary queue in every instance of the service, so each one
                // receives every message (a shared queue would deliver it to one instance only).
                foreach (var type in ConsumerRegistrationHostedService.DiscoverConsumers(consumerAssembly).Where(IsPerInstanceConsumer))
                {
                    var purpose = type.GetCustomAttribute<PerInstanceConsumerAttribute>()!.Purpose;
                    x.AddConsumer(type).Endpoint(e =>
                    {
                        e.Name = PerInstanceEndpointName(configuration, purpose);
                        e.Temporary = true;
                    });
                }
            }

            // PLAN-69 (P-5): every service with consumers registers the agencies HR.Core onboards in its KnownTenants.
            if (consumerAssembly is not null)
                x.AddConsumer<HRManagement.ServiceDefaults.Tenancy.AgencyOnboardedKnownTenantConsumer>();

            configureConsumers?.Invoke(x);
            configureOutbox?.Invoke(x);

            x.AddConfigureEndpointsCallback((_, name, cfg) =>
            {
                // OPS-002: quorum queues for MassTransit receive endpoints (safe on single-node Compose too). PLAN-47: not for a
                // per-instance endpoint, whose queue is temporary (auto-delete), which a quorum queue cannot be.
                if (cfg is IRabbitMqReceiveEndpointConfigurator rabbit
                    && !IsPerInstanceEndpoint(name)
                    && configuration.GetValue("RabbitMQ:UseQuorumQueues", true))
                {
                    rabbit.SetQuorumQueue();
                }
            });

            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(
                    configuration.GetValue<string>("RabbitMQ:Host") ?? "localhost",
                    configuration.GetValue<ushort>("RabbitMQ:Port"),
                    configuration.GetValue<string>("RabbitMQ:VirtualHost") ?? "/",
                    h =>
                    {
                        h.Username(configuration["RabbitMQ:Username"]
                            ?? throw new InvalidOperationException("RabbitMQ:Username is required"));
                        h.Password(configuration["RabbitMQ:Password"]
                            ?? throw new InvalidOperationException("RabbitMQ:Password is required"));
                        // OPS-002: publisher confirms — do not consider publish durable until broker ack.
                        h.PublisherConfirmation = configuration.GetValue("RabbitMQ:PublisherConfirmation", true);
                    });

                ConfigureRetryPolicy(cfg, configuration);

                // PLAN-40: with the consumer outbox every message in flight holds a transaction, so one busy endpoint stays below the
                // connection pool of the service (Maximum Pool Size=10, PLAN-38). The limit is per endpoint, not per service.
                cfg.ConcurrentMessageLimit = configuration.GetValue("MassTransit:ConcurrentMessageLimit", DefaultConcurrentMessageLimit);

                cfg.UseDelayedMessageScheduler();
                cfg.UseConsumeFilter(typeof(CorrelationIdConsumeFilter<>), context);
                cfg.UseConsumeFilter(typeof(TenantIdConsumeFilter<>), context);
                if (enableInboxFilter)
                    cfg.UseConsumeFilter(typeof(InboxConsumeFilter<>), context);

                cfg.ConfigurePublish(pub => pub.UseExecute(ctx =>
                {
                    ApplyOutboundCorrelation(ctx);
                    ApplyOutboundTenantId(ctx);
                }));
                // PLAN-69 (P-8): a send (a saga's scheduled timeout, a command) carries the agency too, as a publication does; before,
                // only publications did, and a timeout arrived without its agency and was refused.
                cfg.ConfigureSend(send => send.UseExecute(ApplyOutboundTenantId));

                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }

    /// <summary>PLAN-47: the part of a receive endpoint's name that marks it as one instance's own (temporary) queue.</summary>
    public const string PerInstanceMarker = "-instance-";

    /// <summary>
    /// PLAN-47: the name of an instance's own endpoint: the service prefix (so PLAN-38's per-service RabbitMQ permission covers
    /// it), the purpose, and MassTransit:InstanceId or the machine name (a container's host name is its own).
    /// </summary>
    public static string PerInstanceEndpointName(IConfiguration configuration, string purpose)
    {
        var instance = configuration["MassTransit:InstanceId"];
        if (string.IsNullOrWhiteSpace(instance))
            instance = Environment.MachineName;
        return $"{ResolveEndpointPrefix(configuration)}-{EndpointPrefixFor(purpose)}{PerInstanceMarker}{EndpointPrefixFor(instance)}";
    }

    public static bool IsPerInstanceEndpoint(string? endpointName) =>
        endpointName is not null && endpointName.Contains(PerInstanceMarker, StringComparison.Ordinal);

    public static bool IsPerInstanceConsumer(Type type) => type.GetCustomAttribute<PerInstanceConsumerAttribute>() is not null;

    private static string ResolveEndpointPrefix(IConfiguration configuration)
    {
        var configured = configuration["MassTransit:EndpointPrefix"];
        var applicationName = string.IsNullOrWhiteSpace(configured)
            ? Assembly.GetEntryAssembly()?.GetName().Name ?? "hrmanagement"
            : configured;
        return EndpointPrefixFor(applicationName);
    }

    /// <summary>
    /// The receive-endpoint prefix of an application (its entry assembly name, e.g. <c>HR.Core.Web</c> gives
    /// <c>hr-core-web</c>). PLAN-38: the per-service RabbitMQ <c>configure</c> permission is built from it
    /// (deploy/bootstrap/rabbitmq-users.json, Ops038RabbitPermissionMatrixTests).
    /// </summary>
    public static string EndpointPrefixFor(string applicationName) =>
        Regex.Replace(applicationName.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    public static void AddConsumersFromAssembly(
        this IBusRegistrationConfigurator configurator,
        Assembly assembly) =>
        configurator.AddConsumers(assembly);

    /// <summary>
    /// The EF bus outbox of a service (web and background scopes). With <paramref name="consumerOutbox"/> every receive
    /// endpoint also runs MassTransit's consumer outbox, sagas included (PLAN-40, D-40-1): what a consumer or saga publishes
    /// is stored in the transaction that commits its work and sent after the commit, and the inbox receipt moves inside
    /// that transaction (<see cref="InboxReceiptConsumeFilter{TDbContext,TMessage}"/>).
    /// </summary>
    public static void AddPostgresOutbox<TDbContext>(this IBusRegistrationConfigurator configurator, bool consumerOutbox = false)
        where TDbContext : DbContext
    {
        configurator.AddEntityFrameworkOutbox<TDbContext>(o =>
        {
            o.QueryDelay = TimeSpan.FromSeconds(1);
            // PLAN-40: the isolation consumers ran at under the inbox transaction. The default RepeatableRead turns two saga
            // acknowledgements meeting on one row into serialization failures; the row locks serialize what matters.
            o.IsolationLevel = IsolationLevel.ReadCommitted;
            o.UsePostgres();
            o.UseBusOutbox();
        });

        if (!consumerOutbox)
            return;

        configurator.AddSingleton(new ConsumerOutboxRegistration(typeof(TDbContext)));
        configurator.AddConfigureEndpointsCallback((context, name, cfg) =>
        {
            // PLAN-47: a per-instance endpoint (an idempotent in-memory effect such as clearing a cache) takes neither the
            // consumer outbox nor the inbox receipt: the receipt key (MessageId, ConsumerType, TenantId) is shared in the
            // service's database, so the second instance would skip the message the first one recorded.
            if (MassTransitExtensions.IsPerInstanceEndpoint(name))
                return;

            cfg.UseEntityFrameworkOutbox<TDbContext>(context);

            // Connected after the outbox, so the receipt filter runs inside it (pipe specifications apply in order).
            var receipts = new InboxReceiptConfigurationObserver<TDbContext>();
            cfg.ConnectConsumerConfigurationObserver(receipts);
            cfg.ConnectSagaConfigurationObserver(receipts);
        });
    }

    private static void ConfigureRetryPolicy(
        IRabbitMqBusFactoryConfigurator cfg,
        IConfiguration configuration)
    {
        if (configuration.GetValue("MassTransit:RetryCount", 3) <= 0)
            return;

        cfg.UseMessageRetry(r => ConfigureMessageRetry(r, configuration));
    }

    /// <summary>
    /// The message retry policy of every service bus (also used by the MassTransit test harness, PLAN-37): transient
    /// faults are retried, permanent business/validation faults go straight to <c>*_error</c>.
    /// </summary>
    public static void ConfigureMessageRetry(IRetryConfigurator r, IConfiguration configuration)
    {
        var retryCount = configuration.GetValue("MassTransit:RetryCount", 3);
        var retryIntervalSeconds = Math.Max(1, configuration.GetValue("MassTransit:RetryIntervalSeconds", 5));

        // NFR-002: prefer exponential intervals with jitter (MassTransit Exponential uses randomized delays).
        // Set MassTransit:RetryUseJitter=false to restore fixed Interval for lab A/B.
        var useJitter = configuration.GetValue("MassTransit:RetryUseJitter", true);

        if (useJitter)
        {
            var min = TimeSpan.FromMilliseconds(retryIntervalSeconds * 500d);
            var max = TimeSpan.FromSeconds(retryIntervalSeconds * Math.Max(4, retryCount));
            var delta = TimeSpan.FromSeconds(retryIntervalSeconds);
            r.Exponential(retryCount, min, max, delta);
        }
        else
        {
            r.Interval(retryCount, TimeSpan.FromSeconds(retryIntervalSeconds));
        }

        // Permanent business/validation faults → *_error. Transient → retry.
        // PLAN-40: EF wraps a transient database failure in InvalidOperationException; that one stays retryable, or a party
        // acknowledgement that rethrows it (D-40-6) would reach *_error with no fault for the saga.
        r.Ignore<InvalidOperationException>(ex => !MessagingFaults.IsTransient(ex));
        r.Ignore<ArgumentException>();
        r.Ignore<ArgumentNullException>();
        r.Ignore<UnauthorizedAccessException>();
    }

    private static void ApplyOutboundCorrelation(PublishContext context)
    {
        var id = CorrelationIdFlow.Get() ?? Activity.Current?.Id;
        if (string.IsNullOrWhiteSpace(id))
            return;
        if (!context.Headers.TryGetHeader(CorrelationIdMiddleware.HeaderName, out _))
            context.Headers.Set(CorrelationIdMiddleware.HeaderName, id);
    }

    internal static void ApplyOutboundTenantId(SendContext context)
    {
        var tenantId = TenantIdFlow.Get();
        if (!tenantId.HasValue)
            return;
        if (!context.Headers.TryGetHeader(TenantIdMiddleware.HeaderName, out _))
            context.Headers.Set(TenantIdMiddleware.HeaderName, tenantId.Value.ToString("D"));
    }
}

public sealed class InboxOptions
{
    public const string SectionName = "Inbox";
    public int RetentionDays { get; set; } = 90;
    public bool EnableRetention { get; set; } = true;
    public TimeSpan RetentionInterval { get; set; } = TimeSpan.FromHours(6);
}

/// <summary>INT-002: deletes inbox receipts older than retention window.</summary>
public sealed class InboxRetentionHostedService(
    IServiceScopeFactory scopeFactory,
    Microsoft.Extensions.Options.IOptions<InboxOptions> options,
    ILogger<InboxRetentionHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        if (!opts.EnableRetention || opts.RetentionDays <= 0)
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetService<DbContext>();
                if (db is not null
                    && db.Model.FindEntityType(typeof(HRManagement.SharedKernel.Entities.IntegrationMessageReceipt)) is not null)
                {
                    await AdvisoryLeaderElection.TryRunAsLeaderAsync(
                        db,
                        AdvisoryLockKeys.InboxRetention,
                        async ct =>
                        {
                            // PLAN-69 (P-5): each known agency's old receipts, deleted inside that agency (receipts are under row-level
                            // security). Receipts written with no agency before PLAN-69 are visible to none and stay (P-14).
                            var cutoff = DateTime.UtcNow.AddDays(-opts.RetentionDays);
                            var deleted = 0;
                            await HRManagement.ServiceDefaults.Tenancy.TenantScope.RunForEachAsync(scopeFactory, "inbox-retention",
                                async (sp, _, c) => deleted += await sp.GetRequiredService<DbContext>()
                                    .Set<HRManagement.SharedKernel.Entities.IntegrationMessageReceipt>()
                                    .Where(r => r.ReceivedAt < cutoff)
                                    .ExecuteDeleteAsync(c),
                                ct, logger, includeInactive: true);
                            if (deleted > 0)
                                logger.LogInformation(
                                    "Inbox retention deleted {Count} receipts older than {Cutoff:u}", deleted, cutoff);
                        },
                        stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Inbox retention pass failed");
            }

            try
            {
                await Task.Delay(opts.RetentionInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
