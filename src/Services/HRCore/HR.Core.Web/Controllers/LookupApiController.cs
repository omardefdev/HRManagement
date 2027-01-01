using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Services.Legal;
using HR.Core.Web.ViewModels;
using HR.Core.Domain.Entities;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Localization;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.SharedKernel.MasterData;
using HRManagement.SharedKernel.ViewModels;

namespace HR.Core.Web.Controllers;

[Route("api/lookup")]
[ApiController]
[ValidateRequestOriginAntiForgery]
[Authorize(Policy = HrManagementPolicies.HrCoreLookup)]
// PLAN-51 (§4, P-6): replaces the module filter's name list; it names the class policy every action here already requires.
[ModulePolicyOverride(HrManagementPolicies.HrCoreLookup)]
[OrgScoped(typeof(Employee), OutOfScope = OrgScopeAnswer.Forbid)]
public class LookupApiController(
    HRCoreDbContext context,
    HR.Core.Infrastructure.OrgScopeService orgScope,
    IMemoryCache memoryCache,
    IConfiguration configuration,
    ITenantContext tenantContext,
    IReferenceDataProvider referenceData,
    HR.Core.Infrastructure.Services.Establishment.EstablishmentReferenceValidator referenceValidator) : ControllerBase
{
    private const int MinSearchLength = 2;
    private const int DefaultCacheSeconds = 120;

    /// <summary>PLAN-85 (P-5): what an option says of a person who has left.</summary>
    public const string LeftService = "انتهت خدمته";

    /// <summary>PLAN-85 (P-5): what an option says of a frozen position.</summary>
    public const string FrozenPosition = "مجمد";

    public sealed record LookupItemDto(Guid Id, string Label, string? Sublabel)
    {
        /// <summary>
        /// PLAN-81 (P-6, REL-004 by addition): the employee's unit, in the employees' by-ids answer only — its name is already there as
        /// <see cref="Sublabel"/>. Records.Archive keeps it as the snapshot of an employee it has not heard of.
        /// </summary>
        public Guid? OrgUnitId { get; init; }

        /// <summary>PLAN-85 (P-5): whether the employee is in service, in the answers about one employee or a list of ids.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? InService { get; init; }

        /// <summary>
        /// PLAN-85 (P-5): the units above this one that the caller may see, from the top («أ / ب»), in the units' list only: one name stands
        /// under every branch.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Above { get; init; }
    }

    public sealed record LookupPageDto(IReadOnlyList<LookupItemDto> Items, bool HasMore);

    // PLAN-52: a by-ids lookup answers the ids in scope only (list semantics), so its ids are not keys the filter refuses.
    public sealed record LookupByIdsRequest(
        [property: NotOrgScopeKey("a by-ids lookup returns the ids inside the scope only, filtered in the action")] IReadOnlyList<Guid> Ids)
    {
        /// <summary>PLAN-85 (P-5): read the database, not the cache: the server's check of a picked value.</summary>
        public bool Fresh { get; init; }
    }

    [HttpGet("employees")]
    public async Task<ActionResult<LookupPageDto>> SearchEmployees(
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool inService = false,
        CancellationToken ct = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = Math.Clamp(pageSize, 1, SearchFilterBase.LookupMaxPageSize);
        var skip = (page - 1) * pageSize;

        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }

        var query = context.Employees.AsNoTracking().AsQueryable();
        // PLAN-85 (P-5): who has left is offered only where the form may name him, and then he is marked.
        var left = EmploymentStatusRules.TerminalStatuses.ToArray();
        if (inService)
            query = query.Where(e => !left.Contains(e.CurrentStatus));
        if (scope.MustFilter)
            query = query.Where(e => e.PrimaryOrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(e.PrimaryOrgUnitId.Value));

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            if (term.Length < MinSearchLength)
                return Ok(new LookupPageDto([], HasMore: false));

            var normalized = ArabicTextNormalizer.Normalize(term);
            if (NationalIdSearch.LooksLikeNationalId(term))
            {
                var hash = NationalIdSearch.ComputeHash(term);
                query = query.Where(e => e.NationalIdHash == hash);
            }
            else
            {
                query = query.Where(e =>
                    e.FullNameNormalized.Contains(normalized) ||
                    e.FullName.Contains(term) ||
                    e.FirstName.Contains(term) ||
                    e.LastName.Contains(term));
            }
        }

        var found = await query
            .OrderBy(e => e.FullNameNormalized)
            .ThenBy(e => e.FullName)
            .ThenBy(e => e.Id)
            .Skip(skip)
            .Take(pageSize + 1)
            .Select(e => new { e.Id, e.FullName, Unit = e.PrimaryOrgUnit != null ? e.PrimaryOrgUnit.NameAr : null, e.CurrentStatus })
            .ToListAsync(ct);
        var items = found
            .Select(e => new LookupItemDto(e.Id, e.FullName,
                !EmploymentStatusRules.IsTerminal(e.CurrentStatus) ? e.Unit : e.Unit is null ? LeftService : $"{e.Unit} — {LeftService}"))
            .ToList();

        var hasMore = items.Count > pageSize;
        if (hasMore) items.RemoveAt(items.Count - 1);

        return Ok(new LookupPageDto(items, hasMore));
    }

    [HttpGet("employees/{id:guid}")]
    public async Task<ActionResult<LookupItemDto>> GetEmployee(Guid id, CancellationToken ct)
    {
        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }

        var employee = await context.Employees
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new { e.Id, e.FullName, Sublabel = e.PrimaryOrgUnit != null ? e.PrimaryOrgUnit.NameAr : null, e.PrimaryOrgUnitId, e.CurrentStatus })
            .FirstOrDefaultAsync(ct);

        if (employee is null) return NotFound();
        if (this.ForbidIfOrgUnitOutOfScope(scope, employee.PrimaryOrgUnitId, "Employee", id.ToString("D")) is not null)
            return Forbid();
        return Ok(new LookupItemDto(employee.Id, employee.FullName, employee.Sublabel) { InService = !EmploymentStatusRules.IsTerminal(employee.CurrentStatus) });
    }

    [HttpPost("employees/by-ids")]
    public async Task<ActionResult<LookupPageDto>> GetEmployeesByIds(
        [FromBody] LookupByIdsRequest? request,
        CancellationToken ct = default)
    {
        if (request?.Ids is null || request.Ids.Count == 0)
            return Ok(new LookupPageDto([], HasMore: false));
        if (request.Ids.Count > SearchFilterBase.LookupMaxPageSize)
            return BadRequest($"Maximum {SearchFilterBase.LookupMaxPageSize} ids per request.");

        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }

        var tenantKey = tenantContext.TenantId?.ToString("N") ?? "none";
        var cacheSeconds = configuration.GetValue("Lookup:CacheSeconds", DefaultCacheSeconds);
        var cacheTtl = TimeSpan.FromSeconds(cacheSeconds);
        var distinctIds = request.Ids.Distinct().ToList();
        var items = new List<LookupItemDto>();
        var missingIds = new List<Guid>();

        foreach (var id in distinctIds)
        {
            var cacheKey = EmployeeCacheKey(tenantKey, id);
            // PLAN-52 (P0 finding): a restricted caller never reads the cache: every id goes through the scoped query.
            if (!request.Fresh && !scope.MustFilter && memoryCache.TryGetValue(cacheKey, out LookupItemDto? cached) && cached is not null)
                items.Add(cached);
            else
                missingIds.Add(id);
        }

        if (missingIds.Count > 0)
        {
            var query = context.Employees.AsNoTracking().Where(e => missingIds.Contains(e.Id));
            if (scope.MustFilter)
                query = query.Where(e => e.PrimaryOrgUnitId.HasValue && scope.AllowedOrgUnitIds.Contains(e.PrimaryOrgUnitId.Value));

            var fetched = await query
                .Select(e => new
                {
                    e.Id,
                    e.FullName,
                    Sublabel = e.PrimaryOrgUnit != null ? e.PrimaryOrgUnit.NameAr : null,
                    e.PrimaryOrgUnitId,
                    e.CurrentStatus
                })
                .ToListAsync(ct);

            foreach (var employee in fetched)
            {
                if (!scope.CanAccess(employee.PrimaryOrgUnitId))
                    continue;

                var dto = new LookupItemDto(employee.Id, employee.FullName, employee.Sublabel)
                {
                    OrgUnitId = employee.PrimaryOrgUnitId,
                    InService = !EmploymentStatusRules.IsTerminal(employee.CurrentStatus)
                };
                items.Add(dto);
                memoryCache.Set(EmployeeCacheKey(tenantKey, employee.Id), dto, cacheTtl);
            }
        }

        return Ok(new LookupPageDto(items, HasMore: false));
    }

    /// <summary>
    /// The units the caller may see. PLAN-84 (P-6, REL-004 by addition): the optional <paramref name="under"/> — a unit's id, a scope key, so a
    /// branch user who names a unit outside his scope is refused (403) by the org-scope filter — narrows the answer to that unit and the units
    /// below it, by the stored path (<c>EstablishmentScopeService.IsOrgUnitUnderScopeAsync</c>'s rule). An id that names no unit yields no unit.
    /// PLAN-85 (P-5): the optional <paramref name="ofEmployee"/>, a scope key too, answers the one unit of that employee, or nothing.
    /// </summary>
    [HttpGet("org-units")]
    public async Task<ActionResult<LookupPageDto>> SearchOrgUnits(
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery, OrgScopeId(typeof(OrgScopeUnit))] Guid? under = null,
        [FromQuery, OrgScopeId(typeof(Employee))] Guid? ofEmployee = null,
        CancellationToken ct = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = Math.Clamp(pageSize, 1, SearchFilterBase.LookupMaxPageSize);
        var skip = (page - 1) * pageSize;

        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }

        var query = context.OrgUnits.AsNoTracking().AsQueryable();
        if (scope.MustFilter)
            query = query.Where(o => scope.AllowedOrgUnitIds.Contains(o.Id));

        if (under is Guid parentId)
        {
            var parentPath = await context.OrgUnits.AsNoTracking()
                .Where(o => o.Id == parentId)
                .Select(o => o.MaterializedPath)
                .FirstOrDefaultAsync(ct);
            if (parentPath is null)
                return Ok(new LookupPageDto([], HasMore: false));
            var prefix = string.IsNullOrEmpty(parentPath) ? $"/{parentId:D}/" : parentPath;
            query = query.Where(o => o.Id == parentId || o.MaterializedPath.StartsWith(prefix));
        }

        if (ofEmployee is Guid employeeId)
            query = query.Where(o => context.Employees.Any(e => e.Id == employeeId && e.PrimaryOrgUnitId == o.Id));

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            if (term.Length < MinSearchLength)
                return Ok(new LookupPageDto([], HasMore: false));

            query = query.Where(o =>
                o.NameAr.Contains(term) ||
                o.Code.Contains(term) ||
                (o.NameEn != null && o.NameEn.Contains(term)));
        }

        // PLAN-84 (review): a stable order across pages — names repeat between branches.
        var found = await query
            .OrderBy(o => o.NameAr)
            .ThenBy(o => o.Id)
            .Skip(skip)
            .Take(pageSize + 1)
            .Select(o => new UnitRow(o.Id, o.NameAr, o.Code, o.ParentId, o.MaterializedPath))
            .ToListAsync(ct);

        var hasMore = found.Count > pageSize;
        if (hasMore) found.RemoveAt(found.Count - 1);

        var above = await UnitsAboveAsync(found, scope, ct);
        return Ok(new LookupPageDto([.. found.Select(o => new LookupItemDto(o.Id, o.NameAr, o.Code) { Above = above.GetValueOrDefault(o.Id) })], hasMore));
    }

    private sealed record UnitRow(Guid Id, string NameAr, string Code, Guid? ParentId, string MaterializedPath);

    /// <summary>The names of the units above each of these, from the top, as <c>OrgUnitDisplayService</c> writes them; only those the caller may see.</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> UnitsAboveAsync(IReadOnlyList<UnitRow> units, OrgAccessScope scope, CancellationToken ct)
    {
        // A unit's stored path ends with itself; a unit without a path still names its parent.
        var chains = units.ToDictionary(u => u.Id, u =>
        {
            var chain = u.MaterializedPath.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => Guid.TryParse(part, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty && id != u.Id)
                .ToList();
            return chain.Count == 0 && u.ParentId is { } parent ? [parent] : chain;
        });
        var ids = chains.Values.SelectMany(c => c).Distinct().Where(id => scope.CanAccess(id)).ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();
        var names = await context.OrgUnits.AsNoTracking().Where(o => ids.Contains(o.Id)).Select(o => new { o.Id, o.NameAr }).ToDictionaryAsync(o => o.Id, o => o.NameAr, ct);
        return chains
            .Select(c => (Unit: c.Key, Names: c.Value.Where(names.ContainsKey).Select(id => names[id]).ToList()))
            .Where(c => c.Names.Count > 0)
            .ToDictionary(c => c.Unit, c => string.Join(" / ", c.Names));
    }

    // PLAN-52: id is a unit, in scope or refused (403, the lookup's kept answer).
    [OrgScopeId(typeof(OrgScopeUnit))]
    [HttpGet("org-units/{id:guid}")]
    public async Task<ActionResult<LookupItemDto>> GetOrgUnit(Guid id, CancellationToken ct)
    {
        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }
        if (this.ForbidIfOrgUnitOutOfScope(scope, id, "OrgUnit", id.ToString("D")) is not null)
            return Forbid();

        var unit = await context.OrgUnits
            .AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new LookupItemDto(o.Id, o.NameAr, o.Code))
            .FirstOrDefaultAsync(ct);

        return unit is null ? NotFound() : Ok(unit);
    }

    [HttpPost("org-units/by-ids")]
    public async Task<ActionResult<LookupPageDto>> GetOrgUnitsByIds(
        [FromBody] LookupByIdsRequest? request,
        CancellationToken ct = default)
    {
        if (request?.Ids is null || request.Ids.Count == 0)
            return Ok(new LookupPageDto([], HasMore: false));
        if (request.Ids.Count > SearchFilterBase.LookupMaxPageSize)
            return BadRequest($"Maximum {SearchFilterBase.LookupMaxPageSize} ids per request.");

        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }

        var tenantKey = tenantContext.TenantId?.ToString("N") ?? "none";
        var cacheSeconds = configuration.GetValue("Lookup:CacheSeconds", DefaultCacheSeconds);
        var cacheTtl = TimeSpan.FromSeconds(cacheSeconds);
        var distinctIds = request.Ids.Distinct().ToList();
        var items = new List<LookupItemDto>();
        var missingIds = new List<Guid>();

        foreach (var id in distinctIds)
        {
            if (!scope.CanAccess(id))
                continue;

            var cacheKey = OrgUnitCacheKey(tenantKey, id);
            if (!request.Fresh && memoryCache.TryGetValue(cacheKey, out LookupItemDto? cached) && cached is not null)
                items.Add(cached);
            else
                missingIds.Add(id);
        }

        if (missingIds.Count > 0)
        {
            var query = context.OrgUnits.AsNoTracking().Where(o => missingIds.Contains(o.Id));
            if (scope.MustFilter)
                query = query.Where(o => scope.AllowedOrgUnitIds.Contains(o.Id));

            var fetched = await query
                .Select(o => new LookupItemDto(o.Id, o.NameAr, o.Code))
                .ToListAsync(ct);

            foreach (var dto in fetched)
            {
                items.Add(dto);
                memoryCache.Set(OrgUnitCacheKey(tenantKey, dto.Id), dto, cacheTtl);
            }
        }

        return Ok(new LookupPageDto(items, HasMore: false));
    }

    [HttpGet("org-units/tree")]
    public async Task<ActionResult<IReadOnlyList<OrgUnitTreeViewModel>>> GetOrgUnitTree(CancellationToken ct)
    {
        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }

        var query = context.OrgUnits
            .Include(o => o.HeadEmployee)
            .AsNoTracking()
            .AsQueryable();

        if (scope.MustFilter)
        {
            var claim = HrOrgScopeVisibility.GetScopeClaimResult(User);
            if (claim.RootOrgUnitId is Guid rootId)
            {
                var rootPath = await context.OrgUnits.AsNoTracking()
                    .Where(o => o.Id == rootId)
                    .Select(o => o.MaterializedPath)
                    .FirstOrDefaultAsync(ct);
                if (!string.IsNullOrEmpty(rootPath))
                    query = query.Where(o => o.MaterializedPath.StartsWith(rootPath));
                else
                    query = query.Where(o => scope.AllowedOrgUnitIds.Contains(o.Id));
            }
            else
                query = query.Where(o => scope.AllowedOrgUnitIds.Contains(o.Id));
        }

        var allUnits = await query
            .OrderBy(o => o.NameAr)
            .Take(OrgUnitsController.MaxTreeNodes)
            .ToListAsync(ct);

        var roots = allUnits.Where(o => o.ParentId == null
            || (scope.MustFilter && o.ParentId.HasValue && !scope.AllowedOrgUnitIds.Contains(o.ParentId.Value))).ToList();
        var tree = roots.Select(r => BuildTree(r, allUnits)).ToList();
        return Ok(tree);
    }

    private static string EmployeeCacheKey(string tenantKey, Guid id) => $"lookup:employee:{tenantKey}:{id:N}";

    private static string OrgUnitCacheKey(string tenantKey, Guid id) => $"lookup:org-unit:{tenantKey}:{id:N}";

    private static OrgUnitTreeViewModel BuildTree(OrgUnit unit, List<OrgUnit> all) =>
        new()
        {
            Id = unit.Id,
            Code = unit.Code,
            NameAr = unit.NameAr,
            HeadEmployeeName = unit.HeadEmployee?.FullName,
            Children = all
                .Where(o => o.ParentId == unit.Id)
                .Select(child => BuildTree(child, all))
                .ToList()
        };

    /// <summary>
    /// A job of the catalogue. PLAN-84 (P-4, REL-004 by addition): <paramref name="GradeNameAr"/> is the grade's name in the reference, and
    /// <paramref name="GradeIssue"/> the establishment check's own sentence when the reference refuses the grade (absent otherwise).
    /// </summary>
    public sealed record JobCatalogLookupDetailDto(
        Guid Id, string Label, string? Sublabel, string GradeCode, string? GradeNameAr = null, string? GradeIssue = null);

    public sealed record ReferenceLookupItemDto(string Code, string Label, string? Sublabel)
    {
        /// <summary>PLAN-85 (P-5): whether the code is in force on the day asked; only in an answer about one code that was asked for a day.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? InForce { get; init; }
    }

    public sealed record ReferenceLookupPageDto(IReadOnlyList<ReferenceLookupItemDto> Items, bool HasMore);

    /// <summary>The active codes of a kind; with <paramref name="asOf"/> (PLAN-85, P-5), those in force on that day.</summary>
    [HttpGet("reference-data")]
    public async Task<ActionResult<ReferenceLookupPageDto>> SearchReferenceData(
        [FromQuery] string kind,
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] DateOnly? asOf = null,
        CancellationToken ct = default)
    {
        if (!Enum.TryParse<CatalogKind>(kind, true, out var catalogKind))
            return BadRequest($"Unknown CatalogKind: {kind}");

        page = page < 1 ? 1 : page;
        pageSize = Math.Clamp(pageSize, 1, SearchFilterBase.LookupMaxPageSize);
        var skip = (page - 1) * pageSize;

        if (!string.IsNullOrWhiteSpace(q) && q.Trim().Length < MinSearchLength)
            return Ok(new ReferenceLookupPageDto([], HasMore: false));

        var matches = asOf is { } day
            ? await referenceData.SearchInForceAsync(catalogKind, q, day, skip, pageSize + 1, ct)
            : await referenceData.SearchActiveAsync(catalogKind, q, skip, pageSize + 1, ct);

        var hasMore = matches.Count > pageSize;
        var items = hasMore ? matches.Take(pageSize).ToList() : matches;

        return Ok(new ReferenceLookupPageDto(
            items.Select(e => new ReferenceLookupItemDto(e.Code, e.NameAr, e.Code)).ToList(),
            hasMore));
    }

    /// <summary>
    /// One active code. PLAN-85 (P-5, REL-004 by addition): with <paramref name="asOf"/> only one in force on that day; with
    /// <paramref name="includeEnded"/> also one that exists and is not, and the answer says which (<c>InForce</c>).
    /// </summary>
    [HttpGet("reference-data/{kind}/{code}")]
    public async Task<ActionResult<ReferenceLookupItemDto>> GetReferenceDataByCode(
        string kind,
        string code,
        [FromQuery] DateOnly? asOf = null,
        [FromQuery] bool includeEnded = false,
        CancellationToken ct = default)
    {
        if (!Enum.TryParse<CatalogKind>(kind, true, out var catalogKind))
            return BadRequest($"Unknown CatalogKind: {kind}");

        var entry = await referenceData.GetByCodeAsync(catalogKind, code, ct);
        if (entry is null)
            return NotFound();
        var inForce = asOf is { } day ? ReferenceDataLifecycleService.IsEffectiveOn(entry, day) : entry.IsActive;
        if (!inForce && !includeEnded)
            return NotFound();

        return Ok(new ReferenceLookupItemDto(entry.Code, entry.NameAr, entry.Code) { InForce = asOf is null && !includeEnded ? null : inForce });
    }

    /// <param name="Code">The position's code: what a form posts and a record keeps.</param>
    public sealed record FundedPositionLookupItemDto(Guid Id, string Code, string Label, string? Sublabel);

    public sealed record FundedPositionLookupPageDto(IReadOnlyList<FundedPositionLookupItemDto> Items, bool HasMore);

    /// <summary>
    /// PLAN-85 (P-5): the positions of the establishment the caller may see, or those of <paramref name="orgUnitId"/>: the code and the job, then
    /// the unit. A position that stands in several budget years is offered once. A frozen one is offered, and says so.
    /// </summary>
    [HttpGet("funded-positions")]
    public async Task<ActionResult<FundedPositionLookupPageDto>> SearchFundedPositions(
        [FromQuery] string? q,
        [FromQuery, OrgScopeId(typeof(OrgScopeUnit))] Guid? orgUnitId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = Math.Clamp(pageSize, 1, SearchFilterBase.LookupMaxPageSize);

        var scope = await orgScope.GetAllowedOrgUnitIdsAsync(User, ct);
        if (scope.IsDenied)
        {
            OrgScopeDenialContext.Record(HttpContext, User);
            return Forbid();
        }

        var query = context.FundedPositions.AsNoTracking().AsQueryable();
        if (scope.MustFilter)
            query = query.Where(p => scope.AllowedOrgUnitIds.Contains(p.OrgUnitId));
        if (orgUnitId is { } unit)
            query = query.Where(p => p.OrgUnitId == unit);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            if (term.Length < MinSearchLength)
                return Ok(new FundedPositionLookupPageDto([], HasMore: false));
            query = query.Where(p => p.PositionCode.Contains(term) || (p.JobCatalogEntry != null && p.JobCatalogEntry.TitleAr.Contains(term)));
        }

        // The latest budget year of a code stands for it.
        var positions = await query
            .Where(p => !query.Any(later => later.PositionCode == p.PositionCode && later.BudgetYear > p.BudgetYear))
            .OrderBy(p => p.PositionCode)
            .ThenBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .Select(p => new
            {
                p.Id,
                p.PositionCode,
                Job = p.JobCatalogEntry != null ? p.JobCatalogEntry.TitleAr : null,
                Unit = p.OrgUnit != null ? p.OrgUnit.NameAr : null,
                p.Status
            })
            .ToListAsync(ct);

        var hasMore = positions.Count > pageSize;
        return Ok(new FundedPositionLookupPageDto(
            [.. positions.Take(pageSize).Select(p => new FundedPositionLookupItemDto(
                p.Id, p.PositionCode, p.Job is null ? p.PositionCode : $"{p.PositionCode} — {p.Job}",
                p.Status == FundedPositionStatus.Frozen ? (p.Unit is null ? FrozenPosition : $"{p.Unit} — {FrozenPosition}") : p.Unit))],
            hasMore));
    }

    /// <param name="Id">The regime's id: what a form posts.</param>
    public sealed record RegimeTransitionLookupItemDto(string Id, string Label, string ConditionCode);

    public sealed record RegimeTransitionLookupPageDto(IReadOnlyList<RegimeTransitionLookupItemDto> Items, bool HasMore)
    {
        /// <summary>The employee's present regime by its name; null when he has none.</summary>
        public string? PresentRegime { get; init; }
    }

    /// <summary>PLAN-85 (P-5): the regimes the employee's present one may change to today, each with its condition.</summary>
    [HttpGet("regime-transitions")]
    public async Task<ActionResult<RegimeTransitionLookupPageDto>> GetRegimeTransitions(
        [FromQuery, OrgScopeId(typeof(Employee))] Guid ofEmployee,
        [FromServices] ServiceRegimeValidator regimes,
        CancellationToken ct = default)
    {
        var (present, changes) = await regimes.ChangesOfEmployeeAsync(ofEmployee, ct);
        return Ok(new RegimeTransitionLookupPageDto(
            [.. changes.Select(c => new RegimeTransitionLookupItemDto(c.RegimeId, c.Label, c.ConditionCode))], HasMore: false)
        { PresentRegime = present });
    }

    [HttpGet("job-catalog")]
    public async Task<ActionResult<LookupPageDto>> SearchJobCatalog(
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = Math.Clamp(pageSize, 1, SearchFilterBase.LookupMaxPageSize);
        var skip = (page - 1) * pageSize;

        var query = context.JobCatalogEntries.AsNoTracking().Where(e => e.IsActive);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            if (term.Length < MinSearchLength)
                return Ok(new LookupPageDto([], HasMore: false));

            query = query.Where(e =>
                e.JobCode.Contains(term) ||
                e.TitleAr.Contains(term) ||
                (e.TitleEn != null && e.TitleEn.Contains(term)) ||
                e.GradeCode.Contains(term));
        }

        var items = await query
            .OrderBy(e => e.TitleAr)
            .Skip(skip)
            .Take(pageSize + 1)
            .Select(e => new LookupItemDto(e.Id, e.TitleAr, e.JobCode))
            .ToListAsync(ct);

        var hasMore = items.Count > pageSize;
        if (hasMore) items.RemoveAt(items.Count - 1);

        return Ok(new LookupPageDto(items, hasMore));
    }

    [OrgScopeNotApplicable("reference data: the job catalogue")]
    [HttpGet("job-catalog/{id:guid}")]
    public async Task<ActionResult<JobCatalogLookupDetailDto>> GetJobCatalogEntry(Guid id, CancellationToken ct)
    {
        var entry = await context.JobCatalogEntries
            .AsNoTracking()
            .Where(e => e.Id == id && e.IsActive)
            .Select(e => new JobCatalogLookupDetailDto(e.Id, e.TitleAr, e.JobCode, e.GradeCode, null, null))
            .FirstOrDefaultAsync(ct);
        if (entry is null)
            return NotFound();

        // PLAN-84 (P-4): what the position's form shows under the grade before any post — the same check the server runs at the save.
        var issue = await referenceValidator.ValidateGradeCodeAsync(entry.GradeCode, ct: ct);
        // The entry the check accepted (through a replaced code too), so the name and the check cannot disagree.
        var grade = issue is null && !string.IsNullOrWhiteSpace(entry.GradeCode)
            ? await referenceData.ResolveEffectiveAsync(CatalogKind.Grade, entry.GradeCode.Trim(), DateTime.UtcNow, ct)
            : null;
        return Ok(entry with { GradeNameAr = grade?.NameAr, GradeIssue = issue });
    }
}
