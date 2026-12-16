using Microsoft.EntityFrameworkCore;
using Payroll.Application.Abstractions;
using Payroll.Application.Features.Movements;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.UnitTests;

/// <summary>PLAN-73: records the movement events a unit of work staged.</summary>
public sealed class Mov073RecordingEvents : IMovementPayEffectEventPublisher
{
    public List<MovementPayEffectAppliedEvent> Published { get; } = [];

    public Task PublishAppliedAsync(MovementPayEffectAppliedEvent message, CancellationToken ct)
    {
        Published.Add(message);
        return Task.CompletedTask;
    }
}

/// <summary>
/// PLAN-73: the movement service on PLAN-53's in-memory harness (<see cref="Iam053SalaryChangeHarness"/>: 15 November 2026; grade G5 —
/// scale value 4,500, bounds 4,000–6,000 — held by the employee at 4,500 in unit <c>Unit</c>, regime law50; grade G6 — 6,500, 6,000–8,000).
/// Every call uses a fresh context, as a delivery does.
/// </summary>
public static class Mov073PayEffectHarness
{
    public static readonly Guid OtherUnit = Guid.Parse("73000000-0000-4000-8000-0000000000b2");

    public static MovementPayEffectService Service(this Iam053SalaryChangeHarness h, PayrollDbContext db, Mov073RecordingEvents events)
    {
        var repository = new PayrollRepository(db);
        var applier = h.Applier(db);
        return new MovementPayEffectService(
            repository, new MovementPayPlanner(repository, h.Rules(db), applier, h.Calendar), applier, events, h.Calendar);
    }

    public static TransferPayEffectCommand Transfer(
        Guid request,
        DateOnly effective,
        string? targetGrade = null,
        Guid? to = null,
        string? regime = "law50",
        ApprovedPayEstimate? approved = null,
        Guid? employee = null) => new(
        request,
        employee ?? Iam053SalaryChangeHarness.Employee,
        Iam053SalaryChangeHarness.Unit,
        to ?? OtherUnit,
        effective,
        targetGrade,
        regime,
        new DateTime(2026, 11, 15, 9, 0, 0, DateTimeKind.Utc),
        false,
        approved);

    public static async Task<MovementPayEffectResult> ApplyAsync(
        this Iam053SalaryChangeHarness h, TransferPayEffectCommand command, Mov073RecordingEvents? events = null)
    {
        await using var db = h.Db();
        return await h.Service(db, events ?? new Mov073RecordingEvents()).ApplyTransferAsync(command, CancellationToken.None);
    }

    public static async Task<MovementPayEffectResult> CompensateAsync(this Iam053SalaryChangeHarness h, Guid request, Mov073RecordingEvents? events = null)
    {
        await using var db = h.Db();
        return await h.Service(db, events ?? new Mov073RecordingEvents())
            .CompensateTransferAsync(request, Iam053SalaryChangeHarness.Employee, new DateTime(2026, 11, 15, 9, 0, 0, DateTimeKind.Utc), CancellationToken.None);
    }

    public static async Task<(List<EmployeePayProfile> Profiles, List<PayProfileChangeRequest> Requests, List<MovementPayEffect> Effects, int Adjustments)>
        StateAsync(this Iam053SalaryChangeHarness h)
    {
        await using var db = h.Db();
        return (
            await db.EmployeePayProfiles.AsNoTracking().Where(p => p.EmployeeId == Iam053SalaryChangeHarness.Employee).OrderBy(p => p.EffectiveFrom).ThenBy(p => p.CreatedAt).ToListAsync(),
            await db.PayProfileChangeRequests.AsNoTracking().Where(r => r.EmployeeId == Iam053SalaryChangeHarness.Employee).OrderBy(r => r.RequestedAt).ToListAsync(),
            await db.MovementPayEffects.AsNoTracking().ToListAsync(),
            await db.PayrollAdjustments.CountAsync());
    }

    public static EmployeePayProfile Active(this List<EmployeePayProfile> profiles) => profiles.Single(p => p.IsActive);
}
