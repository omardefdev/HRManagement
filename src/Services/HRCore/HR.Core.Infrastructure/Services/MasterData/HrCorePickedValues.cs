using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.MasterData;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Services.MasterData;

/// <summary>
/// PLAN-85 (P-6): the picked values of HR.Core's own forms, answered from its own database by the rules the pickers' lists follow. The
/// agency's filter is the context's; a branch's user has passed the org-scope filter before it.
/// </summary>
public sealed class HrCorePickedValues(HRCoreDbContext db, IReferenceDataProvider referenceData, ServiceRegimeValidator regimes) : IPickedValueSource
{
    public async Task<IReadOnlyDictionary<PickedQuestion, PickedAnswer>> AskAsync(
        IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct = default)
    {
        var answers = new Dictionary<PickedQuestion, PickedAnswer>();
        await EmployeesAsync([.. questions.Where(q => q.Lookup == HrLookupKind.Employee)], answers, ct);
        await UnitsAsync([.. questions.Where(q => q.Lookup == HrLookupKind.OrgUnit)], answers, ct);
        foreach (var question in questions.Where(q => q is { Lookup: HrLookupKind.RegimeTransition, OfEmployee: not null }))
        {
            var (_, changes) = await regimes.ChangesOfEmployeeAsync(question.OfEmployee!.Value, ct);
            answers[question] = changes.FirstOrDefault(c => string.Equals(c.RegimeId, question.Value, StringComparison.OrdinalIgnoreCase)) is { } change
                ? new PickedAnswer(PickedVerdict.Accepted, change.ConditionCode)
                : PickedAnswer.Missing;
        }

        foreach (var question in questions.Where(q => q is { Reference: not null, AsOf: not null }))
        {
            var entry = await referenceData.GetByCodeAsync(question.Reference!.Value, question.Value, ct);
            answers[question] = entry is null ? PickedAnswer.Missing
                : ReferenceDataLifecycleService.IsEffectiveOn(entry, question.AsOf!.Value) ? PickedAnswer.Accepted
                : PickedAnswer.Ended;
        }

        return answers;
    }

    private async Task EmployeesAsync(List<PickedQuestion> questions, Dictionary<PickedQuestion, PickedAnswer> answers, CancellationToken ct)
    {
        if (questions.Count == 0)
            return;
        var ids = questions.Select(q => q.Id).OfType<Guid>().Distinct().ToList();
        var known = await db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.CurrentStatus }).ToDictionaryAsync(e => e.Id, e => e.CurrentStatus, ct);
        foreach (var question in questions)
        {
            answers[question] = question.Id is not { } id || !known.TryGetValue(id, out var status) ? PickedAnswer.Missing
                : question.InService && EmploymentStatusRules.IsTerminal(status) ? PickedAnswer.Left
                : PickedAnswer.Accepted;
        }
    }

    private async Task UnitsAsync(List<PickedQuestion> questions, Dictionary<PickedQuestion, PickedAnswer> answers, CancellationToken ct)
    {
        if (questions.Count == 0)
            return;
        var ids = questions.SelectMany(q => new[] { q.Id, q.Under }).OfType<Guid>().Distinct().ToList();
        var paths = await db.OrgUnits.AsNoTracking().Where(o => ids.Contains(o.Id)).Select(o => new { o.Id, o.MaterializedPath }).ToDictionaryAsync(o => o.Id, o => o.MaterializedPath, ct);
        var employees = questions.Select(q => q.OfEmployee).OfType<Guid>().Distinct().ToList();
        var unitOf = employees.Count == 0
            ? []
            : await db.Employees.AsNoTracking().Where(e => employees.Contains(e.Id)).Select(e => new { e.Id, e.PrimaryOrgUnitId }).ToDictionaryAsync(e => e.Id, e => e.PrimaryOrgUnitId, ct);
        foreach (var question in questions)
        {
            answers[question] = question.Id is not { } id || !paths.TryGetValue(id, out var path) ? PickedAnswer.Missing
                : question.OfEmployee is { } employee && unitOf.GetValueOrDefault(employee) != id ? PickedAnswer.NotOfEmployee
                : question.Under is { } above && !IsUnder(id, path, above, paths) ? PickedAnswer.Missing
                : PickedAnswer.Accepted;
        }
    }

    /// <summary>The unit itself, or one below it by the stored path: the rule of <c>org-units?under=</c>.</summary>
    private static bool IsUnder(Guid id, string path, Guid above, Dictionary<Guid, string> paths)
    {
        if (id == above)
            return true;
        if (!paths.TryGetValue(above, out var abovePath))
            return false;
        return path.StartsWith(string.IsNullOrEmpty(abovePath) ? $"/{above:D}/" : abovePath, StringComparison.Ordinal);
    }
}
