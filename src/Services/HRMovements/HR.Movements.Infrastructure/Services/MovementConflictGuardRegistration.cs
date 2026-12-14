using HR.Movements.Domain.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HR.Movements.Infrastructure.Services;

/// <summary>
/// PLAN-72 (P-5, P-6): the guard every change of a movement's state passes through, its ledger query, its one setting, and the
/// employee's eligibility from its owners (the two clients are registered by <c>AddHrCoreMovementEligibilityClient</c> and
/// <c>AddHrContractsOpenSeparationClient</c>).
/// </summary>
public static class MovementConflictGuardRegistration
{
    public static IServiceCollection AddMovementConflictGuard(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MovementConflictOptions>(configuration.GetSection(MovementConflictOptions.SectionName));
        services.AddScoped<IMovementLedgerQuery, MovementLedgerQuery>();
        services.Configure<MovementEligibilityOptions>(configuration.GetSection(MovementEligibilityOptions.SectionName));
        services.AddScoped<IEmployeeMovementEligibilityCheck, EmployeeMovementEligibilityCheck>();
        services.AddScoped<MovementConflictGuard>();
        return services;
    }
}
