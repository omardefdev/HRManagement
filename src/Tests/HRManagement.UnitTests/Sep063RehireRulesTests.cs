using Auth.Directory.Domain.Entities;
using Auth.Directory.Infrastructure.Consumers;
using Auth.Directory.Infrastructure.Data;
using Auth.Directory.Infrastructure.Keycloak;
using Auth.Directory.Infrastructure.Services;
using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Enums;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-63 (§4, D-SEP-7, G-SEP-14): rehire by rule. Each separation type gives its eligibility; Rehire is the one way out of a
/// service-ending status (Terminated, Resigned, Retired → PendingActivation; never Deceased, never by another source, even with the
/// override); the hire's link accepts an eligible leaver, needs a review for one that requires it (or has none recorded), whose approver is
/// not the hirer, and refuses an ineligible or deceased one; the review is recorded by the approver with a reason of 20 characters or more.
/// Auth.Directory enables again only the logins a separation disabled, with the default role only.
/// </summary>
public sealed class Sep063RehireRulesTests
{
    [Theory]
    [InlineData("Resignation", RehireEligibility.Eligible)]
    [InlineData("Retirement", RehireEligibility.Eligible)]
    [InlineData("EndOfContract", RehireEligibility.Eligible)]
    [InlineData("Medical", RehireEligibility.Eligible)]
    [InlineData("Termination", RehireEligibility.RequiresReview)]
    [InlineData("Judicial", RehireEligibility.RequiresReview)]
    [InlineData("Disciplinary", RehireEligibility.RequiresReview)]
    [InlineData("Death", RehireEligibility.Ineligible)]
    [InlineData("SomethingNew", RehireEligibility.RequiresReview)]
    public void Every_type_gives_its_eligibility(string type, RehireEligibility expected) =>
        Assert.Equal(expected, RehireEligibilityRules.For(type));

    [Fact]
    public void A_setting_changes_a_types_eligibility() =>
        Assert.Equal(RehireEligibility.RequiresReview,
            RehireEligibilityRules.For("Resignation", new Dictionary<string, string> { ["resignation"] = "RequiresReview" }));

    private static Employee In(EmploymentStatus status, RehireEligibility? eligibility = null) => new()
    {
        NationalId = "00000000001",
        FirstName = "عائد",
        LastName = "اختبار",
        CurrentStatus = status,
        RehireEligibility = eligibility,
        LastSeparationRecordId = eligibility is null ? null : Guid.NewGuid()
    };

    [Theory]
    [InlineData(EmploymentStatus.Terminated)]
    [InlineData(EmploymentStatus.Resigned)]
    [InlineData(EmploymentStatus.Retired)]
    public void Rehire_moves_a_separated_status_to_PendingActivation_with_its_history(EmploymentStatus from)
    {
        var employee = In(from);
        var history = new List<EmploymentStatusHistory>();
        Assert.Equal((true, (string?)null), EmployeeLifecycleService.Rehire(employee, "إعادة تعيين", Guid.NewGuid(), history));
        Assert.Equal(EmploymentStatus.PendingActivation, employee.CurrentStatus);
        Assert.Equal((from.ToString(), "PendingActivation"), (history.Single().OldStatus!, history.Single().NewStatus));
    }

    [Theory]
    [InlineData(EmploymentStatus.Deceased)]
    [InlineData(EmploymentStatus.Merged)]
    [InlineData(EmploymentStatus.Anonymized)]
    [InlineData(EmploymentStatus.Active)]
    public void Rehire_refuses_every_other_status(EmploymentStatus from)
    {
        var employee = In(from);
        var (ok, error) = EmployeeLifecycleService.Rehire(employee, "إعادة تعيين", null, new List<EmploymentStatusHistory>());
        Assert.False(ok);
        Assert.Equal(EmployeeLifecycleService.RehireRefusedMessage(from), error);
        Assert.Equal(from, employee.CurrentStatus);
    }

