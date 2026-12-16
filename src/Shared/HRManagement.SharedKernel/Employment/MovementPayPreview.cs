namespace HRManagement.SharedKernel.Employment;

/// <summary>
/// PLAN-73 (P-8): Payroll's estimate of a transfer's pay effect, asked by HR.Movements before the approval and stored with it. Computed by
/// the same rules the party step applies (the base never falls; the target grade's bounds; the first open month; the pending difference).
/// <see cref="Refusal"/> set: the effect cannot be applied as asked (a result outside the grade's bounds, no active profile, an unknown
/// grade), and the approval is refused with that reason.
/// </summary>
public sealed record MovementPayPreviewAnswer(
    Guid EmployeeId,
    string? Refusal,
    string? CurrentGradeCode,
    decimal? CurrentBase,
    string? NewGradeCode,
    decimal? NewBase,
    decimal? Difference,
    bool ChangesGrade,
    DateOnly? StartsFrom,
    bool SkipsSettledMonth,
    decimal? PendingAmount,
    DateOnly? PendingFrom,
    DateOnly? PendingTo);

/// <summary>PLAN-73 (P-8): one grade of the agency's scale in force, for the transfer pages' list.</summary>
public sealed record MovementPayGradeOption(string GradeCode, string GradeNameAr, decimal BaseSalary, decimal MinSalary, decimal MaxSalary);
