using System.ComponentModel.DataAnnotations;

namespace HRManagement.SharedKernel.Input;

/// <summary>
/// PLAN-85 (P-12): a year of work: from 2000 to five years from now. Refused on the server with «{the year}: القيمة بين 2000 و…»; the field's
/// <c>min</c> and <c>max</c> come from the same two numbers.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class HrYearAttribute : ValidationAttribute
{
    public const int First = 2000;

    /// <summary>The last year accepted today.</summary>
    public static int Last => DateTime.UtcNow.Year + 5;

    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
        value is not int year || (year >= First && year <= Last)
            ? ValidationResult.Success
            : new ValidationResult(
                ErrorMessage ?? $"{validationContext.DisplayName}: القيمة بين {First} و{Last}",
                validationContext.MemberName is { } member ? [member] : null);
}
