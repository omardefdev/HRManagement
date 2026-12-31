using MediatR;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.PayProfileChanges;
using Payroll.Application.Services;
using Payroll.Domain.Enums;
using Payroll.Domain.Services;

namespace Payroll.Application.Features.InboundEvents;

public record HandleEmployeeServiceRegimeSetCommand(
    Guid EmployeeId, string? PayrollRegimeCode, DateOnly EffectiveFrom, string DecisionReference) : IRequest;

/// <summary>
/// PLAN-82 (P-10): the regime two people decided reaches the employee's pay profile. A profile without a code, or one that was never in force,
/// takes it from <see cref="HandleEmployeeCreatedHandler"/>, the one writer of such a profile; over a profile in force
/// another code is a new version through the applier, never before the version it replaces. What the applier refuses is thrown: the message ends
/// in the error queue with the reason, and nobody is paid by a regime he no longer has without a sign of it.
/// </summary>
public class HandleEmployeeServiceRegimeSetHandler(IPayrollRepository repository, IPayProfileChangeApplier applier, IPayrollCalendar calendar)
    : IRequestHandler<HandleEmployeeServiceRegimeSetCommand>
{
    public async Task Handle(HandleEmployeeServiceRegimeSetCommand request, CancellationToken cancellationToken)
    {
        var code = string.IsNullOrWhiteSpace(request.PayrollRegimeCode) ? null : request.PayrollRegimeCode.Trim();
        var profiles = await repository.EmployeePayProfiles.Where(p => p.EmployeeId == request.EmployeeId).ToListAsync(cancellationToken);
        var current = EmployeePayProfileVersioning.PreviousOf(profiles);
        var present = string.IsNullOrWhiteSpace(current?.RegimeCode) ? null : current.RegimeCode.Trim();
        if (current is null || present is null || EmployeePayProfileVersioning.IsPlaceholder(current))
        {
            await new HandleEmployeeCreatedHandler(repository, calendar).Handle(
                new HandleEmployeeCreatedCommand(request.EmployeeId, PayrollRegimeCode: code, RegimeDecided: true), cancellationToken);
            return;
        }

        if (string.Equals(present, code, StringComparison.OrdinalIgnoreCase))
            return;

        var inForceSince = EmployeePayProfileVersioning.ToCalendarDate(current.EffectiveFrom);
        var staged = await applier.StageSystemChangeAsync(
            new PayProfileSystemChange(
                request.EmployeeId, PayProfileChangeKind.Placement, PayProfileChangeSource.Correction, request.DecisionReference, null, null,
                request.EffectiveFrom > inForceSince ? request.EffectiveFrom : inForceSince)
            {
                ProposedRegimeCode = code,
                ClearsRegimeCode = code is null,
            },
            cancellationToken);
        if (!staged.Success)
        {
            throw new InvalidOperationException(
                $"The service regime of employee {request.EmployeeId} was not applied to the pay profile: {staged.Result.Error}");
        }

        // A concurrent change of the same profile fails this save, and the bus delivers the message again over the settled state.
        await repository.SaveChangesAsync(cancellationToken);
    }
}
