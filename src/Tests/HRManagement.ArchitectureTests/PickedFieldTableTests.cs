using System.ComponentModel.DataAnnotations;
using System.Reflection;
using HRManagement.SharedKernel.Input;
using HRManagement.TestSupport;

namespace HRManagement.ArchitectureTests;

/// <summary>
/// PLAN-85 (P-4, P-7, P-9): the table of the fields that hold a record or a code, <c>tests/architecture/picked-fields.txt</c>: the service, the
/// field, the name its refusals call it by, and what it accepts. It is written from the code's own declarations, line for line, so a
/// field that loses its declaration, or a rule that is loosened, is a line of a diff.
/// </summary>
public sealed class PickedFieldTableTests
{
    private const string Table = "tests/architecture/picked-fields.txt";

    public static IEnumerable<string> Declared() =>
        from entry in WebAssemblyCatalog.Entries
        from type in WebAssemblyCatalog.AssemblyOf(entry.Service).GetTypes()
        from line in Of(type)
        orderby entry.Service, line
        select $"{entry.Service} | {line}";

    private static IEnumerable<string> Of(Type type)
    {
        const BindingFlags own = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var parameters = type.GetMethods(own).SelectMany(m => m.GetParameters().Select(p => (Place: $"{type.Name}.{m.Name}({p.Name})", Info: (ICustomAttributeProvider)p)));
        var properties = type.GetProperties(own).Select(p => (Place: $"{type.Name}.{p.Name}", Info: (ICustomAttributeProvider)p));
        foreach (var (place, info) in properties.Concat(parameters))
        {
            var rules = info.GetCustomAttributes(inherit: true);
            var name = rules.OfType<DisplayAttribute>().FirstOrDefault()?.GetName() ?? "—";
            foreach (var lookup in rules.OfType<HrLookupAttribute>())
                yield return $"{place} | {name} | {Text(lookup)}";
            foreach (var reference in rules.OfType<HrReferenceAttribute>())
                yield return $"{place} | {name} | {reference.Kind}{(reference.AsOf is null ? "" : $" as of {reference.AsOf}")}";
        }
    }

    private static string Text(HrLookupAttribute lookup) => string.Join(", ", new[]
    {
        lookup.Kind.ToString(),
        lookup.InService ? "in service" : null,
        lookup.OfEmployee is null ? null : $"of {lookup.OfEmployee}",
        lookup.OfUnit is null ? null : $"in {lookup.OfUnit}",
        lookup.Under is null ? null : $"under {lookup.Under}",
        lookup.NotSameAs is null ? null : $"not {lookup.NotSameAs}"
    }.OfType<string>());

    [Fact]
    public void The_table_is_the_codes_declarations()
    {
        var path = Path.Combine(RepoPaths.Root, Table);
        var written = global::System.IO.File.ReadAllLines(path).Where(l => l.Length > 0 && l[0] != '#').ToList();
        var declared = Declared().ToList();

        var gone = written.Except(declared).ToList();
        var added = declared.Except(written).ToList();
        Assert.True(gone.Count + added.Count == 0,
            $"{Table} is not what the code declares.\nIn the table and not in the code:\n  {string.Join("\n  ", gone)}\nIn the code and not in the table:\n  {string.Join("\n  ", added)}");
    }

    [Fact]
    public void Every_picked_field_has_a_name_its_refusal_can_say()
    {
        // A filter of a list is read, never posted: the picker beside it has its own label.
        var nameless = Declared().Where(l => l.Contains(" | — | ", StringComparison.Ordinal) && !l.Contains(".Index(", StringComparison.Ordinal)).ToList();
        Assert.True(nameless.Count == 0, "A picked field without [Display]:\n  " + string.Join("\n  ", nameless));
    }
}
