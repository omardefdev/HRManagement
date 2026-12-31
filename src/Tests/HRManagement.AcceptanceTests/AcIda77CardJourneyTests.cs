using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using MassTransit;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-77: the card's journey through the pages a person uses, as the card office and the hire's people use them. Every step is posted through
/// the form its page renders (a missing button fails the scenario); every employee, request and card is the scenario's own.
/// </summary>
internal static class CardJourney
{
    public const string Ac = "AC-IDA-77";
    public const string Officer = "a-idcard";
    public const string Approver = "a-idcard-2";
    public const string Central = "central-a";
    public const string HireMaker = "a-contracts-maker";
    public const string ManagementApprover = "a-management-approver";

    // IDCard.Domain.Enums.CardStatus.
    public const int Active = 0;
    public const int Lost = 1;
    public const int Revoked = 3;

    public static readonly TimeSpan Window = TimeSpan.FromSeconds(240);
    private static readonly Guid TenantA = AcceptanceSeedIds.AgencyAId;

    public static string RequestPage(Guid request) => CrossServiceJourney.CardPage(request);

    public static string CardPage(Guid card) => $"ui/idcard/IssuedCards/Details/{card:D}";

    public static Task<string> Id(string sql) => CustodyJourney.ScalarAsync("idcard_db", sql);

    public static Task<long> IdCount(string sql) => CustodyJourney.CountAsync("idcard_db", sql);

