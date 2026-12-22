using Compliance.Infrastructure.Data;
using Compliance.Infrastructure.Legal;
using Compliance.Infrastructure.Services;
using HRManagement.ServiceDefaults.LegalControl;
using HRManagement.SharedKernel.Legal;
using HRManagement.TestSupport.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-76 (P-13): what Compliance's decision services need since a decision names a type of the published catalogue — a resolver whose
/// HR.Core answers <c>law50</c>, the shipped legislation register, an STR-002 catalog with no exception, and the lab catalogue allowed (the
/// tests run as the acceptance profile would).
/// </summary>
internal static class Er076ComplianceSanctions
{
    public static IServiceCollection AddDisciplinarySanctions(this IServiceCollection services, FakeRegimeMode mode = FakeRegimeMode.Law50)
    {
        services.AddSingleton<IHrCoreActiveRegimeClient>(new FakeHrCoreActiveRegimeClient(mode));
        services.AddSingleton<ILegislationRegister>(_ => LegislationRegisterPack.Load());
        services.AddSingleton<ILegalControlCatalogProvider>(new NoExceptions());
        services.AddScoped<DisciplinaryLegalSourceValidator>();
        services.AddSingleton(new DisciplinaryLabCatalogPolicy(true));
        services.AddScoped<DisciplinarySanctionResolver>();
        return services;
    }

    public static DisciplinarySanctionResolver Resolver(ComplianceDbContext db) =>
        new(db, new FakeHrCoreActiveRegimeClient(), new DisciplinaryLegalSourceValidator(LegislationRegisterPack.Load(), new NoExceptions()),
            new DisciplinaryLabCatalogPolicy(true), NullLogger<DisciplinarySanctionResolver>.Instance);

    private sealed class NoExceptions : ILegalControlCatalogProvider
    {
        public LegalControlOptions Options { get; } = new();
        public ControlCatalogDocument Catalog { get; } = new();
        public LegislativeWatchStamp? WatchStamp => null;
        public string ReleaseProfile => "Interim";

        public CatalogControl? GetControl(string requirementId) => null;

        public IReadOnlyList<CatalogControl> GetControlsByDomain(string domain) => [];

        public CatalogException? GetException(string exceptionId) => null;

        public bool IsExceptionActive(string? exceptionId) => false;
    }
}
