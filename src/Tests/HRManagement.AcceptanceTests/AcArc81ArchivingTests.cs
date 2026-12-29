using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// AC-ARC-81 (PLAN-81, G-ARC-01, G-ARC-02) on the production-like stack, the applications on their roles under forced RLS: a hire and a leave
/// make one complete item each and their transactions are «مؤرشف» by the archive's answer alone; with HR.Core down nothing is lost, what
/// waits is on a page and a click asks again; an item is found by its reference and its keywords and carries the file store's own SHA-256; an
/// employee has his file, a branch's clerk his branch's only, and a link takes two people; the inventory is exported in the background; an
/// event of an unknown kind is refused with its reason. Every scenario makes its own leaves, items, files and jobs and relies on no other.
/// The evidence records ids, references, counts and states. The hire's own evidence is AC-HCM-29's helper's.
/// </summary>
[Trait("Plan", "81")]
[Trait("Wave", "2A")]
[RequiredAcceptance]
public class AcArc81ArchivingTests
{
    private const string Ac = "AC-ARC-81";
    private const string Archivist = "a-archive";
    private const string BranchArchivist = "a-archive-br1";
    private const string SecondPerson = "a-directory-checker";
    private const string Maker = "a-contracts-maker";
    private const string Checker = "a-contracts-checker";
    private const string Hirer = "central-a";
    private const string Archive = "archive_db";
    private const string Contracts = "hr_contracts_db";
    private const string Core = "hr_core_db";
    private const string Files = "file_storage_db";
    private const string ArchiveService = "records-archive-web";
    private const string CoreService = "hr-core-web";
    private const string ArchiveDirect = "http://localhost:6280/";
    private const string CoreDirect = "http://localhost:6210/";
    private const string Items = "ui/records-archive/ArchiveItems";
    private const string Links = "ui/records-archive/ArchiveEmployeeLinks";
    private const string ExportJobs = "ui/records-archive/export-jobs";
    private const string Waiting = "ui/hr-contracts/ServiceTransactions/AwaitingArchive?view=All";
    private const string LeaveQueue = "records-archive-web-leave-approved";
    private const string ResendQueue = "records-archive-web-archive-transaction-requested";
    private const string AnswerQueue = "hr-contracts-web-transaction-archived";
    private const string UnknownKind = "no-such-kind";

    // The pages' and the services' own words.
    private const string OwnRequest = "يبتّ في الطلب شخص آخر غير مقدّمه.";
    private const string Resent = "أُرسلت المعاملة إلى الأرشيف من جديد.";
    private const string InventoryHeading = "المرجع,العنوان,التصنيف,الموظف,الوحدة,المصدر,النوع,الحالة,تاريخ الأرشفة,مدة الحفظ بالسنوات";

