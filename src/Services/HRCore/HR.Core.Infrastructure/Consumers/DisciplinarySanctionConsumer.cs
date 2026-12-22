using HR.Core.Infrastructure.Services.Discipline;
using HRManagement.MessageContracts.Events;
using MassTransit;

namespace HR.Core.Infrastructure.Consumers;

/// <summary>
/// PLAN-76 (P-8, P-10): HR.Core's part of a typed disciplinary effect, bound to the message's agency. The effect's message writes the sanction
/// in force (and a suspension's start) once per decision; the appeal's message, for an executed typed decision that was modified or revoked,
/// gives the row the standing effect or ends it and lifts a suspension it no longer holds — once per appeal. A message with no effect, a
/// decision from before PLAN-76 and an upheld appeal change nothing. HR.Core runs the consumer outbox: the status, its history and
/// <c>IEmployeeStatusChanged</c> commit together.
/// </summary>
public sealed class DisciplinarySanctionConsumer(DisciplinarySanctionService sanctions)
    : IConsumer<IDisciplinaryActionTaken>, IConsumer<IDisciplinaryAppealDecided>
{
    public Task Consume(ConsumeContext<IDisciplinaryActionTaken> context)
    {
        var m = context.Message;
        return m.Effect is { } effect && m.EffectFrom is DateOnly from
            ? sanctions.ApplyEffectAsync(m.ActionId, m.EmployeeId, effect, from, context.CancellationToken)
            : Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<IDisciplinaryAppealDecided> context)
    {
        var m = context.Message;
        var revoked = string.Equals(m.Outcome, "Revoked", StringComparison.Ordinal);
        var modified = string.Equals(m.Outcome, "Modified", StringComparison.Ordinal);
        if (!m.EffectPublished || !m.EffectHadSnapshot || !(revoked || modified))
            return Task.CompletedTask;
        return sanctions.ApplyAppealAsync(m.ActionId, m.AppealId, m.Outcome, revoked ? null : m.StandingEffect, context.CancellationToken);
    }
}
