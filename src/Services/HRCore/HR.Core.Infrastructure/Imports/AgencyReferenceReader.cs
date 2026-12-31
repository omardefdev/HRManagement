using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Services.Establishment;
using HR.Core.Infrastructure.Services.Legal;
using HRManagement.ServiceDefaults.Localization;
using HRManagement.SharedKernel.MasterData;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Imports;

/// <summary>Payroll did not answer: the check or the template stops with a sentence, and nothing is guessed.</summary>
public sealed class PayrollNotAnsweringException() : Exception("Payroll could not be asked for a pay grade.");

/// <summary>PLAN-82 (P-6): reads what the agency holds and what its rules accept, for the check, for a step of the application and for the template.</summary>
public sealed class AgencyReferenceReader(
    HRCoreDbContext db,
    ServiceRegimeValidator regimes,
    EstablishmentReferenceValidator grades,
    IReferenceDataProvider referenceData,
    IPayrollGradeLookup payroll)
{
    public static DateOnly Today() => DateOnly.FromDateTime(HrLocalTime.ToLocal(DateTime.UtcNow, HrLocalTime.Zone));

    /// <summary>
    /// The reference for rows with these grades and these people. <paramref name="askPayroll"/>: the salary scale in force is asked once for each
    /// grade (<see cref="PayrollNotAnsweringException"/> when it does not answer); without it the reference of grades alone decides.
    /// </summary>
    public async Task<AgencyReference> ReadAsync(
        IReadOnlyCollection<string> gradeCodes, IReadOnlyCollection<string> peopleHashes, bool askPayroll, CancellationToken ct)
    {
        var today = Today();
        var people = await db.Employees.AsNoTracking()
            .Where(e => e.NationalIdHash != null && peopleHashes.Contains(e.NationalIdHash))
            .Select(e => new { e.Id, Hash = e.NationalIdHash!, e.CurrentStatus }).ToListAsync(ct);
        return new AgencyReference(
            today,
            await UnitsAsync(ct),
            await JobsAsync(ct),
            await RegimesAsync(ct),
            await GradesAsync(gradeCodes, today, askPayroll, ct),
            people.ToDictionary(p => p.Hash, p => new KnownPerson(p.Id, !EmploymentStatusRules.IsTerminal(p.CurrentStatus)), StringComparer.Ordinal));
    }

    public async Task<IReadOnlyDictionary<string, KnownUnit>> UnitsAsync(CancellationToken ct)
    {
        var units = await db.OrgUnits.AsNoTracking().Select(u => new { u.Id, u.Code, u.NameAr, u.NameEn, u.ParentId }).ToListAsync(ct);
        var byId = units.ToDictionary(u => u.Id);
        var known = new Dictionary<string, KnownUnit>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in units)
        {
            var depth = 1;
            for (var above = unit.ParentId; above is { } id && byId.TryGetValue(id, out var parent) && depth <= OrgUnitPathService.MaxDepth; above = parent.ParentId)
                depth++;
            var parentCode = unit.ParentId is { } parentId && byId.TryGetValue(parentId, out var direct) ? direct.Code : null;
            known.TryAdd(unit.Code, new KnownUnit(unit.Id, unit.Code, unit.NameAr, unit.NameEn, parentCode, depth));
        }

        return known;
    }

    public async Task<IReadOnlyDictionary<string, KnownJob>> JobsAsync(CancellationToken ct)
    {
        var known = new Dictionary<string, KnownJob>(StringComparer.OrdinalIgnoreCase);
        foreach (var job in await db.JobCatalogEntries.AsNoTracking().Where(j => j.IsActive).OrderBy(j => j.JobCode).ToListAsync(ct))
            known.TryAdd(job.JobCode, new KnownJob(job.TitleAr, job.GradeCode, job.OccupationalGroup));
        return known;
    }

    /// <summary>The regimes an employee can be given today: the lists of the template and of the employee's form.</summary>
    public async Task<IReadOnlyList<(string Id, string Name)>> AssignableRegimesAsync(CancellationToken ct)
    {
        var assignable = new List<(string, string)>();
        foreach (var regime in await db.LegalRegimes.AsNoTracking().OrderBy(r => r.LegalRegimeId).Select(r => new { r.LegalRegimeId, r.RegimeName }).ToListAsync(ct))
        {
            if (await regimes.ValidateAssignableAsync(regime.LegalRegimeId, ct) is null)
                assignable.Add((regime.LegalRegimeId, regime.RegimeName));
        }

        return assignable;
    }

    /// <summary>The active grades that the reference and the salary scale both accept: what the template offers.</summary>
    public async Task<IReadOnlyList<(string Code, string Name)>> AcceptedGradesAsync(CancellationToken ct)
    {
        var entries = await referenceData.ListActiveAsync(CatalogKind.Grade, ct);
        var verdicts = await GradesAsync([.. entries.Select(e => e.Code)], Today(), askPayroll: true, ct);
        return [.. entries.Where(e => verdicts[e.Code] is null).OrderBy(e => e.Code, StringComparer.Ordinal).Select(e => (e.Code, e.NameAr))];
    }

    private async Task<IReadOnlyDictionary<string, string?>> RegimesAsync(CancellationToken ct)
    {
        var verdicts = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in await db.LegalRegimes.AsNoTracking().Select(r => r.LegalRegimeId).ToListAsync(ct))
            verdicts[id] = await regimes.ValidateAssignableAsync(id, ct);
        return verdicts;
    }

    private async Task<IReadOnlyDictionary<string, string?>> GradesAsync(
        IReadOnlyCollection<string> codes, DateOnly today, bool askPayroll, CancellationToken ct)
    {
        var verdicts = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var code in codes.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (code.Length > EmploymentRecordGradeLimit || await grades.ValidateGradeCodeAsync(code, null, ct) is not null)
                verdicts[code] = AgencyImportRules.GradeUnknown;
            else if (!askPayroll)
                verdicts[code] = null;
            else
                verdicts[code] = await payroll.GetAsync(code, today, ct) switch
                {
                    PayrollGradeLookupResult.Found => null,
                    PayrollGradeLookupResult.NotFound => AgencyImportRules.GradeNotInScale,
                    _ => throw new PayrollNotAnsweringException()
                };
        }

        return verdicts;
    }

    private const int EmploymentRecordGradeLimit = Domain.Entities.EmploymentRecord.GradeCodeMaxLength;
}