    [Theory]
    [InlineData(StatusChangeSource.ManualEdit, false)]
    [InlineData(StatusChangeSource.Correction, true)]
    [InlineData(StatusChangeSource.Medical, true)]
    [InlineData(StatusChangeSource.SeparationCompleted, true)]
    public void No_other_source_leaves_a_service_ending_status_even_with_the_override(StatusChangeSource source, bool overrideTable)
    {
        foreach (var target in new[] { EmploymentStatus.Active, EmploymentStatus.PendingActivation, EmploymentStatus.OnLeave })
        {
            var employee = In(EmploymentStatus.Terminated);
            var (ok, error) = EmployeeLifecycleService.TryChangeStatus(
                employee, target, "محاولة", null, new List<EmploymentStatusHistory>(), source, allowAdminOverride: overrideTable);
            Assert.False(ok);
            Assert.Equal(EmployeeLifecycleService.LeaveOnlyByRehireMessage, error);
            Assert.Equal(EmploymentStatus.Terminated, employee.CurrentStatus);
        }

        // The legal lifecycle still anonymizes a terminal status.
        var anonymized = In(EmploymentStatus.Resigned);
        Assert.True(EmployeeLifecycleService.TryChangeStatus(anonymized, EmploymentStatus.Anonymized, "إخفاء", null,
            new List<EmploymentStatusHistory>(), StatusChangeSource.LegalLifecycle, allowAdminOverride: true).Success);
    }

    [Fact]
    public void The_hires_link_follows_the_eligibility_and_the_review()
    {
        var hirer = Guid.NewGuid();
        var approver = Guid.NewGuid();
        Assert.Null(RehireRules.RefusalFor(In(EmploymentStatus.Active), hirer));
        Assert.Null(RehireRules.RefusalFor(In(EmploymentStatus.Resigned, RehireEligibility.Eligible), hirer));
        Assert.Equal(RehireRules.IneligibleMessage, RehireRules.RefusalFor(In(EmploymentStatus.Terminated, RehireEligibility.Ineligible), hirer));
        Assert.Equal(RehireRules.DeceasedMessage, RehireRules.RefusalFor(In(EmploymentStatus.Deceased, RehireEligibility.Eligible), hirer));

        foreach (var needsReview in new[] { In(EmploymentStatus.Terminated, RehireEligibility.RequiresReview), In(EmploymentStatus.Terminated) })
        {
            Assert.Equal(RehireRules.ReviewMissingMessage, RehireRules.RefusalFor(needsReview, hirer));
            Assert.Equal(RehireRules.ReviewReasonTooShortMessage, RehireRules.RecordReview(needsReview, "قصير", approver, DateTime.UtcNow));
            Assert.Null(RehireRules.RecordReview(needsReview, "PLAN-63: مراجعة إعادة التعيين بعد الفصل", approver, DateTime.UtcNow));
            Assert.Equal(RehireRules.ApproverIsHirerMessage, RehireRules.RefusalFor(needsReview, approver));
            Assert.Equal(RehireRules.HirerUnknownMessage, RehireRules.RefusalFor(needsReview, null));
            Assert.Null(RehireRules.RefusalFor(needsReview, hirer));

            // A review of an older separation counts for nothing after a new one.
            needsReview.LastSeparationRecordId = Guid.NewGuid();
            Assert.Equal(RehireRules.ReviewMissingMessage, RehireRules.RefusalFor(needsReview, hirer));
        }

        Assert.Equal(RehireRules.DeceasedMessage, RehireRules.RecordReview(In(EmploymentStatus.Deceased), "PLAN-63: مراجعة لا تُقبل لمتوفى أبداً", approver, DateTime.UtcNow));
        Assert.Equal(RehireRules.NotSeparatedMessage, RehireRules.RecordReview(In(EmploymentStatus.Active), "PLAN-63: مراجعة لا تُقبل لموظف عامل", approver, DateTime.UtcNow));
    }

    // ── Auth.Directory: the login a separation disabled, enabled again with the default role only.

