using HR.Movements.Infrastructure.Services;
using HRManagement.SharedKernel.Employment;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-74: Payroll as HR.Movements asks it — the employee's grade (by default G5 since two and a half years, reliable, with G4 and G3
/// higher) and a promotion's estimate. <see cref="Standing"/> null: Payroll did not answer.
/// </summary>
internal sealed class Mov074Payroll : IMovementPayEstimateClient
{
    public static readonly MovementPayGradeOption G4 = new("G4", "الرابعة", 550_000m, 450_000m, 650_000m);
    public static readonly MovementPayGradeOption G3 = new("G3", "الثالثة", 700_000m, 600_000m, 800_000m);

    public MovementGradeStandingAnswer? Standing { get; set; }

    public MovementPayEstimate Estimate { get; set; } = MovementPayEstimate.Unavailable;

    public int StandingCalls { get; private set; }

    public static MovementGradeStandingAnswer InGrade(
        Guid employee, string code = "G5", DateOnly? since = null, bool reliable = true, IReadOnlyList<MovementPayGradeOption>? higher = null) =>
        new(employee, null, code, "الخامسة", since ?? DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(-30), reliable, higher ?? [G4, G3]);

    public static Mov074Payroll For(Guid employee, string code = "G5") => new() { Standing = InGrade(employee, code) };

    public PromotionGradeSource Source() => new(this);

    public Task<MovementGradeStandingAnswer?> GradeStandingAsync(Guid employeeId, DateOnly asOf, CancellationToken ct)
    {
        StandingCalls++;
        return Task.FromResult(Standing);
    }

    public Task<MovementPayEstimate> EstimatePromotionAsync(
        Guid employeeId, string fromGradeCode, string toGradeCode, DateOnly effectiveDate, CancellationToken ct) => Task.FromResult(Estimate);

    public Task<MovementPayEstimate> EstimateAsync(Guid employeeId, string targetGradeCode, DateOnly effectiveDate, Guid toOrgUnitId, CancellationToken ct) =>
        Task.FromResult(Estimate);

    public Task<IReadOnlyList<MovementPayGradeOption>?> GradesAsync(DateOnly asOf, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MovementPayGradeOption>?>([G3, G4]);
}
