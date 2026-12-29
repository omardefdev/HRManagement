using System.Linq.Expressions;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using Records.Archive.Domain.Entities;
using Records.Archive.Infrastructure.Data;

namespace Records.Archive.Infrastructure.OrgScope;

/// <summary>
/// PLAN-81 (P-11): the branch-scope keys of Records.Archive, on the model of HR.Health's. An item is its employee's, through his present unit
/// in the service's own <see cref="EmployeeOrgUnitSnapshot"/> — a transfer moves the reach, and the unit the item was archived under
/// (<see cref="ArchiveItem.OrgUnitId"/>) is information, not a key. A file, a loan, an index entry and a custody event are their item's. An
/// item with no employee, or whose employee has no known unit, has no key: it is central, and a restricted user never reaches it (D-52-1).
/// Program.cs passes <see cref="Configure"/> to <c>AddOrgScopeFilter</c>; the architecture and HTTP tests call it for real.
/// </summary>
public static class ArchiveOrgScopeKeys
{
    public const string Service = "records-archive";

    private static readonly Lazy<OrgScopeKeyRegistry> Built = new(() =>
    {
        var registry = new OrgScopeKeyRegistry(Service);
        Configure(registry);
        return registry;
    });

    /// <summary>The registry, for code that filters outside a request (a test); Program.cs registers its own copy.</summary>
    public static OrgScopeKeyRegistry Registry => Built.Value;

    /// <summary>The unit of an employee, by id: his snapshot's <c>PrimaryOrgUnitId</c>.</summary>
    private static Expression<Func<Guid?, Guid?>> EmployeeUnit(ArchiveDbContext db) =>
        id => db.EmployeeOrgUnitSnapshots.Where(s => (Guid?)s.EmployeeId == id).Select(s => s.PrimaryOrgUnitId).FirstOrDefault();

    /// <summary>The present unit of an item's employee, by the item's id.</summary>
    private static Expression<Func<Guid?, Guid?>> ItemUnit(ArchiveDbContext db) =>
        id => db.ArchiveItems.Where(i => (Guid?)i.Id == id)
            .Select(i => db.EmployeeOrgUnitSnapshots.Where(s => (Guid?)s.EmployeeId == i.EmployeeId).Select(s => s.PrimaryOrgUnitId).FirstOrDefault())
            .FirstOrDefault();

    private static Func<ArchiveDbContext, Expression<Func<T, Guid?>>> ByItem<T>(Expression<Func<T, Guid?>> itemId) =>
        db => OrgScopeExpressions.Through(itemId, ItemUnit(db));

    public static void Configure(OrgScopeKeyRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry
            .KeyBy<ArchiveDbContext, EmployeeOrgUnitSnapshot>(_ => s => s.EmployeeId, _ => s => s.PrimaryOrgUnitId)
            .Key<ArchiveDbContext, ArchiveItem>(db => OrgScopeExpressions.Through<ArchiveItem>(i => i.EmployeeId, EmployeeUnit(db)))
            .Key(ByItem<PhysicalFileRecord>(f => f.ArchiveItemId))
            .Key(ByItem<DigitalFileRecord>(f => f.ArchiveItemId))
            .Key(ByItem<LoanRecord>(l => l.ArchiveItemId))
            .Key(ByItem<ArchiveIndexEntry>(e => e.ArchiveItemId))
            .Key(ByItem<CustodyEvent>(c => c.ArchiveItemId));

        registry
            .Id("employeeId", typeof(EmployeeOrgUnitSnapshot))
            .Id("archiveItemId", typeof(ArchiveItem))
            .Id("loanId", typeof(LoanRecord))
            .NotKey("classificationId", "a class of documents belongs to the agency, not to a branch")
            .NotKey("fileId", "an uploaded file is File.Storage's, which decides who reads it")
            .NotKey("approvalEvidenceFileId", "the evidence of a disposal, an uploaded file of File.Storage; the item is the action's id");
    }
}
