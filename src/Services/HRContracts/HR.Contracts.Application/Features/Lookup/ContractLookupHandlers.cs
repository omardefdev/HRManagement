using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Models;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HR.Contracts.Application.Features.Lookup;

/// <summary>
/// PLAN-60 (§6, G-SEP-11): the separation forms list the chosen employee's own <c>Active</c> and <c>Pending</c> contracts, inside
/// PLAN-52's scope — never the newest 500 contracts of everyone. No employee chosen, no contract offered.
/// </summary>
/// <param name="EmployeeId">The chosen employee.</param>
/// <param name="ContractIdsInScope">PLAN-52 (review 3, P-4): for a restricted caller, the ids of the contracts of his scope (a query of the same
/// context, so it composes into one statement); null for an unrestricted caller.</param>
/// <param name="IncludeEnded">PLAN-85 (P-5): the ended contracts too, for a list's filter.</param>
public record GetEmployeeContractsLookupQuery(Guid EmployeeId, IQueryable<Guid>? ContractIdsInScope = null, bool IncludeEnded = false)
    : IRequest<IReadOnlyList<ContractLookupItem>>;

public class GetEmployeeContractsLookupHandler(IContractsRepository repository)
    : IRequestHandler<GetEmployeeContractsLookupQuery, IReadOnlyList<ContractLookupItem>>
{
    public async Task<IReadOnlyList<ContractLookupItem>> Handle(GetEmployeeContractsLookupQuery request, CancellationToken cancellationToken)
    {
        if (request.EmployeeId == Guid.Empty)
            return [];

        var contracts = repository.Contracts.AsNoTracking()
            .Where(c => c.EmployeeId == request.EmployeeId
                        && (request.IncludeEnded
                            || c.Status == HR.Contracts.Domain.Enums.ContractStatus.Active
                            || c.Status == HR.Contracts.Domain.Enums.ContractStatus.Pending));
        if (request.ContractIdsInScope is { } inScope)
            contracts = contracts.Where(c => inScope.Contains(c.Id));
        return await contracts
            .Include(c => c.ContractType)
            .OrderByDescending(c => c.StartDate)
            .Select(c => new ContractLookupItem(
                c.Id,
                c.ContractType.NameAr + " — " + (c.Status == HR.Contracts.Domain.Enums.ContractStatus.Active ? "نشط"
                    : c.Status == HR.Contracts.Domain.Enums.ContractStatus.Pending ? "قيد الانتظار" : "منتهي")
                + " — من " + c.StartDate.ToString()))
            .ToListAsync(cancellationToken);
    }
}
