using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HR.Contracts.Application.Abstractions;
using HR.Contracts.Domain.Entities;
using HR.Contracts.Domain.Enums;
using HRManagement.Documents.Excel;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Integration;
using HRManagement.SharedKernel.Employment;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HR.Contracts.Application.Services;

/// <summary>PLAN-71 (P-7): the opening file's limits (<c>Leave:OpeningImport</c>).</summary>
public sealed class LeaveOpeningImportOptions
{
    public const string SectionName = "Leave:OpeningImport";

    /// <summary>The largest file read, in bytes (default 2 MB).</summary>
    public int MaxBytes { get; set; } = 2 * 1024 * 1024;

    /// <summary>The most rows read (default 20,000).</summary>
    public int MaxRows { get; set; } = 20_000;

    /// <summary>Rows written per transaction at the apply (default 200).</summary>
    public int BatchSize { get; set; } = 200;
}

/// <summary>One row of an opening file, as read (before it is checked). <paramref name="Fault"/>: what a sheet's cells could not be read for.</summary>
public sealed record LeaveOpeningRow(
    int Line, string? EmployeeId, string? NationalIdHash, string? LeaveType, string? Year, string? Entitlement, string? Used, string? Fault = null);

/// <summary>What a dry run or an apply came to.</summary>
public sealed record LeaveOpeningResult(Guid? ImportId, int Year, int Rows, IReadOnlyList<string> Errors, int Made, int Adjusted, string? Refusal)
{
    public bool Clean => Refusal is null && Errors.Count == 0;
}

