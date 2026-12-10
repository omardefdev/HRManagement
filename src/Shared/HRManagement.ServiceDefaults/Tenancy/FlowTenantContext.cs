using HRManagement.SharedKernel.Tenancy;

namespace HRManagement.ServiceDefaults.Tenancy;

/// <summary>
/// PLAN-69 (P-5): the tenant context of a database whose every reader and writer is system code that names the agency itself (the
/// gateway's audit): the agency is <see cref="TenantIdFlow"/>'s only, never a signed-in caller's claim, so the code that reads an
/// agency's rows enters it (<see cref="TenantIdFlow.Enter"/>, <see cref="TenantScope.RunForEachAsync(IServiceProvider, string, Func{IServiceProvider, Guid, CancellationToken, Task}, CancellationToken, Microsoft.Extensions.Logging.ILogger?)"/>).
/// </summary>
public sealed class FlowTenantContext : ITenantContext
{
    public static readonly FlowTenantContext Instance = new();

    public Guid? TenantId => TenantIdFlow.Get();

    public bool IsPlatformOperator => false;

    public Guid RequireTenantId() => TenantId ?? throw new InvalidOperationException("No agency entered (TenantIdFlow).");
}
