using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Services;
using HRManagement.SharedKernel.Enums;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-72 (P-3 0.3, P-4): the conflict table of employee movements. The first case reproduces G-MOV-03: an employee
/// whose first transfer was executed is refused a second one by the old gate, which counts an executed transfer as a
/// concurrent movement.
/// </summary>
public class Mov072ConflictRulesTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public void An_executed_transfer_does_not_block_a_second_transfer_of_the_same_employee()
    {
        var employee = Guid.NewGuid();
        var executed = new TransferRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee,
            FromOrgUnitId = Guid.NewGuid(),
            ToOrgUnitId = Guid.NewGuid(),
            Status = ApprovalStatus.Executed,
            EffectiveDate = Today.AddDays(-30)
        };
        var second = new TransferRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee,
            FromOrgUnitId = executed.ToOrgUnitId,
            ToOrgUnitId = Guid.NewGuid(),
            Status = ApprovalStatus.Approved,
            EffectiveDate = Today
        };

        Assert.False(
            MovementWorkflowRules.HasConcurrentMovementConflict(employee, second.Id, [executed, second], [], []),
            "an executed transfer is a finished movement: it conflicts with nothing (D-72-1)");
    }
}
