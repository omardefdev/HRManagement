using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HRManagement.SharedKernel.Legal;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.Legal;

/// <summary>PLAN-85 (P-5): a regime an employee's present one may change to, and the condition of the change.</summary>
public sealed record RegimeChange(string RegimeId, string RegimeName, string ConditionCode)
{
    /// <summary>«النظام — الشرط»: what every list shows.</summary>
    public string Label => $"{RegimeName} — {ServiceRegimeTransitionRules.ConditionName(ConditionCode)}";
}

/// <summary>SYR-003: validates service regime assignment and benefit plan legal bindings.</summary>
public sealed class ServiceRegimeValidator(
    HRCoreDbContext db,
    Recruitment.RecruitmentLegalSourceValidator legalSourceValidator)
{
    public async Task<string?> ValidateAssignableAsync(string? legalRegimeId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(legalRegimeId))
            return null;

        var regime = await db.LegalRegimes
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.LegalRegimeId == legalRegimeId, ct);

        if (regime is null)
            return ServiceRegimeRules.NotFoundMessage;

        if (!regime.IsEffectiveOn(DateTime.UtcNow))
            return ServiceRegimeRules.NotActiveMessage;

        if (ServiceRegimeRules.RequiresResolvedLegislation(regime.LegalRegimeId)
            && string.IsNullOrWhiteSpace(regime.ResolvedLegalSourceId))
            return ServiceRegimeRules.MissingLegislationLinkMessage;

        return null;
    }

    /// <summary>PLAN-82: the regimes a person may be given today, by their names — what every form offers.</summary>
    public async Task<IReadOnlyList<(string Id, string Name)>> AssignableAsync(CancellationToken ct = default)
    {
        var assignable = new List<(string, string)>();
        foreach (var regime in await db.LegalRegimes.AsNoTracking().OrderBy(r => r.LegalRegimeId).Select(r => new { r.LegalRegimeId, r.RegimeName }).ToListAsync(ct))
        {
            if (await ValidateAssignableAsync(regime.LegalRegimeId, ct) is null)
                assignable.Add((regime.LegalRegimeId, regime.RegimeName));
        }

        return assignable;
    }

    /// <summary>
    /// PLAN-85 (P-5): the changes a regime allows (SYR-007's rules) to regimes that may be given today — one body for the request's form, the
    /// pickers' list and the server's check. None for an employee without a regime: his first one is an assignment, not a change.
    /// </summary>
    public async Task<IReadOnlyList<RegimeChange>> ChangesFromAsync(string? presentRegimeId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(presentRegimeId))
            return [];
        var assignable = await AssignableAsync(ct);
        return [.. from change in ServiceRegimeTransitionRules.GetAllowedTransitions()
                   where string.Equals(change.From, presentRegimeId, StringComparison.OrdinalIgnoreCase)
                   join regime in assignable on change.To equals regime.Id
                   select new RegimeChange(regime.Id, regime.Name, change.Condition)];
    }

    /// <summary>
    /// The employee's present regime by its name — that of his open record (<see cref="ServiceRegimeRequests.OpenRecord"/>) — and the changes
    /// it allows.
    /// </summary>
    public async Task<(string? PresentName, IReadOnlyList<RegimeChange> Changes)> ChangesOfEmployeeAsync(Guid employeeId, CancellationToken ct = default)
    {
        var records = await db.EmploymentRecords.AsNoTracking().Where(r => r.EmployeeId == employeeId && r.EndDate == null).ToListAsync(ct);
        if (ServiceRegimeRequests.OpenRecord(records)?.LegalRegimeId is not { } present)
            return (null, []);
        var name = await db.LegalRegimes.AsNoTracking().Where(r => r.LegalRegimeId == present).Select(r => r.RegimeName).FirstOrDefaultAsync(ct);
        return (name ?? present, await ChangesFromAsync(present, ct));
    }

    public Task<string?> ValidateBenefitPlanLegalSourceAsync(string? legalSourceId, CancellationToken ct = default) =>
        legalSourceValidator.ValidateOptionalAsync(legalSourceId, ct);
}
