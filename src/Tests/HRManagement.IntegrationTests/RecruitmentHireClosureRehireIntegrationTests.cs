using HR.Core.Domain.Entities;
using HR.Core.Domain.Enums;
using HR.Core.Domain.Services;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Services.Recruitment;
using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Legal;
using MassTransit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;

namespace HRManagement.IntegrationTests;

/// <summary>
/// PLAN-63 (§4, P-8, G-SEP-14): the hire's link of an existing employee in a terminal status is a rehire by rule. Eligible → PendingActivation
/// (source Rehire) with its history and audit, and <c>IEmployeeStatusChanged</c> for Auth.Directory; RequiresReview (or no eligibility,
/// a separation before this release) → only with a review recorded for the last separation by an approver who is not the hirer;
/// Ineligible and Deceased → refused, nothing saved. The previous episode (the last separation's ids) is never changed.
/// </summary>
public sealed class RecruitmentHireClosureRehireIntegrationTests
{
    private static readonly Guid Hirer = Guid.Parse("11111111-0000-4000-8000-000000000063");
    private static readonly Guid Approver = Guid.Parse("22222222-0000-4000-8000-000000000063");

    private static async Task<(HRCoreDbContext Db, RecruitmentIntegrationService Integration, List<object> Published)> CreateEnvAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var db = new HRCoreDbContext(new DbContextOptionsBuilder<HRCoreDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        var published = new List<object>();
        var publish = new Mock<IPublishEndpoint>();
        publish.Setup(p => p.Publish<IEmployeeStatusChanged>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((v, _) => published.Add(v)).Returns(Task.CompletedTask);
        publish.Setup(p => p.Publish<ICandidateAccepted>(It.IsAny<object>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        publish.Setup(p => p.Publish<IEmployeeCreated>(It.IsAny<object>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Recruitment:LegacyHireWithoutOffer"] = "false" })
            .Build();
        var closure = await RecruitmentLegalSourceTestSupport.CreateHireClosureServiceAsync(
            db, publish.Object, config, Microsoft.Extensions.Logging.Abstractions.NullLogger<RecruitmentHireClosureService>.Instance);
        return (db, new RecruitmentIntegrationService(closure), published);
    }

    private static async Task<RecruitmentApplication> OfferAcceptedAsync(HRCoreDbContext db)
    {
        var org = new OrgUnit { Code = $"OU-RH-{Guid.NewGuid():N}"[..14], NameAr = "دائرة", NameEn = "Unit" };
        db.OrgUnits.Add(org);
        var position = new FundedPosition { PositionCode = $"VAC-{Guid.NewGuid():N}"[..12], GradeCode = "G5", BudgetYear = 2026, Status = FundedPositionStatus.Vacant, OrgUnitId = org.Id };
        db.FundedPositions.Add(position);
        var req = new RecruitmentRequisition
        {
            RequisitionNumber = $"REQ-{Guid.NewGuid():N}"[..14],
            FundedPositionId = position.Id,
            JobTitle = "محلل نظم",
            Status = RequisitionStatus.Published,
            RequestedDate = DateTime.UtcNow,
            VacancyCount = 1,
            LegalSourceId = Syr001LegislationIds.Law50_2004
        };
        db.RecruitmentRequisitions.Add(req);
        var app = new RecruitmentApplication
        {
            ApplicantFullName = "عائد إلى الخدمة",
            RequisitionId = req.Id,
            AppliedPosition = req.JobTitle,
            AppliedAt = DateTime.UtcNow,
            Status = RecruitmentApplicationStatus.OfferAccepted
        };
        db.RecruitmentApplications.Add(app);
        await db.SaveChangesAsync();
        var offer = new OfferLetter
        {
            RecruitmentApplicationId = app.Id,
            FundedPositionId = position.Id,
            OfferNumber = $"OFF-{Guid.NewGuid():N}"[..12],
            Status = OfferStatus.Accepted,
            OfferedSalary = 5000,
            ProposedStartDate = DateTime.UtcNow.AddDays(30),
            AcceptedDate = DateTime.UtcNow,
            LegalSourceId = Syr001LegislationIds.Law50_2004
        };
        db.OfferLetters.Add(offer);
        await db.SaveChangesAsync();
        app.ActiveOfferLetterId = offer.Id;
        await db.SaveChangesAsync();
        return app;
    }

    private static async Task<Employee> LeaverAsync(HRCoreDbContext db, EmploymentStatus status, RehireEligibility? eligibility, string type)
    {
        var employee = new Employee
        {
            NationalId = Guid.NewGuid().ToString("N")[..11],
            FirstName = "عائد",
            LastName = "إلى الخدمة",
            FullName = "عائد إلى الخدمة",
            CurrentStatus = status,
            RehireEligibility = eligibility,
            LastSeparationRecordId = eligibility is null ? null : Guid.NewGuid(),
            LastSeparationType = type
        };
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee;
    }

    private static Task<Employee> HireAsync(RecruitmentIntegrationService integration, RecruitmentApplication app, Guid employee, Guid? hirer) =>
        integration.HireExistingEmployeeAsync(app, employee, DateOnly.FromDateTime(DateTime.UtcNow), "PERMANENT",
            new HireClosureJustification(ActorUserId: hirer));

    [Fact]
    public async Task An_eligible_leaver_is_rehired_to_PendingActivation_with_its_history_and_the_status_event()
    {
        var (db, integration, published) = await CreateEnvAsync();
        var app = await OfferAcceptedAsync(db);
        var leaver = await LeaverAsync(db, EmploymentStatus.Resigned, RehireEligibility.Eligible, "Resignation");
        var lastSeparation = leaver.LastSeparationRecordId;
        // The previous episode's record, as the separation left it.
        var previous = new EmploymentRecord
        {
            EmployeeId = leaver.Id,
            PositionTitle = "الحلقة السابقة",
            StartDate = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc),
            EmploymentType = HRManagement.SharedKernel.Enums.EmploymentType.Permanent,
            Status = "Resigned"
        };
        db.EmploymentRecords.Add(previous);
        await db.SaveChangesAsync();

        var hired = await HireAsync(integration, app, leaver.Id, Hirer);

        db.ChangeTracker.Clear();
        var after = await db.Employees.AsNoTracking().SingleAsync(e => e.Id == leaver.Id);
        Assert.Equal((hired.Id, EmploymentStatus.PendingActivation), (after.Id, after.CurrentStatus));
        Assert.Equal(lastSeparation, after.LastSeparationRecordId);
        // A new episode: its own pending record from the new start (the hire's completion activates it); the previous one unchanged.
        var records = await db.EmploymentRecords.AsNoTracking().Where(r => r.EmployeeId == leaver.Id).ToListAsync();
        Assert.Equal(2, records.Count);
        var kept = records.Single(r => r.Id == previous.Id);
        Assert.Equal(("Resigned", (DateTime?)new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc)), (kept.Status, kept.EndDate));
        var episode = records.Single(r => r.Id != previous.Id);
        Assert.Equal(("PendingActivation", "سجل وظيفي أولي — بانتظار استكمال معالج التعيين", DateTime.UtcNow.Date),
            (episode.Status, episode.Notes!, episode.StartDate.Date));
        var row = await db.EmploymentStatusHistories.AsNoTracking().SingleAsync(h => h.EmployeeId == leaver.Id);
        Assert.Equal(("Resigned", "PendingActivation", (Guid?)Hirer), (row.OldStatus!, row.NewStatus, row.ChangedBy));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == leaver.Id && a.Action == "Rehire"));
        var change = Assert.Single(published);
        Assert.Equal("PendingActivation", change.GetType().GetProperty("NewStatus")!.GetValue(change));
        Assert.Equal("Resigned", change.GetType().GetProperty("OldStatus")!.GetValue(change));
    }

    [Theory]
    [InlineData(RehireEligibility.RequiresReview)]
    [InlineData(null)]
    public async Task A_leaver_who_needs_a_review_is_refused_without_it_and_with_the_hirer_as_its_approver(RehireEligibility? eligibility)
    {
        var (db, integration, published) = await CreateEnvAsync();
        var app = await OfferAcceptedAsync(db);
        var leaver = await LeaverAsync(db, EmploymentStatus.Terminated, eligibility, "Disciplinary");

        var missing = await Assert.ThrowsAsync<HireClosureException>(() => HireAsync(integration, app, leaver.Id, Hirer));
        Assert.Equal(RehireRules.ReviewMissingMessage, missing.Message);

        var tracked = await db.Employees.SingleAsync(e => e.Id == leaver.Id);
        Assert.Null(RehireRules.RecordReview(tracked, "PLAN-63: مراجعة إعادة تعيين بعد فصل تأديبي", Hirer, DateTime.UtcNow));
        await db.SaveChangesAsync();
        var self = await Assert.ThrowsAsync<HireClosureException>(() => HireAsync(integration, app, leaver.Id, Hirer));
        Assert.Equal(RehireRules.ApproverIsHirerMessage, self.Message);
        db.ChangeTracker.Clear();
        Assert.Equal(EmploymentStatus.Terminated, (await db.Employees.AsNoTracking().SingleAsync(e => e.Id == leaver.Id)).CurrentStatus);
        Assert.Empty(published);

        tracked = await db.Employees.SingleAsync(e => e.Id == leaver.Id);
        Assert.Null(RehireRules.RecordReview(tracked, "PLAN-63: مراجعة إعادة تعيين بعد فصل تأديبي", Approver, DateTime.UtcNow));
        await db.SaveChangesAsync();
        await HireAsync(integration, app, leaver.Id, Hirer);
        db.ChangeTracker.Clear();
        Assert.Equal(EmploymentStatus.PendingActivation, (await db.Employees.AsNoTracking().SingleAsync(e => e.Id == leaver.Id)).CurrentStatus);
    }

    [Theory]
    [InlineData(EmploymentStatus.Deceased, RehireEligibility.Ineligible, RehireRules.DeceasedMessage)]
    [InlineData(EmploymentStatus.Terminated, RehireEligibility.Ineligible, RehireRules.IneligibleMessage)]
    [InlineData(EmploymentStatus.Anonymized, null, RehireRules.NotRehireableMessage)]
    public async Task A_deceased_or_ineligible_leaver_is_refused_always(EmploymentStatus status, RehireEligibility? eligibility, string message)
    {
        var (db, integration, published) = await CreateEnvAsync();
        var app = await OfferAcceptedAsync(db);
        var leaver = await LeaverAsync(db, status, eligibility, "Death");

        var refused = await Assert.ThrowsAsync<HireClosureException>(() => HireAsync(integration, app, leaver.Id, Hirer));
        Assert.Equal(message, refused.Message);
        db.ChangeTracker.Clear();
        Assert.Equal(status, (await db.Employees.AsNoTracking().SingleAsync(e => e.Id == leaver.Id)).CurrentStatus);
        Assert.Equal(RecruitmentApplicationStatus.OfferAccepted, (await db.RecruitmentApplications.AsNoTracking().SingleAsync(a => a.Id == app.Id)).Status);
        Assert.Empty(published);
    }
}
