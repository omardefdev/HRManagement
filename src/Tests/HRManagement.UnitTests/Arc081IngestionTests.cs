using HRManagement.MessageContracts.Commands;
using HRManagement.MessageContracts.Events;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.CodeGeneration;
using HRManagement.SharedKernel.CodeGeneration;
using HRManagement.SharedKernel.Entities;
using HRManagement.TestSupport.Archive;
using HRManagement.TestSupport.CodeGeneration;
using HRManagement.TestSupport.Integration;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Moq;
using Records.Archive.Domain.Enums;
using Records.Archive.Domain.Services;
using Records.Archive.Infrastructure.Consumers;
using Records.Archive.Infrastructure.Data;
using Records.Archive.Infrastructure.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-81 (P-4 to P-6, G-ARC-01): one complete item per event — its key, class, retention, employee, unit, title, checklist and custody event —
/// answered for on the four kinds each time, and nothing saved when it cannot be complete.
/// </summary>
public sealed class Arc081IngestionTests : IDisposable
{
    private static readonly DateTime Day = new(2027, 3, 4, 9, 30, 0, DateTimeKind.Utc);
    private static readonly Guid Unit = Guid.Parse("a0000081-0000-4000-8000-000000000001");

    private readonly ArchiveDbContext _db = new(new DbContextOptionsBuilder<ArchiveDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly FakeHrCoreLookupClient _lookup = new();
    private readonly FakeCodeGenerationClient _codes = new();
    private readonly Guid _employee = Guid.NewGuid();
    private readonly List<object> _answers = [];
    private ArchiveSourceClassOptions _classes = ArchiveTestServices.Classes();

    public Arc081IngestionTests() => _lookup.Know(_employee, "موظف", Unit);

    public void Dispose() => _db.Dispose();

    private ArchiveIngestionService Ingestion => ArchiveTestServices.Ingestion(_db, _codes, _lookup, _classes);

    private Task ConsumeAsync<T>(IConsumer<T> consumer, T message)
        where T : class
    {
        var context = new Mock<ConsumeContext<T>> { DefaultValue = DefaultValue.Mock };
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        context.Setup(c => c.Publish<ITransactionArchived>(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((values, _) => _answers.Add(values))
            .Returns(Task.CompletedTask);
        return consumer.Consume(context.Object);
    }

    private static T Of<T>(object values, string member) => (T)values.GetType().GetProperty(member)!.GetValue(values)!;

    /// <summary>One event of a kind for the employee, with a word in every free text that must not reach the archive.</summary>
    private async Task PublishAsync(string sourceType, Guid source, Guid transaction)
    {
        const string secret = "نص-لا-يخرج";
        switch (sourceType)
        {
            case "hire":
                await ConsumeAsync(new HireCaseCompletedConsumer(Ingestion), Mock.Of<IHireCaseCompleted>(m =>
                    m.EmployeeId == _employee && m.ServiceTransactionId == source && m.CompletedAt == Day));
                break;
            case "separation":
                await ConsumeAsync(new SeparationCompletedConsumer(Ingestion), Mock.Of<ISeparationCompleted>(m =>
                    m.EmployeeId == _employee && m.SeparationRecordId == source && m.OccurredAt == Day && m.SeparationType == secret));
                break;
            case "leave-approval":
                await ConsumeAsync(new LeaveApprovedConsumer(Ingestion), Mock.Of<ILeaveApproved>(m =>
                    m.EmployeeId == _employee && m.LeaveRequestId == source && m.TransactionId == transaction && m.OccurredAt == Day && m.LeaveType == secret));
                break;
            case "advance-approval":
                await ConsumeAsync(new AdvanceApprovedConsumer(Ingestion), Mock.Of<IAdvanceApproved>(m =>
                    m.EmployeeId == _employee && m.AdvanceRequestId == source && m.TransactionId == transaction && m.OccurredAt == Day));
                break;
            case "complaint":
                await ConsumeAsync(new ComplaintResolvedArchiveConsumer(Ingestion), Mock.Of<IComplaintResolved>(m =>
                    m.ComplaintId == source && m.ResolvedAt == Day && m.Subject == secret && m.Resolution == secret));
                break;
            case "medical-recommendation":
                await ConsumeAsync(new MedicalRecommendationIssuedArchiveConsumer(Ingestion), Mock.Of<IMedicalRecommendationIssued>(m =>
                    m.EmployeeId == _employee && m.RecommendationId == source && m.IssuedAt == Day && m.RecommendationType == secret && m.Details == secret && m.SchemaVersion == 2));
                break;
            case "medical-decision":
                await ConsumeAsync(new MedicalDecisionIssuedArchiveConsumer(Ingestion), Mock.Of<IMedicalDecisionIssued>(m =>
                    m.EmployeeId == _employee && m.DecisionId == source && m.EffectiveDate == Day && m.MedicalRef == secret && m.Notes == secret && m.SchemaVersion == 1));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(sourceType));
        }
    }

    public static TheoryData<string, string, string, string, int, bool, bool> Kinds() => new()
    {
        { "hire", "HIRE", "ملف تعيين — 2027-03-04", "employee-file", 75, true, true },
        { "separation", "SEP", "ملف إنهاء خدمة — 2027-03-04", "employee-file", 75, true, true },
        { "leave-approval", "LEAVE", "قرار اعتماد إجازة — 2027-03-04", "administrative-decision", 30, true, true },
        { "advance-approval", "ADV", "قرار اعتماد سلفة — 2027-03-04", "administrative-decision", 30, true, true },
        { "complaint", "CMP", "ملف شكوى — 2027-03-04", "complaint-grievance", 10, false, false },
        { "medical-recommendation", "MEDREC", "توصية طبية — 2027-03-04", "employee-file", 75, true, false },
        { "medical-decision", "MEDDEC", "قرار لجنة طبية — 2027-03-04", "employee-file", 75, true, false },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task An_event_makes_one_complete_item(string sourceType, string prefix, string title, string recordClass, int years, bool hasEmployee, bool isAnswered)
    {
        var source = Guid.NewGuid();
        var transaction = sourceType == "hire" ? source : Guid.NewGuid();

        await PublishAsync(sourceType, source, transaction);
        await PublishAsync(sourceType, source, transaction);

        var item = Assert.Single(await _db.ArchiveItems.Include(i => i.Classification).ToListAsync());
        Assert.Equal((sourceType, source, title), (item.SourceType, item.SourceId!.Value, item.Title));
        Assert.Equal((recordClass, years), (item.Classification!.Code, item.RetentionPeriodYears!.Value));
        Assert.Equal((hasEmployee ? _employee : (Guid?)null, hasEmployee ? Unit : (Guid?)null), (item.EmployeeId, item.OrgUnitId));
        Assert.Equal(ArchiveSourceTypes.Find(sourceType)!.StorageLocation, item.StorageLocation);

        // The number is asked for once, with the kind's prefix.
        Assert.Contains(prefix, Assert.Single(_codes.Requests).Facts.Values);

        // The checklist under the item's id, two steps done with the reference; one custody event with it.
        var steps = await _db.ArchiveChecklists.ToListAsync();
        Assert.All(steps, s => Assert.Equal(item.Id, s.CorrelationId));
        Assert.Equal(Enum.GetValues<ArchiveChecklistStep>().Length, steps.Count);
        Assert.Equal([ArchiveChecklistStep.Classified, ArchiveChecklistStep.Ingested], steps.Where(s => s.IsCompleted).Select(s => s.Step).Order());
        Assert.All(steps.Where(s => s.IsCompleted), s => Assert.Equal(item.ReferenceNumber, s.EvidenceRef));
        var custody = Assert.Single(await _db.CustodyEvents.ToListAsync());
        Assert.Equal((item.Id, "Ingested", item.ReferenceNumber), (custody.ArchiveItemId, custody.Action, custody.EvidenceRef));

        // Each delivery is answered with the item's reference, for the four kinds only; a separation has no transaction to name.
        Assert.Equal(isAnswered ? 2 : 0, _answers.Count);
        Assert.All(_answers, a =>
        {
            Assert.Equal(item.ReferenceNumber, Of<string>(a, "ArchiveRef"));
            Assert.Equal((sourceType, source), (Of<string>(a, "SourceType"), Of<Guid?>(a, "SourceId")!.Value));
            Assert.Equal(sourceType == "separation" ? Guid.Empty : transaction, Of<Guid>(a, "TransactionId"));
            Assert.Equal(item.CreatedAt, Of<DateTime>(a, "ArchivedAt"));
        });
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task No_id_and_no_text_is_in_a_title_or_the_custody_event(string sourceType, string prefix, string title, string recordClass, int years, bool hasEmployee, bool isAnswered)
    {
        _ = (prefix, title, recordClass, years, hasEmployee, isAnswered);
        var source = Guid.NewGuid();
        await PublishAsync(sourceType, source, Guid.NewGuid());

        var item = await _db.ArchiveItems.SingleAsync();
        var custody = await _db.CustodyEvents.SingleAsync();
        var written = string.Join('|', item.Title, item.ReferenceNumber, custody.Action, custody.EvidenceRef);
        foreach (var kept in new[] { _employee.ToString(), _employee.ToString("N"), source.ToString(), source.ToString("N"), "نص-لا-يخرج" })
            Assert.DoesNotContain(kept, written, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_type_with_no_row_is_refused_with_its_reason_and_nothing_is_saved()
    {
        _classes = new ArchiveSourceClassOptions { SourceClasses = { ["hire"] = "employee-file" } };
        var noRow = await Assert.ThrowsAsync<InvalidOperationException>(() => PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid()));
        Assert.Equal("لا فئة أرشيف مربوطة بنوع المصدر «leave-approval»", noRow.Message);

        _classes = new ArchiveSourceClassOptions { SourceClasses = { ["leave-approval"] = "payroll-run" } };
        await Assert.ThrowsAsync<InvalidOperationException>(() => PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid()));

        var unknown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Ingestion.ArchiveSourceAsync(new ArchiveSourceEvent("training-certificate", Guid.NewGuid(), _employee, Day, "test"), Mock.Of<IPublishEndpoint>(), default));
        Assert.Equal("لا فئة أرشيف مربوطة بنوع المصدر «training-certificate»", unknown.Message);

        Assert.Equal((0, 0), (await _db.ArchiveItems.CountAsync(), await _db.DocumentClassifications.CountAsync()));
        Assert.Empty(_codes.Requests);
        Assert.Empty(_answers);
    }

    [Fact]
    public async Task An_agencys_own_row_of_the_class_is_used_with_its_years()
    {
        var own = new Records.Archive.Domain.Entities.DocumentClassification { Code = "administrative-decision", NameAr = "قرارات الجهة", RetentionYears = 40 };
        _db.DocumentClassifications.Add(own);
        await _db.SaveChangesAsync();

        await PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid());

        var item = await _db.ArchiveItems.SingleAsync();
        Assert.Equal((own.Id, 40), (item.ClassificationId!.Value, item.RetentionPeriodYears!.Value));
        Assert.Equal(1, await _db.DocumentClassifications.CountAsync());
    }

    [Fact]
    public async Task HR_Core_that_gives_no_number_or_no_unit_throws_and_nothing_is_saved()
    {
        _codes.GenerateHandler = _ => new CodeGenerationResult { Code = "" };
        await Assert.ThrowsAsync<CodeGenerationUnavailableException>(() => PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid()));
        _db.ChangeTracker.Clear();

        var asked = _codes.Requests.Count;
        _lookup.Unavailable = true;
        var noUnit = await Assert.ThrowsAsync<ArchiveEmployeeUnitUnavailableException>(() => PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid()));
        Assert.DoesNotContain(_employee.ToString(), noUnit.Message, StringComparison.OrdinalIgnoreCase);
        // The bus sends InvalidOperationException and ArgumentException to _error at once; this one it retries.
        Assert.Equal(typeof(Exception), typeof(ArchiveEmployeeUnitUnavailableException).BaseType);
        // No number was spent on an item that could not be made.
        Assert.Equal(asked, _codes.Requests.Count);
        _db.ChangeTracker.Clear();

        Assert.Equal(0, await _db.ArchiveItems.CountAsync());
        Assert.Equal(0, await _db.CustodyEvents.CountAsync());
        Assert.Empty(_answers);
    }

