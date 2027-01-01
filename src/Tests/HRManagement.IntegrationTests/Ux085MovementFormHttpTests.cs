using System.Net;
using System.Text.RegularExpressions;
using HR.Movements.Domain.Entities;
using HR.Movements.Infrastructure.Data;
using HR.Movements.Infrastructure.OrgScope;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.Input;
using HRManagement.SharedKernel.Legal;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.TestSupport;
using HRManagement.TestSupport.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-10): a transfer and a loan end to end in HR.Movements' own host: they start from the unit of the employee's own record, end in
/// another one, and the condition of a change of regime is the server's. A branch's user moved another branch's employee by naming his own
/// unit as the source; he no longer does.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed partial class Ux085MovementFormHttpTests(PostgreSqlFixture postgres)
{
    private const string Transfers = "/TransferRequests/Create";
    private const string Loans = "/LoanAssignmentRequests/Create";
    private const string Law17 = "law17";
    private const string Condition = "CONTRACT-TO-PERMANENT";
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;
    private static readonly DateOnly Today = new(2026, 3, 1);

    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();

    /// <summary>A transfer of one employee and a loan of another, in each branch.</summary>
    private static async Task<Dictionary<Type, Guid>> SeedAsync(MovementsDbContext db, Guid unit)
    {
        var transfer = new TransferRequest { TenantId = Tenant, EmployeeId = Guid.NewGuid(), FromOrgUnitId = unit, ToOrgUnitId = unit, RequestDate = Today, EffectiveDate = Today, SourceLegalRegimeId = "law50" };
        var loan = new LoanAssignmentRequest { TenantId = Tenant, EmployeeId = Guid.NewGuid(), LendingOrgUnitId = unit, BorrowingOrgUnitId = unit, StartDate = Today, EndDate = Today.AddMonths(2) };
        db.AddRange(transfer, loan);
        await db.SaveChangesAsync();
        return new() { [typeof(TransferRequest)] = transfer.Id, [typeof(LoanAssignmentRequest)] = loan.Id };
    }

    private static async Task<(HttpStatusCode Status, string Page)> PostAsync(HttpClient client, string page, Dictionary<string, string> fields, string? tokenPage = null)
    {
        fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(await client.GetStringAsync(tokenPage ?? page)).Groups[1].Value);
        using var response = await client.PostAsync(page, new FormUrlEncodedContent(fields));
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    private static Dictionary<string, string> Transfer(Guid employee, Guid from, Guid to, string mark, string? regime = null) => new()
    {
        ["EmployeeId"] = employee.ToString("D"),
        ["FromOrgUnitId"] = from.ToString("D"),
        ["ToOrgUnitId"] = to.ToString("D"),
        ["RequestDate"] = "2026-03-01",
        ["EffectiveDate"] = "2026-04-01",
        ["Reason"] = mark,
        ["TargetLegalRegimeId"] = regime ?? "",
        ["TransitionDecisionRef"] = regime is null ? "" : "القرار 12 لعام 2026",
        // What a hand-made request would add: no form has it, and no action reads it.
        ["ConditionCode"] = "MADE-UP"
    };

    [SkippableFact]
    public async Task A_movement_starts_from_the_employees_own_unit_and_its_condition_is_the_servers()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var (mine, theirs, nowhere) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var picked = new FakePickedValues();
        var regimes = new FakeHrCoreActiveRegimeClient();
        await using var host = await Iam052PgServiceHost<HR.Movements.Web.Controllers.TransferRequestsController, MovementsDbContext>.StartAsync(
            postgres, "MovementsDb", Registry(),
            $"{HrManagementRoles.BranchManager},{HrManagementRoles.HrMovements}", HrManagementRoles.HrMovements,
            Transfers, SeedAsync,
            services =>
            {
                services.RemoveAll<IPickedValueSource>();
                services.AddSingleton<IPickedValueSource>(picked);
                services.RemoveAll<IHrCoreActiveRegimeClient>();
                services.AddSingleton<IHrCoreActiveRegimeClient>(regimes);
            });
        var (own, foreign, section) = (host.OwnUnit, host.ForeignUnit, Guid.NewGuid());
        await host.WithDbAsync(async context =>
        {
            var db = (MovementsDbContext)context;
            var above = await db.OrgUnitSnapshots.AsNoTracking().SingleAsync(u => u.Id == own);
            db.Add(new OrgUnitSnapshot { Id = section, TenantId = Tenant, ParentId = own, Code = "C-85", NameAr = "قسم", MaterializedPath = $"{above.MaterializedPath}{section:D}/" });
            return await db.SaveChangesAsync();
        });
        // HR.Core's answers: whose unit is whose, and the one change the present regime allows.
        picked.Rule = q => q.Lookup switch
        {
            HrLookupKind.Employee => q.Id == mine || q.Id == theirs || q.Id == nowhere ? PickedAnswer.Accepted : PickedAnswer.Missing,
            HrLookupKind.OrgUnit when q.OfEmployee is { } of =>
                (of == mine && q.Id == own) || (of == theirs && q.Id == foreign) ? PickedAnswer.Accepted : PickedAnswer.NotOfEmployee,
            HrLookupKind.OrgUnit => q.Id == own || q.Id == foreign || q.Id == section ? PickedAnswer.Accepted : PickedAnswer.Missing,
            HrLookupKind.RegimeTransition => q.Value == Law17 && q.OfEmployee == mine ? new PickedAnswer(PickedVerdict.Accepted, Condition) : PickedAnswer.Missing,
            _ => null
        };
        Task<TransferRequest?> SavedAsync(string mark) =>
            host.WithDbAsync(db => ((MovementsDbContext)db).TransferRequests.AsNoTracking().SingleOrDefaultAsync(t => t.Reason == mark));
        using var central = host.Central();
        using var branch = host.Restricted();

        // The pages: the source after the employee, the target another one, the regime after the employee; no condition is asked for.
        var form = WebUtility.HtmlDecode(await central.GetStringAsync(Transfers));
        Assert.Matches("<select[^>]*name=\"FromOrgUnitId\"[^>]*data-hr-depends-on=\"EmployeeId\"", form);
        Assert.Matches("<select[^>]*name=\"ToOrgUnitId\"[^>]*data-hr-not-same-as=\"FromOrgUnitId\"", form);
        Assert.Matches("<select[^>]*name=\"TargetLegalRegimeId\"[^>]*data-hr-depends-on=\"EmployeeId\"", form);
        Assert.DoesNotContain("ConditionCode", form, StringComparison.Ordinal);
        Assert.DoesNotContain("SourceLegalRegimeId", form, StringComparison.Ordinal);
        var loanForm = WebUtility.HtmlDecode(await central.GetStringAsync(Loans));
        Assert.Matches("<select[^>]*name=\"LendingOrgUnitId\"[^>]*data-hr-depends-on=\"EmployeeId\"", loanForm);
        Assert.Matches("<select[^>]*name=\"BorrowingOrgUnitId\"[^>]*data-hr-not-same-as=\"LendingOrgUnitId\"", loanForm);

        // From his own unit to another: saved, the condition is the change's own and the posted one is nobody's.
        var (status, page) = await PostAsync(central, Transfers, Transfer(mine, own, foreign, "نقل 1", Law17));
        Assert.True(status == HttpStatusCode.Redirect, page);
        var saved = (await SavedAsync("نقل 1"))!;
        Assert.Equal((Law17, Condition, "law50"), (saved.TargetLegalRegimeId, saved.ConditionCode, saved.SourceLegalRegimeId));
        (status, page) = await PostAsync(central, Transfers, Transfer(mine, own, foreign, "نقل 2"));
        Assert.True(status == HttpStatusCode.Redirect, page);
        Assert.Null((await SavedAsync("نقل 2"))!.ConditionCode);

        // Another unit as the source, the same unit as the target, a regime his own does not allow: refused under the field, nothing saved.
        foreach (var (fields, sentence) in new[]
                 {
                     (Transfer(mine, foreign, own, "نقل 3"), PickedValueFilter.NotOfEmployeeMessage("الوحدة المصدر")),
                     (Transfer(nowhere, own, foreign, "نقل 3"), PickedValueFilter.NotOfEmployeeMessage("الوحدة المصدر")),
                     (Transfer(mine, own, own, "نقل 3"), PickedValueFilter.SameValueMessage("الوحدة المقصد", "الوحدة المصدر")),
                     (Transfer(theirs, foreign, own, "نقل 3", Law17), "نظام الخدمة الهدف: القيمة المختارة غير موجودة")
                 })
        {
            (status, page) = await PostAsync(central, Transfers, fields);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains(sentence, page, StringComparison.Ordinal);
            Assert.Contains("نقل 3", page, StringComparison.Ordinal);
        }
        Assert.Null(await SavedAsync("نقل 3"));

        // The hole: a branch's user names his own unit as the source of another branch's employee. Both units are in his scope.
        (status, page) = await PostAsync(branch, Transfers, Transfer(theirs, own, section, "نقل 4"));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(PickedValueFilter.NotOfEmployeeMessage("الوحدة المصدر"), page, StringComparison.Ordinal);
        Assert.Null(await SavedAsync("نقل 4"));
        (status, page) = await PostAsync(branch, Transfers, Transfer(mine, own, section, "نقل 5"));
        Assert.True(status == HttpStatusCode.Redirect, page);

        // A loan: the same two rules.
        Dictionary<string, string> Loan(Guid employee, Guid from, Guid to, string mark) => new()
        {
            ["EmployeeId"] = employee.ToString("D"),
            ["LendingOrgUnitId"] = from.ToString("D"),
            ["BorrowingOrgUnitId"] = to.ToString("D"),
            ["StartDate"] = "2026-04-01",
            ["EndDate"] = "2026-06-01",
            ["Terms"] = mark
        };
        Task<int> LoansAsync(string mark) =>
            host.WithDbAsync(db => ((MovementsDbContext)db).LoanAssignmentRequests.CountAsync(l => l.Terms == mark));
        (status, page) = await PostAsync(central, Loans, Loan(mine, own, foreign, "إعارة 1"));
        Assert.True(status == HttpStatusCode.Redirect, page);
        (status, page) = await PostAsync(central, Loans, Loan(mine, foreign, own, "إعارة 2"));
        Assert.Contains(PickedValueFilter.NotOfEmployeeMessage("الوحدة المُعيرة"), page, StringComparison.Ordinal);
        (status, page) = await PostAsync(central, Loans, Loan(mine, own, own, "إعارة 2"));
        Assert.Contains(PickedValueFilter.SameValueMessage("الوحدة المستفيدة", "الوحدة المُعيرة"), page, StringComparison.Ordinal);
        Assert.Equal((1, 0), (await LoansAsync("إعارة 1"), await LoansAsync("إعارة 2")));

        // A pending transfer corrected to another employee: his unit, his present regime, and the condition of the first one's change is gone.
        var edit = $"/TransferRequests/Edit/{saved.Id:D}";
        var fixedFields = Transfer(theirs, foreign, own, "نقل 1");
        fixedFields["Id"] = saved.Id.ToString("D");
        (status, page) = await PostAsync(central, edit, fixedFields);
        Assert.True(status == HttpStatusCode.Redirect, page);
        var corrected = (await SavedAsync("نقل 1"))!;
        Assert.Equal((theirs, foreign, own), (corrected.EmployeeId, corrected.FromOrgUnitId, corrected.ToOrgUnitId));
        Assert.Null(corrected.TargetLegalRegimeId);
        Assert.Null(corrected.ConditionCode);
        fixedFields = Transfer(theirs, own, foreign, "نقل 1");
        fixedFields["Id"] = saved.Id.ToString("D");
        (status, page) = await PostAsync(central, edit, fixedFields);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(PickedValueFilter.NotOfEmployeeMessage("الوحدة المصدر"), page, StringComparison.Ordinal);
    }

    private static OrgScopeKeyRegistry Registry()
    {
        var registry = new OrgScopeKeyRegistry(MovementsOrgScopeKeys.Service);
        MovementsOrgScopeKeys.Configure(registry);
        return registry;
    }

    /// <summary>A source that is silent is a refusal: a transfer is not written on a guess.</summary>
    [SkippableFact]
    public async Task A_transfer_is_refused_while_hr_core_does_not_answer()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        var picked = new FakePickedValues { Failure = new HttpRequestException("down") };
        await using var host = await Iam052PgServiceHost<HR.Movements.Web.Controllers.TransferRequestsController, MovementsDbContext>.StartAsync(
            postgres, "MovementsDb", Registry(),
            $"{HrManagementRoles.BranchManager},{HrManagementRoles.HrMovements}", HrManagementRoles.HrMovements,
            Transfers, SeedAsync,
            services =>
            {
                services.RemoveAll<IPickedValueSource>();
                services.AddSingleton<IPickedValueSource>(picked);
            });
        using var central = host.Central();

        var (status, page) = await PostAsync(central, Transfers, Transfer(Guid.NewGuid(), host.OwnUnit, host.ForeignUnit, "صمت"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(PickedValueFilter.UnavailableMessage("الموظف"), page, StringComparison.Ordinal);
        Assert.Equal(0, await host.WithDbAsync(db => ((MovementsDbContext)db).TransferRequests.CountAsync(t => t.Reason == "صمت")));
    }
}
