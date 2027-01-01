using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HRManagement.ServiceDefaults.Input;

/// <summary>PLAN-85 (P-6): what an action says about the filter's findings.</summary>
public static class PickedValueExtensions
{
    private const string UnreadableValue = "القيمة المكتوبة غير مقروءة.";

    /// <summary>
    /// The sentences of an invalid <c>ModelState</c>, for a small form that answers with <c>TempData["Error"]</c> and a redirect; null when
    /// everything posted is accepted.
    /// </summary>
    public static string? FormRefusal(this ControllerBase controller)
    {
        if (controller.ModelState.IsValid)
            return null;
        var sentences = controller.ModelState.Values
            .SelectMany(entry => entry.Errors)
            .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? UnreadableValue : error.ErrorMessage)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return sentences.Count == 0 ? UnreadableValue : string.Join(" ", sentences);
    }

    /// <summary>
    /// D-85-3: what a record already holds stays acceptable while it is not changed. Takes back the refusal of a code that is no longer in
    /// force, or of a person who has left, when the posted value is the stored one. A value that names nothing stays refused, and so does
    /// one whose source did not answer.
    /// </summary>
    public static void KeepPicked<TModel, TValue>(
        this ControllerBase controller, TModel model, Expression<Func<TModel, TValue>> field, TValue? stored)
        where TModel : class
    {
        if (PickedFieldSlots.IsEmpty(stored) || Find(controller, model, field, results => results.Refused) is not { } refusal
            || refusal.Answer.Verdict is not (PickedVerdict.Ended or PickedVerdict.Left)
            || !Same(field.Compile()(model), stored))
            return;

        var state = controller.ModelState;
        if (!state.TryGetValue(refusal.Key, out var entry))
            return;
        var others = entry.Errors.Where(e => e.ErrorMessage != refusal.Message).ToList();
        var (raw, attempted) = (entry.RawValue, entry.AttemptedValue);
        state.Remove(refusal.Key);
        state.SetModelValue(refusal.Key, raw, attempted);
        foreach (var other in others)
            state.TryAddModelError(refusal.Key, other.ErrorMessage);
        if (others.Count == 0)
            state.MarkFieldValid(refusal.Key);
    }

    /// <summary>The condition of the regime's change an accepted field holds, as the source answered it in this request; null otherwise.</summary>
    public static string? PickedCondition<TModel, TValue>(this ControllerBase controller, TModel model, Expression<Func<TModel, TValue>> field)
        where TModel : class =>
        Find(controller, model, field, results => results.Accepted)?.Answer.ConditionCode;

    private static PickedValueResults.Entry? Find<TModel, TValue>(
        ControllerBase controller, TModel model, Expression<Func<TModel, TValue>> field,
        Func<PickedValueResults, List<PickedValueResults.Entry>> from)
        where TModel : class
    {
        var body = field.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : field.Body;
        if (body is not MemberExpression { Member: PropertyInfo property, Expression: ParameterExpression })
            throw new ArgumentException("Name one property of the model itself.", nameof(field));
        return controller.ControllerContext.HttpContext?.Items[PickedValueResults.ItemKey] is PickedValueResults results
            ? from(results).FirstOrDefault(e => ReferenceEquals(e.Owner, model) && e.Field == property.Name)
            : null;
    }

    private static bool Same<TValue>(TValue? posted, TValue? stored) =>
        posted is string left && stored is string right
            ? string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase)
            : EqualityComparer<TValue?>.Default.Equals(posted, stored);
}
