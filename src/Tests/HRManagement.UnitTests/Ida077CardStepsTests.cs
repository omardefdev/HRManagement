using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.TestSupport.Time;
using IDCard.Domain.Entities;
using IDCard.Domain.Enums;
using IDCard.Domain.Services;
using IDCard.Infrastructure.Data;
using IDCard.Infrastructure.Services;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace HRManagement.UnitTests;

/// <summary>Shared harness of PLAN-77's step tests: an in-memory IDCard, a fixed clock, a recorded <c>ICardRevoked</c>.</summary>
internal sealed class Ida077StepHarness
{
    public static readonly DateTimeOffset Now = new(2027, 3, 10, 9, 0, 0, TimeSpan.Zero);
    public static readonly Guid Officer = Guid.NewGuid();

    public IDCardDbContext Db { get; } = new(new DbContextOptionsBuilder<IDCardDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    public List<object> Revoked { get; } = [];
    public Mock<IPublishEndpoint> Publish { get; } = new();
    public CardHolderStanding Standing { get; set; } = CardHolderStanding.InService;
    public int HolderCalls { get; private set; }

    public Ida077StepHarness()
    {
        Publish.Setup(p => p.Publish<ICardRevoked>(It.IsAny<object>(), It.IsAny<IPipe<PublishContext<ICardRevoked>>>(), It.IsAny<CancellationToken>()))
            .Callback<object, IPipe<PublishContext<ICardRevoked>>, CancellationToken>((values, _, _) => Revoked.Add(values))
            .Returns(Task.CompletedTask);
    }

    private sealed class Holders(Ida077StepHarness h) : ICardHolderStatusCheck
    {
        public Task<CardHolderStanding> CheckAsync(Guid employeeId, Guid? tenantId, CancellationToken ct = default)
        {
            h.HolderCalls++;
            return Task.FromResult(h.Standing);
        }
    }

    public CardLifecycleService Service(DateTimeOffset? at = null) =>
        new(Db, Publish.Object, Mock.Of<IFileReferenceClient>(), new Holders(this), new FixedTimeProvider(at ?? Now),
            Options.Create(new CardIssuanceOptions()), NullLogger<CardLifecycleService>.Instance);

    public async Task<IssuedCard> CardAsync(CardStatus status = CardStatus.Active, DateOnly? expires = null, Guid? employee = null,
        bool printed = false, bool withRequest = true)
    {
        var design = new CardDesign { Name = "عادية", ValidityDays = 365 };
        Db.CardDesigns.Add(design);
        var card = new IssuedCard
        {
            EmployeeId = employee ?? Guid.NewGuid(),
            CardDesignId = design.Id,
            IssuedAt = Now.UtcDateTime.AddDays(-30),
            ExpiresAt = expires ?? new DateOnly(2028, 1, 1),
            Status = status,
            SerialNumber = $"ID-2027-{Random.Shared.Next(1, 9_999_999):D7}",
            RevokeSlaHours = 4
        };
        Db.IssuedCards.Add(card);
        if (printed)
        {
            card.DeliveryRecord = new CardDeliveryRecord { IssuedCardId = card.Id, PrintedAt = Now.UtcDateTime.AddDays(-1) };
            Db.CardDeliveryRecords.Add(card.DeliveryRecord);
        }

        if (withRequest)
        {
            var request = new CardRequest
            {
                EmployeeId = card.EmployeeId,
                RequestDate = new DateOnly(2027, 2, 1),
                Status = CardRequestStatus.Processed,
                IssuedCardId = card.Id,
                WorkflowInstanceId = Guid.NewGuid()
            };
            await CardRequestDrafts.AddDraftAsync(Db, request, default);
        }

        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return card;
    }

    public Task<IssuedCard> ReadAsync(Guid id) =>
        Db.IssuedCards.AsNoTracking().Include(c => c.DeliveryRecord).SingleAsync(c => c.Id == id);

    public async Task<CardChecklist> StepAsync(Guid cardId, CardChecklistStep step)
    {
        var request = await Db.CardRequests.AsNoTracking().SingleAsync(r => r.IssuedCardId == cardId);
        return await Db.CardChecklists.AsNoTracking().SingleAsync(c => c.CorrelationId == request.Id && c.Step == step);
    }

    public static T Read<T>(object message, string name) => (T)message.GetType().GetProperty(name)!.GetValue(message)!;
}

/// <summary>PLAN-77 (P-7, P-10): which cards can be replaced, and when a replacement is refused.</summary>
public sealed class Ida077RenewRulesTests
{
    [Theory]
    [InlineData(CardStatus.Active, true)]
    [InlineData(CardStatus.Expired, true)]
    [InlineData(CardStatus.Lost, true)]
    [InlineData(CardStatus.Revoked, false)]
    public async Task Which_cards_can_be_replaced(CardStatus status, bool replaceable)
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync(status);

