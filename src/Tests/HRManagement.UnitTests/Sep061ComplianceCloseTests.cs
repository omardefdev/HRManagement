using Compliance.Domain.Entities;
using Compliance.Domain.Enums;
using Compliance.Infrastructure.Data;
using Compliance.Web.Controllers;
using HRManagement.ServiceDefaults.CodeGeneration;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-61 (§4, P-9, G-ER-03): a legal case's close publishes nothing — a <c>LegalCase</c> has no employee and no outcome, so its judgment
/// named nobody and opened a separation for no one (ER-F, wave 2, links them). The controller has no bus to publish with, and a case already
/// closed changes nothing.
/// </summary>
public sealed class Sep061ComplianceCloseTests
{
    private static ComplianceDbContext Db() =>
        new(new DbContextOptionsBuilder<ComplianceDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static LegalCasesController Controller(ComplianceDbContext db) =>
        new(db, Mock.Of<ICodeGenerationClient>())
        {
            TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>())
        };

    [Fact]
    public async Task A_case_closes_once_and_a_second_close_changes_nothing()
    {
        await using var db = Db();
        var legalCase = new LegalCase { CaseNumber = "CASE-2026-00061", Subject = "نزاع إداري", Status = CaseStatus.Ongoing };
        db.LegalCases.Add(legalCase);
        await db.SaveChangesAsync();

        var first = await Controller(db).Close(legalCase.Id);
        Assert.IsType<RedirectToActionResult>(first);
        Assert.Equal(CaseStatus.Closed, (await db.LegalCases.AsNoTracking().SingleAsync()).Status);
        var stamp = (await db.LegalCases.AsNoTracking().SingleAsync()).UpdatedAt;

        var controller = Controller(db);
        var second = await controller.Close(legalCase.Id);
        Assert.IsType<RedirectToActionResult>(second);
        Assert.Equal("القضية مغلقة مسبقاً", controller.TempData["Success"]);
        var after = await db.LegalCases.AsNoTracking().SingleAsync();
        Assert.Equal((CaseStatus.Closed, stamp), (after.Status, after.UpdatedAt));
        Assert.IsType<NotFoundResult>(await Controller(db).Close(Guid.NewGuid()));
    }

    [Fact]
    public void The_case_controller_has_no_bus_to_publish_a_judgment_with()
    {
        var parameters = typeof(LegalCasesController).GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType).ToList();
        Assert.DoesNotContain(typeof(IPublishEndpoint), parameters);
        Assert.DoesNotContain(typeof(IBus), parameters);
        Assert.DoesNotContain(typeof(ISendEndpointProvider), parameters);
    }
}