/// <summary>
/// PLAN-71 (§4, P-7, D-LVA-6): an agency's opening balances from an approved file, once per agency and year, by two people.
/// <list type="bullet">
/// <item><b>The file</b> (CSV, UTF-8, a header): <c>employee_id</c> or <c>national_id_hash</c>, <c>leave_type</c>, <c>year</c>,
/// <c>entitlement</c>, <c>used</c>. It is read as data only — never as a path — within <see cref="LeaveOpeningImportOptions.MaxBytes"/> and
/// <see cref="LeaveOpeningImportOptions.MaxRows"/>; none of its values is logged. PLAN-82: or an Excel sheet (<see cref="LeaveOpeningSheet"/>),
/// told apart by its content.</item>
/// <item><b>The dry run</b> checks every row — the employee in service in this agency (HR.Core's list) and in the caller's scope, a type that
/// uses a balance, the year the current or the previous one (one year per file), the numbers in range, no employee and type twice — and
/// writes nothing but the import's record (the file's SHA-256, its rows and year, its errors, the uploader).</item>
/// <item><b>The apply</b> is a second person's (not the uploader), of an import whose dry run had no error, with the same file (its hash);
/// one transaction per batch; each row's balance is made, or brought to the file's numbers when the accrual made it already, with
/// <c>Opening</c> lines whose source is the import. A second apply for the agency and year is refused by name and adds nothing (a unique
/// index); what is wrong after it is corrected by an adjustment.</item>
/// </list>
/// PLAN-82 (the agency's import) calls <see cref="DryRunAsync"/> and <see cref="ApplyAsync"/>.
/// </summary>
public sealed class LeaveOpeningBalanceImport(
    IContractsRepository repository,
    IHrCoreServiceRecordClient hrCore,
    IOptions<LeaveOpeningImportOptions> options,
    TimeProvider clock)
{
    public const string TooLarge = "الملف أكبر من الحد المسموح.";
    public const string TooManyRows = "عدد أسطر الملف أكبر من الحد المسموح.";
    public const string NoHeader = "الملف بلا سطر عناوين صحيح (employee_id أو national_id_hash، leave_type، year، entitlement، used).";
    public const string NoFile = "اختر ملف Excel أو CSV.";
    public const string Empty = "الملف بلا أسطر بيانات.";
    public const string UploaderCannotApply = "لا يطبّق الملفَّ من رفعه؛ يطبّقه موظف آخر.";
    public const string NotReady = "لا يُطبَّق إلا ملف خالٍ من الأخطاء في تشغيله التجريبي.";
    public const string DifferentFile = "الملف المرفوع ليس الملف الذي فُحص في التشغيل التجريبي (البصمة مختلفة).";
    public const string HrCoreUnavailable = "تعذّر قراءة موظفي الجهة من الموارد البشرية الأساسية؛ لم يُكتب شيء.";
    public const string BalanceMadeMeanwhile = "أُنشئ رصيد لأحد موظفي الملف أثناء التطبيق (الاستحقاق التلقائي)؛ لم يُطبَّق شيء — أعد التطبيق.";

    /// <summary>The unique index of an applied file per agency and year (<c>ContractsDbContext</c> names it from here).</summary>
    public const string AppliedIndexName = "IX_LeaveOpeningImports_Tenant_Year_Applied";

    /// <summary>
    /// A row whose used days, with what the system recorded on the balance itself (approved and cancelled requests, repairs), pass the
    /// entitlement.
    /// </summary>
    public static string BeyondEntitlement(int line, int used, int inSystem, int entitlement) =>
        string.Create(CultureInfo.InvariantCulture,
            $"السطر {line}: المستخدم في الملف ({used}) مع ما اعتُمد في النظام على هذا الرصيد ({inSystem}) يتجاوز الاستحقاق ({entitlement}).");

    public static string AlreadyApplied(int year) =>
        string.Create(CultureInfo.InvariantCulture, $"طُبّق ملف أرصدة افتتاحية لهذه الجهة وللسنة {year} من قبل؛ لا يُطبّق ملف ثانٍ، ويُصحَّح الرصيد بتعديل.");

    private static readonly string[] IdentityColumns = ["employee_id", "national_id_hash"];
    private static readonly string[] RequiredColumns = ["leave_type", "year", "entitlement", "used"];

    /// <summary>PLAN-82 (P-8): the Excel template, with the agency's types that use a balance and the two years a file may be of.</summary>
    public async Task<byte[]> BuildTemplateAsync(CancellationToken ct)
    {
        var types = await repository.LeavePolicies.AsNoTracking().Where(p => p.UsesBalance).Select(p => p.LeaveType).Distinct().ToListAsync(ct);
        return LeaveOpeningSheet.BuildTemplate(types.Order(), LeaveYearClock.Today(clock).Year, Math.Clamp(options.Value.MaxRows, 1, ExcelSheetReader.DefaultMaxRows));
    }

    public static string Sha256Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Reads the file's rows (as text, no value interpreted yet), or why it cannot be read.</summary>
    public (IReadOnlyList<LeaveOpeningRow> Rows, string? Error) Parse(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > Math.Max(1, options.Value.MaxBytes))
            return ([], TooLarge);
        if (LeaveOpeningSheet.Is(bytes))
            return LeaveOpeningSheet.Read(bytes, Math.Max(1, options.Value.MaxRows));
        var text = new UTF8Encoding(false, throwOnInvalidBytes: false).GetString(bytes).TrimStart('﻿');
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (lines.Count == 0 || string.IsNullOrWhiteSpace(lines[0]))
            return ([], NoHeader);
        var header = SplitCsvLine(lines[0]).Select(h => h.Trim().ToLowerInvariant()).ToList();
        if (!IdentityColumns.Any(header.Contains) || !RequiredColumns.All(header.Contains))
            return ([], NoHeader);
        int Col(string name) => header.IndexOf(name);
        var rows = new List<LeaveOpeningRow>();
        for (var i = 1; i < lines.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;
            if (rows.Count >= Math.Max(1, options.Value.MaxRows))
                return ([], TooManyRows);
            var cells = SplitCsvLine(lines[i]);
            string? Cell(string name) => Col(name) is var c && c >= 0 && c < cells.Count && !string.IsNullOrWhiteSpace(cells[c]) ? cells[c].Trim() : null;
            rows.Add(new LeaveOpeningRow(i + 1, Cell("employee_id"), Cell("national_id_hash"), Cell("leave_type"), Cell("year"), Cell("entitlement"), Cell("used")));
        }

        return rows.Count == 0 ? ([], Empty) : (rows, null);
    }

    /// <summary>RFC 4180's fields of one line: commas, double quotes around a field, a doubled quote inside one.</summary>
    public static List<string> SplitCsvLine(string line)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else current.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }

        cells.Add(current.ToString());
        return cells;
    }

    private sealed record CheckedRow(int Line, Guid EmployeeId, LeaveType LeaveType, int Year, int Entitlement, int Used);

    /// <summary>
    /// Checks every row against the agency's employees in service and its policies; <paramref name="inScope"/> says whether an employee is
    /// in the caller's org scope. Returns the checked rows, the file's year, and the errors (one per faulty row, its line named).
    /// </summary>
    private async Task<(List<CheckedRow> Rows, int Year, List<string> Errors, string? Refusal)> CheckAsync(
        IReadOnlyList<LeaveOpeningRow> rows, Func<Guid, bool> inScope, CancellationToken ct)
    {
        var employees = new List<InServiceEmployee>();
        for (var skip = 0; ; skip += 1000)
        {
            var page = await hrCore.ListInServiceAsync(skip, 1000, ct);
            if (page.Page is null)
                return ([], 0, [], HrCoreUnavailable);
            employees.AddRange(page.Page.Items);
            if (page.Page.Items.Count < 1000 || employees.Count >= page.Page.Total)
                break;
        }

        var byId = employees.Select(e => e.EmployeeId).ToHashSet();
        var byHash = employees.Where(e => !string.IsNullOrWhiteSpace(e.NationalIdHash))
            .GroupBy(e => e.NationalIdHash!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(e => e.EmployeeId).ToList(), StringComparer.OrdinalIgnoreCase);
        var policies = await repository.LeavePolicies.AsNoTracking().ToListAsync(ct);
        var currentYear = LeaveYearClock.Today(clock).Year;

        var errors = new List<string>();
        var checkedRows = new List<CheckedRow>();
        var seen = new HashSet<(Guid, LeaveType)>();
        int? fileYear = null;
        foreach (var row in rows)
        {
            string Line(string message) => string.Create(CultureInfo.InvariantCulture, $"السطر {row.Line}: {message}");
            if (row.Fault is not null)
            {
                errors.Add(Line(row.Fault));
                continue;
            }

            Guid employee;
            if (row.EmployeeId is not null)
            {
                if (!Guid.TryParse(row.EmployeeId, out employee) || !byId.Contains(employee))
                {
                    errors.Add(Line("الموظف غير معروف في هذه الجهة أو ليس في الخدمة."));
                    continue;
                }
            }
            else if (row.NationalIdHash is not null && byHash.TryGetValue(row.NationalIdHash, out var matches))
            {
                if (matches.Count != 1)
                {
                    errors.Add(Line("بصمة الرقم الوطني تطابق أكثر من موظف."));
                    continue;
                }

                employee = matches[0];
            }
            else
            {
                errors.Add(Line("الموظف غير معروف في هذه الجهة أو ليس في الخدمة."));
                continue;
            }

            if (!inScope(employee))
            {
                errors.Add(Line("الموظف خارج نطاق صلاحيتك."));
                continue;
            }

            if (!Enum.TryParse<LeaveType>(row.LeaveType, ignoreCase: true, out var type) || !Enum.IsDefined(type)
                || policies.FirstOrDefault(p => p.LeaveType == type) is not { UsesBalance: true })
            {
                errors.Add(Line("نوع الإجازة غير معروف أو لا يُحتسب من رصيد سنوي."));
                continue;
            }

            if (!int.TryParse(row.Year, NumberStyles.None, CultureInfo.InvariantCulture, out var year) || (year != currentYear && year != currentYear - 1))
            {
                errors.Add(Line("السنة يجب أن تكون الحالية أو السابقة."));
                continue;
            }

            if (fileYear is int y && y != year)
            {
                errors.Add(Line("الملف لسنة واحدة فقط."));
                continue;
            }

            fileYear ??= year;
            if (!int.TryParse(row.Entitlement, NumberStyles.None, CultureInfo.InvariantCulture, out var entitlement) || entitlement > 366
                || !int.TryParse(row.Used, NumberStyles.None, CultureInfo.InvariantCulture, out var used) || used > entitlement)
            {
                errors.Add(Line("الاستحقاق بين 0 و366 يوماً، والمستخدم بين 0 والاستحقاق."));
                continue;
            }

            if (!seen.Add((employee, type)))
            {
                errors.Add(Line("الموظف ونوع الإجازة مكرّران في الملف."));
                continue;
            }

            checkedRows.Add(new CheckedRow(row.Line, employee, type, year, entitlement, used));
        }

        // The file's used days replace the balance's opening figure; the days the system recorded on the balance itself stay on top of
        // them, so a row whose sum passes its entitlement is refused by its line.
        if (checkedRows.Count > 0)
        {
            var year = fileYear ?? currentYear;
            var ids = checkedRows.Select(r => r.EmployeeId).Distinct().ToList();
            var entries = repository.LeaveBalanceEntries;
            var recorded = (await repository.LeaveBalances.AsNoTracking()
                    .Where(b => b.Year == year && ids.Contains(b.EmployeeId))
                    .Select(b => new
                    {
                        b.EmployeeId,
                        b.LeaveType,
                        // InSystem's lines, spelled out: a method call does not translate inside a projection.
                        Days = entries.Where(e => e.LeaveBalanceId == b.Id && e.Side == LeaveBalanceSide.Used
                                && (e.Source == LeaveBalanceEntrySource.LeaveRequest || e.Source == LeaveBalanceEntrySource.Repair))
                            .Sum(e => (int?)e.Days) ?? 0
                    })
                    .ToListAsync(ct))
                .ToDictionary(x => (x.EmployeeId, x.LeaveType), x => x.Days);
            var kept = new List<CheckedRow>(checkedRows.Count);
            foreach (var r in checkedRows)
            {
                var inSystem = recorded.GetValueOrDefault((r.EmployeeId, r.LeaveType));
                if (r.Used + inSystem > r.Entitlement)
                    errors.Add(BeyondEntitlement(r.Line, r.Used, inSystem, r.Entitlement));
                else
                    kept.Add(r);
            }

            checkedRows = kept;
        }

        return (checkedRows, fileYear ?? currentYear, errors, null);
    }

    /// <summary>
    /// The used-side lines the system wrote on a balance for its own requests (their debits and credits, and the repairs' debits): kept
    /// when an opening file sets the balance's used days.
    /// </summary>
    private static IQueryable<LeaveBalanceEntry> InSystem(IContractsRepository repository, Guid balanceId) =>
        repository.LeaveBalanceEntries.Where(e => e.LeaveBalanceId == balanceId && e.Side == LeaveBalanceSide.Used
            && (e.Source == LeaveBalanceEntrySource.LeaveRequest || e.Source == LeaveBalanceEntrySource.Repair));

    /// <summary>The dry run: every row checked, and the import's record — nothing else written.</summary>
    public async Task<LeaveOpeningResult> DryRunAsync(string fileName, byte[] bytes, Guid uploaderId, Func<Guid, bool> inScope, CancellationToken ct)
    {
        var (rows, parseError) = Parse(bytes);
        var errors = new List<string>();
        var year = LeaveYearClock.Today(clock).Year;
        if (parseError is not null)
        {
            errors.Add(parseError);
        }
        else
        {
            var check = await CheckAsync(rows, inScope, ct);
            if (check.Refusal is not null)
                return new LeaveOpeningResult(null, year, rows.Count, [], 0, 0, check.Refusal);
            year = check.Year;
            errors.AddRange(check.Errors);
            if (await repository.LeaveOpeningImports.AnyAsync(i => i.Year == year && i.State == LeaveOpeningImportState.Applied, ct))
                errors.Insert(0, AlreadyApplied(year));
        }

        var text = errors.Count == 0 ? null : string.Join('\n', errors);
        if (text is { Length: > LeaveOpeningImport.ErrorsMaxLength })
            text = text[..(LeaveOpeningImport.ErrorsMaxLength - 1)] + "…";
        var record = new LeaveOpeningImport
        {
            FileName = SafeName(fileName),
            FileSha256 = Sha256Hex(bytes),
            Year = year,
            RowCount = rows.Count,
            ErrorCount = errors.Count,
            Errors = text,
            State = errors.Count == 0 ? LeaveOpeningImportState.Ready : LeaveOpeningImportState.Rejected,
            UploadedBy = uploaderId,
            UploadedAt = clock.GetUtcNow().UtcDateTime
        };
        await repository.AddAsync(record, ct);
        await repository.SaveChangesAsync(ct);
        return new LeaveOpeningResult(record.Id, year, rows.Count, errors, 0, 0, null);
    }

    /// <summary>The apply, by a second person, of a clean dry run with the same file; once per agency and year.</summary>
    public async Task<LeaveOpeningResult> ApplyAsync(Guid importId, byte[] bytes, Guid applierId, Func<Guid, bool> inScope, CancellationToken ct)
    {
        var record = await repository.LeaveOpeningImports.AsNoTracking().FirstOrDefaultAsync(i => i.Id == importId, ct);
        if (record is null)
            return new LeaveOpeningResult(null, 0, 0, [], 0, 0, NotReady);
        LeaveOpeningResult Refused(string why) => new(record.Id, record.Year, record.RowCount, [], 0, 0, why);
        if (record.UploadedBy == applierId)
            return Refused(UploaderCannotApply);
        if (record.State == LeaveOpeningImportState.Applied
            || await repository.LeaveOpeningImports.AnyAsync(i => i.Year == record.Year && i.State == LeaveOpeningImportState.Applied, ct))
            return Refused(AlreadyApplied(record.Year));
        if (record.State != LeaveOpeningImportState.Ready)
            return Refused(NotReady);
        if (!string.Equals(Sha256Hex(bytes), record.FileSha256, StringComparison.Ordinal))
            return Refused(DifferentFile);

        // The same file, checked again (the agency may have changed since the dry run): any error now refuses the whole apply.
        var (rows, parseError) = Parse(bytes);
        if (parseError is not null)
            return Refused(parseError);
        var check = await CheckAsync(rows, inScope, ct);
        if (check.Refusal is not null)
            return Refused(check.Refusal);
        if (check.Errors.Count > 0 || check.Year != record.Year)
            return new LeaveOpeningResult(record.Id, record.Year, rows.Count, check.Errors, 0, 0, NotReady);

        var movement = new LeaveBalanceMovement(LeaveBalanceEntrySource.OpeningImport, record.Id.ToString("D"), applierId);
        int made, adjusted;
        try
        {
            // The whole file in one transaction — the claim of the record (a second apply meets the unique index of an applied file for
            // the agency and year, or finds it no longer Ready), every row, the counts: a failure anywhere writes nothing and leaves the
            // file Ready to apply again. The rows go in batches only to keep the tracked entities few.
            (made, adjusted) = await repository.ExecuteAtomicAsync(async token =>
            {
                var now = clock.GetUtcNow().UtcDateTime;
                var claimed = await repository.LeaveOpeningImports
                    .Where(i => i.Id == record.Id && i.State == LeaveOpeningImportState.Ready)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(i => i.State, LeaveOpeningImportState.Applied)
                        .SetProperty(i => i.AppliedBy, applierId)
                        .SetProperty(i => i.AppliedAt, now)
                        .SetProperty(i => i.UpdatedAt, now), token);
                if (claimed == 0)
                    throw new LeaveOpeningApplyRefusedException(AlreadyApplied(record.Year));

                var (m, a) = (0, 0);
                foreach (var batch in check.Rows.Chunk(Math.Max(1, options.Value.BatchSize)))
                {
                    foreach (var row in batch)
                    {
                        if (await ApplyRowAsync(row, movement, token))
                            a++;
                        else
                            m++;
                    }

                    await repository.SaveChangesAsync(token);
                    repository.ClearTracked();
                }

                await repository.LeaveOpeningImports.Where(i => i.Id == record.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Made, m).SetProperty(i => i.Adjusted, a), token);
                return (m, a);
            }, ct);
        }
        catch (LeaveOpeningApplyRefusedException ex)
        {
            return Refused(ex.Message);
        }
        catch (Exception ex) when (ConcurrencyExtensions.IsUniqueViolation(ex, AppliedIndexName))
        {
            return Refused(AlreadyApplied(record.Year));
        }
        catch (Exception ex) when (ConcurrencyExtensions.IsUniqueViolation(ex))
        {
            // The accrual (the hire's message or the year's job) made one of the file's balances between its check and its insert.
            return Refused(BalanceMadeMeanwhile);
        }

        return new LeaveOpeningResult(record.Id, record.Year, rows.Count, [], made, adjusted, null);
    }

    /// <summary>One row: a new balance with its Opening lines, or the existing one brought to the file's numbers. True when it existed.</summary>
    private async Task<bool> ApplyRowAsync(CheckedRow row, LeaveBalanceMovement movement, CancellationToken ct)
    {
        var existing = await repository.LeaveBalances.AsNoTracking()
            .FirstOrDefaultAsync(b => b.EmployeeId == row.EmployeeId && b.LeaveType == row.LeaveType && b.Year == row.Year, ct);
        if (existing is null)
        {
            await LeaveBalanceLedger.CreateAsync(repository, new LeaveBalanceOpening(row.EmployeeId, row.LeaveType, row.Year, row.Entitlement),
                LeaveBalanceEntryKind.Opening, movement, ct, usedDays: row.Used, usedKind: LeaveBalanceEntryKind.Opening);
            return false;
        }

        // The file's used days replace the balance's opening figure; what the system recorded on the balance itself stays on top.
        var inSystem = await InSystem(repository, existing.Id).SumAsync(e => (int?)e.Days, ct) ?? 0;
        var entitlementDelta = row.Entitlement - existing.TotalEntitlement;
        var usedDelta = row.Used + inSystem - existing.Used;
        // Lower the used days before the entitlement falls, and raise the entitlement before the used days grow: each step stays inside
        // the ledger's guards (0 ≤ used ≤ entitlement).
        var ok = usedDelta < 0
            ? await LeaveBalanceLedger.TryMoveUsedAsync(repository, existing.Id, usedDelta, LeaveBalanceEntryKind.Opening, movement, ct)
              && await LeaveBalanceLedger.TryMoveEntitlementAsync(repository, existing.Id, entitlementDelta, LeaveBalanceEntryKind.Opening, movement, ct)
            : await LeaveBalanceLedger.TryMoveEntitlementAsync(repository, existing.Id, entitlementDelta, LeaveBalanceEntryKind.Opening, movement, ct)
              && await LeaveBalanceLedger.TryMoveUsedAsync(repository, existing.Id, usedDelta, LeaveBalanceEntryKind.Opening, movement, ct);
        if (!ok)
            throw new LeaveOpeningApplyRefusedException(string.Create(CultureInfo.InvariantCulture,
                $"السطر {row.Line}: تغيّر الرصيد منذ الفحص فلا تنطبق أرقام الملف عليه؛ لم يُطبَّق شيء."));
        return true;
    }

    /// <summary>The file's name as shown (its last segment, printable characters, 200 at most): never used as a path.</summary>
    public static string SafeName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty);
        name = new string(name.Where(c => !char.IsControl(c)).ToArray());
        return name.Length > 200 ? name[..200] : (name.Length == 0 ? "opening.csv" : name);
    }
}

/// <summary>An apply refused after it began: thrown so its transaction rolls back.</summary>
public sealed class LeaveOpeningApplyRefusedException(string message) : Exception(message);
