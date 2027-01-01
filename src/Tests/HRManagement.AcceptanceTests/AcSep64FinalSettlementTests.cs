using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using static HRManagement.AcceptanceTests.SeparationJourney;

namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-64 (SEP-E, P-11): AC-SEP-64a..i — the final settlement of a separation on the production-like stack. Each scenario takes new copies
/// of the leaver templates (PLAN-60's fixture and its PLAN-64 options), separates them on HR.Contracts' screens with PLAN-60's and
/// PLAN-61's people, and reads the settlement Payroll's party calculated. <b>The values asserted are computed here</b> from the rule the
/// governing version publishes (read from its row) and the scenario's inputs (the execution's snapshot and HR.Core's records, read
/// independently): no legal number is fixed in the class, and each scenario's calculation table goes into its evidence.
/// <para>
/// AC-SEP-64a and d share one regular month M0 of agency A (D-PAY-22 on the registry's <c>prodlike-settlement</c> stack), posted in full
/// with both copies in its scope and left posted with its pending batch, as AC-PAY-59 leaves its own. h calculates the run of its rehire
/// month and cancels it. The class writes SQL only through its named allowances (P-10, listed in scripts/sep064-validate.ps1):
/// <see cref="InstallmentsDueAllowanceAsync"/> (a's installments due by M0), <see cref="RuleKeyAllowanceAsync"/> and
/// <see cref="UndoRuleKeyAllowanceAsync"/> (g's rule out of the governing version, and back in <c>finally</c>).
/// </para>
/// The class leaves no payroll run live outside its months, no batch in flight but M0's posted batch, no rule changed, no version
/// published and no intervention open.
/// </summary>
[Trait("Plan", "64")]
[Trait("Wave", "1")]
[RequiredAcceptance]
public class AcSep64FinalSettlementTests
{
    private const string Ac = "AC-SEP-64";
    private const string Template = AcceptanceLeaverFixture.TemplatePersona;
    private const string Law53Template = AcceptanceLeaverFixture.Law53Template;
    private const string Processor = "payroll-processor";
    private const string Approver = "payroll-approver";
    private const string Poster = "a-payroll-poster";
    private const string Multirole = "a-payroll-multirole";
    private const string Stack = AcceptancePayrollMonths.SettlementStack;
    private const string NoticeException = "AC-SEP-64: استثناء مهلة الإشعار — تسوية نهائية لاختبار القبول";
    private const string RecalculationReason = "AC-SEP-64f: إعادة حساب بعد مراجعة سجل الخدمة من الموارد البشرية";
    private const string CleanupReason = "AC-SEP-64: تنظيف بعد السيناريو — إلغاء ما لم يُرحَّل";
    private const string ClearanceHold = "بانتظار براءة الذمة";
    private const string EstateHold = "بانتظار حصر الإرث";
    private const string EstateNoPayment = "تسوية تركة — بانتظار حصر الإرث";
    private const string NoRulePrefix = "لا قاعدة نهاية خدمة منشورة للنظام law50/النوع";
    private const string RuleKeySuffix = "~sep064g";
    private const string MonthBlockedAr = "لا شهر حر من أشهر الصنف للجهة A على هذا المكدس (سجل أشهر الرواتب) — يلزم مكدس جديد";
    private static readonly string TenantA = AcceptanceSeedIds.AgencyAId.ToString("D");
    private static readonly TimeSpan JourneyWindow = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan SettlementWindow = TimeSpan.FromSeconds(120);

    private static Task<Sep60Scenario> StartAsync(string key, string scenario, string[] templates, params string[] personas) =>
        Sep60Scenario.StartForAsync(Ac, templates, key, scenario, personas);

    // ── Reads.

    /// <summary>The saga's row: CurrentState|IsCompensating|PendingParties|CompletedParties|LastFaultParty|LastFaultReason.</summary>
    private static async Task<string[]> SagaAsync(Guid record)
    {
        var parts = (await ReadAsync(Contracts,
            "SELECT \"CurrentState\" || '|' || \"IsCompensating\"::text || '|' || \"PendingParties\" || '|' || \"CompletedParties\" || '|' || " +
            "COALESCE(\"LastFaultParty\",'') || '|' || COALESCE(\"LastFaultReason\",'') FROM \"SeparationSagaStates\" " +
            $"WHERE \"SeparationRecordId\"='{record:D}' ORDER BY \"CreatedAt\" DESC LIMIT 1;")).Split('|', 6);
        return parts.Length == 6 ? parts : [.. parts, .. Enumerable.Repeat("", 6 - parts.Length)];
    }

    /// <summary>A checklist item of the record: IsCompleted|EvidenceRef|Notes.</summary>
    private static Task<string> ChecklistAsync(Guid record, string step) =>
        ReadAsync(Contracts, "SELECT \"IsCompleted\"::text || '|' || COALESCE(\"EvidenceRef\",'') || '|' || COALESCE(\"Notes\",'') " +
                             $"FROM \"SeparationChecklists\" WHERE \"SeparationRecordId\"='{record:D}' AND \"Step\"='{step}';");

    private static Task<long> OpenInterventionsAsync(Guid record) =>
        CountAsync(Contracts, $"SELECT count(*) FROM \"ProcessInterventions\" WHERE \"CorrelationId\"='{record:D}' AND \"Status\"='Open';");

    /// <summary>The execution's snapshot on the record: ServiceStartDate|ServiceInterruptionDays|LeaveDaysBalance|SourceLegalRegimeId.</summary>
    private static async Task<string[]> SnapshotAsync(Guid record) =>
        (await ReadAsync(Contracts,
            "SELECT COALESCE(to_char(\"ServiceStartDate\", 'YYYY-MM-DD'),'') || '|' || COALESCE(\"ServiceInterruptionDays\"::text,'') || '|' || " +
            "COALESCE(\"LeaveDaysBalance\"::text,'') || '|' || COALESCE(\"SourceLegalRegimeId\",'') " +
            $"FROM \"SeparationRecords\" WHERE \"Id\"='{record:D}';")).Split('|');

    private static async Task<Guid?> SettlementOfAsync(Guid record)
    {
        var text = await ReadAsync(Payroll, $"SELECT COALESCE(\"Id\"::text,'') FROM \"EndOfServiceSettlements\" WHERE \"SeparationRecordId\"='{record:D}' LIMIT 1;");
        return Guid.TryParse(text, out var id) ? id : null;
    }

    /// <summary>The settlement's row: Status|ClearanceStatus|HoldReason|StatusBeforeHold.</summary>
    private static async Task<string[]> SettlementStateAsync(Guid settlement) =>
        (await ReadAsync(Payroll,
            "SELECT \"Status\" || '|' || \"ClearanceStatus\" || '|' || COALESCE(\"HoldReason\",'') || '|' || COALESCE(\"StatusBeforeHold\",'') " +
            $"FROM \"EndOfServiceSettlements\" WHERE \"Id\"='{settlement:D}';")).Split('|');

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

    private static async Task<Guid> AwaitSettlementAsync(Guid record, string label)
    {
        Guid? id = null;
        Assert.True(await PollAsync(async () => (id = await SettlementOfAsync(record)) is not null, SettlementWindow),
            $"No settlement for {label}'s separation: {string.Join('|', await SagaAsync(record))}");
        return id!.Value;
    }

    /// <summary>The settlement's clearance as Payroll heard it (its consumer), once it is <paramref name="expected"/>.</summary>
    private static async Task AwaitClearanceAsync(Guid settlement, string expected, string label) =>
        Assert.True(await PollAsync(async () => (await SettlementStateAsync(settlement))[1] == expected, SettlementWindow),
            $"{label}'s settlement did not hear the clearance {expected}: {string.Join('|', await SettlementStateAsync(settlement))}");

    // ── The separation on HR.Contracts' screens (PLAN-60's path, PLAN-61's catalog).

    private static async Task<Guid> CreateRecordAsync(ScreenSession maker, LeaverCopy copy, string type, DateOnly effective, ICollection<Guid> created,
        IReadOnlyDictionary<string, string>? extra = null)
    {
        var fields = RecordFields(copy.EmployeeId, copy.FormContract, type, effective, $"{Ac} {copy.Label}");
        foreach (var (key, value) in extra ?? new Dictionary<string, string>())
            fields[key] = value;
        var page = await maker.PostAsync($"create-{type}-{copy.Label}", "ui/hr-contracts/SeparationRecords/Create", "ui/hr-contracts/SeparationRecords/Create", fields);
        var id = await OpenRecordOfAsync(copy.EmployeeId);
        Assert.True(id is not null, $"No separation record for {copy.Label}: {(int)page.Status} {page.Alerts} {ValidationErrors(page.Html)}");
        created.Add(id!.Value);
        return id.Value;
    }

    /// <summary>
    /// Created, submitted, approved on its chain (the sensitive one for a resignation), decided, notified and executed by
    /// a-contracts-checker; answers the record once it is one of <paramref name="ends"/>.
    /// </summary>
    private static async Task<Guid> ExecutedAsync(ScreenSession maker, ScreenSession checker, LeaverCopy copy, Sep60Scenario s, ICollection<Guid> created,
        string type, DateOnly effective, IReadOnlyDictionary<string, string>? extra = null, params string[] ends)
    {
        var record = await CreateRecordAsync(maker, copy, type, effective, created, extra);
        var instance = await SubmitAsync(maker, record);
        if ((await InstanceAsync(instance)).Code == SensitiveCode)
        {
            await CustodyJourney.ApproveFromInboxAsync(CoreStep, instance, s.Recorder);
            await CustodyJourney.ApproveFromInboxAsync(ComplianceStep, instance, s.Recorder);
            await CustodyJourney.ApproveFromInboxAsync(Management, instance, s.Recorder);
        }
        else
        {
            await ApproveStandardAsync(instance, s.Recorder);
        }

        await AwaitStatusAsync(record, "Approved");
        await IssueDecisionAsync(checker, record);
        await CompleteItemAsync(checker, record, "EmployeeNotified", $"{Ac}-NOTICE-{copy.Label}");
        var page = await ExecuteAsync(checker, record);
        var expected = ends.Length == 0 ? ["Completed"] : ends;
        var end = await PollStatusAsync(record, JourneyWindow, expected);
        Assert.True(expected.Contains(end, StringComparer.Ordinal),
            $"The {type} of {copy.Label} ended {end}: {page.Alerts} {string.Join('|', await SagaAsync(record))}");
        return record;
    }

    private static IReadOnlyDictionary<string, string> Notice => new Dictionary<string, string> { ["NoticeExceptionReason"] = NoticeException };

