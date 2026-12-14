using HR.Movements.Domain.Services;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-72: the guard a test hands a controller or a consumer it builds itself — the product's guard and ledger query on the
/// test's context, with the employee's eligibility given through its interface (never a switch that turns the check off).
/// </summary>
internal static class Mov072GuardForTests
{
    public static MovementConflictGuard For(MovementsDbContext db, IEmployeeMovementEligibilityCheck? eligibility = null, MovementConflictOptions? options = null) =>
        new(db, new MovementLedgerQuery(db), eligibility ?? new Mov072Eligibility(), Options.Create(options ?? new MovementConflictOptions()), NullLogger<MovementConflictGuard>.Instance);
}

/// <summary>
/// PLAN-72: an owner's answer a test chooses (movable by default); <see cref="Calls"/> counts the questions, and
/// <see cref="Delay"/> holds a decision inside the guard (under the employee's lock) so two decisions truly overlap.
/// </summary>
internal sealed class Mov072Eligibility(EmployeeMovementEligibility? answer = null) : IEmployeeMovementEligibilityCheck
{
    private int _calls;

    public EmployeeMovementEligibility Answer { get; set; } = answer ?? EmployeeMovementEligibility.Movable();

    public TimeSpan Delay { get; init; } = TimeSpan.Zero;

    public int Calls => Volatile.Read(ref _calls);

    public async Task<EmployeeMovementEligibility> CheckAsync(Guid employeeId, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _calls);
        if (Delay > TimeSpan.Zero)
            await Task.Delay(Delay, ct);
        return Answer;
    }
}
