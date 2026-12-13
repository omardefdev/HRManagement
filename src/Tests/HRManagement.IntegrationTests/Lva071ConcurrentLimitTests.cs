using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.SharedKernel.Enums;
using HRManagement.TestSupport.Policy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 (P-8) on PostgreSQL, as the application role: the yearly limit of a type without a balance holds under two approvals at once.
/// Two sick leaves of ten days each for one employee, a yearly limit of fifteen: without the lock both would count zero approved days and
/// both pass; with it, the second counts the first's ten and is refused. Approvals of another employee are not held by it.
/// </summary>
[Collection("PostgreSql")]
public sealed class Lva071ConcurrentLimitTests(PostgreSqlFixture fixture)
{
    // 2027-03-07 is a Sunday: two working weeks hold ten working days.
    private static readonly DateOnly Sunday = new(2027, 3, 7);

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Two_approvals_at_once_cannot_both_pass_the_yearly_limit()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "limit");
        await using var provider = Lva071Pg.AppProvider(await Lva071Pg.ForcedAppAsync(fixture, admin));
        await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Sick, MaxDaysPerYear = 15, UsesBalance = false, MaxDaysPerRequest = 15 });
            await db.SaveChangesAsync();
            return true;
        });
        var employee = Guid.NewGuid();
        var other = Guid.NewGuid();
        var (first, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, Sunday, Sunday.AddDays(11), LeaveType.Sick));
        var (second, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, employee, Sunday.AddDays(14), Sunday.AddDays(25), LeaveType.Sick));
        var (another, _) = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => Lva071Pg.PendingLeaveAsync(sp, other, Sunday, Sunday.AddDays(11), LeaveType.Sick));

        Task<(bool Success, string? Error)> Approve(Guid id) => Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp =>
            new ApproveLeaveRequestHandler(sp.GetRequiredService<IContractsRepository>(), Mock.Of<IEventPublisher>(), new FakePolicyEnforceClient())
                .Handle(new ApproveLeaveRequestCommand(id, Guid.NewGuid()), CancellationToken.None));

        var results = await Task.WhenAll(Approve(first), Approve(second), Approve(another));

        Assert.Equal(1, results.Take(2).Count(r => r.Success));
        Assert.Contains(results.Take(2), r => !r.Success && r.Error!.Contains("الحد السنوي (15 يوم)", StringComparison.Ordinal));
        Assert.True(results[2].Success, results[2].Error);
        var approvedDays = await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, sp => sp.GetRequiredService<ContractsDbContext>().LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == employee && l.Status == ApprovalStatus.Approved).SumAsync(l => l.DurationDays));
        Assert.Equal(10, approvedDays);
    }
}