    private static IReadOnlyDictionary<string, string> DeathCertificate(DateOnly date, string label) => new Dictionary<string, string>
    {
        ["EvidenceReference"] = $"شهادة وفاة رقم {label}",
        ["EvidenceDate"] = Iso(date)
    };

    // ── The settlement's page (ui/payroll/EndOfService) and Payroll's API.

    private static string SettlementPage(Guid settlement) => $"ui/payroll/EndOfService/Details/{settlement:D}";

    private static Task<ScreenPage> ActAsync(ScreenSession session, string step, Guid settlement, string action, IReadOnlyDictionary<string, string>? fields = null) =>
        session.PostAsync(step, SettlementPage(settlement), $"ui/payroll/EndOfService/{action}/{settlement:D}", fields);

    /// <summary>
    /// The refusal the act left on the page (its <c>eos-error</c> alert), apart from the hold banner a held settlement always shows.
    /// </summary>
    private static string ErrorOf(ScreenPage page)
    {
        var m = Regex.Match(page.Html, "data-testid=\"eos-error\"[^>]*>(?<text>.*?)</div>", RegexOptions.Singleline);
        return m.Success ? WebUtility.HtmlDecode(m.Groups["text"].Value).Trim() : "";
    }

    private static async Task<JsonElement> SettlementApiAsync(PayrollApi api, string step, Guid settlement) =>
        await api.ReadAsync(step, $"api/payroll/end-of-service/settlements/{settlement:D}");

    // ── The calculation, computed here from the rule's row and the inputs (P-11: no legal number in the class).

    private sealed record RuleRow(string Regime, string Type, int GratuityMode, int GratuityBase, string TiersJson, bool LeavePayout, int? LeaveCap,
        int LeaveDivisor, bool FinalPay, int PayeeKind, string? LegalSource);

    private sealed record VersionRow(Guid Id, string Code, string Regime, string NonWorkingDays, int DecimalPlaces, string RoundingMode, string Basis,
        int DailyRateDivisor)
    {
        public decimal Round(decimal value) =>
            decimal.Round(value, DecimalPlaces, RoundingMode == "ToEven" ? MidpointRounding.ToEven : MidpointRounding.AwayFromZero);
    }

    private sealed record ExpectedLine(string Kind, decimal Quantity, decimal Amount, string Basis);

