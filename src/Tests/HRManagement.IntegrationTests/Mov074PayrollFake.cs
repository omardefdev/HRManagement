using HR.Movements.Domain.Services;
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

/// <summary>
/// PLAN-74: HR.Core as HR.Movements asks it for a promotion — the service's start (by default five years back) and a free position of the
/// target grade (by default «POS-74»). <see cref="Silent"/>: HR.Core does not answer.
/// </summary>
internal sealed class Mov074HrCore : IHrCorePromotionFacts
{
    public DateOnly? ServiceStart { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-5);

    public string? FreePosition { get; set; } = "POS-74";

    public bool Silent { get; set; }

    public int VacancyCalls { get; private set; }

    /// <summary>PLAN-76 (P-9): the sanctions HR.Core holds in force (none by default).</summary>
    public List<ActiveSanctionItem> Sanctions { get; } = [];

    public Task<DateOnly?> ServiceStartAsync(Guid employeeId, CancellationToken ct) =>
        Silent ? throw new HttpRequestException("HR.Core is silent") : Task.FromResult(ServiceStart);

    public Task<PromotionVacancyAnswer> VacancyAsync(Guid employeeId, string gradeCode, DateOnly onDate, Guid promotionRequestId, CancellationToken ct)
    {
        VacancyCalls++;
        return Silent
            ? throw new HttpRequestException("HR.Core is silent")
            : Task.FromResult(new PromotionVacancyAnswer(employeeId, gradeCode, FreePosition is not null, FreePosition is null ? null : Guid.NewGuid(),
                FreePosition, null, false));
    }

    public Task<ActiveSanctionsAnswer> SanctionsAsync(Guid employeeId, DateOnly onDate, CancellationToken ct) =>
        Silent
            ? throw new HttpRequestException("HR.Core is silent")
            : Task.FromResult(new ActiveSanctionsAnswer(employeeId, onDate, Sanctions.ToList()));
}

/// <summary>PLAN-74: the evaluator on the fakes, with the pack's three checks (and any extra one a test registers).</summary>
internal static class Mov074Eligibility
{
    public static PromotionEligibilityEvaluator Evaluator(
        Mov074Payroll payroll, Mov074HrCore? core = null, bool requireEvaluation = false, params IPromotionEligibilityCheck[] extra) =>
        new(new PromotionEligibilityService(
                new IPromotionEligibilityCheck[] { new TenureInGradeCheck(), new VacancyCheck(), new EvaluationCheck(new PromotionOptions { RequireEvaluation = requireEvaluation }) }
                    .Concat(extra)),
            payroll.Source(), core ?? new Mov074HrCore(),
            Microsoft.Extensions.Options.Options.Create(new MovementEligibilityOptions()));
}
