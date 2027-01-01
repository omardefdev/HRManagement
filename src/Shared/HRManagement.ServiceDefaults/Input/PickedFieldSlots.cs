using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using HRManagement.SharedKernel.Input;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HRManagement.ServiceDefaults.Input;

/// <summary>
/// PLAN-85 (P-4, P-6): one place an action takes a picked value — a parameter, or a settable property of a bound model, of a model inside it
/// or of the models of a list — with the attribute that says what it is.
/// </summary>
/// <param name="Parameter">The action's parameter the value arrives in.</param>
/// <param name="Path">The properties from the parameter's model to the field; empty when the parameter itself is the field.</param>
public sealed record PickedFieldSlot(
    ParameterInfo Parameter, IReadOnlyList<PropertyInfo> Path, HrReferenceAttribute? Reference, HrLookupAttribute? Lookup)
{
    public string Name => Path.Count == 0 ? Parameter.Name! : Path[^1].Name;
}

/// <summary>One value of a slot in a request: its key in <c>ModelState</c>, and the object (or the action's arguments) its siblings are read from.</summary>
internal sealed record PickedFieldValue(PickedFieldSlot Slot, string Key, string DisplayName, object? Owner, object Value);

/// <summary>Reads the picked fields of an action, once, and their values in a request.</summary>
public static class PickedFieldSlots
{
    /// <summary>What a refusal calls a field that has no name in Arabic.</summary>
    public const string UnnamedField = "هذا الحقل";

    private const int MaxDepth = 4;

    private static readonly ConcurrentDictionary<MethodInfo, IReadOnlyList<PickedFieldSlot>> Cache = new();

    public static IReadOnlyList<PickedFieldSlot> Of(MethodInfo action) => Cache.GetOrAdd(action, Read);

    /// <summary>The attribute of a property; of a record's property, also the one written on its constructor's parameter.</summary>
    public static T? AttributeOf<T>(PropertyInfo property) where T : Attribute =>
        property.GetCustomAttribute<T>(inherit: true) ?? RecordParameter(property)?.GetCustomAttribute<T>(inherit: true);

    /// <summary>The field's name for a reader: its <c>[Display]</c> name.</summary>
    public static string DisplayNameOf(PropertyInfo property) =>
        AttributeOf<DisplayAttribute>(property)?.GetName() ?? UnnamedField;

    public static string DisplayNameOf(ParameterInfo parameter) =>
        parameter.GetCustomAttribute<DisplayAttribute>(inherit: true)?.GetName() ?? UnnamedField;

    private static IReadOnlyList<PickedFieldSlot> Read(MethodInfo action)
    {
        var slots = new List<PickedFieldSlot>();
        foreach (var parameter in action.GetParameters())
        {
            var reference = parameter.GetCustomAttribute<HrReferenceAttribute>(inherit: true);
            var lookup = parameter.GetCustomAttribute<HrLookupAttribute>(inherit: true);
            if (reference is not null || lookup is not null)
                slots.Add(new PickedFieldSlot(parameter, [], reference, lookup));
            else if (ModelTypeOf(parameter.ParameterType) is { } model)
                Walk(parameter, model, [], slots);
        }

        return slots;
    }