    private static async Task<RuleRow> RuleAsync(Guid rule)
    {
        var p = (await ReadAsync(Payroll,
            "SELECT \"RegimeCode\" || '|' || \"SeparationTypeCode\" || '|' || \"GratuityMode\"::text || '|' || \"GratuityBase\"::text || '|' || " +
            "\"GratuityTiersJson\" || '|' || \"LeavePayout\"::text || '|' || COALESCE(\"LeavePayoutMaxDays\"::text,'') || '|' || \"LeaveDailyDivisor\"::text || '|' || " +
            "\"FinalPay\"::text || '|' || \"PayeeKind\"::text || '|' || COALESCE(\"LegalSourceId\",'') " +
            $"FROM \"EosRules\" WHERE \"Id\"='{rule:D}';")).Split('|');
        Assert.True(p.Length == 11, $"The rule {rule:D} is not readable: {string.Join('|', p)}");
        return new RuleRow(p[0], p[1], int.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3], CultureInfo.InvariantCulture), p[4], p[5] == "true",
            p[6].Length == 0 ? null : int.Parse(p[6], CultureInfo.InvariantCulture), int.Parse(p[7], CultureInfo.InvariantCulture), p[8] == "true",
            int.Parse(p[9], CultureInfo.InvariantCulture), p[10].Length == 0 ? null : p[10]);
    }

    private static async Task<VersionRow> VersionAsync(Guid version)
    {
        var p = (await ReadAsync(Payroll,
            "SELECT \"Code\" || '|' || COALESCE(\"RegimeCode\",'') || '|' || \"NonWorkingDays\" || '|' || \"DecimalPlaces\"::text || '|' || " +
            "\"RoundingMode\" || '|' || \"ProrationDaysBasis\" || '|' || \"DailyRateDivisor\"::text " +
            $"FROM \"PayrollConfigurations\" WHERE \"Id\"='{version:D}';")).Split('|');
        Assert.True(p.Length == 7, $"The version {version:D} is not readable: {string.Join('|', p)}");
        return new VersionRow(version, p[0], p[1], p[2], int.Parse(p[3], CultureInfo.InvariantCulture), p[4], p[5], int.Parse(p[6], CultureInfo.InvariantCulture));
    }

    /// <summary>The governing version of <paramref name="regime"/> on <paramref name="day"/> for agency A, as PLAN-54's resolution orders it.</summary>
    private static async Task<Guid> GoverningVersionAsync(string regime, DateOnly day)
    {
        var text = await ReadAsync(Payroll,
            "SELECT c.\"Id\" FROM \"PayrollConfigurations\" c " +
            $"WHERE c.\"TenantId\"='{TenantA}' AND c.\"PublicationStatus\" IN ('Published','Superseded') AND (c.\"RegimeCode\"='{regime}' OR c.\"Code\"='{regime}') " +
            $"AND c.\"EffectiveFrom\"::date <= '{Iso(day)}' AND (c.\"EffectiveTo\" IS NULL OR c.\"EffectiveTo\"::date >= '{Iso(day)}') " +
            "ORDER BY (c.\"Code\" IN (SELECT a.\"Code\" FROM \"PayrollConfigurations\" a WHERE a.\"TenantId\"=c.\"TenantId\" AND a.\"IsActive\" AND a.\"PublicationStatus\"='Published')) DESC, " +
            "c.\"EffectiveFrom\" DESC, c.\"VersionNumber\" DESC, c.\"Code\", c.\"Id\" LIMIT 1;");
        Assert.True(Guid.TryParse(text, out var id), $"No version governs {regime} on {Iso(day)} in agency A.");
        return id;
    }

    /// <summary>Calendar years of service from the start (moved by the interruptions) to the effective date, its day included.</summary>
    private static decimal ServiceYears(DateOnly start, DateOnly effective, int interruptions)
    {
        var from = start.AddDays(interruptions);
        var end = effective.AddDays(1);
        if (end <= from)
            return 0m;
        var whole = end.Year - from.Year;
        if (from.AddYears(whole) > end)
            whole--;
        var anniversary = from.AddYears(whole);
        var next = from.AddYears(whole + 1);
        return whole + (decimal)(end.DayNumber - anniversary.DayNumber) / (next.DayNumber - anniversary.DayNumber);
    }

    private static int WorkingDays(DateOnly from, DateOnly to, VersionRow version, IReadOnlySet<DateOnly> holidays)
    {
        var off = version.NonWorkingDays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => Enum.Parse<DayOfWeek>(d, ignoreCase: true)).ToHashSet();
        var count = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (!off.Contains(d.DayOfWeek) && !holidays.Contains(d))
                count++;
        }

        return count;
    }

    private static DateOnly Date(JsonElement e, string name) => DateOnly.Parse(e.GetProperty(name).GetString()!, CultureInfo.InvariantCulture);

    /// <summary>
    /// The lines the rule gives for the inputs: the last days (one line per unpaid month), the leave payout (the balance, capped, by the
    /// rule's divisor), the gratuity (none, or by the tiers), what a posted line paid past the effective date, the advances' one line.
    /// </summary>
    private static List<ExpectedLine> Expect(JsonElement inputs, RuleRow rule, VersionRow version, decimal installments)
    {
        var lines = new List<ExpectedLine>();
        var holidays = inputs.GetProperty("holidays").EnumerateArray().Select(h => DateOnly.Parse(h.GetString()!, CultureInfo.InvariantCulture)).ToHashSet();
        var effective = Date(inputs, "effectiveDate");
        var baseSalary = inputs.GetProperty("baseSalary").GetDecimal();
        var allowances = inputs.GetProperty("fixedAllowances").EnumerateArray().Sum(a => a.GetProperty("amount").GetDecimal());
        var monthly = baseSalary + allowances;
        var years = version.Round(ServiceYears(Date(inputs, "serviceStartDate"), effective, inputs.GetProperty("serviceInterruptionDays").GetInt32()));

        if (rule.FinalPay)
        {
            var unpaidFrom = Date(inputs, "unpaidFrom");
            if (unpaidFrom > effective)
            {
                lines.Add(new ExpectedLine("FinalPay", 0, 0, "paid past the date"));
            }
            else
            {
                for (var month = new DateOnly(unpaidFrom.Year, unpaidFrom.Month, 1); month <= effective; month = month.AddMonths(1))
                {
                    var monthEnd = month.AddMonths(1).AddDays(-1);
                    var from = unpaidFrom > month ? unpaidFrom : month;
                    var to = effective < monthEnd ? effective : monthEnd;
                    decimal quantity, denominator;
                    if (version.Basis == "Calendar30")
                    {
                        denominator = version.DailyRateDivisor;
                        quantity = from == month && to == monthEnd ? denominator : Math.Min(denominator, to.DayNumber - from.DayNumber + 1);
                    }
                    else
                    {
                        denominator = WorkingDays(month, monthEnd, version, holidays);
                        quantity = WorkingDays(from, to, version, holidays);
                    }

                    lines.Add(new ExpectedLine("FinalPay", quantity, denominator <= 0 ? 0 : version.Round(monthly * quantity / denominator), $"{Iso(from)}..{Iso(to)}"));
                }
            }
        }

        if (rule.LeavePayout)
        {
            var balance = inputs.GetProperty("leaveDaysBalance").GetDecimal();
            var days = Math.Max(0m, rule.LeaveCap is int cap ? Math.Min(balance, cap) : balance);
            lines.Add(new ExpectedLine("LeavePayout", days, version.Round(days * baseSalary / rule.LeaveDivisor), $"balance {balance}"));
        }

        if (rule.GratuityMode == 0)
        {
            lines.Add(new ExpectedLine("Gratuity", years, 0, "no gratuity"));
        }
        else
        {
            var gratuityBase = rule.GratuityBase == 1 ? monthly : baseSalary;
            decimal previous = 0;
            using var tiers = JsonDocument.Parse(rule.TiersJson);
            foreach (var tier in tiers.RootElement.EnumerateArray())
            {
                decimal? upTo = tier.GetProperty("upToYears").ValueKind == JsonValueKind.Null ? null : tier.GetProperty("upToYears").GetDecimal();
                var rate = tier.GetProperty("rate").GetDecimal();
                var inTier = Math.Max(0m, Math.Min(years, upTo ?? decimal.MaxValue) - previous);
                lines.Add(new ExpectedLine("Gratuity", inTier, version.Round(inTier * rate * gratuityBase), $"tier {upTo?.ToString(CultureInfo.InvariantCulture) ?? "rest"} x {rate}"));
                if (upTo is decimal threshold)
                    previous = threshold;
                if (years <= previous)
                    break;
            }
        }

        foreach (var posted in inputs.GetProperty("postedLinesPastEffective").EnumerateArray())
        {
            var start = Date(posted, "periodStart");
            var end = Date(posted, "periodEnd");
            var after = effective.AddDays(1) > start ? effective.AddDays(1) : start;
            var daysAfter = WorkingDays(after, end, version, holidays);
            var periodDays = WorkingDays(start, end, version, holidays);
            if (daysAfter <= 0 || periodDays <= 0)
                continue;
            lines.Add(new ExpectedLine("OverpaymentRecovery", daysAfter, -version.Round(posted.GetProperty("grossPay").GetDecimal() * daysAfter / periodDays), $"{Iso(start)}..{Iso(end)}"));
        }

        foreach (var recovery in inputs.GetProperty("correctionRecoveries").EnumerateArray())
            lines.Add(new ExpectedLine("OverpaymentRecovery", 1, -recovery.GetProperty("amount").GetDecimal(), "correction recovery"));

        if (installments != 0)
        {
            var count = inputs.GetProperty("advanceInstallments").GetArrayLength();
            lines.Add(new ExpectedLine("AdvanceRecovery", count, -installments, $"{count} installments"));
        }

        return lines;
    }

    /// <summary>
    /// Reads the settlement (the API), its inputs and rule and version (their rows), checks the inputs against HR.Contracts' snapshot and the
    /// settled installments, computes the lines and the net, and compares them with the settlement's. Answers the calculation table.
    /// </summary>
    private static async Task<(JsonElement Settlement, JsonElement Inputs, object Table)> CalculatedAsync(PayrollApi api, string step, Guid settlement, Guid record)
    {
        var body = await SettlementApiAsync(api, step, settlement);
        var row = (await ReadAsync(Payroll,
            "SELECT COALESCE(\"EosRuleId\"::text,'') || '|' || COALESCE(\"FrameworkVersionId\"::text,'') || '|' || COALESCE(\"InputsJson\",'') " +
            $"FROM \"EndOfServiceSettlements\" WHERE \"Id\"='{settlement:D}';")).Split('|', 3);
        Assert.True(row.Length == 3 && Guid.TryParse(row[0], out _) && Guid.TryParse(row[1], out _), $"The settlement {settlement:D} names no rule or version.");
        using var inputsDoc = JsonDocument.Parse(row[2]);
        var inputs = inputsDoc.RootElement.Clone();
        var rule = await RuleAsync(Guid.Parse(row[0]));
        var version = await VersionAsync(Guid.Parse(row[1]));

        // The inputs are the execution's snapshot (HR.Contracts) and the installments the settlement took (Payroll's ledger).
        var snapshot = await SnapshotAsync(record);
        Assert.Equal(snapshot[0], inputs.GetProperty("serviceStartDate").GetString());
        Assert.Equal(int.Parse(snapshot[1], CultureInfo.InvariantCulture), inputs.GetProperty("serviceInterruptionDays").GetInt32());
        Assert.Equal(decimal.Parse(snapshot[2], CultureInfo.InvariantCulture), inputs.GetProperty("leaveDaysBalance").GetDecimal());
        Assert.Equal(version.Id, inputs.GetProperty("frameworkVersionId").GetGuid());
        var taken = decimal.Parse(await ReadAsync(Payroll,
            $"SELECT COALESCE(sum(\"Amount\"),0)::text FROM \"DeductionRecords\" WHERE \"SettledBySettlementId\"='{settlement:D}' AND \"DeductionType\"='AdvanceRecovery';"),
            CultureInfo.InvariantCulture);
        Assert.Equal(taken, inputs.GetProperty("advanceInstallments").EnumerateArray().Sum(d => d.GetProperty("amount").GetDecimal()));

        var expected = Expect(inputs, rule, version, taken);
        var actual = body.GetProperty("lines").EnumerateArray()
            .Where(l => l.GetProperty("kind").GetString() is not ("AssetLiabilityInfo" or "Tax"))
            .Select(l => new ExpectedLine(l.GetProperty("kind").GetString()!, l.GetProperty("quantity").GetDecimal(), l.GetProperty("amount").GetDecimal(),
                l.GetProperty("basis").GetString() ?? ""))
            .ToList();
        Assert.Equal(expected.Select(l => (l.Kind, l.Quantity, l.Amount)), actual.Select(l => (l.Kind, l.Quantity, l.Amount)));
        Assert.All(body.GetProperty("lines").EnumerateArray(), l => Assert.False(string.IsNullOrWhiteSpace(l.GetProperty("legalSourceId").GetString()),
            $"The line {l.GetProperty("kind").GetString()} names no legal reference."));
        var net = expected.Sum(l => l.Amount);
        Assert.Equal(net, body.GetProperty("netSettlement").GetDecimal());
        Assert.Equal(net > 0 ? net : 0m, body.GetProperty("netPayable").GetDecimal());
        Assert.Equal(net < 0 ? -net : 0m, body.GetProperty("receivableAmount").GetDecimal());
        Assert.Equal(64, body.GetProperty("inputsHash").GetString()!.Length);
        Assert.Equal(version.Round(ServiceYears(Date(inputs, "serviceStartDate"), Date(inputs, "effectiveDate"), inputs.GetProperty("serviceInterruptionDays").GetInt32())),
            body.GetProperty("serviceYears").GetDecimal());

        var table = new
        {
            version = new { version.Code, version.Regime, versionId = version.Id, version.NonWorkingDays, version.Basis, version.DecimalPlaces, version.RoundingMode },
            rule = new { rule.Regime, rule.Type, rule.GratuityMode, tiers = rule.TiersJson, rule.LeavePayout, rule.LeaveCap, rule.LeaveDivisor, rule.FinalPay, rule.LegalSource },
            inputs = JsonSerializer.Deserialize<object>(inputs.GetRawText()),
            expected,
            actual,
            net,
            netPayable = body.GetProperty("netPayable").GetDecimal(),
            receivable = body.GetProperty("receivableAmount").GetDecimal()
        };
        return (body, inputs, table);
    }

    private static async Task AssertEvidenceAsync(Guid record, Guid settlement)
    {
        Assert.True(await PollAsync(async () => (await ChecklistAsync(record, "PayrollSettled")).StartsWith("true|", StringComparison.Ordinal), SettlementWindow),
            $"PayrollSettled is not completed: {await ChecklistAsync(record, "PayrollSettled")}");
        Assert.Equal($"eos:{settlement:D}", (await ChecklistAsync(record, "PayrollSettled")).Split('|')[1]);
    }

    private static Task<long> FinalRecoveriesAsync(Guid employee) =>
        CountAsync(Payroll, $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"EmployeeId\"='{employee:D}' AND \"DeductionType\"='AdvanceFinalRecovery';");

    // ── The named SQL allowances (P-10, listed in scripts/sep064-validate.ps1).

    /// <summary>
    /// AC-SEP-64a's named allowance (D6): Payroll makes an advance's installments due from its approval day on, and no screen back-dates an
    /// advance, so the first <paramref name="count"/> installments of the copy's advance are moved to be due on M0's first day: the posted
    /// run of M0 applies them, and the others stay unapplied. Only the due dates move — never a marker or an amount.
    /// </summary>
    private static async Task<long> InstallmentsDueAllowanceAsync(LeaverAdvance advance, DateOnly month, int count, EvidenceRecorder recorder)
    {
        var ids = string.Join(",", advance.Installments.Take(count).Select(id => $"'{id:D}'"));
        await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Payroll,
            $"UPDATE \"DeductionRecords\" SET \"DueDate\"='{Iso(month)}', \"UpdatedAt\"=now() WHERE \"Id\" IN ({ids}) AND \"AppliedInRunId\" IS NULL;");
        var moved = await CountAsync(Payroll, $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"Id\" IN ({ids}) AND \"DueDate\"='{Iso(month)}';");
        recorder.CaptureHttp($"allowance-installments-due-{advance.AdvanceId.ToString("N")[..8]}", "SQL", "/allowance/installments-due", 200,
            new { advance = advance.AdvanceId, month = Iso(month), moved });
        return moved;
    }

    /// <summary>
    /// AC-SEP-64g's named allowance: the law50 rules that would govern the copy's type (its own and the default «*») taken out of the
    /// governing version by a reversible change of their key (never a delete). Publishing a rule-less version would govern every later
    /// date of every class on the stack. Answers the rules changed, which <see cref="UndoRuleKeyAllowanceAsync"/> puts back.
    /// </summary>
    private static async Task<string[]> RuleKeyAllowanceAsync(Guid version, string type, EvidenceRecorder recorder)
    {
        var ids = (await ReadAsync(Payroll,
                $"SELECT COALESCE(string_agg(\"Id\"::text, ','),'') FROM \"EosRules\" WHERE \"PayrollConfigurationId\"='{version:D}' " +
                $"AND \"RegimeCode\"='law50' AND \"SeparationTypeCode\" IN ('*','{type}');"))
            .Split(',', StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(ids);
        await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Payroll,
            $"UPDATE \"EosRules\" SET \"SeparationTypeCode\"=\"SeparationTypeCode\" || '{RuleKeySuffix}' WHERE \"Id\" IN ({string.Join(",", ids.Select(i => $"'{i}'"))});");
        recorder.CaptureHttp("allowance-rule-key", "SQL", "/allowance/rule-key", 200, new { version, type, rules = ids });
        return ids;
    }

    /// <summary>AC-SEP-64g's clean-up: the rules' keys put back as they were.</summary>
    private static async Task<long> UndoRuleKeyAllowanceAsync(string[] rules, EvidenceRecorder recorder)
    {
        if (rules.Length == 0)
            return 0;
        var ids = string.Join(",", rules.Select(i => $"'{i}'"));
        await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Payroll,
            $"UPDATE \"EosRules\" SET \"SeparationTypeCode\"=left(\"SeparationTypeCode\", length(\"SeparationTypeCode\") - {RuleKeySuffix.Length}) " +
            $"WHERE \"Id\" IN ({ids}) AND \"SeparationTypeCode\" LIKE '%{RuleKeySuffix}';");
        var left = await CountAsync(Payroll, $"SELECT count(*) FROM \"EosRules\" WHERE \"SeparationTypeCode\" LIKE '%{RuleKeySuffix}';");
        recorder.CaptureHttp("allowance-rule-key-undo", "SQL", "/allowance/rule-key-undo", 200, new { rules, left });
        return left;
    }

    /// <summary>
    /// What the recruitment path may leave behind since <paramref name="since"/> (AC-SEP-63f's clean-up): an open Hire intervention (the
    /// commencement watcher's, should it run between a hire and its commencement) cancelled with a reason, and an AC-HCM-29 requisition
    /// still open cancelled by central-a. Answers what could not be cleaned.
    /// </summary>
    private static async Task<List<string>> EndHireLeftoversAsync(EvidenceRecorder recorder, DateTime since)
    {
        var problems = new List<string>();
        try
        {
            var open = (await ReadAsync(Contracts,
                    "SELECT COALESCE(string_agg(\"Id\"::text, ','), '') FROM \"ProcessInterventions\" WHERE \"SagaType\"='Hire' AND \"Status\"='Open' " +
                    $"AND \"CreatedAt\" >= '{since:yyyy-MM-dd HH:mm:ss}';"))
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var id in open)
            {
                var cancelled = await Sep62Api.InterventionAsync(Checker, Guid.Parse(id), "cancel", CleanupReason);
                if (cancelled != HttpStatusCode.OK)
                    problems.Add($"hire intervention {id}: cancel answered {(int)cancelled}");
            }

            var requisitions = (await ReadAsync(Core,
                    "SELECT COALESCE(string_agg(\"Id\"::text, ','), '') FROM \"RecruitmentRequisitions\" WHERE \"JobTitle\"='وظيفة AC-HCM-29' " +
                    $"AND \"Status\" IN ('Draft','PendingApproval','Approved','Published') AND \"CreatedAt\" >= '{since:yyyy-MM-dd HH:mm:ss}';"))
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (requisitions.Length > 0)
            {
                using var central = await ScreenSession.OpenAsync(CoreStep, recorder);
                foreach (var id in requisitions)
                {
                    var page = await central.PostAsync("64-cleanup-requisition", $"ui/hr-core/RecruitmentRequisitions/Details/{id}",
                        $"ui/hr-core/RecruitmentRequisitions/Cancel/{id}", new Dictionary<string, string> { ["reason"] = CleanupReason });
                    if (await ReadAsync(Core, $"SELECT \"Status\" FROM \"RecruitmentRequisitions\" WHERE \"Id\"='{id}';") != "Cancelled")
                        problems.Add($"requisition {id} is left open ({(int)page.Status} {page.Alerts})");
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            problems.Add(ex.Message);
        }

        return problems;
    }

    // ── AC-SEP-64a and d's month: one regular month of agency A, posted with both copies in its scope.

    private sealed record PostedMonth(DateOnly Month, string RunId, string BatchId, LeaverCopy A, LeaverCopy D, LeaverAdvance Advance, object Evidence);

    private static readonly SemaphoreSlim MonthGate = new(1, 1);
    private static Task<PostedMonth>? _month;

    private static async Task<PostedMonth> PostedMonthAsync(EvidenceRecorder recorder)
    {
        await MonthGate.WaitAsync();
        try
        {
            _month ??= BuildPostedMonthAsync(recorder);
        }
        finally
        {
            MonthGate.Release();
        }

        return await _month;
    }

    /// <summary>
    /// D-PAY-22's month M0 (its regular run created first, so no other class takes it), two copies hired from M0's first day (a and d),
    /// a's earlier employment record from 2006 and its advance of six installments (three due by M0, the allowance), then M0's run
    /// calculated, approved, reviewed and posted by AC-PAY-59's people.
    /// </summary>
    private static async Task<PostedMonth> BuildPostedMonthAsync(EvidenceRecorder recorder)
    {
        using var processor = await PayrollApi.PayrollAsync(recorder, Processor, "64m");
        using var approver = await PayrollApi.PayrollAsync(recorder, Approver, "64m");
        using var poster = await PayrollApi.PayrollAsync(recorder, Poster, "64m");
        using var central = await PayrollApi.AttendanceAsync(recorder, CoreStep, "64m");
        var since = DateTime.UtcNow;
        var (month, run, refused) = await PayrollCycleDriver.CycleMonthAsync(processor, central, recorder, "64m-month", Ac, Stack, first: LeavesInTheOpenYear);
        try
        {
            var a = await AcceptanceLeaverFixture.HiredAsync("64a", month, recorder);
            var d = await AcceptanceLeaverFixture.HiredAsync("64d", month, recorder);
            await AcceptanceLeaverFixture.EmploymentRecordAsync(a, new DateOnly(2006, 3, 1), month.AddDays(-1), recorder);
            // a's annual entitlement: the effective year's (prorated at the execution) and the year before's (carried over, D-SEP-3).
            var leaveYear = EffectiveOfA(month).Year;
            // PLAN-71 (P-13): a is hired at M0, so the accrual gives him no year before. That year (30 days, none used) is loaded as an
            // agency's earlier records are: an opening file of one row, checked by a-contracts-maker and applied by a-contracts-checker
            // (once per agency and year: a second run on the same stack finds the year taken and goes on without it). The effective
            // year's balance comes from the accrual and is brought to 30 by two people.
            // A file takes this year or last year and no other. In January's first half every month free for M0 has its effective date in
            // last year: last year's own balance is then what the file gives (the accrual opens no past year), and a has no year before.
            var fileYear = Math.Min(leaveYear, TodayInDamascus().Year - 1);
            var opened = await AcceptanceLeaveBalances.OpeningRowAsync("a-contracts-maker", "a-contracts-checker", a.EmployeeId, fileYear, 30, 0);
            recorder.CaptureHttp("copy-year-before-64a", "FIXTURE", "/fixture/opening-row", 200, new { year = fileYear, effectiveYear = leaveYear, opened });
            Assert.True(await AcceptanceLeaverFixture.LeaveBalanceAsync(a, leaveYear, 30, recorder), $"a has no annual balance of {leaveYear}.");
            var advance = await AcceptanceLeaverFixture.AdvanceAsync(a, 30_000m, recorder);
            Assert.True(advance.Installments.Count >= 4, $"The advance has {advance.Installments.Count} installments; the scenario needs some left after M0.");
            Assert.Equal(3, await InstallmentsDueAllowanceAsync(advance, month, 3, recorder));

            await AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(TenantA);
            var (calculated, calculatedBody, _) = await processor.PostAsync("64m-calculate", $"api/payroll/runs/{run}/calculate");
            Assert.True(calculated == HttpStatusCode.OK, $"Calculating M0 ({AcceptancePayrollMonths.Ym(month)}) answered {(int)calculated}: {PayrollApi.Error(calculatedBody)}");
            var (submitted, submittedBody, _) = await processor.PostAsync("64m-submit", $"api/payroll/runs/{run}/submit-for-review");
            Assert.True(submitted == HttpStatusCode.OK, $"M0's submission answered {(int)submitted}: {PayrollApi.Error(submittedBody)}");
            var (approved, approvedBody, _) = await approver.PostAsync("64m-approve", $"api/payroll/runs/{run}/approve");
            Assert.True(approved == HttpStatusCode.OK, $"M0's approval answered {(int)approved}: {PayrollApi.Error(approvedBody)}");
            var approvals = await AcceptancePayrollReview.CompleteApprovalAsync(recorder, run, approvedBody, "64m");
            var review = await AcceptancePayrollReview.ReviewAsync(recorder, run, "64m");
            var (posted, postedBody, _) = await poster.PostAsync("64m-post", $"api/payroll/runs/{run}/post");
            Assert.True(posted == HttpStatusCode.OK, $"M0's posting answered {(int)posted}: {PayrollApi.Error(postedBody)}");
            var batch = await ReadAsync(Payroll, $"SELECT COALESCE(\"Id\"::text,'') FROM \"PaymentBatches\" WHERE \"PayrollRunId\"='{run}' LIMIT 1;");
            Assert.True(Guid.TryParse(batch, out _), "M0's posting made no batch.");

            foreach (var copy in new[] { a, d })
                Assert.Equal(1, await CountAsync(Payroll, $"SELECT count(*) FROM \"SalaryLines\" WHERE \"PayrollRunId\"='{run}' AND \"EmployeeId\"='{copy.EmployeeId:D}';"));
            var applied = await CountAsync(Payroll,
                $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SourceReference\"='AdvanceRequestId={advance.AdvanceId:D}' AND \"AppliedInRunId\"='{run}';");
            Assert.Equal(3, applied);
            var leftovers = await EndHireLeftoversAsync(recorder, since);
            Assert.Empty(leftovers);
            return new PostedMonth(month, run, batch, a, d, advance,
                new { month = AcceptancePayrollMonths.Ym(month), run, batch, refused, approvals, review, applied, a = a.Label, d = d.Label });
        }
        catch
        {
            await PayrollCycleDriver.CancelUnlessPostedAsync(processor, approver, "64m-cleanup", run, CleanupReason);
            throw;
        }
    }

    // ------------------------------------------------------------------------------------------------ a

    /// <summary>a's effective date: the 15th of M0+1, or today when M0+1 is the current month and its 15th is still ahead.</summary>
    private static DateOnly EffectiveOfA(DateOnly month) => new[] { month.AddMonths(1).AddDays(14), TodayInDamascus() }.Min();

    /// <summary>
    /// The months tried first for M0: a leaves in the year that is open now, so the year before it is the one the opening file takes
    /// (PLAN-71) and the carried days are proved. From 15 January on there is one.
    /// </summary>
    private static bool LeavesInTheOpenYear(DateOnly month) =>
        month.AddMonths(1).AddDays(14) is var day && day <= TodayInDamascus() && day.Year == TodayInDamascus().Year;

    [SkippableFact]
    public async Task Ac64a_Law50_the_last_days_the_leave_and_the_advance_once_from_a_service_since_2006()
    {
        var s = await StartAsync("64a",
            "AC-SEP-64a: a law50 copy hired on the recruitment path at M0's start, with an employment record from 2006 and an advance of six " +
            "installments three of which M0's posted run applied, resigned (its notice exception) with an effective date in the unpaid month " +
            "M0+1 → its years from 2006 by the calendar, no gratuity (the law50 rule), the last days of M0+1, the leave payout by the balance, " +
            "one AdvanceRecovery line for the three unapplied installments, each line with its reference, the inputs' hash; no AdvanceFinalRecovery",
            [Template], Checker, Maker, CoreStep, ComplianceStep, Management, Processor, Approver, Poster);
        s.Steps("""
            1. M0 (D-PAY-22 on prodlike-settlement): its regular run created first; two copies hired by AC-HCM-29's path from M0's first day;
               a's employment record 2006-03-01 → the day before M0 (HR.Core's form, central-a); a's advance of 30 000 (a-contracts-maker,
               a-contracts-checker) → six installments by Payroll; the first three due on M0's first day (the named allowance); a's
               annual entitlement of 30 days for the effective year and the year before (LeaveBalances, a-contracts-maker).
            2. M0 calculated, approved, reviewed and posted (payroll-processor, payroll-approver, a-payroll-approver-2, the auditors,
               a-payroll-poster): the copies' lines in it; three installments applied.
            3. a resigned (notice exception) with an effective date in M0+1, executed by a-contracts-checker → Completed.
            4. Payroll's party: a settlement whose inputs are the execution's snapshot (service from 2006) and whose lines equal those computed
               here from the governing law50 version's rule and the inputs; PayrollSettled's evidence eos:{settlement}.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var created = new List<Guid>();
        object checks;
        Guid? record = null;
        PostedMonth month;
        try
        {
            month = await PostedMonthAsync(s.Recorder);
        }
        catch (SkipException ex)
        {
            // The month's gate ran inside the shared set-up, where its stack walk finds no test: decided here, at the test.
            AcceptanceGate.RequireData(s.Recorder, false, MonthBlockedAr, ex.Message);
            throw;
        }

        s.Before(new { month = month.Evidence });
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
        {
            var effective = EffectiveOfA(month.Month);
            record = await ExecutedAsync(maker, checker, month.A, s, created, "Resignation", effective, Notice);
        }

        var settlement = await AwaitSettlementAsync(record.Value, month.A.Label);
        await AssertEvidenceAsync(record.Value, settlement);
        using var processor = await PayrollApi.PayrollAsync(s.Recorder, Processor, "64a");
        var (body, inputs, table) = await CalculatedAsync(processor, "64a-settlement", settlement, record.Value);

        Assert.Equal("2006-03-01", inputs.GetProperty("serviceStartDate").GetString());
        Assert.Equal(Iso(month.Month.AddMonths(1)), inputs.GetProperty("unpaidFrom").GetString());
        Assert.Equal(Iso(month.Month.AddMonths(1).AddDays(-1)), inputs.GetProperty("lastPaidPeriodEnd").GetString());
        var profileFrom = await ReadAsync(Payroll, $"SELECT to_char(\"EffectiveFrom\", 'YYYY-MM-DD') FROM \"EmployeePayProfiles\" WHERE \"Id\"='{inputs.GetProperty("payProfileId").GetGuid():D}';");
        Assert.Equal(Iso(month.Month), profileFrom);
        Assert.Equal(("law50", "LAW_50_2004"), (inputs.GetProperty("serviceRegimeCode").GetString(), inputs.GetProperty("payrollRegimeCode").GetString()));
        var kinds = body.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("kind").GetString()).ToList();
        Assert.Equal(1, kinds.Count(k => k == "AdvanceRecovery"));
        Assert.Contains("FinalPay", kinds);
        Assert.Contains("LeavePayout", kinds);
        Assert.All(body.GetProperty("lines").EnumerateArray().Where(l => l.GetProperty("kind").GetString() == "Gratuity"), l => Assert.Equal(0m, l.GetProperty("amount").GetDecimal()));
        var settled = await ReadAsync(Payroll,
            "SELECT string_agg(\"InstallmentNumber\"::text || ':' || COALESCE(\"AppliedInRunId\"::text,'-') || ':' || COALESCE(\"SettledBySettlementId\"::text,'-'), ',' ORDER BY \"InstallmentNumber\") " +
            $"FROM \"DeductionRecords\" WHERE \"SourceReference\"='AdvanceRequestId={month.Advance.AdvanceId:D}';");
        foreach (var part in settled.Split(','))
        {
            var p = part.Split(':');
            var number = int.Parse(p[0], CultureInfo.InvariantCulture);
            Assert.Equal(number <= 3 ? (month.RunId, "-") : ("-", settlement.ToString("D")), (p[1], p[2]));
        }

        Assert.Equal(0, await FinalRecoveriesAsync(month.A.EmployeeId));
        // The leave payout by the balance (the effective year's prorated entitlement and the year before's remaining) and the rule's cap.
        // PLAN-71 (P-13): the year before carries its 30 days (the opening file's row); only a second run on the same stack, where the
        // agency's year took its file before, has no year before, and the balance is then the effective year's earned part alone.
        var effectiveYear = EffectiveOfA(month.Month).Year;
        var yearBefore = await AcceptanceLeaveBalances.ReadAsync(month.A.EmployeeId, effectiveYear - 1);
        var leaveDays = inputs.GetProperty("leaveDaysBalance").GetDecimal();
        Assert.True(yearBefore is null ? leaveDays > 0m : leaveDays > 30m,
            $"a's leave balance: {leaveDays} (a balance of {effectiveYear - 1}: {(yearBefore is null ? "none" : yearBefore.Remaining.ToString(CultureInfo.InvariantCulture))})");
        Assert.Contains(body.GetProperty("lines").EnumerateArray(), l => l.GetProperty("kind").GetString() == "LeavePayout" && l.GetProperty("amount").GetDecimal() > 0);
        checks = new { record, settlement, table, installments = settled, profileFrom, evidence = await ChecklistAsync(record.Value, "PayrollSettled") };
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ b

    [SkippableFact]
    public async Task Ac64b_Law53_a_gratuity_by_the_tiers_from_a_service_since_2019()
    {
        var s = await StartAsync("64b",
            "AC-SEP-64b: an a-leaver-53 copy (its record law53) whose service starts in 2019 (an employment record on HR.Core's form), its " +
            "contract ended (EndOfContract, a law53 type) → its years from 2019 and a gratuity by the law53 rule's tiers, computed here",
            [Template, Law53Template], Checker, Maker, CoreStep, ComplianceStep, Management, Processor);
        s.Steps("""
            1. Fixture: a copy of a-leaver-53 (its own record classified law53, no contract); an employment record 2019-01-01 → the day before
               its hire date (central-a).
            2. Its EndOfContract (today) approved, decided, notified and executed by a-contracts-checker → Completed.
            3. Payroll's party: the governing LAW_53_2021 version's law53 rule (tiered), the service from 2019; the lines equal those computed here
               (each tier's years, its rate, the copy's base salary — its pay profile is the placeholder a copy with no contract has).
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law53Template);
        var copy = await AcceptanceLeaverFixture.CreateAsync(Law53Template, s.Recorder, AcceptanceLeaverFixture.Marker64);
        var created = new List<Guid>();
        var hire = DateOnly.Parse(await ReadAsync(Core, $"SELECT to_char(\"HireDate\", 'YYYY-MM-DD') FROM \"Employees\" WHERE \"Id\"='{copy.EmployeeId:D}';"), CultureInfo.InvariantCulture);
        await AcceptanceLeaverFixture.EmploymentRecordAsync(copy, new DateOnly(2019, 1, 1), hire.AddDays(-1), s.Recorder);
        s.Before(new { copy = copy.Label, hire = Iso(hire) });
        Guid record;
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            record = await ExecutedAsync(maker, checker, copy, s, created, "EndOfContract", TodayInDamascus());

        var settlement = await AwaitSettlementAsync(record, copy.Label);
        await AssertEvidenceAsync(record, settlement);
        using var processor = await PayrollApi.PayrollAsync(s.Recorder, Processor, "64b");
        var (body, inputs, table) = await CalculatedAsync(processor, "64b-settlement", settlement, record);
        Assert.Equal("2019-01-01", inputs.GetProperty("serviceStartDate").GetString());
        Assert.Equal(("law53", "LAW_53_2021"), (inputs.GetProperty("serviceRegimeCode").GetString(), inputs.GetProperty("payrollRegimeCode").GetString()));
        var gratuity = body.GetProperty("lines").EnumerateArray().Where(l => l.GetProperty("kind").GetString() == "Gratuity").ToList();
        Assert.True(gratuity.Count >= 2, $"The law53 gratuity has {gratuity.Count} tier line(s).");
        Assert.Equal(body.GetProperty("serviceYears").GetDecimal(), gratuity.Sum(l => l.GetProperty("quantity").GetDecimal()));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync(Law53Template));
        await s.AuditAsync(record);
        s.Checks(new { record, settlement, table });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ c

    [SkippableFact]
    public async Task Ac64c_A_debt_beyond_the_entitlement_is_a_receivable_and_nothing_is_payable()
    {
        var s = await StartAsync("64c",
            "AC-SEP-64c: the debt copy — a copy of a-leaver given an advance larger than its entitlement on HR.Contracts' own path — " +
            "terminated → its AdvanceRecovery line takes every installment once, the net is negative: an EmployeeReceivable for the difference, " +
            "the net payable 0",
            [Template], Checker, Maker, CoreStep, Management, Processor);
        s.Steps("""
            1. Fixture: a copy of a-leaver (law50); an advance of 100 000 filed by a-contracts-maker and approved by a-contracts-checker →
               Payroll's installments.
            2. Its Termination (today) executed by a-contracts-checker → Completed.
            3. Payroll's party: the lines computed here; net < 0 → NetPayable 0, ReceivableAmount = −net, one EmployeeReceivable of that
               amount; every installment marked by the settlement.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker64);
        var created = new List<Guid>();
        var advance = await AcceptanceLeaverFixture.AdvanceAsync(copy, 100_000m, s.Recorder);
        s.Before(new { copy = copy.Label, advance });
        Guid record;
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            record = await ExecutedAsync(maker, checker, copy, s, created, "Termination", TodayInDamascus());

        var settlement = await AwaitSettlementAsync(record, copy.Label);
        await AssertEvidenceAsync(record, settlement);
        using var processor = await PayrollApi.PayrollAsync(s.Recorder, Processor, "64c");
        var (body, _, table) = await CalculatedAsync(processor, "64c-settlement", settlement, record);
        var receivable = body.GetProperty("receivableAmount").GetDecimal();
        Assert.True(receivable > 0, "The debt copy's settlement has no receivable.");
        Assert.Equal(0m, body.GetProperty("netPayable").GetDecimal());
        var receivables = body.GetProperty("receivables").EnumerateArray().ToList();
        Assert.Single(receivables);
        Assert.Equal(receivable, receivables[0].GetProperty("amount").GetDecimal());
        Assert.Equal(advance.Installments.Count, await CountAsync(Payroll, $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SettledBySettlementId\"='{settlement:D}';"));
        Assert.Equal(0, await FinalRecoveriesAsync(copy.EmployeeId));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record);
        s.Checks(new { record, settlement, table, receivables = JsonSerializer.Deserialize<object>(body.GetProperty("receivables").GetRawText()) });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ d

    [SkippableFact]
    public async Task Ac64d_Paid_past_the_effective_date_is_recovered_and_the_last_days_are_zero()
    {
        var s = await StartAsync("64d",
            "AC-SEP-64d: a copy in M0, which agency A's regular run posted in full with the copy in its scope, resigned with an effective date " +
            "inside M0 → an OverpaymentRecovery line for the working days after the effective date (its posted line's gross), FinalPay 0",
            [Template], Checker, Maker, CoreStep, ComplianceStep, Management, Processor, Approver, Poster);
        s.Steps("""
            1. M0 as AC-SEP-64a's (one month for both, posted in full).
            2. d resigned (notice exception) with M0's 20th as its effective date, executed → Completed.
            3. Payroll's party: FinalPay 0 (M0 paid him past the date), OverpaymentRecovery = the posted line's gross × the working days after the
               date ÷ M0's working days (the version's days and holidays), computed here; the posted line's gross read from the run.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var created = new List<Guid>();
        PostedMonth month;
        try
        {
            month = await PostedMonthAsync(s.Recorder);
        }
        catch (SkipException ex)
        {
            // The month's gate ran inside the shared set-up, where its stack walk finds no test: decided here, at the test.
            AcceptanceGate.RequireData(s.Recorder, false, MonthBlockedAr, ex.Message);
            throw;
        }

        s.Before(new { month = month.Evidence });
        Guid record;
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            record = await ExecutedAsync(maker, checker, month.D, s, created, "Resignation", month.Month.AddDays(19), Notice);

        var settlement = await AwaitSettlementAsync(record, month.D.Label);
        await AssertEvidenceAsync(record, settlement);
        using var processor = await PayrollApi.PayrollAsync(s.Recorder, Processor, "64d");
        var (body, inputs, table) = await CalculatedAsync(processor, "64d-settlement", settlement, record);
        var gross = decimal.Parse(await ReadAsync(Payroll,
            $"SELECT \"GrossPay\"::text FROM \"SalaryLines\" WHERE \"PayrollRunId\"='{month.RunId}' AND \"EmployeeId\"='{month.D.EmployeeId:D}';"), CultureInfo.InvariantCulture);
        var posted = inputs.GetProperty("postedLinesPastEffective").EnumerateArray().ToList();
        Assert.Single(posted);
        Assert.Equal(gross, posted[0].GetProperty("grossPay").GetDecimal());
        var lines = body.GetProperty("lines").EnumerateArray().ToList();
        Assert.Contains(lines, l => l.GetProperty("kind").GetString() == "OverpaymentRecovery" && l.GetProperty("amount").GetDecimal() < 0);
        Assert.All(lines.Where(l => l.GetProperty("kind").GetString() == "FinalPay"), l => Assert.Equal(0m, l.GetProperty("amount").GetDecimal()));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record);
        s.Checks(new { record, settlement, table, postedGross = gross, run = month.RunId });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ e

    [SkippableFact]
    public async Task Ac64e_Paid_by_an_order_on_the_single_path_once_the_clearance_closes()
    {
        var s = await StartAsync("64e",
            "AC-SEP-64e: payroll-approver approves; a-payroll-poster's payment request while the copy's custody is open is refused «بانتظار " +
            "براءة الذمة»; the custody returned → the clearance Closed (Payroll's consumer) → the request accepted → a final-settlement batch " +
            "with one order to the verified account → process, ack, the settlement by two people → Paid. Negative: a-payroll-multirole " +
            "approves a second copy's settlement and then asks for its payment → refused",
            [Template], Checker, Maker, CoreStep, Management, Processor, Approver, Poster, Multirole, "a-logistics-maker");
        s.Steps("""
            1. Fixture: a copy hired by AC-HCM-29's path from the previous month's first day (its last days unpaid: a net to pay); its verified
               account (payroll-processor registers, payroll-approver verifies); its custody (PLAN-62's CustodyAsync).
            2. Its Termination (today) executed → Completed, the clearance Open → the settlement held «بانتظار براءة الذمة».
            3. payroll-approver approves it on its page (its stage Approved, still held); a-payroll-poster's request → refused with the hold.
            4. The custody returned (a-logistics-maker) → Closed → the settlement Approved; a-payroll-poster's request → accepted: one batch,
               one order of the net payable to the verified account.
            5. a-payroll-poster processes and acknowledges; asks the settlement with the statement; payroll-approver decides → Paid.
            6. Negative: a second copy terminated → Draft; a-payroll-multirole (every payroll role in one token) approves it, then asks its
               payment → both refused by Payroll's conflict check (D-PAY-20: such a token passes no financial act, 403); nothing changes.
               The application's own rule behind it (the approver never asks the payment) is Sep064PaymentPathTests' and the state tests'.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var created = new List<Guid>();
        var since = DateTime.UtcNow;
        var start = new DateOnly(TodayInDamascus().Year, TodayInDamascus().Month, 1).AddMonths(-1);
        var copy = await AcceptanceLeaverFixture.HiredAsync("64e", start, s.Recorder);
        var second = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker64);
        using var processor = await PayrollApi.PayrollAsync(s.Recorder, Processor, "64e");
        using var approver = await PayrollApi.PayrollAsync(s.Recorder, Approver, "64e");
        using var poster = await PayrollApi.PayrollAsync(s.Recorder, Poster, "64e");
        var account = await AcceptanceLeaverFixture.VerifiedAccountAsync(copy, processor, approver, "SEP64E", s.Recorder);
        var custody = await AcceptanceLeaverFixture.CustodyAsync(copy, s.Recorder);
        var custodyReturned = false;
        object checks;
        List<string> leftovers;
        try
        {
            s.Before(new { copy = copy.Label, second = second.Label, account, custody, start = Iso(start) });
            Guid record, secondRecord;
            using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
            using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            {
                record = await ExecutedAsync(maker, checker, copy, s, created, "Termination", TodayInDamascus());
                secondRecord = await ExecutedAsync(maker, checker, second, s, created, "Termination", TodayInDamascus());
            }

            var settlement = await AwaitSettlementAsync(record, copy.Label);
            await AwaitClearanceAsync(settlement, "Open", copy.Label);
            var held = await SettlementStateAsync(settlement);
            Assert.Equal(("OnHold", "Draft"), (held[0], held[3]));
            Assert.Contains(ClearanceHold, held[2], StringComparison.Ordinal);
            var (_, _, table) = await CalculatedAsync(processor, "64e-settlement", settlement, record);

            ScreenPage approved, refused;
            using (var page = await ScreenSession.OpenAsync(Approver, s.Recorder))
                approved = await ActAsync(page, "64e-approve", settlement, "Approve");
            Assert.True((int)approved.Status < 400, $"Approve: {(int)approved.Status} {approved.Alerts}");
            Assert.Equal(("OnHold", "Approved"), ((await SettlementStateAsync(settlement))[0], (await SettlementStateAsync(settlement))[3]));
            using (var page = await ScreenSession.OpenAsync(Poster, s.Recorder))
                refused = await ActAsync(page, "64e-request-held", settlement, "RequestPayment");
            Assert.Contains(ClearanceHold, ErrorOf(refused), StringComparison.Ordinal);
            Assert.Equal(0, await CountAsync(Payroll, $"SELECT count(*) FROM \"PaymentBatches\" WHERE \"EndOfServiceSettlementId\"='{settlement:D}';"));

            await AcceptanceLeaverFixture.ReturnCustodyAsync(copy, custody, s.Recorder);
            custodyReturned = true;
            Assert.True(await PollAsync(async () => await ReadAsync(Contracts, $"SELECT \"ClearanceStatus\"::text FROM \"SeparationRecords\" WHERE \"Id\"='{record:D}';") is "Closed" or "2",
                SettlementWindow), "The separation's clearance did not close after the custody's return.");
            await AwaitClearanceAsync(settlement, "Closed", copy.Label);
            Assert.Equal("Approved", (await SettlementStateAsync(settlement))[0]);

            ScreenPage requested;
            using (var page = await ScreenSession.OpenAsync(Poster, s.Recorder))
                requested = await ActAsync(page, "64e-request", settlement, "RequestPayment");
            Assert.Equal("PaymentRequested", (await SettlementStateAsync(settlement))[0]);
            var batch = await ReadAsync(Payroll, $"SELECT \"Id\"::text FROM \"PaymentBatches\" WHERE \"EndOfServiceSettlementId\"='{settlement:D}';");
            Assert.True(Guid.TryParse(batch, out _), $"No batch after the request: {requested.Alerts}");
            var netPayable = (await SettlementApiAsync(processor, "64e-requested", settlement)).GetProperty("netPayable").GetDecimal();
            var order = (await ReadAsync(Payroll,
                "SELECT count(*)::text || '|' || COALESCE(sum(\"Amount\"),0)::text || '|' || COALESCE(min(\"EndOfServiceSettlementId\"::text),'') || '|' || " +
                $"(min(\"BeneficiaryIban\")='{AcceptancePayrollAccounts.Iban(copy.EmployeeId.ToString("D"), "SEP64E")}')::text || '|' || COALESCE(min(\"PayrollRunId\"::text),'') " +
                $"FROM \"PaymentOrders\" WHERE \"PaymentBatchId\"='{batch}';")).Split('|');
            Assert.Equal(("1", netPayable, settlement.ToString("D"), "true", ""), (order[0], decimal.Parse(order[1], CultureInfo.InvariantCulture), order[2], order[3], order[4]));

            var (processed, processedBody, _) = await poster.PostAsync("64e-process", $"api/payroll/payment-batches/{batch}/process");
            Assert.True(processed == HttpStatusCode.OK, $"process answered {(int)processed}: {PayrollApi.Error(processedBody)}");
            var (acked, ackedBody, _) = await poster.PostAsync("64e-ack", $"api/payroll/payment-batches/{batch}/ack", new { channelReference = $"ACK-{Ac}-{copy.Label}" });
            Assert.True(acked == HttpStatusCode.OK, $"ack answered {(int)acked}: {PayrollApi.Error(ackedBody)}");
            Assert.Equal("PaymentRequested", (await SettlementStateAsync(settlement))[0]);
            var (asked, askedBody, _) = await poster.PostAsync("64e-settlement-request", $"api/payroll/payment-batches/{batch}/settlement-requests",
                new { statementReference = $"STMT-{Ac}-{copy.Label}", settledAmount = netPayable, reason = "كشف المصرف يطابق صافي التسوية النهائية" });
            Assert.True(asked == HttpStatusCode.Accepted, $"settlement-requests answered {(int)asked}: {PayrollApi.Error(askedBody)}");
            Assert.Equal("PaymentRequested", (await SettlementStateAsync(settlement))[0]);
            var requestId = askedBody.GetProperty("requestId").GetGuid();
            var (decided, decidedBody, _) = await approver.PostAsync("64e-decide", $"api/payroll/dual-control/{requestId:D}/decide", new { approve = true, notes = "طابق الكشف" });
            Assert.True(decided == HttpStatusCode.OK, $"decide answered {(int)decided}: {PayrollApi.Error(decidedBody)}");
            Assert.True(await PollAsync(async () => (await SettlementStateAsync(settlement))[0] == "Paid", TimeSpan.FromSeconds(30)),
                $"The settlement is {(await SettlementStateAsync(settlement))[0]} after the batch's settlement.");
            Assert.Equal("Settled", await ReadAsync(Payroll, $"SELECT \"Status\" FROM \"PaymentBatches\" WHERE \"Id\"='{batch}';"));

            // The negative: one person who would approve the second copy's settlement and then ask its payment. a-payroll-multirole's token
            // carries every payroll role, and Payroll's conflict check (D-PAY-20) refuses it both acts before the settlement's own rule.
            var secondSettlement = await AwaitSettlementAsync(secondRecord, second.Label);
            await AwaitClearanceAsync(secondSettlement, "Closed", second.Label);
            ScreenPage multiApprove, multiRequest;
            using (var page = await ScreenSession.OpenAsync(Multirole, s.Recorder))
            {
                multiApprove = await ActAsync(page, "64e-multirole-approve", secondSettlement, "Approve");
                multiRequest = await ActAsync(page, "64e-multirole-request", secondSettlement, "RequestPayment");
            }

            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (multiApprove.Status, multiRequest.Status));
            Assert.Equal("Draft", (await SettlementStateAsync(secondSettlement))[0]);
            Assert.Equal("", await ReadAsync(Payroll, $"SELECT COALESCE(\"ApprovedBy\"::text,'') FROM \"EndOfServiceSettlements\" WHERE \"Id\"='{secondSettlement:D}';"));
            Assert.Equal(0, await CountAsync(Payroll, $"SELECT count(*) FROM \"PaymentBatches\" WHERE \"EndOfServiceSettlementId\"='{secondSettlement:D}';"));
            checks = new
            {
                record,
                settlement,
                table,
                batch,
                order,
                refused = refused.Alerts,
                requested = requested.Alerts,
                second = new { secondRecord, secondSettlement, approve = (int)multiApprove.Status, request = (int)multiRequest.Status }
            };
        }
        finally
        {
            if (!custodyReturned)
                await AcceptanceLeaverFixture.ReturnCustodyAsync(copy, custody, s.Recorder);
            leftovers = await EndHireLeftoversAsync(s.Recorder, since);
        }

        Assert.Empty(leftovers);

        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync([.. created.Select(c => (Guid?)c)]);
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ f

    [SkippableFact]
    public async Task Ac64f_No_typed_amount_and_no_approval_by_whoever_recalculated()
    {
        var s = await StartAsync("64f",
            "AC-SEP-64f: POST ui/payroll/EndOfService/Create with amounts → 404, its GET → 404; a-payroll-multirole recalculates with a reason " +
            "and then approves → refused (Payroll's conflict check, D-PAY-20); the recalculator never approves; MarkPaid → 404",
            [Template], Checker, Maker, CoreStep, Management, Multirole, Processor, Approver);
        s.Steps("""
            1. Fixture: a copy of a-leaver, terminated today → its settlement Draft (no clearance item: Closed).
            2. GET and POST ui/payroll/EndOfService/Create (with amounts) → 404; POST ui/payroll/EndOfService/MarkPaid/{id} → 404.
            3. a-payroll-multirole (every payroll role in one token) recalculates it with a reason → 403, then approves it → 403 (D-PAY-20:
               such a token passes no financial act); nothing changes.
            4. payroll-processor recalculates it with a reason → revision 2, recalculated by him (HR.Core's service record read again);
               his approval → 403 (the recalculator holds no approval); payroll-approver, another person, approves → Approved.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker64);
        var created = new List<Guid>();
        Guid record;
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            record = await ExecutedAsync(maker, checker, copy, s, created, "Termination", TodayInDamascus());
        var settlement = await AwaitSettlementAsync(record, copy.Label);
        await AwaitClearanceAsync(settlement, "Closed", copy.Label);
        s.Before(new { copy = copy.Label, record, settlement, state = await SettlementStateAsync(settlement) });

        using var multirole = await ScreenSession.OpenAsync(Multirole, s.Recorder);
        var createGet = await multirole.GetAsync("64f-create-get", "ui/payroll/EndOfService/Create");
        var createPost = await multirole.PostAsync("64f-create-post", "ui/payroll/EndOfService/Index", "ui/payroll/EndOfService/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = copy.EmployeeId.ToString("D"),
                ["NetSettlement"] = "999999",
                ["GratuityAmount"] = "999999",
                ["LeaveBalancePayout"] = "1"
            });
        var markPaid = await multirole.PostAsync("64f-mark-paid", SettlementPage(settlement), $"ui/payroll/EndOfService/MarkPaid/{settlement:D}");
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (createGet.Status, createPost.Status, markPaid.Status));

        Task<string[]> RevisionAsync() => ReadAsync(Payroll,
                "SELECT \"Revision\"::text || '|' || COALESCE(\"RecalculatedBy\"::text,'') || '|' || COALESCE(\"RecalculationReason\",'') || '|' || COALESCE(\"ApprovedBy\"::text,'') " +
                $"FROM \"EndOfServiceSettlements\" WHERE \"Id\"='{settlement:D}';")
            .ContinueWith(t => t.Result.Split('|'), TaskScheduler.Default);
        var multiRecalculate = await ActAsync(multirole, "64f-multirole-recalculate", settlement, "Recalculate", new Dictionary<string, string> { ["reason"] = RecalculationReason });
        var multiApprove = await ActAsync(multirole, "64f-multirole-approve", settlement, "Approve");
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (multiRecalculate.Status, multiApprove.Status));
        Assert.Equal(["1", "", "", ""], await RevisionAsync());

        ScreenPage recalculated, processorApprove, approved;
        using (var processor = await ScreenSession.OpenAsync(Processor, s.Recorder))
        {
            recalculated = await ActAsync(processor, "64f-recalculate", settlement, "Recalculate", new Dictionary<string, string> { ["reason"] = RecalculationReason });
            Assert.True((int)recalculated.Status < 400 && ErrorOf(recalculated).Length == 0, $"Recalculate: {(int)recalculated.Status} {ErrorOf(recalculated)}");
            processorApprove = await ActAsync(processor, "64f-processor-approve", settlement, "Approve");
        }

        var processorId = await PersonaIdAsync(Processor);
        var after = await RevisionAsync();
        Assert.Equal(("2", processorId.ToString("D"), RecalculationReason, ""), (after[0], after[1], after[2], after[3]));
        Assert.Equal(HttpStatusCode.Forbidden, processorApprove.Status);
        Assert.Equal("Draft", (await SettlementStateAsync(settlement))[0]);
        using (var approver = await ScreenSession.OpenAsync(Approver, s.Recorder))
            approved = await ActAsync(approver, "64f-approve", settlement, "Approve");
        Assert.True((int)approved.Status < 400 && ErrorOf(approved).Length == 0, $"Approve: {(int)approved.Status} {ErrorOf(approved)}");
        Assert.Equal("Approved", (await SettlementStateAsync(settlement))[0]);
        var approverId = await PersonaIdAsync(Approver);
        Assert.Equal(approverId.ToString("D"), (await RevisionAsync())[3]);
        Assert.NotEqual(processorId, approverId);
        Assert.Equal(0, await CountAsync(Payroll, $"SELECT count(*) FROM \"EndOfServiceSettlements\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND \"SeparationRecordId\" IS NULL;"));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record);
        s.Checks(new
        {
            record,
            settlement,
            createGet = (int)createGet.Status,
            createPost = (int)createPost.Status,
            markPaid = (int)markPaid.Status,
            multirole = new { recalculate = (int)multiRecalculate.Status, approve = (int)multiApprove.Status },
            recalculation = after,
            processorApprove = (int)processorApprove.Status,
            approvedBy = (await RevisionAsync())[3],
            state = await SettlementStateAsync(settlement)
        });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ g

    [SkippableFact]
    public async Task Ac64g_No_rule_faults_the_party_into_an_intervention_never_a_settlement()
    {
        var s = await StartAsync("64g",
            "AC-SEP-64g: the copy's rule taken out of the governing version (the named allowance) → Payroll's party Faulted «لا قاعدة نهاية " +
            "خدمة منشورة للنظام law50/النوع …», an intervention, no settlement, no evidence; cleanup: the rule put back, the intervention " +
            "resumed → the settlement made → Completed",
            [Template], Checker, Maker, CoreStep, Management, Processor);
        s.Steps("""
            1. Fixture: a copy of a-leaver. The governing LAW_50_2004 version of today (PLAN-54's order) read; its law50 rules for «*» and
               Termination re-keyed (the named allowance, reversible).
            2. Its Termination (today) executed → the saga AwaitingIntervention: Payroll's party faulted with the missing rule's message; an
               open intervention; no settlement; PayrollSettled not completed.
            3. Cleanup (finally): the rules' keys put back; the intervention resumed by a-contracts-checker → the settlement made →
               Completed, its evidence eos:{settlement}.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker64);
        var created = new List<Guid>();
        var version = await GoverningVersionAsync("LAW_50_2004", TodayInDamascus());
        var rules = await RuleKeyAllowanceAsync(version, "Termination", s.Recorder);
        Guid? record = null;
        object faulted;
        long left;
        try
        {
            s.Before(new { copy = copy.Label, version, rules });
            using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
            using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
                record = await ExecutedAsync(maker, checker, copy, s, created, "Termination", TodayInDamascus(), null, "AwaitingIntervention");

            var saga = await SagaAsync(record.Value);
            Assert.Equal("Payroll", saga[4]);
            Assert.StartsWith(NoRulePrefix, saga[5], StringComparison.Ordinal);
            // The record's status and the intervention's row are written by two consumers of one message: wait for the row.
            Assert.True(await PollAsync(async () => await OpenInterventionsAsync(record.Value) == 1, TimeSpan.FromSeconds(30)),
                $"No open intervention for the faulted separation: {await OpenInterventionsAsync(record.Value)}");
            Assert.Null(await SettlementOfAsync(record.Value));
            Assert.StartsWith("false|", await ChecklistAsync(record.Value, "PayrollSettled"), StringComparison.Ordinal);
            faulted = new { saga, intervention = await OpenInterventionsAsync(record.Value), checklist = await ChecklistAsync(record.Value, "PayrollSettled") };
        }
        finally
        {
            left = await UndoRuleKeyAllowanceAsync(rules, s.Recorder);
        }

        Assert.Equal(0, left);
        var intervention = await Sep62Api.OpenInterventionAsync("Separation", record!.Value, TimeSpan.FromSeconds(30));
        Assert.NotNull(intervention);
        Assert.Equal(HttpStatusCode.OK, await Sep62Api.InterventionAsync(Checker, intervention.Value, "resume"));
        Assert.Equal("Completed", await PollStatusAsync(record.Value, JourneyWindow, "Completed", "Cancelled"));
        var settlement = await AwaitSettlementAsync(record.Value, copy.Label);
        await AssertEvidenceAsync(record.Value, settlement);
        Assert.Equal(0, await OpenInterventionsAsync(record.Value));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record);
        s.Checks(new { record, version, rules, faulted, settlement, ended = await StatusAsync(record.Value) });
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ h

    [SkippableFact]
    public async Task Ac64h_A_rehired_employee_s_first_run_applies_none_of_the_previous_episode_s_installments()
    {
        var s = await StartAsync("64h",
            "AC-SEP-64h: a copy settled with unapplied installments, rehired on PLAN-63's path → the regular run of the month he starts in " +
            "(calculated, then cancelled) applies none of the previous episode's installments and lists none",
            [Template], Checker, Maker, CoreStep, Management, Processor, Approver);
        s.Steps("""
            1. Fixture: a copy of a-leaver with an approved advance (Payroll's installments, none applied).
            2. Its Retirement (today) executed → Completed; its settlement takes every installment (marked by it).
            3. Rehired on PLAN-63's path (an accepted application, central-a links him, the hire through its saga) → Active, a new pay profile
               from his new start.
            4. The regular run of the month of that start (rule rehire-month) created and calculated by payroll-processor: his line is in it,
               none of the installments applied by it, no advance recovery among his line's components; then the run cancelled.
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker64);
        var created = new List<Guid>();
        var advance = await AcceptanceLeaverFixture.AdvanceAsync(copy, 30_000m, s.Recorder);
        using var processor = await PayrollApi.PayrollAsync(s.Recorder, Processor, "64h");
        using var approver = await PayrollApi.PayrollAsync(s.Recorder, Approver, "64h");
        var since = DateTime.UtcNow;
        string? run = null;
        object checks;
        List<string> leftovers;
        try
        {
            Guid record;
            using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
            using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
                record = await ExecutedAsync(maker, checker, copy, s, created, "Retirement", TodayInDamascus());
            var settlement = await AwaitSettlementAsync(record, copy.Label);
            Assert.Equal(advance.Installments.Count, await CountAsync(Payroll, $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SettledBySettlementId\"='{settlement:D}';"));
            s.Before(new { copy = copy.Label, advance, record, settlement });

            var application = await AcHcm29HireContractTests.PrepareRehireApplicationAsync("64h");
            var (hired, page) = await application.LinkAsync(copy.EmployeeId, "64h-link");
            Assert.True(hired, $"The copy's rehire was refused: {AcS2s42TrustBoundaryTests.Alerts(page)} {ValidationErrors(page)}");
            await application.CompleteAsync(copy.EmployeeId, "64h-complete");
            Assert.True(await PollAsync(async () => await ReadAsync(Core, $"SELECT \"CurrentStatus\"::text FROM \"Employees\" WHERE \"Id\"='{copy.EmployeeId:D}';") == "0", JourneyWindow),
                "The rehired copy is not Active after its hire saga.");
            string from = "";
            Assert.True(await PollAsync(async () => (from = await ReadAsync(Payroll,
                    $"SELECT COALESCE(to_char(max(\"EffectiveFrom\"), 'YYYY-MM-DD'),'') FROM \"EmployeePayProfiles\" WHERE \"EmployeeId\"='{copy.EmployeeId:D}' AND \"IsActive\";")).Length > 0,
                JourneyWindow), "The rehired copy has no active pay profile.");
            var start = DateOnly.Parse(from, CultureInfo.InvariantCulture);
            var month = new DateOnly(start.Year, start.Month, 1);

            DateOnly runMonth;
            string runId;
            IReadOnlyList<string> refused;
            try
            {
                (runMonth, runId, refused) = await AcceptancePayrollMonths.CreateRunAsync(processor.Http, s.Recorder, "64h-run", [month]);
            }
            catch (SkipException ex)
            {
                AcceptanceGate.RequireData(s.Recorder, false, MonthBlockedAr, ex.Message);
                throw;
            }

            run = runId;
            Assert.Equal(month, runMonth);
            await AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync(TenantA);
            var (calculated, calculatedBody, _) = await processor.PostAsync("64h-calculate", $"api/payroll/runs/{run}/calculate");
            Assert.True(calculated == HttpStatusCode.OK, $"Calculating {AcceptancePayrollMonths.Ym(month)} answered {(int)calculated}: {PayrollApi.Error(calculatedBody)}");
            var line = await ReadAsync(Payroll, $"SELECT COALESCE(\"Id\"::text,'') FROM \"SalaryLines\" WHERE \"PayrollRunId\"='{run}' AND \"EmployeeId\"='{copy.EmployeeId:D}' LIMIT 1;");
            Assert.True(Guid.TryParse(line, out _), $"The rehired copy has no line in the run of {AcceptancePayrollMonths.Ym(month)}.");
            Assert.Equal(0, await CountAsync(Payroll,
                $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SourceReference\"='AdvanceRequestId={advance.AdvanceId:D}' AND \"AppliedInRunId\" IS NOT NULL;"));
            Assert.Equal(advance.Installments.Count, await CountAsync(Payroll,
                $"SELECT count(*) FROM \"DeductionRecords\" WHERE \"SourceReference\"='AdvanceRequestId={advance.AdvanceId:D}' AND \"SettledBySettlementId\"='{settlement:D}';"));
            var components = await ReadAsync(Payroll,
                $"SELECT COALESCE(string_agg(\"ComponentName\" || ':' || \"Amount\"::text, ' / '),'') FROM \"SalaryLineComponents\" WHERE \"SalaryLineId\"='{line}';");
            Assert.DoesNotContain("سلف", components, StringComparison.Ordinal);
            Assert.DoesNotContain("Advance", components, StringComparison.OrdinalIgnoreCase);
            checks = new { record, settlement, start = from, month = AcceptancePayrollMonths.Ym(month), run, refused, line, components };
        }
        finally
        {
            var cancelled = run is null ? "no run" : await PayrollCycleDriver.CancelUnlessPostedAsync(processor, approver, "64h-cleanup", run, CleanupReason);
            s.Recorder.CaptureHttp("64h-cleanup-run", "CLEANUP", "/cleanup/run", 200, new { run, cancelled, since });
            leftovers = await EndHireLeftoversAsync(s.Recorder, since);
        }

        Assert.Empty(leftovers);

        Assert.Equal("Cancelled", AcceptancePayrollMonths.RunStatus(await AcceptancePayrollMonths.ReadRunAsync(processor.Http, run!)));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(created.Select(c => (Guid?)c).ToArray());
        s.Checks(checks);
        s.Recorder.WriteResult("Pass");
    }

    // ------------------------------------------------------------------------------------------------ i

    [SkippableFact]
    public async Task Ac64i_A_death_is_the_estate_s_held_until_the_heirs_are_known()
    {
        var s = await StartAsync("64i",
            "AC-SEP-64i: a copy separated by Death with its certificate → a settlement payable to the estate, held «بانتظار حصر الإرث»; " +
            "its payment request refused",
            [Template], Checker, Maker, CoreStep, Management, Approver, Poster);
        s.Steps("""
            1. Fixture: a copy of a-leaver; its Death (today) with the certificate's number and date, executed → Completed.
            2. Payroll's party: the law50 Death rule — PayeeKind Estate; the settlement OnHold «بانتظار حصر الإرث».
            3. payroll-approver approves it (its stage Approved, still held); a-payroll-poster's payment request → refused (the estate's).
            """);
        var template = await AcceptanceLeaverFixture.TemplateFingerprintAsync();
        var copy = await AcceptanceLeaverFixture.CreateAsync(Template, s.Recorder, AcceptanceLeaverFixture.Marker64);
        var created = new List<Guid>();
        var today = TodayInDamascus();
        Guid record;
        using (var maker = await ScreenSession.OpenAsync(Maker, s.Recorder))
        using (var checker = await ScreenSession.OpenAsync(Checker, s.Recorder))
            record = await ExecutedAsync(maker, checker, copy, s, created, "Death", today, DeathCertificate(today, copy.Label));
        var settlement = await AwaitSettlementAsync(record, copy.Label);
        await AssertEvidenceAsync(record, settlement);
        using var approverApi = await PayrollApi.PayrollAsync(s.Recorder, Approver, "64i");
        var body = await SettlementApiAsync(approverApi, "64i-settlement", settlement);
        Assert.Equal(("Estate", "OnHold"), (body.GetProperty("payee").GetString(), body.GetProperty("status").GetString()));
        Assert.Contains(EstateHold, body.GetProperty("holdReason").GetString(), StringComparison.Ordinal);

        ScreenPage approved, refused;
        using (var page = await ScreenSession.OpenAsync(Approver, s.Recorder))
            approved = await ActAsync(page, "64i-approve", settlement, "Approve");
        Assert.Equal(("OnHold", "Approved"), ((await SettlementStateAsync(settlement))[0], (await SettlementStateAsync(settlement))[3]));
        using (var page = await ScreenSession.OpenAsync(Poster, s.Recorder))
            refused = await ActAsync(page, "64i-request", settlement, "RequestPayment");
        Assert.Contains(EstateNoPayment, ErrorOf(refused), StringComparison.Ordinal);
        Assert.Equal(0, await CountAsync(Payroll, $"SELECT count(*) FROM \"PaymentBatches\" WHERE \"EndOfServiceSettlementId\"='{settlement:D}';"));
        Assert.Equal(template, await AcceptanceLeaverFixture.TemplateFingerprintAsync());
        await s.AuditAsync(record);
        s.Checks(new { record, settlement, payee = body.GetProperty("payee").GetString(), hold = body.GetProperty("holdReason").GetString(), approved = approved.Alerts, refused = refused.Alerts });
        s.Recorder.WriteResult("Pass");
    }
}