    /// <summary>
    /// An employee hired by HR.Core's form (central-a): Active, and his <c>IEmployeeCreated</c> opens his automatic card draft. Answers his id.
    /// </summary>
    public static async Task<Guid> HireByFormAsync(EvidenceRecorder? recorder, string tag)
    {
        var suffix = string.Concat(Guid.NewGuid().ToString("N")[..8].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        using var central = await AcS2s42TrustBoundaryTests.UiClientAsync(Central);
        var (opened, page) = await CustodyJourney.OpenAsync(central, "ui/hr-core/Employees/Create");
        Assert.True(opened == HttpStatusCode.OK, $"GET Employees/Create as {Central}: {(int)opened}");
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = AcMsg40AtomicPublishingTests.RequireAntiforgeryToken(page),
            ["NationalId"] = "97" + string.Concat(Enumerable.Range(0, 9).Select(_ => RandomNumberGenerator.GetInt32(0, 10).ToString(CultureInfo.InvariantCulture))),
            ["FirstName"] = "بطاقة",
            ["MiddleName"] = "اختبار",
            ["LastName"] = $"هوية-{suffix}",
            ["BirthDate"] = "1990-03-15",
            ["Gender"] = "Male",
            ["MaritalStatus"] = "Single",
            ["PrimaryOrgUnitId"] = AcceptanceSeedIds.HqOrgUnitId.ToString("D"),
            ["HireDate"] = DateTime.UtcNow.AddYears(-2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["LegalRegimeId"] = "law50"
        };
        using var posted = await central.PostAsync("ui/hr-core/Employees/Create", new FormUrlEncodedContent(fields));
        recorder?.CaptureHttp($"hire-{tag}-{Central}", "POST", "/ui/hr-core/Employees/Create", (int)posted.StatusCode);
        var id = Regex.Match(posted.Headers.Location?.OriginalString ?? "", @"/Employees/Details/([0-9a-fA-F-]{36})");
        Assert.True(id.Success, $"Employees/Create did not redirect to the new employee: {(int)posted.StatusCode}");
        return Guid.Parse(id.Groups[1].Value);
    }

    /// <summary>The draft the bus opened for a new employee (no requester), within the window; answers it.</summary>
    public static async Task<Guid> AutomaticDraftAsync(Guid employee)
    {
        var deadline = DateTime.UtcNow + Window;
        while (true)
        {
            var id = await Id(
                $"SELECT coalesce((SELECT \"Id\"::text FROM \"CardRequests\" WHERE \"EmployeeId\"='{employee:D}' AND \"RequestedBy\" IS NULL " +
                "AND \"Status\"=0 AND NOT \"IsCancelled\" ORDER BY \"CreatedAt\" LIMIT 1), 'none');");
            if (Guid.TryParse(id, out var request))
                return request;
            Assert.True(DateTime.UtcNow < deadline, $"No automatic card draft for {employee:D} within {Window.TotalSeconds:0} s.");
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }

    public static Task<long> ChecklistRowsAsync(Guid request) =>
        IdCount($"SELECT count(*) FROM \"CardChecklists\" WHERE \"CorrelationId\"='{request:D}';");

    public static Task<long> StepDoneAsync(Guid request, int step) =>
        IdCount($"SELECT count(*) FROM \"CardChecklists\" WHERE \"CorrelationId\"='{request:D}' AND \"Step\"={step} AND \"IsCompleted\";");

    /// <summary>An agency A design that sets its validity in days: the card office's explicit choice; answers it and its days.</summary>
    public static async Task<(Guid Design, int Days)> DesignAsync()
    {
        var row = (await Id(
            $"SELECT coalesce((SELECT \"Id\"::text || '|' || \"ValidityDays\" FROM \"CardDesigns\" WHERE \"TenantId\"='{TenantA:D}' AND \"ValidityDays\" > 0 " +
            "ORDER BY \"ValidityDays\" DESC, \"Id\" LIMIT 1), 'none');")).Split('|');
        Assert.True(row.Length == 2 && Guid.TryParse(row[0], out _), "No card design of agency A sets its validity in days.");
        return (Guid.Parse(row[0]), int.Parse(row[1], CultureInfo.InvariantCulture));
    }

    /// <summary>a-idcard submits the request on its page; a-idcard-2 approves it from the inbox; within the window it is Approved.</summary>
    public static async Task<Guid> ApproveAsync(Guid request, EvidenceRecorder recorder)
    {
        using var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(Officer);
        var submitted = await CustodyJourney.PostFormAsync(officer, RequestPage(request), "Submit");
        var instance = await CrossServiceJourney.CardInstanceAsync(request);
        Assert.True(instance != Guid.Empty, $"The card request {request:D} has no instance: {AcS2s42TrustBoundaryTests.Alerts(submitted)}");
        await CustodyJourney.ApproveFromInboxAsync(Approver, instance, recorder);
        Assert.Equal(CrossServiceJourney.CardApproved,
            await CustodyJourney.PollAsync(() => CrossServiceJourney.CardStatusAsync(request), CrossServiceJourney.CardApproved, Window));
        return instance;
    }

    /// <summary>a-idcard processes the request on its page with the design chosen there; answers the card (Guid.Empty if none) and the page.</summary>
    public static async Task<(Guid Card, string Page)> ProcessAsync(Guid request, Guid design)
    {
        using var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(Officer);
        var page = await CustodyJourney.PostFormAsync(officer, RequestPage(request), "ProcessRequest",
            new Dictionary<string, string> { ["cardDesignId"] = design.ToString("D") });
        var card = await Id($"SELECT coalesce((SELECT \"IssuedCardId\"::text FROM \"CardRequests\" WHERE \"Id\"='{request:D}'), 'none');");
        return (Guid.TryParse(card, out var id) ? id : Guid.Empty, page);
    }

    /// <summary>A card of the scenario's own: an employee hired by HR.Core's form, his automatic draft approved and processed.</summary>
    public static async Task<(Guid Employee, Guid Request, Guid Card)> OwnCardAsync(EvidenceRecorder recorder, string tag)
    {
        var employee = await HireByFormAsync(recorder, tag);
        var request = await AutomaticDraftAsync(employee);
        await ApproveAsync(request, recorder);
        var (design, _) = await DesignAsync();
        var (card, page) = await ProcessAsync(request, design);
        Assert.True(card != Guid.Empty, $"No card for {tag}: {AcS2s42TrustBoundaryTests.Alerts(page)}");
        return (employee, request, card);
    }

    public static Task<string> CardField(Guid card, string expression) =>
        Id($"SELECT coalesce((SELECT ({expression})::text FROM \"IssuedCards\" WHERE \"Id\"='{card:D}'), 'none');");

    public static async Task<long> StatusAsync(Guid card) =>
        long.Parse(await CardField(card, "\"Status\""), CultureInfo.InvariantCulture);

    /// <summary>Posts the form the card's page renders for <paramref name="action"/> as <paramref name="persona"/>; answers the page after.</summary>
    public static async Task<string> PostOnCardAsync(string persona, Guid card, string action, IReadOnlyDictionary<string, string>? fields = null)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.PostFormAsync(http, CardPage(card), action, fields);
    }

    public static async Task<bool> CardRendersAsync(string persona, Guid card, string action)
    {
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(persona);
        return await CustodyJourney.HasFormAsync(http, CardPage(card), action);
    }
}

/// <summary>
/// A temporary endpoint on the stack's bus that counts each <c>ICardIssued</c> and <c>ICardRevoked</c> by card: started before the action, read
/// after the message arrived and a settling pause, so «exactly one» is what the bus carried.
/// </summary>
internal sealed class CardBusTap : IAsyncDisposable
{
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(15);
    private readonly ConcurrentBag<(string Type, Guid Card, string Reason)> _seen = [];
    private IBusControl? _bus;
    private IServiceProvider? _provider;

    public static async Task<CardBusTap> StartAsync()
    {
        var tap = new CardBusTap();
        (tap._bus, tap._provider) = await AcceptanceMessagingHelper.ConnectBusAsync();
        var handle = tap._bus.ConnectReceiveEndpoint(new TemporaryEndpointDefinition(), null, e =>
        {
            e.Handler<ICardIssued>(ctx =>
            {
                tap._seen.Add(("issued", ctx.Message.IssuedCardId, ""));
                return Task.CompletedTask;
            });
            e.Handler<ICardRevoked>(ctx =>
            {
                tap._seen.Add(("revoked", ctx.Message.IssuedCardId, ctx.Message.ReasonCode));
                return Task.CompletedTask;
            });
        });
        await handle.Ready;
        return tap;
    }

