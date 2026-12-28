using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Integration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.TestSupport.Archive;

/// <summary>
/// PLAN-81: Records.Archive's ingestion as Program.cs registers it, over a test's context, numbers and lookup — with the class table of the
/// service's own <c>appsettings.json</c>, never a copy of it. Linked into the unit tests.
/// </summary>
internal static class ArchiveTestServices
{
    private static readonly Lazy<IConfigurationRoot> Settings = new(() => new ConfigurationBuilder()
        .AddJsonFile(RepoPaths.Resolve("src", "Services", "RecordsArchive", "Records.Archive.Web", "appsettings.json"))
        .Build());

    public static ArchiveSourceClassOptions Classes() =>
        Settings.Value.GetSection(ArchiveSourceClassOptions.SectionName).Get<ArchiveSourceClassOptions>()
        ?? throw new InvalidOperationException("Records.Archive.Web/appsettings.json has no Archive section.");

    /// <summary>The ingestion and its class table; the caller registers the context and the numbers. By default HR.Core knows everybody, with no unit.</summary>
    public static IServiceCollection AddArchiveIngestionForTests(this IServiceCollection services, FakeHrCoreLookupClient? lookup = null)
    {
        services.AddSingleton<IHrCoreLookupClient>(lookup ?? new FakeHrCoreLookupClient { KnowsEverybody = true });
        return services.AddArchiveIngestion(Settings.Value);
    }

    public static ArchiveIngestionService Ingestion(ArchiveDbContext db, ICodeGenerationClient codes, IHrCoreLookupClient? lookup = null,
        ArchiveSourceClassOptions? classes = null) =>
        new(db, codes, new ArchiveEmployeeUnits(db, lookup ?? new FakeHrCoreLookupClient { KnowsEverybody = true }),
            Options.Create(classes ?? Classes()), NullLogger<ArchiveIngestionService>.Instance);
}
