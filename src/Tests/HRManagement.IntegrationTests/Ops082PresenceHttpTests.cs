using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.OrgScope;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Imports;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.OrgScope;
using ContractsHost = HRManagement.IntegrationTests.Iam052PgServiceHost<HR.Contracts.Web.Controllers.HireWizardController, HR.Contracts.Infrastructure.Data.ContractsDbContext>;
using PayHost = HRManagement.IntegrationTests.Iam052PgServiceHost<PayrollWebProgram, Payroll.Infrastructure.Data.PayrollDbContext>;

namespace HRManagement.IntegrationTests;

/// <summary>PLAN-82 (P-11): what Payroll and HR.Contracts answer HR.Core about an imported batch, over HTTP and PostgreSQL, and to nobody else.</summary>
[Collection("PostgreSql")]
public sealed class Ops082PresenceHttpTests(PostgreSqlFixture postgres)
{
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly DateTime Year2020 = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static HttpClient Service(HttpClient client, string id, string scope)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "test");
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, Tenant.ToString("D"));
        client.DefaultRequestHeaders.Add(TestAuthHandler.ServiceClientHeader, id);
        client.DefaultRequestHeaders.Add(TestAuthHandler.ServiceScopeHeader, scope);
        return client;
    }

    /// <summary>Another service, HR.Core without the scope and a person are refused; five hundred and one ids are too many.</summary>
    private static async Task RefusalsAsync(Func<HttpClient> bare, HttpClient person, string scope)
    {
        var question = new AgencyPresenceQuestion([Guid.NewGuid()], [], false);
        foreach (var client in new[]
                 {
                     Service(bare(), ServiceClientIds.HrMovements, scope),
                     Service(bare(), ServiceClientIds.HrCore, ServiceScopes.HrCoreLookup),
                     person
                 })
            using (client)
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(AgencyPresenceQuestion.Path, question)).StatusCode);

        using var core = Service(bare(), ServiceClientIds.HrCore, scope);
        var many = Enumerable.Range(0, AgencyPresenceQuestion.MaxIds + 1).Select(_ => Guid.NewGuid()).ToList();
        Assert.Equal(HttpStatusCode.BadRequest, (await core.PostAsJsonAsync(AgencyPresenceQuestion.Path, question with { EmployeeIds = many })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await core.PostAsJsonAsync(AgencyPresenceQuestion.Path, question with { UnitIds = many })).StatusCode);
    }

    private static async Task<TAnswer> AskAsync<TAnswer>(HttpClient core, AgencyPresenceQuestion question)
    {
        using var answer = await core.PostAsJsonAsync(AgencyPresenceQuestion.Path, question);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return (await answer.Content.ReadFromJsonAsync<TAnswer>())!;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Payroll_says_who_has_no_profile_who_has_no_pay_and_whose_account_is_verified()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await PayHost.StartAsync(
            postgres, "PayrollDb", PayrollOrgScopeKeys.Registry, $"{HrManagementRoles.BranchManager},{HrManagementRoles.Payroll}",
            $"{HrManagementRoles.Payroll},{HrManagementRoles.PayrollProcessor}", "/PayImports", (_, _) => Task.FromResult(new Dictionary<Type, Guid>()),
            settings: new Dictionary<string, string?> { ["Seed:Profile"] = "None" });
        var (paid, unpaid, absent, stranger) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await host.WithDbAsync(async db =>
        {
            var scale = new SalaryScale { TenantId = Tenant, Code = "OPS082P", NameAr = "سلم الاختبار", EffectiveFrom = Year2020 };
            var grade = new PayGrade { TenantId = Tenant, SalaryScale = scale, GradeCode = "Q1", GradeNameAr = "الأولى", BaseSalary = 4500, MinSalary = 4000, MaxSalary = 6000 };
            db.AddRange(scale, grade,
                new EmployeePayProfile { TenantId = Tenant, EmployeeId = paid, PayGradeId = grade.Id, BaseSalary = 4500, EffectiveFrom = Year2020 },
                new EmployeePayProfile { TenantId = Tenant, EmployeeId = unpaid, BaseSalary = 0, EffectiveFrom = Year2020 },
                Account(paid, BankAccountStatus.Active, 1), Account(unpaid, BankAccountStatus.PendingVerification, 2), Account(stranger, BankAccountStatus.Active, 3),
                Batch(ImportBatchStatus.Applied, 1, out var applied), Batch(ImportBatchStatus.Cancelled, 2, out _),
                new ImportRow { TenantId = Tenant, BatchId = applied, Part = ImportRowPart.Pay, Number = 2, Result = ImportRowResult.Made, SubjectId = paid },
                new ImportRow { TenantId = Tenant, BatchId = applied, Part = ImportRowPart.Pay, Number = 3, Result = ImportRowResult.Refused });
            return await db.SaveChangesAsync();
        });

        await RefusalsAsync(() => host.Host.CreateClient(), host.Central(), ServiceScopes.PayrollAgencyImportRead);
        using var core = Service(host.Host.CreateClient(), ServiceClientIds.HrCore, ServiceScopes.PayrollAgencyImportRead);
        var question = new AgencyPresenceQuestion([paid, unpaid, absent, paid], [host.OwnUnit, Guid.NewGuid()], true);
        var answer = await AskAsync<PayrollPresence>(core, question);
        Assert.Equal([absent], answer.WithoutProfile);
        Assert.Equal([unpaid, absent], answer.WithoutPay);
        Assert.Equal((1, 1, 1), (answer.VerifiedAccounts, answer.PendingAccounts, answer.Units));
        var file = Assert.Single(answer.Files);
        Assert.Equal((ImportBatchKind.PayAndAccounts, 1, ImportRowPart.Pay, 2, 1, 1), (file.Kind, file.Number, file.Part, file.Source, file.Made, file.Refused));
        Assert.Empty((await AskAsync<PayrollPresence>(core, question with { WithFiles = false })).Files);
    }

    private static EmployeeBankAccount Account(Guid employee, BankAccountStatus status, int number) => new()
    {
        TenantId = Tenant,
        EmployeeId = employee,
        AccountNumber = $"OPS082-{number:D6}",
        BankNameAr = "مصرف الاختبار",
        Status = status
    };

    private static ImportBatch Batch(ImportBatchStatus status, int number, out Guid id)
    {
        var batch = new ImportBatch
        {
            TenantId = Tenant,
            Kind = ImportBatchKind.PayAndAccounts,
            Number = number,
            FileName = "pay.xlsx",
            FileSha256 = new string((char)('a' + number), 64),
            Status = status,
            UploadedBy = Guid.NewGuid(),
            EndedAt = DateTime.UtcNow,
            LastMovedAt = DateTime.UtcNow
        };
        id = batch.Id;
        return batch;
    }

    [Trait("Category", "Testcontainers")]
    [SkippableFact]
    public async Task Contracts_says_whose_unit_and_whose_balance_of_this_year_it_has()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await ContractsHost.StartAsync(
            postgres, "ContractsDb", ContractsOrgScopeKeys.Registry, $"{HrManagementRoles.BranchManager},{HrManagementRoles.HrContracts}",
            $"{HrManagementRoles.HrContracts},{HrManagementRoles.HrCore}", "/LeaveRequests/Create", (_, _) => Task.FromResult(new Dictionary<Type, Guid>()));
        var (whole, unitless, absent) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var year = LeaveYearClock.Today(TimeProvider.System).Year;
        await host.WithDbAsync(async db =>
        {
            db.AddRange(
                new EmployeeOrgUnitSnapshot { TenantId = Tenant, EmployeeId = whole, PrimaryOrgUnitId = host.OwnUnit },
                new EmployeeOrgUnitSnapshot { TenantId = Tenant, EmployeeId = unitless },
                new LeaveOpeningImport { TenantId = Tenant, FileName = "balances.xlsx", FileSha256 = new string('b', 64), Year = year, RowCount = 9, Made = 7, Adjusted = 2, State = LeaveOpeningImportState.Applied, AppliedAt = DateTime.UtcNow, UploadedBy = Guid.NewGuid(), UploadedAt = DateTime.UtcNow });
            // One has a balance of this year, the other of the year before alone.
            foreach (var (employee, of) in new[] { (whole, year), (unitless, year - 1) })
                await LeaveBalanceLedger.CreateAsync(new HR.Contracts.Infrastructure.Repositories.ContractsRepository((ContractsDbContext)db),
                    new LeaveBalanceOpening(employee, LeaveType.Annual, of, 15, TenantId: Tenant), LeaveBalanceEntryKind.Opening,
                    new LeaveBalanceMovement(LeaveBalanceEntrySource.SingleCreate, "ops082-test"), CancellationToken.None);
            return await db.SaveChangesAsync();
        });

        await RefusalsAsync(() => host.Host.CreateClient(), host.Central(), ServiceScopes.HrContractsLookup);
        using var core = Service(host.Host.CreateClient(), ServiceClientIds.HrCore, ServiceScopes.HrContractsLookup);
        var answer = await AskAsync<ContractsPresence>(core, new AgencyPresenceQuestion([whole, unitless, absent], [host.OwnUnit, host.ForeignUnit], true));
        Assert.Equal([unitless, absent], answer.WithoutUnit);
        Assert.Equal([unitless, absent], answer.WithoutBalance);
        Assert.Equal(2, answer.Units);
        var file = Assert.Single(answer.Files);
        Assert.Equal((year, 9, 7, 2), (file.Year, file.Source, file.Made, file.Adjusted));
    }
}
