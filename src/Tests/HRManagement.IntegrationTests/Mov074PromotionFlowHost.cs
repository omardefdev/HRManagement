using System.Security.Claims;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Sagas;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Enums;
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
using Payroll.Application.Features.Movements;
using CoreConsumers = HR.Core.Infrastructure.Consumers;
using MovementConsumers = HR.Movements.Infrastructure.Consumers;
using PayrollConsumers = Payroll.Infrastructure.Consumers;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-3, P-7, P-8, P-9): a promotion as the three services see it — HR.Movements (its database as the application role, its guard,
/// its bus outbox, the promotion's saga on its own table, its consumers), HR.Core and Payroll (each its own database as its application
/// role, their real consumers, the consumer outbox and the inbox), all on one RabbitMQ. HR.Movements asks Payroll and HR.Core what their
/// routes answer through their own code (the planner, the position finder) in-process; everything else travels as messages.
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
    public ServiceProvider Core { get; private set; } = null!;
    public string CoreAdmin { get; private set; } = "";
    public string CoreApp { get; private set; } = "";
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
        ["MassTransit:RetryCount"] = "3",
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
        var payroll = await Mov073PayrollHost.StartAsync(fixture, consumers: x =>
        {
            x.AddConsumer<PayrollConsumers.PromotionPartyConsumer>();
            x.AddConsumer<PayrollConsumers.PromotionExecutedConsumer>();
        });
        var host = new Mov074PromotionFlowHost(payroll);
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
        CoreApp = await fixture.Postgres.CreateAppConnectionAsync(name);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Bus(fixture, "mov074c")).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<HRCoreDbContext>((sp, o) => o
            .UseNpgsql(CoreApp)
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<HRCoreDbContext>());
        services.AddScoped<EstablishmentService>();
        services.AddScoped<IFundedPositionVersionService, FundedPositionVersionService>();
        services.AddScoped<PromotionPositionFinder>();
        services.AddScoped<PromotionPositionHoldService>();
        services.AddScoped<PromotionRecordService>();
        services.AddServiceMassTransit(
            configuration,
            configureConsumers: x =>
            {
                x.AddConsumer<CoreConsumers.PromotionExecutedConsumer>();
                x.AddConsumer<CoreConsumers.HoldPromotionPositionConsumer>();
                x.AddConsumer<CoreConsumers.ReleasePromotionPositionConsumer>();
                x.AddConsumer<CoreConsumers.DelegationExecutedConsumer>();
                x.AddConsumer<CoreConsumers.DelegationEndedConsumer>();
            },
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
        services.Configure<PromotionSagaOptions>(_ => { });
        services.AddServiceMassTransit(
            configuration,
            configureConsumers: x =>
            {
                x.AddSagaStateMachine<PromotionStateMachine, PromotionSagaState>()
                    .EntityFrameworkRepository(r =>
                    {
                        r.ConcurrencyMode = ConcurrencyMode.Pessimistic;
                        r.ExistingDbContext<MovementsDbContext>();
                        r.UsePostgres();
                    });
                x.AddConsumer<MovementConsumers.PromotionExecutedConsumer>();
                x.AddConsumer<MovementConsumers.PromotionPositionHeldConsumer>();
                x.AddConsumer<MovementConsumers.PromotionPositionHoldRefusedConsumer>();
                x.AddConsumer<MovementConsumers.MovementPayEffectAppliedConsumer>();
                x.AddConsumer<MovementConsumers.ProcessInterventionRequestedConsumer>();
            },
            configureOutbox: x => x.AddPostgresOutbox<MovementsDbContext>(consumerOutbox: true));
        Movements = services.BuildServiceProvider();
        // The bus outbox's delivery is a hosted service (and MassTransit's own starts the bus): started as the host would.
        foreach (var service in Movements.GetServices<IHostedService>())
        {
            await service.StartAsync(CancellationToken.None);
            _started.Add(service);
        }
    }

    /// <summary>Payroll's answers to HR.Movements, computed by Payroll's own planner on Payroll's database, as its routes answer them.</summary>
    public sealed class PayrollRoutes(Mov074PromotionFlowHost host) : IMovementPayEstimateClient
    {
        private async Task<T> PlannerAsync<T>(Func<MovementPayPlanner, Task<T>> ask)
        {
            await using var db = Mov073PayrollHost.Context(host.Payroll.App);
            var repository = new Payroll.Infrastructure.Repositories.PayrollRepository(db);
            var calendar = new Payroll.Application.Services.PayrollCalendar(TimeProvider.System);
            var rules = new Payroll.Application.Features.PayProfileChanges.PayProfileChangeRules(
                repository, calendar, Options.Create(new Payroll.Application.Options.PayProfileChangeOptions()));
            var applier = new Payroll.Application.Features.PayProfileChanges.PayProfileChangeApplier(
                repository, Mock.Of<Payroll.Application.Abstractions.IPayProfileChangeEventPublisher>(), rules, calendar);
            return await ask(new MovementPayPlanner(repository, rules, applier, calendar));
        }

        public Task<MovementGradeStandingAnswer?> GradeStandingAsync(Guid employeeId, DateOnly asOf, CancellationToken ct) =>
            PlannerAsync<MovementGradeStandingAnswer?>(async planner =>
            {
                var s = await planner.GradeStandingAsync(employeeId, asOf, ct);
                return new MovementGradeStandingAnswer(employeeId, s.Refusal, s.Grade?.GradeCode, s.Grade?.GradeNameAr, s.EnteredOn, s.EnteredOnReliable,
                    s.HigherGrades.Select(g => new MovementPayGradeOption(g.GradeCode, g.GradeNameAr, g.BaseSalary, g.MinSalary, g.MaxSalary)).ToList());
            });

        public Task<MovementPayEstimate> EstimatePromotionAsync(
            Guid employeeId, string fromGradeCode, string toGradeCode, DateOnly effectiveDate, CancellationToken ct) =>
            PlannerAsync(async planner =>
            {
                var plan = await planner.PlanPromotionAsync(employeeId, effectiveDate, fromGradeCode, toGradeCode, forExecution: false, ct);
                return new MovementPayEstimate(true, plan.Refused
                    ? new MovementPayPreviewAnswer(employeeId, plan.Refusal, null, null, null, null, null, false, null, false, null, null, null)
                    : new MovementPayPreviewAnswer(employeeId, null, plan.CurrentGradeCode, plan.CurrentBase, plan.NewGradeCode, plan.NewBase,
                        plan.Difference, plan.ChangesGrade, plan.StartsFrom, plan.SkipsSettledMonth, plan.Pending?.Amount, plan.Pending?.From,
                        plan.Pending?.To));
            });

        public Task<MovementPayEstimate> EstimateAsync(Guid employeeId, string targetGradeCode, DateOnly effectiveDate, Guid toOrgUnitId, CancellationToken ct) =>
            Task.FromResult(MovementPayEstimate.Unavailable);

        public Task<IReadOnlyList<MovementPayGradeOption>?> GradesAsync(DateOnly asOf, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MovementPayGradeOption>?>(null);
    }

    /// <summary>HR.Core's answers to HR.Movements (the service's start, the vacancy), computed by HR.Core's own code on its database.</summary>
    public sealed class CoreRoutes(Mov074PromotionFlowHost host) : IHrCorePromotionFacts
    {
        private HRCoreDbContext Db()
        {
            var tenant = new Msg040FixedTenant(Agency);
            return new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseNpgsql(host.CoreApp)
                .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant)).Options, tenant);
        }

        public async Task<DateOnly?> ServiceStartAsync(Guid employeeId, CancellationToken ct)
        {
            await using var db = Db();
            var hired = await db.Employees.AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.HireDate).FirstOrDefaultAsync(ct);
            return hired is { } h ? DateOnly.FromDateTime(h) : null;
        }

        public async Task<PromotionVacancyAnswer> VacancyAsync(Guid employeeId, string gradeCode, DateOnly onDate, Guid promotionRequestId, CancellationToken ct)
        {
            await using var db = Db();
            var held = await db.PromotionPositionHolds.AsNoTracking()
                .FirstOrDefaultAsync(h => h.PromotionRequestId == promotionRequestId && h.State == PromotionPositionHoldState.Held, ct);
            if (held is not null)
                return new PromotionVacancyAnswer(employeeId, gradeCode, true, held.FundedPositionId, held.PositionCode, null, true);
            var first = (await new PromotionPositionFinder(db).FreeAsync(employeeId, gradeCode, onDate.Year, ct)).FirstOrDefault();
            return new PromotionVacancyAnswer(employeeId, gradeCode, first is not null, first?.Id, first?.PositionCode, first?.OrgUnitId, false);
        }

        /// <summary>PLAN-76 (P-9): HR.Core's sanctions in force on the day, read as its route reads them.</summary>
        public async Task<ActiveSanctionsAnswer> SanctionsAsync(Guid employeeId, DateOnly onDate, CancellationToken ct)
        {
            await using var db = Db();
            var rows = await db.ActiveSanctions.AsNoTracking().Where(s => s.EmployeeId == employeeId).ToListAsync(ct);
            return new ActiveSanctionsAnswer(employeeId, onDate, rows.Where(r => r.InForceOn(onDate))
                .Select(r => new ActiveSanctionItem(r.ActionId, r.SanctionCode, r.SanctionName, r.Category, r.EffectFrom, r.SuspensionLastDay,
                    r.PromotionBlockedUntil, r.RaiseBlockedUntil, r.ErasureDueOn, r.IsLab))
                .ToList());
        }
    }

    /// <summary>HR.Core's side of one employee: his unit, an open employment record, the position he occupies and a vacant one of the target grade.</summary>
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
                BudgetYear = Mov073PayrollHost.FirstOfThisMonth.Year,
                Status = FundedPositionStatus.Occupied,
                OccupantEmployeeId = employee,
                OrgUnitId = unit.Id,
            };
            var target = new FundedPosition
            {
                TenantId = Agency,
                PositionCode = $"T74-{Guid.NewGuid():N}"[..20],
                GradeCode = toGrade,
                BudgetYear = Mov073PayrollHost.FirstOfThisMonth.Year,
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

    /// <summary>A pending promotion of <paramref name="employee"/> as the creation leaves it (the grade codes read from Payroll), recorded by another.</summary>
    public Task<Guid> PendingPromotionAsync(Guid employee, string fromGrade, string toGrade) =>
        AsMovementsAsync(async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            var promotion = new PromotionRequest
            {
                EmployeeId = employee,
                SourceLegalRegimeId = "law50",
                FromGradeCode = fromGrade,
                ToGradeCode = toGrade,
                ToStep = 1,
                TransitionDecisionRef = "قرار ترفيع 74",
                EffectiveDate = Mov073PayrollHost.FirstOfThisMonth,
                Status = PromotionRequestStatus.Pending,
                RequestedBy = Guid.NewGuid(),
            };
            db.PromotionRequests.Add(promotion);
            foreach (var step in MovementChecklistDefaults.CreateFor(MovementKind.Promotion, promotion.Id))
            {
                if (step.Step == MovementChecklistStep.RequestRecorded)
                    MovementWorkflowRules.MarkStep(step, Guid.NewGuid(), $"test:{step.Step}");
                db.MovementChecklists.Add(step);
            }

            await db.SaveChangesAsync();
            return promotion.Id;
        });

    private Task<string?> RunAsync(string role, Func<PromotionRequestsController, Task> action) =>
        AsMovementsAsync(async sp =>
        {
            var payroll = new PayrollRoutes(this);
            var controller = new PromotionRequestsController(
                sp.GetRequiredService<MovementsDbContext>(), sp.GetRequiredService<IPublishEndpoint>(),
                new FakeHrCoreActiveRegimeClient(), sp.GetRequiredService<MovementConflictGuard>(), new PromotionGradeSource(payroll),
                new PromotionEligibilityEvaluator(
                    new PromotionEligibilityService([new TenureInGradeCheck(), new VacancyCheck(), new EvaluationCheck(new PromotionOptions()), new ActiveSanctionCheck()]),
                    new PromotionGradeSource(payroll), new CoreRoutes(this), Options.Create(new MovementEligibilityOptions())),
                payroll);
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, role)], "test")),
            };
            controller.ControllerContext = new ControllerContext { HttpContext = http };
            controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
            await action(controller);
            return controller.TempData["Error"] as string;
        });

    /// <summary>The approver's approval (<c>hr-management-approver</c>); its error text, if any.</summary>
    public Task<string?> ApproveAsync(Guid promotion) =>
        RunAsync(HrManagementRoles.HrManagementApprover, c => c.Approve(promotion));

    /// <summary>HR.Movements' own execution action, as the executor (<c>hr-movements</c>) posts it; its error text, if any.</summary>
    public Task<string?> ExecuteAsync(Guid promotion) =>
        RunAsync(HrManagementRoles.HrMovements, c => c.Execute(promotion));

    public static async Task<T> ScalarAsync<T>(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)value;
    }

    /// <summary>Waits until <paramref name="sql"/> answers <paramref name="expected"/> on <paramref name="connection"/>; the last answer.</summary>
    public static async Task<string> WaitForAsync(string connection, string sql, string expected, int seconds = 90)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        var last = "";
        while (DateTime.UtcNow < deadline)
        {
            last = await ScalarAsync<string>(connection, sql) ?? "";
            if (last == expected)
                return last;
            await Task.Delay(300);
        }

        return last;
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
