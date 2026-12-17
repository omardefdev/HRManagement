using HR.Movements.Domain.Entities;
using HR.Movements.Domain.Services;
using HRManagement.SharedKernel.Employment;

namespace HR.Movements.Infrastructure.Services;

/// <summary>Payroll's answer about an employee's grade, or the reason none can be used (Payroll silent, or no grade to read).</summary>
public sealed record PromotionGradeRead(MovementGradeStandingAnswer? Answer, string? Refusal)
{
    public bool Usable => Refusal is null && Answer?.GradeCode is not null;
}

/// <summary>
/// PLAN-74 (P-4): the grade of a promotion read from its source, Payroll (<c>api/internal/movement-pay-preview/grade-standing</c>, under
/// <c>PayrollMovementPreviewS2S</c>). A silent Payroll is a refusal, never a guess.
/// </summary>
public sealed class PromotionGradeSource(IMovementPayEstimateClient payroll)
{
    /// <summary>The scale a promotion is judged in: the one in force on its date, or today's when the date has passed (the new version
    /// cannot start before the next open month).</summary>
    public static DateOnly AsOf(DateOnly effectiveDate, DateOnly today) => effectiveDate > today ? effectiveDate : today;

    public async Task<PromotionGradeRead> ReadAsync(Guid employeeId, DateOnly asOf, CancellationToken ct)
    {
        var answer = await payroll.GradeStandingAsync(employeeId, asOf, ct);
        if (answer is null)
            return new PromotionGradeRead(null, PromotionGradeRules.Unavailable);
        if (answer.Refusal is { } refusal)
            return new PromotionGradeRead(answer, refusal);
        return answer.GradeCode is null ? new PromotionGradeRead(answer, PromotionGradeRules.Unavailable) : new PromotionGradeRead(answer, null);
    }

    /// <summary>At an approval or an execution: an old row, a grade that cannot be read, or a grade that moved since the request refuse.</summary>
    public async Task<(PromotionGradeRead? Read, string? Refusal)> AtDecisionAsync(PromotionRequest request, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.CarriesGrades)
            return (null, PromotionGradeRules.Legacy);
        var read = await ReadAsync(request.EmployeeId, AsOf(request.EffectiveDate, today), ct);
        if (!read.Usable)
            return (read, read.Refusal);
        return (read, PromotionGradeRules.ValidateAtDecision(request, read.Answer!.GradeCode));
    }
}
