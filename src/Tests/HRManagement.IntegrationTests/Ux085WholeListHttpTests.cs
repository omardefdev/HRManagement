using System.Net;
using System.Text.RegularExpressions;
using Admin.Logistics.Domain.Entities;
using Admin.Logistics.Domain.Enums;
using Admin.Logistics.Infrastructure.Data;
using Admin.Logistics.Infrastructure.OrgScope;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Infrastructure.Data;
using Payroll.Infrastructure.OrgScope;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-11): the drop-downs of the pages on PostgreSQL: the runs of the payroll are the newest fifty and say so, a list longer than the old
/// fifty rows is whole, with a search box, and a branch is offered its own records only.
/// </summary>
[Collection("PostgreSql")]
[Trait("Category", "Testcontainers")]
public sealed class Ux085WholeListHttpTests(PostgreSqlFixture postgres)
{
    private static readonly Guid Tenant = TenantDefaults.DefaultTenantId;

    /// <summary>The options of a select, without its empty one, and what stands between it and the next field.</summary>
    private static async Task<(string Tag, List<string> Options, string After)> SelectAsync(HttpClient client, string url, string name)
    {
        using var answer = await client.GetAsync(url);
        var page = WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync());
        Assert.True(answer.StatusCode == HttpStatusCode.OK, $"{url}: {(int)answer.StatusCode}\n{page[..Math.Min(page.Length, 2_000)]}");
        var select = Regex.Match(page, $"(<select[^>]*name=\"{Regex.Escape(name)}\"[^>]*>)(.*?)</select>(.{{0,200}})", RegexOptions.Singleline);
        Assert.True(select.Success, $"{url} has no select {name}");
        var options = Regex.Matches(select.Groups[2].Value, "<option[^>]*value=\"([^\"]+)\"[^>]*>(.*?)</option>", RegexOptions.Singleline)
            .Select(o => o.Groups[2].Value.Replace("\u200f", "", StringComparison.Ordinal).Trim()).ToList();
        return (select.Groups[1].Value, options, select.Groups[3].Value);
    }

    [SkippableFact]
    public async Task The_runs_of_the_payroll_are_the_newest_fifty_and_its_other_lists_are_whole()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Iam052PgServiceHost<PayrollWebProgram, PayrollDbContext>.StartAsync(
            postgres, "PayrollDb", PayrollOrgScopeKeys.Registry, $"{HrManagementRoles.BranchManager},{HrManagementRoles.Payroll}",
            HrManagementRoles.Admin, "/EmployeePayProfiles",
            (_, _) => Task.FromResult(new Dictionary<Type, Guid>()),
            settings: new Dictionary<string, string?> { ["Seed:Profile"] = "None" });
        static DateTime Month(int n) => new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(n);
        var oldest = Guid.Empty;
        await host.WithDbAsync(async context =>
        {
            var db = (PayrollDbContext)context;
            var runs = Enumerable.Range(0, 53).Select(n => new PayrollRun
            {
                TenantId = Tenant,
                PeriodStart = Month(n),
                PeriodEnd = Month(n + 1).AddDays(-1),
                RunDate = Month(n).AddDays(24),
                RunType = PayrollRunType.Regular,
                Status = PayrollRunStatus.Posted
            }).ToList();
            oldest = runs[0].Id;
            var scale = new SalaryScale { TenantId = Tenant, Code = "S85", NameAr = "سلم 85", EffectiveFrom = Month(0) };
            db.AddRange(runs);
            db.Add(scale);
            db.AddRange(Enumerable.Range(1, 60).Select(n => new PayGrade
            {
                TenantId = Tenant,
                SalaryScale = scale,
                GradeCode = $"R{n:00}",
                GradeNameAr = $"الدرجة {n:00}",
                BaseSalary = 1000 + n,
                MinSalary = 900,
                MaxSalary = 9000
            }));
            db.AddRange(Enumerable.Range(1, 60).Select(n => new CompensationType { TenantId = Tenant, Code = $"K{n:00}", NameAr = $"بدل {n:00}" }));
            return await db.SaveChangesAsync();
        });
        using var central = host.Central();
        // The review's pages are the auditor's: no token carries two roles of the payroll that exclude one another.
        using var processor = host.CentralAs(Guid.NewGuid(), $"{HrManagementRoles.Payroll},{HrManagementRoles.PayrollProcessor}");
        using var auditor = host.CentralAs(Guid.NewGuid(), HrManagementRoles.Auditor);
        Task<(string Tag, List<string> Options, string After)> ReadAsync(string url, string name) =>
            SelectAsync(url.StartsWith("/PayrollAuditRecords", StringComparison.Ordinal) ? auditor
                : url.StartsWith("/PayrollConfigurations", StringComparison.Ordinal) || !url.Contains("/Create", StringComparison.Ordinal) ? central : processor, url, name);

        foreach (var (url, name) in new[]
                 {
                     ("/Arrears", "payrollRunId"), ("/PaymentBatches", "payrollRunId"), ("/DeductionRecords", "appliedInRunId"),
                     ("/PayrollAdjustments", "payrollRunId"), ("/PayrollAuditRecords", "payrollRunId")
                 })
        {
            var (tag, runs, after) = await ReadAsync(url, name);
            Assert.Equal(50, runs.Count);
            Assert.StartsWith("2024-05 — ", runs[0], StringComparison.Ordinal);
            Assert.EndsWith("(2024-05-25)", runs[0], StringComparison.Ordinal);
            Assert.Contains("آخر 50 تشغيلاً", after, StringComparison.Ordinal);
            Assert.Contains("data-hr-picker=\"select\"", tag, StringComparison.Ordinal);
            // The run an old link names stays chosen, past the fifty.
            (_, runs, _) = await ReadAsync($"{url}?{name}={oldest:D}", name);
            Assert.Equal(51, runs.Count);
            Assert.StartsWith("2020-01 — ", runs[^1], StringComparison.Ordinal);
        }

        foreach (var (url, name, count) in new[]
                 {
                     ("/EmployeePayProfiles", "payGradeId", 60), ("/AllowanceRecords", "allowanceTypeId", 60), ("/AllowanceRecords/Create", "AllowanceTypeId", 60),
                     ("/PayrollAdjustments/Create", "TargetSourceRunId", 53), ("/PayGrades", "scaleId", 1)
                 })
        {
            var (tag, options, after) = await ReadAsync(url, name);
            Assert.True(options.Count == count, $"{url}: {options.Count}");
            Assert.DoesNotContain("القائمة تعرض أول", after, StringComparison.Ordinal);
            Assert.Equal(count >= 15, tag.Contains("data-hr-picker=\"select\"", StringComparison.Ordinal));
        }
        // The versions of the frameworks and the runs under review: pages whose lists may be empty here, and answer.
        await ReadAsync("/PayrollConfigurations/Create", "CloneFromId");
        await ReadAsync("/PayrollConfigurations/Import", "TargetDraftId");
        await ReadAsync("/PayrollAuditRecords/Create", "PayrollRunId");

        // The grades a pay change may propose on a day: whole, by grade and scale; none before the scale began.
        var grades = await processor.GetStringAsync("/api/lookup/pay-grades?asOf=2024-01-01");
        Assert.Equal(60, Regex.Matches(grades, "\"id\"").Count);
        Assert.Contains("الدرجة 60 (R60) — سلم 85", Regex.Unescape(grades), StringComparison.Ordinal);
        Assert.Empty(Regex.Matches(await processor.GetStringAsync("/api/lookup/pay-grades?asOf=2019-12-31"), "\"id\""));
    }

    [SkippableFact]
    public async Task The_lists_of_the_stores_are_whole_and_a_branch_is_offered_its_own()
    {
        Skip.IfNot(RealInfra.IsEnabled);
        await using var host = await Iam052PgServiceHost<AdminLogisticsWebProgram, AdminLogisticsDbContext>.StartAsync(
            postgres, "AdminDb", AdminLogisticsOrgScopeKeys.Registry,
            $"{HrManagementRoles.BranchManager},{HrManagementRoles.AdminLogistics}", HrManagementRoles.AdminLogistics, "/SupplyOrders/Create",
            async (db, unit) =>
            {
                var mark = Guid.NewGuid().ToString("N")[..6];
                var orders = Enumerable.Range(1, 30).Select(n => new SupplyOrder { TenantId = Tenant, OrgUnitId = unit, Items = $"طلب {mark} {n:00}", Status = SupplyOrderStatus.Approved }).ToList();
                db.AddRange(orders);
                db.AddRange(Enumerable.Range(1, 30).Select(n => new InventoryItem { TenantId = Tenant, Sku = $"{mark}-{n:00}", Name = $"مادة {mark} {n:00}", Location = $"رف {mark} {n:00}", Unit = "قطعة" }));
                var receipt = new ReceiptRecord { TenantId = Tenant, SupplyOrderId = orders[0].Id, ReceivedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), ItemsReceived = $"استلام {mark}" };
                var asset = new Asset { TenantId = Tenant, TagNumber = $"T-{mark}", Name = "حاسوب", Category = $"فئة {mark}", Brand = "HP" };
                var maintenance = new MaintenanceRecord { TenantId = Tenant, Asset = asset };
                db.AddRange(receipt, asset, maintenance);
                await db.SaveChangesAsync();
                return new() { [typeof(ReceiptRecord)] = receipt.Id, [typeof(Asset)] = asset.Id, [typeof(MaintenanceRecord)] = maintenance.Id };
            },
            settings: new Dictionary<string, string?> { ["Seed:Profile"] = "None" });
        using var central = host.Central();
        using var branch = host.Restricted();
        var receiptPage = $"/ReceiptRecords/Edit/{host.Records[typeof(ReceiptRecord)].Own:D}";

        Assert.Equal(60, (await SelectAsync(central, "/InventoryItems", "location")).Options.Count);
        Assert.Equal(["قطعة"], (await SelectAsync(central, "/InventoryItems", "unit")).Options);
        Assert.Equal(2, (await SelectAsync(central, "/Assets", "category")).Options.Count);
        Assert.Empty((await SelectAsync(central, "/Vendors", "country")).Options);
        Assert.Equal(60, (await SelectAsync(central, receiptPage, "InventoryItemId")).Options.Count);
        Assert.Equal((60, 30), ((await SelectAsync(central, receiptPage, "SupplyOrderId")).Options.Count, (await SelectAsync(branch, receiptPage, "SupplyOrderId")).Options.Count));
        var receipts = (await SelectAsync(branch, "/Assets/Create", "receiptId")).Options;
        Assert.StartsWith("2026/03/01 — استلام", Assert.Single(receipts), StringComparison.Ordinal);
        Assert.Equal(2, (await SelectAsync(central, $"/MaintenanceRecords/Edit/{host.Records[typeof(MaintenanceRecord)].Own:D}", "AssetId")).Options.Count);
    }
}
