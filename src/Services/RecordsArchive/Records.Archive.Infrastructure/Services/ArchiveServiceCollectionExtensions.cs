using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Records.Archive.Infrastructure.Services;

public static class ArchiveServiceCollectionExtensions
{
    /// <summary>
    /// PLAN-81 (P-4 to P-6): <see cref="ArchiveIngestionService"/>, the class table of <see cref="ArchiveSourceClassOptions"/> and the employees'
    /// units. The caller registers HR.Core's numbers (<c>AddHrCodeGeneration</c>) and its lookup (<c>AddHrCoreLookupClient</c>).
    /// </summary>
    public static IServiceCollection AddArchiveIngestion(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<ArchiveSourceClassOptions>(configuration.GetSection(ArchiveSourceClassOptions.SectionName));
        services.AddScoped<ArchiveEmployeeUnits>();
        services.AddScoped<ArchiveIngestionService>();
        return services;
    }

    /// <summary>
    /// PLAN-81 (P-10): what the archive's forms do — an item a person makes or edits, a loan, a digital file. The caller also registers
    /// <see cref="AddArchiveIngestion"/> and the file store's client (<c>AddHrFileReferenceClient</c>).
    /// </summary>
    public static IServiceCollection AddArchiveForms(this IServiceCollection services)
    {
        services.AddScoped<ArchiveManualItems>();
        services.AddScoped<ArchiveLoans>();
        services.AddScoped<ArchiveDigitalFiles>();
        services.AddScoped<ArchiveEmployeeLinks>();
        return services;
    }
}
