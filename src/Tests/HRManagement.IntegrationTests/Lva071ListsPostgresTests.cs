using System.Data.Common;
using System.Diagnostics;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Application.Features.LeaveRequests;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-71 (§6, P-9) on PostgreSQL, as the application role: 5,000 pending leave requests of agency A in four units, and 1,000 of agency B.
/// A page of the list is one query with a limit and the caller's units inside it (and one count); a restricted caller sees his unit's
/// requests only, and their total; the approver's queue is oldest first and reaches the 5,000th-oldest request on its last page; it leaves
/// out the approver's own leave and what he recorded; another agency's requests are never there.
/// </summary>
[Collection("PostgreSql")]
public sealed class Lva071ListsPostgresTests(PostgreSqlFixture fixture, ITestOutputHelper output)
{
    /// <summary>Records every command the context sends.</summary>
    private sealed class Commands : DbCommandInterceptor
    {
        public List<string> Texts { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            lock (Texts)
                Texts.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task A_page_is_one_limited_query_inside_the_scope_and_the_oldest_and_the_5000th_pending_requests_are_reachable()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var admin = await Lva071Pg.MigratedAsync(fixture, "lists");
        var app = await Lva071Pg.ForcedAppAsync(fixture, admin);
        var commands = new Commands();
        // The product's interceptors, and the command recorder after them.
        await using var provider = Lva071Pg.AppServices(app, null, commands).BuildServiceProvider();

        var units = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();
        var approverEmployee = Guid.NewGuid();
        var approverUser = Guid.NewGuid();
        var start = new DateTime(2026, 1, 1, 6, 0, 0, DateTimeKind.Utc);
        var watch = Stopwatch.StartNew();
        await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            for (var batch = 0; batch < 10; batch++)
            {
                for (var i = batch * 500; i < (batch + 1) * 500; i++)
                    db.LeaveRequests.Add(Request(i, units[i % 4], start.AddMinutes(i), i == 7 ? approverEmployee : Guid.NewGuid(), i == 9 ? approverUser : Guid.NewGuid()));
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }

            return true;
        });
        await Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantB, async sp =>
        {
            var db = sp.GetRequiredService<ContractsDbContext>();
            for (var i = 0; i < 1000; i++)
                db.LeaveRequests.Add(Request(i, Guid.NewGuid(), start.AddMinutes(-i - 1), Guid.NewGuid(), Guid.NewGuid()));
            await db.SaveChangesAsync();
            return true;
        });
        output.WriteLine($"PLAN-71 lists: 6,000 requests written in {watch.ElapsedMilliseconds} ms");

        Task<LeaveRequestPage> Send(object query) => Lva071Pg.AsTenantAsync(provider, Lva071Pg.TenantA, async sp =>
        {
            var handler = new GetLeaveRequestsHandler(sp.GetRequiredService<IContractsRepository>());
            return query switch
            {
                GetLeaveRequestsQuery list => await handler.Handle(list, CancellationToken.None),
                GetPendingForApproverQuery pending => await handler.Handle(pending, CancellationToken.None),
                _ => throw new ArgumentException("query")
            };
        });

        // A restricted caller of one unit: 1,250 requests, 50 a page, one limited query with the unit inside it (and one count).
        commands.Texts.Clear();
        watch.Restart();
        var scoped = await Send(new GetLeaveRequestsQuery(new LeaveRequestFilter(ApprovalStatus.Pending), [units[1]], 3, 50));
        output.WriteLine($"PLAN-71 lists: a scoped page in {watch.ElapsedMilliseconds} ms");
        Assert.Equal((1250, 50, 3), (scoped.Total, scoped.Items.Count, scoped.Page));
        Assert.All(scoped.Items, r => Assert.Equal(units[1], r.OrgUnitId));
        var selects = commands.Texts.Where(t => t.Contains("FROM \"LeaveRequests\"", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, selects.Count);
        var page = Assert.Single(selects, t => t.Contains("LIMIT", StringComparison.Ordinal));
        Assert.Contains("\"OrgUnitId\"", page, StringComparison.Ordinal);
        Assert.Contains(selects, t => t.Contains("count(*)", StringComparison.OrdinalIgnoreCase) && t.Contains("\"OrgUnitId\"", StringComparison.Ordinal));

        // The approver's queue (unrestricted): oldest first, 5,000 less his own leave and the one he recorded.
        var first = await Send(new GetPendingForApproverQuery(approverUser, approverEmployee, null, 1, 50));
        Assert.Equal(4998, first.Total);
        Assert.Equal(Request(0, units[0], start, Guid.Empty, Guid.Empty).Notes, first.Items[0].Notes);
        Assert.DoesNotContain(first.Items, r => r.EmployeeId == approverEmployee || r.CreatedBy == approverUser);
        var last = await Send(new GetPendingForApproverQuery(approverUser, approverEmployee, null, 100, 50));
        Assert.Equal((100, 48), (last.Page, last.Items.Count));
        Assert.Equal("lva071-4999", last.Items[^1].Notes);

        // Filtered by its employee, the oldest request is the first of its list; another agency's requests are never in agency A's lists.
        var oldest = first.Items[0];
        var byEmployee = await Send(new GetLeaveRequestsQuery(new LeaveRequestFilter(EmployeeId: oldest.EmployeeId), null));
        Assert.Equal(oldest.Id, Assert.Single(byEmployee.Items).Id);
        var all = await Send(new GetLeaveRequestsQuery(new LeaveRequestFilter(), null, 1, 100));
        Assert.Equal(5000, all.Total);
    }

    private static LeaveRequest Request(int i, Guid unit, DateTime created, Guid employee, Guid createdBy)
    {
        var day = new DateOnly(2027, 1, 3).AddDays(7 * (i % 40));
        return new LeaveRequest
        {
            EmployeeId = employee,
            OrgUnitId = unit,
            LeaveType = LeaveType.Annual,
            StartDate = day,
            EndDate = day.AddDays(1),
            DurationDays = 2,
            Status = ApprovalStatus.Pending,
            CreatedBy = createdBy,
            CreatedAt = created,
            Notes = $"lva071-{i}"
        };
    }
}
