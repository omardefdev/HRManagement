using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Payroll.Domain.Entities;

namespace Payroll.Domain.Services.EndOfService;

/// <summary>A fixed allowance in force on the effective date (approved, recurring by its dates).</summary>
public sealed record EosAllowanceInput(Guid Id, string Name, decimal Amount);

/// <summary>A posted regular salary line of the employee whose period runs past the effective date.</summary>
public sealed record EosPostedLineInput(Guid LineId, Guid RunId, DateOnly PeriodStart, DateOnly PeriodEnd, decimal GrossPay);

/// <summary>A free deduction the settlement takes: an advance installment or a correction's recovery.</summary>
public sealed record EosDeductionInput(Guid Id, decimal Amount, int? InstallmentNumber, DateOnly? DueDate, string? Reference);

/// <summary>
/// PLAN-64 (§2): everything a settlement is calculated from, captured once and stored with it (<c>InputsJson</c>) with its fingerprint
/// (<c>InputsHash</c>), so the same inputs give the same lines. The service snapshot is the one HR.Contracts took at the execution (a
/// recalculation reads HR.Core's service record again and keeps the execution's leave balance); the rest is Payroll's own, read when
/// the settlement is calculated.
/// </summary>
public sealed record EndOfServiceInputs
{
    public required Guid EmployeeId { get; init; }
    public required Guid SeparationRecordId { get; init; }
    public required string SeparationType { get; init; }
    public required DateOnly EffectiveDate { get; init; }

    /// <summary>The service regime of the record's snapshot (<c>law50</c>, <c>law53</c>, <c>special_banking</c>, <c>special_judiciary</c>).</summary>
    public required string ServiceRegimeCode { get; init; }

    /// <summary>The payroll regime whose version governs the effective date (the record's, or <c>LAW_50_2004</c> for a special regime).</summary>
    public required string PayrollRegimeCode { get; init; }

    public string? RegimeNote { get; init; }

    public required DateOnly ServiceStartDate { get; init; }
    public int ServiceInterruptionDays { get; init; }
    public string? ServiceRecordSummary { get; init; }

    public required decimal LeaveDaysBalance { get; init; }
    public string? LeaveBalanceBasis { get; init; }

    public required Guid PayProfileId { get; init; }
    public required string PayProfileReason { get; init; }
    public required decimal BaseSalary { get; init; }
    public IReadOnlyList<EosAllowanceInput> FixedAllowances { get; init; } = [];

    /// <summary>The first day no posted regular run paid him: the day after the last posted regular period that paid him, or his profile's
    /// start.</summary>
    public required DateOnly UnpaidFrom { get; init; }
    public DateOnly? LastPaidPeriodEnd { get; init; }

    public IReadOnlyList<EosPostedLineInput> PostedLinesPastEffective { get; init; } = [];
    public IReadOnlyList<EosDeductionInput> CorrectionRecoveries { get; init; } = [];
    public IReadOnlyList<EosDeductionInput> AdvanceInstallments { get; init; } = [];

    public string ClearanceStatus { get; init; } = "Unknown";
    public int ClearanceOpenItems { get; init; }

    /// <summary>The official holidays the version names, expanded over every date the calculation counts.</summary>
    public IReadOnlyList<DateOnly> Holidays { get; init; } = [];

    public required Guid FrameworkVersionId { get; init; }
    public required string FrameworkCode { get; init; }
    public required int FrameworkVersionNumber { get; init; }
    public required int FrameworkHashSchemaVersion { get; init; }
    public string? FrameworkContentHash { get; init; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static EndOfServiceInputs? FromJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<EndOfServiceInputs>(json, JsonOptions);

    /// <summary>
    /// The fingerprint of the inputs, the rule and the version's calculation parameters: SHA-256 over a canonical text in a fixed order,
    /// lowercase hex. The same inputs, rule and version give the same hash (and the calculator, a pure function, the same lines).
    /// </summary>
    public string Hash(EosRule rule, PayrollConfiguration version)
    {
        var text = new StringBuilder();
        text.Append("eos-inputs:1\n").Append(ToJson()).Append('\n');
        text.Append(CultureInfo.InvariantCulture, $"rule:{rule.Id:N}|{rule.RegimeCode}|{rule.SeparationTypeCode}|{rule.GratuityMode}|")
            .Append(rule.GratuityTiersJson).Append('|')
            .Append(CultureInfo.InvariantCulture,
                $"{rule.GratuityBase}|{rule.LeavePayout}|{rule.LeavePayoutMaxDays?.ToString(CultureInfo.InvariantCulture) ?? "-"}|{rule.LeaveDailyDivisor}|")
            .Append(CultureInfo.InvariantCulture,
                $"{rule.FinalPay}|{rule.TaxTreatment}|{rule.PayeeKind}|{rule.LegalSourceId}|{rule.LegalStatus}|{rule.InterimExceptionId}\n");
        text.Append(CultureInfo.InvariantCulture,
            $"version:{version.Id:N}|{version.ProrationDaysBasis}|{version.DailyRateDivisor}|{version.NonWorkingDays}|{version.RoundingMode}|{version.DecimalPlaces}|{version.CurrencyCode}|{version.ContentHash}\n");
        foreach (var bracket in version.TaxBrackets.OrderBy(b => b.SortOrder).ThenBy(b => b.UpperLimit))
            text.Append(CultureInfo.InvariantCulture, $"bracket:{bracket.UpperLimit:0.00}|{bracket.RatePercent:0.####}\n");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
    }
}