    private static readonly Guid TenantA = AcceptanceSeedIds.AgencyAId;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(4);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, [], key, scenario, personas);

    // ------------------------------------------------------------------------------------------------------------------------------ a

    [SkippableFact]
    public async Task Ac81a_A_hire_and_a_leave_make_one_complete_item_each_and_the_archives_answer_archives_them()
    {
        var s = await StartAsync("81a", "A hire through its saga and a leave approved on its page → one item each, complete; the transactions Archived with its reference; the hire's end published again → the same item, one history row",
            Hirer, Maker, Checker);
        var (employeeText, transactionText) = await AcHcm29HireContractTests.HireThroughTheSagaAsync("81a-hire");
        var (employee, hire) = (Guid.Parse(employeeText), Guid.Parse(transactionText));
        var hired = await ArchivedTransactionAsync(hire);
        var item = await SingleItemAsync("hire", hire);
        s.Before(new { employee, hire, item = item.Id });

        Assert.StartsWith("ARC-HIRE-", item.Reference, StringComparison.Ordinal);
        Assert.Equal(item.Reference, hired.Reference);
        var unit = await ReadAsync(Core, $"SELECT coalesce(\"PrimaryOrgUnitId\"::text, 'none') FROM \"Employees\" WHERE \"Id\"='{employee:D}';");
        Assert.NotEqual("none", unit);
        Assert.Equal((employee.ToString("D"), unit, "employee-file", "75"), (item.Employee, item.Unit, item.Class, item.Years));
        Assert.Matches(@"^ملف تعيين — [0-9]{4}-[0-9]{2}-[0-9]{2}$", item.Title);

        // The checklist under the item's id with its first two steps done, and one custody event.
        var steps = await ReadAsync(Archive, $"SELECT string_agg(\"Step\"::text, ',' ORDER BY \"Step\") FROM \"ArchiveChecklists\" WHERE \"CorrelationId\"='{item.Id:D}' AND \"IsCompleted\";");
        Assert.Equal("0,1", steps);
        var custody = await ReadAsync(Archive, $"SELECT string_agg(\"Action\", ',') FROM \"CustodyEvents\" WHERE \"ArchiveItemId\"='{item.Id:D}';");
        Assert.Equal("Ingested", custody);

        // The transaction's history row is the archive's answer's: with the reference, and not older than the item.
        var history = await ArchivedRowsAsync(hire);
        Assert.Single(history);
        Assert.Contains(item.Reference, history[0].Reason, StringComparison.Ordinal);
        Assert.True(string.CompareOrdinal(history[0].At, item.CreatedAt) >= 0, $"The history row ({history[0].At}) is older than the item ({item.CreatedAt}).");
        var checklist = await ReadAsync(Contracts, $"SELECT \"IsCompleted\"::text || '|' || coalesce(\"EvidenceRef\", '') FROM \"HireChecklists\" WHERE \"ServiceTransactionId\"='{hire:D}' AND \"Step\"='HireArchived';");
        Assert.Equal($"true|{item.Reference}", checklist);

        // The hire's end once more, under a new message id: read by the archive, and nothing changes.
        var again = Guid.NewGuid();
        await AcceptanceMessagingHelper.PublishMovementMessageAsync<IHireCaseCompleted>(new
        {
            EmployeeId = employee,
            ServiceTransactionId = hire,
            CompletedAt = DateTime.UtcNow,
            CorrelationId = "AC-ARC-81a",
            SourceSystem = "HR.Contracts",
            ContractId = (Guid?)null,
            RecruitmentApplicationId = (Guid?)null,
            TenantId = (Guid?)TenantA
        }, TenantA, again);
        Assert.True(await PollAsync(async () => await ReceivedAsync(Archive, again) > 0, Window), "The archive did not read the second message.");
        await Task.Delay(TimeSpan.FromSeconds(10));
        var afterAgain = await SingleItemAsync("hire", hire);
        Assert.Equal((item.Id, item.Reference), (afterAgain.Id, afterAgain.Reference));
        Assert.Single(await ArchivedRowsAsync(hire));

        // A leave approved on its page: an administrative decision, thirty years.
        var leave = await LeaveAsync(s, "81a", aheadDays: 28);
        await ApproveAsync(s, "81a", leave);
        var left = await ArchivedTransactionAsync(leave.Transaction);
        var decision = await SingleItemAsync("leave-approval", leave.Id);
        Assert.StartsWith("ARC-LEAVE-", decision.Reference, StringComparison.Ordinal);
        Assert.Equal((leave.Employee.ToString("D"), "administrative-decision", "30", left.Reference), (decision.Employee, decision.Class, decision.Years, decision.Reference));

        s.Steps("""
            1. A hire as AC-HCM-29 hires, to the end of its saga → one item under the transaction's id: ARC-HIRE-…, the employee, his unit in HR.Core,
               employee-file, 75 years; its checklist's «مصنّف» and «مُدخَل» done, one custody event; the title says the kind and the day.
            2. The transaction Archived with that reference; one history row, the answer's, not older than the item; the hire's checklist step has
               the reference as its evidence.
            3. IHireCaseCompleted published again under a new message id, read by the archive (its receipt) → the same item, one history row.
            4. a-contracts-maker records a leave, a-contracts-checker approves it on its page → its item in administrative-decision, 30 years; the
               transaction Archived with its reference.
            """);
        await s.AuditAsync(hire, leave.Transaction);
        s.Checks(new { hire = item, unit, steps, custody, history, checklist, secondMessage = again, leave, leaveItem = decision });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac81b_With_HR_Core_down_a_leave_waits_on_a_page_and_a_click_archives_it_once()
    {
        var s = await StartAsync("81b", "HR.Core down while a leave is archived → the message in _error, no item, the transaction Completed and on «بانتظار الأرشفة»; HR.Core back, the resend → the item and Archived; the parked message moved back → the same item",
            Maker, Checker);
        var leave = await LeaveAsync(s, "81b", aheadDays: 42);
        var parkedBefore = await CountInAsync(Error(LeaveQueue));
        s.Before(new { leave, parkedBefore });
        string waited;
        try
        {
            await Sep62Stack.StopServiceAsync(ArchiveService);
            await ApproveAsync(s, "81b", leave);
            await Sep62Stack.StopServiceAsync(CoreService);
            await Sep62Stack.StartServiceAsync(ArchiveService);
            Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(ArchiveDirect, 200));
            Assert.True(await PollAsync(async () => await CountInAsync(Error(LeaveQueue)) > parkedBefore, Window, TimeSpan.FromSeconds(5)),
                "The leave's message did not end in the archive's _error queue.");
            Assert.Equal(1, await OwnInAsync(Error(LeaveQueue), leave.Id));
            Assert.Empty(await ItemsAsync("leave-approval", leave.Id));
            Assert.Equal(("Completed", "none"), await TransactionAsync(leave.Transaction));

            // HR.Core is still down: the page needs nothing of it but the names.
            using var reader = await ScreenSession.OpenAsync(Maker, s.Recorder);
            waited = await WaitedAsync(reader, "waiting", leave.Transaction);
            Assert.Matches("^[0-9]+ (ساعة|يوم)$", waited);
        }
        finally
        {
            await Sep62Stack.StartServiceAsync(CoreService);
            await Sep62Stack.StartServiceAsync(ArchiveService);
        }

        Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(CoreDirect, 200, TimeSpan.FromMinutes(6)));
        Assert.Equal(200, await Sep62Stack.AwaitReadyStatusAsync(ArchiveDirect, 200));

        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        var resent = await maker.PostAsync("resend", Waiting, $"ui/hr-contracts/ServiceTransactions/ResendToArchive/{leave.Transaction:D}",
            new Dictionary<string, string> { ["view"] = "All" });
        Assert.True(resent.Says(Resent), $"The resend: {(int)resent.Status} {resent.Alerts}");
        var archived = await ArchivedTransactionAsync(leave.Transaction);
        var item = await SingleItemAsync("leave-approval", leave.Id);
        Assert.Equal(item.Reference, archived.Reference);
        using (var after = await ScreenSession.OpenAsync(Maker, s.Recorder))
            Assert.Null(await FindWaitingAsync(after, "archived", leave.Transaction));

        // The parked message goes back to its queue: the archive finds the item and answers with the same reference.
        var parked = Assert.Single(await MoveOwnBackAsync(LeaveQueue, leave.Id));
        Assert.True(await PollAsync(async () => await ReceivedAsync(Archive, parked) > 0, Window), "The moved message was not read.");
        await Task.Delay(TimeSpan.FromSeconds(10));
        var again = await SingleItemAsync("leave-approval", leave.Id);
        Assert.Equal((item.Id, item.Reference), (again.Id, again.Reference));
        Assert.Equal(("Archived", item.Reference), await TransactionAsync(leave.Transaction));
        var history = await ArchivedRowsAsync(leave.Transaction);
        Assert.Single(history);
        var left = new { leave = await OwnInAsync(Error(LeaveQueue), leave.Id), resend = await OwnInAsync(Error(ResendQueue), leave.Id), answer = await OwnInAsync(Error(AnswerQueue), leave.Id) };
        Assert.Equal(new { leave = 0, resend = 0, answer = 0 }, left);

        s.Steps("""
            1. a-contracts-maker records a leave. records-archive-web stopped; a-contracts-checker approves the leave on its page; hr-core-web stopped;
               records-archive-web started → its number cannot be had: after the retries the message is in the consumer's _error queue.
            2. No item; the transaction Completed with no reference; «بانتظار الأرشفة» (the view of all) lists it with how long it has waited.
            3. hr-core-web started and ready; a-contracts-maker clicks «إعادة الإرسال إلى الأرشيف» → the item, the transaction Archived with its
               reference, and it is no longer on the page.
            4. The parked message moved back to its queue (as AC-INT-37d) → the same item and reference, one history row, and no _error queue
               holds anything of this leave.
            """);
        await s.AuditAsync(leave.Transaction);
        s.Checks(new { leave, waited, item, archived = new { archived.State, archived.Reference }, history, parked, left });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac81c_An_item_is_found_by_its_reference_and_its_keywords_and_keeps_the_stores_checksum()
    {
        var s = await StartAsync("81c", "The oldest item of the agency is found by its reference and by a new keyword; a scanned PDF attached to item 400 has the store's SHA-256 and the proof 64 characters; a digital item without a reference is numbered; agency B's reference, employee and item are not there",
            Archivist);
        using var archivist = await ScreenSession.OpenAsync(Archivist, s.Recorder);

        var oldest = (await ReadAsync(Archive, $"SELECT \"Id\" || '|' || \"ReferenceNumber\" FROM \"ArchiveItems\" WHERE \"TenantId\"='{TenantA:D}' ORDER BY \"CreatedAt\", \"Id\" LIMIT 1;")).Split('|');
        var (oldestId, oldestReference) = (Guid.Parse(oldest[0]), oldest[1]);
        var firstPage = await archivist.GetAsync("first-page", Items);
        Assert.Equal(HttpStatusCode.OK, firstPage.Status);
        s.Before(new { oldestReference, total = Total(firstPage) });
        Assert.DoesNotContain(oldestId, ListedItems(firstPage));
        var byReference = await SearchAsync(archivist, "by-reference", oldestReference);
        Assert.Equal((1, oldestId), (Total(byReference), Assert.Single(ListedItems(byReference))));

        // An entry from the item's page, and its keyword finds the item.
        var keyword = $"AC-ARC-81-{Guid.NewGuid():N}"[..20];
        var createEntry = await FollowFromItemAsync(archivist, oldestId, "ArchiveIndexEntries");
        var entered = await archivist.PostAsync("index-entry", createEntry, "ui/records-archive/ArchiveIndexEntries/Create",
            new Dictionary<string, string> { ["ArchiveItemId"] = $"{oldestId:D}", ["Keywords"] = keyword, ["Summary"] = "AC-ARC-81: مدخل من صفحة العنصر", ["fromItem"] = "true" });
        Assert.True(entered.Says(keyword), $"The entry was not saved: {(int)entered.Status} {entered.Alerts}");
        var byKeyword = await SearchAsync(archivist, "by-keyword", keyword);
        Assert.Equal((1, oldestId), (Total(byKeyword), Assert.Single(ListedItems(byKeyword))));

        // A PDF uploaded and scanned, attached to item 400 from its page.
        var item400 = Guid.Parse(await ReadAsync(Archive, $"SELECT \"Id\" FROM \"ArchiveItems\" WHERE \"TenantId\"='{TenantA:D}' AND \"ReferenceNumber\"='AGENCY-A-ARC-2026-00400';"));
        Guid file;
        using (var uploader = await AcceptanceHarness.CreateAuthorizedClientAsync(AcceptanceHarness.RequirePersona(Archivist), Guid.NewGuid().ToString("D")))
        {
            file = await Ac28FileScanTests.UploadAsync(uploader, s.Recorder, "archive-pdf",
                Encoding.UTF8.GetBytes($"%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n% AC-ARC-81 {Guid.NewGuid():N}\n"), "arc81.pdf");
            Assert.Equal("Clean", await Ac28FileScanTests.UntilScannedAsync(uploader, file, "Clean"));
        }

        var createFile = await FollowFromItemAsync(archivist, item400, "DigitalFileRecords");
        var attached = await archivist.PostAsync("digital-file", createFile, "ui/records-archive/DigitalFileRecords/Create",
            new Dictionary<string, string> { ["ArchiveItemId"] = $"{item400:D}", ["FileId"] = $"{file:D}", ["fromItem"] = "true" });
        var recorded = await ReadAsync(Archive, $"SELECT coalesce(string_agg(coalesce(\"Checksum\", 'none') || '|' || coalesce(\"FileSizeBytes\"::text, 'none'), ','), 'none') FROM \"DigitalFileRecords\" WHERE \"ArchiveItemId\"='{item400:D}' AND \"FileId\"='{file:D}';");
        var stored = await ReadAsync(Files, $"SELECT coalesce(\"Sha256\", 'none') || '|' || \"Size\" FROM \"Files\" WHERE \"Id\"='{file:D}';");
        Assert.True(recorded == stored, $"The record says {recorded}, the store {stored}: {(int)attached.Status} {attached.Alerts}");
        Assert.Equal(64, stored.Split('|')[0].Length);

        var attested = await archivist.PostAsync("attest", $"{Items}/Details/{item400:D}", $"{Items}/AttestCompleteness", new Dictionary<string, string> { ["id"] = $"{item400:D}" });
        var proof = await ReadAsync(Archive, $"SELECT coalesce(\"CompletenessAttestation\", 'none') FROM \"ArchiveItems\" WHERE \"Id\"='{item400:D}';");
        Assert.True(Regex.IsMatch(proof, "^[0-9A-Fa-f]{64}$"), $"The proof is {proof}: {attested.Alerts}");

        // A digital item with a class and no reference takes the next number.
        var made = await MakeItemAsync(archivist, "by-hand", "AC-ARC-81c: عنصر رقمي بلا مرجع");
        Assert.StartsWith("ARC-GEN-", made.Reference, StringComparison.Ordinal);
        Assert.Equal("1", await ReadAsync(Archive, $"SELECT \"Format\" FROM \"ArchiveItems\" WHERE \"Id\"='{made.Id:D}';"));

        // Agency B: its reference and its employee find nothing, its item's address is nobody's here.
        var other = (await ReadAsync(Archive, $"SELECT \"Id\" || '|' || \"ReferenceNumber\" FROM \"ArchiveItems\" WHERE \"TenantId\"='{AcceptanceSeedIds.AgencyBId:D}' ORDER BY \"CreatedAt\", \"Id\" LIMIT 1;")).Split('|');
        var otherAgency = new
        {
            reference = Total(await SearchAsync(archivist, "agency-b-reference", other[1])),
            employee = Total(await archivist.GetAsync("agency-b-employee", $"{Items}?EmployeeId={AcceptanceSeedIds.EmpBId:D}")),
            item = (int)(await archivist.GetAsync("agency-b-item", $"{Items}/Details/{other[0]}")).Status
        };
        Assert.Equal(new { reference = 0, employee = 0, item = 404 }, otherAgency);

        s.Steps("""
            1. a-archive opens the list: the agency's oldest item is not on its first page; its reference finds it alone.
            2. From the item's page an index entry with a new keyword → the keyword finds the item alone.
            3. A PDF uploaded, its scan Clean, attached to item 400 from its page → the record's SHA-256 and size are File.Storage's own;
               «إثبات اكتمال» gives 64 characters.
            4. A digital item made by the form, with a class and no reference → ARC-GEN-….
            5. A reference and an employee of agency B find nothing; the address of one of its items answers 404.
            """);
        s.Checks(new { oldestReference, searchTerm = keyword, file, recorded, proof, made, otherAgency });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac81d_An_employee_has_his_file_a_branch_its_own_items_and_a_link_two_people()
    {
        var s = await StartAsync("81d", "Two approved leaves of employees of two branches → the archivist opens both files, the branch's clerk his branch's alone (404 for the other's file and item); an item with no employee is linked by two people",
            Archivist, BranchArchivist, SecondPerson);
        var (inside, outside) = await TwoBranchesLeavesAsync("81d");
        using var archivist = await ScreenSession.OpenAsync(Archivist, s.Recorder);
        using var clerk = await ScreenSession.OpenAsync(BranchArchivist, s.Recorder);
        s.Before(new { inside, outside });

        Assert.Contains(inside.Item.Id, ListedItems(await EmployeeFileAsync(archivist, "file-inside", AcceptanceSeedIds.EmpBr1Id)));
        Assert.Contains(outside.Item.Id, ListedItems(await EmployeeFileAsync(archivist, "file-outside", AcceptanceSeedIds.EmpBr2Id)));
        Assert.Contains(inside.Item.Id, ListedItems(await EmployeeFileAsync(clerk, "branch-file-inside", AcceptanceSeedIds.EmpBr1Id)));
        var refused = new
        {
            file = (int)(await EmployeeFileAsync(clerk, "branch-file-outside", AcceptanceSeedIds.EmpBr2Id)).Status,
            item = (int)(await clerk.GetAsync("branch-item-outside", $"{Items}/Details/{outside.Item.Id:D}")).Status
        };
        Assert.Equal(new { file = 404, item = 404 }, refused);

        // The clerk's list is his branch's: its total is the database's count of the branch's employees' items, and the other's is not found.
        var branchList = await clerk.GetAsync("branch-list", Items);
        var branchItems = await BranchItemsAsync();
        Assert.Equal(branchItems.Count, Total(branchList));
        Assert.Equal(1, Total(await SearchAsync(clerk, "branch-finds-inside", inside.Item.Reference)));
        Assert.Equal(0, Total(await SearchAsync(clerk, "branch-finds-outside", outside.Item.Reference)));

        // HR.Contracts knows neither transaction: its answer's consumer has nothing to do, and nothing is parked.
        Assert.Equal(0, await OwnInAsync(Error(AnswerQueue), inside.Leave));
        Assert.Equal(0, await OwnInAsync(Error(AnswerQueue), outside.Leave));

        // An item with no employee: asked for by one person, refused to him as the decider, approved by another.
        var made = await MakeItemAsync(archivist, "unlinked", "AC-ARC-81d: عنصر بلا موظف");
        Assert.Equal(404, (int)(await clerk.GetAsync("branch-unlinked", $"{Items}/Details/{made.Id:D}")).Status);
        var asked = await archivist.PostAsync("link-request", $"{Links}/Create?archiveItemId={made.Id:D}", $"{Links}/Create",
            new Dictionary<string, string> { ["ArchiveItemId"] = $"{made.Id:D}", ["EmployeeId"] = $"{AcceptanceSeedIds.EmpBr1Id:D}", ["Reason"] = "AC-ARC-81d: الاسم على غلاف الملف" });
        var request = await ReadAsync(Archive, $"SELECT coalesce(max(\"Id\"::text), 'none') FROM \"ArchiveEmployeeLinkRequests\" WHERE \"ArchiveItemId\"='{made.Id:D}' AND \"Status\"=0;");
        Assert.True(Guid.TryParse(request, out _), $"No link request: {(int)asked.Status} {asked.Alerts}");
        Task<string> LinkAsync() => ReadAsync(Archive,
            $"SELECT r.\"Status\" || '|' || coalesce(i.\"EmployeeId\"::text, 'none') FROM \"ArchiveEmployeeLinkRequests\" r JOIN \"ArchiveItems\" i ON i.\"Id\"=r.\"ArchiveItemId\" WHERE r.\"Id\"='{request}';");
        var decision = new Dictionary<string, string> { ["approve"] = "true", ["note"] = "AC-ARC-81d" };
        var own = await archivist.PostAsync("own-decision", $"{Items}/Details/{made.Id:D}", $"{Links}/Decide/{request}", decision);
        Assert.True(own.Says(OwnRequest), $"The requester's own decision: {(int)own.Status} {own.Alerts}");
        Assert.Equal("0|none", await LinkAsync());
        using (var second = await ScreenSession.OpenAsync(SecondPerson, s.Recorder))
            await second.PostAsync("second-decision", $"{Links}/Pending", $"{Links}/Decide/{request}", decision);
        Assert.Equal($"1|{AcceptanceSeedIds.EmpBr1Id:D}", await LinkAsync());
        Assert.Contains(made.Id, ListedItems(await EmployeeFileAsync(archivist, "file-with-the-linked", AcceptanceSeedIds.EmpBr1Id)));
        Assert.Contains(made.Id, ListedItems(await EmployeeFileAsync(clerk, "branch-file-with-the-linked", AcceptanceSeedIds.EmpBr1Id)));

        s.Steps("""
            1. ILeaveApproved published for a seeded employee of the Rural Damascus branch and one of Aleppo (HR.Contracts knows neither
               transaction) → an item each; nothing of them in HR.Contracts' _error queue.
            2. a-archive opens both employees' files; a-archive-br1 opens the first, and gets 404 for the other's file and item; his list's total is
               the database's count of his branch's employees' items.
            3. An item made by hand with no employee: a-archive asks to tie it to the branch's employee, is refused as the decider of his own
               request, and a-directory-checker approves it → it is in the employee's file, for the branch's clerk too.
            """);
        s.Checks(new { inside, outside, refused, branchItems = branchItems.Count, linked = made, request });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac81e_The_inventory_is_exported_with_the_lists_filter_and_the_requesters_reach()
    {
        var s = await StartAsync("81e", "The inventory of more than five hundred items exported in the background, its lines the list's total and its heading Arabic; the branch's clerk exports his branch's items alone; another user's job is 404",
            Archivist, BranchArchivist);
        var (inside, outside) = await TwoBranchesLeavesAsync("81e");
        const string seeded = "وثيقة أرشيفية";
        int total, branchTotal;
        using (var lists = await ScreenSession.OpenAsync(Archivist, s.Recorder))
            total = Total(await SearchAsync(lists, "list", seeded));
        using (var lists = await ScreenSession.OpenAsync(BranchArchivist, s.Recorder))
            branchTotal = Total(await lists.GetAsync("branch-approvals", $"{Items}?SourceType=leave-approval"));
        Assert.True(total > 500, $"The filter finds {total} items: the scenario needs more than five hundred.");
        s.Before(new { total, inside = inside.Item.Reference, outside = outside.Item.Reference });
        var (job, lines) = await ExportAsync(s, Archivist, "inventory", new Dictionary<string, string> { ["SearchTerm"] = seeded });
        Assert.Equal(InventoryHeading, lines[0]);
        Assert.Equal(total, lines.Count - 1);

        var (branchJob, branchLines) = await ExportAsync(s, BranchArchivist, "branch-inventory", new Dictionary<string, string> { ["SourceType"] = "leave-approval" });
        var references = branchLines.Skip(1).Select(l => l.Split(',')[0].Trim('"')).ToList();
        var ofTheBranch = await BranchItemsAsync();
        Assert.Equal(InventoryHeading, branchLines[0]);
        Assert.Equal(branchTotal, references.Count);
        Assert.Contains(inside.Item.Reference, references);
        Assert.DoesNotContain(outside.Item.Reference, references);
        Assert.Empty(references.Except(ofTheBranch, StringComparer.Ordinal));

        // Another user's job is nobody's.
        using var archivist = await ScreenSession.OpenAsync(Archivist, s.Recorder);
        using var clerk = await ScreenSession.OpenAsync(BranchArchivist, s.Recorder);
        var others = new
        {
            clerkReadsTheArchivists = (int)(await clerk.GetAsync("another-job", $"{ExportJobs}/{job:D}")).Status,
            clerkDownloadsIt = (int)(await clerk.GetAsync("another-file", $"{ExportJobs}/{job:D}/download")).Status,
            archivistReadsTheClerks = (int)(await archivist.GetAsync("clerks-job", $"{ExportJobs}/{branchJob:D}")).Status
        };
        Assert.Equal(new { clerkReadsTheArchivists = 404, clerkDownloadsIt = 404, archivistReadsTheClerks = 404 }, others);

        s.Steps($"""
            1. a-archive exports what the list finds for «{seeded}» ({total} items) → 202; the job Completed; its file has the Arabic heading and
               {total} lines.
            2. A leave of the branch's employee and one of another branch's archived; a-archive-br1 exports the leave approvals → his list's total,
               the first and not the second, and every reference an item of his branch's employees.
            3. Each asks for the other's job → 404, its file too.
            """);
        s.Checks(new { job, total, lines = lines.Count - 1, branchJob, branchTotal, branchLines = references.Count, others });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac81f_An_event_of_a_kind_with_no_class_is_refused_with_its_reason_and_makes_no_item()
    {
        var s = await StartAsync("81f", "The resend's command with a kind the archive has no class for → the consumer's _error queue with the reason in the fault's header, no item", Archivist);
        var (transaction, source) = (Guid.NewGuid(), Guid.NewGuid());
        var before = await CountInAsync(Error(ResendQueue));
        s.Before(new { transaction, source, parked = before });
        await AcceptanceMessagingHelper.PublishMovementMessageAsync<IArchiveTransactionRequested>(new
        {
            TransactionId = transaction,
            EmployeeId = AcceptanceSeedIds.EmpBr1Id,
            SourceType = UnknownKind,
            SourceId = source,
            CompletedAt = DateTime.UtcNow,
            CorrelationId = "AC-ARC-81f",
            SourceSystem = "HR.Contracts"
        }, TenantA);
        List<(string Payload, string? Fault)> own;
        try
        {
            Assert.True(await PollAsync(async () => await CountInAsync(Error(ResendQueue)) > before, Window, TimeSpan.FromSeconds(5)),
                "The command did not end in the archive's _error queue.");
        }
        finally
        {
            // The scenario's own message leaves the queue with the scenario, whatever it said.
            own = await TakeOwnAsync(Error(ResendQueue), source);
        }

        var fault = Assert.Single(own).Fault;
        Assert.Contains($"لا فئة أرشيف مربوطة بنوع المصدر «{UnknownKind}»", fault, StringComparison.Ordinal);
        var items = await SeparationJourney.CountAsync(Archive, $"SELECT count(*) FROM \"ArchiveItems\" WHERE \"SourceId\"='{source:D}';");
        Assert.Equal(0, items);
        Assert.Equal(0, await OwnInAsync(Error(ResendQueue), source));

        s.Steps($"""
            1. IArchiveTransactionRequested published for agency A with the kind «{UnknownKind}» → the archive's _error queue, the fault's header
               saying which kind has no class; no item has the source.
            2. The scenario takes its own message out of the queue.
            """);
        s.Checks(new { transaction, source, fault, items });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------------------------------------ the archive

    /// <summary>An item as archive_db holds it; the ids as text, "none" where empty.</summary>
    private sealed record ArchivedItem(Guid Id, string Reference, string Employee, string Unit, string Class, string Years, string CreatedAt, string Title);

    /// <summary>A leave published for the scenario, and its item.</summary>
    private sealed record PublishedLeave(Guid Leave, ArchivedItem Item);

    /// <summary>An item made by hand.</summary>
    private sealed record MadeItem(Guid Id, string Reference);

    private const string StampFormat = "YYYY-MM-DD\"T\"HH24:MI:SS.US";

    private static Task<string> ReadAsync(string database, string sql) => SeparationJourney.ReadAsync(database, sql);

    private static async Task<IReadOnlyList<ArchivedItem>> ItemsAsync(string sourceType, Guid source)
    {
        var rows = await ReadAsync(Archive,
            "SELECT coalesce(string_agg(concat_ws('|', i.\"Id\", i.\"ReferenceNumber\", coalesce(i.\"EmployeeId\"::text, 'none'), coalesce(i.\"OrgUnitId\"::text, 'none'), " +
            $"coalesce(c.\"Code\", 'none'), coalesce(i.\"RetentionPeriodYears\"::text, 'none'), to_char(i.\"CreatedAt\" AT TIME ZONE 'UTC', '{StampFormat}'), i.\"Title\"), E'\\n'), '') " +
            $"FROM \"ArchiveItems\" i LEFT JOIN \"DocumentClassifications\" c ON c.\"Id\"=i.\"ClassificationId\" WHERE i.\"TenantId\"='{TenantA:D}' AND i.\"SourceType\"='{sourceType}' AND i.\"SourceId\"='{source:D}';");
        return [.. rows.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('|')).Select(p => new ArchivedItem(Guid.Parse(p[0]), p[1], p[2], p[3], p[4], p[5], p[6], p[7]))];
    }

    private static async Task<ArchivedItem> SingleItemAsync(string sourceType, Guid source) => Assert.Single(await ItemsAsync(sourceType, source));

    /// <summary>The references of the items the branch's clerk may see: those of the employees whose present unit is in the branch.</summary>
    private static async Task<IReadOnlyList<string>> BranchItemsAsync() =>
        (await ReadAsync(Archive,
            "SELECT coalesce(string_agg(i.\"ReferenceNumber\", E'\\n'), '') FROM \"ArchiveItems\" i JOIN \"EmployeeOrgUnitSnapshots\" e ON e.\"EmployeeId\"=i.\"EmployeeId\" " +
            "JOIN \"OrgUnitSnapshots\" u ON u.\"Id\"=e.\"PrimaryOrgUnitId\" JOIN \"OrgUnitSnapshots\" b ON u.\"MaterializedPath\" LIKE b.\"MaterializedPath\" || '%' " +
            $"WHERE i.\"TenantId\"='{TenantA:D}' AND b.\"Id\"='{AcceptanceSeedIds.Br1OrgUnitId:D}';")).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// An approved leave of an employee of the first branch and one of another's, published as HR.Contracts publishes it (it knows neither
    /// transaction), far ahead of any other scenario's days; answered once each has its item.
    /// </summary>
    private static async Task<(PublishedLeave Inside, PublishedLeave Outside)> TwoBranchesLeavesAsync(string tag)
    {
        async Task<PublishedLeave> ArchiveAsync(Guid employee)
        {
            var leave = Guid.NewGuid();
            var day = DateOnly.FromDateTime(AcceptanceLeaveBalances.LeaveStart(200));
            await AcceptanceMessagingHelper.PublishLeaveApprovedAsync(TenantA, employee, leave, day, day.AddDays(1), "Annual", $"{Ac}-{tag}");
            Assert.True(await PollAsync(async () => (await ItemsAsync("leave-approval", leave)).Count > 0, Window), $"{tag}: the published leave was not archived.");
            return new PublishedLeave(leave, await SingleItemAsync("leave-approval", leave));
        }

        return (await ArchiveAsync(AcceptanceSeedIds.EmpBr1Id), await ArchiveAsync(AcceptanceSeedIds.EmpBr2Id));
    }

    // ------------------------------------------------------------------------------------------------------------------------------ the pages

    private static int Total(ScreenPage page)
    {
        var total = Regex.Match(page.Html, @"data-archive-total>(\d+)<");
        Assert.True(total.Success, $"The page shows no total: {(int)page.Status} {page.Alerts}");
        return int.Parse(total.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private static List<Guid> ListedItems(ScreenPage page) =>
        [.. Regex.Matches(page.Html, @"data-archive-item=""([0-9a-fA-F-]{36})""").Select(m => Guid.Parse(m.Groups[1].Value))];

    private static Task<ScreenPage> SearchAsync(ScreenSession session, string step, string text) =>
        session.GetAsync(step, $"{Items}?SearchTerm={Uri.EscapeDataString(text)}");

    private static Task<ScreenPage> EmployeeFileAsync(ScreenSession session, string step, Guid employee) =>
        session.GetAsync(step, $"{Items}/EmployeeFile?employeeId={employee:D}");

    /// <summary>The address of the item page's own link to add a record of <paramref name="controller"/> to it.</summary>
    private static async Task<string> FollowFromItemAsync(ScreenSession session, Guid item, string controller)
    {
        var page = await session.GetAsync($"item-{controller}", $"{Items}/Details/{item:D}");
        var link = Regex.Match(page.Html, @"href=""/(?<path>[^""]*/" + controller + @"/Create\?archiveItemId=" + item.ToString("D") + @")""", RegexOptions.IgnoreCase);
        Assert.True(link.Success, $"The item's page has no link to {controller}/Create: {(int)page.Status}");
        return link.Groups["path"].Value;
    }

    /// <summary>A digital item made by the form, with a class and neither a reference nor an employee.</summary>
    private static async Task<MadeItem> MakeItemAsync(ScreenSession session, string step, string title)
    {
        var unique = $"{title} {Guid.NewGuid():N}"[..(title.Length + 9)];
        var classId = await ReadAsync(Archive, $"SELECT \"Id\" FROM \"DocumentClassifications\" WHERE \"TenantId\"='{TenantA:D}' AND \"Code\"='AGENCY-A-ADM';");
        var made = await session.PostAsync(step, $"{Items}/Create", $"{Items}/Create", new Dictionary<string, string>
        {
            ["Title"] = unique,
            ["ReferenceNumber"] = "",
            ["ClassificationId"] = classId,
            ["StorageLocation"] = "مستودع أ — رف 1",
            ["Format"] = "Digital",
            ["EmployeeId"] = ""
        });
        var row = await ReadAsync(Archive, $"SELECT coalesce(max(\"Id\" || '|' || \"ReferenceNumber\"), 'none') FROM \"ArchiveItems\" WHERE \"TenantId\"='{TenantA:D}' AND \"Title\"='{unique}';");
        Assert.True(row != "none", $"The item was not saved: {(int)made.Status} {made.Alerts} {SeparationJourney.ValidationErrors(made.Html)}");
        var parts = row.Split('|');
        Assert.True(made.Says(parts[1]), $"The item's page does not say its reference {parts[1]}: {made.Alerts}");
        return new MadeItem(Guid.Parse(parts[0]), parts[1]);
    }

    /// <summary>An inventory asked for with the filter: 202 with the job, waited for, and its file's lines.</summary>
    private static async Task<(Guid Job, List<string> Lines)> ExportAsync(Sep60Scenario s, string persona, string step, Dictionary<string, string> filter)
    {
        using var asker = await ScreenSession.OpenAsync(persona, s.Recorder);
        var asked = await asker.PostAsync(step, Items, "ui/records-archive/exports/inventory", filter);
        Assert.True(asked.Status == HttpStatusCode.Accepted, $"The export answered {(int)asked.Status}: {asked.Alerts}");
        using var accepted = JsonDocument.Parse(asked.Html);
        var job = accepted.RootElement.GetProperty("jobId").GetGuid();
        Task<string> StateAsync() => ReadAsync(Archive, $"SELECT \"Status\" || '|' || \"ProcessedCount\" || '|' || coalesce(\"Error\", '') FROM \"ExportJobs\" WHERE \"Id\"='{job:D}';");
        Assert.True(await PollAsync(async () => (await StateAsync()).Split('|')[0] is "Completed" or "Failed", Window), $"The export did not end: {await StateAsync()}");
        Assert.StartsWith("Completed|", await StateAsync(), StringComparison.Ordinal);
        // The wait may outlive the first session's token.
        using var reader = await ScreenSession.OpenAsync(persona, s.Recorder);
        using (var status = JsonDocument.Parse((await reader.GetAsync($"{step}-status", $"{ExportJobs}/{job:D}")).Html))
            Assert.True(status.RootElement.GetProperty("hasResult").GetBoolean(), "The job's status says it has no result.");
        var file = await reader.GetAsync($"{step}-file", $"{ExportJobs}/{job:D}/download");
        Assert.Equal(HttpStatusCode.OK, file.Status);
        return (job, [.. file.Html.TrimStart('\uFEFF').Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r'))]);
    }

    // ------------------------------------------------------------------------------------------------------------------------------ the leaves

    private sealed record LeaveCase(Guid Id, Guid Employee, Guid Transaction);

    /// <summary>A move to Archived in a transaction's history.</summary>
    private sealed record ArchivedRow(string At, string Reason);

    /// <summary>
    /// A two-day annual leave recorded on its page for the agency's employee with the most days left in its year, and no leave of his on its days.
    /// </summary>
    private static async Task<LeaveCase> LeaveAsync(Sep60Scenario s, string step, int aheadDays)
    {
        var day = AcceptanceLeaveBalances.LeaveStart(aheadDays);
        var (from, to) = (day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), day.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var employee = await ReadAsync(Contracts,
            $"SELECT b.\"EmployeeId\" FROM \"LeaveBalances\" b WHERE b.\"TenantId\"='{TenantA:D}' AND b.\"LeaveType\"='Annual' AND b.\"Year\"={day.Year.ToString(CultureInfo.InvariantCulture)} " +
            "AND b.\"TotalEntitlement\" - b.\"Used\" >= 2 AND NOT EXISTS (SELECT 1 FROM \"LeaveRequests\" l WHERE l.\"EmployeeId\"=b.\"EmployeeId\" " +
            $"AND l.\"Status\" IN ('Pending', 'Approved') AND l.\"StartDate\"::date <= '{to}' AND l.\"EndDate\"::date >= '{from}') " +
            "ORDER BY b.\"TotalEntitlement\" - b.\"Used\" DESC, b.\"EmployeeId\" LIMIT 1;");
        AcceptanceGate.RequireData(s.Recorder, Guid.TryParse(employee, out var employeeId),
            "لا يوجد رصيد إجازات كافٍ", "No agency-A employee with two annual leave days left in the leave's year (scripts/acceptance-reset.ps1).");
        var note = $"AC-ARC-{step}-{Guid.NewGuid():N}"[..22];
        using var maker = await ScreenSession.OpenAsync(Maker, s.Recorder);
        var created = await maker.PostAsync($"leave-{step}", "ui/hr-contracts/LeaveRequests/Create", "ui/hr-contracts/LeaveRequests/Create", new Dictionary<string, string>
        {
            ["EmployeeId"] = employee,
            ["LeaveType"] = "Annual",
            ["StartDate"] = from,
            ["EndDate"] = to,
            ["DurationDays"] = "2",
            ["Notes"] = note
        });
        var row = (await ReadAsync(Contracts, $"SELECT coalesce(max(\"Id\" || '|' || coalesce(\"ServiceTransactionId\"::text, 'none')), 'none') FROM \"LeaveRequests\" WHERE \"Notes\"='{note}';")).Split('|');
        Assert.True(row.Length == 2, $"{step}: the leave was not recorded: {(int)created.Status} {created.Alerts} {SeparationJourney.ValidationErrors(created.Html)}");
        return new LeaveCase(Guid.Parse(row[0]), employeeId, Guid.Parse(row[1]));
    }

    /// <summary>The leave approved on its page; its transaction is Completed, or already Archived where the archive has answered.</summary>
    private static async Task ApproveAsync(Sep60Scenario s, string step, LeaveCase leave)
    {
        using var checker = await ScreenSession.OpenAsync(Checker, s.Recorder);
        var approved = await checker.PostAsync($"approve-{step}", "ui/hr-contracts/LeaveRequests/Pending", $"ui/hr-contracts/LeaveRequests/Approve/{leave.Id:D}");
        Assert.True(await ReadAsync(Contracts, $"SELECT \"Status\" FROM \"LeaveRequests\" WHERE \"Id\"='{leave.Id:D}';") == "Approved",
            $"{step}: the leave was not approved: {(int)approved.Status} {approved.Alerts}");
        Assert.Contains((await TransactionAsync(leave.Transaction)).State, new[] { "Completed", "Archived" });
    }

    private static async Task<(string State, string Reference)> TransactionAsync(Guid transaction)
    {
        var row = (await ReadAsync(Contracts, $"SELECT \"State\" || '|' || coalesce(\"ArchiveReference\", 'none') FROM \"ServiceTransactions\" WHERE \"Id\"='{transaction:D}';")).Split('|');
        return (row[0], row[1]);
    }

    /// <summary>The transaction once the archive's answer has archived it.</summary>
    private static async Task<(string State, string Reference)> ArchivedTransactionAsync(Guid transaction)
    {
        Assert.True(await PollAsync(async () => (await TransactionAsync(transaction)).State == "Archived", Window), $"The transaction is {await TransactionAsync(transaction)}.");
        return await TransactionAsync(transaction);
    }

    /// <summary>The history's moves to Archived: when, and why.</summary>
    private static async Task<IReadOnlyList<ArchivedRow>> ArchivedRowsAsync(Guid transaction)
    {
        var rows = await ReadAsync(Contracts,
            $"SELECT coalesce(string_agg(to_char(\"CreatedAt\" AT TIME ZONE 'UTC', '{StampFormat}') || '|' || coalesce(\"Reason\", ''), E'\\n'), '') FROM \"ServiceTransactionStateHistories\" " +
            $"WHERE \"TransactionId\"='{transaction:D}' AND \"ToState\"='Archived' AND \"FromState\"<>'Archived';");
        return [.. rows.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('|', 2)).Select(p => new ArchivedRow(p[0], p[1]))];
    }

    /// <summary>The transaction's row on «بانتظار الأرشفة» (the view of all), page after page; null where it is on none.</summary>
    private static async Task<string?> FindWaitingAsync(ScreenSession session, string step, Guid transaction)
    {
        for (var number = 1; ; number++)
        {
            var page = await session.GetAsync($"{step}-{number}", $"{Waiting}&page={number}");
            Assert.True(page.Status == HttpStatusCode.OK, $"The page of what waits answered {(int)page.Status}");
            var row = Regex.Match(page.Html, $@"<tr data-transaction=""{transaction:D}"">(?<row>.*?)</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (row.Success)
                return row.Groups["row"].Value;
            if (!page.Says("<tr data-transaction="))
                return null;
        }
    }

    /// <summary>How long the page says the transaction has waited.</summary>
    private static async Task<string> WaitedAsync(ScreenSession session, string step, Guid transaction)
    {
        var row = await FindWaitingAsync(session, step, transaction);
        Assert.True(row is not null, "The transaction is not on «بانتظار الأرشفة».");
        return Regex.Matches(row!, "<td>(?<cell>[^<]*)</td>").Last().Groups["cell"].Value.Trim();
    }

    // ------------------------------------------------------------------------------------------------------------------------------ the queues

    private static string Error(string queue) => queue + "_error";

    /// <summary>How many consumers of the database's service have read the message.</summary>
    private static Task<long> ReceivedAsync(string database, Guid message) =>
        SeparationJourney.CountAsync(database, $"SELECT count(*) FROM \"IntegrationMessageReceipts\" WHERE \"MessageId\" IN ('{message:D}', '{message:N}') AND \"ProcessedAt\" IS NOT NULL;");

    /// <summary>The queue's messages, by the broker's own count; none where no message ever made the queue.</summary>
    private static async Task<long> CountInAsync(string queue)
    {
        using var http = AcInt37ProductionWiringTests.RabbitClient();
        using var response = await http.GetAsync($"api/queues/%2F/{Uri.EscapeDataString(queue)}?columns=messages");
        if (response.StatusCode == HttpStatusCode.NotFound)
            return 0;
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        // A queue made a moment ago has no count yet, and the broker answers an empty list in the object's place.
        return doc.RootElement is { ValueKind: JsonValueKind.Object } answer && answer.TryGetProperty("messages", out var messages) && messages.ValueKind == JsonValueKind.Number
            ? messages.GetInt64()
            : 0;
    }

    /// <summary>
    /// The queue's messages whose body names <paramref name="id"/>, looked at and left where they are. Not for a loop: each look is a delivery
    /// to a quorum queue, which gives up a message after a number of them.
    /// </summary>
    private static async Task<int> OwnInAsync(string queue, Guid id) =>
        (await GetAsync(queue, "ack_requeue_true")).Count(m => Names(m, id));

    /// <summary>The scenario's own messages out of the queue; every other one goes back as it was.</summary>
    private static async Task<List<(string Payload, string? Fault)>> TakeOwnAsync(string queue, Guid id)
    {
        var taken = await GetAsync(queue, "ack_requeue_false");
        foreach (var other in taken.Where(m => !Names(m, id)))
            await PutAsync(queue, other);
        return [.. taken.Where(m => Names(m, id)).Select(m => (Body(m), Fault(m)))];
    }

    /// <summary>
    /// As an operator replays a parked message, and AC-INT-37d: the scenario's own back to its consumer's queue, its headers kept; the ids of
    /// the messages moved.
    /// </summary>
    private static async Task<List<Guid>> MoveOwnBackAsync(string queue, Guid id)
    {
        var moved = new List<Guid>();
        foreach (var message in await GetAsync(Error(queue), "ack_requeue_false"))
        {
            var own = Names(message, id);
            await PutAsync(own ? queue : Error(queue), message);
            if (!own)
                continue;
            using var envelope = JsonDocument.Parse(Body(message));
            moved.Add(envelope.RootElement.GetProperty("messageId").GetGuid());
        }

        return moved;
    }

    private static async Task<List<JsonElement>> GetAsync(string queue, string acknowledge)
    {
        using var http = AcInt37ProductionWiringTests.RabbitClient();
        using var response = await http.PostAsJsonAsync($"api/queues/%2F/{Uri.EscapeDataString(queue)}/get",
            new { count = 200, ackmode = acknowledge, encoding = "auto", truncate = 5_000_000 });
        if (response.StatusCode == HttpStatusCode.NotFound)
            return [];
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return [.. doc.RootElement.EnumerateArray().Select(m => m.Clone())];
    }

    private static async Task PutAsync(string queue, JsonElement message)
    {
        using var http = AcInt37ProductionWiringTests.RabbitClient();
        using var response = await http.PostAsJsonAsync("api/exchanges/%2F/amq.default/publish", new
        {
            properties = message.GetProperty("properties"),
            routing_key = queue,
            payload = message.GetProperty("payload").GetString(),
            payload_encoding = message.GetProperty("payload_encoding").GetString()
        });
        response.EnsureSuccessStatusCode();
    }

    private static bool Names(JsonElement message, Guid id) => Body(message).Contains(id.ToString("D"), StringComparison.OrdinalIgnoreCase);

    private static string Body(JsonElement message)
    {
        var payload = message.GetProperty("payload").GetString() ?? "";
        return message.GetProperty("payload_encoding").GetString() == "base64" ? Encoding.UTF8.GetString(Convert.FromBase64String(payload)) : payload;
    }

    private static string? Fault(JsonElement message) =>
        message.GetProperty("properties").TryGetProperty("headers", out var headers) && headers.TryGetProperty("MT-Fault-Message", out var fault) ? fault.GetString() : null;

    private static async Task<bool> PollAsync(Func<Task<bool>> condition, TimeSpan window, TimeSpan? every = null)
    {
        var deadline = DateTime.UtcNow + window;
        do
        {
            if (await condition())
                return true;
            await Task.Delay(every ?? TimeSpan.FromSeconds(2));
        } while (DateTime.UtcNow < deadline);

        return await condition();
    }
}
