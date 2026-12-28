using System.Net;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-81 (P-10, G-ARC-04): what the archive's forms do under the page — an item's class, employee and reference; one way to lend; a digital
/// file's size and SHA-256 from the file store alone, only after a clean scan, with a custody event for each change and a proof that proves.
/// </summary>
public sealed class Arc081FormsTests : IDisposable
{
    private static readonly Guid Unit = Guid.Parse("a0000081-0000-4000-8000-000000000001");
    private readonly ArchiveDbContext _db = new(new DbContextOptionsBuilder<ArchiveDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly FakeCodeGenerationClient _codes = new();
    private readonly FakeHrCoreLookupClient _lookup = new();
    private readonly Mock<IFileReferenceReader> _store = new();
    private readonly Mock<IFileReferenceClient> _references = new();
    private readonly Guid _person = Guid.NewGuid();
    private readonly DocumentClassification _class = new() { Code = "PERSONNEL", NameAr = "ملفات الموظفين", RetentionYears = 30 };

    public Arc081FormsTests()
    {
        _db.DocumentClassifications.Add(_class);
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private ArchiveManualItems Items => new(_db, _codes, new ArchiveEmployeeUnits(_db, _lookup));

    private ArchiveDigitalFiles Files => new(_db, _store.Object, _references.Object, NullLogger<ArchiveDigitalFiles>.Instance);

    private ArchiveItemDetails Details(string? reference = null, Guid? employee = null, ArchiveFormat format = ArchiveFormat.Physical) =>
        new("  إضبارة قديمة ", reference, _class.Id, " رف 3 ", format, employee);

    private async Task<ArchiveItem> ItemAsync() => (await Items.CreateAsync(Details($"R-{Guid.NewGuid():N}"), _person, default)).Item!;

    private void StoreAnswers(Guid file, long? size, string? sha, string? scan) =>
        _store.Setup(s => s.RegisterAndReadAsync(file, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new FileReferenceAnswer(size, sha, scan));

    private static string Sha(string of) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(of)));

    private Task<List<string>> CustodyAsync(ArchiveItem item) =>
        _db.CustodyEvents.Where(c => c.ArchiveItemId == item.Id && c.Action != "Ingested").OrderBy(c => c.OccurredAt).Select(c => $"{c.Action} {c.EvidenceRef}").ToListAsync();

    [Fact]
    public async Task A_new_item_takes_its_classs_retention_the_employees_unit_and_the_next_number_with_its_checklist_and_custody_event()
    {
        var employee = Guid.NewGuid();
        _lookup.Know(employee, "موظف", Unit);
        _codes.GenerateHandler = r => new CodeGenerationResult { Code = "ARC-GEN-2026-00001" };
        var (item, refusal) = await Items.CreateAsync(Details(employee: employee), _person, default);

        Assert.Null(refusal);
        Assert.Equal(("إضبارة قديمة", "ARC-GEN-2026-00001", 30, "رف 3", employee, Unit),
            (item!.Title, item.ReferenceNumber, item.RetentionPeriodYears!.Value, item.StorageLocation, item.EmployeeId!.Value, item.OrgUnitId!.Value));
        Assert.Null(item.SourceType);
        Assert.Contains(Assert.Single(_codes.Requests).Facts.Values, v => v == ArchiveReferenceFactory.ManualPrefix);
        var steps = await _db.ArchiveChecklists.Where(c => c.CorrelationId == item.Id).ToListAsync();
        Assert.Equal(7, steps.Count);
        Assert.Equal([ArchiveChecklistStep.Classified, ArchiveChecklistStep.Ingested], steps.Where(s => s.IsCompleted).Select(s => s.Step).Order());
        Assert.Equal(("Ingested", _person), (await _db.CustodyEvents.Select(c => new { c.Action, c.ActorUserId }).SingleAsync()) is var c ? (c.Action, c.ActorUserId!.Value) : default);
    }

    [Fact]
    public async Task What_a_form_cannot_say_is_refused_beside_its_field_and_spends_no_number()
    {
        var kept = await ItemAsync();
        var (_, taken) = await Items.CreateAsync(Details($" {kept.ReferenceNumber} "), _person, default);
        Assert.Equal(new ArchiveFormRefusal("ReferenceNumber", ArchiveManualItems.ReferenceTakenMessage), taken);

        var (_, noClass) = await Items.CreateAsync(Details() with { ClassificationId = Guid.NewGuid() }, _person, default);
        Assert.Equal(new ArchiveFormRefusal("ClassificationId", ArchiveManualItems.ClassRequiredMessage), noClass);
        var bare = new DocumentClassification { Code = "BARE", NameAr = "بلا مدة" };
        _db.DocumentClassifications.Add(bare);
        await _db.SaveChangesAsync();
        var (_, noPlan) = await Items.CreateAsync(Details(format: ArchiveFormat.Digital) with { ClassificationId = bare.Id }, _person, default);
        Assert.Equal(new ArchiveFormRefusal("ClassificationId", ArchiveManualItems.ClassWithoutPlanMessage), noPlan);

        var (_, nobody) = await Items.CreateAsync(Details(employee: Guid.NewGuid()), _person, default);
        Assert.Equal(new ArchiveFormRefusal("EmployeeId", ArchiveManualItems.EmployeeUnknownMessage), nobody);
        Assert.Empty(_codes.Requests);

        _codes.GenerateHandler = _ => throw new CodeGenerationUnavailableException(CodeEntityKind.ArchiveReference, 503, "down");
        var (_, noNumber) = await Items.CreateAsync(Details(), _person, default);
        Assert.Equal(new ArchiveFormRefusal("ReferenceNumber", ArchiveManualItems.ReferenceUnavailableMessage), noNumber);
        Assert.Equal(1, await _db.ArchiveItems.CountAsync());
    }

    [Fact]
    public async Task An_edit_changes_what_it_offers_and_neither_the_retention_nor_the_employee()
    {
        var other = await ItemAsync();
        var item = await ItemAsync();
        item.RetentionPeriodYears = 60;
        item.EmployeeId = _person;
        await _db.SaveChangesAsync();

        Assert.Equal(ArchiveManualItems.ReferenceTakenMessage, (await Items.EditAsync(item, Details(other.ReferenceNumber), default))!.Message);
        Assert.Null(await Items.EditAsync(item, Details("R-NEW", employee: Guid.NewGuid(), format: ArchiveFormat.Digital), default));
        Assert.Equal(("R-NEW", ArchiveFormat.Digital, 60, _person), (item.ReferenceNumber, item.Format, item.RetentionPeriodYears!.Value, item.EmployeeId!.Value));
    }

    [Fact]
    public async Task A_loan_is_refused_under_a_hold_and_its_state_follows_its_dates()
    {
        var item = await ItemAsync();
        var loans = new ArchiveLoans(_db);
        var today = DateTime.UtcNow.Date;
        Assert.Equal(ArchiveLoans.BorrowerRequiredMessage, (await loans.LendAsync(item.Id, " ", today, today.AddDays(5), default)).Refusal!.Message);
        Assert.Equal(ArchiveLoans.DatesMessage, (await loans.LendAsync(item.Id, "قسم", today, today.AddDays(-1), default)).Refusal!.Message);
        var (loan, _) = await loans.LendAsync(item.Id, "قسم", today, today.AddDays(5), default);
        Assert.Equal(LoanStatus.OnLoan, loan!.Status);

        Assert.Null(await loans.EditAsync(loan, "قسم", today.AddDays(-9), today.AddDays(-2), null, default));
        Assert.Equal(LoanStatus.Overdue, loan.Status);
        Assert.Null(await loans.EditAsync(loan, "قسم", today.AddDays(-9), today.AddDays(-2), today, default));
        Assert.Equal((LoanStatus.Returned, item.Id), (loan.Status, loan.ArchiveItemId));

        ArchiveRetentionRules.PlaceHold(item, null);
        Assert.Equal("حجز قانوني", item.LegalHoldReason);
        await _db.SaveChangesAsync();
        Assert.Equal(ArchiveLoans.UnderHoldMessage, (await loans.LendAsync(item.Id, "قسم", today, today.AddDays(5), default)).Refusal!.Message);
        Assert.Equal(1, await _db.LoanRecords.CountAsync());
    }

    [Fact]
    public async Task A_digital_files_size_and_checksum_are_the_stores_and_the_checksum_waits_for_a_clean_scan()
    {
        var item = await ItemAsync();
        var (clean, pending, refused, gone) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        StoreAnswers(clean, 1200, Sha("clean"), "Clean");
        // A store that already knows a checksum before the scan ends: the scan may rewrite the file, so it is not written down.
        StoreAnswers(pending, 900, Sha("early"), "PendingScan");
        StoreAnswers(refused, 900, null, "Infected");
        _store.Setup(s => s.RegisterAndReadAsync(gone, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("no", null, HttpStatusCode.NotFound));

        var (first, _) = await Files.AddAsync(item.Id, clean, _person, default);
        Assert.Equal((1200L, Sha("clean")), (first!.FileSizeBytes!.Value, first.Checksum));
        var (second, _) = await Files.AddAsync(item.Id, pending, _person, default);
        Assert.Equal((900L, null), (second!.FileSizeBytes!.Value, second.Checksum));

        Assert.Equal(ArchiveDigitalFiles.RefusedByScanMessage, (await Files.AddAsync(item.Id, refused, _person, default)).Refusal!.Message);
        _references.Verify(r => r.ReleaseReferenceAsync(refused, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(ArchiveDigitalFiles.NotFoundMessage, (await Files.AddAsync(item.Id, gone, _person, default)).Refusal!.Message);
        Assert.Equal(ArchiveDigitalFiles.FileRequiredMessage, (await Files.AddAsync(item.Id, null, _person, default)).Refusal!.Message);
        Assert.Equal(2, await _db.DigitalFileRecords.CountAsync());
        Assert.Equal([$"DigitalFileLinked sha256:{Sha("clean")}", "DigitalFileLinked pending-scan"], await CustodyAsync(item));
    }

    [Fact]
    public async Task The_proof_waits_for_every_scan_then_is_the_sha256_of_the_ordered_list_and_ends_with_the_next_change()
    {
        var item = await ItemAsync();
        Assert.Equal(ArchiveDigitalFiles.NothingToAttestMessage, await Files.AttestAsync(item, _person, default));
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        StoreAnswers(a, 10, null, "PendingScan");
        StoreAnswers(b, 20, null, "PendingScan");
        StoreAnswers(c, 30, Sha("c"), "Clean");
        var (first, _) = await Files.AddAsync(item.Id, a, _person, default);
        var (second, _) = await Files.AddAsync(item.Id, b, _person, default);

        // One scan is done: its checksum is kept, and the proof still waits for the other.
        StoreAnswers(a, 11, Sha("a"), "Clean");
        Assert.Equal(ArchiveDigitalFiles.NotYetScannedMessage, await Files.AttestAsync(item, _person, default));
        Assert.Equal((11L, Sha("a"), null, null), (first!.FileSizeBytes!.Value, first.Checksum, second!.Checksum, item.CompletenessAttestation));

        StoreAnswers(b, 20, null, "Quarantined");
        Assert.Equal(ArchiveDigitalFiles.OneRefusedMessage, await Files.AttestAsync(item, _person, default));
        StoreAnswers(b, 21, Sha("b"), "Clean");
        Assert.Null(await Files.AttestAsync(item, _person, default));
        var expected = Sha(string.Join("|", new[] { first, second }.OrderBy(f => f.Id).Select(f => $"{f.Id:N}:{f.Checksum}:{f.FileId:N}")));
        Assert.Equal(expected, item.CompletenessAttestation);

        // Another file in the record: the old one is given back, the record keeps its item, and the proof must be given again.
        Assert.Null(await Files.ReplaceAsync(second, c, _person, default));
        Assert.Equal((c, Sha("c"), item.Id, null), (second.FileId!.Value, second.Checksum, second.ArchiveItemId, item.CompletenessAttestation));
        _references.Verify(r => r.ReleaseReferenceAsync(b, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        await Files.RemoveAsync(first, _person, default);
        _references.Verify(r => r.ReleaseReferenceAsync(a, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(
            ["DigitalFileLinked pending-scan", "DigitalFileLinked pending-scan", $"CompletenessAttested {expected}", $"DigitalFileReplaced sha256:{Sha("c")}", $"DigitalFileRemoved sha256:{Sha("a")}"],
            await CustodyAsync(item));
        Assert.Equal(second.Id, (await _db.DigitalFileRecords.SingleAsync()).Id);
    }
}
