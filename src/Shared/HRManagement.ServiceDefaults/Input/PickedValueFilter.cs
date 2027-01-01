using System.Globalization;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Input;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace HRManagement.ServiceDefaults.Input;

/// <summary>
/// PLAN-85 (P-6): the server's check of every picked field, once for all services. On a POST, PUT or PATCH whose action takes fields with
/// <see cref="HrReferenceAttribute"/> or <see cref="HrLookupAttribute"/> it asks the lists' own source about the values and adds each
/// refusal to <c>ModelState</c> under the field, in Arabic and by the field's name; the action goes on and says so as for any other error
/// (<c>ModelState.IsValid</c>, or <see cref="PickedValueExtensions.FormRefusal"/> on a small form). It runs after the org-scope filter, so
/// a branch's user learns nothing here about another branch, and before <c>[ApiController]</c>'s automatic 400. No answer in time is a
/// refusal. No answer is kept, and none is logged with a value.
/// </summary>
public sealed class PickedValueFilter(
    IPickedValueSource source, IConfiguration configuration, ILogger<PickedValueFilter> logger, TimeProvider? time = null)
    : IAsyncActionFilter, IOrderedFilter
{
    /// <summary>After <c>OrgScopeActionFilter</c> (-3000), before <c>ModelStateInvalidFilter</c> (-2000).</summary>
    public const int FilterOrder = -2500;

    public const string TimeoutKey = "PickedValues:TimeoutSeconds";
    public const int DefaultTimeoutSeconds = 5;

    public int Order => FilterOrder;

    public static string MissingMessage(string field, DateOnly day) =>
        $"{field}: القيمة المختارة غير موجودة أو غير نافذة في {day.ToString(HrLocalTime.DateInputFormat, CultureInfo.InvariantCulture)}.";

    public static string LeftMessage(string field) => $"{field}: انتهت خدمة الموظف المختار. اختر موظفاً على رأس عمله.";

    public static string NotOfEmployeeMessage(string field) => $"{field}: ليست هذه وحدة الموظف الحالية.";

    public static string SameValueMessage(string field, string other) => $"{field}: اختر غير {other}.";

    public static string UnavailableMessage(string field) => $"{field}: تعذّر التحقق من القيمة المختارة الآن. أعد الحفظ بعد قليل.";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var method = context.HttpContext.Request.Method;
        if (context.ActionDescriptor is ControllerActionDescriptor action
            && (HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method))
            && PickedFieldSlots.Of(action.MethodInfo) is { Count: > 0 } slots)
            await CheckAsync(context, action, slots);

        await next();
    }

    private async Task CheckAsync(ActionExecutingContext context, ControllerActionDescriptor action, IReadOnlyList<PickedFieldSlot> slots)
    {
        var arguments = context.ActionArguments;
        var today = HrLocalTime.DayOf((time ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        var checks = new List<(PickedFieldValue Field, PickedQuestion? Question, DateOnly Day)>();
        var results = new PickedValueResults();
        context.HttpContext.Items[PickedValueResults.ItemKey] = results;

        foreach (var field in PickedFieldSlots.Values(slots, arguments, context.ModelState))
        {
            if (field.Slot.Lookup?.NotSameAs is { } other
                && PickedFieldSlots.Sibling(field, other, arguments) is { Value: { } otherValue } sibling
                && Text(otherValue) == Text(field.Value))
            {
                Refuse(context, action, results, field, "same-value", SameValueMessage(field.DisplayName, sibling.DisplayName), null);
                continue;
            }

            if (field.Slot.Lookup is { CheckedByAction: true })
                continue;

            var day = field.Slot.Reference?.AsOf is { } asOf
                ? DayOf(PickedFieldSlots.Sibling(field, asOf, arguments).Value) ?? today
                : today;
            checks.Add((field, QuestionOf(field, day, arguments), day));
        }

        if (checks.Count == 0)
            return;

        var answers = await AskAsync([.. checks.Select(c => c.Question).OfType<PickedQuestion>().Distinct()], context.HttpContext.RequestAborted);
        foreach (var (field, question, day) in checks)
        {
            // A field that follows another, whose parent is empty: there is nothing it could have been chosen from.
            var answer = question is null ? PickedAnswer.Missing : answers.GetValueOrDefault(question, PickedAnswer.Unavailable);
            switch (answer.Verdict)
            {
                case PickedVerdict.Accepted:
                    results.Accepted.Add(new PickedValueResults.Entry(field.Owner, field.Slot.Name, field.Key, answer, null));
                    break;
                case PickedVerdict.Missing:
                    Refuse(context, action, results, field, "missing", MissingMessage(field.DisplayName, day), answer);
                    break;
                case PickedVerdict.Ended:
                    Refuse(context, action, results, field, "not-in-force", MissingMessage(field.DisplayName, day), answer);
                    break;
                case PickedVerdict.Left:
                    Refuse(context, action, results, field, "left-service", LeftMessage(field.DisplayName), answer);
                    break;
                case PickedVerdict.NotOfEmployee:
                    Refuse(context, action, results, field, "not-of-employee", NotOfEmployeeMessage(field.DisplayName), answer);
                    break;
                default:
                    Refuse(context, action, results, field, "unavailable", UnavailableMessage(field.DisplayName), answer);
                    break;
            }
        }
    }

    /// <summary>One limit for all the questions of a request. What is not answered within it, or fails, is left out: the caller refuses it.</summary>
    private async Task<IReadOnlyDictionary<PickedQuestion, PickedAnswer>> AskAsync(IReadOnlyCollection<PickedQuestion> questions, CancellationToken aborted)
    {
        if (questions.Count == 0)
            return new Dictionary<PickedQuestion, PickedAnswer>();

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        limit.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue(TimeoutKey, DefaultTimeoutSeconds))));
        try
        {
            return await source.AskAsync(questions, limit.Token).WaitAsync(limit.Token);
        }
        catch (Exception exception) when (!aborted.IsCancellationRequested)
        {
            logger.LogWarning("The source of the picked values did not answer: {Reason}.", exception.GetType().Name);
            return new Dictionary<PickedQuestion, PickedAnswer>();
        }
    }

    /// <summary>What to ask about a value; null when the field it follows is empty.</summary>
    private static PickedQuestion? QuestionOf(PickedFieldValue field, DateOnly day, IDictionary<string, object?> arguments)
    {
        var value = Text(field.Value);
        if (field.Slot.Reference is { } reference)
            return new PickedQuestion { Reference = reference.Kind, Value = value, AsOf = day };

        var lookup = field.Slot.Lookup!;
        Guid? ofEmployee = null, under = null;
        if (lookup.OfEmployee is { } employeeField)
        {
            ofEmployee = IdOf(PickedFieldSlots.Sibling(field, employeeField, arguments).Value);
            if (ofEmployee is null)
                return null;
        }

        if (lookup.Under is { } unitField)
        {
            under = IdOf(PickedFieldSlots.Sibling(field, unitField, arguments).Value);
            if (under is null)
                return null;
        }

        return new PickedQuestion { Lookup = lookup.Kind, Value = value, InService = lookup.InService, OfEmployee = ofEmployee, Under = under };
    }

    private void Refuse(
        ActionExecutingContext context, ControllerActionDescriptor action, PickedValueResults results, PickedFieldValue field,
        string reason, string message, PickedAnswer? answer)
    {
        logger.LogInformation("A picked value was refused: {Service} {Action} {Field} {Reason}.",
            action.ControllerTypeInfo.Assembly.GetName().Name, $"{action.ControllerName}.{action.ActionName}", field.Slot.Name, reason);
        if (context.ModelState.TryGetValue(field.Key, out var entry) && entry.Errors.Any(e => e.ErrorMessage == message))
            return;
        context.ModelState.AddModelError(field.Key, message);
        if (answer is not null)
            results.Refused.Add(new PickedValueResults.Entry(field.Owner, field.Slot.Name, field.Key, answer, message));
    }

    private static string Text(object value) => value switch
    {
        Guid id => id.ToString("D"),
        string text => text.Trim(),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
    };

    private static Guid? IdOf(object? value) => value switch
    {
        Guid id when id != Guid.Empty => id,
        string text when Guid.TryParse(text, out var id) && id != Guid.Empty => id,
        _ => null
    };

    private static DateOnly? DayOf(object? value) => value switch
    {
        DateOnly day when day != default => day,
        DateTime at when at != default => HrLocalTime.DayOf(at),
        DateTimeOffset at when at != default => HrLocalTime.DayOf(at.UtcDateTime),
        _ => null
    };
}

/// <summary>What the filter found in this request, for the action.</summary>
internal sealed class PickedValueResults
{
    public static readonly object ItemKey = new();

    /// <param name="Owner">The object the field is a property of; null for an action's parameter.</param>
    internal sealed record Entry(object? Owner, string Field, string Key, PickedAnswer Answer, string? Message);

    public List<Entry> Accepted { get; } = [];

    public List<Entry> Refused { get; } = [];
}

public static class PickedValueFilterRegistration
{
    /// <summary>Registers the filter for every MVC action of the service, and who answers it.</summary>
    public static IServiceCollection AddPickedValueFilter<TSource>(this IServiceCollection services)
        where TSource : class, IPickedValueSource
    {
        services.TryAddScoped<IPickedValueSource, TSource>();
        services.TryAddScoped<PickedValueFilter>();
        services.Configure<MvcOptions>(options =>
        {
            if (!options.Filters.OfType<ServiceFilterAttribute>().Any(f => f.ServiceType == typeof(PickedValueFilter)))
                options.Filters.AddService<PickedValueFilter>(PickedValueFilter.FilterOrder);
        });
        return services;
    }
}
