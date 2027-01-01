using System.ComponentModel.DataAnnotations;
using System.Reflection;
using HRManagement.SharedKernel.Input;
using HRManagement.TestSupport;

namespace HRManagement.ArchitectureTests;

/// <summary>
/// PLAN-85 (P-12): every limit written on a form's model works where it is written. A date that may not come before another one names a date of
/// its own model, refuses the day before it, accepts the same day, and says both by the names on the page; a limited number has a name too.
/// </summary>
public sealed class InputLimitTests
{
    private static readonly DateOnly Start = new(2026, 2, 1);

    private static IEnumerable<PropertyInfo> With<TAttribute>() where TAttribute : Attribute =>
        WebAssemblyCatalog.Entries
            .Select(e => WebAssemblyCatalog.AssemblyOf(e.Service))
            .SelectMany(web => web.GetReferencedAssemblies().Where(a => a.Name!.EndsWith(".Domain", StringComparison.Ordinal)).Select(Assembly.Load).Prepend(web))
            .Distinct()
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false })
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(p => p.IsDefined(typeof(TAttribute), inherit: true));

    private static string? NameOf(PropertyInfo property) => property.GetCustomAttribute<DisplayAttribute>()?.GetName();

    private static object? Day(Type type, DateOnly day)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(DateOnly) ? day : type == typeof(DateTime) ? day.ToDateTime(TimeOnly.MinValue) : null;
    }

    private static IReadOnlyList<string> Refusals(PropertyInfo end, PropertyInfo start, DateOnly last)
    {
        var form = Activator.CreateInstance(end.DeclaringType!)!;
        start.SetValue(form, Day(start.PropertyType, Start));
        end.SetValue(form, Day(end.PropertyType, last));
        var results = new List<ValidationResult>();
        Validator.TryValidateProperty(end.GetValue(form), new ValidationContext(form) { MemberName = end.Name }, results);
        return [.. results.Select(r => r.ErrorMessage!)];
    }

    [Fact]
    public void An_end_before_its_start_is_refused_by_both_names()
    {
        var faults = new List<string>();
        var count = 0;
        foreach (var end in With<HrDateNotBeforeAttribute>())
        {
            count++;
            var place = $"{end.DeclaringType!.Name}.{end.Name}";
            var start = end.DeclaringType.GetProperty(end.GetCustomAttribute<HrDateNotBeforeAttribute>()!.Other);
            if (start is null || Day(start.PropertyType, Start) is null || Day(end.PropertyType, Start) is null)
            {
                faults.Add($"{place}: the other date is not a date of the same model");
                continue;
            }

            if (NameOf(end) is not { } last || NameOf(start) is not { } first)
            {
                faults.Add($"{place}: a date without [Display]");
                continue;
            }

            if (Refusals(end, start, Start) is { Count: > 0 } same)
                faults.Add($"{place}: refuses the day of its start: {string.Join(" / ", same)}");
            if (!Refusals(end, start, Start.AddDays(-1)).Contains($"{last} قبل {first}"))
                faults.Add($"{place}: does not say «{last} قبل {first}»");
        }

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.True(count >= 20, $"Only {count} dates were read: the scan no longer sees the models.");
    }

    [Fact]
    public void A_year_and_a_limited_number_have_a_name_their_refusal_can_say()
    {
        var nameless = With<HrYearAttribute>()
            .Concat(With<RangeAttribute>().Where(p => p.DeclaringType!.Assembly.GetName().Name!.EndsWith(".Web", StringComparison.Ordinal) && !p.DeclaringType.Name.EndsWith("Options", StringComparison.Ordinal)))
            .Where(p => NameOf(p) is null && p.GetCustomAttributes<ValidationAttribute>().All(a => a.ErrorMessage is null))
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}").ToList();
        Assert.True(nameless.Count == 0, "A limited number without [Display] or a sentence of its own:\n  " + string.Join("\n  ", nameless));
    }
}
