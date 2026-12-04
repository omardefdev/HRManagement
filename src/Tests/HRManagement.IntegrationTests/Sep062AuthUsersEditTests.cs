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
