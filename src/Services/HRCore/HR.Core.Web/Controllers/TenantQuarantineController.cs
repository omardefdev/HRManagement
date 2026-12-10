using HRManagement.ServiceDefaults.Messaging;
using Microsoft.AspNetCore.Antiforgery;
using System.Security.Claims;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Web.Controllers;

[ApiController]
[Route("api/tenant-quarantine")]
[Authorize(Policy = HrManagementPolicies.TenantQuarantineReconcile)]
// PLAN-51 (§4, P-6): replaces the module filter's name list; it names the class policy every action here already requires.
[ModulePolicyOverride(HrManagementPolicies.TenantQuarantineReconcile)]
[OrgScopeCentralOnly]
public sealed class TenantQuarantineController(HRCoreDbContext db) : ControllerBase
{
    public sealed record QuarantineEntryDto(
        Guid Id,
        string ServiceName,
        string TableName,
        Guid RecordId,
        string Reason,
        string? Resolution,
        Guid? AssignedTenantId,
        DateTime CreatedAt,
        DateTime? ResolvedAt);

    public sealed record ResolveQuarantineRequest
    {
        public string Resolution { get; init; } = "";
        public Guid? AssignedTenantId { get; init; }
        public string Reason { get; init; } = "";
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<QuarantineEntryDto>>> List(
        [FromQuery] bool resolved = false,
        CancellationToken ct = default)
    {
        var query = db.TenantQuarantineEntries.AsNoTracking().AsQueryable();
        query = resolved ? query.Where(e => e.ResolvedAt != null) : query.Where(e => e.ResolvedAt == null);

        var items = await query
            .OrderByDescending(e => e.CreatedAt)
            .Select(e => new QuarantineEntryDto(
                e.Id, e.ServiceName, e.TableName, e.RecordId, e.Reason,
                e.Resolution, e.AssignedTenantId, e.CreatedAt, e.ResolvedAt))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<QuarantineEntryDto>> Get(Guid id, CancellationToken ct = default)
    {
        var entry = await db.TenantQuarantineEntries.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null) return NotFound();

        return Ok(new QuarantineEntryDto(
            entry.Id, entry.ServiceName, entry.TableName, entry.RecordId, entry.Reason,
            entry.Resolution, entry.AssignedTenantId, entry.CreatedAt, entry.ResolvedAt));
    }

    /// <summary>PLAN-69: the antiforgery token the resolution validates (a changed write validates one).</summary>
    [HttpGet("antiforgery")]
    public MessagingRepairAntiforgery Antiforgery([FromServices] IAntiforgery antiforgery) =>
        MessagingRepairAntiforgery.Issue(antiforgery, HttpContext);

    [HttpPost("{id:guid}/resolve")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<QuarantineEntryDto>> Resolve(
        Guid id,
        [FromBody] ResolveQuarantineRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest("Reason is required for audit.");

        var entry = await db.TenantQuarantineEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null) return NotFound();
        if (entry.ResolvedAt is not null)
            return Conflict(new { error = "Quarantine entry already resolved." });

        var resolution = request.Resolution.Trim();
        if (resolution.Equals("AssignTenant", StringComparison.OrdinalIgnoreCase))
        {
            if (request.AssignedTenantId is null)
                return BadRequest("AssignedTenantId is required for AssignTenant.");

            if (!await db.Tenants.AnyAsync(t => t.Id == request.AssignedTenantId.Value, ct))
                return BadRequest("AssignedTenantId does not match an active tenant.");

            entry.AssignedTenantId = request.AssignedTenantId;
            entry.Resolution = $"AssignTenant: {request.Reason.Trim()}";
            if (entry.ServiceName == TenantQuarantineGuard.ServiceName
                && entry.TableName == "Employees")
            {
                // PLAN-69 (P-5): the orphan is a row under row-level security in the agency it was left in (TEN-003: the platform
                // tenant). One UPDATE cannot move a row between agencies (USING sees it only in its agency, WITH CHECK admits it only in
                // the new one), so the move is a delete inside the orphan's agency and the same record inserted inside the assigned
                // agency, with the entry's resolution, in one transaction. A record other rows depend on is not moved (409).
                var moved = await MoveOrphanEmployeeAsync(entry, NationalTenant.Id, request.AssignedTenantId.Value, ct);
                if (moved is not null)
                    return moved;
                return Ok(ToDto(entry));
            }
        }
        else if (resolution.Equals("KeepPlatform", StringComparison.OrdinalIgnoreCase))
        {
            entry.Resolution = $"KeepPlatform: {request.Reason.Trim()}";
        }
        else if (resolution.Equals("Rollback", StringComparison.OrdinalIgnoreCase))
        {
            entry.Resolution = $"Rollback: {request.Reason.Trim()}";
        }
        else
        {
            return BadRequest("Resolution must be AssignTenant, KeepPlatform, or Rollback.");
        }

        entry.ResolvedByUserId = ParseUserId(User);
        entry.ResolvedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return Ok(ToDto(entry));
    }