        var result = await h.Service().RequestReplacementAsync(card.Id, Ida077StepHarness.Officer);

        Assert.Equal(replaceable, result.Success);
        if (!replaceable)
            Assert.Equal(CardStepRules.RenewStateMessage, result.Error);
        else
        {
            var request = await h.Db.CardRequests.AsNoTracking().SingleAsync(r => r.Id == result.RequestId);
            Assert.Equal(CardRequestPurpose.Replacement, request.Purpose);
            Assert.Equal(CardRequestStatus.Pending, request.Status);
            Assert.Equal(card.Id, request.ReplacesCardId);
            Assert.Equal(6, await h.Db.CardChecklists.CountAsync(c => c.CorrelationId == request.Id));
            // The old card stays as it is until its substitute is issued; nothing is issued here.
            Assert.Equal(status, (await h.ReadAsync(card.Id)).Status);
            Assert.Equal(1, await h.Db.IssuedCards.CountAsync());
        }
    }

    [Fact]
    public async Task An_open_replacement_request_refuses_a_second_one_and_points_at_it()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync(CardStatus.Lost);
        var first = await h.Service().RequestReplacementAsync(card.Id, Ida077StepHarness.Officer);

        var second = await h.Service().RequestReplacementAsync(card.Id, Ida077StepHarness.Officer);

        Assert.False(second.Success);
        Assert.Equal(CardStepRules.RenewOpenRequestMessage, second.Error);
        Assert.Equal(first.RequestId, second.RequestId);
        Assert.Equal(1, await h.Db.CardRequests.CountAsync(r => r.ReplacesCardId == card.Id));
    }

    [Fact]
    public async Task An_active_substitute_refuses_a_replacement_of_the_lost_card()
    {
        var h = new Ida077StepHarness();
        var employee = Guid.NewGuid();
        var lost = await h.CardAsync(CardStatus.Lost, employee: employee);
        await h.CardAsync(CardStatus.Active, employee: employee);

        var result = await h.Service().RequestReplacementAsync(lost.Id, Ida077StepHarness.Officer);

        Assert.Equal(CardStepRules.RenewActiveSubstituteMessage, result.Error);
        Assert.False(await h.Db.CardRequests.AnyAsync(r => r.ReplacesCardId == lost.Id));
    }

    [Theory]
    [InlineData(CardHolderStanding.NotInService, CardHolderRules.NotInServiceMessage)]
    [InlineData(CardHolderStanding.CannotRead, CardHolderRules.CannotReadMessage)]
    public async Task An_employee_out_of_service_or_HR_Core_silent_gets_no_replacement_request(CardHolderStanding standing, string message)
    {
        var h = new Ida077StepHarness { Standing = standing };
        var card = await h.CardAsync(CardStatus.Lost);

        var result = await h.Service().RequestReplacementAsync(card.Id, Ida077StepHarness.Officer);

        Assert.Equal(message, result.Error);
        Assert.Equal(1, h.HolderCalls);
        Assert.False(await h.Db.CardRequests.AnyAsync(r => r.ReplacesCardId == card.Id));
    }
}

