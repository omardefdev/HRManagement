using System.Security.Claims;
using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Enums;
using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using HR.Movements.Web.Controllers;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-72 (P-5) on PostgreSQL, as the application role (the fixture's <c>hrm_rls_app</c>: no superuser, no BYPASSRLS, not the
/// tables' owner, under TEN-002C's FORCE — as <c>hr_movements_app</c> runs), through the real controllers and the real guard:
/// two conflicting decisions on one employee at once cannot both pass — by the lock (and, for transfers and same-kind periods,
/// by MOV072's index and constraints as the last word); a refusal leaves no state, no history line and no outbox row; two
/// employees do not wait for each other.
/// </summary>
[Collection("PostgreSql")]
public sealed class Mov072ConflictPostgresTests(PostgreSqlFixture fixture)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_approvals_at_once_of_conflicting_transfers_for_one_employee_one_passes()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider) = await Mov072Pg.StackAsync(fixture, "transfers", new Mov072Eligibility { Delay = TimeSpan.FromMilliseconds(300) });
        await using var _ = provider;
        var employee = Guid.NewGuid();
        var first = await Mov072Pg.PendingTransferAsync(provider, employee, Today.AddDays(10));
        var second = await Mov072Pg.PendingTransferAsync(provider, employee, Today.AddDays(20));

        var answers = await Task.WhenAll(
            Mov072Pg.ApproveTransferAsync(provider, first),
            Mov072Pg.ApproveTransferAsync(provider, second));

        Assert.Equal(1, answers.Count(a => a.Error is null));
        var refused = Assert.Single(answers, a => a.Error is not null);
        Assert.Contains("للموظف نقل آخر معتمد لم يُنفّذ", refused.Error, StringComparison.Ordinal);
        Assert.Contains(MovementConflictRules.ReferenceOf(refused.Id == first ? second : first), refused.Error, StringComparison.Ordinal);

        // The database holds one open transfer; the refused one has no state, no approval line and no checklist mark.
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferRequests" WHERE "EmployeeId" = '{employee}' AND "Status" = 1 AND NOT "IsCancelled" """));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferRequests" WHERE "Id" = '{refused.Id}' AND "Status" <> 0"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferApprovals" WHERE "TransferRequestId" = '{refused.Id}'"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "MovementChecklists" WHERE "CorrelationId" = '{refused.Id}' AND "Step" = 1 AND "IsCompleted" """));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_overlapping_temporary_movements_and_a_transfer_against_a_secondment_at_once_one_passes_each_time()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider) = await Mov072Pg.StackAsync(fixture, "periods", new Mov072Eligibility { Delay = TimeSpan.FromMilliseconds(300) });
        await using var _ = provider;

        // Two kinds that no table constraint covers together: the lock and the guard are the proof.
        var employee = Guid.NewGuid();
        var secondment = await Mov072Pg.PendingSecondmentAsync(provider, employee, Today.AddDays(5), Today.AddDays(60));
        var loan = await Mov072Pg.PendingLoanAsync(provider, employee, Today.AddDays(30), Today.AddDays(90));
        var temporary = await Task.WhenAll(Mov072Pg.ApproveSecondmentAsync(provider, secondment), Mov072Pg.ApproveLoanAsync(provider, loan));
        Assert.Equal(1, temporary.Count(a => a.Error is null));
        Assert.Contains("تتداخل الفترة مع حركة مؤقتة أخرى للموظف", Assert.Single(temporary, a => a.Error is not null).Error, StringComparison.Ordinal);

        // Two secondments of one employee whose periods overlap.
        var other = Guid.NewGuid();
        var a = await Mov072Pg.PendingSecondmentAsync(provider, other, Today.AddDays(5), Today.AddDays(40));
        var b = await Mov072Pg.PendingSecondmentAsync(provider, other, Today.AddDays(40), Today.AddDays(70));
        var same = await Task.WhenAll(Mov072Pg.ApproveSecondmentAsync(provider, a), Mov072Pg.ApproveSecondmentAsync(provider, b));
        Assert.Equal(1, same.Count(x => x.Error is null));

        // A transfer effective inside a secondment's period, against that secondment.
        var third = Guid.NewGuid();
        var s = await Mov072Pg.PendingSecondmentAsync(provider, third, Today.AddDays(5), Today.AddDays(40));
        var t = await Mov072Pg.PendingTransferAsync(provider, third, Today.AddDays(20));
        var mixed = await Task.WhenAll(Mov072Pg.ApproveSecondmentAsync(provider, s), Mov072Pg.ApproveTransferAsync(provider, t));
        Assert.Equal(1, mixed.Count(x => x.Error is null));
        Assert.Contains("النقل المفتوح يقع ضمن فترة حركة مؤقتة للموظف أو قبل نهايتها", Assert.Single(mixed, x => x.Error is not null).Error, StringComparison.Ordinal);

        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""
            SELECT (SELECT count(*) FROM "SecondmentRequests" WHERE "EmployeeId" = '{employee}' AND "Status" = 1)
                 + (SELECT count(*) FROM "LoanAssignmentRequests" WHERE "EmployeeId" = '{employee}' AND "Status" = 1)
            """));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_index_and_the_constraints_refuse_a_row_written_past_the_guard()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, provider) = await Mov072Pg.StackAsync(fixture, "constraints");
        await using var __ = provider;
        var employee = Guid.NewGuid();

        // Written by the application role without the guard (as an older image or a bulk write would): the database refuses.
        await Mov072Pg.AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            db.TransferRequests.Add(Mov072Pg.Transfer(employee, ApprovalStatus.Approved, Today));
            await db.SaveChangesAsync();
            db.TransferRequests.Add(Mov072Pg.Transfer(employee, ApprovalStatus.Approved, Today.AddDays(3)));
            var violation = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.True(MovementConstraints.IsViolation(violation));
            Assert.Equal(MovementConstraints.OneOpenTransfer, ((PostgresException)violation.InnerException!).ConstraintName);
            return true;
        });

        // An executed or cancelled transfer beside an open one is allowed (the index is partial).
        await Mov072Pg.AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            db.TransferRequests.Add(Mov072Pg.Transfer(employee, ApprovalStatus.Executed, Today.AddDays(-30)));
            var cancelled = Mov072Pg.Transfer(employee, ApprovalStatus.Approved, Today);
            cancelled.IsCancelled = true;
            db.TransferRequests.Add(cancelled);
            await db.SaveChangesAsync();
            return true;
        });

        foreach (var kind in new[] { MovementKind.Secondment, MovementKind.Loan, MovementKind.Delegation })
        {
            await Mov072Pg.AsTenantAsync(provider, async sp =>
            {
                var db = sp.GetRequiredService<MovementsDbContext>();
                Mov072Pg.AddTemporary(db, kind, employee, 1, Today, Today.AddDays(30));
                Mov072Pg.AddTemporary(db, kind, employee, 3, Today.AddDays(10), Today.AddDays(20));   // closed: allowed
                Mov072Pg.AddTemporary(db, kind, employee, 1, Today.AddDays(31), Today.AddDays(60));  // touching: allowed
                await db.SaveChangesAsync();
                Mov072Pg.AddTemporary(db, kind, employee, 2, Today.AddDays(30), Today.AddDays(40)); // shares a day: refused
                var violation = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                Assert.True(MovementConstraints.IsViolation(violation), kind.ToString());
                Assert.Equal(PostgresErrorCodes.ExclusionViolation, ((PostgresException)violation.InnerException!).SqlState);
                return true;
            });
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_violation_that_reaches_the_database_is_answered_with_the_conflict_not_an_error()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider) = await Mov072Pg.StackAsync(fixture, "lastword");
        await using var _ = provider;
        var employee = Guid.NewGuid();
        var mine = await Mov072Pg.PendingTransferAsync(provider, employee, Today.AddDays(5));

        // Between the guard's check and its save, another writer that takes no lock commits an approved transfer.
        var outcome = await Mov072Pg.AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            var guard = sp.GetRequiredService<MovementConflictGuard>();
            var known = await db.TransferRequests.AsNoTracking().SingleAsync(x => x.Id == mine);
            TransferRequest? current = null;
            return await guard.ExecuteAtomicAsync(
                new MovementDecision(MovementKind.Transfer, mine, known.TenantId, employee, MovementDecisionMode.Opening),
                async ct =>
                {
                    current = await db.TransferRequests.SingleAsync(x => x.Id == mine, ct);
                    return MovementPreparation.Proceed(OpenMovement.From(current));
                },
                async ct =>
                {
                    await Pol047Pg.ExecAsync(admin, $"""
                        INSERT INTO "TransferRequests" ("Id","TenantId","EmployeeId","FromOrgUnitId","ToOrgUnitId","RequestDate","EffectiveDate","Status","IsCancelled","CreatedAt","UpdatedAt")
                        VALUES ('{Guid.NewGuid()}','{known.TenantId}','{employee}','{Guid.NewGuid()}','{Guid.NewGuid()}','{Today:yyyy-MM-dd}','{Today:yyyy-MM-dd}',1,false,now(),now());
                        """);
                    current!.Status = ApprovalStatus.Approved;
                    return null;
                });
        });

        Assert.False(outcome.Applied);
        Assert.Contains("للموظف نقل آخر معتمد لم يُنفّذ", outcome.Message, StringComparison.Ordinal);
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferRequests" WHERE "Id" = '{mine}' AND "Status" <> 0"""));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_refused_execution_leaves_no_state_no_history_line_and_no_outbox_row()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var eligibility = new Mov072Eligibility();
        var (admin, provider) = await Mov072Pg.StackAsync(fixture, "refusal", eligibility, bus: true);
        await using var _ = provider;
        var employee = Guid.NewGuid();
        var transfer = await Mov072Pg.PendingTransferAsync(provider, employee, Today);
        Assert.Null((await Mov072Pg.ApproveTransferAsync(provider, transfer)).Error);
        await Mov072Pg.CompleteGateStepsAsync(provider, MovementKind.Transfer, transfer);
        // An approved request whose regime was never snapshotted: the execution writes it first (FUN-003, SYR-008).
        await Pol047Pg.ExecAsync(admin, $"""UPDATE "TransferRequests" SET "SourceLegalRegimeId" = NULL WHERE "Id" = '{transfer}'""");
        var outboxBefore = await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "OutboxMessage" """);

        // The owner says the employee is suspended (D-72-3): the execution is refused after the regime's snapshot was written
        // inside the transaction — and that write is rolled back with the rest.
        eligibility.Answer = EmployeeMovementEligibility.NotMovable([EmployeeMovementEligibility.Suspended]);
        var refused = await Mov072Pg.ExecuteTransferAsync(provider, transfer);
        Assert.Equal(EmployeeMovementEligibility.Suspended, refused.Error);
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferRequests" WHERE "Id" = '{transfer}' AND "Status" = 1 AND "SourceLegalRegimeId" IS NULL"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "MovementExecutionRecords" WHERE "TransferRequestId" = '{transfer}'"""));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "MovementChecklists" WHERE "CorrelationId" = '{transfer}' AND "Step" = 6 AND "IsCompleted" """));
        Assert.Equal(outboxBefore, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "OutboxMessage" """));

        // The same execution once the owner answers «movable»: the state, the record and the saga's start commit together.
        eligibility.Answer = EmployeeMovementEligibility.Movable();
        Assert.Null((await Mov072Pg.ExecuteTransferAsync(provider, transfer)).Error);
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferRequests" WHERE "Id" = '{transfer}' AND "Status" = 4 AND "SourceLegalRegimeId" = 'law50'"""));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "MovementExecutionRecords" WHERE "TransferRequestId" = '{transfer}'"""));
        Assert.Equal(outboxBefore + 1, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "OutboxMessage" """));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_employees_do_not_wait_for_each_other()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (_, provider) = await Mov072Pg.StackAsync(fixture, "keys");
        await using var _ = provider;
        var held = Guid.NewGuid();
        var free = Guid.NewGuid();
        var heldTransfer = await Mov072Pg.PendingTransferAsync(provider, held, Today.AddDays(5));
        var freeTransfer = await Mov072Pg.PendingTransferAsync(provider, free, Today.AddDays(5));

        // Another decision holds the first employee's lock (its own transaction on its own connection).
        await using var holder = new NpgsqlConnection(provider.GetRequiredService<Mov072Pg.Connections>().App);
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, true), pg_advisory_xact_lock(@k)", holder, tx))
        {
            command.Parameters.AddWithValue("t", Mov072Pg.Tenant.ToString());
            command.Parameters.AddWithValue("k", MovementConflictGuard.LockKey(Mov072Pg.Tenant, held));
            await command.ExecuteNonQueryAsync();
        }

        var waiting = Mov072Pg.ApproveTransferAsync(provider, heldTransfer);
        Assert.Null((await Mov072Pg.ApproveTransferAsync(provider, freeTransfer).WaitAsync(TimeSpan.FromSeconds(30))).Error);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.False(waiting.IsCompleted, "the held employee's decision waits for the lock");

        await tx.CommitAsync();
        Assert.Null((await waiting.WaitAsync(TimeSpan.FromSeconds(30))).Error);
        Assert.NotEqual(MovementConflictGuard.LockKey(Mov072Pg.Tenant, held), MovementConflictGuard.LockKey(Mov072Pg.Tenant, free));
        Assert.NotEqual(MovementConflictGuard.LockKey(Mov072Pg.Tenant, held), MovementConflictGuard.LockKey(Guid.NewGuid(), held));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_decision_joined_to_an_owners_transaction_undoes_only_its_own_work_and_keeps_what_the_owner_staged()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (admin, provider) = await Mov072Pg.StackAsync(fixture, "joined");
        await using var _ = provider;
        var employee = Guid.NewGuid();
        var open = await Mov072Pg.PendingTransferAsync(provider, employee, Today.AddDays(3));
        Assert.Null((await Mov072Pg.ApproveTransferAsync(provider, open)).Error);
        var refused = await Mov072Pg.PendingTransferAsync(provider, employee, Today.AddDays(6));
        var raced = await Mov072Pg.PendingTransferAsync(provider, Guid.NewGuid(), Today.AddDays(6));

        // As a consumer under the bus outbox: the owner's transaction is open and it staged a row of its own before the decision.
        var notices = await Mov072Pg.AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            var guard = sp.GetRequiredService<MovementConflictGuard>();
            await using var owner = await db.Database.BeginTransactionAsync();
            db.MovementNotices.Add(new MovementNotice { Title = "owner-1", IssueDate = Today });
            var first = await guard.ExecuteAtomicAsync(
                new MovementDecision(MovementKind.Transfer, refused, Mov072Pg.Tenant, employee, MovementDecisionMode.Opening),
                async ct =>
                {
                    var current = await db.TransferRequests.SingleAsync(x => x.Id == refused, ct);
                    current.Reason = "changed by the decision";
                    return MovementPreparation.Proceed(OpenMovement.From(current));
                },
                _ => Task.FromResult<string?>(null));
            Assert.False(first.Applied);
            Assert.Contains("للموظف نقل آخر معتمد لم يُنفّذ", first.Message, StringComparison.Ordinal);

            // A violation inside the joined decision: another writer commits an open transfer for the same employee first.
            db.MovementNotices.Add(new MovementNotice { Title = "owner-2", IssueDate = Today });
            var racedEmployee = await db.TransferRequests.AsNoTracking().Where(x => x.Id == raced).Select(x => x.EmployeeId).SingleAsync();
            TransferRequest? target = null;
            var second = await guard.ExecuteAtomicAsync(
                new MovementDecision(MovementKind.Transfer, raced, Mov072Pg.Tenant, racedEmployee, MovementDecisionMode.Opening),
                async ct =>
                {
                    target = await db.TransferRequests.SingleAsync(x => x.Id == raced, ct);
                    return MovementPreparation.Proceed(OpenMovement.From(target));
                },
                async ct =>
                {
                    await Pol047Pg.ExecAsync(admin, $"""
                        INSERT INTO "TransferRequests" ("Id","TenantId","EmployeeId","FromOrgUnitId","ToOrgUnitId","RequestDate","EffectiveDate","Status","IsCancelled","CreatedAt","UpdatedAt")
                        VALUES ('{Guid.NewGuid()}','{Mov072Pg.Tenant}','{racedEmployee}','{Guid.NewGuid()}','{Guid.NewGuid()}','{Today:yyyy-MM-dd}','{Today:yyyy-MM-dd}',1,false,now(),now());
                        """);
                    target!.Status = ApprovalStatus.Approved;
                    return null;
                });
            Assert.False(second.Applied);

            await db.SaveChangesAsync();
            await owner.CommitAsync();
            return true;
        });

        Assert.True(notices);
        Assert.Equal(2L, await Pol047Pg.ScalarAsync<long>(admin, """SELECT count(*) FROM "MovementNotices" WHERE "Title" IN ('owner-1', 'owner-2')"""));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferRequests" WHERE "Id" = '{refused}' AND "Status" = 0 AND "Reason" IS DISTINCT FROM 'changed by the decision'"""));
        Assert.Equal(1L, await Pol047Pg.ScalarAsync<long>(admin, $"""SELECT count(*) FROM "TransferRequests" WHERE "Id" = '{raced}' AND "Status" = 0"""));
    }
}