    [Fact]
    public async Task An_employee_with_no_snapshot_is_asked_for_once_and_one_HR_Core_does_not_know_has_no_unit()
    {
        await PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid());
        await PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid());
        Assert.Single(_lookup.Requests);
        Assert.Equal(Unit, (await _db.EmployeeOrgUnitSnapshots.SingleAsync(s => s.EmployeeId == _employee)).PrimaryOrgUnitId);

        var stranger = Guid.NewGuid();
        await Ingestion.ArchiveSourceAsync(new ArchiveSourceEvent("medical-decision", Guid.NewGuid(), stranger, Day, "test"), Mock.Of<IPublishEndpoint>(), default);
        var item = await _db.ArchiveItems.SingleAsync(i => i.EmployeeId == stranger);
        Assert.Null(item.OrgUnitId);
        Assert.False(await _db.EmployeeOrgUnitSnapshots.AnyAsync(s => s.EmployeeId == stranger));
    }

    [Fact]
    public async Task No_unit_is_not_kept_as_an_answer_so_the_unit_he_is_given_later_is_found()
    {
        // Two employees HR.Core knows without a unit: one the archive never met, one it met at his creation.
        var met = Guid.NewGuid();
        _lookup.Know(_employee, "موظف").Know(met, "موظف");
        _db.EmployeeOrgUnitSnapshots.Add(new EmployeeOrgUnitSnapshot { EmployeeId = met });
        await _db.SaveChangesAsync();
        Task ArchiveAsync(Guid employee) =>
            Ingestion.ArchiveSourceAsync(new ArchiveSourceEvent("leave-approval", Guid.NewGuid(), employee, Day, "test"), Mock.Of<IPublishEndpoint>(), default);
        foreach (var employee in new[] { _employee, met })
        {
            await ArchiveAsync(employee);
            Assert.Null((await _db.ArchiveItems.SingleAsync(i => i.EmployeeId == employee)).OrgUnitId);
        }

        Assert.False(await _db.EmployeeOrgUnitSnapshots.AnyAsync(s => s.EmployeeId == _employee));

        // HR.Core gives both a unit on its form, which publishes nothing: the next event finds it.
        _lookup.Know(_employee, "موظف", Unit).Know(met, "موظف", Unit);
        foreach (var employee in new[] { _employee, met })
        {
            await ArchiveAsync(employee);
            Assert.Equal(1, await _db.ArchiveItems.CountAsync(i => i.EmployeeId == employee && i.OrgUnitId == Unit));
            Assert.Equal(Unit, (await _db.EmployeeOrgUnitSnapshots.SingleAsync(s => s.EmployeeId == employee)).PrimaryOrgUnitId);
        }
    }

    [Fact]
    public async Task The_archives_snapshots_follow_a_creation_a_transfer_and_a_units_change_and_an_item_keeps_its_own_unit()
    {
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await ConsumeAsync(new EmployeeCreatedConsumer(_db), Mock.Of<IEmployeeCreated>(m => m.EmployeeId == _employee && m.PrimaryOrgUnitId == first && m.TenantId == null));
        await PublishAsync("leave-approval", Guid.NewGuid(), Guid.NewGuid());
        Assert.Empty(_lookup.Requests);

        await ConsumeAsync(new TransferExecutedConsumer(_db), Mock.Of<ITransferExecuted>(m => m.EmployeeId == _employee && m.FromOrgUnitId == first && m.ToOrgUnitId == second));
        Assert.Equal(second, (await _db.EmployeeOrgUnitSnapshots.SingleAsync()).PrimaryOrgUnitId);
        Assert.Equal(first, (await _db.ArchiveItems.SingleAsync()).OrgUnitId);

        Task ChangeAsync(string path, bool deleted = false) => ConsumeAsync(new OrgUnitChangedConsumer(_db),
            Mock.Of<IOrgUnitChanged>(m => m.OrgUnitId == second && m.ParentId == first && m.Code == "BR" && m.NameAr == "فرع" && m.MaterializedPath == path && m.IsDeleted == deleted));
        await ChangeAsync("/1/2/");
        await ChangeAsync("/1/3/");
        var unit = await _db.OrgUnitSnapshots.SingleAsync();
        Assert.Equal((second, first, "/1/3/"), (unit.Id, unit.ParentId, unit.MaterializedPath));
        await ChangeAsync("/1/3/", deleted: true);
        await ChangeAsync("/1/3/", deleted: true);
        Assert.Equal(0, await _db.OrgUnitSnapshots.CountAsync());
    }

    [Fact]
    public async Task A_message_without_its_records_id_is_refused_with_that_reason()
    {
        var separation = await Assert.ThrowsAsync<InvalidOperationException>(() => ConsumeAsync(new SeparationCompletedConsumer(Ingestion),
            Mock.Of<ISeparationCompleted>(m => m.EmployeeId == _employee && m.SeparationRecordId == null)));
        Assert.Contains("بلا معرّف سجلها", separation.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ConsumeAsync(new MedicalDecisionIssuedArchiveConsumer(Ingestion),
            Mock.Of<IMedicalDecisionIssued>(m => m.EmployeeId == _employee && m.CorrelationId == "بلا معرّف" && m.SchemaVersion == 1)));
        Assert.Equal(0, await _db.ArchiveItems.CountAsync());
    }

    [Fact]
    public async Task A_decision_from_before_PLAN_78_is_known_by_its_reports_id()
    {
        var report = Guid.NewGuid();
        await ConsumeAsync(new MedicalDecisionIssuedArchiveConsumer(Ingestion), Mock.Of<IMedicalDecisionIssued>(m =>
            m.EmployeeId == _employee && m.CorrelationId == report.ToString() && m.EffectiveDate == Day && m.SchemaVersion == 1));
        // The same decision, named by its own id since PLAN-78 (the approved report's).
        await PublishAsync("medical-decision", report, Guid.Empty);
        Assert.Equal(report, Assert.Single(await _db.ArchiveItems.ToListAsync()).SourceId);
    }

    [Fact]
    public async Task A_revised_decision_adds_one_entry_with_its_day_and_an_unknown_one_adds_nothing()
    {
        var decision = Guid.NewGuid();
        await PublishAsync("medical-decision", decision, Guid.Empty);
        IMedicalDecisionRevised Revised(Guid original) => Mock.Of<IMedicalDecisionRevised>(m => m.OriginalDecisionId == original
            && m.RevisionId == Guid.NewGuid() && m.EmployeeId == _employee && m.RevisedAt == Day.AddDays(3) && m.OriginalMedicalRef == "COMPENSATION" && m.SchemaVersion == 1);

        await ConsumeAsync(new MedicalDecisionRevisedArchiveConsumer(_db), Revised(decision));
        await ConsumeAsync(new MedicalDecisionRevisedArchiveConsumer(_db), Revised(decision));
        await ConsumeAsync(new MedicalDecisionRevisedArchiveConsumer(_db), Revised(Guid.NewGuid()));

        var entry = Assert.Single(await _db.ArchiveIndexEntries.ToListAsync());
        Assert.Equal("روجع القرار في 2027-03-07", entry.Summary);
        Assert.Equal((await _db.ArchiveItems.SingleAsync()).Id, entry.ArchiveItemId);
    }

    [Fact]
    public async Task The_sagas_staged_checklist_becomes_the_items_and_a_late_command_stages_nothing()
    {
        var transaction = Guid.NewGuid();
        Task PartyAsync(bool compensate = false) => ConsumeAsync(new HirePartyAckConsumer(_db), Mock.Of<IExecuteHireParty>(m =>
            m.ServiceTransactionId == transaction && m.EmployeeId == _employee && m.Party == ProcessParties.Archive && m.Compensate == compensate));

        await PartyAsync();
        var staged = await _db.ArchiveChecklists.AsNoTracking().Select(c => c.Id).ToListAsync();
        Assert.NotEmpty(staged);

        await PublishAsync("hire", transaction, transaction);
        await PartyAsync();
        await PartyAsync(compensate: true);

        var item = await _db.ArchiveItems.SingleAsync();
        var steps = await _db.ArchiveChecklists.ToListAsync();
        Assert.Equal(staged.Order(), steps.Select(s => s.Id).Order());
        Assert.All(steps, s => Assert.Equal(item.Id, s.CorrelationId));
        Assert.Equal(item.ReferenceNumber, steps.Single(s => s.Step == ArchiveChecklistStep.Classified).EvidenceRef);
    }
}
