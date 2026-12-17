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

/// <summary>
/// PLAN-74 (P-4): where an employee stands in Payroll's scale on a date, asked by HR.Movements for a promotion — the grade in force (its
/// code and name), the day he entered it (the start of the earliest version in the unbroken run of versions with that grade), whether that
/// day is reliable (the version was applied by a decision; a seeded or imported one is not — D-74-1), and the grades of the scale in force
/// whose scale value is above his grade's (<see cref="HigherGrades"/>, highest first). No amount of the employee's pay is part of it.
/// <see cref="Refusal"/> set: no grade can be read (no active profile, no grade, a grade missing from the scale in force), with its reason.
/// </summary>
public sealed record MovementGradeStandingAnswer(
    Guid EmployeeId,
    string? Refusal,
    string? GradeCode,
    string? GradeNameAr,
    DateOnly? GradeEnteredOn,
    bool GradeEnteredOnReliable,
    IReadOnlyList<MovementPayGradeOption> HigherGrades);