    /// <summary>How many messages of <paramref name="type"/> («issued», «revoked») the bus carried for <paramref name="card"/>.</summary>
    public async Task<int> CountAsync(string type, Guid card, TimeSpan window)
    {
        var deadline = DateTime.UtcNow + window;
        while (!_seen.Any(m => m.Type == type && m.Card == card) && DateTime.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromSeconds(2));
        await Task.Delay(Settle);
        return _seen.Count(m => m.Type == type && m.Card == card);
    }

    public string? ReasonOf(Guid card) => _seen.FirstOrDefault(m => m.Type == "revoked" && m.Card == card).Reason;

    public async ValueTask DisposeAsync()
    {
        if (_bus is not null)
            await _bus.StopAsync();
        if (_provider is IAsyncDisposable disposable)
            await disposable.DisposeAsync();
    }
}

/// <summary>
/// AC-IDA-77 (PLAN-77, G-IDA-03, G-IDA-04, G-IDA-11) on the production-like stack, the applications on their roles under forced RLS: a card is
/// issued in one way only — from its approved request, with the design the card office chose — and its issue publishes <c>ICardIssued</c>, so
/// the hire's identity item completes; every step of the card is a button of its page (delivery with a receipt, loss, replacement, revocation
/// with a reason and <c>ICardRevoked</c>, the urgent report and its deadline); a request is cancelled with its reason; a hire whose agency
/// issues no card is completed by a management approver; no card for an employee who is not in service. Every scenario makes its own
/// employees (by HR.Core's form, or by the recruitment path AC-HCM-29 hires by, up to the hire itself), requests and cards; time passes only
/// by the indexed fixture AC-IDA-77-report-aged on the class's own card.
/// </summary>
[Trait("Plan", "77")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcIda77CardJourneyTests
{
    private const string Ac = CardJourney.Ac;

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    private static Task<string> Contracts(string sql) => CustodyJourney.ScalarAsync("hr_contracts_db", sql);

    private static Task<long> IdentityItemDoneAsync(Guid transaction) =>
        CustodyJourney.CountAsync("hr_contracts_db",
            $"SELECT count(*) FROM \"HireChecklists\" WHERE \"ServiceTransactionId\"='{transaction:D}' AND \"Step\"='IdentityIssued' AND \"IsCompleted\";");

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac77a_The_issue_from_the_approved_request_publishes_its_message_and_completes_the_hires_identity_item()
    {
        var s = await StartAsync("77a", "A hire; its automatic draft submitted, approved and processed with a chosen design; the hire's identity item",
            CardJourney.Officer, CardJourney.Approver, CardJourney.Central);

        var (employee, transaction) = await AcHcm29HireContractTests.HireUpToTheAppointmentAsync("ida77a");
        var request = await CardJourney.AutomaticDraftAsync(employee);
        var rows = await CardJourney.ChecklistRowsAsync(request);
        Assert.Equal(6, rows);
        Assert.Equal(0, await IdentityItemDoneAsync(transaction));
        await CardJourney.ApproveAsync(request, s.Recorder);
        var (design, days) = await CardJourney.DesignAsync();

        await using var tap = await CardBusTap.StartAsync();
        var (card, page) = await CardJourney.ProcessAsync(request, design);
        Assert.True(card != Guid.Empty, $"No card: {AcS2s42TrustBoundaryTests.Alerts(page)}");
        Assert.Equal(CardJourney.Active, await CardJourney.StatusAsync(card));
        var serial = await CardJourney.CardField(card, "\"SerialNumber\"");
        Assert.Equal(1, await CustodyJourney.CountAsync("hr_core_db",
            $"SELECT count(*) FROM \"CodeIssuances\" WHERE \"Code\"='{serial.Replace("'", "''", StringComparison.Ordinal)}' AND \"EntityKind\"='IdCardSerial';"));
        var validity = await CardJourney.CardField(card, "\"ExpiresAt\" - (\"IssuedAt\" AT TIME ZONE 'Asia/Damascus')::date");
        Assert.Equal(days.ToString(CultureInfo.InvariantCulture), validity);
        Assert.Equal(design.ToString("D"), await CardJourney.CardField(card, "\"CardDesignId\""));
        Assert.Equal(1, await CardJourney.StepDoneAsync(request, 1));
        Assert.Equal(1, await CardJourney.StepDoneAsync(request, 2));
        var issued = await tap.CountAsync("issued", card, TimeSpan.FromSeconds(60));
        Assert.Equal(1, issued);
        Assert.Equal(1, await CustodyJourney.PollAsync(() => IdentityItemDoneAsync(transaction), 1, TimeSpan.FromSeconds(60)));
        var evidence = await Contracts(
            $"SELECT coalesce((SELECT \"EvidenceRef\" FROM \"HireChecklists\" WHERE \"ServiceTransactionId\"='{transaction:D}' AND \"Step\"='IdentityIssued'), 'none');");
        Assert.Equal($"card:{serial}", evidence);

        // Negative: processing the same request again is refused by its text; still one card and one message.
        using (var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(CardJourney.Officer))
        {
            Assert.False(await CustodyJourney.HasFormAsync(officer, CardJourney.RequestPage(request), "ProcessRequest"));
            var (status, again) = await CustodyJourney.PostWithoutFormAsync(officer, CardJourney.RequestPage(request),
                $"ui/idcard/CardRequests/ProcessRequest/{request:D}");
            s.Recorder.CaptureHttp("process-again-negative", "POST", $"/ui/idcard/CardRequests/ProcessRequest/{request:D}", (int)status);
            Assert.Contains("عولج هذا الطلب وصدرت بطاقته سابقاً", again, StringComparison.Ordinal);
        }

        var cards = await CardJourney.IdCount($"SELECT count(*) FROM \"IssuedCards\" WHERE \"EmployeeId\"='{employee:D}';");
        Assert.Equal(1, cards);
        Assert.Equal(1, await tap.CountAsync("issued", card, TimeSpan.Zero));

        s.Checks(new { employee, transaction, request, checklistRows = rows, card, serial, design, validityDays = validity, issuedMessages = issued, identityEvidence = evidence, cards });
        s.Steps("""
            1. A hire through the recruitment path AC-HCM-29 hires by, up to the hire: the employee and his open appointment record with its
               identity item open (psql). Within 240 s IDCard holds his automatic draft with its six checklist rows (psql).
            2. a-idcard submits it on its page, a-idcard-2 approves it from the inbox, a-idcard processes it with a design chosen on the page:
               an active card whose serial has its CodeIssuances row (IdCardSerial), its expiry the issue's day in Damascus plus the design's
               days, the checklist's Designed and Issued marked (psql).
            3. Exactly one ICardIssued on the bus (a temporary endpoint); within 60 s the hire's IdentityIssued is complete, its evidence the
               card's serial (psql).
            4. Negative: the request's page renders no ProcessRequest form; posting it is refused («عولج هذا الطلب وصدرت بطاقته سابقاً»); still
               one card and one message.
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac77b_A_printed_card_is_delivered_only_with_a_receipt_and_both_steps_are_marked()
    {
        var s = await StartAsync("77b", "A card of its own printed; the delivery form with no receipt, then with a receipt's text", CardJourney.Officer);
        var (employee, request, card) = await CardJourney.OwnCardAsync(s.Recorder, "77b");

        await CardJourney.PostOnCardAsync(CardJourney.Officer, card, "MarkPrinted");
        Assert.Equal("true", await CardJourney.Id(
            $"SELECT coalesce((SELECT (d.\"PrintedAt\" IS NOT NULL)::text FROM \"IssuedCards\" c JOIN \"CardDeliveryRecords\" d ON d.\"Id\"=c.\"DeliveryRecordId\" WHERE c.\"Id\"='{card:D}'), 'none');"));
        Assert.False(await CardJourney.CardRendersAsync(CardJourney.Officer, card, "MarkPrinted"));

        // Negative first: no receipt.
        var refused = await CardJourney.PostOnCardAsync(CardJourney.Officer, card, "MarkDelivered", new Dictionary<string, string> { ["byProxy"] = "false" });
        Assert.Contains("إثبات التسليم مطلوب", refused, StringComparison.Ordinal);
        const string delivered = "(SELECT d.\"DeliveredAt\" IS NOT NULL FROM \"CardDeliveryRecords\" d WHERE d.\"Id\"=\"DeliveryRecordId\")";
        Assert.Equal("false", await CardJourney.CardField(card, delivered));
        Assert.Equal(0, await CardJourney.StepDoneAsync(request, 4));

        var receipt = $"إيصال استلام {request.ToString("N")[..6]}";
        await CardJourney.PostOnCardAsync(CardJourney.Officer, card, "MarkDelivered",
            new Dictionary<string, string> { ["byProxy"] = "false", ["signatureOrReceipt"] = receipt });
        var record = await CardJourney.Id(
            "SELECT coalesce((SELECT d.\"DeliveredTo\"::text || '|' || d.\"SignatureOrReceipt\" || '|' || (d.\"DeliveredAt\" IS NOT NULL)::text || '|' || d.\"ReceivedByProxy\"::text " +
            $"FROM \"IssuedCards\" c JOIN \"CardDeliveryRecords\" d ON d.\"Id\"=c.\"DeliveryRecordId\" WHERE c.\"Id\"='{card:D}'), 'none');");
        Assert.Equal($"{employee:D}|{receipt}|true|false", record);
        Assert.Equal(1, await CardJourney.StepDoneAsync(request, 3));
        Assert.Equal(1, await CardJourney.StepDoneAsync(request, 4));
        Assert.False(await CardJourney.CardRendersAsync(CardJourney.Officer, card, "MarkDelivered"));

        s.Checks(new { employee, request, card, delivery = record, printedStep = 1, deliveredStep = 1 });
        s.Steps("""
            1. a-idcard's own card (an employee by HR.Core's form, his automatic draft approved by a-idcard-2 and processed); «طباعة» posted from
               the card's page: printed, the button gone (psql).
            2. Negative: the delivery form posted with no receipt → «إثبات التسليم مطلوب», nothing delivered, the Delivered step open (psql).
            3. The delivery form with a receipt's text: the holder, the time and the receipt on the card; Printed and Delivered marked (psql).
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac77c_A_lost_card_is_replaced_by_an_approved_request_and_revoked_with_one_message()
    {
        var s = await StartAsync("77c", "A card reported lost with a reason; its replacement requested, approved and processed", CardJourney.Officer, CardJourney.Approver);
        var (employee, _, card) = await CardJourney.OwnCardAsync(s.Recorder, "77c");

        await CardJourney.PostOnCardAsync(CardJourney.Officer, card, "MarkLost", new Dictionary<string, string> { ["reason"] = "فُقدت أثناء مهمة رسمية" });
        Assert.Equal(CardJourney.Lost, await CardJourney.StatusAsync(card));
        Assert.Equal("فُقدت أثناء مهمة رسمية", await CardJourney.CardField(card, "\"LostReason\""));

        await CardJourney.PostOnCardAsync(CardJourney.Officer, card, "Renew");
        var replacement = Guid.Parse(await CardJourney.Id(
            $"SELECT coalesce((SELECT \"Id\"::text FROM \"CardRequests\" WHERE \"ReplacesCardId\"='{card:D}' AND \"Purpose\"=1 AND \"Status\"=0), 'none');"));
        Assert.Equal(6, await CardJourney.ChecklistRowsAsync(replacement));
        Assert.Equal(CardJourney.Lost, await CardJourney.StatusAsync(card));
        await CardJourney.ApproveAsync(replacement, s.Recorder);
        var (design, _) = await CardJourney.DesignAsync();

        await using var tap = await CardBusTap.StartAsync();
        var (substitute, page) = await CardJourney.ProcessAsync(replacement, design);
        Assert.True(substitute != Guid.Empty, $"No substitute: {AcS2s42TrustBoundaryTests.Alerts(page)}");
        Assert.Equal(CardJourney.Active, await CardJourney.StatusAsync(substitute));
        Assert.Equal(card.ToString("D"), await CardJourney.CardField(substitute, "\"ReplacesCardId\""));
        Assert.Equal(CardJourney.Revoked, await CardJourney.StatusAsync(card));
        var serial = await CardJourney.CardField(substitute, "\"SerialNumber\"");
        Assert.Equal($"استُبدلت ببطاقة {serial}", await CardJourney.CardField(card, "\"RevocationReason\""));
        var revokedMessages = await tap.CountAsync("revoked", card, TimeSpan.FromSeconds(60));
        Assert.Equal(1, revokedMessages);
        Assert.Equal("replaced", tap.ReasonOf(card));

        // Negative: the old card renders no Renew, and posting it is refused; a new request for him is refused at its submission.
        Assert.False(await CardJourney.CardRendersAsync(CardJourney.Officer, card, "Renew"));
        using (var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(CardJourney.Officer))
        {
            var (status, renewed) = await CustodyJourney.PostWithoutFormAsync(officer, CardJourney.CardPage(card), $"ui/idcard/IssuedCards/Renew/{card:D}");
            s.Recorder.CaptureHttp("renew-again-negative", "POST", $"/ui/idcard/IssuedCards/Renew/{card:D}", (int)status);
            Assert.Contains("لا يُطلب بديل لبطاقة في حالتها الحالية", renewed, StringComparison.Ordinal);
            var draft = await CrossServiceJourney.CardDraftAsync(officer, employee);
            var submitted = await CustodyJourney.PostFormAsync(officer, CardJourney.RequestPage(draft), "Submit");
            Assert.Contains("للموظف بطاقة نشطة؛ اطلب بديلة لها من صفحتها", submitted, StringComparison.Ordinal);
            Assert.Equal(CrossServiceJourney.CardDraft, await CrossServiceJourney.CardStatusAsync(draft));
            // The class leaves no open request behind: the refused draft is cancelled with its reason.
            await CustodyJourney.PostFormAsync(officer, CardJourney.RequestPage(draft), "Cancel",
                new Dictionary<string, string> { ["reason"] = "طلب مرفوض لوجود بطاقة نشطة" });
        }

        Assert.Equal(1, await CardJourney.IdCount($"SELECT count(*) FROM \"CardRequests\" WHERE \"ReplacesCardId\"='{card:D}';"));
        Assert.Equal(1, await CardJourney.IdCount($"SELECT count(*) FROM \"IssuedCards\" WHERE \"EmployeeId\"='{employee:D}' AND \"Status\"=0;"));

        s.Checks(new { employee, card, replacement, substitute, serial, revokedMessages, reason = tap.ReasonOf(card) });
        s.Steps("""
            1. a-idcard's own card reported lost from its page with a reason: Lost, with the reason (psql).
            2. «طلب بطاقة بديلة» on the lost card: a replacement draft with its six checklist rows; the card stays Lost (psql).
            3. a-idcard-2 approves it from the inbox; a-idcard processes it with a chosen design: a new active card that names the old one; the
               old one Revoked with «استُبدلت ببطاقة <serial>»; exactly one ICardRevoked on the bus, its reason the code «replaced».
            4. Negative: the old card renders no Renew and posting it is refused; a new request for the same employee is refused at its
               submission («للموظف بطاقة نشطة؛ اطلب بديلة لها من صفحتها») and stays a draft; one active card (psql).
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac77d_An_urgent_report_is_listed_then_revoked_by_another_person_and_an_aged_report_is_marked_overdue()
    {
        var s = await StartAsync("77d", "Urgent reports: one revoked by a-idcard-2, one aged past its four hours by the fixture", CardJourney.Officer, CardJourney.Approver);
        var (_, request, card) = await CardJourney.OwnCardAsync(s.Recorder, "77d1");
        var (_, _, aged) = await CardJourney.OwnCardAsync(s.Recorder, "77d2");

        // Negative first: an urgent revocation with no report and no reason.
        var refused = await CardJourney.PostOnCardAsync(CardJourney.Approver, aged, "UrgentRevoke");
        Assert.Contains("الإبطال العاجل يحتاج بلاغاً مسجلاً أو سبباً", refused, StringComparison.Ordinal);
        Assert.Equal(CardJourney.Active, await CardJourney.StatusAsync(aged));

        const string reason = "سُرقت البطاقة مع حقيبة العمل";
        await CardJourney.PostOnCardAsync(CardJourney.Officer, card, "ReportUrgent", new Dictionary<string, string> { ["reason"] = reason });
        Assert.Equal("4", await CardJourney.CardField(card, "\"RevokeSlaHours\""));
        using (var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(CardJourney.Officer))
        {
            var (_, home) = await CustodyJourney.OpenAsync(officer, "ui/idcard/Home/Index");
            Assert.Contains($"data-urgent-card=\"{card:D}\" data-overdue=\"false\"", home, StringComparison.Ordinal);
        }

        await using var tap = await CardBusTap.StartAsync();
        await CardJourney.PostOnCardAsync(CardJourney.Approver, card, "UrgentRevoke");
        Assert.Equal(CardJourney.Revoked, await CardJourney.StatusAsync(card));
        Assert.Equal(reason, await CardJourney.CardField(card, "\"RevocationReason\""));
        Assert.Equal("urgent|true|true", await CardJourney.CardField(card,
            "\"RevocationReasonCode\" || '|' || (\"UrgentReportedAt\" IS NOT NULL AND \"RevokedAt\" >= \"UrgentReportedAt\")::text || '|' || (\"RevokedBy\" <> \"UrgentReportedBy\")::text"));
        Assert.Equal(1, await CardJourney.StepDoneAsync(request, 5));
        var revokedMessages = await tap.CountAsync("revoked", card, TimeSpan.FromSeconds(60));
        Assert.Equal(1, revokedMessages);

        // A second card, of another employee: reported, its report moved back five hours by the fixture → «تجاوز المهلة».
        await CardJourney.PostOnCardAsync(CardJourney.Officer, aged, "ReportUrgent", new Dictionary<string, string> { ["reason"] = "إبلاغ عن انتحال" });
        var fixture = await AgeReportAsync(s.Recorder, aged, 5);
        string overdue;
        using (var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(CardJourney.Officer))
        {
            var (_, home) = await CustodyJourney.OpenAsync(officer, "ui/idcard/Home/Index");
            overdue = home.Contains($"data-urgent-card=\"{aged:D}\" data-overdue=\"true\"", StringComparison.Ordinal) ? "true" : "false";
            Assert.Equal("true", overdue);
            Assert.Contains("تجاوز المهلة", home, StringComparison.Ordinal);
        }

        // The class leaves no open report behind: a-idcard-2 revokes the aged card with its report's reason.
        await CardJourney.PostOnCardAsync(CardJourney.Approver, aged, "UrgentRevoke");
        Assert.Equal(CardJourney.Revoked, await CardJourney.StatusAsync(aged));

        s.Checks(new { card, aged, revokedMessages, overdue, fixture });
        s.Steps("""
            1. Negative: a-idcard-2 posts «إبطال عاجل» on a card with no report and no reason → «الإبطال العاجل يحتاج بلاغاً مسجلاً أو سبباً»,
               the card still active (psql).
            2. a-idcard reports a card of its own urgently with a reason: its deadline 4 hours on the card; the home page lists it within its
               deadline. a-idcard-2 revokes it: Revoked with the report's reason, the report's and the revocation's times, another person,
               the Revoked step marked; exactly one ICardRevoked («urgent»).
            3. A second card, of another employee, reported; the indexed fixture AC-IDA-77-report-aged moves its report back five hours: the
               home page marks it «تجاوز المهلة». a-idcard-2 then revokes it, so no open report is left.
            """);
        s.Recorder.WriteResult("Pass");
    }

    private static async Task<object> AgeReportAsync(EvidenceRecorder recorder, Guid card, int hours)
    {
        var (exit, output) = await AcceptanceMessagingHelper.RunScriptAsync("acceptance-ida077-age-report.ps1",
            ("TenantId", AcceptanceSeedIds.AgencyAId.ToString("D")), ("CardId", card.ToString("D")),
            ("Hours", hours.ToString(CultureInfo.InvariantCulture)), ("EvidenceDir", recorder.Folder));
        Assert.True(exit == 0, $"acceptance-ida077-age-report.ps1 failed: {output}");
        using var report = AcceptanceMessagingHelper.TryParseJson(output);
        Assert.NotNull(report);
        return AcceptanceFixtureEvidence.Expect(report.RootElement.GetProperty("fixture"), "AC-IDA-77-report-aged");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac77e_An_approved_request_is_cancelled_only_with_a_reason_and_is_never_processed()
    {
        var s = await StartAsync("77e", "An approved request cancelled with no reason, then with one; processing it", CardJourney.Officer, CardJourney.Approver);
        var employee = await CardJourney.HireByFormAsync(s.Recorder, "77e");
        var request = await CardJourney.AutomaticDraftAsync(employee);
        await CardJourney.ApproveAsync(request, s.Recorder);

        using var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(CardJourney.Officer);
        var refused = await CustodyJourney.PostFormAsync(officer, CardJourney.RequestPage(request), "Cancel");
        Assert.Contains("سبب الإلغاء مطلوب", refused, StringComparison.Ordinal);
        Assert.Equal("false", await CardJourney.Id($"SELECT \"IsCancelled\"::text FROM \"CardRequests\" WHERE \"Id\"='{request:D}';"));

        const string reason = "انتقل الموظف إلى جهة أخرى قبل الإصدار";
        var cancelled = await CustodyJourney.PostFormAsync(officer, CardJourney.RequestPage(request), "Cancel",
            new Dictionary<string, string> { ["reason"] = reason });
        var row = await CardJourney.Id(
            $"SELECT \"IsCancelled\"::text || '|' || \"CancellationReason\" || '|' || (\"CancelledAt\" IS NOT NULL)::text FROM \"CardRequests\" WHERE \"Id\"='{request:D}';");
        Assert.Equal($"true|{reason}|true", row);
        Assert.Contains("data-request-cancelled=\"true\"", cancelled, StringComparison.Ordinal);
        Assert.Contains(reason, cancelled, StringComparison.Ordinal);

        // Negative: processing it is refused by a message, and there is no card.
        Assert.False(await CustodyJourney.HasFormAsync(officer, CardJourney.RequestPage(request), "ProcessRequest"));
        var (status, processed) = await CustodyJourney.PostWithoutFormAsync(officer, CardJourney.RequestPage(request),
            $"ui/idcard/CardRequests/ProcessRequest/{request:D}");
        s.Recorder.CaptureHttp("process-cancelled-negative", "POST", $"/ui/idcard/CardRequests/ProcessRequest/{request:D}", (int)status);
        Assert.Contains("الطلب ملغى؛ لا يُعالَج ولا تصدر منه بطاقة.", processed, StringComparison.Ordinal);
        Assert.Equal(0, await CardJourney.IdCount($"SELECT count(*) FROM \"IssuedCards\" WHERE \"EmployeeId\"='{employee:D}';"));

        s.Checks(new { employee, request, cancellation = row, processStatus = (int)status, cards = 0 });
        s.Steps("""
            1. An employee by HR.Core's form; his automatic draft submitted by a-idcard and approved by a-idcard-2 (psql).
            2. Negative first: «إلغاء الطلب» posted with no reason → «سبب الإلغاء مطلوب», not cancelled (psql).
            3. With a reason: cancelled, with its reason and time; the page shows «ملغى» with the reason (psql, page).
            4. Negative: the page renders no ProcessRequest; posting it is refused («الطلب ملغى؛ لا يُعالَج ولا تصدر منه بطاقة.»), no card (psql).
            """);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac77f_A_hire_without_a_card_is_completed_by_a_management_approver_and_no_card_is_issued_out_of_service()
    {
        var s = await StartAsync("77f", "The hire's identity item by hand (the maker refused, the management approver), and a suspended employee's issue",
            CardJourney.HireMaker, CardJourney.ManagementApprover, CardJourney.Officer, CardJourney.Approver, CardJourney.Central);
        var (hired, transaction) = await AcHcm29HireContractTests.HireUpToTheAppointmentAsync("ida77f");
        var step2 = $"ui/hr-contracts/HireWizard/Step2?transactionId={transaction:D}";
        var fields = new Dictionary<string, string>
        {
            ["transactionId"] = transaction.ToString("D"),
            ["evidenceRef"] = "قرار الجهة 77/2026 — لا بطاقة لهذه الفئة",
            ["reason"] = "فئة عقد مؤقت لا تصدر لها الجهة بطاقة"
        };

        // Negative first: the hire's maker.
        int makerStatus;
        using (var maker = await ScreenSession.OpenAsync(CardJourney.HireMaker, s.Recorder))
        {
            var page = await maker.GetAsync("maker-step2", step2);
            Assert.DoesNotContain("/CompleteIdentityStep", page.Html, StringComparison.Ordinal);
            var posted = await maker.PostAsync("maker-complete-identity", step2, "ui/hr-contracts/HireWizard/CompleteIdentityStep", fields);
            makerStatus = (int)posted.Status;
            Assert.True(posted.Status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"The maker's completion: {(int)posted.Status} {posted.Alerts}");
        }

        Assert.Equal(0, await IdentityItemDoneAsync(transaction));

        using (var approver = await AcS2s42TrustBoundaryTests.UiClientAsync(CardJourney.ManagementApprover))
            await CustodyJourney.PostFormAsync(approver, step2, "CompleteIdentityStep", fields);
        Assert.Equal(1, await IdentityItemDoneAsync(transaction));
        var item = await Contracts(
            $"SELECT coalesce((SELECT \"EvidenceRef\" || '|' || coalesce(\"CompletedByName\", '-') || '|' || (\"CompletedBy\" IS NOT NULL)::text FROM \"HireChecklists\" " +
            $"WHERE \"ServiceTransactionId\"='{transaction:D}' AND \"Step\"='IdentityIssued'), 'none');");
        Assert.StartsWith($"{fields["evidenceRef"]}|", item, StringComparison.Ordinal);
        Assert.Contains("management-approver", item, StringComparison.Ordinal);
        Assert.EndsWith("|true", item, StringComparison.Ordinal);

        // An employee suspended by hand in HR.Core: his approved request's processing is refused by name, and there is no card.
        var employee = await CardJourney.HireByFormAsync(s.Recorder, "77f");
        var request = await CardJourney.AutomaticDraftAsync(employee);
        await CardJourney.ApproveAsync(request, s.Recorder);
        using (var central = await ScreenSession.OpenAsync(CardJourney.Central, s.Recorder))
        {
            var editPage = $"ui/hr-core/Employees/Edit/{employee:D}";
            var page = await central.GetAsync("open-edit", editPage);
            var edit = AcSep61LegalTypesSingleEntryTests.RenderedFields(page.Html, $"/Employees/Edit/{employee:D}");
            edit["CurrentStatus"] = "Suspended";
            await central.PostAsync("suspend-by-hand", editPage, editPage, edit);
        }

        Assert.Equal(1, await CustodyJourney.CountAsync("hr_core_db", $"SELECT \"CurrentStatus\" FROM \"Employees\" WHERE \"Id\"='{employee:D}';"));
        var (design, _) = await CardJourney.DesignAsync();
        var (card, processed) = await CardJourney.ProcessAsync(request, design);
        Assert.Equal(Guid.Empty, card);
        Assert.Contains("لا تُصدر بطاقة لموظف ليس على رأس عمله", processed, StringComparison.Ordinal);
        Assert.Equal(0, await CardJourney.IdCount($"SELECT count(*) FROM \"IssuedCards\" WHERE \"EmployeeId\"='{employee:D}';"));
        Assert.Equal(CrossServiceJourney.CardApproved, await CrossServiceJourney.CardStatusAsync(request));

        // The class leaves no open request behind: the hire's automatic draft (no card for his category) and the suspended employee's
        // approved request are cancelled with their reasons.
        using (var officer = await AcS2s42TrustBoundaryTests.UiClientAsync(CardJourney.Officer))
        {
            await CustodyJourney.PostFormAsync(officer, CardJourney.RequestPage(await CardJourney.AutomaticDraftAsync(hired)), "Cancel",
                new Dictionary<string, string> { ["reason"] = "لا تصدر الجهة بطاقة لهذه الفئة" });
            await CustodyJourney.PostFormAsync(officer, CardJourney.RequestPage(request), "Cancel",
                new Dictionary<string, string> { ["reason"] = "الموظف موقوف عن العمل" });
        }

        s.Checks(new { transaction, makerStatus, identityItem = item, suspendedEmployee = employee, request, cards = 0 });
        s.Steps("""
            1. A hire through the recruitment path, up to the hire: its identity item open (psql).
            2. Negative first: a-contracts-maker (the hire's maker) sees no «إكمال بند الهوية يدوياً» on the checklist page and his post is
               refused (403), the item still open (psql).
            3. a-management-approver completes it on the page with an evidence reference and a reason: complete, with his name (psql).
            4. An employee by HR.Core's form, his automatic draft approved; central-a suspends him by hand on his edit page (Suspended, psql);
               a-idcard's processing is refused («لا تُصدر بطاقة لموظف ليس على رأس عمله»), no card, the request still approved (psql).
            """);
        s.Recorder.WriteResult("Pass");
    }
}
