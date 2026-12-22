using HRManagement.MessageContracts.Events;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Policy;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Policy;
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

/// <summary>
/// PLAN-77 (P-4, P-5, P-6, P-10): the one issuing service at its boundaries — each refusal with its text, the expiry from the design and from the
/// default in Damascus's day, what the replaced card becomes by its state, and a second processing.
/// </summary>
public sealed class Ida077IssuanceServiceTests
{
    // 2026-12-31 22:30 UTC is 2027-01-01 01:30 in Damascus: the issue's day is Damascus's.
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly DamascusDay = new(2027, 1, 1);
    private static readonly Guid Officer = Guid.NewGuid();

    private sealed class Holders(CardHolderStanding standing) : ICardHolderStatusCheck
    {
        public int Calls { get; private set; }

        public Task<CardHolderStanding> CheckAsync(Guid employeeId, Guid? tenantId, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(standing);
        }
    }

    private sealed class Harness
    {
        public IDCardDbContext Db { get; } = new(new DbContextOptionsBuilder<IDCardDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public FakeCodeGenerationClient Codes { get; } = new();
        public FakePolicyEnforceClient Policy { get; } = new();
        public List<object> Issued { get; } = [];
        public Mock<IPublishEndpoint> Publish { get; } = new();
        public Holders Holders { get; set; } = new(CardHolderStanding.InService);

        public Harness()
        {
            Publish.Setup(p => p.Publish<ICardIssued>(It.IsAny<object>(), It.IsAny<IPipe<PublishContext<ICardIssued>>>(), It.IsAny<CancellationToken>()))
                .Callback<object, IPipe<PublishContext<ICardIssued>>, CancellationToken>((values, _, _) => Issued.Add(values))
                .Returns(Task.CompletedTask);
        }

        public CardIssuanceService Service(int defaultMonths = 60) =>
            new(Db, Codes, Holders, Policy, Publish.Object, new FixedTimeProvider(Now),
                Options.Create(new CardIssuanceOptions { DefaultValidityMonths = defaultMonths }), NullLogger<CardIssuanceService>.Instance);

        public async Task<CardDesign> DesignAsync(int validityDays)
        {
            var design = new CardDesign { Name = $"design-{validityDays}", ValidityDays = validityDays };
            Db.CardDesigns.Add(design);
            await Db.SaveChangesAsync();
            return design;
        }

        public async Task<CardRequest> RequestAsync(Guid employee, CardRequestStatus status = CardRequestStatus.Approved, bool linked = true,
            CardRequestPurpose purpose = CardRequestPurpose.New, Guid? replaces = null)
        {
            var request = new CardRequest
            {
                EmployeeId = employee,
                RequestDate = DamascusDay,
                Status = status,
                Purpose = purpose,
                ReplacesCardId = replaces,
                WorkflowInstanceId = linked ? Guid.NewGuid() : null,
                SubmissionNo = 1
            };
            Db.CardRequests.Add(request);
            await Db.SaveChangesAsync();
            return request;
        }

        public async Task<IssuedCard> CardAsync(Guid employee, Guid design, CardStatus status, string serial)
        {
            var card = new IssuedCard
            {
                EmployeeId = employee,
                CardDesignId = design,
                IssuedAt = Now.UtcDateTime.AddYears(-1),
                ExpiresAt = DamascusDay.AddYears(2),
                Status = status,
                SerialNumber = serial
            };
            Db.IssuedCards.Add(card);
            await Db.SaveChangesAsync();
            return card;
        }
    }

    [Fact]
    public async Task An_approved_linked_request_becomes_one_active_card_with_its_serial_its_design_expiry_the_checklist_and_one_message()
    {
        var h = new Harness();
        var design = await h.DesignAsync(1095);
        var employee = Guid.NewGuid();
        var request = await h.RequestAsync(employee);

        var result = await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer);

        Assert.True(result.Success, result.Error);
        var card = await h.Db.IssuedCards.AsNoTracking().SingleAsync();
        Assert.Equal(result.CardId, card.Id);
        Assert.Equal(CardStatus.Active, card.Status);
        Assert.Equal(employee, card.EmployeeId);
        Assert.Equal(design.Id, card.CardDesignId);
        Assert.StartsWith("TEST-", card.SerialNumber, StringComparison.Ordinal);
        Assert.Equal(CodeEntityKind.IdCardSerial, Assert.Single(h.Codes.Requests).EntityKind);
        Assert.Equal(DamascusDay.AddDays(1095), card.ExpiresAt);
        Assert.Equal(Now.UtcDateTime, card.IssuedAt);

