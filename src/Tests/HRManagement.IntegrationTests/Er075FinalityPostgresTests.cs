using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Services;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.TestSupport.Workflow;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-75 (P-7, P-8, P-11) on PostgreSQL as the application role (the fixture's app role: no superuser, no BYPASSRLS, not the tables'
/// owner, under TEN-002C's FORCE), with an injected clock: the window's arithmetic from the stored deadline, the finality pass twice and
/// the effect once, an appealed decision left alone, an expedited decision never published twice, a modified decision published with its
/// lighter type, and one decision per inquiry. What leaves is read in the bus outbox's table.
/// </summary>
[Collection("PostgreSql")]
public sealed class Er075FinalityPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Tenant = Guid.Parse("a0000075-0000-4000-8000-0000000000a1");
    private static readonly Guid Creator = Guid.Parse("75000000-0000-4000-8000-0000000000d1");
    private static readonly Guid Checker = Guid.Parse("75000000-0000-4000-8000-0000000000d2");
    private static readonly Guid Approver = Guid.Parse("75000000-0000-4000-8000-0000000000d3");
    private static readonly Guid Authority = Guid.Parse("75000000-0000-4000-8000-0000000000d4");
    private static readonly Guid Investigator = Guid.Parse("75000000-0000-4000-8000-0000000000d5");
    private static readonly Guid OtherAuthority = Guid.Parse("75000000-0000-4000-8000-0000000000d6");

    /// <summary>A clock the test moves: 09:00 in Damascus (06:00 UTC) of the day it is set to.</summary>
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 3, 1, 6, 0, 0, TimeSpan.Zero);

        public DateOnly Day => DateOnly.FromDateTime(Now.UtcDateTime.AddHours(3));

        public void SetDay(DateOnly day) => Now = new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private async Task<(string Admin, ServiceProvider Provider, Clock Clock)> StackAsync(string name)
    {
        var admin = await fixture.CreateDatabaseAsync($"er075_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = new ComplianceDbContext(new DbContextOptionsBuilder<ComplianceDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        foreach (var table in new[] { "DisciplinaryInquiries", "DisciplinaryAppeals", "DisciplinaryActions" })
            Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, $"SELECT relforcerowsecurity FROM pg_class WHERE relname = '{table}'"), table);

        var clock = new Clock();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Database:Rls:ThrowOnMissingTenant"] = "true" }).Build());
        services.AddHttpContextAccessor();
        services.AddTenantContext();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<ComplianceDbContext>((sp, o) => o
            .UseNpgsql(app)
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantIdStampInterceptor>(),
                sp.GetRequiredService<NpgsqlTenantSessionInterceptor>()));
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<ComplianceDbContext>());
        services.AddMassTransit(x =>
        {
            x.AddPostgresOutbox<ComplianceDbContext>();
            x.UsingInMemory();
        });
        services.AddSingleton<TimeProvider>(clock);
        services.Configure<DisciplineOptions>(_ => { });
        services.AddSingleton(Mock.Of<IFileReferenceClient>());
        services.AddSingleton<IWorkflowApprovalClient>(new FakeWorkflowApprovalClient());
        services.AddScoped<DisciplinaryApprovalService>();
        // PLAN-76 (P-13): the approval service resolves a decision's sanction at its submission.
        services.AddDisciplinarySanctions();
        services.AddScoped<DisciplinaryDecisionService>();
        return (admin, services.BuildServiceProvider(), clock);
    }

    private static async Task<T> AsTenantAsync<T>(ServiceProvider provider, Func<IServiceProvider, Task<T>> work)
    {
        using (TenantIdFlow.Enter(Tenant))
        {
            await using var scope = provider.CreateAsyncScope();
            return await work(scope.ServiceProvider);
        }
    }

    /// <summary>A closed inquiry and a decision on it, pending in the engine.</summary>
    private static Task<Guid> PendingAsync(ServiceProvider provider, ActionType type, bool expedited = false) =>
        AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<ComplianceDbContext>();
            var employee = Guid.NewGuid();
            var inquiry = new DisciplinaryInquiry
            {
                TenantId = Tenant,
                EmployeeId = employee,
                Subject = "تحقيق",
                InvestigatorEmployeeId = Guid.NewGuid(),
                AssignedAt = DateTime.UtcNow,
                Status = DisciplinaryInquiryStatus.Closed,
                Hearing = InquiryHearing.Heard,
                RecordFileId = Guid.NewGuid(),
                Conclusion = "ثبتت المخالفة",
                ClosedBy = Investigator,
                ClosedAt = DateTime.UtcNow
            };
            db.DisciplinaryInquiries.Add(inquiry);
            var action = new DisciplinaryAction
            {
                TenantId = Tenant,
                EmployeeId = employee,
                InquiryId = inquiry.Id,
                ActionType = type,
                IssuedAt = DateTime.UtcNow,
                CreatedBy = Creator,
                ApprovalStatus = DisciplinaryApprovalStatus.PendingApproval,
                WorkflowInstanceId = Guid.NewGuid(),
                SubmissionNo = 1,
                SubmittedBy = Creator,
                SubmittedAt = DateTime.UtcNow,
                ExpeditedExecution = expedited,
                ExpeditedReason = expedited ? "خطر على سلامة العمل" : null
            };
            db.DisciplinaryActions.Add(action);
            await db.SaveChangesAsync();
            return action.Id;
        });

    private static Task<bool> ApproveAsync(ServiceProvider provider, Guid id, Clock clock) =>
        AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<ComplianceDbContext>();
            var action = await db.DisciplinaryActions.AsNoTracking().SingleAsync(a => a.Id == id);
            await sp.GetRequiredService<DisciplinaryApprovalService>().ApplyOutcomeAsync(FakeWorkflowApprovalClient.Outcome(
                "DisciplinaryAction", id, action.WorkflowInstanceId!.Value, WorkflowApprovalOutcomes.Approved, Tenant, Authority,
                decisions:
                [
                    new(1, "compliance", Checker, "Approved", clock.Now.UtcDateTime),
                    new(2, "hr-management-approver", Approver, "Approved", clock.Now.UtcDateTime),
                    new(3, "er-decision-authority", Authority, "Approved", clock.Now.UtcDateTime)
                ]));
            return true;
        });

    private static Task<DisciplinaryDecisionResult> NotifyAsync(ServiceProvider provider, Guid id, DateOnly on) =>
        AsTenantAsync(provider, async sp =>
        {
            var action = await sp.GetRequiredService<ComplianceDbContext>().DisciplinaryActions.SingleAsync(a => a.Id == id);
            return await sp.GetRequiredService<DisciplinaryDecisionService>().NotifyAsync(action,
                new DisciplinaryNotificationRequest(on, DisciplinaryNotificationMethod.InPerson, false, null, null, Guid.NewGuid()), Creator);
        });

    private static Task<int> FinalityPassAsync(ServiceProvider provider) =>
        AsTenantAsync(provider, sp => sp.GetRequiredService<DisciplinaryDecisionService>().RunFinalityAsync());

    private static Task<DisciplinaryAction> ReadAsync(ServiceProvider provider, Guid id) =>
        AsTenantAsync(provider, sp => sp.GetRequiredService<ComplianceDbContext>().DisciplinaryActions.AsNoTracking().SingleAsync(a => a.Id == id));

    private static Task<long> StagedAsync<TMessage>(string admin, Guid id) =>
        Pol047Pg.ScalarAsync<long>(admin, $"""
            SELECT count(*) FROM "OutboxMessage" WHERE "MessageType" LIKE '%{typeof(TMessage).Name}%' AND "Body" LIKE '%{id:D}%'
            """);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_window_ends_on_its_stored_deadline_and_two_passes_publish_the_effect_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider, clock) = await StackAsync("window");
        await using var _ = provider;
        var id = await PendingAsync(provider, ActionType.Suspension);

        await ApproveAsync(provider, id, clock);
        Assert.Equal(DisciplinaryDecisionState.AwaitingNotification, (await ReadAsync(provider, id)).DecisionState);
        Assert.Equal(0L, await StagedAsync<IDisciplinaryActionTaken>(admin, id));

        var notified = clock.Day;
        Assert.True((await NotifyAsync(provider, id, notified)).Success);
        var deadline = (await ReadAsync(provider, id)).AppealDeadline!.Value;
        Assert.Equal(notified.AddDays(15), deadline);

        // The window's last day: nothing moves.
        clock.SetDay(deadline);
        Assert.Equal(0, await FinalityPassAsync(provider));
        Assert.Equal(DisciplinaryDecisionState.Notified, (await ReadAsync(provider, id)).DecisionState);

        // The day after: final, and the effect once — a second and a third pass publish nothing.
        clock.SetDay(deadline.AddDays(1));
        Assert.Equal(1, await FinalityPassAsync(provider));
        Assert.Equal(0, await FinalityPassAsync(provider));
        Assert.Equal(0, await FinalityPassAsync(provider));
        var final = await ReadAsync(provider, id);
        Assert.Equal(DisciplinaryDecisionState.Final, final.DecisionState);
        Assert.NotNull(final.OutcomePublishedAt);
        Assert.Equal(1L, await StagedAsync<IDisciplinaryActionTaken>(admin, id));
    }

    /// <summary>Review: one pass with two due decisions stages both effects, each once (the outbox in one scope, the tracker cleared between).</summary>
    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_pass_makes_two_due_decisions_final_and_stages_each_effect_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider, clock) = await StackAsync("two");
        await using var _ = provider;
        var first = await PendingAsync(provider, ActionType.Warning);
        var second = await PendingAsync(provider, ActionType.Suspension);
        await ApproveAsync(provider, first, clock);
        await ApproveAsync(provider, second, clock);
        Assert.True((await NotifyAsync(provider, first, clock.Day)).Success);
        Assert.True((await NotifyAsync(provider, second, clock.Day)).Success);

        clock.SetDay(clock.Day.AddDays(16));
        Assert.Equal(2, await FinalityPassAsync(provider));
        Assert.Equal(0, await FinalityPassAsync(provider));
        foreach (var id in new[] { first, second })
        {
            Assert.Equal(DisciplinaryDecisionState.Final, (await ReadAsync(provider, id)).DecisionState);
            Assert.Equal(1L, await StagedAsync<IDisciplinaryActionTaken>(admin, id));
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_appeal_on_the_last_day_leaves_the_decision_to_its_authority_and_a_revocation_publishes_no_effect()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider, clock) = await StackAsync("appeal");
        await using var _ = provider;
        var id = await PendingAsync(provider, ActionType.Warning);
        await ApproveAsync(provider, id, clock);
        Assert.True((await NotifyAsync(provider, id, clock.Day)).Success);
        var deadline = (await ReadAsync(provider, id)).AppealDeadline!.Value;

        clock.SetDay(deadline);
        var recorded = await AsTenantAsync(provider, async sp =>
        {
            var action = await sp.GetRequiredService<ComplianceDbContext>().DisciplinaryActions.SingleAsync(a => a.Id == id);
            return await sp.GetRequiredService<DisciplinaryDecisionService>().RecordAppealAsync(action,
                new DisciplinaryAppealRequest(AppealAppellant.Employee, null, null, "لم تُسمع أقوال الشاهد"), Creator);
        });
        Assert.True(recorded.Success, recorded.Error);

        clock.SetDay(deadline.AddDays(5));
        Assert.Equal(0, await FinalityPassAsync(provider));
        Assert.Equal(DisciplinaryDecisionState.Appealed, (await ReadAsync(provider, id)).DecisionState);

        // An approver of the request is refused; another authority revokes it.
        var refused = await AsTenantAsync(provider, sp => sp.GetRequiredService<DisciplinaryDecisionService>()
            .DecideAppealAsync(id, new DisciplinaryAppealDecisionRequest(AppealOutcome.Revoked, null, "تعليل"), Authority));
        Assert.Equal(Compliance.Domain.Services.DisciplinaryDecisionRules.ParticipantMessage, refused.Error);
        var revoked = await AsTenantAsync(provider, sp => sp.GetRequiredService<DisciplinaryDecisionService>()
            .DecideAppealAsync(id, new DisciplinaryAppealDecisionRequest(AppealOutcome.Revoked, null, "تعليل"), OtherAuthority));
        Assert.True(revoked.Success, revoked.Error);

        Assert.Equal(DisciplinaryDecisionState.Annulled, (await ReadAsync(provider, id)).DecisionState);
        Assert.Equal(0L, await StagedAsync<IDisciplinaryActionTaken>(admin, id));
        Assert.Equal(1L, await StagedAsync<IDisciplinaryAppealDecided>(admin, id));
        Assert.Equal(0, await FinalityPassAsync(provider));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task An_expedited_decision_is_published_at_its_approval_and_never_again()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider, clock) = await StackAsync("expedited");
        await using var _ = provider;
        var id = await PendingAsync(provider, ActionType.Suspension, expedited: true);

        await ApproveAsync(provider, id, clock);
        await ApproveAsync(provider, id, clock);
        Assert.Equal(1L, await StagedAsync<IDisciplinaryActionTaken>(admin, id));

        Assert.True((await NotifyAsync(provider, id, clock.Day)).Success);
        clock.SetDay((await ReadAsync(provider, id)).AppealDeadline!.Value.AddDays(1));
        Assert.Equal(1, await FinalityPassAsync(provider));
        Assert.Equal(DisciplinaryDecisionState.Final, (await ReadAsync(provider, id)).DecisionState);
        Assert.Equal(1L, await StagedAsync<IDisciplinaryActionTaken>(admin, id));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_modified_decision_publishes_its_lighter_type_once()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider, clock) = await StackAsync("modified");
        await using var _ = provider;
        var id = await PendingAsync(provider, ActionType.Dismissal);
        await ApproveAsync(provider, id, clock);
        Assert.True((await NotifyAsync(provider, id, clock.Day)).Success);
        var appealed = await AsTenantAsync(provider, async sp =>
        {
            var action = await sp.GetRequiredService<ComplianceDbContext>().DisciplinaryActions.SingleAsync(a => a.Id == id);
            return await sp.GetRequiredService<DisciplinaryDecisionService>().RecordAppealAsync(action,
                new DisciplinaryAppealRequest(AppealAppellant.Employee, null, null, "الجزاء لا يتناسب مع المخالفة"), Creator);
        });
        Assert.True(appealed.Success, appealed.Error);

        var heavier = await AsTenantAsync(provider, sp => sp.GetRequiredService<DisciplinaryDecisionService>()
            .DecideAppealAsync(id, new DisciplinaryAppealDecisionRequest(AppealOutcome.Modified, ActionType.Other, "تعليل"), OtherAuthority));
        Assert.False(heavier.Success);
        var modified = await AsTenantAsync(provider, sp => sp.GetRequiredService<DisciplinaryDecisionService>()
            .DecideAppealAsync(id, new DisciplinaryAppealDecisionRequest(AppealOutcome.Modified, ActionType.Suspension, "تعليل"), OtherAuthority));
        Assert.True(modified.Success, modified.Error);

        var final = await ReadAsync(provider, id);
        Assert.Equal((DisciplinaryDecisionState.Final, (ActionType?)ActionType.Suspension), (final.DecisionState, final.EffectiveActionType));
        Assert.Equal(1L, await StagedAsync<IDisciplinaryActionTaken>(admin, id));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""
            SELECT count(*) FROM "OutboxMessage" WHERE "MessageType" LIKE '%IDisciplinaryActionTaken%' AND "Body" LIKE '%{id:D}%' AND "Body" LIKE '%Suspension%'
            """));
        Assert.Equal(0, await FinalityPassAsync(provider));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task One_inquiry_backs_one_decision_in_the_database()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, provider, _) = await StackAsync("inquiry");
        await using var __ = provider;
        var first = await PendingAsync(provider, ActionType.Warning);

        var violation = await Assert.ThrowsAnyAsync<DbUpdateException>(() => AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<ComplianceDbContext>();
            var taken = await db.DisciplinaryActions.AsNoTracking().SingleAsync(a => a.Id == first);
            db.DisciplinaryActions.Add(new DisciplinaryAction
            {
                TenantId = Tenant,
                EmployeeId = taken.EmployeeId,
                InquiryId = taken.InquiryId,
                ActionType = ActionType.Warning,
                IssuedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            return true;
        }));
        Assert.Contains("IX_DisciplinaryActions_InquiryId", violation.ToString(), StringComparison.Ordinal);
    }
}
