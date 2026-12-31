using System.Security.Claims;
using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-62 (D7, widened by the independent review's M4): the directory's own screen does not give back a login whose Keycloak cut-off is
/// confirmed — owned by a separation, or confirmed without an owner (a user found already disabled, a status that ends access, the
/// reconciliation). Keycloak is not called; a login that was only deactivated locally is still enabled from here.
/// </summary>
public sealed class Sep062AuthUsersEditTests
{
    private static ClaimsPrincipal Admin() => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
        new Claim(ClaimTypes.Role, "hr-admin")
    ], "TestAuth"));

    private static async Task<(AuthUsersController Controller, AuthDirectoryDbContext Db, Mock<IKeycloakUserProvisioningService> Keycloak)> ControllerAsync(AuthUser login)
    {
        var db = new AuthDirectoryDbContext(new DbContextOptionsBuilder<AuthDirectoryDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.AuthUsers.Add(login);
        await db.SaveChangesAsync();
        var keycloak = new Mock<IKeycloakUserProvisioningService>();
        var http = new DefaultHttpContext { User = Admin() };
        var controller = new AuthUsersController(db, keycloak.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>())
        };
        return (controller, db, keycloak);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_confirmed_cut_off_is_not_enabled_again_from_the_directorys_screen(bool ownedByASeparation)
    {
        Guid? separation = ownedByASeparation ? Guid.NewGuid() : null;
        var login = new AuthUser
        {
            Username = "leaver",
            Email = "l@test.local",
            IsActive = false,
            KeycloakUserId = "kc-1",
            IdpDisabledBySeparationId = separation,
            IdpDisabledAt = DateTime.UtcNow
        };
        var (controller, db, keycloak) = await ControllerAsync(login);
        await using var _ = db;

        Assert.IsType<ViewResult>(await controller.Edit(login.Id, true, [], null));

        Assert.Equal(AuthUsersController.CutOffReEnableRefusedMessage, controller.TempData["Error"]);
        Assert.False((await db.AuthUsers.AsNoTracking().SingleAsync()).IsActive);
        keycloak.Verify(k => k.TryEnableUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>PLAN-82: a list of the first logins never reached the second approver of an agency of thousands: he is named by his login.</summary>
    [Fact]
    public async Task The_second_approver_is_found_by_his_login_name_among_the_logins_of_a_whole_agency()
    {
        var login = new AuthUser { Username = "e1000900", Email = "t@test.local", IsActive = true, KeycloakUserId = "kc-2" };
        var (controller, db, keycloak) = await ControllerAsync(login);
        await using var _ = db;
        keycloak.SetReturnsDefault(Task.FromResult(new KeycloakProvisionResult(KeycloakOutcome.Succeeded, null)));
        var role = new Role { Name = "hr-admin" };
        var approver = new AuthUser { Username = "hr-admin", Email = "a@test.local", IsActive = true };
        db.AddRange(Enumerable.Range(1, 60).Select(n => new AuthUser { Username = $"e{1000000 + n}", Email = $"{n}@test.local", IsActive = true }));
        db.AddRange(role, approver);
        await db.SaveChangesAsync();

        Assert.IsType<ViewResult>(await controller.Edit(login.Id, true, [role.Id], "nobody"));
        Assert.Contains("لا حساب بهذا الاسم", controller.TempData["Error"]?.ToString());
        Assert.IsType<ViewResult>(await controller.Edit(login.Id, true, [role.Id], login.Username));
        Assert.Empty(await db.UserRoles.ToListAsync());
        controller.TempData.Clear();

        Assert.IsType<RedirectToActionResult>(await controller.Edit(login.Id, true, [role.Id], " HR-admin "));
        Assert.Null(controller.TempData["Error"]);
        Assert.Equal(role.Id, Assert.Single(await db.UserRoles.ToListAsync()).RoleId);
        Assert.Contains($"SecondApprover={approver.Id}", (await db.AuthAuditLogs.SingleAsync()).Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_role_is_not_given_to_a_login_that_was_not_provisioned_yet()
    {
        var login = new AuthUser { Username = "e1000901", Email = "d@test.local", IsActive = true, IdpProvisioningStatus = IdpProvisioningStatuses.Deferred };
        var (controller, db, _) = await ControllerAsync(login);
        await using var __ = db;
        var role = new Role { Name = "hr-core" };
        db.Add(role);
        await db.SaveChangesAsync();

        Assert.IsType<ViewResult>(await controller.Edit(login.Id, true, [role.Id], null));

        Assert.Equal(AuthUsersController.RoleBeforeProvisioningMessage, controller.TempData["Error"]);
        Assert.Empty(await db.UserRoles.ToListAsync());
    }

    [Fact]
    public async Task A_login_only_deactivated_locally_is_enabled_from_the_directorys_screen()
    {
        var login = new AuthUser { Username = "paused", Email = "p@test.local", IsActive = false };
        var (controller, db, _) = await ControllerAsync(login);
        await using var __ = db;

        await controller.Edit(login.Id, true, [], null);

        Assert.Null(controller.TempData["Error"]);
        Assert.True((await db.AuthUsers.AsNoTracking().SingleAsync()).IsActive);
    }
}
