using Admin.Logistics.Domain.Entities;
using Admin.Logistics.Domain.Enums;
using Admin.Logistics.Infrastructure.Data;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Infrastructure.Data;
using IT.Infrastructure.Domain.Entities;
using IT.Infra.Infrastructure.Data;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Moq;
using AdminParty = Admin.Logistics.Infrastructure.Consumers.SeparationPartyAckConsumer;
using IdCardParty = IDCard.Infrastructure.Consumers.SeparationPartyAckConsumer;
using ItParty = IT.Infra.Infrastructure.Consumers.SeparationPartyAckConsumer;

namespace HRManagement.UnitTests;

internal static class Sep063PartyContext
{
    public static ConsumeContext<IExecuteSeparationParty> Of(Guid employee, Guid separation, bool compensate = false)
    {
        var context = new Mock<ConsumeContext<IExecuteSeparationParty>>();
        context.SetupGet(c => c.Message).Returns(Mock.Of<IExecuteSeparationParty>(m =>
            m.EmployeeId == employee && m.SeparationRecordId == separation && m.Compensate == compensate));
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.Setup(c => c.Publish<ISeparationClearanceItemsReported>(It.IsAny<object>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        context.Setup(c => c.Publish<ISeparationClearanceItemClosed>(It.IsAny<object>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        return context.Object;
    }
}

/// <summary>
/// PLAN-63 (§2, P-7 rule 1): IDCard's compensation gives back what its party changed on the cards this separation marked — status, revocation
/// time and urgent flag — and only on those: a card lost before goes back to Lost (never Active), and a card another act revoked
/// urgently long ago stays revoked. Before PLAN-63 it set every urgently revoked card of the employee Active.
/// </summary>
public sealed class Sep063IdCardCompensateTests
{
    private sealed class Probe(IDCardDbContext db) : IdCardParty(db)
    {
        public Task<string?> Execute(ConsumeContext<IExecuteSeparationParty> c) => ExecuteAsync(c);
        public Task<string?> Compensate(ConsumeContext<IExecuteSeparationParty> c) => CompensateAsync(c);
    }

    private static IssuedCard Card(Guid employee, CardStatus status, DateTime? revokedAt = null, bool urgent = false) => new()
    {
        EmployeeId = employee,
        CardDesignId = Guid.NewGuid(),
        IssuedAt = DateTime.UtcNow.AddYears(-2),
        Status = status,
        SerialNumber = $"SN-{Guid.NewGuid():N}"[..14],
        RevokedAt = revokedAt,
        UrgentRevoke = urgent
    };

    [Fact]
    public async Task The_compensation_gives_back_each_marked_card_as_it_was_and_leaves_an_older_revocation()
    {
        await using var db = new IDCardDbContext(new DbContextOptionsBuilder<IDCardDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var lostAt = DateTime.UtcNow.AddMonths(-3);
        var active = Card(employee, CardStatus.Active);
        var lost = Card(employee, CardStatus.Lost, revokedAt: lostAt);
        // Planted history: a card revoked urgently by an older act (a security case), which no compensation may revive.
        var olderRevoked = Card(employee, CardStatus.Revoked, revokedAt: DateTime.UtcNow.AddYears(-1), urgent: true);
        var otherEmployees = Card(Guid.NewGuid(), CardStatus.Active);
        db.IssuedCards.AddRange(active, lost, olderRevoked, otherEmployees);
        await db.SaveChangesAsync();
        var party = new Probe(db);

        Assert.Equal("idcard:revoked:2", await party.Execute(Sep063PartyContext.Of(employee, separation)));
        Assert.All(new[] { active, lost }, c => Assert.Equal((CardStatus.Revoked, true, (Guid?)separation), (c.Status, c.UrgentRevoke, c.RevokedBySeparationId)));

        Assert.Equal("idcard:compensate-restored:2", await party.Compensate(Sep063PartyContext.Of(employee, separation, compensate: true)));
        Assert.Equal((CardStatus.Active, (DateTime?)null, false, (Guid?)null), (active.Status, active.RevokedAt, active.UrgentRevoke, active.RevokedBySeparationId));
        Assert.Equal((CardStatus.Lost, (DateTime?)lostAt, false), (lost.Status, lost.RevokedAt, lost.UrgentRevoke));
        Assert.Equal((CardStatus.Revoked, true, (Guid?)null), (olderRevoked.Status, olderRevoked.UrgentRevoke, olderRevoked.RevokedBySeparationId));
        Assert.Equal(CardStatus.Active, otherEmployees.Status);

        // Idempotent; another separation's compensation touches nothing.
        Assert.Equal("idcard:compensate-noop", await party.Compensate(Sep063PartyContext.Of(employee, separation, compensate: true)));
        Assert.Equal("idcard:compensate-noop", await party.Compensate(Sep063PartyContext.Of(employee, Guid.NewGuid(), compensate: true)));
        Assert.Equal(CardStatus.Revoked, olderRevoked.Status);
    }
}

/// <summary>
/// PLAN-63 (§2, P-7 rule 1): IT.Infra's compensation restores only the permissions this separation revoked (its marker); a permission
/// revoked before stays revoked. Before PLAN-63 it restored every revoked permission of the employee.
/// </summary>
public sealed class Sep063ItInfraCompensateTests
{
    private sealed class Probe(ITInfraDbContext db) : ItParty(db)
    {
        public Task<string?> Execute(ConsumeContext<IExecuteSeparationParty> c) => ExecuteAsync(c);
        public Task<string?> Compensate(ConsumeContext<IExecuteSeparationParty> c) => CompensateAsync(c);
    }

    [Fact]
    public async Task The_compensation_restores_only_the_permissions_this_separation_revoked()
    {
        await using var db = new ITInfraDbContext(new DbContextOptionsBuilder<ITInfraDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var oldRevokedAt = DateTime.UtcNow.AddMonths(-6);
        var live = new SystemPermissionRecord { UserId = employee, System = "ERP", Roles = "reader", GrantedAt = DateTime.UtcNow.AddYears(-1) };
        // Planted history: a permission revoked months ago on IT's own screen.
        var old = new SystemPermissionRecord { UserId = employee, System = "Mail", Roles = "admin", GrantedAt = DateTime.UtcNow.AddYears(-2), RevokedAt = oldRevokedAt };
        db.SystemPermissionRecords.AddRange(live, old);
        await db.SaveChangesAsync();
        var party = new Probe(db);

        Assert.StartsWith("it-infra:perm=1:", await party.Execute(Sep063PartyContext.Of(employee, separation)));
        Assert.Equal((Guid?)separation, live.RevokedBySeparationId);
        Assert.NotNull(live.RevokedAt);

        Assert.StartsWith("it-infra:compensate-restored-perm=1", await party.Compensate(Sep063PartyContext.Of(employee, separation, compensate: true)));
        Assert.Equal(((DateTime?)null, (Guid?)null), (live.RevokedAt, live.RevokedBySeparationId));
        Assert.Equal((DateTime?)oldRevokedAt, old.RevokedAt);
        Assert.Equal("it-infra:compensate-noop", await party.Compensate(Sep063PartyContext.Of(employee, separation, compensate: true)));
    }
}

/// <summary>
/// PLAN-63 (P-7, verified only): Admin.Logistics' compensation (PLAN-62's marker) clears only this separation's marks; custody returned
/// long ago stays returned, and another separation's mark is kept.
/// </summary>
public sealed class Sep063AdminLogisticsCompensateTests
{
    private sealed class Probe(AdminLogisticsDbContext db) : AdminParty(db)
    {
        public Task<string?> Execute(ConsumeContext<IExecuteSeparationParty> c) => ExecuteAsync(c);
        public Task<string?> Compensate(ConsumeContext<IExecuteSeparationParty> c) => CompensateAsync(c);
    }

    [Fact]
    public async Task The_compensation_withdraws_only_its_own_marks_and_an_old_returned_custody_stays_returned()
    {
        await using var db = new AdminLogisticsDbContext(new DbContextOptionsBuilder<AdminLogisticsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var employee = Guid.NewGuid();
        var separation = Guid.NewGuid();
        var returnedAt = DateTime.UtcNow.AddMonths(-4);
        Asset Item(string tag, AssetStatus status) => new() { Name = "Laptop", TagNumber = tag, Status = status };
        var (inUse, stored) = (Item("U", AssetStatus.InUse), Item("S", AssetStatus.InStorage));
        db.Assets.AddRange(inUse, stored);
        var open = new AssetAssignment { AssetId = inUse.Id, EmployeeId = employee, Status = AssetAssignmentStatus.Active };
        // Planted history: custody returned with proof months ago.
        var returned = new AssetAssignment { AssetId = stored.Id, EmployeeId = employee, Status = AssetAssignmentStatus.Returned, ReturnedAt = returnedAt };
        db.AssetAssignments.AddRange(open, returned);
        await db.SaveChangesAsync();
        var party = new Probe(db);

        Assert.Equal("admin-logistics:open=1", await party.Execute(Sep063PartyContext.Of(employee, separation)));
        Assert.Equal((Guid?)separation, open.PendingSeparationRecordId);
        Assert.Null(returned.PendingSeparationRecordId);

        Assert.Equal("admin-logistics:compensate-withdrawn:1", await party.Compensate(Sep063PartyContext.Of(employee, separation, compensate: true)));
        Assert.Equal((AssetAssignmentStatus.Active, (Guid?)null, (DateTime?)null), (open.Status, open.PendingSeparationRecordId, open.ReturnedAt));
        Assert.Equal((AssetAssignmentStatus.Returned, (DateTime?)returnedAt), (returned.Status, returned.ReturnedAt));
        Assert.Equal((AssetStatus.InUse, AssetStatus.InStorage), (inUse.Status, stored.Status));
        Assert.Equal("admin-logistics:compensate-noop", await party.Compensate(Sep063PartyContext.Of(employee, separation, compensate: true)));
    }
}
