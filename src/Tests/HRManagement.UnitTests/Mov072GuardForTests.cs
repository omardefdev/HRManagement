using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-72: the guard a test hands a controller or a consumer it builds itself — the product's guard and ledger query on the
/// test's context, with the employee's eligibility given through its interface (never a switch that turns the check off).
/// </summary>
internal static class Mov072GuardForTests
{
    public static MovementConflictGuard For(MovementsDbContext db, IEmployeeMovementEligibilityCheck? eligibility = null, MovementConflictOptions? options = null) =>
        new(db, new MovementLedgerQuery(db), eligibility ?? new Mov072Eligibility(), Options.Create(options ?? new MovementConflictOptions()), NullLogger<MovementConflictGuard>.Instance);
}

/// <summary>PLAN-72: an owner's answer a test chooses (movable by default); <see cref="Calls"/> counts the questions.</summary>
internal sealed class Mov072Eligibility(EmployeeMovementEligibility? answer = null) : IEmployeeMovementEligibilityCheck
{
    public EmployeeMovementEligibility Answer { get; set; } = answer ?? EmployeeMovementEligibility.Movable();

    public int Calls { get; private set; }

    public Task<EmployeeMovementEligibility> CheckAsync(Guid employeeId, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult(Answer);
    }
}
