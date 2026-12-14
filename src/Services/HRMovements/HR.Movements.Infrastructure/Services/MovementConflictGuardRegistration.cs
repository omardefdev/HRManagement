using HR.Movements.Domain.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HR.Movements.Infrastructure.Services;

/// <summary>PLAN-72 (P-5): the guard every change of a movement's state passes through, its ledger query and its one setting.</summary>
public static class MovementConflictGuardRegistration
{
    public static IServiceCollection AddMovementConflictGuard(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MovementConflictOptions>(configuration.GetSection(MovementConflictOptions.SectionName));
        services.AddScoped<IMovementLedgerQuery, MovementLedgerQuery>();
        services.AddScoped<IEmployeeMovementEligibilityCheck, NoEligibilitySourceYet>();
        services.AddScoped<MovementConflictGuard>();
        return services;
    }
}
