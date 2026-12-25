using Microsoft.Extensions.Logging;
using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Application.Features.InboundEvents;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Context;
using HRManagement.MessageContracts.Events;
using MassTransit;
using MediatR;

namespace HR.Contracts.Infrastructure.Consumers;

internal static class ConsumeContextExtensions
{
    public static void ApplyExecutionContext<T>(this ConsumeContext<T> context, string sourceSystem) where T : class
    {
        var correlationId = context.MessageId?.ToString();
        if (context.Headers.TryGetHeader("X-Correlation-ID", out var headerValue))
        {
            correlationId = headerValue?.ToString();
        }
        HrContractsExecutionContextFlow.Set(correlationId, sourceSystem);
    }
}

public class CandidateAcceptedConsumer(IMediator mediator) : IConsumer<ICandidateAccepted>
{
    public async Task Consume(ConsumeContext<ICandidateAccepted> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        // FUN-029: v4 members read as null/false on v3 messages (default interface members).
        var m = context.Message;
        await mediator.Send(new ProcessCandidateAcceptedCommand(
            m.EmployeeId,
            m.EmploymentCategory,
            DateOnly.FromDateTime(m.ExpectedStartDate),
            m.FullName,
            m.RecruitmentApplicationId,
            RequisitionId: m.RequisitionId,
            OfferLetterId: m.OfferLetterId,
            OfferedSalary: m.OfferedSalary,
            GradeCode: m.GradeCode,
            LegalRegimeId: m.LegalRegimeId,
            EmploymentType: m.EmploymentType,
            IsInternalMobility: m.IsInternalMobility));
    }
}

public class EmployeeOfferAcceptedConsumer(IMediator mediator) : IConsumer<IEmployeeOfferAccepted>
{
    public async Task Consume(ConsumeContext<IEmployeeOfferAccepted> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        await mediator.Send(new ProcessCandidateAcceptedCommand(
            context.Message.EmployeeId,
            context.Message.EmploymentCategory,
            DateOnly.FromDateTime(context.Message.ExpectedStartDate)));
    }
}

public class ProbationEvaluationCompletedConsumer(IMediator mediator) : IConsumer<IProbationEvaluationCompleted>
{
    public async Task Consume(ConsumeContext<IProbationEvaluationCompleted> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        var result = Enum.TryParse<ProbationResult>(context.Message.Result, true, out var parsed)
            ? parsed
            : ProbationResult.Failed;
        await mediator.Send(new ProcessProbationEvaluationCompletedCommand(
            context.Message.EmployeeId,
            context.Message.ContractId,
            result,
            context.Message.EvaluatedBy,
            DateOnly.FromDateTime(context.Message.EvaluatedAt),
            context.Message.Notes));
    }
}

public class LeaveRequestedConsumer(IMediator mediator) : IConsumer<ILeaveRequested>
{
    public async Task Consume(ConsumeContext<ILeaveRequested> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        var leaveType = Enum.TryParse<LeaveType>(context.Message.LeaveType, true, out var parsed)
            ? parsed
            : LeaveType.Other;
        await mediator.Send(new ProcessLeaveRequestedCommand(
            context.Message.RequestId,
            context.Message.EmployeeId,
            leaveType,
            DateOnly.FromDateTime(context.Message.StartDate),
            DateOnly.FromDateTime(context.Message.EndDate),
            context.Message.DurationDays,
            context.Message.Notes,
            context.Message.OrgUnitId));
    }
}

public class AdvanceRequestedConsumer(IMediator mediator) : IConsumer<IAdvanceRequested>
{
    public async Task Consume(ConsumeContext<IAdvanceRequested> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        await mediator.Send(new ProcessAdvanceRequestedCommand(
            context.Message.RequestId,
            context.Message.EmployeeId,
            context.Message.Amount,
            context.Message.Reason,
            context.Message.OrgUnitId));
    }
}

public class JobChangeRequestedConsumer(IMediator mediator) : IConsumer<IJobChangeRequested>
{
    public async Task Consume(ConsumeContext<IJobChangeRequested> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        await mediator.Send(new ProcessJobChangeRequestedCommand(
            context.Message.RequestId,
            context.Message.EmployeeId,
            context.Message.CurrentTitle,
            context.Message.NewTitle,
            DateOnly.FromDateTime(context.Message.EffectiveDate),
            context.Message.Reason));
    }
}

