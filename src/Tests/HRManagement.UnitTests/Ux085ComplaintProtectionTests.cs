using System.Security.Claims;
using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Domain.Services;
using Compliance.Infrastructure.Data;
using Compliance.Web.Controllers;
using Compliance.Web.Models;
using HRManagement.ServiceDefaults;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-85 (P-8): a complaint's people are employees, and the rows written before hold a login's id. The rules read both ids of the viewer
/// and of the actor, and nobody who could not see a protected reporter before sees him now.
/// </summary>
public sealed class Ux085ComplaintProtectionTests
{
    private static readonly Guid ReporterLogin = Guid.Parse("85000000-0000-4000-8000-0000000000b1");
    private static readonly Guid ReporterEmployee = Guid.Parse("85000000-0000-4000-8000-0000000000b2");
    private static readonly Guid OtherLogin = Guid.Parse("85000000-0000-4000-8000-0000000000c1");
    private static readonly Guid OtherEmployee = Guid.Parse("85000000-0000-4000-8000-0000000000c2");
    private static readonly ComplaintActor Reporter = new(ReporterLogin, ReporterEmployee);
    private static readonly ComplaintActor Other = new(OtherLogin, OtherEmployee);

    private static Complaint Anonymous(Guid? reporter, Guid? assignee = null) =>
        new() { FiledBy = "س", Subject = "ش", IsAnonymous = true, ReporterProtectedId = reporter, AssignedTo = assignee };

    [Theory]
    [InlineData(false, false, false, false)] // no role, unassigned
    [InlineData(false, true, false, false)] // no role, assigned to another
    [InlineData(false, true, true, false)] // the assignee himself without the role: never before, not now
    [InlineData(true, false, false, false)] // the role, nobody assigned yet
    [InlineData(true, true, false, true)] // the role, another assigned: case management, as before
    [InlineData(true, true, true, true)] // the role, and the assignee
    public void Who_sees_the_reporter_is_as_it_was(bool role, bool assigned, bool toViewer, bool sees)
    {
        foreach (var assignee in new[] { OtherLogin, OtherEmployee })
        {
            var complaint = Anonymous(ReporterEmployee, !assigned ? null : toViewer ? assignee : Guid.NewGuid());
            Assert.Equal(sees, ComplaintProtectionRules.CanSeeReporter(complaint, Other, role));
        }
    }

    [Fact]
    public void A_complaint_that_is_not_anonymous_hides_nobody()
    {
        Assert.True(ComplaintProtectionRules.CanSeeReporter(new Complaint { AssignedTo = null }, Other, isInvestigatorRole: false));
    }

    [Fact]
    public void A_login_with_no_employee_is_nobody_else()
    {
        var bare = new ComplaintActor(OtherLogin, null);
        Assert.True(bare.Is(OtherLogin));
        Assert.False(bare.Is(null));
        Assert.False(bare.Is(Guid.Empty));
        Assert.False(new ComplaintActor(null, null).Is(null));
        Assert.Equal(OtherLogin, bare.ReporterId);
        Assert.Equal(OtherEmployee, Other.ReporterId);
    }

    [Fact]
    public void The_reporter_of_a_new_row_never_investigates_it_whoever_assigns()
    {
        var complaint = Anonymous(ReporterEmployee);
        Assert.False(ComplaintProtectionRules.CanAssignInvestigator(complaint, ReporterEmployee, Reporter));
        Assert.False(ComplaintProtectionRules.CanAssignInvestigator(complaint, ReporterEmployee, Other));
        Assert.True(ComplaintProtectionRules.CanAssignInvestigator(complaint, OtherEmployee, Reporter));
        Assert.True(ComplaintProtectionRules.CanAssignInvestigator(complaint, OtherEmployee, Other));
    }

