using FluentValidation;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Application.Services;

/// <summary>
/// PLAN-85 (P-10): a record that names an employee and a contract names a contract of that employee, active or waiting — the list the form
/// offers. What a record already holds stays while the pair is not changed; an ended contract stays while it is the record's own.
/// </summary>
public static class EmployeeContractRule
{
    public const string NotHisContractMessage = "العقد: العقد المختار ليس عقداً نافذاً للموظف المختار.";

    public static async Task RequireAsync(
        IContractsRepository repository, Guid employeeId, Guid? contractId, (Guid EmployeeId, Guid? ContractId)? stored, CancellationToken ct)
    {
        if (contractId is not { } id || stored == (employeeId, contractId))
            return;
        var kept = stored?.ContractId == contractId;
        var his = await repository.Contracts.AsNoTracking().AnyAsync(
            c => c.Id == id && c.EmployeeId == employeeId
                 && (kept || c.Status == ContractStatus.Active || c.Status == ContractStatus.Pending), ct);
        if (!his)
            throw new ValidationException(NotHisContractMessage);
    }
}
