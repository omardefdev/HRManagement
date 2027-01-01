using System.Net;
using System.Text.RegularExpressions;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Web.Controllers;
using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HRManagement.ServiceDefaults.Input;
using HRManagement.SharedKernel.Tenancy;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using IDCard.Web.Controllers;
using IDCard.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-85 (P-10, P-11): the position of an employment record follows its unit, the card of an access permission follows its employee, and a
/// role is given by its own id — each where the save is decided.
/// </summary>
public sealed partial class Ux085FollowFormHttpTests(Iam052HrCoreScopeHost host) : IClassFixture<Iam052HrCoreScopeHost>
{
    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();

    private static async Task<(HttpStatusCode Status, string Page)> PostAsync(HttpClient client, string page, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(await client.GetStringAsync(page)).Groups[1].Value);
        using var response = await client.PostAsync(page.Split('?')[0], new FormUrlEncodedContent(fields));
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    private static Dictionary<string, string> Record(Guid employee, Guid? unit, string? position, string title, string end = "2026-02-01") => new()
    {
        ["EmployeeId"] = employee.ToString("D"),
        ["PositionTitle"] = title,
        ["PositionCode"] = position ?? "",
        ["OrgUnitId"] = unit?.ToString("D") ?? "",
        ["StartDate"] = "2026-01-01",
        ["EndDate"] = end,
        ["EmploymentType"] = "Permanent",
        ["Status"] = "ended"
    };

