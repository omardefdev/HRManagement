using Admin.Logistics.Domain.Entities;
using Admin.Logistics.Domain.Enums;
using Admin.Logistics.Infrastructure.Abstractions;
using Admin.Logistics.Infrastructure.Data;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using IT.Infrastructure.Domain.Entities;
using IT.Infrastructure.Domain.Enums;
using IT.Infra.Infrastructure.Data;
using IT.Infra.Web.Controllers;
using MassTransit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ItParty = IT.Infra.Infrastructure.Consumers.SeparationPartyAckConsumer;
using ItSafetyNet = IT.Infra.Infrastructure.Consumers.SeparationCompletedConsumer;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-62 (§3, P-8, rule 1): IT.Infra's party, safety net and <c>ReturnFromLeaver</c>, and Admin.Logistics' closure on an approved loss —
/// no consumer detaches a device or returns custody; each item is reported, and closed only by its owner's path with evidence.
/// </summary>
public sealed class Sep062ClearancePartiesTests
{
    private sealed class Captured
    {
        public List<object> Reports { get; } = new();
        public List<object> Closures { get; } = new();
    }

    private static T Value<T>(object values, string name) => (T)values.GetType().GetProperty(name)!.GetValue(values)!;

    private static Mock<TContext> Publishing<TContext>(Captured captured) where TContext : class, IPublishEndpoint
    {
        var mock = new Mock<TContext>();
        mock.Setup(p => p.Publish<ISeparationClearanceItemsReported>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((v, _) => captured.Reports.Add(v)).Returns(Task.CompletedTask);
        mock.Setup(p => p.Publish<ISeparationClearanceItemClosed>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((v, _) => captured.Closures.Add(v)).Returns(Task.CompletedTask);
        return mock;
    }

    private static ITInfraDbContext ItDb() =>
        new(new DbContextOptionsBuilder<ITInfraDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private sealed class ItPartyProbe(ITInfraDbContext db) : ItParty(db)
    {
        public Task<string?> Execute(ConsumeContext<IExecuteSeparationParty> c) => ExecuteAsync(c);
        public Task<string?> Compensate(ConsumeContext<IExecuteSeparationParty> c) => CompensateAsync(c);
    }

    private static ConsumeContext<IExecuteSeparationParty> PartyContext(Guid employee, Guid separation, Captured captured)
    {
        var context = Publishing<ConsumeContext<IExecuteSeparationParty>>(captured);
        context.SetupGet(c => c.Message).Returns(Mock.Of<IExecuteSeparationParty>(m => m.EmployeeId == employee && m.SeparationRecordId == separation));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    [Fact]
    public async Task IT_revokes_the_permissions_reports_the_device_detaches_nothing_and_its_compensation_withdraws_only_its_marks()
    {
        await using var db = ItDb();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var device = new UserDevice { AssetTag = "IT-1", AssignedTo = employee, DeviceType = DeviceType.Laptop, Status = DeviceStatus.InUse };
        var elsewhere = new UserDevice { AssetTag = "IT-2", AssignedTo = employee, DeviceType = DeviceType.Mobile, PendingSeparationRecordId = Guid.NewGuid() };
        db.UserDevices.AddRange(device, elsewhere);
        db.SystemPermissionRecords.Add(new SystemPermissionRecord { UserId = employee, System = "erp", GrantedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var captured = new Captured();
        var party = new ItPartyProbe(db);

        Assert.Equal("it-infra:perm=1:open=1", await party.Execute(PartyContext(employee, separation, captured)));
        Assert.Equal(employee, device.AssignedTo);
        Assert.Equal(separation, device.PendingSeparationRecordId);
        Assert.NotNull((await db.SystemPermissionRecords.SingleAsync()).RevokedAt);
        var report = Assert.Single(captured.Reports);
        Assert.Equal(separation, Value<Guid>(report, "SeparationRecordId"));
        Assert.Equal("user-device:" + device.Id.ToString("N"), Assert.Single(Value<SeparationClearanceReportedItem[]>(report, "Items")).ItemRef);

        Assert.Equal("it-infra:compensate-restored-perm=1:withdrawn=1", await party.Compensate(PartyContext(employee, separation, captured)));
        Assert.Null(device.PendingSeparationRecordId);
        Assert.Equal(employee, device.AssignedTo);
        Assert.NotNull(elsewhere.PendingSeparationRecordId);
        Assert.Equal(SeparationClearanceResolutions.Withdrawn, Value<string>(Assert.Single(captured.Closures), "Resolution"));
        Assert.Null((await db.SystemPermissionRecords.SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task IT_with_nothing_assigned_acknowledges_clear_and_still_reports()
    {
        await using var db = ItDb();
        var captured = new Captured();
        Assert.Equal("it-infra:perm=0:clear", await new ItPartyProbe(db).Execute(PartyContext(Guid.NewGuid(), Guid.NewGuid(), captured)));
        Assert.Empty(Value<SeparationClearanceReportedItem[]>(Assert.Single(captured.Reports), "Items"));
    }

    [Fact]
    public async Task IT_safety_net_marks_and_reports_a_device_no_separation_holds_and_detaches_none()
    {
        await using var db = ItDb();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var device = new UserDevice { AssetTag = "IT-3", AssignedTo = employee, DeviceType = DeviceType.Laptop };
        db.UserDevices.Add(device);
        await db.SaveChangesAsync();
        var captured = new Captured();
        var context = Publishing<ConsumeContext<ISeparationCompleted>>(captured);
        context.SetupGet(c => c.Message).Returns(Mock.Of<ISeparationCompleted>(m =>
            m.EmployeeId == employee && m.SeparationRecordId == separation && m.SchemaVersion == 3));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await new ItSafetyNet(db, NullLogger<ItSafetyNet>.Instance).Consume(context.Object);

        Assert.Equal((employee, separation), (device.AssignedTo!.Value, device.PendingSeparationRecordId!.Value));
        Assert.Single(captured.Reports);
        Assert.Contains("reported 1 device(s)", (await db.ITSupportTickets.SingleAsync()).Description);
    }

    private static UserDevicesController Devices(ITInfraDbContext db, Captured captured)
    {
        var controller = new UserDevicesController(db, Mock.Of<HRManagement.ServiceDefaults.CodeGeneration.ICodeGenerationClient>(),
            Publishing<IPublishEndpoint>(captured).Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.TempData = new TempDataDictionary(controller.HttpContext, Mock.Of<ITempDataProvider>());
        return controller;
    }

    [Fact]
    public async Task ReturnFromLeaver_needs_a_reference_then_detaches_the_device_clears_its_mark_and_closes_its_item()
    {
        await using var db = ItDb();
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var device = new UserDevice { AssetTag = "IT-4", AssignedTo = employee, DeviceType = DeviceType.Laptop, PendingSeparationRecordId = separation };
        db.UserDevices.Add(device);
        await db.SaveChangesAsync();
        var captured = new Captured();

        var refused = Devices(db, captured);
        await refused.ReturnFromLeaver(device.Id, "  ");
        Assert.Equal(UserDevicesController.ReturnEvidenceRequiredMessage, refused.TempData["Error"]);
        Assert.Equal(employee, device.AssignedTo);
        Assert.Empty(captured.Closures);

        await Devices(db, captured).ReturnFromLeaver(device.Id, "IT-RCPT-7");
        Assert.Null(device.AssignedTo);
        Assert.Null(device.PendingSeparationRecordId);
        Assert.Equal("IT-RCPT-7", device.ReturnEvidenceRef);
        var closed = Assert.Single(captured.Closures);
        Assert.Equal((separation, SeparationClearanceResolutions.Returned, "IT-RCPT-7"),
            (Value<Guid>(closed, "SeparationRecordId"), Value<string>(closed, "Resolution"), Value<string>(closed, "EvidenceRef")));

        var again = Devices(db, captured);
        await again.ReturnFromLeaver(device.Id, "IT-RCPT-8");
        Assert.Equal(UserDevicesController.NotPendingSeparationMessage, again.TempData["Error"]);
        Assert.Single(captured.Closures);
    }

    [Fact]
    public async Task The_edit_screen_keeps_a_held_device_assigned_and_closes_nothing()
    {
        await using var db = ItDb();
        var employee = Guid.NewGuid();
        var device = new UserDevice
        {
            AssetTag = "IT-5",
            AssignedTo = employee,
            DeviceType = DeviceType.Laptop,
            SerialNumber = "S-5",
            Status = DeviceStatus.InUse,
            PendingSeparationRecordId = Guid.NewGuid()
        };
        db.UserDevices.Add(device);
        await db.SaveChangesAsync();
        var captured = new Captured();

        var controller = Devices(db, captured);
        await controller.Edit(device.Id, new UserDevice
        {
            Id = device.Id,
            AssetTag = "IT-5",
            AssignedTo = null,
            DeviceType = DeviceType.Laptop,
            SerialNumber = "S-5",
            Status = DeviceStatus.InUse
        });

        Assert.Equal(UserDevicesController.PendingSeparationEditMessage, controller.TempData["Error"]);
        Assert.Equal(employee, device.AssignedTo);
        Assert.NotNull(device.PendingSeparationRecordId);
        Assert.Empty(captured.Closures);

        // The other fields of a held device still change, its assignment unchanged.
        await Devices(db, captured).Edit(device.Id, new UserDevice
        {
            Id = device.Id,
            AssetTag = "IT-5",
            AssignedTo = employee,
            DeviceType = DeviceType.Laptop,
            SerialNumber = "S-5b",
            Status = DeviceStatus.InUse
        });
        Assert.Equal(("S-5b", (Guid?)employee), (device.SerialNumber, device.AssignedTo));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void A_leavers_custody_returns_with_proof_whatever_the_asset(bool privileged, bool held, bool needsProof) =>
        Assert.Equal(needsProof, Admin.Logistics.Domain.Services.AssetHandoverRules.ReturnNeedsProof(privileged, held ? Guid.NewGuid() : null));

    [Theory]
    [InlineData(AssetLossReason.DamagedBeyondRepair, SeparationClearanceResolutions.WrittenOff)]
    [InlineData(AssetLossReason.Theft, SeparationClearanceResolutions.Lost)]
    public async Task An_approved_loss_of_a_leavers_custody_closes_its_item_with_the_report_and_the_assets_value(AssetLossReason reason, string resolution)
    {
        await using var db = new AdminLogisticsDbContext(new DbContextOptionsBuilder<AdminLogisticsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var instance = Guid.NewGuid();
        var asset = new Asset { Name = "Laptop", TagNumber = "AL-1", Status = AssetStatus.InUse, Value = 1250.50m, IsPrivileged = true };
        db.Assets.Add(asset);
        db.AssetAssignments.Add(new AssetAssignment { AssetId = asset.Id, EmployeeId = employee, Status = AssetAssignmentStatus.Active, PendingSeparationRecordId = separation });
        var report = new AssetLossReport { AssetId = asset.Id, Reason = reason, Status = AssetLossReportStatus.PendingApproval, WorkflowInstanceId = instance };
        db.AssetLossReports.Add(report);
        await db.SaveChangesAsync();
        var captured = new Captured();
        var context = Publishing<ConsumeContext<IAssetLossApproved>>(captured);
        context.SetupGet(c => c.Message).Returns(Mock.Of<IAssetLossApproved>(m =>
            m.LossReportId == report.Id && m.AssetId == asset.Id && m.WorkflowInstanceId == instance && m.SchemaVersion == 2
            && m.OccurredAt == DateTime.UtcNow && m.SourceSystem == "HRCore"));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await new Admin.Logistics.Infrastructure.Consumers.AssetLossApprovedConsumer(db, new Mock<IEmployeeLookup> { DefaultValue = DefaultValue.Mock }.Object,
            NullLogger<Admin.Logistics.Infrastructure.Consumers.AssetLossApprovedConsumer>.Instance).Consume(context.Object);

        var closed = Assert.Single(captured.Closures);
        Assert.Equal((separation, resolution, $"loss-report:{report.Id:N}", (decimal?)1250.50m),
            (Value<Guid>(closed, "SeparationRecordId"), Value<string>(closed, "Resolution"), Value<string>(closed, "EvidenceRef"),
                (decimal?)closed.GetType().GetProperty("LiabilityAmount")!.GetValue(closed)));
    }
}
