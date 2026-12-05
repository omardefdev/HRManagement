using HR.Contracts.Application.Features.InboundEvents;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Domain.Services;
using Microsoft.EntityFrameworkCore;
using static HRManagement.UnitTests.Fun029TestSupport;

namespace HRManagement.UnitTests;

/// <summary>FUN-029 (E): ICandidateAccepted v4 terms and lineage land on the contract and the transaction.</summary>
public class Fun029CandidateAcceptedV4HandlerTests
{
    [Fact]
    public async Task V4_terms_are_stored_on_the_pending_contract()
    {
        await using var db = CreateDb();
        await SeedContractTypeAsync(db, "DEFAULT");
        var employeeId = Guid.NewGuid();
        var command = V4Command(employeeId);

        await CreateHandler(db).Handle(command, CancellationToken.None);

        var contract = await db.Contracts.SingleAsync(c => c.EmployeeId == employeeId);
        Assert.Equal(ContractStatus.Pending, contract.Status);
        Assert.Equal("G5", contract.GradeCode);
        Assert.Equal(5000m, contract.AgreedBaseSalary);
        Assert.Equal("law50", contract.LegalRegimeId);
        Assert.Equal(HireEmploymentTypes.Permanent, contract.EmploymentType);
        Assert.Equal(command.OfferLetterId, contract.SourceOfferLetterId);
        Assert.Equal(new DateOnly(2026, 12, 1), contract.StartDate);
    }

    [Fact]
    public async Task Lineage_columns_are_set_on_the_appointment_transaction()
    {
        await using var db = CreateDb();
        await SeedContractTypeAsync(db, "DEFAULT");
        var employeeId = Guid.NewGuid();
        var command = V4Command(employeeId);

        await CreateHandler(db).Handle(command, CancellationToken.None);

        var txn = await db.ServiceTransactions.SingleAsync(t => t.EmployeeId == employeeId);
        Assert.Equal(ServiceTransactionType.Appointment, txn.TransactionType);
        Assert.Equal(command.RecruitmentApplicationId, txn.RecruitmentApplicationId);
        Assert.Equal(command.RequisitionId, txn.RequisitionId);
        Assert.Equal(command.OfferLetterId, txn.OfferLetterId);
        Assert.Equal(command.ExpectedStartDate, txn.ExpectedStartDate);
        // Notes are kept for readability.
        Assert.Contains($"recruitmentApplicationId:{command.RecruitmentApplicationId:D}", txn.Notes);
    }

    [Fact]
    public async Task V3_message_still_creates_the_appointment_and_contract()
    {
        await using var db = CreateDb();
        await SeedContractTypeAsync(db, "DEFAULT");
        var employeeId = Guid.NewGuid();
        var applicationId = Guid.NewGuid();

        await CreateHandler(db).Handle(
            new ProcessCandidateAcceptedCommand(employeeId, "PERMANENT", new DateOnly(2026, 12, 1), "مرشح v3", applicationId),
            CancellationToken.None);

        var contract = await db.Contracts.SingleAsync(c => c.EmployeeId == employeeId);
        Assert.Null(contract.AgreedBaseSalary);
        Assert.Null(contract.GradeCode);
        Assert.Null(contract.LegalRegimeId);
        Assert.Equal(HireEmploymentTypes.Permanent, contract.EmploymentType);
        var txn = await db.ServiceTransactions.SingleAsync(t => t.EmployeeId == employeeId);
        Assert.Equal(applicationId, txn.RecruitmentApplicationId);
        Assert.True(await db.HireChecklists.AnyAsync(c => c.ServiceTransactionId == txn.Id));
    }

    [Fact]
    public async Task Internal_mobility_message_is_ignored()
    {
        await using var db = CreateDb();
        await SeedContractTypeAsync(db, "DEFAULT");
        var employeeId = Guid.NewGuid();

        await CreateHandler(db).Handle(V4Command(employeeId, internalMobility: true), CancellationToken.None);

        Assert.False(await db.ServiceTransactions.AnyAsync(t => t.EmployeeId == employeeId));
        Assert.False(await db.Contracts.AnyAsync(c => c.EmployeeId == employeeId));
    }

