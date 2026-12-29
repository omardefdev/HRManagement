using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Services.Discipline;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.CodeGeneration;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using System.Text.RegularExpressions;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Domain.Services;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;
using Records.Archive.Infrastructure.Consumers;
using HRManagement.TestSupport.Archive;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-76 (P-12) on PostgreSQL as each service's application role (no superuser, no BYPASSRLS, not the tables' owner, under TEN-002C's FORCE),
/// with an injected clock where a day matters: the paths where a constraint or a mark is the guarantee. The same effect twice and two at
/// once → one schedule, one sanction row, one archive item; a suspension set with its history and its message; the return job on the last
/// day and the day after, twice → one return; an appeal that revokes a suspension lifts it at once; the appeal's message before the effect's
/// → refused (the bus delivers it again), then applied; the erasure's day ends the sanction in force.
/// </summary>
[Collection("PostgreSql")]
public sealed class Er076SanctionEffectsPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Agency = Guid.Parse("a0000076-0000-4000-8000-0000000000a1");

    private static readonly DisciplinaryEffectDto Suspension = new("LAB-SUSP-10", "وقف عن العمل عشرة أيام بلا أجر", 5, "Major", "SYR-LAW-50-2004", "137",
        true, null, null, 10, 0m, null, null, 24, 25m);

    private static readonly DisciplinaryEffectDto Deduction = new("LAB-DED-10x3", "حسم 10 % لثلاثة أشهر", 2, "Minor", "SYR-LAW-50-2004", "137",
        true, 10m, 3, null, null, null, null, 12, 25m);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 3, 1, 6, 0, 0, TimeSpan.Zero);

        public DateOnly Day => DateOnly.FromDateTime(Now.UtcDateTime.AddHours(3));

        public void SetDay(DateOnly day) => Now = new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>A database migrated by its owner and hardened by TEN-002C, and the app role's connection to it.</summary>
    private async Task<(string Admin, string App)> DatabaseAsync<TContext>(string name, Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext
    {
        var admin = await fixture.CreateDatabaseAsync($"er076_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = create(new DbContextOptionsBuilder<TContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        return (admin, app);
    }

    private static DbContextOptions<TContext> AppOptions<TContext>(string app) where TContext : DbContext
    {
        var tenant = new Msg040FixedTenant(Agency);
        return new DbContextOptionsBuilder<TContext>().UseNpgsql(app)
            .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant)).Options;
    }

    // ------------------------------------------------------------------------------------------------------------------------------ HR.Core

    private static HRCoreDbContext Core(string app) => new(AppOptions<HRCoreDbContext>(app), new Msg040FixedTenant(Agency));

    private static DisciplinarySanctionService Sanctions(HRCoreDbContext db, Clock clock, List<object>? published = null)
    {
        var publish = new Mock<IPublishEndpoint>();
        publish.Setup(p => p.Publish<IEmployeeStatusChanged>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((values, _) => published?.Add(values))
            .Returns(Task.CompletedTask);
        return new DisciplinarySanctionService(db, new EmployeeIntegrationService(db, publish.Object), clock, NullLogger<DisciplinarySanctionService>.Instance);
    }

    private static async Task<Guid> EmployeeAsync(string app, EmploymentStatus status = EmploymentStatus.Active)
    {
        await using var db = Core(app);
        var employee = new Employee
        {
            NationalId = Guid.NewGuid().ToString("N")[..11],
            FirstName = "موظف",
            LastName = "اختبار",
            FullName = "موظف اختبار",
            CurrentStatus = status
        };
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    private static async Task<(EmploymentStatus Status, DateOnly? Until, int History, int Rows)> CoreStateAsync(string app, Guid employee)
    {
        await using var db = Core(app);
        var e = await db.Employees.AsNoTracking().SingleAsync(x => x.Id == employee);
        return (e.CurrentStatus, e.DisciplinarySuspendedUntil,
            await db.EmploymentStatusHistories.CountAsync(h => h.EmployeeId == employee),
            await db.ActiveSanctions.CountAsync(s => s.EmployeeId == employee));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_effect_twice_and_two_at_once_make_one_row_and_one_suspension_with_its_history_and_message()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<HRCoreDbContext>("core1", o => new HRCoreDbContext(o));
        var clock = new Clock();
        using var tenant = TenantIdFlow.Enter(Agency);
        var employee = await EmployeeAsync(app);
        var action = Guid.NewGuid();
        var published = new List<object>();

        await using (var db = Core(app))
            Assert.NotNull(await Sanctions(db, clock, published).ApplyEffectAsync(action, employee, Suspension, clock.Day, default));
        await using (var db = Core(app))
            Assert.Null(await Sanctions(db, clock, published).ApplyEffectAsync(action, employee, Suspension, clock.Day, default));

        var after = await CoreStateAsync(app, employee);
        Assert.Equal((EmploymentStatus.Suspended, clock.Day.AddDays(9), 1, 1), after);
        Assert.Single(published);

        // Two at once on another employee: the unique index keeps one.
        var other = await EmployeeAsync(app);
        var second = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var db = Core(app);
            try
            {
                return await Sanctions(db, clock).ApplyEffectAsync(second, other, Suspension, clock.Day, default) is null ? "none" : "applied";
            }
            catch (DbUpdateException)
            {
                return "refused";
            }
        }));
        Assert.Single(results, r => r == "applied");
        var otherState = await CoreStateAsync(app, other);
        Assert.Equal((EmploymentStatus.Suspended, 1, 1), (otherState.Status, otherState.History, otherState.Rows));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_return_comes_the_day_after_the_last_day_once_and_not_while_another_sanction_suspends()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<HRCoreDbContext>("core2", o => new HRCoreDbContext(o));
        var clock = new Clock();
        using var tenant = TenantIdFlow.Enter(Agency);
        var employee = await EmployeeAsync(app);
        var start = clock.Day;
        await using (var db = Core(app))
            await Sanctions(db, clock).ApplyEffectAsync(Guid.NewGuid(), employee, Suspension, start, default);

        async Task<int> PassAsync()
        {
            await using var db = Core(app);
            return await Sanctions(db, clock).RunReturnsAsync();
        }

        clock.SetDay(start.AddDays(9));
        Assert.Equal(0, await PassAsync());
        Assert.Equal(EmploymentStatus.Suspended, (await CoreStateAsync(app, employee)).Status);

        clock.SetDay(start.AddDays(10));
        Assert.Equal(1, await PassAsync());
        Assert.Equal(0, await PassAsync());
        var back = await CoreStateAsync(app, employee);
        Assert.Equal((EmploymentStatus.Active, (DateOnly?)null, 2), (back.Status, back.Until, back.History));

        // Two overlapping suspensions: the first's end returns nobody while the second still suspends him.
        var twice = await EmployeeAsync(app);
        var first = clock.Day;
        await using (var db = Core(app))
            await Sanctions(db, clock).ApplyEffectAsync(Guid.NewGuid(), twice, Suspension, first, default);
        clock.SetDay(first.AddDays(5));
        await using (var db = Core(app))
            await Sanctions(db, clock).ApplyEffectAsync(Guid.NewGuid(), twice, Suspension, clock.Day, default);
        clock.SetDay(first.AddDays(10));
        Assert.Equal(1, await PassAsync());
        var still = await CoreStateAsync(app, twice);
        Assert.Equal((EmploymentStatus.Suspended, (DateOnly?)first.AddDays(14)), (still.Status, still.Until));
        clock.SetDay(first.AddDays(15));
        Assert.Equal(1, await PassAsync());
        Assert.Equal(EmploymentStatus.Active, (await CoreStateAsync(app, twice)).Status);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_appeal_that_revokes_a_suspension_lifts_it_at_once_once_and_one_before_the_effect_is_refused_then_applied()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<HRCoreDbContext>("core3", o => new HRCoreDbContext(o));
        var clock = new Clock();
        using var tenant = TenantIdFlow.Enter(Agency);
        var employee = await EmployeeAsync(app);
        var action = Guid.NewGuid();
        var appeal = Guid.NewGuid();

        // The appeal's message first: no row yet → refused, so the bus delivers it again.
        await using (var db = Core(app))
            await Assert.ThrowsAsync<InvalidOperationException>(() => Sanctions(db, clock).ApplyAppealAsync(action, appeal, "Revoked", null, default));

        await using (var db = Core(app))
            await Sanctions(db, clock).ApplyEffectAsync(action, employee, Suspension, clock.Day, default);
        clock.SetDay(clock.Day.AddDays(3));
        await using (var db = Core(app))
            Assert.NotNull(await Sanctions(db, clock).ApplyAppealAsync(action, appeal, "Revoked", null, default));
        await using (var db = Core(app))
            Assert.Null(await Sanctions(db, clock).ApplyAppealAsync(action, appeal, "Revoked", null, default));

        var lifted = await CoreStateAsync(app, employee);
        Assert.Equal((EmploymentStatus.Active, (DateOnly?)null, 2), (lifted.Status, lifted.Until, lifted.History));
        await using (var db = Core(app))
        {
            var row = await db.ActiveSanctions.AsNoTracking().SingleAsync(s => s.ActionId == action);
            Assert.Equal((clock.Day, clock.Day), (row.EndedOn, row.SuspensionEndedOn));
            // The three days he was suspended stay out of his working days; the sanction is no longer in force.
            Assert.Equal((clock.Day.AddDays(-3), clock.Day.AddDays(-1)), row.SuspendedDays());
            Assert.Empty(await Sanctions(db, clock).InForceAsync(employee, clock.Day));
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_appeal_adds_no_suspension_and_no_block_and_a_shortened_suspension_counts_the_days_he_was_away()
    {
        // Review of PLAN-76: an appeal never makes a penalty heavier, and the days he was in fact suspended stay out of his working days.
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<HRCoreDbContext>("core5", o => new HRCoreDbContext(o));
        var clock = new Clock();
        using var tenant = TenantIdFlow.Enter(Agency);

        // A deduction (no suspension, no block, erasure after 12 months) modified to a standing effect with a suspension, a promotion block
        // and a later erasure: none of them is taken.
        var employee = await EmployeeAsync(app);
        var action = Guid.NewGuid();
        await using (var db = Core(app))
            await Sanctions(db, clock).ApplyEffectAsync(action, employee, Deduction, clock.Day, default);
        await using (var db = Core(app))
            Assert.NotNull(await Sanctions(db, clock).ApplyAppealAsync(action, Guid.NewGuid(), "Modified", Suspension with { PromotionBlockMonths = 12 }, default));
        await using (var db = Core(app))
        {
            var row = await db.ActiveSanctions.AsNoTracking().SingleAsync(s => s.ActionId == action);
            Assert.Null(row.SuspensionLastDay);
            Assert.False(row.SuspensionApplied);
            Assert.Null(row.PromotionBlockedUntil);
            Assert.Equal(clock.Day.AddMonths(12), row.ErasureDueOn);
        }

        Assert.Equal(EmploymentStatus.Active, (await CoreStateAsync(app, employee)).Status);

        // Ten days of suspension shortened to three on its sixth day: lifted at once, and the five days he was away stay out of his working days.
        var suspended = await EmployeeAsync(app);
        var second = Guid.NewGuid();
        var start = clock.Day;
        await using (var db = Core(app))
            await Sanctions(db, clock).ApplyEffectAsync(second, suspended, Suspension, start, default);
        clock.SetDay(start.AddDays(5));
        await using (var db = Core(app))
            Assert.NotNull(await Sanctions(db, clock).ApplyAppealAsync(second, Guid.NewGuid(), "Modified", Suspension with { SuspensionDays = 3 }, default));
        Assert.Equal(EmploymentStatus.Active, (await CoreStateAsync(app, suspended)).Status);
        await using (var db = Core(app))
        {
            var row = await db.ActiveSanctions.AsNoTracking().SingleAsync(s => s.ActionId == second);
            Assert.Equal(start.AddDays(2), row.SuspensionLastDay);
            Assert.Equal(start.AddDays(5), row.SuspensionEndedOn);
            Assert.Equal((start, start.AddDays(4)), row.SuspendedDays());
            var days = await DisciplinarySuspendedDays.ForAsync(db, [suspended], start, start.AddDays(30));
            Assert.Equal(5, days[suspended].Count);
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_erasure_day_ends_the_sanction_in_force_and_deletes_nothing()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<HRCoreDbContext>("core4", o => new HRCoreDbContext(o));
        var clock = new Clock();
        using var tenant = TenantIdFlow.Enter(Agency);
        var employee = await EmployeeAsync(app);
        var block = Deduction with { DeductionPercent = null, DeductionMonths = null, PromotionBlockMonths = 12, ErasureMonths = 24, Code = "LAB-PROMO-12" };
        await using (var db = Core(app))
            await Sanctions(db, clock).ApplyEffectAsync(Guid.NewGuid(), employee, block, clock.Day, default);

        await using (var db = Core(app))
        {
            var service = Sanctions(db, clock);
            var inForce = Assert.Single(await service.InForceAsync(employee, clock.Day));
            Assert.Equal(clock.Day.AddMonths(12).AddDays(-1), inForce.PromotionBlockedUntil);
            Assert.Single(await service.InForceAsync(employee, clock.Day.AddMonths(24).AddDays(-1)));
            Assert.Empty(await service.InForceAsync(employee, clock.Day.AddMonths(24)));
            Assert.Equal(1, await db.ActiveSanctions.CountAsync(s => s.EmployeeId == employee));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------ Payroll

    private static PayrollDbContext Pay(string app) => new(AppOptions<PayrollDbContext>(app), new Msg040FixedTenant(Agency));

    private static DisciplinaryEffectScheduler Scheduler(PayrollDbContext db) =>
        new(new PayrollRepository(db), new PayrollCalendar(new Clock()));

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_schedule_for_the_same_effect_twice_or_at_once_and_one_refund_for_the_same_appeal()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<PayrollDbContext>("pay1", o => new PayrollDbContext(o));
        using var tenant = TenantIdFlow.Enter(Agency);
        var employee = Guid.NewGuid();
        await using (var db = Pay(app))
        {
            db.EmployeePayProfiles.Add(new EmployeePayProfile
            {
                EmployeeId = employee,
                BaseSalary = 1_000_000m,
                EffectiveFrom = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                IsActive = true
            });
            await db.SaveChangesAsync();
        }

        var action = Guid.NewGuid();
        var day = new DateOnly(2027, 3, 1);
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var db = Pay(app);
            try
            {
                var made = await Scheduler(db).ScheduleAsync(action, employee, Agency, Deduction, day, default);
                await db.SaveChangesAsync();
                return made is null ? "none" : "scheduled";
            }
            catch (DbUpdateException)
            {
                return "refused";
            }
        }));
        Assert.Single(results, r => r == "scheduled");
        await using (var db = Pay(app))
        {
            Assert.Null(await Scheduler(db).ScheduleAsync(action, employee, Agency, Deduction, day, default));
            Assert.Equal(1, await db.DisciplinaryDeductionSchedules.CountAsync(s => s.ActionId == action));
            Assert.Equal(3, await db.DeductionRecords.CountAsync(d => d.SourceReference!.StartsWith($"DISC:{action:N}:I:")));
        }

        // A run applied the first installment; the appeal revokes: one refund of it, the two free ones gone — once.
        var appeal = Guid.NewGuid();
        await using (var db = Pay(app))
        {
            var first = await db.DeductionRecords.OrderBy(d => d.InstallmentNumber).FirstAsync(d => d.SourceReference!.StartsWith($"DISC:{action:N}:"));
            var run = new PayrollRun
            {
                PeriodStart = new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                PeriodEnd = new DateTime(2027, 3, 31, 0, 0, 0, DateTimeKind.Utc),
                RunDate = new DateTime(2027, 3, 31, 0, 0, 0, DateTimeKind.Utc),
                Status = Payroll.Domain.Enums.PayrollRunStatus.Calculated
            };
            db.PayrollRuns.Add(run);
            first.AppliedInRunId = run.Id;
            await db.SaveChangesAsync();
        }

        for (var i = 0; i < 2; i++)
        {
            await using var db = Pay(app);
            await Scheduler(db).ReviseAsync(action, appeal, null, default);
            await db.SaveChangesAsync();
        }

        await using (var db = Pay(app))
        {
            var refunds = await db.PayrollAdjustments.Where(a => a.AdjustmentReason!.Contains($"DISC:{action:N}:R:{appeal:N}")).ToListAsync();
            Assert.Equal(100_000m, Assert.Single(refunds).Amount);
            Assert.Equal(1, await db.DeductionRecords.CountAsync(d => d.SourceReference!.StartsWith($"DISC:{action:N}:")));
            Assert.Equal(DisciplinaryScheduleState.Revoked, (await db.DisciplinaryDeductionSchedules.SingleAsync(s => s.ActionId == action)).State);
        }

        // The appeal's message before the effect's: refused, so the bus delivers it again.
        await using (var db = Pay(app))
            await Assert.ThrowsAsync<InvalidOperationException>(() => Scheduler(db).ReviseAsync(Guid.NewGuid(), Guid.NewGuid(), null, default));
    }

    private static async Task<Guid> PaidAsync(string app)
    {
        var employee = Guid.NewGuid();
        await using var db = Pay(app);
        db.EmployeePayProfiles.Add(new EmployeePayProfile
        {
            EmployeeId = employee,
            BaseSalary = 1_000_000m,
            EffectiveFrom = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            IsActive = true
        });
        await db.SaveChangesAsync();
        return employee;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_decisions_at_once_stay_under_the_cap_overlapping_suspensions_are_priced_once_and_an_appeal_never_asks_more()
    {
        // Review of PLAN-76: the employee's lock, the days another suspension prices, and an appeal trimmed to the original of each kind.
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<PayrollDbContext>("pay2", o => new PayrollDbContext(o));
        using var tenant = TenantIdFlow.Enter(Agency);
        var day = new DateOnly(2027, 3, 1);
        var twenty = Deduction with { Code = "LAB-DED-20x2", Rank = 3, DeductionPercent = 20m, DeductionMonths = 2 };

        // Two decisions at once, each under the employee's lock: their installments of one month never pass 25 % of 1 000 000 together.
        var employee = await PaidAsync(app);
        await Task.WhenAll(new[] { Deduction, twenty }.Select(async effect =>
        {
            await using var db = Pay(app);
            var repository = new PayrollRepository(db);
            await using var opened = await repository.LockEmployeeDisciplineAsync(employee, default);
            Assert.NotNull(opened);
            await new DisciplinaryEffectScheduler(repository, new PayrollCalendar(new Clock()))
                .ScheduleAsync(Guid.NewGuid(), employee, Agency, effect, day, default);
            await db.SaveChangesAsync();
            await opened!.CommitAsync();
        }));
        await using (var db = Pay(app))
        {
            var byMonth = await db.DeductionRecords.Where(d => d.EmployeeId == employee && d.SourceReference!.Contains(":I:"))
                .GroupBy(d => d.DueDate).Select(g => g.Sum(d => d.Amount)).ToListAsync();
            Assert.All(byMonth, total => Assert.True(total <= 250_000m, $"{total} passes the cap."));
            Assert.Equal(2, byMonth.Count(total => total == 250_000m));
        }

        // Overlapping suspensions: ten days from 1 March, then ten from 6 March — the second prices only its days after 10 March.
        var overlapped = await PaidAsync(app);
        var first = Guid.NewGuid();
        var later = Guid.NewGuid();
        foreach (var (action, from) in new[] { (first, day), (later, day.AddDays(5)) })
        {
            await using var db = Pay(app);
            await Scheduler(db).ScheduleAsync(action, overlapped, Agency, Suspension, from, default);
            await db.SaveChangesAsync();
        }

        await using (var db = Pay(app))
        {
            int Working(DateOnly from, DateOnly to) => PayrollPeriodRules.CountWorkingDays(from, to, config: null, extraHolidays: null);
            int Days(IEnumerable<string?> reasons) => reasons.Sum(r => int.Parse(Regex.Match(r!, @"\((\d+) يوم\)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            var firstDays = Days(await db.DeductionRecords.Where(d => d.SourceReference!.StartsWith($"DISC:{first:N}:S:")).Select(d => d.Reason).ToListAsync());
            var laterDays = Days(await db.DeductionRecords.Where(d => d.SourceReference!.StartsWith($"DISC:{later:N}:S:")).Select(d => d.Reason).ToListAsync());
            Assert.Equal(Working(day, day.AddDays(9)), firstDays);
            Assert.Equal(Working(day.AddDays(10), day.AddDays(14)), laterDays);
        }

        // An appeal never asks more: 10 % × 3 (300 000) modified to 20 % × 2 with a suspension asks 300 000, and no unpaid day.
        var appealed = await PaidAsync(app);
        var decision = Guid.NewGuid();
        await using (var db = Pay(app))
        {
            await Scheduler(db).ScheduleAsync(decision, appealed, Agency, Deduction, day, default);
            await db.SaveChangesAsync();
        }

        await using (var db = Pay(app))
        {
            await Scheduler(db).ReviseAsync(decision, Guid.NewGuid(), twenty with { SuspensionDays = 10, SuspensionPayPercent = 0m }, default);
            await db.SaveChangesAsync();
        }

        await using (var db = Pay(app))
        {
            var rows = await db.DeductionRecords.Where(d => d.SourceReference!.StartsWith($"DISC:{decision:N}:")).ToListAsync();
            Assert.Equal(300_000m, rows.Sum(r => r.Amount));
            Assert.DoesNotContain(rows, r => r.SourceReference!.Contains(":S:"));
            Assert.False(await db.PayrollAdjustments.AnyAsync(a => a.AdjustmentReason!.Contains($"DISC:{decision:N}:R:")));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------ Archive

    private static ArchiveDbContext Archive(string app) => new(AppOptions<ArchiveDbContext>(app), new Msg040FixedTenant(Agency));

    private sealed record Taken(Guid EmployeeId, Guid ActionId, DisciplinaryEffectDto? Effect, DateOnly? EffectFrom) : IDisciplinaryActionTaken
    {
        public string ActionType => "Warning";
        public DateTime IssuedAt => DateTime.UtcNow;
        public string? Notes => "ملاحظة حرة لا تُنسخ";
        public Guid? ComplaintId => null;
        public Guid? CorrelationId => ActionId;
        public string SourceSystem => "Compliance";
        public int PenaltyDays => 0;
    }

    private static Task ConsumeAsync(ArchiveDbContext db, IDisciplinaryActionTaken message)
    {
        var context = new Mock<ConsumeContext<IDisciplinaryActionTaken>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return new DisciplinaryArchiveConsumer(db, ArchiveTestServices.Ingestion(db, new FakeCodeGenerationClient())).Consume(context.Object);
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_archive_item_per_decision_twice_or_at_once_with_no_free_text()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, app) = await DatabaseAsync<ArchiveDbContext>("arc1", o => new ArchiveDbContext(o));
        using var tenant = TenantIdFlow.Enter(Agency);
        var employee = Guid.NewGuid();
        var action = Guid.NewGuid();
        var warn = Deduction with { Code = "LAB-WARN", NameAr = "تنبيه", DeductionPercent = null, DeductionMonths = null };
        var message = new Taken(employee, action, warn, new DateOnly(2027, 3, 1));

        await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var db = Archive(app);
            try
            {
                await ConsumeAsync(db, message);
            }
            catch (DbUpdateException)
            {
                // The second of two at once: refused by the source's index (its redelivery finds the item).
            }
        }));
        await using (var db = Archive(app))
            await ConsumeAsync(db, message);

        await using (var check = Archive(app))
        {
            var item = Assert.Single(await check.ArchiveItems.AsNoTracking().Where(i => i.SourceId == action).ToListAsync());
            Assert.Equal(("disciplinary-decision", employee, "قرار تأديبي — تنبيه — 2027-03-01", 20), (item.SourceType, item.EmployeeId!.Value, item.Title, item.RetentionPeriodYears!.Value));
            Assert.Equal(0, await check.ArchiveItems.CountAsync(i => i.Title.Contains("ملاحظة حرة")));
            Assert.Equal(1, await check.DocumentClassifications.CountAsync(c => c.Code == ArchiveRecordClasses.InvestigationCase.Code));
        }

        // An untyped message archives nothing.
        await using (var db = Archive(app))
            await ConsumeAsync(db, new Taken(employee, Guid.NewGuid(), null, null));
        await using (var check = Archive(app))
            Assert.Equal(1, await check.ArchiveItems.CountAsync(i => i.SourceType == "disciplinary-decision"));
    }
}
