using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74 (P-6, D-74-2) on PostgreSQL as <c>hr_core_app</c> on a migrated database, row security forced: a promotion's hold of a funded
/// position — the nearest free position of the grade in the employee's unit or above it, one hold per position and per request under the
/// unique indexes, two holds of the last position at once, the release (and a release before the hold), a requisition against a held
/// position and a hold against a requisitioned one, and a redelivered command. Each call runs in its own transaction, as a consumer does.
/// </summary>
[Collection("PostgreSql")]
public sealed class Mov074PositionHoldPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly Guid Tenant = Guid.Parse("a0000074-0000-4000-8000-0000000000e1");
    private static readonly DateOnly OnDate = new(DateTime.UtcNow.Year, 6, 1);

    private sealed record Lab(string Admin, string App, Guid Employee, Guid Unit, Guid Parent, Guid Root, Guid Sibling);

    private static HRCoreDbContext Db(string connection)
    {
        var tenant = new Msg040FixedTenant(Tenant);
        return new HRCoreDbContext(
            new DbContextOptionsBuilder<HRCoreDbContext>()
                .UseNpgsql(connection)
                .AddInterceptors(new TenantIdStampInterceptor(tenant), new NpgsqlTenantSessionInterceptor(tenant))
                .Options,
            tenant);
    }

    private async Task<Lab> LabAsync(string name)
    {
        var dbName = $"mov074h_{name}_{Guid.NewGuid():N}"[..40];
        var admin = await fixture.CreateDatabaseAsync(dbName);
        await using (var db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseNpgsql(admin).Options))
            await db.Database.MigrateAsync();
        var script = await global::System.IO.File.ReadAllTextAsync(Path.Combine(HRManagement.TestSupport.RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        await Pol047Pg.ExecAsync(admin, script.Replace(@"\set ON_ERROR_STOP on", string.Empty, StringComparison.Ordinal));
        var app = await fixture.CreateAppConnectionAsync(dbName);
        Assert.False(await Pol047Pg.ScalarAsync<bool>(app, "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user"));
        Assert.True(await Pol047Pg.ScalarAsync<bool>(admin, """SELECT relforcerowsecurity FROM pg_class WHERE relname = 'PromotionPositionHolds'"""));

        await using var seed = Db(app);
        var root = new OrgUnit { Code = "ROOT74", NameAr = "الوزارة", NameEn = "Root" };
        var parent = new OrgUnit { Code = "PARENT74", NameAr = "المديرية", NameEn = "Parent", ParentId = root.Id };
        var unit = new OrgUnit { Code = "UNIT74", NameAr = "الدائرة", NameEn = "Unit", ParentId = parent.Id };
        var sibling = new OrgUnit { Code = "SIB74", NameAr = "دائرة أخرى", NameEn = "Sibling", ParentId = parent.Id };
        seed.OrgUnits.AddRange(root, parent, unit, sibling);
        var employee = new Employee
        {
            NationalId = Guid.NewGuid().ToString("N")[..11],
            FirstName = "مرفَّع",
            LastName = "اختبار",
            FullName = "مرفَّع اختبار",
            CurrentStatus = EmploymentStatus.Active,
            PrimaryOrgUnitId = unit.Id,
        };
        seed.Employees.Add(employee);
        await seed.SaveChangesAsync();
        return new Lab(admin, app, employee.Id, unit.Id, parent.Id, root.Id, sibling.Id);
    }

    private static async Task<Guid> PositionAsync(Lab lab, string code, Guid unit, string grade = "G4", int? year = null)
    {
        await using var db = Db(lab.App);
        var position = new FundedPosition
        {
            PositionCode = code,
            GradeCode = grade,
            BudgetYear = year ?? OnDate.Year,
            Status = FundedPositionStatus.Vacant,
            OrgUnitId = unit,
        };
        db.FundedPositions.Add(position);
        await db.SaveChangesAsync();
        return position.Id;
    }

    /// <summary>One command in its own transaction, as the consumer outbox runs it.</summary>
    private static async Task<T> InTransactionAsync<T>(Lab lab, Func<HRCoreDbContext, Task<T>> work)
    {
        await using var db = Db(lab.App);
        await using var tx = await db.Database.BeginTransactionAsync();
        var result = await work(db);
        await tx.CommitAsync();
        return result;
    }

    private static Task<PromotionHoldOutcome> HoldAsync(Lab lab, Guid request, string grade = "G4") =>
        InTransactionAsync(lab, db => new PromotionPositionHoldService(db, new PromotionPositionFinder(db)).HoldAsync(request, lab.Employee, grade, OnDate, CancellationToken.None));

    private static Task<bool> ReleaseAsync(Lab lab, Guid request) =>
        InTransactionAsync(lab, db => new PromotionPositionHoldService(db, new PromotionPositionFinder(db)).ReleaseAsync(request, lab.Employee, "إلغاء", CancellationToken.None));

    private static Task<string> HoldsAsync(Lab lab) =>
        Pol047Pg.ScalarAsync<string>(lab.Admin,
            """SELECT coalesce(string_agg(coalesce("PositionCode", '-') || ':' || "State", ',' ORDER BY coalesce("PositionCode", '-'), "State"), 'none') FROM "PromotionPositionHolds" """);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task The_nearest_free_position_of_the_grade_is_held_once_and_a_redelivery_answers_the_same()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var lab = await LabAsync("nearest");
        await PositionAsync(lab, "R-01", lab.Root);
        await PositionAsync(lab, "P-02", lab.Parent);
        await PositionAsync(lab, "P-01", lab.Parent);
        await PositionAsync(lab, "S-01", lab.Sibling);
        await PositionAsync(lab, "U-G5", lab.Unit, grade: "G5");
        await PositionAsync(lab, "U-NEXT", lab.Unit, year: OnDate.Year + 1);
        var request = Guid.NewGuid();

        var first = await HoldAsync(lab, request);
        var again = await HoldAsync(lab, request);

        // The unit has no G4 of the year; its parent is the nearest, and by code P-01; a sibling's position is never taken.
        Assert.Equal((true, "P-01"), (first.Held, first.PositionCode));
        Assert.Equal((true, first.PositionId), (again.Held, again.PositionId));
        Assert.Equal("P-01:Held", await HoldsAsync(lab));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_holds_of_the_last_position_at_once_hold_it_once_and_the_other_is_refused()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var lab = await LabAsync("race");
        await PositionAsync(lab, "LAST-01", lab.Unit);
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());

        async Task<PromotionHoldOutcome> WithRetryAsync(Guid request)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return await HoldAsync(lab, request);
                }
                catch (DbUpdateConcurrencyException) when (attempt < 3)
                {
                    // The bus retries the command: the next attempt sees the committed hold.
                }
            }
        }

        var outcomes = await Task.WhenAll(WithRetryAsync(a), WithRetryAsync(b));

        Assert.Single(outcomes, o => o.Held);
        Assert.Equal(PromotionPositionHoldService.NoVacancyLeft, Assert.Single(outcomes, o => !o.Held).Refusal);
        Assert.Equal("LAST-01:Held", await HoldsAsync(lab));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_release_frees_the_position_and_a_release_before_the_hold_leaves_nothing_to_hold()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var lab = await LabAsync("release");
        await PositionAsync(lab, "REL-01", lab.Unit);
        var (held, late) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.True((await HoldAsync(lab, held)).Held);
        Assert.True(await ReleaseAsync(lab, held));
        Assert.False(await ReleaseAsync(lab, held));

        // The cancellation's release overtook the approval's hold: nothing is held for that request, ever.
        Assert.False(await ReleaseAsync(lab, late));
        var overtaken = await HoldAsync(lab, late);
        Assert.Equal((false, PromotionPositionHoldService.AlreadyReleased), (overtaken.Held, overtaken.Refusal));

        // Released, the position is free again for another promotion.
        var again = await HoldAsync(lab, Guid.NewGuid());
        Assert.Equal((true, "REL-01"), (again.Held, again.PositionCode));
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_held_position_cannot_be_requisitioned_and_a_requisitioned_one_cannot_be_held()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var lab = await LabAsync("requisition");
        var heldPosition = await PositionAsync(lab, "HOLD-01", lab.Unit);
        Assert.True((await HoldAsync(lab, Guid.NewGuid())).Held);

        // A requisition on the held position: refused by the one definition, and under the position's lock at the save.
        await using (var db = Db(lab.App))
        {
            var position = await db.FundedPositions.FirstAsync(p => p.Id == heldPosition);
            Assert.False(await FreePositions.IsFreeAsync(db, position, null, CancellationToken.None));
            Assert.Equal(FundedPositionAvailability.HeldForPromotion,
                new RecruitmentRequisitionService(new EstablishmentService()).ValidateCreate(position, false, await FreePositions.IsHeldAsync(db, heldPosition, CancellationToken.None)));
            db.RecruitmentRequisitions.Add(new RecruitmentRequisition { RequisitionNumber = "RQ-74-1", FundedPositionId = heldPosition, JobTitle = "شاغر" });
            Assert.Equal(FundedPositionAvailability.HeldForPromotion, await FreePositions.SaveRequisitionAsync(db, heldPosition, CancellationToken.None));
        }

        Assert.Equal(0L, await Pol047Pg.ScalarAsync<long>(lab.Admin, """SELECT count(*) FROM "RecruitmentRequisitions" """));

        // A requisitioned position is not held: the second request finds nothing free.
        var requisitioned = await PositionAsync(lab, "REQ-01", lab.Unit);
        await using (var db = Db(lab.App))
        {
            db.RecruitmentRequisitions.Add(new RecruitmentRequisition { RequisitionNumber = "RQ-74-2", FundedPositionId = requisitioned, JobTitle = "شاغر", Status = RequisitionStatus.Approved });
            Assert.Null(await FreePositions.SaveRequisitionAsync(db, requisitioned, CancellationToken.None));
        }

        var refused = await HoldAsync(lab, Guid.NewGuid());
        Assert.Equal((false, PromotionPositionHoldService.NoVacancyLeft), (refused.Held, refused.Refusal));
        Assert.Equal("HOLD-01:Held", await HoldsAsync(lab));
    }
}
