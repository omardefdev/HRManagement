using Microsoft.Extensions.Configuration;

namespace HRManagement.ServiceDefaults;

public static class HrGatewayConfigurationExtensions
{
    public const string InternalBaseUrlKey = "HrGateway:InternalBaseUrl";

    public static string RequireInternalBaseUrl(IConfiguration configuration)
    {
        var baseUrl = configuration[InternalBaseUrlKey]?.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException(
                $"{InternalBaseUrlKey} is required for server-side File API calls (RegisterReferenceAsync).");
        }

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(
                $"{InternalBaseUrlKey} must be an absolute URL (e.g. http://hr-gateway:8080).");
        }

        ValidateInternalBaseUrlForContainer(baseUrl, uri);
        return baseUrl.TrimEnd('/');
    }

    /// <summary>
    /// PLAN-69 (P-8): File.Storage's own address for the file-reference client, as File.Storage's other service callers have it
    /// (<c>Integration:FileStorageBaseUrl</c>, e.g. http://file-storage-web:8080). Through the gateway the call carried a token whose
    /// audience the gateway refuses, became anonymous and was never delivered.
    /// </summary>
    public const string FileStorageBaseUrlKey = "Integration:FileStorageBaseUrl";

    public static string RequireFileStorageBaseUrl(IConfiguration configuration)
    {
        var baseUrl = configuration[FileStorageBaseUrlKey]?.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException(
                $"{FileStorageBaseUrlKey} is required for server-side File API calls (RegisterReferenceAsync).");
        }

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(
                $"{FileStorageBaseUrlKey} must be an absolute URL (e.g. http://file-storage-web:8080).");
        }

        if (IsRunningInContainer() && IsLocalhost(uri))
        {
            throw new InvalidOperationException(
                $"{FileStorageBaseUrlKey} must use Docker service DNS (e.g. http://file-storage-web:8080) when running in a container. " +
                $"Current value: {baseUrl}");
        }

        return baseUrl.TrimEnd('/');
    }

    internal static void ValidateInternalBaseUrlForContainer(string baseUrl, Uri? uri = null)
    {
        uri ??= new Uri(baseUrl, UriKind.Absolute);
        if (!IsRunningInContainer())
            return;

        if (IsLocalhost(uri))
        {
            throw new InvalidOperationException(
                $"{InternalBaseUrlKey} must use Docker service DNS (e.g. http://hr-gateway:8080) when running in a container. " +
                $"Current value: {baseUrl}");
        }
    }

    internal static bool IsRunningInContainer() =>
        string.Equals(
            Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"),
            "true",
            StringComparison.OrdinalIgnoreCase);

    private static bool IsLocalhost(Uri uri) =>
        string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
        || uri.Host == "::1";
}
