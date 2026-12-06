using Payroll.Domain.Services;
using Payroll.Infrastructure.Data;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-64: what a Payroll host needs before its separation party can settle — the seed's legacy versions with the interim end-of-service
/// rules (law-50's governs law50 and the special regimes, law-53's law53), as Program's seed gives an empty installation.
/// </summary>
internal static class Sep064PayrollTestData
{
    public static void SeedGoverningVersions(PayrollDbContext db, Guid? tenantId = null)
    {
        foreach (var version in new[] { PayrollRegimeSeed.CreateLaw50Configuration(), PayrollRegimeSeed.CreateLaw53Configuration() })
        {
            if (tenantId is Guid tenant)
            {
                version.TenantId = tenant;
                foreach (var row in version.TaxBrackets) row.TenantId = tenant;
                foreach (var row in version.EosRules) row.TenantId = tenant;
            }

            db.PayrollConfigurations.Add(version);
        }
    }
}
