using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Infrastructure.Services.Recruitment;
using HRManagement.SharedKernel.Legal;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.InboundEvents;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>SYR-008: movement regime binding tests.</summary>
public class Syr008MovementRegimeTests
{
    [Fact]
    public void MovementRules_secondment_preserves_regime()
    {
        Assert.True(ServiceRegimeMovementRules.PreservesRegime("secondment"));
        Assert.True(ServiceRegimeMovementRules.MayChangeRegime("transfer"));
    }

    [Fact]
    public async Task Transition_with_conflict_notes_persisted()
    {
        var options = new DbContextOptionsBuilder<HRCoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new HRCoreDbContext(options);
        await LegislationRegisterSeeder.SeedAsync(db);
        var legislationProvider = new LegislationRegisterProvider(db);
        await ServiceRegimeSeeder.SeedAsync(db, legislationProvider);
        var legalValidator = new RecruitmentLegalSourceValidator(legislationProvider);
        var regimeValidator = new ServiceRegimeValidator(db, legalValidator);
        var transitionService = new ServiceRegimeTransitionService(db, regimeValidator);

        var employee = new Employee
        {
            NationalId = "3333333333",
            FirstName = "Move",
            LastName = "Test",
            FullName = "Move Test",
            BirthDate = DateTime.UtcNow.AddYears(-30),
            Gender = HRManagement.SharedKernel.Enums.Gender.Male,
            HireDate = DateTime.UtcNow,
            CurrentStatus = HRManagement.SharedKernel.Enums.EmploymentStatus.Active
        };
        db.Employees.Add(employee);
        db.EmploymentRecords.Add(new EmploymentRecord
        {
            EmployeeId = employee.Id,
            PositionTitle = "موظف",
            StartDate = DateTime.UtcNow,
            EmploymentType = HRManagement.SharedKernel.Enums.EmploymentType.Permanent,
            Status = HRManagement.SharedKernel.Enums.EmploymentStatus.Active.ToString(),
            LegalRegimeId = "law50"
        });
        await db.SaveChangesAsync();

        var error = await transitionService.ApplyTransitionAsync(
            employee.Id,
            "law53",
            "DEC-TRANSFER-2026",
            "agency_reclassification",
            DateTime.UtcNow,
            appliedBy: null,
            conflictNotes: "Article 159 overlap noted");

        Assert.Null(error);
        var history = await db.EmploymentRegimeTransitions.SingleAsync();
        Assert.Equal("Article 159 overlap noted", history.ConflictNotes);
    }

    [Fact]
    public void Transfer_cross_regime_requires_decision_ref_on_request()
    {
        var transfer = new HR.Movements.Domain.Entities.TransferRequest
        {
            SourceLegalRegimeId = "law50",
            TargetLegalRegimeId = "law53"
        };

        var error = HR.Movements.Infrastructure.Services.MovementRegimeValidationService.ValidateTransferRegimeFields(transfer);
        Assert.Equal(ServiceRegimeMovementRules.CrossRegimeDecisionRequiredMessage, error);
    }

    [Fact]
    public async Task A_transfer_carrying_a_payroll_regime_changes_the_regime_in_its_one_version_through_the_applier()
    {
        // PLAN-73 (P-12): before, HandleTransferExecutedHandler set the profile's RegimeCode in place. The regime still changes — in the one
        // dated version the salary-change applier makes for the transfer, with its change request (source «نقل»).
        var h = await new Iam053SalaryChangeHarness().SeedAsync();
        await using (var db = h.Db())
        {
            var profile = await db.EmployeePayProfiles.SingleAsync(p => p.Id == h.ProfileId);
            profile.RegimeCode = ServiceRegimeToPayrollMapper.PayrollLaw50;
            await db.SaveChangesAsync();
        }

        var request = Guid.NewGuid();
        await h.ApplyAsync(Mov073PayEffectHarness.Transfer(
            request, new DateOnly(2026, 11, 1), to: Iam053SalaryChangeHarness.Unit, regime: ServiceRegimeToPayrollMapper.PayrollLaw53));

        var (profiles, requests, _, adjustments) = await h.StateAsync();
        Assert.Equal(ServiceRegimeToPayrollMapper.PayrollLaw53, profiles.Active().RegimeCode);
        Assert.Equal(ServiceRegimeToPayrollMapper.PayrollLaw50, profiles.Single(p => !p.IsActive).RegimeCode);
        var change = Assert.Single(requests);
        Assert.Equal((Payroll.Domain.Enums.PayProfileChangeSource.Transfer, Payroll.Domain.Enums.PayProfileChangeKind.Placement, ServiceRegimeToPayrollMapper.PayrollLaw53),
            (change.Source, change.ChangeKind, change.ProposedRegimeCode));
        Assert.Equal(0, adjustments);
    }
}
