using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.ServiceDefaults.Input;

/// <summary>
/// PLAN-85 (P-6): the picked values of a service other than HR.Core, asked of the pickers' own endpoints (<c>api/lookup</c>, scope
/// <c>hr-core.lookup</c>), past their cache: what is offered and what is accepted have one source. The questions go side by side; one that
/// fails, or whose answer lacks what was asked (an older HR.Core), is <see cref="PickedVerdict.Unavailable"/> and the others stand.
/// The agency travels with the call (<c>ForwardTenantHandler</c>).
/// </summary>
public sealed class HrCorePickedValueSource(IHttpClientFactory httpClientFactory) : IPickedValueSource
{
    public const string HttpClientName = "HrCorePickedValues";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record ByIdsRequest(IReadOnlyList<Guid> Ids, bool Fresh);

    private sealed record Item(Guid Id, bool? InService);

    private sealed record Page(IReadOnlyList<Item>? Items);

    private sealed record ReferenceItem(string Code, bool? InForce);

    private sealed record Transition(string Id, string ConditionCode);

    private sealed record TransitionPage(IReadOnlyList<Transition>? Items);

    public async Task<IReadOnlyDictionary<PickedQuestion, PickedAnswer>> AskAsync(
        IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        if (client.BaseAddress is null)
            throw new InvalidOperationException($"{HttpClientName} has no base address; register it with {nameof(HrCoreEndpoint)} ({HrCoreEndpoint.Key}).");

        var groups = new List<Task<Dictionary<PickedQuestion, PickedAnswer>>>();
        foreach (var chunk in questions.Where(q => q.Lookup == HrLookupKind.Employee).Chunk(SearchFilterBase.LookupMaxPageSize))
            groups.Add(GuardedAsync(() => EmployeesAsync(client, chunk, ct)));
        foreach (var chunk in questions.Where(q => q is { Lookup: HrLookupKind.OrgUnit, OfEmployee: null, Under: null }).Chunk(SearchFilterBase.LookupMaxPageSize))
            groups.Add(GuardedAsync(() => UnitsAsync(client, chunk, ct)));
        foreach (var group in questions.Where(q => q is { Lookup: HrLookupKind.OrgUnit, OfEmployee: not null }).GroupBy(q => q.OfEmployee!.Value))
            groups.Add(GuardedAsync(() => UnitOfEmployeeAsync(client, group.Key, [.. group], ct)));
        foreach (var group in questions.Where(q => q is { Lookup: HrLookupKind.RegimeTransition, OfEmployee: not null }).GroupBy(q => q.OfEmployee!.Value))
            groups.Add(GuardedAsync(() => TransitionsAsync(client, group.Key, [.. group], ct)));
        foreach (var question in questions.Where(q => q.Reference is not null))
            groups.Add(GuardedAsync(() => ReferenceAsync(client, question, ct)));

        return (await Task.WhenAll(groups)).SelectMany(answers => answers).ToDictionary(a => a.Key, a => a.Value);
    }