    [Fact]
    public void The_reporter_of_an_old_row_does_not_name_himself()
    {
        var complaint = Anonymous(ReporterLogin);
        Assert.False(ComplaintProtectionRules.CanAssignInvestigator(complaint, ReporterEmployee, Reporter));
        Assert.False(ComplaintProtectionRules.CanAssignInvestigator(complaint, ReporterLogin, Reporter));
        Assert.True(ComplaintProtectionRules.CanAssignInvestigator(complaint, OtherEmployee, Reporter));
        Assert.True(ComplaintProtectionRules.CanAssignInvestigator(complaint, OtherEmployee, Other));
    }

    [Fact]
    public void A_row_with_no_protected_reporter_refuses_nobody()
    {
        Assert.True(ComplaintProtectionRules.CanAssignInvestigator(Anonymous(null), ReporterEmployee, Reporter));
        Assert.True(ComplaintProtectionRules.CanAssignInvestigator(Anonymous(Guid.Empty), ReporterEmployee, Reporter));
    }

    // ---------------------------------------------------------------- the actions

    private static ComplianceDbContext Db() =>
        new(new DbContextOptionsBuilder<ComplianceDbContext>().UseInMemoryDatabase($"ux085-{Guid.NewGuid():N}").Options);

    private static ComplaintsController Controller(ComplianceDbContext db, ComplaintActor actor)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, HrManagementRoles.Compliance) };
        if (actor.UserId is { } user) claims.Add(new Claim(ClaimTypes.NameIdentifier, user.ToString("D")));
        if (actor.EmployeeId is { } employee) claims.Add(new Claim("employee_id", employee.ToString("D")));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        return new ComplaintsController(db, Mock.Of<IPublishEndpoint>(), Mock.Of<IFileReferenceClient>())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>())
        };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_anonymous_complaint_keeps_its_reporters_employee_or_his_login_when_he_has_none(bool hasEmployee)
    {
        await using var db = Db();
        var actor = new ComplaintActor(ReporterLogin, hasEmployee ? ReporterEmployee : null);

        await Controller(db, actor).Create(new ComplaintInput { FiledBy = "س", Subject = "ش", IsAnonymous = true, FiledAt = DateTime.UtcNow });
        await Controller(db, actor).Create(new ComplaintInput { FiledBy = "س", Subject = "ص", IsAnonymous = false, FiledAt = DateTime.UtcNow });

        Assert.Equal(hasEmployee ? ReporterEmployee : ReporterLogin, (await db.Complaints.SingleAsync(c => c.IsAnonymous)).ReporterProtectedId);
        Assert.Null((await db.Complaints.SingleAsync(c => !c.IsAnonymous)).ReporterProtectedId);
    }

    [Fact]
    public async Task The_refused_assignment_changes_nothing_and_its_sentence_names_no_reporter()
    {
        await using var db = Db();
        var complaint = Anonymous(ReporterEmployee);
        complaint.Status = ComplaintStatus.Open;
        db.Complaints.Add(complaint);
        await db.SaveChangesAsync();

        var controller = Controller(db, Other);
        await controller.Assign(complaint.Id, ReporterEmployee);

        var sentence = Assert.IsType<string>(controller.TempData["Error"]);
        Assert.DoesNotContain("المُبلّغ", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("مقدم الشكوى", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain(ReporterEmployee.ToString("D"), sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Null(complaint.AssignedTo);

        await Controller(db, Other).Assign(complaint.Id, OtherEmployee);
        Assert.Equal(OtherEmployee, complaint.AssignedTo);
    }

    [Fact]
    public async Task A_refused_picked_value_reaches_no_row()
    {
        await using var db = Db();
        var complaint = Anonymous(null);
        complaint.Status = ComplaintStatus.Open;
        db.Complaints.Add(complaint);
        await db.SaveChangesAsync();

        var controller = Controller(db, Other);
        controller.ModelState.AddModelError("assignedTo", "مسؤول التحقيق: مرفوض");
        await controller.Assign(complaint.Id, OtherEmployee);

        Assert.Equal("مسؤول التحقيق: مرفوض", controller.TempData["Error"]);
        Assert.Null(complaint.AssignedTo);
    }
}
