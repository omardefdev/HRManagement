using System.Globalization;
using System.Net.Http.Json;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HR.Movements.Infrastructure.Services;

/// <summary>PLAN-73 (P-8): the estimate call's one setting (<c>Movements:PayEstimate</c>).</summary>
public sealed class MovementPayEstimateOptions
{
    public const string SectionName = "Movements:PayEstimate";

    /// <summary>Payroll answers within this time, or the estimate is unavailable (and a transfer with a target grade is not approved).</summary>
    public int TimeoutSeconds { get; set; } = 5;
}

/// <summary>PLAN-73 (P-8): Payroll's base URL for HR.Movements (the docker DNS name in every chain).</summary>
public static class PayrollEndpoint
{
    public const string Key = "Integration:PayrollBaseUrl";
    public const string DevelopmentDefault = "http://localhost:5040";

    public static Uri RequireBaseUri(IConfiguration configuration, IHostEnvironment? environment = null) =>
        new(ServiceEndpoint.Require(configuration, Key, DevelopmentDefault, [], environment) + "/");
}

/// <summary>Payroll's estimate, or <see cref="Unavailable"/> when Payroll did not answer: the caller never guesses one.</summary>
public sealed record MovementPayEstimate(bool Available, MovementPayPreviewAnswer? Answer)
{
    public static readonly MovementPayEstimate Unavailable = new(false, null);

    public string? Refusal => Answer?.Refusal;

    public bool Usable => Available && Answer is not null && Answer.Refusal is null;
}

/// <summary>PLAN-73 (P-8): Payroll's estimate of a transfer's pay effect, and the grades in force for the pages' list. No cache.</summary>
public interface IMovementPayEstimateClient
{
    Task<MovementPayEstimate> EstimateAsync(Guid employeeId, string targetGradeCode, DateOnly effectiveDate, Guid toOrgUnitId, CancellationToken ct);

    /// <summary>The grades in force on the date, or null when Payroll did not answer.</summary>
    Task<IReadOnlyList<MovementPayGradeOption>?> GradesAsync(DateOnly asOf, CancellationToken ct);

    /// <summary>PLAN-74 (P-4): the employee's grade, the day he entered it and the higher grades, or null when Payroll did not answer.</summary>
    Task<MovementGradeStandingAnswer?> GradeStandingAsync(Guid employeeId, DateOnly asOf, CancellationToken ct);

    /// <summary>PLAN-74 (P-8): Payroll's estimate of a promotion's pay effect (the same answer as a transfer's, with the promotion's checks).</summary>
    Task<MovementPayEstimate> EstimatePromotionAsync(Guid employeeId, string fromGradeCode, string toGradeCode, DateOnly effectiveDate, CancellationToken ct);
}

public sealed class MovementPayEstimateClient(
    IHttpClientFactory factory, IOptions<MovementPayEstimateOptions> options, ILogger<MovementPayEstimateClient>? logger = null) : IMovementPayEstimateClient
{
    public const string HttpClientName = "PayrollMovementPayPreview";

    private readonly ILogger _logger = logger ?? NullLogger<MovementPayEstimateClient>.Instance;

    public async Task<MovementPayEstimate> EstimateAsync(Guid employeeId, string targetGradeCode, DateOnly effectiveDate, Guid toOrgUnitId, CancellationToken ct)
    {
        var path = string.Create(CultureInfo.InvariantCulture,
            $"api/internal/movement-pay-preview?employeeId={employeeId:D}&targetGradeCode={Uri.EscapeDataString(targetGradeCode)}&effectiveDate={effectiveDate:yyyy-MM-dd}&toOrgUnitId={toOrgUnitId:D}");
        var answer = await GetAsync<MovementPayPreviewAnswer>(path, employeeId, ct);
        return answer is null ? MovementPayEstimate.Unavailable : new MovementPayEstimate(true, answer);
    }

    public Task<MovementGradeStandingAnswer?> GradeStandingAsync(Guid employeeId, DateOnly asOf, CancellationToken ct) =>
        GetAsync<MovementGradeStandingAnswer>(
            string.Create(CultureInfo.InvariantCulture, $"api/internal/movement-pay-preview/grade-standing?employeeId={employeeId:D}&asOf={asOf:yyyy-MM-dd}"),
            employeeId, ct);

    public async Task<MovementPayEstimate> EstimatePromotionAsync(
        Guid employeeId, string fromGradeCode, string toGradeCode, DateOnly effectiveDate, CancellationToken ct)
    {
        var path = string.Create(CultureInfo.InvariantCulture,
            $"api/internal/movement-pay-preview/promotion?employeeId={employeeId:D}&fromGradeCode={Uri.EscapeDataString(fromGradeCode)}&toGradeCode={Uri.EscapeDataString(toGradeCode)}&effectiveDate={effectiveDate:yyyy-MM-dd}");
        var answer = await GetAsync<MovementPayPreviewAnswer>(path, employeeId, ct);
        return answer is null ? MovementPayEstimate.Unavailable : new MovementPayEstimate(true, answer);
    }

    public Task<IReadOnlyList<MovementPayGradeOption>?> GradesAsync(DateOnly asOf, CancellationToken ct) =>
        GetAsync<IReadOnlyList<MovementPayGradeOption>>(
            string.Create(CultureInfo.InvariantCulture, $"api/internal/movement-pay-preview/grades?asOf={asOf:yyyy-MM-dd}"), null, ct);

    private async Task<T?> GetAsync<T>(string path, Guid? employeeId, CancellationToken ct) where T : class
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
        try
        {
            using var response = await factory.CreateClient(HttpClientName).GetAsync(new Uri(path, UriKind.Relative), timeout.Token);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or System.Text.Json.JsonException
                                       or InvalidOperationException)
        {
            if (ct.IsCancellationRequested)
                throw;
            // Ids only: never an amount in a log line.
            _logger.LogWarning(ex, "Payroll's movement pay estimate did not answer (employee {EmployeeId}); the estimate is unavailable.", employeeId);
            return null;
        }
    }
}

/// <summary>PLAN-73 (P-8): the client of Payroll's estimate, a registration of the wiring matrix.</summary>
public static class MovementPayEstimateRegistration
{
    public static IServiceCollection AddPayrollMovementPayPreviewClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddServiceEndpointWarnings();
        services.AddOptions<MovementPayEstimateOptions>().Bind(configuration.GetSection(MovementPayEstimateOptions.SectionName));
        services.AddServiceAuthenticatedClient(MovementPayEstimateClient.HttpClientName, PayrollEndpoint.RequireBaseUri(configuration));
        services.AddScoped<IMovementPayEstimateClient, MovementPayEstimateClient>();
        // PLAN-74 (P-4): a promotion's grade, read from Payroll through the same client.
        services.AddScoped<PromotionGradeSource>();
        return services;
    }
}
