using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.Documents.QuestPdf;

public static class HrQuestPdfServiceCollectionExtensions
{
    /// <summary>Registers Arabic PDF fonts at startup (Docker-safe, no system fonts).</summary>
    /// <param name="organizationName">The agency's name of the deployment (<c>Organization:Name</c>), on every official document (PLAN-82).</param>
    public static IServiceCollection AddHrQuestPdfDocuments(this IServiceCollection services, string? organizationName)
    {
        HrQuestPdfBootstrap.EnsureInitialized();
        if (!string.IsNullOrWhiteSpace(organizationName))
            HrOfficialDocumentDefaults.OrganizationName = organizationName.Trim();
        return services;
    }
}
