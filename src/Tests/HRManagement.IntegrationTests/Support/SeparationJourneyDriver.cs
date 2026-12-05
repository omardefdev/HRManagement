using HR.Contracts.Application.Features.SeparationRecords;
using HR.Contracts.Application.Models;
using HR.Contracts.Domain.Enums;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults.Workflow.CrossService;
using HRManagement.TestSupport.Workflow;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.IntegrationTests.Support;

/// <summary>
/// PLAN-60 (P-13): an integration test reaches a separation's status the way the product does — the one creation path, a submission to
/// PLAN-46's fake engine, the engine's outcome applied as the consumer applies it, the numbered decision, the employee's notification —
/// never by writing a status. Each call opens its own scope of <paramref name="services"/>, as each request does.
/// </summary>
public static class SeparationJourneyDriver
{
    public static readonly Guid Maker = Guid.Parse("60d00000-0000-4000-8000-0000000000a1");
    public static readonly Guid Reviewer = Guid.Parse("60d00000-0000-4000-8000-0000000000a2");
    public static readonly Guid Authority = Guid.Parse("60d00000-0000-4000-8000-0000000000a3");
    public static readonly Guid Checker = Guid.Parse("60d00000-0000-4000-8000-0000000000a4");

    /// <summary>
    /// PLAN-63 (review): the saga's row as the saga writes it when it consumes its start (these hosts' publisher is a spy, so no saga
    /// runs): waiting for its parties, compensating by marker. A record's cancel after its execution needs it.
    /// </summary>
    public static Task SagaStartedAsync(IServiceProvider services, Guid record, string pendingParties = "Payroll") =>
        InScopeAsync(services, async sp =>
        {
            var db = sp.GetRequiredService<HR.Contracts.Infrastructure.Data.ContractsDbContext>();
            db.SeparationSagaStates.Add(new HR.Contracts.Infrastructure.Sagas.SeparationSagaState
            {
                CorrelationId = record,
                SeparationRecordId = record,
                CurrentState = "AwaitingParties",
                EmployeeId = Guid.NewGuid(),
                SeparationType = "Termination",
                PendingParties = pendingParties,
                CompensatesByMarker = true
            });
            await db.SaveChangesAsync();
            return true;
        });

    public static async Task<T> InScopeAsync<T>(IServiceProvider services, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    /// <summary>
    /// PLAN-61 (P-12): the default type is <c>Termination</c> — no notice and no evidence — because these tests execute records effective
    /// today or earlier, and the type is not their point. A resignation now needs 30 days' notice (or an exception and the sensitive chain).
    /// Each type that needs evidence carries it.
    /// </summary>
    public static Task<Guid> CreateAsync(
        IServiceProvider services, Guid employeeId, Guid? contractId, DateOnly effectiveDate, SeparationType type = SeparationType.Termination) =>
        InScopeAsync(services, async sp =>
        {
            var created = await sp.GetRequiredService<IMediator>().Send(new CreateSeparationRecordCommand(
                new SeparationRecordDto(null, employeeId, contractId, type, effectiveDate, "اختبار تكامل", null,
                    EvidenceReference: EvidenceFor(type), EvidenceDate: type == SeparationType.Death ? effectiveDate : null)));
            Assert.True(created.Success, created.Error);
            return created.Record!.Id;
        });

    /// <summary>PLAN-61 (rule 4): the evidence reference a type's submission needs.</summary>
    public static string? EvidenceFor(SeparationType type) => type switch
    {
        SeparationType.Resignation => "كتاب الاستقالة المسجل",
        SeparationType.Disciplinary => "قرار تأديبي نهائي",
        SeparationType.Judicial => "حكم قضائي مبرم",
        SeparationType.Medical => "تقرير اللجنة الطبية",
        SeparationType.Death => "شهادة الوفاة",
        _ => null
    };

    /// <summary>Submitted by the maker and approved by the engine (both steps), applied as the consumer applies it.</summary>
    public static Task ApproveAsync(IServiceProvider services, Guid id) =>
        InScopeAsync(services, async sp =>
        {
            var submitted = await sp.GetRequiredService<IMediator>().Send(new SubmitSeparationCommand(id, Maker));
            Assert.True(submitted.Success, submitted.Error);
            await sp.GetRequiredService<SeparationApprovalService>().ApplyOutcomeAsync(FakeWorkflowApprovalClient.Outcome(
                "SeparationRecord", id, submitted.InstanceId!.Value, WorkflowApprovalOutcomes.Approved, null, Authority,
                decisions:
                [
                    new WorkflowStepDecisionDto(1, "hr-core", Reviewer, "Approved", DateTime.UtcNow),
                    new WorkflowStepDecisionDto(2, "hr-management-approver", Authority, "Approved", DateTime.UtcNow)
                ]));
            return 0;
        });

    public static Task<string> IssueDecisionAsync(IServiceProvider services, Guid id) =>
        InScopeAsync(services, async sp =>
        {
            var issued = await sp.GetRequiredService<IMediator>().Send(new IssueSeparationDecisionCommand(id, Checker, "المدقق"));
            Assert.True(issued.Success, issued.Error);
            return issued.Decision!.DecisionNumber;
        });

    public static Task NotifyAsync(IServiceProvider services, Guid id) =>
        InScopeAsync(services, async sp =>
        {
            var done = await sp.GetRequiredService<IMediator>().Send(new CompleteManualStepCommand(
                id, SeparationStep.EmployeeNotified, "notice:integration", null, null, Maker, null));
            Assert.True(done.Success, done.Error);
            return 0;
        });

    /// <summary>Created, approved, with its decision and its notification: what an execution needs.</summary>
    public static async Task<Guid> ReadyToExecuteAsync(
        IServiceProvider services, Guid employeeId, Guid? contractId, DateOnly effectiveDate, bool notify = true)
    {
        var id = await CreateAsync(services, employeeId, contractId, effectiveDate);
        await ApproveAsync(services, id);
        await IssueDecisionAsync(services, id);
        if (notify)
            await NotifyAsync(services, id);
        return id;
    }

    public static Task<(bool Success, string? Error)> ExecuteAsync(IServiceProvider services, Guid id) =>
        InScopeAsync(services, sp => sp.GetRequiredService<IMediator>().Send(new ExecuteSeparationCommand(id, Checker)));
}
