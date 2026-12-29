using HRManagement.ServiceDefaults.Integration;

namespace HRManagement.TestSupport.Integration;

/// <summary>
/// PLAN-81: a declared stand-in for HR.Core's by-ids lookup. It knows every employee it is told of (<see cref="Know"/>), or everybody with no
/// unit while <see cref="KnowsEverybody"/>; <see cref="Unavailable"/> throws like an unreachable HR.Core. The real lookup is proved on the stack.
/// </summary>
public sealed class FakeHrCoreLookupClient : IHrCoreLookupClient
{
    private readonly Dictionary<Guid, HrCoreLookupItem> _employees = [];
    private readonly Dictionary<Guid, HrCoreLookupItem> _units = [];

    public bool Unavailable { get; set; }

    public bool KnowsEverybody { get; init; }

    public List<IReadOnlyList<Guid>> Requests { get; } = [];

    public FakeHrCoreLookupClient Know(Guid employeeId, string name, Guid? orgUnitId = null, string? unitName = null)
    {
        _employees[employeeId] = new HrCoreLookupItem(employeeId, name, unitName, orgUnitId);
        if (orgUnitId is { } unit)
            _units[unit] = new HrCoreLookupItem(unit, unitName ?? "وحدة", null);
        return this;
    }

    public Task<IReadOnlyList<HrCoreLookupItem>> GetEmployeesByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken ct = default) => Answer(ids, _employees);

    public Task<IReadOnlyList<HrCoreLookupItem>> GetOrgUnitsByIdsAsync(IReadOnlyList<Guid> ids, CancellationToken ct = default) => Answer(ids, _units);

    private Task<IReadOnlyList<HrCoreLookupItem>> Answer(IReadOnlyList<Guid> ids, Dictionary<Guid, HrCoreLookupItem> known)
    {
        ArgumentNullException.ThrowIfNull(ids);
        lock (Requests)
            Requests.Add(ids);
        if (Unavailable)
            throw new HttpRequestException("HR.Core's lookup is unavailable (fake)");
        IReadOnlyList<HrCoreLookupItem> items = ids.Distinct()
            .Select(id => known.TryGetValue(id, out var item) ? item : KnowsEverybody ? new HrCoreLookupItem(id, "موظف", null) : null)
            .OfType<HrCoreLookupItem>().ToList();
        return Task.FromResult(items);
    }
}