    /// <summary>A failure of one question leaves it unanswered; the others keep their answers.</summary>
    private static async Task<Dictionary<PickedQuestion, PickedAnswer>> GuardedAsync(Func<Task<Dictionary<PickedQuestion, PickedAnswer>>> ask)
    {
        try
        {
            return await ask();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static async Task<Dictionary<PickedQuestion, PickedAnswer>> EmployeesAsync(
        HttpClient client, IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct)
    {
        var known = await ByIdsAsync(client, "api/lookup/employees/by-ids", questions, ct);
        return questions.ToDictionary(q => q, q =>
            q.Id is not { } id || !known.TryGetValue(id, out var employee) ? PickedAnswer.Missing
            : !q.InService ? PickedAnswer.Accepted
            : employee.InService switch { true => PickedAnswer.Accepted, false => PickedAnswer.Left, null => PickedAnswer.Unavailable });
    }

    private static async Task<Dictionary<PickedQuestion, PickedAnswer>> UnitsAsync(
        HttpClient client, IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct)
    {
        var known = await ByIdsAsync(client, "api/lookup/org-units/by-ids", questions, ct);
        return questions.ToDictionary(q => q, q => q.Id is { } id && known.ContainsKey(id) ? PickedAnswer.Accepted : PickedAnswer.Missing);
    }

    private static async Task<Dictionary<Guid, Item>> ByIdsAsync(
        HttpClient client, string path, IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct)
    {
        var ids = questions.Select(q => q.Id).OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
            return [];
        using var response = await client.PostAsJsonAsync(path, new ByIdsRequest(ids, Fresh: true), JsonOptions, ct);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<Page>(JsonOptions, ct);
        return (page?.Items ?? throw new JsonException("The lookup's answer has no items.")).ToDictionary(i => i.Id);
    }

    private static async Task<Dictionary<PickedQuestion, PickedAnswer>> UnitOfEmployeeAsync(
        HttpClient client, Guid employeeId, IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct)
    {
        var page = await client.GetFromJsonAsync<Page>($"api/lookup/org-units?ofEmployee={employeeId:D}", JsonOptions, ct);
        var units = (page?.Items ?? throw new JsonException("The lookup's answer has no items.")).Select(i => i.Id).ToList();
        // One unit or none: more means an HR.Core that does not know the question and listed them all.
        if (units.Count > 1)
            return [];
        return questions.ToDictionary(q => q, q => q.Id is { } id && units.Contains(id) ? PickedAnswer.Accepted : PickedAnswer.NotOfEmployee);
    }

    private static async Task<Dictionary<PickedQuestion, PickedAnswer>> TransitionsAsync(
        HttpClient client, Guid employeeId, IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct)
    {
        var page = await client.GetFromJsonAsync<TransitionPage>($"api/lookup/regime-transitions?ofEmployee={employeeId:D}", JsonOptions, ct);
        var changes = page?.Items ?? throw new JsonException("The lookup's answer has no items.");
        return questions.ToDictionary(q => q, q =>
            changes.FirstOrDefault(c => string.Equals(c.Id, q.Value, StringComparison.OrdinalIgnoreCase)) is { } change
                ? new PickedAnswer(PickedVerdict.Accepted, change.ConditionCode)
                : PickedAnswer.Missing);
    }

    private static async Task<Dictionary<PickedQuestion, PickedAnswer>> ReferenceAsync(HttpClient client, PickedQuestion question, CancellationToken ct)
    {
        var day = question.AsOf?.ToString(HrLocalTime.DateInputFormat, CultureInfo.InvariantCulture);
        var path = $"{HrCoreReferenceClient.PathFor(question.Reference!.Value.ToString(), question.Value)}?asOf={day}&includeEnded=true";
        using var response = await client.GetAsync(path, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new() { [question] = PickedAnswer.Missing };
        response.EnsureSuccessStatusCode();
        var item = await response.Content.ReadFromJsonAsync<ReferenceItem>(JsonOptions, ct);
        return new()
        {
            [question] = item?.InForce switch { true => PickedAnswer.Accepted, false => PickedAnswer.Ended, null => PickedAnswer.Unavailable }
        };
    }
}

public static class HrCorePickedValuesExtensions
{
    /// <summary>
    /// The filter of picked values and its S2S client (scope <c>hr-core.lookup</c>; the URL is required, PLAN-37). The client writes no log
    /// line of its own: its addresses hold what the user chose. A host without a configuration gets the source that refuses.
    /// </summary>
    public static IServiceCollection AddHrCorePickedValues(this IServiceCollection services, IConfiguration? configuration)
    {
        if (configuration is null)
            return services.AddPickedValueFilter<UnavailablePickedValueSource>();

        services.AddServiceEndpointWarnings();
        services.AddServiceAuthenticatedClient(HrCorePickedValueSource.HttpClientName, HrCoreEndpoint.RequireBaseUri(configuration))
            .RemoveAllLoggers();
        return services.AddPickedValueFilter<HrCorePickedValueSource>();
    }
}
