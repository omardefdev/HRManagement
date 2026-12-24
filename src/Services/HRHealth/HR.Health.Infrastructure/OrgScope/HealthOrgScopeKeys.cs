using System.Linq.Expressions;
using HR.Health.Domain.Entities;
using HR.Health.Infrastructure.Data;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;

namespace HR.Health.Infrastructure.OrgScope;

/// <summary>
/// PLAN-79 (P-5, G-TBH-03): the branch-scope keys of HR.Health, on the model of HR.Contracts' and Payroll's. Every record that names an
/// employee is reached through that employee's unit in the service's own <see cref="EmployeeOrgUnitSnapshot"/> (set at the employee's
/// creation, moved by a transfer's execution — so a transfer moves the reach and nothing else decides it). An employee with no snapshot,
/// or a snapshot with no unit, has no key: he is central, and a restricted user never reaches his records (D-52-1). A consent is its
/// record's employee's. An insurance contract and a safety inspection belong to the agency: their ids are not keys. Program.cs passes
/// <see cref="Configure"/> to <c>AddOrgScopeFilter</c>; the architecture and HTTP tests call it for real.
/// </summary>
public static class HealthOrgScopeKeys
{
    public const string Service = "hr-health";

    private static readonly Lazy<OrgScopeKeyRegistry> Built = new(() =>
    {
        var registry = new OrgScopeKeyRegistry(Service);
        Configure(registry);
        return registry;
    });

    /// <summary>The registry, for code that filters outside a request (a test); Program.cs registers its own copy.</summary>
    public static OrgScopeKeyRegistry Registry => Built.Value;

    /// <summary>The unit of an employee, by id: his snapshot's <c>PrimaryOrgUnitId</c>.</summary>
    private static Expression<Func<Guid?, Guid?>> EmployeeUnit(HealthDbContext db) =>
        id => db.EmployeeOrgUnitSnapshots.Where(s => (Guid?)s.EmployeeId == id).Select(s => s.PrimaryOrgUnitId).FirstOrDefault();

    private static Func<HealthDbContext, Expression<Func<T, Guid?>>> ByEmployee<T>(Expression<Func<T, Guid?>> employeeId) =>
        db => OrgScopeExpressions.Through(employeeId, EmployeeUnit(db));

    public static void Configure(OrgScopeKeyRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry
            .KeyBy<HealthDbContext, EmployeeOrgUnitSnapshot>(_ => s => s.EmployeeId, _ => s => s.PrimaryOrgUnitId)
            .Key(ByEmployee<MedicalRecord>(r => r.EmployeeId))
            .Key(ByEmployee<MedicalRecommendation>(r => r.EmployeeId))
            .Key(ByEmployee<PeriodicMedicalCheck>(c => c.EmployeeId))
            .Key(ByEmployee<HealthStatusEntry>(e => e.EmployeeId))
            .Key(ByEmployee<HealthRetirementRecord>(r => r.EmployeeId))
            .Key(ByEmployee<InsuranceCard>(c => c.EmployeeId))
            .Key(ByEmployee<WorkplaceAccident>(a => a.EmployeeId))
            .Key(ByEmployee<FirstAidTrainingRecord>(r => r.EmployeeId))
            // A consent is its record's employee's.
            .Key<HealthDbContext, MedicalConsent>(db => c => db.MedicalRecords.Where(r => r.Id == c.MedicalRecordId)
                .Select(r => db.EmployeeOrgUnitSnapshots.Where(s => s.EmployeeId == r.EmployeeId).Select(s => s.PrimaryOrgUnitId).FirstOrDefault())
                .FirstOrDefault());

        registry
            .Id("employeeId", typeof(EmployeeOrgUnitSnapshot))
            .Id("recordId", typeof(MedicalRecord))
            .Id("medicalRecordId", typeof(MedicalRecord))
            .Id("consentId", typeof(MedicalConsent))
            .NotKey("insuranceContractId", "an insurance contract belongs to the agency, not to a branch")
            .NotKey("documentFileId", "the signed document of a consent the action checks by its record's id");
    }
}
