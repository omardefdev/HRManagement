using System.Net.Http.Json;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace HR.Movements.Infrastructure.Services;

/// <summary>PLAN-72 (P-6): the eligibility call's one setting (<c>Movements:Eligibility</c>).</summary>
public sealed class MovementEligibilityOptions
{
    public const string SectionName = "Movements:Eligibility";

    /// <summary>Both owners answer within this time, or the movement is refused (D-72-4).</summary>
    public int TimeoutSeconds { get; set; } = 5;
}

/// <summary>PLAN-72 (P-6): HR.Contracts' base URL, the one approved key (the docker DNS name in every chain).</summary>
public static class HrContractsEndpoint
{
    public const string Key = "Integration:HrContractsBaseUrl";
    public const string DevelopmentDefault = "http://localhost:5020";

    public static Uri RequireBaseUri(IConfiguration configuration, IHostEnvironment? environment = null) =>
        new(ServiceEndpoint.Require(configuration, Key, DevelopmentDefault, [], environment) + "/");
}

/// <summary>PLAN-72 (P-6): HR.Core's answer — the status, whether it stops a movement, a running leave.</summary>
public sealed class HrCoreMovementEligibilityClient(IHttpClientFactory factory)
{
    public const string HttpClientName = "HrCoreMovementEligibility";

    public async Task<EmployeeMovementStatusAnswer> GetAsync(Guid employeeId, CancellationToken ct)
    {
        using var response = await factory.CreateClient(HttpClientName)
            .GetAsync(new Uri($"api/internal/employees/{employeeId:D}/movement-eligibility", UriKind.Relative), ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<EmployeeMovementStatusAnswer>(ct)
               ?? throw new InvalidOperationException("HR.Core gave no movement eligibility.");
    }

    /// <summary>PLAN-74 (P-5, P-6): a free funded position of the grade for the employee's promotion, or the one held for this request.</summary>
    public async Task<PromotionVacancyAnswer> GetVacancyAsync(Guid employeeId, string gradeCode, DateOnly onDate, Guid promotionRequestId, CancellationToken ct)
    {
        var path = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"api/internal/employees/{employeeId:D}/promotion-vacancy?gradeCode={Uri.EscapeDataString(gradeCode)}&onDate={onDate:yyyy-MM-dd}&promotionRequestId={promotionRequestId:D}");
        using var response = await factory.CreateClient(HttpClientName).GetAsync(new Uri(path, UriKind.Relative), ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PromotionVacancyAnswer>(ct)
               ?? throw new InvalidOperationException("HR.Core gave no vacancy answer.");
    }

    /// <summary>PLAN-76 (P-9): the disciplinary sanctions in force on <paramref name="onDate"/> (HR.Core's <c>active-sanctions</c>).</summary>
    public async Task<ActiveSanctionsAnswer> GetActiveSanctionsAsync(Guid employeeId, DateOnly onDate, CancellationToken ct)
    {
        var path = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"api/internal/employees/{employeeId:D}/active-sanctions?on={onDate:yyyy-MM-dd}");
        using var response = await factory.CreateClient(HttpClientName).GetAsync(new Uri(path, UriKind.Relative), ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ActiveSanctionsAnswer>(ct)
               ?? throw new InvalidOperationException("HR.Core gave no sanctions answer.");
    }
}

/// <summary>PLAN-76 (P-9): HR.Core's sanctions in force on a day (its route <c>active-sanctions</c>, beside <c>lifecycle-flags</c>).</summary>
public sealed record ActiveSanctionsAnswer(Guid EmployeeId, DateOnly On, IReadOnlyList<ActiveSanctionItem> Sanctions);

public sealed record ActiveSanctionItem(
    Guid ActionId, string SanctionCode, string SanctionName, string Category, DateOnly EffectFrom, DateOnly? SuspensionLastDay,
    DateOnly? PromotionBlockedUntil, DateOnly? RaiseBlockedUntil, DateOnly? ErasureDueOn, bool IsLab);

/// <summary>PLAN-72 (P-6): HR.Contracts' answer — whether the employee has an open separation record.</summary>
public sealed class HrContractsOpenSeparationClient(IHttpClientFactory factory)
{
    public const string HttpClientName = "HrContractsOpenSeparation";

