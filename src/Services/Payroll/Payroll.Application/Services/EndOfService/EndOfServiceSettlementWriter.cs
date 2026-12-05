using Payroll.Domain.Entities;
using Payroll.Domain.Enums;
using Payroll.Domain.Services.EndOfService;

namespace Payroll.Application.Services.EndOfService;

/// <summary>
/// PLAN-64 (§2, §3): writes a calculation onto its settlement — the summary amounts, the snapshot and its fingerprint, the rule and version,
/// the payee — and makes the revision's lines and, for a debt beyond the entitlement, its receivable. The caller saves, in one transaction
/// with the deductions it marks.
/// </summary>
public static class EndOfServiceSettlementWriter
{
    public const string ReceivableReason = "دين التسوية يتجاوز الاستحقاق — ذمة على الموظف (لا يُقصّ الصافي إلى صفر)";

    public static (IReadOnlyList<EndOfServiceSettlementLine> Lines, EmployeeReceivable? Receivable) Apply(
        EndOfServiceSettlement settlement, EosCalculated calc, int revision, DateTime now)
    {
        var result = calc.Result;
        settlement.Revision = revision;
        settlement.SeparationType = calc.Inputs.SeparationType;
        settlement.EffectiveDate = calc.Inputs.EffectiveDate;
        settlement.ServiceRegimeCode = calc.Inputs.ServiceRegimeCode;
        settlement.PayrollRegimeCode = calc.Inputs.PayrollRegimeCode;
        settlement.ServiceYears = result.ServiceYears;
        settlement.BaseSalary = calc.Inputs.BaseSalary;
        settlement.LeaveBalancePayout = Sum(result, EosLineKind.LeavePayout);
        settlement.GratuityAmount = Sum(result, EosLineKind.Gratuity);
        settlement.OtherCompensation = Sum(result, EosLineKind.FinalPay);
        settlement.TotalDeductions = -result.Recoveries;
        settlement.NetSettlement = result.Net;
        settlement.NetPayable = result.NetPayable;
        settlement.ReceivableAmount = result.Receivable;
        settlement.PayeeKind = result.PayeeKind;
        settlement.ClearanceStatus = calc.Inputs.ClearanceStatus;
        settlement.FrameworkVersionId = calc.Version.Id;
        settlement.EosRuleId = calc.Rule.Id;
        settlement.InputsJson = calc.Inputs.ToJson();
        settlement.InputsHash = calc.InputsHash;
        settlement.CalculatedAt = now;
        settlement.UpdatedAt = now;

        var lines = result.Lines.Select(l => new EndOfServiceSettlementLine
        {
            EndOfServiceSettlementId = settlement.Id,
            Revision = revision,
            Kind = l.Kind,
            Basis = Cut(l.Basis, EndOfServiceSettlementLine.BasisMaxLength),
            Quantity = l.Quantity,
            Rate = l.Rate,
            Amount = l.Amount,
            ExplanationAr = Cut(l.ExplanationAr, EndOfServiceSettlementLine.ExplanationMaxLength),
            LegalSourceId = l.LegalSourceId,
            SourceReference = l.SourceReference is null ? null : Cut(l.SourceReference, EndOfServiceSettlementLine.ReferenceMaxLength),
            SortOrder = l.SortOrder,
            TenantId = settlement.TenantId,
            CreatedAt = now,
            UpdatedAt = now
        }).ToList();

        EmployeeReceivable? receivable = null;
        if (result.Receivable > 0)
        {
            receivable = new EmployeeReceivable
            {
                EmployeeId = settlement.EmployeeId,
                EndOfServiceSettlementId = settlement.Id,
                Revision = revision,
                Amount = result.Receivable,
                Reason = ReceivableReason,
                TenantId = settlement.TenantId,
                CreatedAt = now,
                UpdatedAt = now
            };
        }

        return (lines, receivable);
    }

    /// <summary>The free deductions the calculation took, marked with the settlement (rule 4: no later run takes them).</summary>
    public static void MarkTaken(EndOfServiceSettlement settlement, EosCalculated calc)
    {
        foreach (var deduction in calc.Taken)
            deduction.SettledBySettlementId = settlement.Id;
    }

    private static decimal Sum(EndOfServiceCalculationResult result, EosLineKind kind) =>
        result.Lines.Where(l => l.Kind == kind).Sum(l => l.Amount);

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