    private static QuarantineEntryDto ToDto(HRManagement.SharedKernel.Tenancy.TenantQuarantineEntry entry) => new(
        entry.Id, entry.ServiceName, entry.TableName, entry.RecordId, entry.Reason,
        entry.Resolution, entry.AssignedTenantId, entry.CreatedAt, entry.ResolvedAt);

    /// <summary>
    /// The orphan employee moved from <paramref name="fromTenant"/> to <paramref name="toTenant"/> and the entry resolved, in one
    /// transaction: null when done, otherwise the refusal (nothing changed).
    /// </summary>
    private async Task<ActionResult<QuarantineEntryDto>?> MoveOrphanEmployeeAsync(
        HRManagement.SharedKernel.Tenancy.TenantQuarantineEntry entry, Guid fromTenant, Guid toTenant, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Microsoft.EntityFrameworkCore.ChangeTracking.PropertyValues values;
        using (TenantIdFlow.Enter(fromTenant))
        {
            var orphan = await db.Employees.FirstOrDefaultAsync(e => e.Id == entry.RecordId, ct);
            if (orphan is null)
                return NotFound(new { error = "Employee record not found for quarantine entry." });
            if (await HasDependentRowsAsync(orphan.Id, ct))
                return Conflict(new { error = "The quarantined record has dependent rows; it cannot be moved to another agency." });

            values = db.Entry(orphan).CurrentValues.Clone();
            db.Employees.Remove(orphan);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        using (TenantIdFlow.Enter(toTenant))
        {
            var copy = new HR.Core.Domain.Entities.Employee();
            db.Employees.Add(copy);
            db.Entry(copy).CurrentValues.SetValues(values);
            copy.TenantId = toTenant;
            await db.SaveChangesAsync(ct);
        }

        entry.ResolvedByUserId = ParseUserId(User);
        entry.ResolvedAt = DateTime.UtcNow;
        db.TenantQuarantineEntries.Update(entry);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return null;
    }

    /// <summary>Whether a row of any table that references an employee points at this one (inside the orphan's agency).</summary>
    private async Task<bool> HasDependentRowsAsync(Guid employeeId, CancellationToken ct)
    {
        var employeeType = db.Model.FindEntityType(typeof(HR.Core.Domain.Entities.Employee))!;
        foreach (var foreignKey in employeeType.GetReferencingForeignKeys())
        {
            var table = foreignKey.DeclaringEntityType.GetTableName();
            if (table is null || foreignKey.Properties.Count != 1)
                continue;
            var column = foreignKey.Properties[0].GetColumnName();
            // The table and column come from the model, never from the request; the id is a parameter.
            var sql = "SELECT EXISTS (SELECT 1 FROM \"" + table + "\" WHERE \"" + column + "\" = {0}) AS \"Value\"";
            if (await db.Database.SqlQueryRaw<bool>(sql, employeeId).SingleAsync(ct))
                return true;
        }

        return false;
    }

    private static Guid? ParseUserId(ClaimsPrincipal user)
    {
        var v = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(v, out var g) ? g : null;
    }
}
