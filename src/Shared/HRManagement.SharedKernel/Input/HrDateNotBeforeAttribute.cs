using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace HRManagement.SharedKernel.Input;

/// <summary>
/// PLAN-85 (P-12): a date that does not come before another date of the same model. Refused on the server with
/// «{the end} قبل {the start}»; the browser's field takes its <c>min</c> from the other one.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class HrDateNotBeforeAttribute(string other) : ValidationAttribute
{
    /// <summary>The property that holds the earlier date.</summary>
    public string Other { get; } = other;

    public override bool RequiresValidationContext => true;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var property = validationContext.ObjectType.GetProperty(Other, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"{validationContext.ObjectType.Name} has no property {Other} ({nameof(HrDateNotBeforeAttribute)}).");
        if (Day(value) is not { } end || Day(property.GetValue(validationContext.ObjectInstance)) is not { } start || end >= start)
            return ValidationResult.Success;

        var startName = property.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? "البداية";
        return new ValidationResult(
            ErrorMessage ?? $"{validationContext.DisplayName} قبل {startName}",
            validationContext.MemberName is { } member ? [member] : null);
    }

    private static DateOnly? Day(object? value) => value switch
    {
        DateOnly day => day,
        DateTime at => DateOnly.FromDateTime(at),
        DateTimeOffset at => DateOnly.FromDateTime(at.DateTime),
        _ => null
    };
}
