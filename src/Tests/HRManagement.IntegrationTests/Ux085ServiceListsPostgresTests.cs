using HR.Contracts.Application.Models;
using HR.Contracts.Application.Features.Lookup;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HRManagement.ServiceDefaults.Localization;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using IDCard.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Payroll.Application.Services;
using Payroll.Domain.Entities;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.Repositories;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-5) on PostgreSQL as each service's application role: the contracts of one employee, his cards that open a door today and the
/// grades of the scales in force — nothing of another employee, and nothing of another agency even when its employee's id is named.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Ux085ServiceListsPostgresTests(PostgreSqlFixture postgres)
{
    private static readonly Guid Agency = Guid.Parse("85000000-0000-4000-8000-0000000000a1");
    private static readonly Guid Other = Guid.Parse("85000000-0000-4000-8000-0000000000b1");

    [SkippableFact]
    public async Task The_contracts_are_the_employees_own_in_scope_and_the_ended_ones_only_when_asked_for()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var service = await Ux085Pg<ContractsDbContext>.StartAsync(postgres, "contracts");
        var (employee, colleague, foreign) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (type, foreignType) = (new ContractType { TenantId = Agency, Code = "YEAR", NameAr = "عقد سنوي" }, new ContractType { TenantId = Other, Code = "YEAR-OTHER", NameAr = "عقد الغير" });
        Contract Of(Guid tenant, ContractType of, Guid who, ContractStatus status, int year) =>
            new() { TenantId = tenant, EmployeeId = who, ContractTypeId = of.Id, StartDate = new DateOnly(year, 1, 1), Status = status };
        var (active, waiting, ended) = (Of(Agency, type, employee, ContractStatus.Active, 2026), Of(Agency, type, employee, ContractStatus.Pending, 2027), Of(Agency, type, employee, ContractStatus.Terminated, 2024));
        await service.SeedAsync(type, foreignType);
        await service.SeedAsync(active, waiting, ended, Of(Agency, type, colleague, ContractStatus.Active, 2026), Of(Other, foreignType, foreign, ContractStatus.Active, 2026));

        Task<IReadOnlyList<ContractLookupItem>> ListAsync(Guid who, bool includeEnded = false, Guid[]? scope = null) => service.AsAsync(Agency, db =>
            new GetEmployeeContractsLookupHandler(new ContractsRepository(db)).Handle(
                new GetEmployeeContractsLookupQuery(who, scope is null ? null : db.Contracts.Where(c => scope.Contains(c.Id)).Select(c => c.Id), includeEnded), default));

        Assert.Equal([waiting.Id, active.Id], (await ListAsync(employee)).Select(c => c.Id));
        Assert.Equal([waiting.Id, active.Id, ended.Id], (await ListAsync(employee, includeEnded: true)).Select(c => c.Id));
        // A branch's user: the contracts of his reach only.
        Assert.Equal([active.Id], (await ListAsync(employee, includeEnded: true, scope: [active.Id])).Select(c => c.Id));
        Assert.Empty(await ListAsync(foreign, includeEnded: true));
        Assert.Empty(await ListAsync(Guid.NewGuid()));
    }

    [SkippableFact]
    public async Task The_cards_are_the_holders_own_that_open_a_door_today()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var service = await Ux085Pg<IDCardDbContext>.StartAsync(postgres, "cards");
        var (holder, lastDay, late, foreign) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var today = HrLocalTime.DayOf(DateTime.UtcNow);
        var (design, foreignDesign) = (new CardDesign { TenantId = Agency, Name = "تصميم" }, new CardDesign { TenantId = Other, Name = "تصميم الغير" });
        IssuedCard Card(string serial, CardStatus status, DateOnly? last, Guid? who = null, CardDesign? of = null) => new()
        {
            TenantId = (of ?? design).TenantId,
            EmployeeId = who ?? holder,
            CardDesignId = (of ?? design).Id,
            SerialNumber = serial,
            Status = status,
            ExpiresAt = last,
            IssuedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        };
        await service.SeedAsync(design, foreignDesign);
        await service.SeedAsync([
            // An employee holds one active card at a time: the database says so.
            Card("OPEN", CardStatus.Active, null), Card("TODAY", CardStatus.Active, today, lastDay), Card("YESTERDAY", CardStatus.Active, today.AddDays(-1), late),
            Card("COLLEAGUE", CardStatus.Active, null, Guid.NewGuid()), Card("FOREIGN", CardStatus.Active, null, foreign, foreignDesign),
            .. Enum.GetValues<CardStatus>().Where(s => s != CardStatus.Active).Select(s => Card($"S-{s}", s, null))]);

        async Task<IEnumerable<string>> ListAsync(Guid who)
        {
            var answer = await service.AsAsync(Agency, db => new IssuedCardLookupController(db).Search(who, null));
            return Assert.IsType<IssuedCardLookupController.LookupPageDto>(Assert.IsType<OkObjectResult>(answer.Result).Value).Items.Select(i => i.Label).Order(StringComparer.Ordinal);
        }

        Assert.Equal(["OPEN"], await ListAsync(holder));
        Assert.Equal(["TODAY"], await ListAsync(lastDay));
        Assert.Empty(await ListAsync(late));
        Assert.Empty(await ListAsync(foreign));
    }

    [SkippableFact]
    public async Task The_grades_are_those_of_the_agencys_scales_in_force_on_the_day()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var service = await Ux085Pg<PayrollDbContext>.StartAsync(postgres, "grades");
        static DateTime On(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);
        SalaryScale Scale(Guid tenant, string code, DateTime from, DateTime? to, bool active = true) =>
            new() { TenantId = tenant, Code = code, NameAr = "سلّم " + code, EffectiveFrom = from, EffectiveTo = to, IsActive = active };
        PayGrade Grade(SalaryScale of, string code) =>
            new() { TenantId = of.TenantId, SalaryScaleId = of.Id, GradeCode = code, GradeNameAr = "درجة " + code, BaseSalary = 100, MinSalary = 100, MaxSalary = 200 };
        var (old, now, stopped, foreign) = (Scale(Agency, "OLD", On(2024, 1, 1), On(2026, 3, 1)), Scale(Agency, "NOW", On(2026, 3, 1), null),
            Scale(Agency, "STOPPED", On(2026, 1, 1), null, active: false), Scale(Other, "FOREIGN", On(2026, 1, 1), null));
        await service.SeedAsync(old, now, stopped, foreign);
        await service.SeedAsync(Grade(old, "A"), Grade(old, "B"), Grade(now, "A"), Grade(stopped, "C"), Grade(foreign, "D"));

        Task<string[]> ListAsync(DateOnly day) => service.AsAsync(Agency, async db =>
            (await PayGradesInForce.ListAsync(new PayrollRepository(db), day, default)).Select(g => $"{g.SalaryScale.Code}/{g.GradeCode}").Order(StringComparer.Ordinal).ToArray());

        Assert.Equal(["OLD/A", "OLD/B"], await ListAsync(new DateOnly(2026, 2, 28)));
        // The day both hold: the newer scale's grade stands for its code.
        Assert.Equal(["NOW/A", "OLD/B"], await ListAsync(new DateOnly(2026, 3, 1)));
        Assert.Equal(["NOW/A"], await ListAsync(new DateOnly(2026, 3, 2)));
        Assert.Empty(await ListAsync(new DateOnly(2023, 12, 31)));
    }
}
