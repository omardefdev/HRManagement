using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Services.OrgStructure;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Messaging;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Onboarding;

/// <summary>Who decided the units, and the decision they are recorded under. <paramref name="RootTakesName"/>: the present root takes the name given
/// for its code (an agency's import); without it nothing that exists is changed.</summary>
public sealed record OrgStructureDecision(string ApprovedBy, string Reference, bool RootTakesName);

/// <summary>
/// Makes an agency's units under their parents, by code; a unit that exists is skipped. PLAN-82 (P-6): as the units page does, each new unit
/// gets its version and the hierarchy cache is cleared; only the units made or renamed are published; the paths are computed from the parents,
/// so the units are written in one save.
/// </summary>
public sealed class AgencyOrgStructureProvisioner(
    HRCoreDbContext db,
    OrgUnitIntegrationService integration,
    IOrgUnitVersionService versions,
    IOrgUnitHierarchyCache hierarchyCache)
{
    public async Task<IReadOnlyList<string>> ApplyAsync(
        Guid tenantId,
        AgencyOrgStructureSection orgStructure,
        IList<string> warnings,
        CancellationToken ct = default,
        OrgStructureDecision? decision = null)
    {
        if (orgStructure.Units.Count == 0)
            return Array.Empty<string>();

        // PLAN-69 (P-5): inside the new agency (entered by AgencyProvisioningService for everything after its id exists).
        using (TenantIdFlow.Enter(tenantId))
        {
            var ordered = TopologicalSort(orgStructure.Units);
            await OutboxUnitOfWork.ExecuteAsync(db, async token =>
            {
                var byCode = await db.OrgUnits.Where(o => o.TenantId == tenantId).ToDictionaryAsync(o => o.Code, StringComparer.Ordinal, token);
                var made = new List<OrgUnit>();
                OrgUnit? renamed = null;
                foreach (var def in ordered)
                {
                    var code = def.Code.Trim();
                    if (byCode.TryGetValue(code, out var existing))
                    {
                        warnings.Add($"Org unit {code} already exists — skipped");
                        if (decision is { RootTakesName: true } && existing.ParentId is null && string.IsNullOrWhiteSpace(def.ParentCode)
                            && TakesName(existing, def))
                            renamed = existing;
                        continue;
                    }

                    OrgUnit? parent = null;
                    if (!string.IsNullOrWhiteSpace(def.ParentCode) && !byCode.TryGetValue(def.ParentCode.Trim(), out parent))
                        throw new InvalidOperationException($"Parent org unit {def.ParentCode.Trim()} not found for {code}");

                    var unit = new OrgUnit
                    {
                        TenantId = tenantId,
                        Code = code,
                        NameAr = def.NameAr,
                        NameEn = def.NameEn,
                        ParentId = parent?.Id
                    };
                    unit.MaterializedPath = OrgUnitPathService.PathUnder(parent, unit.Id);
                    db.OrgUnits.Add(unit);
                    byCode[code] = unit;
                    made.Add(unit);
                }

                await db.SaveChangesAsync(token);
                var now = DateTime.UtcNow;
                foreach (var unit in made)
                    await versions.AppendVersionAsync(unit, OrgOperationType.Create, now, decision?.ApprovedBy, decision?.Reference, token);
                if (renamed is not null)
                    await versions.AppendVersionAsync(renamed, OrgOperationType.Rename, now, decision?.ApprovedBy, decision?.Reference, token);
                await integration.PublishManyOrgUnitsChangedAsync(renamed is null ? made : made.Append(renamed), token);
            }, ct);
            hierarchyCache.InvalidateTenant(tenantId);

            return ordered.Select(u => u.Code.Trim()).ToList();
        }
    }

    private static bool TakesName(OrgUnit root, AgencyOrgUnitDef def)
    {
        var nameEn = string.IsNullOrWhiteSpace(def.NameEn) ? root.NameEn : def.NameEn;
        if (root.NameAr == def.NameAr && root.NameEn == nameEn)
            return false;
        root.NameAr = def.NameAr;
        root.NameEn = nameEn;
        return true;
    }

    private static List<AgencyOrgUnitDef> TopologicalSort(IReadOnlyList<AgencyOrgUnitDef> units)
    {
        var byCode = units.ToDictionary(u => u.Code.Trim(), StringComparer.OrdinalIgnoreCase);
        var result = new List<AgencyOrgUnitDef>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Visit(string code)
        {
            if (visited.Contains(code))
                return;
            visited.Add(code);
            if (!byCode.TryGetValue(code, out var unit))
                return;

            if (!string.IsNullOrWhiteSpace(unit.ParentCode))
                Visit(unit.ParentCode.Trim());

            result.Add(unit);
        }

        foreach (var unit in units)
            Visit(unit.Code.Trim());

        return result;
    }
}
