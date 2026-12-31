using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>An employee's annual balance of one year, as the database holds it.</summary>
internal sealed record AnnualBalance(Guid Id, int Total, int Used, DateOnly? EntitlementFrom)
{
    public int Remaining => Total - Used;
}

/// <summary>
/// PLAN-71 (P-13): an acceptance class's annual balance through the product, never by SQL. A hire gets his balances from the accrual (a
/// message, so a class waits for it by query within a window); a year the accrual did not open is made by HR.Contracts' Create page (the
/// policy's entitlement in proportion to the service start: no number is typed); a scenario that needs a fixed number brings the balance
/// to it by an adjustment that one person records (a-contracts-maker) and another approves (a-contracts-checker). Reads go through the
/// read-only role.
/// </summary>
internal static class AcceptanceLeaveBalances
{
    private const string Contracts = "hr_contracts_db";

    public static async Task<AnnualBalance?> ReadAsync(Guid employee, int year)
    {
        var row = await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Contracts,
            $"SELECT \"Id\" || '|' || \"TotalEntitlement\" || '|' || \"Used\" || '|' || coalesce(\"EntitlementFrom\"::text, '') FROM \"LeaveBalances\" " +
            $"WHERE \"EmployeeId\" = '{employee:D}' AND \"LeaveType\" = 'Annual' AND \"Year\" = {year.ToString(CultureInfo.InvariantCulture)};");
        if (string.IsNullOrWhiteSpace(row))
            return null;
        var p = row.Split('|');
        return new AnnualBalance(Guid.Parse(p[0]), int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture),
            p[3].Length == 0 ? null : DateOnly.ParseExact(p[3], "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    /// <summary>The balance the accrual makes from the hire's message, read within <paramref name="seconds"/>; null when none came.</summary>
    public static async Task<AnnualBalance?> WaitAsync(Guid employee, int year, int seconds = 90)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var balance = await ReadAsync(employee, year);
            if (balance is not null || DateTime.UtcNow >= deadline)
                return balance;
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>The ledger's sums of one balance: (entitlement lines, used lines, line count).</summary>
    public static async Task<(int Entitlement, int Used, int Lines)> LinesAsync(Guid balance)
    {
        var row = await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Contracts,
            "SELECT coalesce(sum(\"Days\") FILTER (WHERE \"Side\" = 'Entitlement'), 0) || '|' || coalesce(sum(\"Days\") FILTER (WHERE \"Side\" = 'Used'), 0) " +
            $"|| '|' || count(*) FROM \"LeaveBalanceEntries\" WHERE \"LeaveBalanceId\" = '{balance:D}';");
        var p = row.Split('|');
        return (int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture));
    }

    /// <summary>Makes the year's balance on the Create page (a-contracts-maker): the policy's entitlement for the service start.</summary>
    public static async Task<AnnualBalance?> CreateAsync(ScreenSession maker, Guid employee, int year, string step)
    {
        var page = await maker.PostAsync(step, "ui/hr-contracts/LeaveBalances/Create", "ui/hr-contracts/LeaveBalances/Create",
            new Dictionary<string, string>
            {
                ["EmployeeId"] = employee.ToString("D"),
                ["LeaveType"] = "Annual",
                ["Year"] = year.ToString(CultureInfo.InvariantCulture)
            });
        Assert.True((int)page.Status < 500, $"LeaveBalances/Create: {(int)page.Status}");
        return await ReadAsync(employee, year);
    }

    /// <summary>
    /// Brings the balance's entitlement to <paramref name="target"/> by one adjustment the maker records with a reason and the checker
    /// approves (within the ceiling of 30 days); nothing when it holds it already. Answers the balance after.
    /// </summary>
    public static async Task<AnnualBalance> AdjustToAsync(
        ScreenSession maker, ScreenSession checker, Guid employee, int year, int target, string reason, string step)
    {
        var balance = await ReadAsync(employee, year) ?? throw new InvalidOperationException($"No annual balance of {year} for {employee:D}.");
        var days = target - balance.Total;
        if (days == 0)
            return balance;
        var recorded = await maker.PostAsync($"{step}-adjust", $"ui/hr-contracts/LeaveBalances/Adjust/{balance.Id:D}", $"ui/hr-contracts/LeaveBalances/Adjust/{balance.Id:D}",
            new Dictionary<string, string> { ["days"] = days.ToString(CultureInfo.InvariantCulture), ["reason"] = reason });
        Assert.True((int)recorded.Status is >= 300 and < 400, $"LeaveBalances/Adjust: {(int)recorded.Status} {recorded.Alerts}");
        var adjustment = await AcceptanceMessagingHelper.QueryAcceptancePostgresTextAsync(Contracts,
            $"SELECT \"Id\" FROM \"LeaveBalanceAdjustments\" WHERE \"LeaveBalanceId\" = '{balance.Id:D}' AND \"State\" = 'Pending' ORDER BY \"CreatedAt\" DESC LIMIT 1;");
        Assert.True(Guid.TryParse(adjustment, out var adjustmentId), $"The adjustment of {balance.Id:D} by {days} days was not recorded.");
        var approved = await checker.PostAsync($"{step}-approve", "ui/hr-contracts/LeaveBalances/Adjustments", $"ui/hr-contracts/LeaveBalances/ApproveAdjustment/{adjustmentId:D}");
        Assert.True((int)approved.Status is >= 300 and < 400, $"LeaveBalances/ApproveAdjustment: {(int)approved.Status} {approved.Alerts}");
        var after = await ReadAsync(employee, year);
        Assert.True(after is not null && after.Total == target, $"The balance of {year} is {after?.Total} after the adjustment, not {target}.");
        return after!;
    }

    /// <summary>
    /// The start of an annual leave a scenario approves: a Sunday (Friday and Saturday are not working days, so a leave of
    /// <paramref name="lengthDays"/> working days from a Sunday is that many calendar days) at least <paramref name="aheadDays"/> days
    /// after today in UTC — the approval measures the policy's notice (7 days in the acceptance seed) from the UTC date — with all its
    /// days inside one leave year: near the year's end that is the next year's first full week, whose balances the year's opening job
    /// makes 31 days ahead. The balance to read is the start's year. (A fallback to a fixed 20 December fell inside the notice from
    /// 14 December: AC-MSG-40d, 2026-12-14.)
    /// </summary>
    public static DateTime LeaveStart(int aheadDays, int lengthDays = 2)
    {
        var day = DateTime.UtcNow.Date.AddDays(aheadDays);
        while (day.DayOfWeek != DayOfWeek.Sunday)
            day = day.AddDays(1);
        if (day.AddDays(lengthDays - 1).Year != day.Year)
            day = day.AddDays(7);
        return day;
    }

    /// <summary>
    /// The opening file's API (<c>dry-run</c> or <c>apply</c>) as <paramref name="persona"/>: its status and JSON answer. What the bytes hold
    /// decides whether it is read as a sheet or as a CSV; the name is only kept.
    /// </summary>
    public static async Task<(HttpStatusCode Status, JsonElement Body)> OpeningAsync(
        string persona, string action, byte[] file, Guid? importId = null, string fileName = "opening.csv")
    {
        using var http = await Sep62Api.AntiforgeryClientAsync(persona, "ui/hr-contracts/api/leave-balances/antiforgery");
        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(content, "file", fileName);
        if (importId is Guid id)
            form.Add(new StringContent(id.ToString("D")), "importId");
        using var response = await http.PostAsync($"ui/hr-contracts/api/leave-balances/opening/{action}", form);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement.Clone());
    }

    /// <summary>
    /// A past year's annual balance of one employee, loaded as an agency's earlier records are: an opening file of one row (its
    /// entitlement and used days), checked in a dry run by <paramref name="maker"/> and applied by <paramref name="checker"/>. Answers
    /// "applied", or "year-taken" when the agency's year took its file before (a second run on the same stack: once per agency and
    /// year); any other answer fails the caller with the refusal.
    /// </summary>
    public static async Task<string> OpeningRowAsync(string maker, string checker, Guid employee, int year, int entitlement, int used)
    {
        var file = Encoding.UTF8.GetBytes("employee_id,national_id_hash,leave_type,year,entitlement,used\n" +
            string.Create(CultureInfo.InvariantCulture, $"{employee:D},,Annual,{year},{entitlement},{used}\n"));
        var (dryStatus, dry) = await OpeningAsync(maker, "dry-run", file);
        var errors = dry.TryGetProperty("errors", out var e) ? string.Join(" ", e.EnumerateArray().Select(x => x.GetString())) : string.Empty;
        if (errors.Contains("لا يُطبّق ملف ثانٍ", StringComparison.Ordinal))
            return "year-taken";
        var importId = dry.TryGetProperty("importId", out var idElement) && idElement.ValueKind == JsonValueKind.String ? idElement.GetGuid() : (Guid?)null;
        Assert.True(dryStatus == HttpStatusCode.OK && importId is not null && errors.Length == 0,
            $"The opening file's dry run for {employee:D} ({year}): {(int)dryStatus} {dry}");
        var (applyStatus, applied) = await OpeningAsync(checker, "apply", file, importId);
        var refusal = applied.TryGetProperty("refusal", out var r) ? r.GetString() ?? string.Empty : string.Empty;
        if (refusal.Contains("لا يُطبّق ملف ثانٍ", StringComparison.Ordinal))
            return "year-taken";
        Assert.True(applyStatus == HttpStatusCode.OK, $"The opening file's apply for {employee:D} ({year}): {(int)applyStatus} {applied}");
        return "applied";
    }

    /// <summary>
    /// The year's balance of a hire with at least <paramref name="minimumRemaining"/> days: the accrual's (waited for), else made on the
    /// Create page; raised by an adjustment of two people when the accrual's proportion holds fewer. Null when the employee was not in
    /// service that year (no balance can be made).
    /// </summary>
    public static async Task<AnnualBalance?> EnsureRemainingAsync(
        ScreenSession maker, ScreenSession checker, Guid employee, int year, int minimumRemaining, string reason, string step)
    {
        var balance = await WaitAsync(employee, year, seconds: 60) ?? await CreateAsync(maker, employee, year, $"{step}-create");
        if (balance is null)
            return null;
        return balance.Remaining >= minimumRemaining
            ? balance
            : await AdjustToAsync(maker, checker, employee, year, balance.Used + minimumRemaining, reason, step);
    }
}
