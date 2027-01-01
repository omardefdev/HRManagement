namespace HR.Core.Domain.Services;

/// <summary>PLAN-82/85: what is said of an employee's birth and hire dates, in the agency's file (<c>AgencyImportRules</c>) and in the employee's form.</summary>
public static class EmployeeDateRules
{
    public const int YoungestHireAge = 15;

    public const string BirthInFuture = "تاريخ الميلاد في المستقبل.";
    public const string HireTooEarly = "تاريخ التعيين قبل بلوغ خمس عشرة سنة: راجع تاريخي الميلاد والتعيين.";

    /// <summary>Why the birth date is refused, or null.</summary>
    public static string? BirthRefusal(DateOnly? birth, DateOnly today) => birth > today ? BirthInFuture : null;

    /// <summary>Why the hire date is refused beside the birth date, or null. A birth date that is itself refused says nothing of the hire.</summary>
    public static string? HireRefusal(DateOnly? birth, DateOnly? hire, DateOnly today) =>
        birth is { } born && born <= today && hire is { } hired && hired < born.AddYears(YoungestHireAge) ? HireTooEarly : null;
}