    [Fact]
    public async Task A_rehire_enables_only_the_login_a_separation_disabled_with_the_default_role_only()
    {
        var configuration = Sep062FakeKeycloak.Configuration();
        var kc = new Sep062FakeKeycloak();
        var dbName = "sep063-rehire-" + Guid.NewGuid().ToString("N");
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton(configuration)
            .AddDbContext<AuthDirectoryDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddSingleton<IKeycloakUserProvisioningService>(_ => kc.Client(configuration))
            .AddScoped<IIdentitySnapshotStore, IdentitySnapshotStore>()
            .AddScoped<IdentityLeaverService>()
            .AddMassTransitTestHarness(x => x.AddConsumer<EmployeeStatusChangedConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();

        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var user = kc.Add(IdentityLeaverService.ProvisionedUsername(employee), employee, false);
        var secured = kc.Add("secured-63", employee, false, "hr-admin");
        var oldRole = new Role { Name = "hr-contracts" };
        var defaultRole = new Role { Name = "hr-employee" };
        Guid rehiredLogin;
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>();
            db.Roles.AddRange(oldRole, defaultRole);
            var login = new AuthUser
            {
                Username = IdentityLeaverService.ProvisionedUsername(employee),
                Email = "a@directory.local",
                PasswordHash = "EXTERNAL_KEYCLOAK",
                EmployeeId = employee,
                KeycloakUserId = user.Id,
                IsActive = false,
                IdpDisabledAt = DateTime.UtcNow.AddDays(-3),
                IdpDisabledBySeparationId = separation,
                IdpRemovedRolesJson = "[\"hr-contracts\",\"payroll\"]"
            };
            db.AuthUsers.Add(login);
            rehiredLogin = login.Id;
            // The directory's own row of an old role (AuthUsers/Edit would sync it back at its next save).
            db.UserRoles.Add(new UserRole { AuthUserId = login.Id, RoleId = oldRole.Id });
            db.AuthUsers.Add(new AuthUser
            {
                Username = "secured-63",
                Email = "s@directory.local",
                PasswordHash = "EXTERNAL_KEYCLOAK",
                EmployeeId = employee,
                KeycloakUserId = secured.Id,
                IsActive = false,
                IdpDisabledAt = DateTime.UtcNow.AddDays(-30)
            });
            await db.SaveChangesAsync();
        }

        // Started right before the publish: the harness stops waiting once it was inactive (its setup above took longer).
        await harness.Start();
        await harness.Bus.Publish<IEmployeeStatusChanged>(new
        {
            EmployeeId = employee,
            OldStatus = "Resigned",
            NewStatus = "PendingActivation",
            Reason = "إعادة تعيين",
            ChangedAt = DateTime.UtcNow
        });
        for (var i = 0; i < 200 && !user.Enabled; i++)
            await Task.Delay(50);
        Assert.False(await harness.Published.Any<Fault<IEmployeeStatusChanged>>());

        Assert.True(user.Enabled);
        Assert.Equal(["hr-employee"], user.Roles.Where(r => !r.StartsWith("default-roles-", StringComparison.OrdinalIgnoreCase)).ToArray());
        Assert.False(secured.Enabled);
        using (var scope = provider.CreateScope())
        {
            var logins = await scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>().AuthUsers.AsNoTracking()
                .Where(u => u.EmployeeId == employee).ToListAsync();
            var rehired = logins.Single(l => l.KeycloakUserId == user.Id);
            Assert.Equal((true, (DateTime?)null, (Guid?)null, (string?)null),
                (rehired.IsActive, rehired.IdpDisabledAt, rehired.IdpDisabledBySeparationId, rehired.IdpRemovedRolesJson));
            Assert.False(logins.Single(l => l.KeycloakUserId == secured.Id).IsActive);
            var localRoles = await scope.ServiceProvider.GetRequiredService<AuthDirectoryDbContext>().UserRoles.AsNoTracking()
                .Where(ur => ur.AuthUserId == rehiredLogin).Select(ur => ur.RoleId).ToListAsync();
            Assert.Equal([defaultRole.Id], localRoles);
        }

        await harness.Stop();
    }
}
