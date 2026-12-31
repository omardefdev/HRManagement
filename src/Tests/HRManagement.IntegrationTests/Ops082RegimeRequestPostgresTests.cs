using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Services.Legal;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-82 (P-10): the regime by two people on PostgreSQL, as the application role under forced row security — two at once give one open request
/// and one decision, and the approval writes the history, the record, the exception, the audit and the event in one save.
/// </summary>
[Collection("PostgreSql")]
public sealed class Ops082RegimeRequestPostgresTests(PostgreSqlFixture fixture)
{
    private static readonly DateTime Hired = new(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private static Task<Employee> EmployeeAsync(Ops082CoreHost host, string? regime, int number) => host.InScopeAsync(async sp =>
    {
        var employee = await sp.GetRequiredService<EmployeeIntegrationService>().CreateEmployeeWithEventAsync(new Employee
        {
            NationalId = Ops082CoreHost.NationalId(number),
            FirstName = "سامر",
            LastName = "الأحمد",
            FullName = "سامر الأحمد",
            BirthDate = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Gender = Gender.Male,
            HireDate = Hired,
            CurrentStatus = EmploymentStatus.Active
        }, regime);
        var db = sp.GetRequiredService<HR.Core.Infrastructure.Data.HRCoreDbContext>();
        await sp.GetRequiredService<ServiceRegimeExceptionService>().EnqueueIfUnclassifiedAsync(
            employee, await db.EmploymentRecords.SingleAsync(r => r.EmployeeId == employee.Id), ServiceRegimeExceptionSource.Hire, null);
        return employee;
    });

    private static Task<string?> ProposeAsync(Ops082CoreHost host, Guid employee, string regime = "law50") =>
        host.InScopeAsync(sp => sp.GetRequiredService<ServiceRegimeRequests>().ProposeAsync(
            [employee], new RegimeProposal(regime, null, "قرار 12/2026", null, "تصنيف"), host.Uploader, default));

    private static Task<string?> DecideAsync(Ops082CoreHost host, Guid request, bool approve = true, Guid? actor = null) =>
        host.InScopeAsync(sp => sp.GetRequiredService<ServiceRegimeRequests>().DecideAsync(request, approve, "سبب", actor ?? host.Applier, default));

    private static Task<EmployeeRegimeClassificationRequest> RequestAsync(Ops082CoreHost host, Guid employee) =>
        host.WithAsync(db => db.EmployeeRegimeClassificationRequests.AsNoTracking().SingleAsync(r => r.EmployeeId == employee));

    [Fact]
    [Trait("Category", "Testcontainers")]
    public async Task The_approval_writes_everything_in_one_save_and_tells_payroll_once()
    {
        await using var host = await Ops082CoreHost.StartAsync(fixture);
        var employee = await EmployeeAsync(host, null, 1);
        Assert.Null(await ProposeAsync(host, employee.Id));
        var request = await RequestAsync(host, employee.Id);
        Assert.Equal(ServiceRegimeRequests.OwnRequestMessage, await DecideAsync(host, request.Id, actor: host.Uploader));

        Assert.Null(await DecideAsync(host, request.Id));

        await host.WithAsync(async db =>
        {
            Assert.Equal("law50", (await db.EmploymentRecords.SingleAsync(r => r.EmployeeId == employee.Id)).LegalRegimeId);
            Assert.Equal(ServiceRegimeExceptionStatus.Resolved, (await db.ServiceRegimeExceptions.SingleAsync(e => e.EmployeeId == employee.Id)).Status);
            Assert.Equal(host.Applier, (await db.EmploymentRegimeTransitions.SingleAsync(t => t.EmployeeId == employee.Id)).AppliedBy);
            Assert.True(await db.Set<EntityAuditLog>().CountAsync(a => a.EntityId == request.Id) >= 2);
            return 0;
        });
        var message = Assert.Single(host.Messages, m => m.Contract == nameof(IEmployeeServiceRegimeSet)).Values;
        Assert.Equal((employee.Id, "law50", "LAW_50_2004", new DateOnly(2024, 3, 1), "قرار 12/2026", (Guid?)host.Agency), (
            Ops082CoreHost.Value<Guid>(message, "EmployeeId"), Ops082CoreHost.Value<string>(message, "LegalRegimeId"),
            Ops082CoreHost.Value<string>(message, "PayrollRegimeCode"), Ops082CoreHost.Value<DateOnly>(message, "EffectiveFrom"),
            Ops082CoreHost.Value<string>(message, "DecisionReference"), Ops082CoreHost.Value<Guid?>(message, "TenantId")));
    }

    [Fact]
    [Trait("Category", "Testcontainers")]
    public async Task Two_proposals_at_once_leave_one_open_request()
    {
        await using var host = await Ops082CoreHost.StartAsync(fixture);
        var employee = await EmployeeAsync(host, null, 2);

        var answers = await Task.WhenAll(ProposeAsync(host, employee.Id), ProposeAsync(host, employee.Id, "law53"));

        Assert.Single(answers, a => a is null);
        Assert.Contains(ServiceRegimeRequests.AlreadyAskedMessage, Assert.Single(answers, a => a is not null));
        await RequestAsync(host, employee.Id);
    }

    [Fact]
    [Trait("Category", "Testcontainers")]
    public async Task Two_decisions_at_once_give_one()
    {
        await using var host = await Ops082CoreHost.StartAsync(fixture);
        var employee = await EmployeeAsync(host, null, 3);
        Assert.Null(await ProposeAsync(host, employee.Id));
        var request = await RequestAsync(host, employee.Id);

        var answers = await Task.WhenAll(DecideAsync(host, request.Id), DecideAsync(host, request.Id, actor: Guid.NewGuid()), DecideAsync(host, request.Id, approve: false));

        Assert.Single(answers, a => a is null);
        Assert.Equal(2, answers.Count(a => a == ServiceRegimeRequests.NoRequestMessage));
        var approved = (await RequestAsync(host, employee.Id)).Status == RegimeRequestStatus.Approved ? 1 : 0;
        Assert.Equal(approved, await host.WithAsync(db => db.EmploymentRegimeTransitions.CountAsync(t => t.EmployeeId == employee.Id)));
        Assert.Equal(approved, host.Messages.Count(m => m.Contract == nameof(IEmployeeServiceRegimeSet)));
    }

    [Fact]
    [Trait("Category", "Testcontainers")]
    public async Task Another_agency_neither_sees_nor_decides_it()
    {
        await using var host = await Ops082CoreHost.StartAsync(fixture);
        var employee = await EmployeeAsync(host, null, 4);
        Assert.Null(await ProposeAsync(host, employee.Id));
        var request = await RequestAsync(host, employee.Id);

        var stranger = Guid.NewGuid();
        Assert.False(await host.WithAsync(db => db.EmployeeRegimeClassificationRequests.IgnoreQueryFilters().AnyAsync(r => r.Id == request.Id), stranger));
        Assert.Equal(ServiceRegimeRequests.NoRequestMessage, await host.InScopeAsync(
            sp => sp.GetRequiredService<ServiceRegimeRequests>().DecideAsync(request.Id, true, null, host.Applier, default), stranger));
        Assert.Equal(RegimeRequestStatus.Pending, (await RequestAsync(host, employee.Id)).Status);
    }
}