    private static void Walk(ParameterInfo parameter, Type model, IReadOnlyList<PropertyInfo> path, List<PickedFieldSlot> slots)
    {
        foreach (var property in model.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.SetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0
                                 && !p.IsDefined(typeof(BindNeverAttribute), inherit: true)))
        {
            IReadOnlyList<PropertyInfo> here = [.. path, property];
            var reference = AttributeOf<HrReferenceAttribute>(property);
            var lookup = AttributeOf<HrLookupAttribute>(property);
            if (reference is not null || lookup is not null)
                slots.Add(new PickedFieldSlot(parameter, here, reference, lookup));
            else if (here.Count < MaxDepth && ModelTypeOf(property.PropertyType) is { } inner
                     && inner != model && path.All(p => ModelTypeOf(p.PropertyType) != inner))
                Walk(parameter, inner, here, slots);
        }
    }

    /// <summary>The model a type binds: itself, or what a list of it holds; null for a value, a framework's type or a service.</summary>
    private static Type? ModelTypeOf(Type type)
    {
        if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type))
            type = (type.IsArray ? type.GetElementType() : type.IsGenericType ? type.GetGenericArguments()[0] : null) ?? type;
        return OrgScopeIds.IsModel(type) ? type : null;
    }

    private static ParameterInfo? RecordParameter(PropertyInfo property) =>
        property.DeclaringType?.GetConstructors()
            .SelectMany(c => c.GetParameters())
            .FirstOrDefault(p => p.Name == property.Name && p.ParameterType == property.PropertyType);

    /// <summary>The values a request carries, each with its key; an empty value is not one (<c>[Required]</c> says that).</summary>
    internal static IEnumerable<PickedFieldValue> Values(
        IReadOnlyList<PickedFieldSlot> slots, IDictionary<string, object?> arguments, ModelStateDictionary modelState)
    {
        foreach (var slot in slots)
        {
            if (!arguments.TryGetValue(slot.Parameter.Name!, out var argument) || argument is null)
                continue;
            var bound = (slot.Parameter.GetCustomAttributes(inherit: true).OfType<IModelNameProvider>().FirstOrDefault(n => !string.IsNullOrEmpty(n.Name)))?.Name;
            if (slot.Path.Count == 0)
            {
                foreach (var value in Each(argument))
                    yield return new PickedFieldValue(slot, bound ?? slot.Parameter.Name!, DisplayNameOf(slot.Parameter), null, value);
                continue;
            }

            // MVC's rule: the prefix the parameter names; else the parameter's own name when the form used it; else none.
            var prefix = bound
                ?? (modelState.Keys.Any(k => k.StartsWith(slot.Parameter.Name + ".", StringComparison.OrdinalIgnoreCase)
                                             || k.StartsWith(slot.Parameter.Name + "[", StringComparison.OrdinalIgnoreCase))
                    ? slot.Parameter.Name!
                    : string.Empty);
            foreach (var found in Follow(slot, argument, 0, prefix))
                yield return found;
        }
    }

    private static IEnumerable<PickedFieldValue> Follow(PickedFieldSlot slot, object node, int depth, string key)
    {
        if (node is IEnumerable list and not string)
        {
            var index = 0;
            foreach (var item in list)
            {
                if (item is not null)
                {
                    foreach (var found in Follow(slot, item, depth, $"{key}[{index}]"))
                        yield return found;
                }

                index++;
            }

            yield break;
        }

        var property = slot.Path[depth];
        var value = property.GetValue(node);
        if (value is null)
            yield break;
        var here = key.Length == 0 ? property.Name : $"{key}.{property.Name}";
        if (depth == slot.Path.Count - 1)
        {
            foreach (var single in Each(value))
                yield return new PickedFieldValue(slot, here, DisplayNameOf(property), node, single);
            yield break;
        }

        foreach (var found in Follow(slot, value, depth + 1, here))
            yield return found;
    }

    /// <summary>The value, or each of a list where several are chosen; an empty one is left out.</summary>
    private static IEnumerable<object> Each(object value)
    {
        if (value is IEnumerable list and not string)
        {
            foreach (var item in list)
            {
                if (item is not null && !IsEmpty(item))
                    yield return item;
            }
        }
        else if (!IsEmpty(value))
        {
            yield return value;
        }
    }

    internal static bool IsEmpty(object? value) => value switch
    {
        null => true,
        Guid id => id == Guid.Empty,
        string text => string.IsNullOrWhiteSpace(text),
        _ => false
    };

    /// <summary>A sibling the declaration names, with the name a reader knows it by.</summary>
    internal static (object? Value, string DisplayName) Sibling(PickedFieldValue field, string name, IDictionary<string, object?> arguments)
    {
        if (field.Owner is { } owner)
        {
            var property = owner.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new InvalidOperationException($"{owner.GetType().Name}.{field.Slot.Name} names {name}, which the model does not have.");
            return (property.GetValue(owner), DisplayNameOf(property));
        }

        var parameter = ((MethodInfo)field.Slot.Parameter.Member).GetParameters().FirstOrDefault(p => p.Name == name)
            ?? throw new InvalidOperationException($"{field.Slot.Parameter.Member.Name}({field.Slot.Name}) names {name}, which the action does not take.");
        return (arguments.TryGetValue(name, out var value) ? value : null, DisplayNameOf(parameter));
    }
}
