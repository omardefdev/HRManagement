namespace HRManagement.SharedKernel.Employment;

/// <summary>
/// PLAN-77 (P-6): HR.Core's answer to IDCard — the employee's status today (the name of <c>EmploymentStatus</c>) and nothing else. IDCard
/// decides from it whether a card may be issued or replaced; an id that is nobody's answers 404.
/// </summary>
public sealed record EmployeeStatusAnswer(Guid EmployeeId, string Status);