    public async Task<OpenSeparationAnswer> GetAsync(Guid employeeId, CancellationToken ct)
    {
        using var response = await factory.CreateClient(HttpClientName)
            .GetAsync(new Uri($"api/internal/employees/{employeeId:D}/open-separation", UriKind.Relative), ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OpenSeparationAnswer>(ct)
               ?? throw new InvalidOperationException("HR.Contracts gave no separation answer.");
    }
}

/// <summary>
/// PLAN-72 (§2, P-6, D-72-3, D-72-4): each fact is asked of its owner at every decision — the status of HR.Core, an open
/// separation record of HR.Contracts — with a short timeout and no cache. Any failure (a timeout, a refusal, an error, an
/// answer it cannot read or one about another employee) is «تعذّر التحقق من حالة الموظف»: the movement is refused.
/// </summary>
public sealed class EmployeeMovementEligibilityCheck(
    HrCoreMovementEligibilityClient core,
    HrContractsOpenSeparationClient contracts,
    IOptions<MovementEligibilityOptions> options) : IEmployeeMovementEligibilityCheck
{
    public async Task<EmployeeMovementEligibility> CheckAsync(Guid employeeId, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds)));
        EmployeeMovementStatusAnswer status;
        OpenSeparationAnswer separation;
        try
        {
            var statusCall = core.GetAsync(employeeId, timeout.Token);
            var separationCall = contracts.GetAsync(employeeId, timeout.Token);
            await Task.WhenAll(statusCall, separationCall);
            status = await statusCall;
            separation = await separationCall;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return EmployeeMovementEligibility.CannotRead();
        }

        return Decide(employeeId, status, separation);
    }

    /// <summary>The owners' answers as reasons and notices (D-72-3); an answer about another employee or an unknown reason cannot be read.</summary>
    public static EmployeeMovementEligibility Decide(Guid employeeId, EmployeeMovementStatusAnswer status, OpenSeparationAnswer separation)
    {
        if (status.EmployeeId != employeeId || separation.EmployeeId != employeeId)
            return EmployeeMovementEligibility.CannotRead();

        var reasons = new List<string>();
        if (status.StopsMovement)
        {
            reasons.Add(status.StopReason switch
            {
                EmployeeMovementStatusRules.Separated => EmployeeMovementEligibility.Separated,
                EmployeeMovementStatusRules.Suspended => EmployeeMovementEligibility.Suspended,
                _ => EmployeeMovementEligibility.Unreadable,
            });
        }

        if (separation.HasOpenSeparation)
            reasons.Add(EmployeeMovementEligibility.OpenSeparation);

        return reasons.Count > 0
            ? EmployeeMovementEligibility.NotMovable(reasons)
            : EmployeeMovementEligibility.Movable(status.OnLeave ? [EmployeeMovementEligibility.OnLeaveNotice] : null);
    }
}

/// <summary>PLAN-72 (P-6): the two service clients, each a registration of the wiring matrix.</summary>
public static class EmployeeMovementEligibilityRegistration
{
    public static IServiceCollection AddHrCoreMovementEligibilityClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddServiceEndpointWarnings();
        services.AddServiceAuthenticatedClient(HrCoreMovementEligibilityClient.HttpClientName, HrCoreEndpoint.RequireBaseUri(configuration));
        services.AddScoped<HrCoreMovementEligibilityClient>();
        return services;
    }

    public static IServiceCollection AddHrContractsOpenSeparationClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddServiceEndpointWarnings();
        services.AddServiceAuthenticatedClient(HrContractsOpenSeparationClient.HttpClientName, HrContractsEndpoint.RequireBaseUri(configuration));
        services.AddScoped<HrContractsOpenSeparationClient>();
        return services;
    }
}
