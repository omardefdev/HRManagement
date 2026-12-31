using HR.Core.Domain.Entities;
using HR.Core.Infrastructure.Data;
using HR.Core.Infrastructure.Integration;
using HR.Core.Infrastructure.Onboarding;
using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Imports;
using HRManagement.ServiceDefaults.Messaging;
using HRManagement.ServiceDefaults.Privacy;
using HRManagement.SharedKernel.Enums;
using HRManagement.SharedKernel.Imports;
using Microsoft.EntityFrameworkCore;
using EmployeeColumns = HRManagement.Documents.Excel.AgencySheets.Employees;
using UnitColumns = HRManagement.Documents.Excel.AgencySheets.Units;

namespace HR.Core.Infrastructure.Imports;

/// <summary>
/// PLAN-82 (P-5, P-6): an agency's units and employees from a file. The upload stores the rows; each step message then does one step — the check
/// of the whole file, the units, five hundred employees — in its consumer's transaction, and asks for the next. A step reads from the rows what
/// is still due, so a message that comes twice or late finds nothing to do.
/// </summary>
public sealed class AgencyImport(
    HRCoreDbContext db,
    ImportBatches batches,
    AgencyReferenceReader references,
    AgencyOrgStructureProvisioner units,
    EmployeeIntegrationService employees,
    IPiiFieldEncryptionService protection)
{
    public const int EmployeesPerStep = 500;

    public const string NoKnownSheet = "لا يحوي الملف ورقة «الوحدات» ولا ورقة «الموظفون». نزّل القالب واملأه ثم ارفعه.";
    public const string NoRows = "لا يحوي الملف أي سطر في «الوحدات» أو «الموظفون».";
    public const string PayrollSilent = "تعذّر سؤال الرواتب عن الدرجات، فتوقّف الفحص. اضغط «متابعة» لإعادته.";

    /// <summary>What a batch's records are found under: the status history, the units' versions.</summary>
    public static string Reference(ImportBatch batch) => $"استيراد — الدفعة {batch.Number}";

    /// <summary>The upload of a read workbook: its rows stored as protected text, its check asked for.</summary>
    public async Task<ImportUpload> UploadAsync(ImportFile file, ExcelReadResult workbook, Guid? uploader, CancellationToken ct)
    {
        if (workbook.Refusal is { } refusal)
            return new ImportUpload(null, refusal);
        var unitSheet = workbook.Sheet(UnitColumns.Sheet);
        var employeeSheet = workbook.Sheet(EmployeeColumns.Sheet);
        if (unitSheet is null && employeeSheet is null)
            return new ImportUpload(null, NoKnownSheet);

        var rows = new List<ImportRow>();
        foreach (var row in unitSheet?.Rows ?? [])
        {
            var code = row[UnitColumns.Code];
            rows.Add(Stored(row, ImportRowPart.Units, code is { Length: <= 50 } ? code : null, ImportNationalId.ShownCode(code), code));
        }

        foreach (var row in employeeSheet?.Rows ?? [])
        {
            var nationalId = row[EmployeeColumns.NationalId];
            rows.Add(Stored(row, ImportRowPart.Employees, nationalId is null ? null : ImportNationalId.Hash(nationalId),
                ImportNationalId.LastFour(nationalId), row[EmployeeColumns.UnitCode]));
        }

        return rows.Count == 0
            ? new ImportUpload(null, NoRows)
            : await batches.UploadAsync(ImportBatchKind.UnitsAndEmployees, file, workbook.Notes, reference: null, uploader, rows, ct);
    }

    /// <summary>One step of the batch, as its state asks. Nothing for a batch that ended, waits for a person, or is held by a sentence.</summary>
    public Task RunStepAsync(Guid batchId, CancellationToken ct) => OutboxUnitOfWork.ExecuteAsync(db, async token =>
    {
        if (await batches.HoldAsync(batchId, token) is not { IsMoving: true } batch)
            return;
        using var actingFor = ActingUserScope.Begin(batch.AppliedBy ?? batch.UploadedBy);
        if (batch.Status == ImportBatchStatus.Checking)
        {
            await CheckAsync(batch, token);
        }
        else if (await ApplyUnitsAsync(batch, token) || await ApplyEmployeesAsync(batch, token))
        {
            batch.LastMovedAt = DateTime.UtcNow;
            await batches.RequestStepAsync(batch.Id, token);
        }
        else
        {
            await batches.EndAsync(batch, ImportBatchStatus.Applied, cancelledBy: null, token);
        }
    }, ct);

    /// <summary>What the second person approves, counted by first-level unit, by regime and by grade.</summary>
    public async Task<AgencyImportSummary> SummarizeAsync(Guid batchId, CancellationToken ct)
    {
        var rows = await batches.Rows.AsNoTracking().Where(r => r.BatchId == batchId && r.Content != null).ToListAsync(ct);
        return AgencyImportSummary.Of(
            [.. rows.Where(r => r.Part == ImportRowPart.Units).Select(r => (Line(r), r.Result))],
            [.. rows.Where(r => r.Part == ImportRowPart.Employees).Select(r => (Line(r), r.Result))],
            await references.UnitsAsync(ct));
    }

    private async Task CheckAsync(ImportBatch batch, CancellationToken ct)
    {
        var rows = await batches.Rows.Where(r => r.BatchId == batch.Id).OrderBy(r => r.Part).ThenBy(r => r.Number).ToListAsync(ct);
        var lines = rows.ToDictionary(r => r.Id, Line);
        var employeeRows = rows.Where(r => r.Part == ImportRowPart.Employees).ToList();
        AgencyReference reference;
        try
        {
            reference = await references.ReadAsync(
                Values(employeeRows.Select(r => lines[r.Id]), EmployeeColumns.GradeCode), Keys(employeeRows), askPayroll: true, ct);
        }
        catch (PayrollNotAnsweringException)
        {
            batch.Halt = PayrollSilent;
            return;
        }

        var unitRows = rows.Where(r => r.Part == ImportRowPart.Units).ToList();
        var unitsCheck = AgencyImportRules.CheckUnits([.. unitRows.Select(r => lines[r.Id])], reference.Units);
        foreach (var row in unitRows)
            Conclude(row, unitsCheck.Verdicts[row.Number]);
        var employeesCheck = AgencyImportRules.CheckEmployees([.. employeeRows.Select(r => lines[r.Id])], unitsCheck, reference);
        foreach (var row in employeeRows)
            Conclude(row, employeesCheck[row.Number]);

        batch.LastMovedAt = DateTime.UtcNow;
        if (unitsCheck.RootTakesName || rows.Any(r => r.Result == ImportRowResult.New))
            batch.Status = ImportBatchStatus.Ready;
        else
            await batches.EndAsync(batch, ImportBatchStatus.Rejected, cancelledBy: null, ct);
    }

    /// <summary>The units, all in one step, judged again. Their rows give up their content here, which is how the next step knows they are done.</summary>
    private async Task<bool> ApplyUnitsAsync(ImportBatch batch, CancellationToken ct)
    {
        var rows = await batches.Rows.Where(r => r.BatchId == batch.Id && r.Part == ImportRowPart.Units && r.Content != null)
            .OrderBy(r => r.Number).ToListAsync(ct);
        if (rows.Count == 0)
            return false;

        var lines = rows.ToDictionary(r => r.Number, Line);
        var present = await references.UnitsAsync(ct);
        var check = AgencyImportRules.CheckUnits([.. lines.Values], present);
        var due = new AgencyOrgStructureSection();
        foreach (var row in rows)
        {
            Conclude(row, check.Verdicts[row.Number]);
            row.Content = null;
            var isRoot = row.SubjectId is { } id && present.Values.Any(u => u.Id == id && u.ParentCode is null);
            if (row.Result == ImportRowResult.New || (isRoot && check.RootTakesName))
                due.Units.Add(Definition(lines[row.Number]));
        }

        if (due.Units.Count > 0)
        {
            await units.ApplyAsync(batch.TenantId, due, [], ct,
                new OrgStructureDecision(batch.AppliedBy!.Value.ToString(), Reference(batch), RootTakesName: true));
            var made = await references.UnitsAsync(ct);
            foreach (var row in rows.Where(r => r.Result == ImportRowResult.New))
            {
                row.Conclude(ImportRowResult.Made, row.GetNotes());
                row.SubjectId = row.MadeId = made[row.Key!].Id;
            }
        }

        return true;

        AgencyOrgUnitDef Definition(AgencyImportLine line) => new()
        {
            Code = Stored(line.Content[UnitColumns.Code])!,
            NameAr = line.Content[UnitColumns.NameAr]!,
            NameEn = line.Content[UnitColumns.NameEn],
            ParentCode = Stored(line.Content[UnitColumns.ParentCode])
        };

        // The code as it is kept: the agency's own spelling of it, or the first row's.
        string? Stored(string? code) =>
            code is null ? null
            : present.TryGetValue(code, out var unit) ? unit.Code
            : check.ByCode[code].Content[UnitColumns.Code];
    }

    private async Task<bool> ApplyEmployeesAsync(ImportBatch batch, CancellationToken ct)
    {
        var rows = await batches.Rows
            .Where(r => r.BatchId == batch.Id && r.Part == ImportRowPart.Employees && r.Result == ImportRowResult.New)
            .OrderBy(r => r.Number).Take(EmployeesPerStep).ToListAsync(ct);
        if (rows.Count == 0)
            return false;

        var lines = rows.Select(Line).ToList();
        // The scale was asked by the check; here only what this database holds decides, so an application never waits for another service.
        var reference = await references.ReadAsync(Values(lines, EmployeeColumns.GradeCode), Keys(rows), askPayroll: false, ct);
        var verdicts = AgencyImportRules.CheckEmployees(lines, UnitsCheck.None, reference);
        foreach (var row in rows)
            Conclude(row, verdicts[row.Number]);

        var due = rows.Where(r => r.Result == ImportRowResult.New).ToList();
        if (await TryCreateAsync(due))
            return true;
        foreach (var row in due)
        {
            if (!await TryCreateAsync([row]))
                row.Conclude(ImportRowResult.Refused,
                    [new(EmployeeColumns.Sheet.Column(EmployeeColumns.NationalId).Heading, AgencyImportRules.AddedMeanwhile)]);
        }

        return true;

        // False: somebody else added one of them since the rows were judged. The save was undone (to its savepoint) before anything was published.
        async Task<bool> TryCreateAsync(List<ImportRow> part)
        {
            var newcomers = part.ToDictionary(r => r, r => Newcomer(batch, verdicts[r.Number].Draft!, reference));
            try
            {
                await employees.CreateEmployeesWithEventsAsync([.. newcomers.Values], ct);
            }
            catch (DbUpdateException ex) when (ConcurrencyExtensions.IsUniqueViolation(ex))
            {
                foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
                    entry.State = EntityState.Detached;
                return false;
            }

            foreach (var (row, newcomer) in newcomers)
            {
                row.Conclude(ImportRowResult.Made, row.GetNotes());
                row.SubjectId = row.MadeId = newcomer.Employee.Id;
            }

            return true;
        }
    }

    private static NewEmployee Newcomer(ImportBatch batch, EmployeeDraft draft, AgencyReference reference)
    {
        var unit = reference.Units[draft.UnitCode];
        var job = reference.Jobs[draft.JobCode];
        var hire = draft.HireDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return new NewEmployee(
            new Employee
            {
                NationalId = draft.NationalId,
                FirstName = draft.FirstName,
                MiddleName = draft.MiddleName,
                LastName = draft.FamilyName,
                FullName = draft.FullName,
                BirthDate = draft.BirthDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Gender = draft.Gender,
                MaritalStatus = draft.MaritalStatus,
                PrimaryOrgUnitId = unit.Id,
                HireDate = hire,
                CurrentStatus = EmploymentStatus.Active,
                Cadre = draft.Cadre,
                CreatedBy = batch.UploadedBy
            },
            new EmploymentRecord
            {
                PositionTitle = job.TitleAr,
                JobClassificationCode = job.Classification is { Length: <= 50 } classification ? classification : null,
                OrgUnitId = unit.Id,
                // The end of service counts the years from here: his hire, not the day of the file.
                StartDate = hire,
                EmploymentType = draft.EmploymentType,
                Status = EmploymentStatus.Active.ToString(),
                LegalRegimeId = reference.Regimes.Keys.First(id => string.Equals(id, draft.RegimeId, StringComparison.OrdinalIgnoreCase)),
                PayGradeCode = reference.Grades.Keys.First(code => string.Equals(code, draft.GradeCode, StringComparison.OrdinalIgnoreCase)),
                GradeEffectiveFrom = draft.GradeStart,
                ApprovedBy = batch.AppliedBy,
                CreatedBy = batch.UploadedBy,
                Notes = Reference(batch)
            },
            Reference(batch), batch.AppliedBy, batch.Id, ProvisionIdentity: draft.LoginAccount);
    }

    private ImportRow Stored(SheetRow row, ImportRowPart part, string? key, string? keyShown, string? unitCode) => new()
    {
        Part = part,
        Number = row.Number,
        Key = key,
        KeyShown = keyShown,
        UnitCode = ImportNationalId.ShownCode(unitCode),
        Content = protection.Protect(new ImportRowContent(row.Values, [.. row.Faults.Select(f => new ImportRowNote(f.Heading, f.Reason))]).ToJson())
    };

    private AgencyImportLine Line(ImportRow row) => new(row.Number, ImportRowContent.FromJson(protection.Unprotect(row.Content!)));

    private static void Conclude(ImportRow row, ImportVerdict verdict)
    {
        row.Conclude(verdict.Result, verdict.Notes);
        row.SubjectId = verdict.SubjectId;
    }

    private static List<string> Values(IEnumerable<AgencyImportLine> lines, string key) =>
        [.. lines.Select(l => l.Content[key]).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    private static List<string> Keys(IEnumerable<ImportRow> rows) => [.. rows.Select(r => r.Key).OfType<string>().Distinct()];
}
