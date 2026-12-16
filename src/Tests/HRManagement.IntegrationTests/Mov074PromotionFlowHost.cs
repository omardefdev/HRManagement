using System.Security.Claims;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HRManagement.SharedKernel.Enums;
using HR.Core.Infrastructure.Consumers;
using HR.Core.Infrastructure.Data;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-3): a promotion as the three services see it — HR.Movements (its database as the application role, its guard, its bus
/// outbox), HR.Core and Payroll (each its own database as its application role, its real consumers, the consumer outbox and the inbox),
/// all on one RabbitMQ. The execution is HR.Movements' own action; what reaches HR.Core and Payroll is what their consumers make of it.
/// </summary>
internal sealed class Mov074PromotionFlowHost : IAsyncDisposable
{
    public static Guid Agency => Mov073PayrollHost.Agency;

    private readonly List<IHostedService> _started = [];

    private Mov074PromotionFlowHost(Mov073PayrollHost payroll)
    {
        Payroll = payroll;
    }

    public Mov073PayrollHost Payroll { get; }

    /// <summary>Payroll's answer about the employee's grade as HR.Movements reads it (until the route is wired here: a fake).</summary>
    public Mov074Payroll GradeAnswers { get; } = new();
    public ServiceProvider Core { get; private set; } = null!;
    public string CoreAdmin { get; private set; } = "";
    public ServiceProvider Movements { get; private set; } = null!;
    public string MovementsAdmin { get; private set; } = "";

    private static Dictionary<string, string?> Bus(PgRabbitFixture fixture, string prefix) => new()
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
        ["MassTransit:EndpointPrefix"] = $"{prefix}-{Guid.NewGuid():N}",
        [TenantSession.ThrowOnMissingTenantKey] = "true",
    };

    private static async Task HardenAsync(string admin)
    {
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
    }

    public static async Task<Mov074PromotionFlowHost> StartAsync(PgRabbitFixture fixture)
    {
        var host = new Mov074PromotionFlowHost(await Mov073PayrollHost.StartAsync(fixture));
        await host.StartCoreAsync(fixture);
        await host.StartMovementsAsync(fixture);
        return host;
    }

    private async Task StartCoreAsync(PgRabbitFixture fixture)
    {
        var name = TestDatabaseNames.Unique("mov074c_");
        CoreAdmin = await fixture.Postgres.CreateDatabaseAsync(name);
        await using (var db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseNpgsql(CoreAdmin).Options))
            await db.Database.MigrateAsync();
        await HardenAsync(CoreAdmin);
        var app = await fixture.Postgres.CreateAppConnectionAsync(name);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Bus(fixture, "mov074c")).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<HRCoreDbContext>((sp, o) => o
            .UseNpgsql(app)
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<HRCoreDbContext>());
        services.AddServiceMassTransit(
            configuration,
            configureConsumers: x => x.AddConsumer<PromotionExecutedConsumer>(),
            configureOutbox: x => x.AddPostgresOutbox<HRCoreDbContext>(consumerOutbox: true));
        Core = services.BuildServiceProvider();
        await Core.GetRequiredService<IBusControl>().StartAsync();
    }

    private async Task StartMovementsAsync(PgRabbitFixture fixture)
    {
        var name = TestDatabaseNames.Unique("mov074m_");
        MovementsAdmin = await fixture.Postgres.CreateDatabaseAsync(name);
        await using (var db = new MovementsDbContext(new DbContextOptionsBuilder<MovementsDbContext>()
                         .UseNpgsql(MovementsAdmin, n => n.MigrationsAssembly(typeof(MovementsDbContext).Assembly.GetName().Name)).Options))
            await db.Database.MigrateAsync();
        await HardenAsync(MovementsAdmin);
        var app = await fixture.Postgres.CreateAppConnectionAsync(name);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Bus(fixture, "mov074m")).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<MovementsDbContext>((sp, o) => o
            .UseNpgsql(app, n => n.MigrationsAssembly(typeof(MovementsDbContext).Assembly.GetName().Name))
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<MovementsDbContext>());
        services.AddScoped<IMovementLedgerQuery, MovementLedgerQuery>();
        services.AddSingleton<IEmployeeMovementEligibilityCheck>(new Mov072Eligibility());
        services.AddSingleton<IOptions<MovementConflictOptions>>(Options.Create(new MovementConflictOptions()));
        services.AddScoped<MovementConflictGuard>();
        services.AddServiceMassTransit(
            configuration,
            configureOutbox: x => x.AddPostgresOutbox<MovementsDbContext>(consumerOutbox: true));
        Movements = services.BuildServiceProvider();
        // The bus outbox's delivery is a hosted service (and MassTransit's own starts the bus): started as the host would.
        foreach (var service in Movements.GetServices<IHostedService>())
        {
            await service.StartAsync(CancellationToken.None);
            _started.Add(service);
        }
    }

    /// <summary>HR.Core's side of one employee: his unit, an open employment record, the position he occupies and a vacant one.</summary>
    public async Task<(Guid Unit, Guid HeldBefore, Guid Target)> SeedCoreAsync(Guid employee, string fromGrade, string toGrade)
    {
        using (TenantIdFlow.Enter(Agency))
        {
            await using var scope = Core.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HRCoreDbContext>();
            var unit = new OrgUnit { TenantId = Agency, Code = $"OU74-{Guid.NewGuid():N}"[..20], NameAr = "وحدة الترفيع", NameEn = "Promotion unit" };
            db.OrgUnits.Add(unit);
            db.Employees.Add(new Employee
            {
                Id = employee,
                TenantId = Agency,
                NationalId = Guid.NewGuid().ToString("N")[..11],
                FirstName = "مرفَّع",
                LastName = "اختبار",
                FullName = "مرفَّع اختبار",
                CurrentStatus = EmploymentStatus.Active,
                PrimaryOrgUnitId = unit.Id,
                HireDate = DateTime.UtcNow.AddYears(-3),
            });
            db.EmploymentRecords.Add(new EmploymentRecord
            {
                TenantId = Agency,
                EmployeeId = employee,
                PositionTitle = "موظف",
                OrgUnitId = unit.Id,
                StartDate = DateTime.UtcNow.AddYears(-3),
            });
            var before = new FundedPosition
            {
                TenantId = Agency,
                PositionCode = $"P74-{Guid.NewGuid():N}"[..20],
                GradeCode = fromGrade,
                BudgetYear = Mov073PayrollHost.Today.Year,
                Status = FundedPositionStatus.Occupied,
                OccupantEmployeeId = employee,
                OrgUnitId = unit.Id,
            };
            var target = new FundedPosition
            {
                TenantId = Agency,
                PositionCode = $"T74-{Guid.NewGuid():N}"[..20],
                GradeCode = toGrade,
                BudgetYear = Mov073PayrollHost.Today.Year,
                Status = FundedPositionStatus.Vacant,
                OrgUnitId = unit.Id,
            };
            db.FundedPositions.AddRange(before, target);
            await db.SaveChangesAsync();
            return (unit.Id, before.Id, target.Id);
        }
    }

    /// <summary>Runs <paramref name="work"/> in a scope of HR.Movements under the agency.</summary>
    public async Task<T> AsMovementsAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        using (TenantIdFlow.Enter(Agency))
        {
            await using var scope = Movements.CreateAsyncScope();
            return await work(scope.ServiceProvider);
        }
    }

    /// <summary>An approved promotion of <paramref name="employee"/> whose gate steps are done, as the approval leaves it.</summary>
    public Task<Guid> ApprovedPromotionAsync(Guid employee) =>
        AsMovementsAsync(async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            var promotion = new PromotionRequest
            {
                EmployeeId = employee,
                SourceLegalRegimeId = "law50",
                FromGradeCode = "G-LOW",
                ToGradeCode = "G-UP",
                ToStep = 1,
                TransitionDecisionRef = "قرار ترفيع 74",
                EffectiveDate = Mov073PayrollHost.FirstOfThisMonth,
                Status = PromotionRequestStatus.Approved,
                RequestedBy = Guid.NewGuid(),
            };
            db.PromotionRequests.Add(promotion);
            foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Promotion, promotion.Id))
            {
                if (step.Step is MovementChecklistStep.RequestRecorded or MovementChecklistStep.Approved)
                    MovementWorkflowRules.MarkStep(step, Guid.NewGuid(), $"test:{step.Step}");
                db.MovementChecklists.Add(step);
            }

            await db.SaveChangesAsync();
            return promotion.Id;
        });

    /// <summary>HR.Movements' own execution action, as the executor (<c>hr-movements</c>) posts it; its error text, if any.</summary>
    public Task<string?> ExecuteAsync(Guid promotion) =>
        AsMovementsAsync(async sp =>
        {
            var controller = new PromotionRequestsController(
                sp.GetRequiredService<MovementsDbContext>(), sp.GetRequiredService<IPublishEndpoint>(),
                new FakeHrCoreActiveRegimeClient(), sp.GetRequiredService<MovementConflictGuard>(), new PromotionGradeSource(GradeAnswers), Mov074Eligibility.Evaluator(GradeAnswers));
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, HrManagementRoles.HrMovements)], "test")),
            };
            controller.ControllerContext = new ControllerContext { HttpContext = http };
            controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
            await controller.Execute(promotion);
            return controller.TempData["Error"] as string;
        });

    public static async Task<T> ScalarAsync<T>(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)value;
    }

    /// <summary>Waits until HR.Core's consumer has taken the message (its inbox row delivered).</summary>
    public async Task WaitCoreConsumedAsync(Guid messageId, int seconds = 60)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (await ScalarAsync<long>(CoreAdmin,
                    $"""SELECT count(*) FROM "InboxState" WHERE "MessageId" = '{messageId:D}' AND "Delivered" IS NOT NULL""") > 0)
                return;
            await Task.Delay(250);
        }

        throw new TimeoutException($"HR.Core did not consume {messageId} in {seconds} s");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var service in Enumerable.Reverse(_started))
            await service.StopAsync(CancellationToken.None);
        await Movements.DisposeAsync();
        await Core.GetRequiredService<IBusControl>().StopAsync();
        await Core.DisposeAsync();
        await Payroll.DisposeAsync();
    }
}