    [Fact]
    public async Task Redelivery_creates_no_duplicate_transaction_contract_or_checklist()
    {
        await using var db = CreateDb();
        await SeedContractTypeAsync(db, "DEFAULT");
        var employeeId = Guid.NewGuid();
        var command = V4Command(employeeId);

        await CreateHandler(db).Handle(command, CancellationToken.None);
        var checklistCount = await db.HireChecklists.CountAsync();
        await CreateHandler(db).Handle(command, CancellationToken.None);

        Assert.Equal(1, await db.ServiceTransactions.CountAsync(t => t.EmployeeId == employeeId));
        Assert.Equal(1, await db.Contracts.CountAsync(c => c.EmployeeId == employeeId));
        Assert.Equal(checklistCount, await db.HireChecklists.CountAsync());
        var txn = await db.ServiceTransactions.SingleAsync(t => t.EmployeeId == employeeId);
        Assert.Equal(command.RecruitmentApplicationId, txn.RecruitmentApplicationId);
    }

    /// <summary>
    /// PLAN-63 (§4): a rehire is a new episode — after a separation ended the contract and the first appointment completed, the next
    /// application's message opens its own appointment and its own pending contract; the previous episode's rows are left as they are.
    /// </summary>
    [Fact]
    public async Task A_rehire_after_its_contracts_ended_opens_a_new_appointment_and_a_new_pending_contract()
    {
        await using var db = CreateDb();
        await SeedContractTypeAsync(db, "DEFAULT");
        var employeeId = Guid.NewGuid();
        var first = V4Command(employeeId);
        await CreateHandler(db).Handle(first, CancellationToken.None);

        var oldContract = await db.Contracts.SingleAsync(c => c.EmployeeId == employeeId);
        oldContract.Status = ContractStatus.Terminated;
        var oldAppointment = await db.ServiceTransactions.SingleAsync(t => t.EmployeeId == employeeId);
        foreach (var state in new[] { ServiceTransactionState.PendingApproval, ServiceTransactionState.Approved, ServiceTransactionState.Executing,
                     ServiceTransactionState.PostProcessing, ServiceTransactionState.Completed })
            oldAppointment.MoveTo(state, null);
        await db.SaveChangesAsync();

        var rehire = V4Command(employeeId);
        await CreateHandler(db).Handle(rehire, CancellationToken.None);

        var contracts = await db.Contracts.AsNoTracking().Where(c => c.EmployeeId == employeeId).ToListAsync();
        Assert.Equal(2, contracts.Count);
        Assert.Equal(ContractStatus.Terminated, contracts.Single(c => c.Id == oldContract.Id).Status);
        Assert.Equal(ContractStatus.Pending, contracts.Single(c => c.Id != oldContract.Id).Status);
        var appointments = await db.ServiceTransactions.AsNoTracking().Where(t => t.EmployeeId == employeeId).ToListAsync();
        Assert.Equal(2, appointments.Count);
        Assert.Equal((ServiceTransactionState.Completed, first.RecruitmentApplicationId),
            (appointments.Single(t => t.Id == oldAppointment.Id).State, appointments.Single(t => t.Id == oldAppointment.Id).RecruitmentApplicationId));
        Assert.Equal(rehire.RecruitmentApplicationId, appointments.Single(t => t.Id != oldAppointment.Id).RecruitmentApplicationId);

        // A redelivery of the rehire's message adds nothing; one of the first application's still finds its own completed appointment,
        // and leaves the rehire's as it is.
        var rehireNotes = appointments.Single(t => t.Id != oldAppointment.Id).Notes;
        await CreateHandler(db).Handle(rehire, CancellationToken.None);
        await CreateHandler(db).Handle(first, CancellationToken.None);
        Assert.Equal(2, await db.ServiceTransactions.CountAsync(t => t.EmployeeId == employeeId));
        Assert.Equal(2, await db.Contracts.CountAsync(c => c.EmployeeId == employeeId));
        Assert.Equal(rehireNotes, (await db.ServiceTransactions.AsNoTracking().SingleAsync(t => t.EmployeeId == employeeId && t.Id != oldAppointment.Id)).Notes);
    }

    [Theory]
    [InlineData("Permanent", null, "Permanent")]
    [InlineData(null, "PERMANENT", "Permanent")]
    [InlineData(null, "CONTRACT", "Temporary")]
    [InlineData("administrative", "PERMANENT", "Administrative")]
    [InlineData(null, "INTERNSHIP", null)]
    public void Employment_type_is_normalized_from_v4_or_the_legacy_category(string? type, string? category, string? expected) =>
        Assert.Equal(expected, HireEmploymentTypes.Normalize(type, category));
}
