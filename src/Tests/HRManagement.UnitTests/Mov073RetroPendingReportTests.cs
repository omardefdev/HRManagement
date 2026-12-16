using Microsoft.EntityFrameworkCore;
using Payroll.Application.Features.Movements;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-73 (P-6, D-MOV-8): the pending retroactive differences' report lists what is owed and not paid — the rows with an amount, not a
/// compensated movement's, newest stretch first, paged, with their total. (Its branch scope is the employee's: the generated walk of
/// <c>Iam053PayrollScopeHttpTests</c>.)
/// </summary>
public sealed class Mov073RetroPendingReportTests
{
    private static PayrollDbContext Db(string name) => new(new DbContextOptionsBuilder<PayrollDbContext>().UseInMemoryDatabase(name).Options);

    private static MovementPayEffect Effect(Guid employee, decimal? amount, int month, MovementPayCompensation compensation = MovementPayCompensation.None) => new()
    {
        MovementType = MovementPayEffectKind.Transfer,
        MovementRequestId = Guid.NewGuid(),
        EmployeeId = employee,
        EffectiveDate = new DateOnly(2026, month, 10),
        AppliedFrom = new DateOnly(2026, month + 1, 1),
        Outcome = MovementPayEffectOutcome.Applied,
        PendingRetroAmount = amount,
        PendingFrom = amount is null ? null : new DateOnly(2026, month, 10),
        PendingTo = amount is null ? null : new DateOnly(2026, month, DateTime.DaysInMonth(2026, month)),
        Compensation = compensation,
        ExecutedAt = new DateTime(2026, month, 10, 9, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public async Task It_lists_the_owed_differences_newest_first_with_their_total_and_leaves_out_none_and_compensated()
    {
        var name = Guid.NewGuid().ToString();
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();
        await using (var db = Db(name))
        {
            db.MovementPayEffects.AddRange(
                Effect(one, 1_400m, 3),
                Effect(two, 700m, 5),
                Effect(one, null, 6),
                Effect(two, 0m, 7),
                Effect(one, 900m, 8, MovementPayCompensation.Compensated));
            await db.SaveChangesAsync();
        }

        await using var read = Db(name);
        var page = await MovementRetroPendingReport.ReadAsync(read.MovementPayEffects, null, 1, 50, CancellationToken.None);

        Assert.Equal((2, 2_100m), (page.Total, page.TotalAmount));
        Assert.Equal([700m, 1_400m], page.Items.Select(i => i.PendingAmount));
        Assert.Equal(MovementRetroPendingReport.ReferenceOf(page.Items[0].MovementRequestId), page.Items[0].Reference);
        Assert.Equal(8, page.Items[0].Reference.Length);

        var forOne = await MovementRetroPendingReport.ReadAsync(read.MovementPayEffects, one, 1, 50, CancellationToken.None);
        Assert.Equal(1_400m, Assert.Single(forOne.Items).PendingAmount);

        var paged = await MovementRetroPendingReport.ReadAsync(read.MovementPayEffects, null, 2, 1, CancellationToken.None);
        Assert.Equal((2, 1, 1_400m), (paged.Total, paged.Items.Count, paged.Items[0].PendingAmount));
        var clamped = await MovementRetroPendingReport.ReadAsync(read.MovementPayEffects, null, 0, 10_000, CancellationToken.None);
        Assert.Equal((1, MovementRetroPendingReport.MaxPageSize), (clamped.Page, clamped.PageSize));
    }
}