        var processed = await h.Db.CardRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);
        Assert.Equal(CardRequestStatus.Processed, processed.Status);
        Assert.Equal(card.Id, processed.IssuedCardId);

        // The request had no checklist rows (made before this plan): they are made, and Designed and Issued marked with their proof.
        var rows = await h.Db.CardChecklists.AsNoTracking().Where(c => c.CorrelationId == request.Id).ToListAsync();
        Assert.Equal(Enum.GetValues<CardChecklistStep>().Length, rows.Count);
        Assert.Equal($"design:{design.Id:D}", rows.Single(r => r.Step == CardChecklistStep.Designed).EvidenceRef);
        Assert.Equal($"card:{card.SerialNumber}", rows.Single(r => r.Step == CardChecklistStep.Issued).EvidenceRef);
        Assert.Equal(Officer, rows.Single(r => r.Step == CardChecklistStep.Issued).CompletedBy);
        Assert.False(rows.Single(r => r.Step == CardChecklistStep.Printed).IsCompleted);

        var message = Assert.Single(h.Issued);
        Assert.Equal(card.Id, Read<Guid>(message, "IssuedCardId"));
        Assert.Equal(card.SerialNumber, Read<string>(message, "SerialNumber"));
        Assert.Equal(employee, Read<Guid>(message, "EmployeeId"));
    }

    [Fact]
    public async Task A_design_with_no_days_gives_the_default_months_from_Damascus_day()
    {
        var h = new Harness();
        var design = await h.DesignAsync(0);
        var request = await h.RequestAsync(Guid.NewGuid());

        Assert.True((await h.Service(defaultMonths: 60).IssueFromRequestAsync(request.Id, design.Id, Officer)).Success);

        Assert.Equal(new DateOnly(2032, 1, 1), (await h.Db.IssuedCards.AsNoTracking().SingleAsync()).ExpiresAt);
    }

    [Fact]
    public async Task A_second_processing_is_refused_by_its_text_and_leaves_one_card_and_one_message()
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var request = await h.RequestAsync(Guid.NewGuid());
        var service = h.Service();

        Assert.True((await service.IssueFromRequestAsync(request.Id, design.Id, Officer)).Success);
        var again = await service.IssueFromRequestAsync(request.Id, design.Id, Officer);

        Assert.False(again.Success);
        Assert.Equal(CardIssuanceRules.AlreadyProcessedMessage, again.Error);
        Assert.Equal(1, await h.Db.IssuedCards.CountAsync());
        Assert.Single(h.Issued);
    }

    public static TheoryData<CardRequestStatus, bool, string> NotProcessable() => new()
    {
        { CardRequestStatus.Pending, true, CardIssuanceRules.NotApprovedMessage },
        { CardRequestStatus.PendingApproval, true, CardIssuanceRules.NotApprovedMessage },
        { CardRequestStatus.Rejected, true, CardIssuanceRules.NotApprovedMessage },
        // Approved but not linked to its approval (PLAN-46).
        { CardRequestStatus.Approved, false, CardIssuanceRules.NotApprovedMessage },
        { CardRequestStatus.Processed, true, CardIssuanceRules.AlreadyProcessedMessage },
    };

    [Theory]
    [MemberData(nameof(NotProcessable))]
    public async Task A_request_that_is_not_approved_and_linked_is_refused_by_name_and_nothing_is_written(CardRequestStatus status, bool linked, string message)
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var request = await h.RequestAsync(Guid.NewGuid(), status, linked);

        var result = await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer);

        Assert.Equal(message, result.Error);
        await AssertNothingIssuedAsync(h);
    }

    [Fact]
    public async Task A_cancelled_request_is_refused_by_a_message()
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var request = await h.RequestAsync(Guid.NewGuid());
        CardRequestRules.SoftCancel(request, "لم يعد مطلوباً");
        await h.Db.SaveChangesAsync();

        Assert.Equal(CardIssuanceRules.CancelledMessage, (await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer)).Error);
        await AssertNothingIssuedAsync(h);
    }

    [Fact]
    public async Task No_design_and_an_unknown_design_are_refused_never_the_first_design()
    {
        var h = new Harness();
        await h.DesignAsync(365);
        var request = await h.RequestAsync(Guid.NewGuid());

        Assert.Equal(CardIssuanceRules.NoDesignMessage, (await h.Service().IssueFromRequestAsync(request.Id, null, Officer)).Error);
        Assert.Equal(CardIssuanceRules.UnknownDesignMessage, (await h.Service().IssueFromRequestAsync(request.Id, Guid.NewGuid(), Officer)).Error);
        await AssertNothingIssuedAsync(h);
    }

    [Theory]
    [InlineData(CardHolderStanding.NotInService, CardHolderRules.NotInServiceMessage)]
    [InlineData(CardHolderStanding.CannotRead, CardHolderRules.CannotReadMessage)]
    public async Task An_employee_HR_Core_does_not_say_is_in_service_gets_no_card(CardHolderStanding standing, string message)
    {
        var h = new Harness { Holders = new Holders(standing) };
        var design = await h.DesignAsync(365);
        var request = await h.RequestAsync(Guid.NewGuid());

        Assert.Equal(message, (await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer)).Error);
        Assert.Equal(1, h.Holders.Calls);
        Assert.Empty(h.Codes.Requests);
        await AssertNothingIssuedAsync(h);
    }

    [Fact]
    public async Task A_new_request_for_an_employee_who_holds_an_active_card_is_refused()
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var employee = Guid.NewGuid();
        await h.CardAsync(employee, design.Id, CardStatus.Active, "IDC-OLD-1");
        var request = await h.RequestAsync(employee);

        Assert.Equal(CardIssuanceRules.HoldsActiveCardMessage, (await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer)).Error);
        Assert.Equal(1, await h.Db.IssuedCards.CountAsync());
        Assert.Empty(h.Issued);
    }

    [Fact]
    public async Task A_lost_card_is_not_an_active_one_so_a_new_request_is_issued()
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var employee = Guid.NewGuid();
        await h.CardAsync(employee, design.Id, CardStatus.Lost, "IDC-LOST-1");
        var request = await h.RequestAsync(employee);

        Assert.True((await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer)).Success);
        Assert.Equal(1, await h.Db.IssuedCards.CountAsync(c => c.Status == CardStatus.Active));
    }

    [Theory]
    [InlineData(CardStatus.Active, CardStatus.Revoked)]
    [InlineData(CardStatus.Lost, CardStatus.Revoked)]
    [InlineData(CardStatus.Expired, CardStatus.Expired)]
    public async Task A_replacement_revokes_an_active_or_a_lost_original_and_leaves_an_expired_one(CardStatus before, CardStatus after)
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var employee = Guid.NewGuid();
        var old = await h.CardAsync(employee, design.Id, before, "IDC-OLD-2");
        var request = await h.RequestAsync(employee, purpose: CardRequestPurpose.Replacement, replaces: old.Id);

        var result = await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer);

        Assert.True(result.Success, result.Error);
        var original = await h.Db.IssuedCards.AsNoTracking().SingleAsync(c => c.Id == old.Id);
        var substitute = await h.Db.IssuedCards.AsNoTracking().SingleAsync(c => c.Id == result.CardId);
        Assert.Equal(after, original.Status);
        Assert.Equal(CardStatus.Active, substitute.Status);
        Assert.Equal(old.Id, substitute.ReplacesCardId);
        if (after == CardStatus.Revoked)
        {
            Assert.Equal(CardRevocationReasons.Replaced, original.RevocationReasonCode);
            Assert.Equal($"استُبدلت ببطاقة {substitute.SerialNumber}", original.RevocationReason);
            Assert.Equal(Officer, original.RevokedBy);
            Assert.Equal(Now.UtcDateTime, original.RevokedAt);
        }
        else
        {
            Assert.Null(original.RevocationReasonCode);
            Assert.Null(original.RevokedAt);
        }
    }

    [Fact]
    public async Task A_replacement_of_another_employees_card_is_refused()
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var old = await h.CardAsync(Guid.NewGuid(), design.Id, CardStatus.Lost, "IDC-OTHER-1");
        var request = await h.RequestAsync(Guid.NewGuid(), purpose: CardRequestPurpose.Replacement, replaces: old.Id);

        Assert.Equal(CardIssuanceRules.ReplacedCardMismatchMessage, (await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer)).Error);
        Assert.Equal(CardStatus.Lost, (await h.Db.IssuedCards.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task A_replacement_while_another_active_card_exists_is_refused()
    {
        var h = new Harness();
        var design = await h.DesignAsync(365);
        var employee = Guid.NewGuid();
        var lost = await h.CardAsync(employee, design.Id, CardStatus.Lost, "IDC-LOST-2");
        await h.CardAsync(employee, design.Id, CardStatus.Active, "IDC-ACTIVE-2");
        var request = await h.RequestAsync(employee, purpose: CardRequestPurpose.Replacement, replaces: lost.Id);

        Assert.Equal(CardIssuanceRules.HoldsActiveCardMessage, (await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer)).Error);
        Assert.Equal(CardStatus.Lost, (await h.Db.IssuedCards.AsNoTracking().SingleAsync(c => c.Id == lost.Id)).Status);
    }

    [Fact]
    public async Task The_code_service_silent_is_refused_and_nothing_is_written()
    {
        var h = new Harness();
        h.Codes.GenerateHandler = _ => new CodeGenerationResult { Code = "" };
        var design = await h.DesignAsync(365);
        var request = await h.RequestAsync(Guid.NewGuid());

        var result = await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer);

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        await AssertNothingIssuedAsync(h);
    }

    [Fact]
    public async Task A_policy_denial_is_refused_with_its_reason()
    {
        var h = new Harness();
        h.Policy.EnforceHandler = _ => new PolicyEnforceResponse
        {
            Allowed = false,
            Decision = new PolicyDecision { Allowed = false, DenyReason = "مرفوض بالسياسة" }
        };
        var design = await h.DesignAsync(365);
        var request = await h.RequestAsync(Guid.NewGuid());

        Assert.Equal("مرفوض بالسياسة", (await h.Service().IssueFromRequestAsync(request.Id, design.Id, Officer)).Error);
        await AssertNothingIssuedAsync(h);
    }

    [Theory]
    [InlineData(EmploymentStatus.Active, true)]
    [InlineData(EmploymentStatus.OnLeave, true)]
    [InlineData(EmploymentStatus.Seconded, true)]
    [InlineData(EmploymentStatus.PendingActivation, true)]
    [InlineData(EmploymentStatus.Suspended, false)]
    [InlineData(EmploymentStatus.Terminated, false)]
    [InlineData(EmploymentStatus.Retired, false)]
    [InlineData(EmploymentStatus.Resigned, false)]
    [InlineData(EmploymentStatus.Deceased, false)]
    [InlineData(EmploymentStatus.Merged, false)]
    [InlineData(EmploymentStatus.Anonymized, false)]
    public void In_service_for_a_card_by_every_status(EmploymentStatus status, bool inService)
    {
        Assert.Equal(inService, CardHolderRules.IsInService(status));
        Assert.Equal(inService ? CardHolderStanding.InService : CardHolderStanding.NotInService, CardHolderRules.Decide(status.ToString()));
    }

    [Fact]
    public void Every_status_is_named_by_the_rule()
    {
        // A status added later must be decided here, not passed by default.
        Assert.Equal(11, Enum.GetValues<EmploymentStatus>().Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("active")]
    [InlineData("Unknown")]
    public void A_status_IDCard_cannot_read_is_refused(string? status) =>
        Assert.Equal(CardHolderStanding.CannotRead, CardHolderRules.Decide(status));

    [Theory]
    [InlineData(365, "2027-01-01", "2028-01-01")]
    [InlineData(0, "2027-01-31", "2032-01-31")]
    [InlineData(-5, "2024-02-29", "2029-02-28")]
    public void The_expiry_is_the_issue_day_plus_the_design_days_or_the_default_months(int days, string issue, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            CardIssuanceRules.ExpiryFor(DateOnly.Parse(issue, System.Globalization.CultureInfo.InvariantCulture), days, 60));

    private static async Task AssertNothingIssuedAsync(Harness h)
    {
        Assert.Equal(0, await h.Db.IssuedCards.CountAsync());
        Assert.Empty(h.Issued);
        Assert.False(await h.Db.CardRequests.AnyAsync(r => r.IssuedCardId != null));
    }

    private static T Read<T>(object message, string name) =>
        (T)message.GetType().GetProperty(name)!.GetValue(message)!;
}
