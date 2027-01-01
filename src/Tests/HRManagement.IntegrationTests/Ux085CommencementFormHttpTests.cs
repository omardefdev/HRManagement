using System.Net;
using System.Text.RegularExpressions;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.OrgScope;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-7, P-8, P-10): a commencement end to end in HR.Contracts' own host — who announced it is an employee, inside the caller's
/// branch; its contract is the chosen employee's; the list's filter follows the employee beside it.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed partial class Ux085CommencementFormHttpTests(PostgreSqlFixture postgres)
{
    private const string Page = "/CommencementRecords/Create";
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;

    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();

    private sealed record Person(Guid Id, Guid Contract);

    private static async Task<Dictionary<Type, Guid>> SeedAsync(ContractsDbContext db, Guid unit)
    {
        var employee = new EmployeeOrgUnitSnapshot { EmployeeId = Guid.NewGuid(), TenantId = Tenant, PrimaryOrgUnitId = unit };
        var type = new ContractType { TenantId = Tenant, Code = $"CT{Guid.NewGuid():N}"[..10], NameAr = "عقد دائم" };
        var contract = new Contract
        {
            TenantId = Tenant,
            EmployeeId = employee.EmployeeId,
            ContractTypeId = type.Id,
            StartDate = new DateOnly(2026, 1, 1),
            Status = ContractStatus.Active
        };
        db.AddRange(employee, type, contract);
        await db.SaveChangesAsync();
        return new() { [typeof(EmployeeOrgUnitSnapshot)] = employee.EmployeeId, [typeof(Contract)] = contract.Id };
    }

    private static async Task<(HttpStatusCode Status, string Page)> PostAsync(HttpClient client, Guid employee, Guid? contract, Guid announcer, string date)
    {
        var token = WebUtility.HtmlDecode(Token().Match(await client.GetStringAsync(Page)).Groups[1].Value);
        using var response = await client.PostAsync(Page, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["ContractId"] = contract?.ToString("D") ?? "",
            ["NotifiedBy"] = announcer.ToString("D"),
            ["StartDate"] = date,
            ["__RequestVerificationToken"] = token
        }));
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [SkippableFact]
    public async Task A_commencement_takes_an_employee_as_its_announcer_and_the_employees_own_contract()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var picked = new FakePickedValues();
        await using var host = await Iam052PgServiceHost<HR.Contracts.Web.Controllers.HireWizardController, ContractsDbContext>.StartAsync(
            postgres, "ContractsDb", ContractsOrgScopeKeys.Registry,
            $"{HrManagementRoles.BranchManager},{HrManagementRoles.HrContracts},{HrManagementRoles.HrCore}",
            $"{HrManagementRoles.HrContracts},{HrManagementRoles.HrCore}",
            Page, SeedAsync,
            services =>
            {
                services.RemoveAll<IPickedValueSource>();
                services.AddSingleton<IPickedValueSource>(picked);
            });
        var people = host.Records[typeof(EmployeeOrgUnitSnapshot)];
        var contracts = host.Records[typeof(Contract)];
        var (own, foreign) = (new Person(people.Own, contracts.Own), new Person(people.Foreign, contracts.Foreign));
        picked.Accept(own.Id, foreign.Id);
        Task<int> SavedAsync(string date) => host.WithDbAsync(db =>
            ((ContractsDbContext)db).CommencementRecords.CountAsync(r => r.StartDate == DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)));

        using var central = host.Central();
        using var branch = host.Restricted();

        // The page: three pickers, the contract after its employee.
        var form = WebUtility.HtmlDecode(await central.GetStringAsync(Page));
        Assert.Matches("<select[^>]*name=\"NotifiedBy\"[^>]*data-hr-picker=\"employee\"", form);
        Assert.Matches("<select[^>]*name=\"ContractId\"[^>]*data-hr-picker=\"contract\"[^>]*data-hr-depends-on=\"EmployeeId\"", form);

        // His own contract, announced by a colleague: saved.
        var (status, page) = await PostAsync(central, own.Id, own.Contract, foreign.Id, "2026-03-01");
        Assert.True(status == HttpStatusCode.Redirect, page);
        Assert.Equal(1, await SavedAsync("2026-03-01"));

        // Another employee's contract, and an announcer who is nobody: refused under the field, everything typed still there.
        (status, page) = await PostAsync(central, own.Id, foreign.Contract, own.Id, "2026-03-02");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(EmployeeContractRule.NotHisContractMessage, page, StringComparison.Ordinal);
        Assert.Contains("2026-03-02", page, StringComparison.Ordinal);
        (status, page) = await PostAsync(central, own.Id, own.Contract, Guid.NewGuid(), "2026-03-02");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("المُبلغ: القيمة المختارة غير موجودة", page, StringComparison.Ordinal);
        Assert.Equal(0, await SavedAsync("2026-03-02"));

        // A branch user names no announcer of another branch, as he names no employee of one.
        (status, _) = await PostAsync(branch, own.Id, own.Contract, own.Id, "2026-03-03");
        Assert.Equal(HttpStatusCode.Redirect, status);
        (status, _) = await PostAsync(branch, own.Id, own.Contract, foreign.Id, "2026-03-04");
        Assert.NotEqual(HttpStatusCode.Redirect, status);
        Assert.Equal((1, 0), (await SavedAsync("2026-03-03"), await SavedAsync("2026-03-04")));

        // The list's filter: the contracts of the employee beside it, the chosen one by its name.
        var list = WebUtility.HtmlDecode(await central.GetStringAsync($"/CommencementRecords?employeeId={own.Id:D}&contractId={own.Contract:D}"));
        Assert.Matches("<select[^>]*name=\"contractId\"[^>]*data-hr-depends-on=\"employeeId\"", list);
        Assert.Matches($"<option[^>]*value=\"{own.Contract:D}\"[^>]*>[^<]*عقد دائم", list);
    }
}
