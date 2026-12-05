using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Core.Infrastructure.Services.Separation;
using HRManagement.SharedKernel.Enums;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-63 (§1, P-4, P-7 rule 1): HR.Core's separation party. Its execution checks the status can change first (a refusal is a business
/// failure, the party faults), vacates the position the employee occupies with a <c>Vacated</c> version carrying the decision's number,
/// and keeps one <see cref="SeparationEffect"/> per separation (a second delivery changes nothing). Its compensation gives back only that
/// position — never a position, or a version, the separation did not touch — and refuses when someone else holds it or a vacancy
/// requisition is open on it.
/// </summary>
public sealed class Sep063HrCoreCompensateTests
{
    private const string Decision = "DEC-SEP-2026-00007";

    private sealed class Rig : IDisposable
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public Rig()
        {
            _connection.Open();
            Db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseSqlite(_connection).Options);
            Db.Database.EnsureCreated();
            Versions = new FundedPositionVersionService(Db);
            Effects = new SeparationHrCoreEffectsService(Db, new EstablishmentService(), Versions);
            Org = new OrgUnit { Code = "OU-SEP63", NameAr = "وحدة", NameEn = "Unit" };
            Db.OrgUnits.Add(Org);
            Db.SaveChanges();
        }

        public HRCoreDbContext Db { get; }
        public FundedPositionVersionService Versions { get; }
        public SeparationHrCoreEffectsService Effects { get; }
        public OrgUnit Org { get; }

        public Employee Employee(EmploymentStatus status = EmploymentStatus.Active)
        {
            var employee = new Employee
            {
                NationalId = Guid.NewGuid().ToString("N")[..11],
                FirstName = "موظف",
                LastName = "مغادر",
                FullName = "موظف مغادر",
                CurrentStatus = status,
                PrimaryOrgUnitId = Org.Id
            };
            Db.Employees.Add(employee);
            Db.SaveChanges();
            return employee;
        }

        public async Task<FundedPosition> PositionAsync(Guid? occupant, string code)
        {
            var position = new FundedPosition
            {
                PositionCode = code,
                GradeCode = "G5",
                BudgetYear = 2026,
                Status = occupant is null ? FundedPositionStatus.Vacant : FundedPositionStatus.Occupied,
                OccupantEmployeeId = occupant,
                OrgUnitId = Org.Id
            };
            Db.FundedPositions.Add(position);
            await Db.SaveChangesAsync();
            await Versions.AppendFromPositionAsync(position, EstablishmentOperationType.Occupied, DateTime.UtcNow.AddDays(-30));
            return position;
        }

        public Task<string> ExecuteAsync(Guid separation, Employee employee, string type = "Termination") =>
            Effects.ExecuteAsync(separation, employee.Id, type, DateTime.UtcNow.Date, Decision, CancellationToken.None);

        public Task<string> CompensateAsync(Guid separation, Employee employee) =>
            Effects.CompensateAsync(separation, employee.Id, CancellationToken.None);

        public async Task<FundedPosition> ReadAsync(Guid id)
        {
            Db.ChangeTracker.Clear();
            return await Db.FundedPositions.AsNoTracking().SingleAsync(p => p.Id == id);
        }

        public void Dispose()
        {
            Db.Dispose();
            _connection.Dispose();
        }
    }

    [Fact]
    public async Task The_execution_vacates_the_position_with_the_decisions_number_and_keeps_its_effect_once()
    {
        using var rig = new Rig();
        var employee = rig.Employee();
        var position = await rig.PositionAsync(employee.Id, "POS-A");
        var separation = Guid.NewGuid();

        Assert.Equal(SeparationHrCoreEffectsService.VacatedEvidence(position.Id), await rig.ExecuteAsync(separation, employee));
        // A second delivery of the same command: nothing more.
        Assert.Equal(SeparationHrCoreEffectsService.VacatedEvidence(position.Id), await rig.ExecuteAsync(separation, employee));

        var read = await rig.ReadAsync(position.Id);
        Assert.Equal((FundedPositionStatus.Vacant, (Guid?)null), (read.Status, read.OccupantEmployeeId));
        var vacated = await rig.Db.FundedPositionVersions.AsNoTracking()
            .Where(v => v.FundedPositionId == position.Id && v.OperationType == EstablishmentOperationType.Vacated).ToListAsync();
        Assert.Equal(Decision, Assert.Single(vacated).DecisionReference);
        var effect = await rig.Db.SeparationEffects.AsNoTracking().SingleAsync();
        Assert.Equal((separation, position.Id, EmploymentStatus.Active), (effect.SeparationRecordId, effect.VacatedPositionId!.Value, effect.PreviousEmploymentStatus));
        Assert.True(RequisitionWorkflowRules.CanCreate(read));
    }

    [Fact]
    public async Task An_employee_without_a_position_is_acknowledged_with_no_position()
    {
        using var rig = new Rig();
        var employee = rig.Employee();
        Assert.Equal(SeparationHrCoreEffectsService.NoPositionEvidence, await rig.ExecuteAsync(Guid.NewGuid(), employee));
        Assert.Equal("hrcore:compensate-noop", await rig.CompensateAsync((await rig.Db.SeparationEffects.SingleAsync()).SeparationRecordId, employee));
    }

    [Theory]
    [InlineData(EmploymentStatus.Retired, "Termination")]
    [InlineData(EmploymentStatus.Deceased, "Resignation")]
    [InlineData(EmploymentStatus.Terminated, "Death")]
    public async Task A_status_that_cannot_change_is_refused_before_anything_is_done(EmploymentStatus status, string type)
    {
        using var rig = new Rig();
        var employee = rig.Employee(status);
        var position = await rig.PositionAsync(employee.Id, "POS-R");
        var refused = await Assert.ThrowsAsync<SeparationEffectException>(() => rig.ExecuteAsync(Guid.NewGuid(), employee, type));
        Assert.Equal(SeparationHrCoreEffectsService.TransitionRefusedMessage(status, EmploymentStatusRules.MapSeparationType(type)), refused.Message);
        Assert.Equal(FundedPositionStatus.Occupied, (await rig.ReadAsync(position.Id)).Status);
        Assert.Empty(await rig.Db.SeparationEffects.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task The_compensation_occupies_only_the_position_it_vacated_and_leaves_history_it_did_not_write()
    {
        using var rig = new Rig();
        var employee = rig.Employee();
        var position = await rig.PositionAsync(employee.Id, "POS-B");
        // Planted history: an older position the employee left long ago (vacated by someone else's act), and its versions.
        var older = await rig.PositionAsync(null, "POS-OLD");
        await rig.Versions.AppendFromPositionAsync(older, EstablishmentOperationType.Vacated, DateTime.UtcNow.AddDays(-10), decisionReference: "DEC-OLD");
        var olderVersions = await rig.Db.FundedPositionVersions.AsNoTracking().CountAsync(v => v.FundedPositionId == older.Id);
        var separation = Guid.NewGuid();
        await rig.ExecuteAsync(separation, employee);

        Assert.Equal($"hrcore:reoccupied:{position.Id:D}", await rig.CompensateAsync(separation, employee));
        Assert.Equal($"hrcore:reoccupied:{position.Id:D}", await rig.CompensateAsync(separation, employee));

        var read = await rig.ReadAsync(position.Id);
        Assert.Equal((FundedPositionStatus.Occupied, (Guid?)employee.Id), (read.Status, read.OccupantEmployeeId));
        var occupied = await rig.Db.FundedPositionVersions.AsNoTracking()
            .Where(v => v.FundedPositionId == position.Id && v.ValidTo == null).SingleAsync();
        Assert.Equal((EstablishmentOperationType.Occupied, $"{SeparationHrCoreEffectsService.CompensationReason}: {Decision}"),
            (occupied.OperationType, occupied.DecisionReference!));
        var olderRead = await rig.ReadAsync(older.Id);
        Assert.Equal((FundedPositionStatus.Vacant, (Guid?)null), (olderRead.Status, olderRead.OccupantEmployeeId));
        Assert.Equal(olderVersions, await rig.Db.FundedPositionVersions.AsNoTracking().CountAsync(v => v.FundedPositionId == older.Id));
        Assert.NotNull((await rig.Db.SeparationEffects.AsNoTracking().SingleAsync()).CompensatedAt);
    }

    [Fact]
    public async Task A_position_given_to_someone_else_is_never_written_over()
    {
        using var rig = new Rig();
        var employee = rig.Employee();
        var other = rig.Employee();
        var position = await rig.PositionAsync(employee.Id, "POS-C");
        var separation = Guid.NewGuid();
        await rig.ExecuteAsync(separation, employee);
        var tracked = await rig.Db.FundedPositions.SingleAsync(p => p.Id == position.Id);
        new EstablishmentService().AssignEmployee(tracked, other.Id);
        await rig.Db.SaveChangesAsync();

        var refused = await Assert.ThrowsAsync<SeparationEffectException>(() => rig.CompensateAsync(separation, employee));
        Assert.Equal(SeparationHrCoreEffectsService.PositionTakenMessage, refused.Message);
        Assert.Equal(other.Id, (await rig.ReadAsync(position.Id)).OccupantEmployeeId);
        Assert.Null((await rig.Db.SeparationEffects.AsNoTracking().SingleAsync()).CompensatedAt);
    }

    [Theory]
    [InlineData(RequisitionStatus.Draft, true)]
    [InlineData(RequisitionStatus.Published, true)]
    [InlineData(RequisitionStatus.Cancelled, false)]
    public async Task A_vacancy_requisition_open_on_the_position_stops_the_compensation(RequisitionStatus status, bool blocks)
    {
        using var rig = new Rig();
        var employee = rig.Employee();
        var position = await rig.PositionAsync(employee.Id, "POS-D");
        var separation = Guid.NewGuid();
        await rig.ExecuteAsync(separation, employee);
        rig.Db.RecruitmentRequisitions.Add(new RecruitmentRequisition
        {
            RequisitionNumber = $"REQ-{Guid.NewGuid():N}"[..20],
            JobTitle = "شاغر بديل",
            FundedPositionId = position.Id,
            Status = status
        });
        await rig.Db.SaveChangesAsync();

        if (blocks)
        {
            var refused = await Assert.ThrowsAsync<SeparationEffectException>(() => rig.CompensateAsync(separation, employee));
            Assert.Equal(SeparationHrCoreEffectsService.PositionTakenMessage, refused.Message);
            Assert.Equal(FundedPositionStatus.Vacant, (await rig.ReadAsync(position.Id)).Status);
        }
        else
        {
            await rig.CompensateAsync(separation, employee);
            Assert.Equal(employee.Id, (await rig.ReadAsync(position.Id)).OccupantEmployeeId);
        }
    }

    [Fact]
    public async Task A_compensation_with_no_execution_does_nothing_and_another_separations_effect_is_untouched()
    {
        using var rig = new Rig();
        var employee = rig.Employee();
        var position = await rig.PositionAsync(employee.Id, "POS-E");
        var first = Guid.NewGuid();
        await rig.ExecuteAsync(first, employee);

        Assert.Equal("hrcore:compensate-noop", await rig.CompensateAsync(Guid.NewGuid(), employee));
        Assert.Equal(FundedPositionStatus.Vacant, (await rig.ReadAsync(position.Id)).Status);
        Assert.Null((await rig.Db.SeparationEffects.AsNoTracking().SingleAsync()).CompensatedAt);
    }

    [Fact]
    public async Task The_repair_lists_by_default_and_vacates_only_when_applied()
    {
        using var rig = new Rig();
        var leaver = rig.Employee(EmploymentStatus.Terminated);
        var active = rig.Employee();
        var orphan = await rig.PositionAsync(leaver.Id, "POS-ORPHAN");
        var held = await rig.PositionAsync(active.Id, "POS-HELD");

        var listed = await rig.Effects.VacateSeparatedAsync(apply: false, CancellationToken.None);
        Assert.Equal(orphan.Id, Assert.Single(listed).PositionId);
        Assert.Equal(FundedPositionStatus.Occupied, (await rig.ReadAsync(orphan.Id)).Status);

        var vacated = await rig.Effects.VacateSeparatedAsync(apply: true, CancellationToken.None);
        Assert.Single(vacated);
        Assert.Equal(FundedPositionStatus.Vacant, (await rig.ReadAsync(orphan.Id)).Status);
        Assert.Equal(FundedPositionStatus.Occupied, (await rig.ReadAsync(held.Id)).Status);
        Assert.Equal(SeparationHrCoreEffectsService.RepairReason, (await rig.Db.FundedPositionVersions.AsNoTracking()
            .SingleAsync(v => v.FundedPositionId == orphan.Id && v.ValidTo == null)).DecisionReference);
        Assert.Empty(await rig.Effects.VacateSeparatedAsync(apply: false, CancellationToken.None));
    }
}
