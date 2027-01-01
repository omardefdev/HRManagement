using FluentValidation;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Repositories;
using static HRManagement.UnitTests.Fun029TestSupport;

namespace HRManagement.UnitTests;

/// <summary>PLAN-85 (P-10): a commencement's and a probation's contract is the chosen employee's own, active or waiting; what the record holds stays.</summary>
public sealed class Ux085EmployeeContractRuleTests
{
    private static readonly Guid Employee = Guid.Parse("85000000-0000-4000-8000-0000000000e1");
    private static readonly Guid Another = Guid.Parse("85000000-0000-4000-8000-0000000000e2");

    [Fact]
    public async Task Only_his_own_contract_in_force_or_waiting_is_taken_and_a_stored_pair_stays()
    {
        await using var db = CreateDb();
        Contract Of(Guid employee, ContractStatus status) =>
            db.Contracts.Add(new Contract { EmployeeId = employee, ContractTypeId = Guid.NewGuid(), StartDate = new DateOnly(2026, 1, 1), Status = status }).Entity;
        var (active, pending, ended, foreign) = (Of(Employee, ContractStatus.Active), Of(Employee, ContractStatus.Pending),
            Of(Employee, ContractStatus.Terminated), Of(Another, ContractStatus.Active));
        await db.SaveChangesAsync();
        var repository = new ContractsRepository(db);

        async Task<bool> TakenAsync(Guid employee, Guid? contract, (Guid, Guid?)? stored = null)
        {
            try
            {
                await EmployeeContractRule.RequireAsync(repository, employee, contract, stored, CancellationToken.None);
                return true;
            }
            catch (ValidationException ex)
            {
                Assert.Equal(EmployeeContractRule.NotHisContractMessage, ex.Message);
                return false;
            }
        }

        Assert.True(await TakenAsync(Employee, null));
        Assert.True(await TakenAsync(Employee, active.Id));
        Assert.True(await TakenAsync(Employee, pending.Id));
        Assert.False(await TakenAsync(Employee, ended.Id));
        Assert.False(await TakenAsync(Employee, foreign.Id));
        Assert.False(await TakenAsync(Employee, Guid.NewGuid()));

        // A record that holds an ended contract, or another employee's from before, is saved with it while neither is changed.
        Assert.True(await TakenAsync(Employee, ended.Id, (Employee, ended.Id)));
        Assert.True(await TakenAsync(Employee, foreign.Id, (Employee, foreign.Id)));
        // The contract it holds, for its true holder: the record is put right even when the contract has ended.
        Assert.True(await TakenAsync(Employee, ended.Id, (Another, ended.Id)));
        Assert.False(await TakenAsync(Another, ended.Id, (Employee, ended.Id)));
        Assert.False(await TakenAsync(Employee, ended.Id, (Employee, active.Id)));
    }
}

/// <summary>PLAN-85 (P-12): a refused command says its own sentence, not «تعذر إتمام العملية».</summary>
public sealed class Ux085CommandRefusalTests
{
    [Fact]
    public void The_rules_sentence_and_the_validators_sentences_reach_the_page()
    {
        Assert.Equal("الرصيد لا يكفي", HR.Contracts.Web.CommandRefusal.Sentence(new ValidationException("الرصيد لا يكفي")));

        var failures = new HR.Contracts.Application.Features.LeaveRequests.LeaveRequestDtoValidator().Validate(
            new HR.Contracts.Application.Models.LeaveRequestDto(Guid.Empty, Guid.Empty, LeaveType.Annual, new DateOnly(2027, 2, 2), new DateOnly(2027, 2, 1), 1,
                default, null, null)).Errors;
        Assert.Equal("الموظف مطلوب. تاريخ النهاية قبل تاريخ البداية.", HR.Contracts.Web.CommandRefusal.Sentence(new ValidationException(failures)));
    }
}
