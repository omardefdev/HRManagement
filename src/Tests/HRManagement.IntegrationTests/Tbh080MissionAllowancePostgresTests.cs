using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Entities;
using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.InboundEvents;
using Payroll.Application.Options;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Consumers;
using Payroll.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-80 (P-7, D-TBH-8, P-12): no money before the decision, and never twice — Payroll's mission handler and its inbox on PostgreSQL, as
/// <c>payroll_app</c> under forced row security. Off (the default): nothing written, and the message recorded so a redelivery is skipped.
/// On: one row for a message delivered twice and for two deliveries at once (the unique reference); on with no decision number, or with a
/// zero amount, nothing. The active configuration is a stand-in that carries only the amount (the handler reads no other field).
/// </summary>
[Collection("PostgreSql")]
public sealed class Tbh080MissionAllowancePostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Agency = Guid.Parse("a0000080-0000-4000-8000-0000000000c3");

    private sealed class Mission : IMissionApproved
    {
        public Guid MissionFileId { get; init; } = Guid.NewGuid();
        public Guid EmployeeId { get; init; } = Guid.NewGuid();
        public string Destination { get; init; } = "جنيف";
        public DateTime StartDate { get; init; } = DateTime.UtcNow;
        public DateTime EndDate { get; init; } = DateTime.UtcNow.AddDays(10);
        public Guid CorrelationId { get; init; } = Guid.NewGuid();
        public string SourceSystem { get; init; } = "HR.Training";
        public Guid? TenantId { get; init; } = Agency;
        public string? DecisionNumber { get; init; } = "80/ق/2027";
        public DateOnly? DecisionDate { get; init; } = new DateOnly(2027, 1, 5);
    }

    private async Task<string> DatabaseAsync(string name)
    {
        var admin = await fixture.CreateDatabaseAsync($"tbh080_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = new PayrollDbContext(new DbContextOptionsBuilder<PayrollDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        return app;
    }

    private static PayrollDbContext Pay(string app)
    {
        var tenant = new Msg040FixedTenant(Agency);
        return new PayrollDbContext(new DbContextOptionsBuilder<PayrollDbContext>().UseNpgsql(app)
            .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant)).Options, tenant);
    }

    /// <summary>The handler on the context's own adjustments and saves; the governing configuration holds the given amount.</summary>
    private static HandleMissionApprovedHandler Handler(PayrollDbContext db, bool enabled, decimal amount)
    {
        var repository = new Mock<IPayrollRepository>();
        repository.Setup(r => r.GetActiveConfigurationAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayrollConfiguration { MissionAllowanceAmount = amount });
        repository.SetupGet(r => r.PayrollAdjustments).Returns(() => db.PayrollAdjustments);
        repository.Setup(r => r.AddAsync(It.IsAny<PayrollAdjustment>(), It.IsAny<CancellationToken>()))
            .Returns((PayrollAdjustment a, CancellationToken ct) => db.PayrollAdjustments.AddAsync(a, ct).AsTask());
        repository.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns((CancellationToken ct) => db.SaveChangesAsync(ct));
        return new HandleMissionApprovedHandler(repository.Object, Options.Create(new MissionAllowanceOptions { AllowancesEnabled = enabled }));
    }

    private static Task Deliver(PayrollDbContext db, bool enabled, decimal amount, Mission m) =>
        Handler(db, enabled, amount).Handle(new HandleMissionApprovedCommand(m.MissionFileId, m.EmployeeId, m.Destination, m.DecisionNumber, m.DecisionDate), default);

    private static Task<int> RowsAsync(PayrollDbContext db, Guid employee) =>
        db.PayrollAdjustments.AsNoTracking().CountAsync(a => a.EmployeeId == employee);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Off_nothing_is_written_and_the_message_is_recorded_so_a_redelivery_is_skipped()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var app = await DatabaseAsync("off");
        using var tenant = TenantIdFlow.Enter(Agency);
        var mission = new Mission();
        var messageId = Guid.NewGuid();
        var calls = 0;

        async Task ConsumeAsync()
        {
            await using var db = Pay(app);
            var mediator = new Mock<IMediator>();
            mediator.Setup(m => m.Send(It.IsAny<HandleMissionApprovedCommand>(), It.IsAny<CancellationToken>()))
                .Returns((HandleMissionApprovedCommand c, CancellationToken ct) => { calls++; return Handler(db, enabled: false, amount: 50_000m).Handle(c, ct); });
            var context = new Mock<ConsumeContext<IMissionApproved>>();
            context.SetupGet(c => c.Message).Returns(mission);
            context.SetupGet(c => c.MessageId).Returns(messageId);
            context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
            await new MissionApprovedConsumer(mediator.Object, db).Consume(context.Object);
        }

        await ConsumeAsync();
        await ConsumeAsync();

        await using var check = Pay(app);
        Assert.Equal(0, await RowsAsync(check, mission.EmployeeId));
        Assert.Equal(1, await check.Set<IntegrationMessageReceipt>().AsNoTracking()
            .CountAsync(r => r.MessageId == messageId.ToString() && r.ConsumerType == nameof(MissionApprovedConsumer)));
        Assert.Equal(1, calls);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task On_one_row_per_mission_for_a_message_delivered_twice_and_for_two_deliveries_at_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var app = await DatabaseAsync("on");
        using var tenant = TenantIdFlow.Enter(Agency);

        var twice = new Mission();
        for (var i = 0; i < 2; i++)
        {
            await using var db = Pay(app);
            await Deliver(db, enabled: true, amount: 75_000m, twice);
        }

        var atOnce = new Mission();
        await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var db = Pay(app);
            await Deliver(db, enabled: true, amount: 75_000m, atOnce);
        }));

        await using var check = Pay(app);
        foreach (var m in new[] { twice, atOnce })
        {
            var rows = await check.PayrollAdjustments.AsNoTracking().Where(a => a.EmployeeId == m.EmployeeId).ToListAsync();
            var row = Assert.Single(rows);
            Assert.Equal((75_000m, ManualInputOrigin.System, ManualInputApprovalStatus.Approved, PayrollAdjustmentReferences.MissionAllowance(m.MissionFileId)),
                (row.Amount, row.Origin, row.ApprovalStatus, row.SourceReference));
            Assert.Contains(m.Destination, row.AdjustmentReason, StringComparison.Ordinal);
            Assert.Contains(m.DecisionNumber!, row.AdjustmentReason, StringComparison.Ordinal);
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task On_without_a_decision_number_or_with_a_zero_amount_nothing_is_written()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var app = await DatabaseAsync("none");
        using var tenant = TenantIdFlow.Enter(Agency);
        var undecided = new Mission { DecisionNumber = null };
        var blank = new Mission { DecisionNumber = "  " };
        var unpriced = new Mission();

        await using (var db = Pay(app))
        {
            await Deliver(db, enabled: true, amount: 75_000m, undecided);
            await Deliver(db, enabled: true, amount: 75_000m, blank);
            await Deliver(db, enabled: true, amount: 0m, unpriced);
        }

        await using var check = Pay(app);
        Assert.Equal((0, 0, 0), (await RowsAsync(check, undecided.EmployeeId), await RowsAsync(check, blank.EmployeeId), await RowsAsync(check, unpriced.EmployeeId)));
    }
}