/// <summary>
/// PLAN-61 (§4): a judgment opens one <c>Judicial</c> Draft by its reference (its case's id, when it is one, as the source's id). An empty
/// employee is refused for good and counted (G-ER-03); Compliance's case close publishes none since PLAN-61.
/// </summary>
public class LegalJudgmentIssuedConsumer(IMediator mediator) : IConsumer<ILegalJudgmentIssued>
{
    public async Task Consume(ConsumeContext<ILegalJudgmentIssued> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        var m = context.Message;
        await mediator.Send(new ProcessSeparationRequestCommand(
            m.EmployeeId,
            SeparationType.Judicial,
            DateOnly.FromDateTime(m.EffectiveDate),
            m.Notes,
            m.JudgmentRef,
            new SeparationRecordSource(
                SeparationSourceKind.Judicial,
                Guid.TryParse(m.CorrelationId, out var caseId) ? caseId : null,
                string.IsNullOrWhiteSpace(m.JudgmentRef) ? null : m.JudgmentRef)),
            context.CancellationToken);
    }
}

/// <summary>
/// PLAN-61 (§5, D-TBH-1): only a medical committee's retirement opens a separation — a <c>Medical</c> Draft with the committee report as
/// its source (its id from <c>CorrelationId</c>) and its evidence. A committee's limited duties (or any other reference) opens nothing; a
/// single doctor's recommendation (<c>IMedicalRecommendationIssued</c>) is not consumed here at all.
/// </summary>
public class MedicalDecisionIssuedConsumer(IMediator mediator, ILogger<MedicalDecisionIssuedConsumer> logger) : IConsumer<IMedicalDecisionIssued>
{
    public const string MedicalRetirement = "MEDICAL_RETIREMENT";

    public async Task Consume(ConsumeContext<IMedicalDecisionIssued> context)
    {
        var m = context.Message;
        if (!string.Equals(m.MedicalRef, MedicalRetirement, StringComparison.Ordinal))
        {
            logger.LogInformation("A medical decision that is not a retirement opens no separation.");
            return;
        }

        context.ApplyExecutionContext(m.SourceSystem);
        var reportId = Guid.TryParse(m.CorrelationId, out var id) ? id : (Guid?)null;
        await mediator.Send(new ProcessSeparationRequestCommand(
            m.EmployeeId,
            SeparationType.Medical,
            DateOnly.FromDateTime(m.EffectiveDate),
            // PLAN-79 (P-7, D-79-2): no reason from the message — Notes is deprecated and read by nobody; HR writes the Draft's own.
            null,
            m.MedicalRef,
            // With no report id there is no source reference, so no evidence either: HR enters the report's reference before the
            // submission (rule 4), never a placeholder.
            new SeparationRecordSource(
                SeparationSourceKind.Health,
                reportId,
                reportId is Guid report ? $"MedicalCommitteeReport:{report:D}" : null)),
            context.CancellationToken);
    }
}

/// <summary>PLAN-61 (§5): a resignation from another system (ESS, G-SEP-15, wave 2: no producer yet) opens one Draft by its reference.</summary>
public class ResignationSubmittedConsumer(IMediator mediator) : IConsumer<IResignationSubmitted>
{
    public async Task Consume(ConsumeContext<IResignationSubmitted> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        var m = context.Message;
        var requestId = Guid.TryParse(m.CorrelationId, out var id) ? id : (Guid?)null;
        await mediator.Send(new ProcessSeparationRequestCommand(
            m.EmployeeId,
            SeparationType.Resignation,
            DateOnly.FromDateTime(m.EffectiveDate),
            m.Reason,
            null,
            new SeparationRecordSource(
                SeparationSourceKind.Ess,
                requestId,
                requestId is Guid request ? $"Resignation:{request:D}" : null)),
            context.CancellationToken);
    }
}

public class TransactionRegisteredInDiwanConsumer(IMediator mediator) : IConsumer<ITransactionRegisteredInDiwan>
{
    public async Task Consume(ConsumeContext<ITransactionRegisteredInDiwan> context)
    {
        context.ApplyExecutionContext(context.Message.SourceSystem);
        await mediator.Send(new ProcessTransactionRegisteredInDiwanCommand(
            context.Message.TransactionId,
            context.Message.DiwanNumber));
    }
}