/// <summary>PLAN-77 (P-7, P-10): the card's steps — delivery's proof, loss, revocation with its reason and message, the urgent path, expiry.</summary>
public sealed class Ida077CardStepsTests
{
    [Fact]
    public async Task A_delivery_with_no_receipt_is_refused_and_changes_nothing()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync(printed: true);

        var result = await h.Service().DeliverAsync(card.Id, new CardDelivery(false, null, null, null, null), Ida077StepHarness.Officer);

        Assert.Equal(CardStepRules.DeliveryProofMessage, result.Error);
        Assert.Null((await h.ReadAsync(card.Id)).DeliveryRecord!.DeliveredAt);
        Assert.False((await h.StepAsync(card.Id, CardChecklistStep.Delivered)).IsCompleted);
    }

    [Fact]
    public async Task A_proxy_needs_his_name_and_what_proves_his_authority()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync(printed: true);

        var result = await h.Service().DeliverAsync(card.Id, new CardDelivery(true, "وكيل", null, "إيصال 12", null), Ida077StepHarness.Officer);

        Assert.Equal(CardStepRules.ProxyDetailsMessage, result.Error);
        Assert.Null((await h.ReadAsync(card.Id)).DeliveryRecord!.DeliveredAt);
    }

    [Fact]
    public async Task A_card_not_printed_is_not_delivered()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync();

        Assert.Equal(CardStepRules.DeliverNotPrintedMessage,
            (await h.Service().DeliverAsync(card.Id, new CardDelivery(false, null, null, "إيصال 12", null), Ida077StepHarness.Officer)).Error);
    }

    [Fact]
    public async Task Printing_then_a_delivery_with_a_receipt_record_the_recipient_the_time_and_mark_both_steps()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync();

        Assert.True((await h.Service().PrintAsync(card.Id, Ida077StepHarness.Officer)).Success);
        var delivered = await h.Service().DeliverAsync(card.Id, new CardDelivery(false, null, null, "إيصال رقم 77", null), Ida077StepHarness.Officer);

        Assert.True(delivered.Success, delivered.Error);
        var record = (await h.ReadAsync(card.Id)).DeliveryRecord!;
        Assert.Equal(Ida077StepHarness.Now.UtcDateTime, record.DeliveredAt);
        Assert.Equal(card.EmployeeId, record.DeliveredTo);
        Assert.False(record.ReceivedByProxy);
        Assert.Equal("إيصال رقم 77", record.SignatureOrReceipt);
        Assert.Equal(Ida077StepHarness.Officer, record.DeliveredBy);
        Assert.True((await h.StepAsync(card.Id, CardChecklistStep.Printed)).IsCompleted);
        Assert.True((await h.StepAsync(card.Id, CardChecklistStep.Delivered)).IsCompleted);
        Assert.Equal(CardStepRules.AlreadyDeliveredMessage,
            (await h.Service().DeliverAsync(card.Id, new CardDelivery(false, null, null, "إيصال آخر", null), Ida077StepHarness.Officer)).Error);
    }

    [Fact]
    public async Task A_loss_needs_its_reason_and_the_card_stops_being_active()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync();

        Assert.Equal(CardStepRules.LostReasonMessage, (await h.Service().MarkLostAsync(card.Id, "  ", Ida077StepHarness.Officer)).Error);
        Assert.Equal(CardStatus.Active, (await h.ReadAsync(card.Id)).Status);

        Assert.True((await h.Service().MarkLostAsync(card.Id, "فُقدت في التنقل", Ida077StepHarness.Officer)).Success);
        var lost = await h.ReadAsync(card.Id);
        Assert.Equal(CardStatus.Lost, lost.Status);
        Assert.Equal("فُقدت في التنقل", lost.LostReason);
        Assert.Equal(Ida077StepHarness.Now.UtcDateTime, lost.LostAt);
        Assert.Equal(CardStepRules.CannotMarkLostMessage, (await h.Service().MarkLostAsync(card.Id, "مرة ثانية", Ida077StepHarness.Officer)).Error);
    }

    [Fact]
    public async Task A_revocation_needs_its_reason_and_stages_one_message_with_a_code_never_the_text()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync();

        Assert.Equal(CardStepRules.RevokeReasonMessage, (await h.Service().RevokeAsync(card.Id, null, Ida077StepHarness.Officer)).Error);
        Assert.Empty(h.Revoked);

        Assert.True((await h.Service().RevokeAsync(card.Id, "انتهاء الحاجة إليها", Ida077StepHarness.Officer)).Success);
        var revoked = await h.ReadAsync(card.Id);
        Assert.Equal(CardStatus.Revoked, revoked.Status);
        Assert.Equal("انتهاء الحاجة إليها", revoked.RevocationReason);
        Assert.Equal(CardRevocationReasons.Revoked, revoked.RevocationReasonCode);
        Assert.Equal(Ida077StepHarness.Officer, revoked.RevokedBy);
        Assert.True((await h.StepAsync(card.Id, CardChecklistStep.Revoked)).IsCompleted);

        var message = Assert.Single(h.Revoked);
        Assert.Equal(card.Id, Ida077StepHarness.Read<Guid>(message, "IssuedCardId"));
        Assert.Equal(CardRevocationReasons.Revoked, Ida077StepHarness.Read<string>(message, "ReasonCode"));
        Assert.DoesNotContain(message.GetType().GetProperties(), p => p.GetValue(message) is string s && s.Contains("الحاجة", StringComparison.Ordinal));

        // A revoked card is not revoked again: one message for one card.
        Assert.Equal(CardStepRules.CannotRevokeMessage, (await h.Service().RevokeAsync(card.Id, "مرة ثانية", Ida077StepHarness.Officer)).Error);
        Assert.Single(h.Revoked);
    }

    [Fact]
    public async Task An_urgent_revocation_of_a_card_with_no_report_and_no_reason_is_refused_and_the_card_stays_active()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync();

        Assert.Equal(CardStepRules.UrgentNeedsReasonMessage, (await h.Service().UrgentRevokeAsync(card.Id, null, Ida077StepHarness.Officer)).Error);
        Assert.Equal(CardStatus.Active, (await h.ReadAsync(card.Id)).Status);
        Assert.Empty(h.Revoked);
    }

    [Fact]
    public async Task The_urgent_path_is_a_report_then_the_revocation_by_another_person_with_both_times()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync();
        var reporter = Guid.NewGuid();
        var revoker = Guid.NewGuid();

        Assert.Equal(CardStepRules.UrgentReasonMessage, (await h.Service().ReportUrgentAsync(card.Id, "", reporter)).Error);
        Assert.True((await h.Service().ReportUrgentAsync(card.Id, "سرقة البطاقة", reporter)).Success);
        Assert.Equal(CardStepRules.AlreadyReportedMessage, (await h.Service().ReportUrgentAsync(card.Id, "مرة ثانية", reporter)).Error);
        var reported = await h.ReadAsync(card.Id);
        Assert.Equal(CardStatus.Active, reported.Status);
        Assert.Equal(4, reported.RevokeSlaHours);
        Assert.True(CardStepRules.HasOpenUrgentReport(reported));

        var later = Ida077StepHarness.Now.AddHours(2);
        Assert.True((await h.Service(later).UrgentRevokeAsync(card.Id, null, revoker)).Success);
        var revoked = await h.ReadAsync(card.Id);
        Assert.Equal(CardStatus.Revoked, revoked.Status);
        Assert.Equal("سرقة البطاقة", revoked.RevocationReason);
        Assert.Equal(CardRevocationReasons.Urgent, revoked.RevocationReasonCode);
        Assert.Equal(Ida077StepHarness.Now.UtcDateTime, revoked.UrgentReportedAt);
        Assert.Equal(reporter, revoked.UrgentReportedBy);
        Assert.Equal(later.UtcDateTime, revoked.RevokedAt);
        Assert.Equal(revoker, revoked.RevokedBy);
        Assert.True(revoked.UrgentRevoke);
        Assert.False(CardStepRules.HasOpenUrgentReport(revoked));
        Assert.Equal(CardRevocationReasons.Urgent, Ida077StepHarness.Read<string>(Assert.Single(h.Revoked), "ReasonCode"));
    }

    [Fact]
    public async Task One_click_on_a_card_with_no_report_records_both_with_its_reason()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync(CardStatus.Lost);

        Assert.True((await h.Service().UrgentRevokeAsync(card.Id, "تبليغ أمني", Ida077StepHarness.Officer)).Success);

        var revoked = await h.ReadAsync(card.Id);
        Assert.Equal(CardStatus.Revoked, revoked.Status);
        Assert.Equal("تبليغ أمني", revoked.UrgentReportReason);
        Assert.Equal(revoked.UrgentReportedAt, revoked.RevokedAt);
        Assert.Single(h.Revoked);
    }

    [Fact]
    public void The_deadline_is_passed_after_its_exact_hour_not_at_it()
    {
        var reportedAt = Ida077StepHarness.Now.UtcDateTime;
        var card = new IssuedCard { Status = CardStatus.Active, UrgentReportedAt = reportedAt, RevokeSlaHours = 4, SerialNumber = "x" };

        Assert.False(CardStepRules.IsOverdue(card, reportedAt.AddHours(4)));
        Assert.True(CardStepRules.IsOverdue(card, reportedAt.AddHours(4).AddSeconds(1)));
        card.Status = CardStatus.Revoked;
        Assert.False(CardStepRules.IsOverdue(card, reportedAt.AddHours(10)));
        // An expired card's report is closed: nothing could revoke it any more.
        card.Status = CardStatus.Expired;
        Assert.False(CardStepRules.HasOpenUrgentReport(card));
        Assert.False(CardStepRules.IsOverdue(card, reportedAt.AddHours(10)));
        card.Status = CardStatus.Lost;
        Assert.True(CardStepRules.IsOverdue(card, reportedAt.AddHours(10)));
    }

    [Fact]
    public async Task The_expiry_pass_leaves_a_card_on_its_last_day_expires_it_the_day_after_and_only_once()
    {
        var h = new Ida077StepHarness();
        // 2027-03-10 09:00 UTC is 12:00 in Damascus.
        var lastDay = await h.CardAsync(expires: new DateOnly(2027, 3, 10));
        var past = await h.CardAsync(expires: new DateOnly(2027, 3, 9));
        var lost = await h.CardAsync(CardStatus.Lost, expires: new DateOnly(2027, 1, 1));

        Assert.Equal(1, await h.Service().ExpireDueAsync());
        Assert.Equal(CardStatus.Active, (await h.ReadAsync(lastDay.Id)).Status);
        Assert.Equal(CardStatus.Expired, (await h.ReadAsync(past.Id)).Status);
        Assert.Equal(CardStatus.Lost, (await h.ReadAsync(lost.Id)).Status);
        Assert.Equal(0, await h.Service().ExpireDueAsync());

        // Damascus's next day: 2027-03-10 21:30 UTC is already 2027-03-11 there.
        Assert.Equal(1, await h.Service(new DateTimeOffset(2027, 3, 10, 21, 30, 0, TimeSpan.Zero)).ExpireDueAsync());
        Assert.Equal(CardStatus.Expired, (await h.ReadAsync(lastDay.Id)).Status);
        Assert.Empty(h.Revoked);
    }

    [Fact]
    public async Task The_expiry_button_refuses_a_card_before_its_last_day_has_passed()
    {
        var h = new Ida077StepHarness();
        var card = await h.CardAsync(expires: new DateOnly(2027, 3, 10));

        Assert.Equal(CardStepRules.NotExpiredMessage, (await h.Service().ExpireAsync(card.Id)).Error);
        Assert.True((await h.Service(new DateTimeOffset(2027, 3, 11, 9, 0, 0, TimeSpan.Zero)).ExpireAsync(card.Id)).Success);
    }
}
