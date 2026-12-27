using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace HRManagement.AcceptanceTests;

/// <summary>PLAN-73: the class's own grade (two-person reference changes), the intervention's cancel, and Payroll's pending report.</summary>
public partial class AcMov73FinancialEffectTests
{
    private const string GradesUi = "ui/payroll/PayGrades";
    private const string ReferenceUi = "ui/payroll/PayrollReferenceChanges";

    /// <summary>The agency's active scale (the grades in force today are in it).</summary>
    private static async Task<Guid> ActiveScaleAsync() =>
        Guid.Parse(await Pay($"SELECT \"Id\"::text FROM \"SalaryScales\" WHERE \"TenantId\"='{TenantA}' AND \"IsActive\" AND \"EffectiveFrom\" <= now() " +
                             "AND (\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= now()) ORDER BY \"EffectiveFrom\" DESC LIMIT 1;"));

    private static Dictionary<string, string> GradeForm(Guid scale, string code, decimal baseSalary, string reason) => new()
    {
        ["SalaryScaleId"] = scale.ToString("D"),
        ["GradeCode"] = code,
        ["GradeNameAr"] = "درجة اختبار الخطة 73",
        ["BaseSalary"] = Money(baseSalary),
        ["MinSalary"] = Money(1_500_000m),
        ["MaxSalary"] = Money(3_000_000m),
        ["Reason"] = reason,
        ["LegalReference"] = LegalReference,
    };

    /// <summary>payroll-approver approves a reference change request payroll-processor made; it is applied.</summary>
    private static async Task ApproveReferenceAsync(ScreenSession payrollApprover, string step, string reason)
    {
        var request = await Pay($"SELECT COALESCE((SELECT \"Id\"::text FROM \"PayrollReferenceChangeRequests\" WHERE \"TenantId\"='{TenantA}' AND \"Reason\"='{reason}' " +
                                "ORDER BY \"RequestedAt\" DESC LIMIT 1), '');");
        Assert.True(Guid.TryParse(request, out _), $"{step}: no reference change request «{reason}».");
        var page = await payrollApprover.PostAsync(step, $"{ReferenceUi}/Details/{request}", $"{ReferenceUi}/Approve/{request}",
            new Dictionary<string, string> { ["note"] = $"{Ac}: اعتماد" });
        var state = await Pay($"SELECT \"State\"::text FROM \"PayrollReferenceChangeRequests\" WHERE \"Id\"='{request}';");
        Assert.True(state == "1", $"{step}: the reference change was not applied (state {state}): {page.Alerts}");
    }

    /// <summary>
    /// A grade of the class's own (code M73-…) in the active scale, requested by payroll-processor and approved by payroll-approver. PLAN-84
    /// (D-COD-6): central-a adds the code to agency A's reference first, as a new pay grade's code is the reference's.
    /// </summary>
    private static async Task<Grade> OwnGradeAsync(ScreenSession central, ScreenSession processor, ScreenSession payrollApprover, string step, decimal baseSalary)
    {
        var scale = await ActiveScaleAsync();
        var code = $"M73-{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        await AcceptanceReferenceGrades.AddAsync(central, $"{step}-reference", code, "درجة اختبار الخطة 73");
        var reason = ChangeReason(step);
        var page = await processor.PostAsync($"{step}-request", $"{GradesUi}/Create?scaleId={scale:D}", $"{GradesUi}/Create", GradeForm(scale, code, baseSalary, reason));
        Assert.True(page.Status is HttpStatusCode.OK or HttpStatusCode.Redirect or HttpStatusCode.Found, $"{step}: the grade's request answered {(int)page.Status}: {page.Alerts}");
        await ApproveReferenceAsync(payrollApprover, $"{step}-approve", reason);
        var id = await Pay($"SELECT COALESCE((SELECT \"Id\"::text FROM \"PayGrades\" WHERE \"TenantId\"='{TenantA}' AND \"GradeCode\"='{code}'), '');");
        Assert.True(Guid.TryParse(id, out var grade), $"{step}: the grade {code} was not made.");
        return new Grade(grade, code, baseSalary, 1_500_000m, 3_000_000m);
    }

    /// <summary>The grade's scale value changed by the same two-person path.</summary>
    private static async Task ChangeOwnGradeAsync(ScreenSession processor, ScreenSession payrollApprover, string step, Grade grade, decimal baseSalary)
    {
        var scale = Guid.Parse(await Pay($"SELECT \"SalaryScaleId\"::text FROM \"PayGrades\" WHERE \"Id\"='{grade.Id:D}';"));
        var reason = ChangeReason(step);
        var form = GradeForm(scale, grade.Code, baseSalary, reason);
        form["Id"] = grade.Id.ToString("D");
        await processor.PostAsync($"{step}-request", $"{GradesUi}/Edit/{grade.Id:D}", $"{GradesUi}/Edit/{grade.Id:D}", form);
        await ApproveReferenceAsync(payrollApprover, $"{step}-approve", reason);
        Assert.Equal(Money(baseSalary), await Pay($"SELECT \"BaseSalary\"::text FROM \"PayGrades\" WHERE \"Id\"='{grade.Id:D}';"));
    }