/// <summary>PLAN-72: hr_movements_db migrated, hardened, and the application role with HR.Movements' interceptors and guard.</summary>
internal static class Mov072Pg
{
    public static readonly Guid Tenant = Guid.Parse("a0000072-0000-4000-8000-0000000000a1");

    internal sealed record Connections(string Admin, string App);

    public static async Task<(string Admin, ServiceProvider Provider)> StackAsync(
        PostgreSqlFixture postgres, string name, Mov072Eligibility? eligibility = null, bool bus = false)
    {
        var admin = await postgres.CreateDatabaseAsync($"mov072_{name}_{Guid.NewGuid():N}"[..40]);
        await using (var db = new MovementsDbContext(new DbContextOptionsBuilder<MovementsDbContext>()
                         .UseNpgsql(admin, n => n.MigrationsAssembly(typeof(MovementsDbContext).Assembly.GetName().Name)).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await postgres.CreateAppConnectionAsync(new NpgsqlConnectionStringBuilder(admin).Database!);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(app, """SELECT count(*) FROM pg_tables WHERE tablename = 'TransferRequests' AND tableowner = current_user"""));
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, """SELECT relforcerowsecurity FROM pg_class WHERE relname = 'TransferRequests'"""));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Database:Rls:ThrowOnMissingTenant"] = "true" }).Build());
        services.AddSingleton(new Connections(admin, app));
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
        services.AddSingleton<IEmployeeMovementEligibilityCheck>(eligibility ?? new Mov072Eligibility());
        services.AddSingleton<IOptions<MovementConflictOptions>>(Options.Create(new MovementConflictOptions()));
        services.AddScoped<MovementConflictGuard>();
        if (bus)
        {
            services.AddMassTransit(x =>
            {
                x.AddPostgresOutbox<MovementsDbContext>();
                x.UsingInMemory();
            });
        }
        else
        {
            services.AddSingleton(Mock.Of<IPublishEndpoint>());
        }

