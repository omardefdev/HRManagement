using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Policy;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-69 (P-13): the harness publishes as a service does, with the agency it publishes in on <c>X-Tenant-ID</c> — the test's own
/// (<see cref="TenantIdFlow"/>) or, when the test entered none, the default test agency its rows were written in. It replaces the
/// test-only consume filter that filled the default agency after a message arrived without one: under PLAN-69 an agency-bound
/// consumer refuses such a message (TenantIdConsumeFilter), as production does.
/// </summary>
public static class TestAgencyHeader
{
    public static void Stamp(SendContext context)
    {
        if (!context.Headers.TryGetHeader(TenantIdMiddleware.HeaderName, out _))
            context.Headers.Set(TenantIdMiddleware.HeaderName, (TenantIdFlow.Get() ?? TenantDefaults.DefaultTenantId).ToString("D"));
    }
}

public static class IntegrationTestHelpers
{
    public static void AddDeterministicServiceClients(IServiceCollection services)
    {
        services.ReplaceCodeGenerationClientWithFake();
        services.ReplacePolicyEnforceClientWithFake();
    }

    public static async Task AssertConsumedAsync<T>(
        ITestHarness harness,
        int minimumCount = 1,
        TimeSpan? timeout = null)
        where T : class
    {
        timeout ??= TimeSpan.FromSeconds(15);
        var filter = harness.Consumed.Select<T>();
        var deadline = DateTime.UtcNow + timeout.Value;
        while (DateTime.UtcNow < deadline)
        {
            if (filter.Count() >= minimumCount)
                return;
            await Task.Delay(100);
        }

        var count = filter.Count();
        Assert.True(
            count >= minimumCount,
            $"Expected at least {minimumCount} consumption(s) of {typeof(T).Name} within {timeout.Value.TotalSeconds}s, got {count}");
    }

    public static void AddSqliteDbContext<TContext>(
        IServiceCollection services,
        SqliteConnection connection)
        where TContext : DbContext
    {
        services.AddDbContext<TContext>(options => options.UseSqlite(connection));
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<TContext>());
    }

    public static void AddNoOpDirectoryEntrySync(IServiceCollection services)
    {
        services.AddSingleton<HRManagement.SharedKernel.Interfaces.IDirectoryEntrySyncService,
            HRManagement.ServiceDefaults.NoOpDirectoryEntrySyncService>();
    }

    public static void AddHRCoreConsumerDependencies(IServiceCollection services)
    {
        services.AddSingleton<IPublishEndpoint>(_ =>
        {
            var mock = new Mock<IPublishEndpoint>(MockBehavior.Loose);
            return mock.Object;
        });
        HR.Core.Infrastructure.AttendanceDependencyInjection.AddHrAttendance(services);
        // PLAN-63 (§4): the separation's completion reads Separation:Rehire:EligibilityByType (the host's configuration; none here: the defaults).
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(
            services, new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        services.AddScoped<HR.Core.Infrastructure.Integration.AttendanceIntegrationService>();
        services.AddScoped<HR.Core.Infrastructure.Integration.EmployeeIntegrationService>();
    }
}

public sealed class MassTransitTestScope : IAsyncDisposable
{
    private readonly List<SqliteConnection> _connections = [];
    private readonly IServiceScope _dbScope;

    public ServiceProvider Provider { get; }
    public ITestHarness Harness { get; }

    private MassTransitTestScope(
        ServiceProvider provider,
        ITestHarness harness,
        IServiceScope dbScope,
        IEnumerable<SqliteConnection> connections)
    {
        Provider = provider;
        Harness = harness;
        _dbScope = dbScope;
        _connections.AddRange(connections);
    }

    public static async Task<MassTransitTestScope> CreateAsync(
        Action<IServiceCollection, List<SqliteConnection>> configureServices,
        Action<IBusRegistrationConfigurator> configureConsumers,
        bool enableInboxFilter = false,
        bool agencyHeaders = false)
    {
        var connections = new List<SqliteConnection>();
        var services = new ServiceCollection();
        configureServices(services, connections);
        services.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<InboxMetrics>();

        services.AddMassTransitTestHarness(x =>
        {
            configureConsumers(x);
            // PLAN-69: with the inbox filter, or when asked (agencyHeaders), the harness consumes as a service does: the agency
            // comes from X-Tenant-ID (TenantIdConsumeFilter) and every publication carries one (TestAgencyHeader).
            if (enableInboxFilter || agencyHeaders)
            {
                x.UsingInMemory((context, cfg) =>
                {
                    cfg.ConfigurePublish(publish => publish.UseExecute(TestAgencyHeader.Stamp));
                    cfg.ConfigureSend(send => send.UseExecute(TestAgencyHeader.Stamp));
                    cfg.UseConsumeFilter(typeof(TenantIdConsumeFilter<>), context);
                    if (enableInboxFilter)
                        cfg.UseConsumeFilter(typeof(InboxConsumeFilter<>), context);
                    cfg.ConfigureEndpoints(context);
                });
            }
        });

        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var dbScope = provider.CreateScope();
        return new MassTransitTestScope(provider, harness, dbScope, connections);
    }

    public T GetDb<T>() where T : notnull => _dbScope.ServiceProvider.GetRequiredService<T>();

    public async ValueTask DisposeAsync()
    {
        await Harness.Stop();
        _dbScope.Dispose();
        await Provider.DisposeAsync();
        foreach (var connection in _connections)
            await connection.DisposeAsync();
    }
}

[CollectionDefinition("IntegrationSerial", DisableParallelization = true)]
public sealed class IntegrationSerialCollection;
