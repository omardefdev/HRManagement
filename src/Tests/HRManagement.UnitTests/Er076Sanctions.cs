using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Legal;
using Compliance.Infrastructure.Services;
using HRManagement.ServiceDefaults.LegalControl;
using HRManagement.TestSupport.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-76 (P-13): what a test of a disciplinary decision needs since a decision names a type of the published catalogue — the lab catalogue
/// seeded in the test's agency (as the demo's and acceptance's profiles seed it), a resolver whose HR.Core answers <c>law50</c>, and the id
/// of a lab type by its code.
/// </summary>
internal static class Er076Sanctions
{
    public const string Warn = "LAB-WARN";
    public const string Deduction10x3 = "LAB-DED-10x3";
    public const string Deduction20x2 = "LAB-DED-20x2";
    public const string Promotion12 = "LAB-PROMO-12";
    public const string Suspension10 = "LAB-SUSP-10";
    public const string Dismiss = "LAB-DISMISS";

    public static DisciplinarySanctionResolver Resolver(ComplianceDbContext db, FakeRegimeMode mode = FakeRegimeMode.Law50, bool labAllowed = true) =>
        new(db, new FakeHrCoreActiveRegimeClient(mode), Gate(), new DisciplinaryLabCatalogPolicy(labAllowed),
            NullLogger<DisciplinarySanctionResolver>.Instance);

    public static DisciplinaryLegalSourceValidator Gate(params CatalogException[] exceptions) =>
        new(LegislationRegisterPack.Load(), new FakeControls(exceptions));

    /// <summary>The lab catalogue of the agency, once (a second call adds nothing).</summary>
    public static Task<int> SeedLabAsync(ComplianceDbContext db, Guid tenant) =>
        LabSanctionCatalogSeeder.SeedAgencyAsync(db, tenant, DateTime.UtcNow);

    /// <summary>The id of a lab type of <paramref name="regime"/>'s published version, seeding the lab catalogue first.</summary>
    public static async Task<Guid> TypeIdAsync(ComplianceDbContext db, Guid tenant, string code, string regime = "law50")
    {
        await SeedLabAsync(db, tenant);
        return await db.DisciplinarySanctionTypes.AsNoTracking()
            .Where(t => t.Code == code && t.CatalogVersion!.LegalRegimeId == regime && t.CatalogVersion.State == CatalogVersionState.Published)
            .Select(t => t.Id)
            .FirstAsync();
    }

    /// <summary>A catalog of <paramref name="exceptions"/> and of <paramref name="controls"/> (none by default).</summary>
    internal sealed class FakeControls(CatalogException[] exceptions, CatalogControl[]? controls = null) : ILegalControlCatalogProvider
    {
        public FakeControls(params CatalogException[] exceptions)
            : this(exceptions, null)
        {
        }

        public LegalControlOptions Options { get; } = new();
        public ControlCatalogDocument Catalog { get; } = new() { Exceptions = [.. exceptions], Controls = [.. controls ?? []] };
        public LegislativeWatchStamp? WatchStamp => null;
        public string ReleaseProfile => "Interim";

        public CatalogControl? GetControl(string requirementId) =>
            Catalog.Controls.FirstOrDefault(c => string.Equals(c.RequirementId, requirementId, StringComparison.OrdinalIgnoreCase));

        public IReadOnlyList<CatalogControl> GetControlsByDomain(string domain) =>
            [.. Catalog.Controls.Where(c => string.Equals(c.Domain, domain, StringComparison.OrdinalIgnoreCase))];

        public CatalogException? GetException(string exceptionId) =>
            Catalog.Exceptions.FirstOrDefault(e => string.Equals(e.ExceptionId, exceptionId, StringComparison.OrdinalIgnoreCase));

        public bool IsExceptionActive(string? exceptionId) => exceptionId is not null && GetException(exceptionId)?.Status == "Active";
    }
}