        return (admin, services.BuildServiceProvider());
    }

    public static async Task<T> AsTenantAsync<T>(ServiceProvider provider, Func<IServiceProvider, Task<T>> work)
    {
        using (TenantIdFlow.Enter(Tenant))
        {
            await using var scope = provider.CreateAsyncScope();
            return await work(scope.ServiceProvider);
        }
    }

    public static TransferRequest Transfer(Guid employee, ApprovalStatus status, DateOnly effective) => new()
    {
        EmployeeId = employee,
        FromOrgUnitId = Guid.NewGuid(),
        ToOrgUnitId = Guid.NewGuid(),
        RequestDate = Today,
        EffectiveDate = effective,
        Status = status,
        SourceLegalRegimeId = "law50",
        RequestedBy = Guid.NewGuid(),
    };

    public static void AddTemporary(MovementsDbContext db, MovementKind kind, Guid employee, int status, DateOnly start, DateOnly end)
    {
        switch (kind)
        {
            case MovementKind.Secondment:
                db.SecondmentRequests.Add(new SecondmentRequest { EmployeeId = employee, HostOrg = "x", StartDate = start, EndDate = end, Status = (SecondmentStatus)status });
                break;
            case MovementKind.Loan:
                db.LoanAssignmentRequests.Add(new LoanAssignmentRequest { EmployeeId = employee, LendingOrgUnitId = Guid.NewGuid(), BorrowingOrgUnitId = Guid.NewGuid(), StartDate = start, EndDate = end, Status = (LoanAssignmentStatus)status });
                break;
            default:
                db.DelegationRequests.Add(new DelegationRequest { EmployeeId = employee, HostOrg = "x", StartDate = start, EndDate = end, Status = (DelegationRequestStatus)status });
                break;
        }
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static Task<Guid> AddAsync<TEntity>(ServiceProvider provider, TEntity entity, MovementKind kind)
        where TEntity : HRManagement.SharedKernel.Entities.BaseEntity =>
        AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            db.Add(entity);
            foreach (var step in MovementChecklistDefaults.CreateFor(kind, entity.Id))
                db.MovementChecklists.Add(step);
            await db.SaveChangesAsync();
            return entity.Id;
        });

    public static Task<Guid> PendingTransferAsync(ServiceProvider provider, Guid employee, DateOnly effective) =>
        AddAsync(provider, Transfer(employee, ApprovalStatus.Pending, effective), MovementKind.Transfer);

    public static Task<Guid> PendingSecondmentAsync(ServiceProvider provider, Guid employee, DateOnly start, DateOnly end) =>
        AddAsync(provider, new SecondmentRequest { EmployeeId = employee, HostOrg = "x", StartDate = start, EndDate = end, RequestedBy = Guid.NewGuid() }, MovementKind.Secondment);

    public static Task<Guid> PendingLoanAsync(ServiceProvider provider, Guid employee, DateOnly start, DateOnly end) =>
        AddAsync(provider, new LoanAssignmentRequest
        {
            EmployeeId = employee,
            LendingOrgUnitId = Guid.NewGuid(),
            BorrowingOrgUnitId = Guid.NewGuid(),
            StartDate = start,
            EndDate = end,
            RequestedBy = Guid.NewGuid()
        }, MovementKind.Loan);

    public static Task CompleteGateStepsAsync(ServiceProvider provider, MovementKind kind, Guid id) =>
        AsTenantAsync(provider, async sp =>
        {
            var db = sp.GetRequiredService<MovementsDbContext>();
            foreach (var step in await db.MovementChecklists.Where(c => c.CorrelationId == id && c.MovementKind == kind
                                                                     && (c.Step == MovementChecklistStep.RequestRecorded || c.Step == MovementChecklistStep.Approved)).ToListAsync())
                MovementWorkflowRules.MarkStep(step, Guid.NewGuid(), $"test:{step.Step}");
            await db.SaveChangesAsync();
            return true;
        });

    private static T As<T>(T controller, string role) where T : Controller
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")), new Claim(ClaimTypes.Role, role)], "test"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static Task<(Guid Id, string? Error)> RunAsync<T>(
        ServiceProvider provider, Guid id, Func<IServiceProvider, T> make, string role, Func<T, Task<IActionResult>> action)
        where T : Controller =>
        AsTenantAsync(provider, async sp =>
        {
            var controller = As(make(sp), role);
            await action(controller);
            return (id, controller.TempData["Error"] as string ?? controller.TempData["Warning"] as string);
        });

    private static TransferRequestsController TransferController(IServiceProvider sp) => new(
        sp.GetRequiredService<MovementsDbContext>(), sp.GetRequiredService<IPublishEndpoint>(),
        new FakeHrCoreActiveRegimeClient(), sp.GetRequiredService<MovementConflictGuard>());

    public static Task<(Guid Id, string? Error)> ApproveTransferAsync(ServiceProvider provider, Guid id) =>
        RunAsync(provider, id, TransferController, HrManagementRoles.HrManagementApprover, c => c.Approve(id));

    public static Task<(Guid Id, string? Error)> ExecuteTransferAsync(ServiceProvider provider, Guid id) =>
        RunAsync(provider, id, TransferController, HrManagementRoles.HrMovements, c => c.Execute(id, null, null, null));

    public static Task<(Guid Id, string? Error)> ApproveSecondmentAsync(ServiceProvider provider, Guid id) =>
        RunAsync(provider, id, sp => new SecondmentRequestsController(
            sp.GetRequiredService<MovementsDbContext>(), sp.GetRequiredService<IPublishEndpoint>(), sp.GetRequiredService<MovementConflictGuard>()),
            HrManagementRoles.HrManagementApprover, c => c.Approve(id));

    public static Task<(Guid Id, string? Error)> ApproveLoanAsync(ServiceProvider provider, Guid id) =>
        RunAsync(provider, id, sp => new LoanAssignmentRequestsController(
            sp.GetRequiredService<MovementsDbContext>(), sp.GetRequiredService<IPublishEndpoint>(), sp.GetRequiredService<MovementConflictGuard>()),
            HrManagementRoles.HrManagementApprover, c => c.Approve(id));
}