    [Fact]
    public async Task The_position_of_a_record_is_one_of_its_unit_and_an_old_one_stays_while_nobody_changes_it()
    {
        var employee = host.Records[typeof(Employee)].Own;
        var (position, foreignPosition) = await host.WithDbAsync(async context =>
        {
            var db = (HRCoreDbContext)context;
            var (own, foreign) = host.Records[typeof(FundedPosition)];
            return ((await db.FundedPositions.AsNoTracking().SingleAsync(p => p.Id == own)).PositionCode,
                (await db.FundedPositions.AsNoTracking().SingleAsync(p => p.Id == foreign)).PositionCode);
        });
        Task<EmploymentRecord?> SavedAsync(string title) => host.WithDbAsync(db =>
            ((HRCoreDbContext)db).EmploymentRecords.AsNoTracking().SingleOrDefaultAsync(r => r.PositionTitle == title));
        using var client = host.Central();
        var create = $"/EmploymentRecords/Create?employeeId={employee:D}";

        var form = WebUtility.HtmlDecode(await client.GetStringAsync(create));
        Assert.Matches("<select[^>]*name=\"PositionCode\"[^>]*data-hr-depends-on=\"OrgUnitId\"", form);

        var (status, page) = await PostAsync(client, create, Record(employee, host.OwnUnit, position, "سجل 1"));
        Assert.True(status == HttpStatusCode.Redirect, page);
        Assert.Equal(position, (await SavedAsync("سجل 1"))!.PositionCode);

        foreach (var (unit, code, sentence) in new (Guid?, string, string)[]
                 {
                     (host.OwnUnit, foreignPosition, "المنصب: ليس من مناصب الوحدة المختارة."),
                     (host.OwnUnit, "NO-SUCH", "المنصب: ليس من مناصب الوحدة المختارة."),
                     (null, position, "المنصب: اختر الوحدة التنظيمية أولاً")
                 })
        {
            (status, page) = await PostAsync(client, create, Record(employee, unit, code, "سجل 2"));
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains(sentence, page, StringComparison.Ordinal);
        }
        Assert.Null(await SavedAsync("سجل 2"));

        // A closed record of a position that is there no more.
        var old = await host.WithDbAsync(async db =>
        {
            var record = new EmploymentRecord
            {
                TenantId = TenantDefaults.DefaultTenantId,
                EmployeeId = employee,
                OrgUnitId = host.OwnUnit,
                PositionTitle = "سجل قديم",
                PositionCode = "GONE-1",
                StartDate = new DateTime(2010, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                EndDate = new DateTime(2012, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Status = "ended"
            };
            db.Add(record);
            await db.SaveChangesAsync();
            return record.Id;
        });
        var edit = $"/EmploymentRecords/Edit/{old:D}";
        var fields = Record(employee, host.OwnUnit, "GONE-1", "سجل قديم مصحّح", "2012-01-01");
        (fields["Id"], fields["StartDate"]) = (old.ToString("D"), "2010-01-01");
        (status, page) = await PostAsync(client, edit, fields);
        Assert.True(status == HttpStatusCode.Redirect, page);
        Assert.Equal("GONE-1", (await SavedAsync("سجل قديم مصحّح"))!.PositionCode);
        fields["PositionCode"] = "GONE-2";
        (status, page) = await PostAsync(client, edit, fields);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("المنصب: ليس من مناصب الوحدة المختارة.", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_access_permission_takes_a_card_in_use_and_keeps_the_dead_one_it_has()
    {
        await using var db = new IDCardDbContext(new DbContextOptionsBuilder<IDCardDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var holder = Guid.NewGuid();
        IssuedCard Card(string serial, CardStatus status, DateOnly? last) =>
            new() { EmployeeId = holder, CardDesignId = Guid.NewGuid(), SerialNumber = serial, Status = status, ExpiresAt = last, IssuedAt = DateTime.UtcNow };
        var (live, revoked, expired) = (Card("C-1", CardStatus.Active, today.AddYears(1)), Card("C-2", CardStatus.Revoked, null), Card("C-3", CardStatus.Active, today.AddDays(-2)));
        var permission = new AccessPermission { IssuedCardId = revoked.Id, Resource = "المستودع" };
        db.AddRange(live, revoked, expired, permission);
        await db.SaveChangesAsync();
        AccessPermissionsController Controller()
        {
            var http = new DefaultHttpContext();
            return new(db) { ControllerContext = new ControllerContext { HttpContext = http }, TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>()) };
        }

        foreach (var card in new[] { revoked.Id, expired.Id, Guid.NewGuid() })
        {
            var controller = Controller();
            var view = Assert.IsType<ViewResult>(await controller.Create(new AccessPermissionInput { IssuedCardId = card, Resource = "الباب" }));
            Assert.Equal("البطاقة: ليست بطاقة سارية. اختر من بطاقات الموظف.", controller.ModelState[nameof(AccessPermissionInput.IssuedCardId)]!.Errors.Single().ErrorMessage);
            // The form comes back with its employee, whom no page posts.
            Assert.Equal(db.IssuedCards.Any(c => c.Id == card) ? holder : null, Assert.IsType<AccessPermissionInput>(view.Model).HolderId);
        }
        Assert.IsType<RedirectToActionResult>(await Controller().Create(new AccessPermissionInput { IssuedCardId = live.Id, Resource = "الباب" }));
        Assert.Equal(live.Id, (await db.AccessPermissions.SingleAsync(p => p.Resource == "الباب")).IssuedCardId);

        // The old permission's card is dead: it stays while nobody changes it, and is not changed for another dead one.
        var kept = new AccessPermissionInput { Id = permission.Id, IssuedCardId = revoked.Id, Resource = "المستودع الشمالي" };
        Assert.IsType<RedirectToActionResult>(await Controller().Edit(permission.Id, kept));
        Assert.Equal("المستودع الشمالي", (await db.AccessPermissions.FindAsync(permission.Id))!.Resource);
        Assert.IsType<ViewResult>(await Controller().Edit(permission.Id, new AccessPermissionInput { Id = permission.Id, IssuedCardId = expired.Id, Resource = "x" }));
        Assert.Equal(revoked.Id, (await db.AccessPermissions.AsNoTracking().SingleAsync(p => p.Id == permission.Id)).IssuedCardId);
    }

    /// <summary>The page decided a grant from the first fifty roles by name and passed over any other without a word.</summary>
    [Fact]
    public async Task A_role_past_the_fiftieth_is_given_and_an_id_that_is_no_role_is_refused()
    {
        await using var db = new AuthDirectoryDbContext(new DbContextOptionsBuilder<AuthDirectoryDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var login = new AuthUser { Username = "e1000902", Email = "r@test.local", IsActive = true };
        var roles = Enumerable.Range(1, 60).Select(n => new Role { Name = $"role-{n:00}" }).ToList();
        db.Add(login);
        db.AddRange(roles);
        await db.SaveChangesAsync();
        var http = new DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "hr-admin")
                ], "TestAuth"))
        };
        var controller = new AuthUsersController(db, Mock.Of<IKeycloakUserProvisioningService>())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>())
        };

        Assert.IsType<ViewResult>(await controller.Edit(login.Id, true, [roles[59].Id, Guid.NewGuid()], null));
        Assert.Equal(AuthUsersController.UnknownRoleMessage, controller.TempData["Error"]);
        Assert.Empty(await db.UserRoles.ToListAsync());
        Assert.Equal(60, Assert.IsAssignableFrom<IReadOnlyCollection<Role>>((object)controller.ViewBag.AllRoles).Count);

        controller.TempData.Clear();
        var granted = await controller.Edit(login.Id, true, [roles[59].Id], null);
        Assert.True(granted is RedirectToActionResult, controller.TempData["Error"]?.ToString());
        Assert.Equal(roles[59].Id, Assert.Single(await db.UserRoles.ToListAsync()).RoleId);
    }

    [Fact]
    public async Task The_vacant_positions_say_when_there_are_more_and_stay_a_plain_list()
    {
        var year = 2031;
        await host.WithDbAsync(async db =>
        {
            db.AddRange(Enumerable.Range(1, 51).Select(n => new FundedPosition
            {
                TenantId = TenantDefaults.DefaultTenantId,
                PositionCode = $"V85-{n:00}",
                GradeCode = "G5",
                BudgetYear = year,
                Status = FundedPositionStatus.Vacant,
                OrgUnitId = host.OwnUnit
            }));
            return await db.SaveChangesAsync();
        });
        using var client = host.Central();
        async Task<(int Count, bool More)> AskAsync(string q)
        {
            using var answer = await client.GetAsync($"/api/recruitment/vacant-positions?orgUnitId={host.OwnUnit:D}&budgetYear={year}&q={q}");
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            using var body = System.Text.Json.JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
            return (body.RootElement.GetArrayLength(), answer.Headers.Contains("X-Has-More"));
        }

        Assert.Equal((50, true), await AskAsync(""));
        Assert.Equal((9, false), await AskAsync("V85-0"));
    }
}
