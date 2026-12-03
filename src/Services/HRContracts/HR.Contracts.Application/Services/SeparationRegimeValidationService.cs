using HRManagement.SharedKernel.Legal;

namespace HR.Contracts.Application.Services;

/// <summary>
/// SYR-009: the service regime's snapshot on a record at its execution, and the payroll regime code it maps to. PLAN-61: the type itself is
/// judged by <see cref="SeparationTypeCatalog"/> (at the creation, the edit, the submission and again at the execution), not here.
/// </summary>
public static class SeparationRegimeValidationService
{
    public static (string SourceRegimeId, string? PayrollRegimeCode) Snapshot(string regimeId) =>
        (regimeId, ServiceRegimeToPayrollMapper.MapToPayrollCode(regimeId));
}
