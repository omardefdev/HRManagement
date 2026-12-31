using System.Text;
using ClosedXML.Excel;
using HR.Contracts.Application.Services;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HR.Contracts.Infrastructure.Data;
using HR.Contracts.Infrastructure.Repositories;
using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using HRManagement.SharedKernel.Imports;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-71 (§4, P-7, D-LVA-6): the opening file by two people — each faulty row named by its line in the dry run, which writes nothing but
/// the import's record; the apply only by a second person, of a clean dry run, with the same file (its SHA-256); new balances with Opening
/// lines, and a balance the accrual made brought to the file's numbers; once per agency and year — a second apply is refused by name and
/// adds nothing; the file read as data within its limits.
/// </summary>
public sealed class Lva071OpeningImportTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ContractsDbContext _db;
    private readonly ContractsRepository _repository;
    private readonly Guid _uploader = Guid.NewGuid();
    private readonly Guid _checker = Guid.NewGuid();
    private readonly Guid _known = Guid.NewGuid();
    private readonly Guid _accrued = Guid.NewGuid();
    private readonly Guid _byHash = Guid.NewGuid();
    private readonly Guid _numbered = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private const string Hash = "a3f1c0ffee";

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Directory(IReadOnlyList<InServiceEmployee> employees) : IHrCoreServiceRecordClient
    {
        public Task<ServiceRecordLookup> GetAsync(Guid employeeId, DateOnly? asOf, CancellationToken ct = default) =>
            Task.FromResult(ServiceRecordLookup.Refused(HrCoreServiceRecordClient.NotFoundMessage));

        public Task<InServiceLookup> ListInServiceAsync(int skip, int take, CancellationToken ct = default) =>
            Task.FromResult(new InServiceLookup(new InServiceEmployeesPage(employees.Skip(skip).Take(take).ToList(), employees.Count, skip, take), null));
    }

    public Lva071OpeningImportTests()
    {
        _connection.Open();
        _db = new ContractsDbContext(new DbContextOptionsBuilder<ContractsDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _repository = new ContractsRepository(_db);
        _db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Annual, MaxDaysPerYear = 30, UsesBalance = true });
        _db.LeavePolicies.Add(new LeavePolicy { LeaveType = LeaveType.Sick, MaxDaysPerYear = 15, UsesBalance = false });
        _db.SaveChanges();
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private LeaveOpeningBalanceImport Service(int maxRows = 20_000, int maxBytes = 2 * 1024 * 1024) =>
        new(_repository,
            new Directory([new(_known, new DateOnly(2010, 1, 1), "Active"), new(_accrued, new DateOnly(2012, 1, 1), "Active"),
                new(_byHash, new DateOnly(2015, 1, 1), "OnLeave", Hash),
                new(_numbered, new DateOnly(2016, 1, 1), "Active", ImportNationalId.Hash(NumberInService)),
                new(_other, new DateOnly(2016, 1, 1), "Active", ImportNationalId.Hash(OtherNumber))]),
            Options.Create(new LeaveOpeningImportOptions { MaxRows = maxRows, MaxBytes = maxBytes, BatchSize = 2 }),
            new FixedTime(new DateTimeOffset(2027, 2, 10, 8, 0, 0, TimeSpan.Zero)));

    private static readonly Func<Guid, bool> Everyone = _ => true;

    private static byte[] Csv(params string[] lines) => Encoding.UTF8.GetBytes(string.Join("\r\n", lines));

    private byte[] GoodFile() => Csv(
        "employee_id,national_id_hash,leave_type,year,entitlement,used",
        $"{_known:D},,Annual,2027,30,4",
        $"{_accrued:D},,Annual,2027,25,10",
        $",{Hash},Annual,2027,28,0");

    [Fact]
    public async Task The_dry_run_names_every_faulty_row_and_writes_only_its_record()
    {
        var unknown = Guid.NewGuid();
        var file = Csv(
            "employee_id,national_id_hash,leave_type,year,entitlement,used",
            $"{unknown:D},,Annual,2027,30,0",
            $"{_known:D},,Sick,2027,15,0",
            $"{_known:D},,Annual,2025,30,0",
            $"{_known:D},,Annual,2027,30,31",
            $"{_known:D},,Annual,2027,400,0",
            $"{_accrued:D},,Annual,2026,30,0",
            $"{_known:D},,Annual,2027,30,0",
            $"{_known:D},,Annual,2027,20,0",
            ",unknown-hash,Annual,2027,30,0");

        var result = await Service().DryRunAsync("opening.csv", file, _uploader, Everyone, CancellationToken.None);

        Assert.False(result.Clean);
        Assert.Equal(
        [
            "السطر 2: الموظف غير معروف في هذه الجهة أو ليس في الخدمة.",
            "السطر 3: نوع الإجازة غير معروف أو لا يُحتسب من رصيد سنوي.",
            "السطر 4: السنة يجب أن تكون الحالية أو السابقة.",
            "السطر 5: الاستحقاق بين 0 و366 يوماً، والمستخدم بين 0 والاستحقاق.",
            "السطر 6: الاستحقاق بين 0 و366 يوماً، والمستخدم بين 0 والاستحقاق.",
            "السطر 7: الملف لسنة واحدة فقط.",
            "السطر 9: الموظف ونوع الإجازة مكرّران في الملف.",
            "السطر 10: الموظف غير معروف في هذه الجهة أو ليس في الخدمة.",
        ], result.Errors);
        Assert.Equal(0, await _db.LeaveBalances.CountAsync());
        var record = await _db.LeaveOpeningImports.AsNoTracking().SingleAsync();
        Assert.Equal((LeaveOpeningImportState.Rejected, 9, 8, LeaveOpeningBalanceImport.Sha256Hex(file), _uploader),
            (record.State, record.RowCount, record.ErrorCount, record.FileSha256, record.UploadedBy));
        // A rejected dry run can never be applied.
        Assert.Equal(LeaveOpeningBalanceImport.NotReady, (await Service().ApplyAsync(record.Id, file, _checker, Everyone, CancellationToken.None)).Refusal);
    }

    // ---- PLAN-82 (P-8): the same file as an Excel sheet with the national number ----

    private const string NumberInService = "01010000017";
    private const string OtherNumber = "01010000025";

    /// <summary>The template the page gives, with the rows written under its headings.</summary>
    private async Task<byte[]> SheetAsync(params object?[][] rows)
    {
        using var template = new MemoryStream(await Service().BuildTemplateAsync(CancellationToken.None));
        using var workbook = new XLWorkbook(template);
        var sheet = workbook.Worksheet(AgencySheets.OpeningBalances.Sheet.Name);
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] is { } value)
                    sheet.Cell(r + 2, c + 1).Value = XLCellValue.FromObject(value);
        using var filled = new MemoryStream();
        workbook.SaveAs(filled);
        return filled.ToArray();
    }

    [Fact]
    public async Task A_sheet_with_national_numbers_is_applied_as_a_csv_is_and_the_number_is_kept_nowhere()
    {
        var file = await SheetAsync([NumberInService, "سنويه", "2027", 28, 3], [OtherNumber, "سنوية", 2027, "٣٠", 0]);
        var dry = await Service().DryRunAsync("أرصدة.xlsx", file, _uploader, Everyone, CancellationToken.None);
        Assert.True(dry.Clean, dry.Refusal + string.Join('\n', dry.Errors));
        Assert.Equal(LeaveOpeningBalanceImport.UploaderCannotApply, (await Service().ApplyAsync(dry.ImportId!.Value, file, _uploader, Everyone, CancellationToken.None)).Refusal);

        var applied = await Service().ApplyAsync(dry.ImportId.Value, file, _checker, Everyone, CancellationToken.None);

        Assert.Equal((true, 2, 0), (applied.Clean, applied.Made, applied.Adjusted));
        _db.ChangeTracker.Clear();
        var balances = await _db.LeaveBalances.AsNoTracking().ToDictionaryAsync(b => b.EmployeeId, b => (b.TotalEntitlement, b.Used, b.Year));
        Assert.Equal((28, 3, 2027), balances[_numbered]);
        Assert.Equal((30, 0, 2027), balances[_other]);
        var record = await _db.LeaveOpeningImports.AsNoTracking().SingleAsync();
        Assert.DoesNotContain(NumberInService, System.Text.Json.JsonSerializer.Serialize(record), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_faulty_sheet_names_each_row_as_excel_numbers_it_and_repeats_no_value()
    {
        var file = await SheetAsync(
            [NumberInService, "سنوية", "2027", 28, 3],
            [1010000025, "سنوية", "2027", 30, 0],
            ["09999999999", "سنوية", "2027", 30, 0],
            [OtherNumber, "مرضية", "2027", 30, 0],
            [OtherNumber, "سنوية", "2027", null, 0],
            [OtherNumber, "سنوية", "2027", 30, 31]);

        var result = await Service().DryRunAsync("opening.xlsx", file, _uploader, Everyone, CancellationToken.None);

        Assert.Equal(
        [
            $"السطر 3: {ImportNationalId.TenDigitsMessage}",
            "السطر 4: الموظف غير معروف في هذه الجهة أو ليس في الخدمة.",
            "السطر 5: نوع الإجازة غير معروف أو لا يُحتسب من رصيد سنوي.",
            $"السطر 6: الاستحقاق: {ExcelSheetReader.MissingReason}",
            "السطر 7: الاستحقاق بين 0 و366 يوماً، والمستخدم بين 0 والاستحقاق.",
        ], result.Errors);
        Assert.DoesNotContain(OtherNumber, (await _db.LeaveOpeningImports.AsNoTracking().SingleAsync()).Errors!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_template_lists_the_types_with_a_balance_and_the_two_years_and_a_wrong_workbook_is_refused_by_name()
    {
        var bytes = await Service().BuildTemplateAsync(CancellationToken.None);
        Assert.InRange(bytes.Length, 1, new LeaveOpeningImportOptions().MaxBytes / 4);
        using (var workbook = new XLWorkbook(new MemoryStream(bytes)))
        {
            var text = workbook.Worksheets.SelectMany(s => s.CellsUsed()).Select(c => c.GetString()).ToList();
            Assert.Contains("سنوية", text);
            Assert.DoesNotContain("مرضية", text);
            Assert.Contains("2026", text);
            Assert.Contains("2027", text);
            Assert.DoesNotContain("2025", text);
        }

        Assert.Equal(LeaveOpeningBalanceImport.Empty, Service().Parse(bytes).Error);
        using var other = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.Worksheets.Add(AgencySheets.Units.Sheet.Name);
            for (var i = 0; i < AgencySheets.Units.Sheet.Columns.Count; i++)
                sheet.Cell(1, i + 1).Value = AgencySheets.Units.Sheet.Columns[i].TemplateHeading;
            workbook.SaveAs(other);
        }

        Assert.Equal(LeaveOpeningSheet.NoSheet, Service().Parse(other.ToArray()).Error);
        // The name does not decide: a workbook of the old format is refused as one, and text is a CSV whatever it is called.
        Assert.Equal(ExcelSheetReader.NotXlsx, Service().Parse([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]).Error);
        Assert.Null(Service().Parse(GoodFile()).Error);
    }

    [Fact]
    public async Task A_row_outside_the_callers_scope_is_an_error()
    {
        var result = await Service().DryRunAsync("opening.csv", GoodFile(), _uploader, id => id != _byHash, CancellationToken.None);
        Assert.Equal(["السطر 4: الموظف خارج نطاق صلاحيتك."], result.Errors);
    }

    [Fact]
    public async Task The_apply_is_a_second_persons_with_the_same_file_and_happens_once_per_agency_and_year()
    {
        // The accrual made this employee's balance already (30, nothing used): the file brings it to 25 with 10 used.
        await LeaveBalanceLedger.CreateAsync(_repository, new LeaveBalanceOpening(_accrued, LeaveType.Annual, 2027, 30),
            LeaveBalanceEntryKind.Accrual, new LeaveBalanceMovement(LeaveBalanceEntrySource.YearRun, "run"), CancellationToken.None);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var file = GoodFile();
        var dry = await Service().DryRunAsync("opening.csv", file, _uploader, Everyone, CancellationToken.None);
        Assert.True(dry.Clean, string.Join('\n', dry.Errors));
        Assert.Equal(0, await _db.LeaveBalances.CountAsync(b => b.EmployeeId != _accrued));

        Assert.Equal(LeaveOpeningBalanceImport.UploaderCannotApply, (await Service().ApplyAsync(dry.ImportId!.Value, file, _uploader, Everyone, CancellationToken.None)).Refusal);
        var other = Csv("employee_id,national_id_hash,leave_type,year,entitlement,used", $"{_known:D},,Annual,2027,31,4");
        Assert.Equal(LeaveOpeningBalanceImport.DifferentFile, (await Service().ApplyAsync(dry.ImportId.Value, other, _checker, Everyone, CancellationToken.None)).Refusal);
        Assert.Equal(1, await _db.LeaveBalances.CountAsync());

        var applied = await Service().ApplyAsync(dry.ImportId.Value, file, _checker, Everyone, CancellationToken.None);
        Assert.True(applied.Clean, applied.Refusal);
        Assert.Equal((2, 1), (applied.Made, applied.Adjusted));
        _db.ChangeTracker.Clear();
        var balances = await _db.LeaveBalances.AsNoTracking().ToDictionaryAsync(b => b.EmployeeId);
        Assert.Equal((30, 4), (balances[_known].TotalEntitlement, balances[_known].Used));
        Assert.Equal((25, 10), (balances[_accrued].TotalEntitlement, balances[_accrued].Used));
        Assert.Equal((28, 0), (balances[_byHash].TotalEntitlement, balances[_byHash].Used));
        foreach (var b in balances.Values)
        {
            var lines = await _db.LeaveBalanceEntries.AsNoTracking().Where(e => e.LeaveBalanceId == b.Id).ToListAsync();
            Assert.Equal(b.TotalEntitlement, lines.Where(l => l.Side == LeaveBalanceSide.Entitlement).Sum(l => l.Days));
            Assert.Equal(b.Used, lines.Where(l => l.Side == LeaveBalanceSide.Used).Sum(l => l.Days));
            Assert.All(lines.Where(l => l.Source == LeaveBalanceEntrySource.OpeningImport),
                l => Assert.Equal((LeaveBalanceEntryKind.Opening, dry.ImportId.Value.ToString("D"), (Guid?)_checker), (l.Kind, l.SourceRef, l.ActorId)));
        }

        var record = await _db.LeaveOpeningImports.AsNoTracking().SingleAsync();
        Assert.Equal((LeaveOpeningImportState.Applied, (Guid?)_checker, 2, 1), (record.State, record.AppliedBy, record.Made, record.Adjusted));

        // Once per agency and year: the same import again, and a new clean file of the same year, are refused by name; nothing added.
        var lineCount = await _db.LeaveBalanceEntries.CountAsync();
        Assert.Equal(LeaveOpeningBalanceImport.AlreadyApplied(2027), (await Service().ApplyAsync(dry.ImportId.Value, file, Guid.NewGuid(), Everyone, CancellationToken.None)).Refusal);
        var second = await Service().DryRunAsync("again.csv", file, _uploader, Everyone, CancellationToken.None);
        Assert.Equal(LeaveOpeningBalanceImport.AlreadyApplied(2027), second.Errors[0]);
        Assert.Equal(lineCount, await _db.LeaveBalanceEntries.CountAsync());
    }

    [Fact]
    public void The_file_is_read_as_data_within_its_limits()
    {
        Assert.Equal(LeaveOpeningBalanceImport.TooLarge, Service(maxBytes: 10).Parse(GoodFile()).Error);
        Assert.Equal(LeaveOpeningBalanceImport.TooManyRows, Service(maxRows: 2).Parse(GoodFile()).Error);
        Assert.Equal(LeaveOpeningBalanceImport.NoHeader, Service().Parse(Csv("a,b,c", "1,2,3")).Error);
        Assert.Equal(LeaveOpeningBalanceImport.Empty, Service().Parse(Csv("employee_id,leave_type,year,entitlement,used", "")).Error);
        Assert.Equal(["a", "b,c", "d\"e"], LeaveOpeningBalanceImport.SplitCsvLine("a,\"b,c\",\"d\"\"e\""));
        Assert.Equal("passwd", LeaveOpeningBalanceImport.SafeName("../../etc/passwd"));
    }
}