    /// <summary>The class's grade deleted by the same two-person path (no pay profile names it); true when it is gone.</summary>
    private static async Task<bool> DeleteOwnGradeAsync(ScreenSession processor, ScreenSession payrollApprover, string step, Grade grade)
    {
        var reason = ChangeReason(step);
        await processor.PostAsync($"{step}-request", $"{GradesUi}/Delete/{grade.Id:D}", $"{GradesUi}/Delete/{grade.Id:D}",
            new Dictionary<string, string> { ["Id"] = grade.Id.ToString("D"), ["Reason"] = reason, ["LegalReference"] = LegalReference });
        await ApproveReferenceAsync(payrollApprover, $"{step}-approve", reason);
        return await Pay($"SELECT count(*)::text FROM \"PayGrades\" WHERE \"Id\"='{grade.Id:D}';") == "0";
    }

    /// <summary>a-movements cancels the transfer saga's open intervention (HR.Movements' API); true once the saga is cancelled.</summary>
    private static async Task<bool> CancelInterventionAsync(ScreenSession movements, Guid transfer)
    {
        _ = movements;
        // The intervention row is written by the saga's fault path after the state changes: wait for it, as the saga's window allows.
        var intervention = await UntilAsync(
            () => Mov($"SELECT COALESCE((SELECT \"Id\"::text FROM \"ProcessInterventions\" WHERE \"SagaType\"='Transfer' AND \"CorrelationId\"='{transfer:D}' " +
                      "AND \"Status\"='Open' LIMIT 1), '');"),
            value => Guid.TryParse(value, out _), SagaWindow);
        if (!Guid.TryParse(intervention, out var id))
            return false;
        using var http = await AcS2s42TrustBoundaryTests.UiClientAsync(Movements);
        using var response = await http.PostAsync($"ui/hr-movements/api/process-interventions/{id:D}/cancel",
            new StringContent(JsonSerializer.Serialize(new { reason = $"{Ac}c: التقدير المعتمد لم يعد صحيحاً" }), Encoding.UTF8, "application/json"));
        if (!response.IsSuccessStatusCode)
            return false;
        // AwaitingIntervention is an end SagaEndAsync stops at: after the cancel, wait for Cancelled itself.
        var state = await UntilAsync(
            () => Mov($"SELECT COALESCE((SELECT \"CurrentState\" FROM \"TransferSagaStates\" WHERE \"TransferRequestId\"='{transfer:D}' LIMIT 1), '');"),
            value => value == "Cancelled", SagaWindow);
        return state == "Cancelled";
    }

    /// <summary>payroll-processor reads Payroll's pending report for the employee (GET api/payroll/movement-retro-pending).</summary>
    /// <summary>A reference change's reason: the class, the step and a unique part, at most 48 characters.</summary>
    private static string ChangeReason(string step)
    {
        var reason = $"{Ac} {step} {Guid.NewGuid():N}";
        return reason.Length > 48 ? reason[..48] : reason;
    }

    private static async Task<(HttpStatusCode Status, string Body)> PayrollReportAsync(Sep60Scenario s, Guid employee)
    {
        using var http = await AcceptanceHarness.CreatePayrollClientAsync(AcceptanceHarness.RequirePersona(Processor), Guid.NewGuid().ToString("D"));
        using var response = await http.GetAsync($"api/payroll/movement-retro-pending?employeeId={employee:D}");
        var body = await response.Content.ReadAsStringAsync();
        s.Recorder.CaptureHttp("73d-report-payroll-processor", "GET", "/api/payroll/movement-retro-pending", (int)response.StatusCode,
            body.Length > 600 ? body[..600] : body);
        return (response.StatusCode, body);
    }

    /// <summary>The report's item of the transfer: its reference, amount and stretch.</summary>
    private static (string Reference, decimal Amount, string From, string To) ReportedPending(string body, Guid transfer)
    {
        using var doc = JsonDocument.Parse(body);
        var item = doc.RootElement.GetProperty("items").EnumerateArray()
            .FirstOrDefault(i => i.GetProperty("movementRequestId").GetGuid() == transfer);
        Assert.True(item.ValueKind == JsonValueKind.Object, $"The pending report holds no item of {transfer:D}: {body}");
        return (item.GetProperty("reference").GetString()!, item.GetProperty("pendingAmount").GetDecimal(),
            item.GetProperty("pendingFrom").GetString()!, item.GetProperty("pendingTo").GetString()!);
    }
}
