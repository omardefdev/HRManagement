namespace HRManagement.AcceptanceTests;

/// <summary>
/// PLAN-72 (AC-MOV-72d, D-72-4): when the employee's status cannot be read, the movement is refused and nothing is executed. HR.Core —
/// the status's owner — is stopped on the production-like stack; an approval of a transfer is refused with «تعذّر التحقق من حالة
/// الموظف» and leaves no state, no approval line and no checklist mark; in a <c>finally</c> HR.Core is started and waited for until
/// ready, and the same approval then passes. Its own class in the <c>isolated</c> group, so no other class meets a stopped service.
/// The employee is this class's own hire (HR.Core's form), his record classified law50 (the stated precondition of AC-MOV-72).
/// </summary>
[Trait("Plan", "72")]
[Trait("Wave", "2")]
[RequiredAcceptance]
public class AcMov72EligibilityOutageTests
{
    private const string HrCore = "hr-core-web";

    [SkippableFact]
    public async Task AcMov72d_with_hr_core_stopped_an_approval_is_refused_and_nothing_is_saved()
    {
        var s = await AcMov72ConflictGateTests.StartAsync("72d-outage",
            "HR.Core stopped: a transfer's approval is refused because the employee's status cannot be read; nothing is saved; HR.Core started again, the approval passes",
            AcMov72ConflictGateTests.Central, AcMov72ConflictGateTests.Movements, AcMov72ConflictGateTests.Approver);
        s.Steps($"""
            1. A hire of agency A's HQ (HR.Core's form), his record classified law50; a-movements records a transfer effective today + 5.
            2. hr-core-web is stopped (docker stop).
            3. a-management-approver approves it: refused with «{AcMov72ConflictGateTests.Unreadable}»; hr_movements_db: still pending, no
               approval line, the checklist's approval step not marked.
            4. finally: hr-core-web is started and waited for until /health/ready.
            5. The same approval then passes (Approved, one approval line).
            """);
        var employee = await AcMov72ConflictGateTests.HireAsync(s, "72d-outage");
        using var movements = await ScreenSession.OpenAsync(AcMov72ConflictGateTests.Movements, s.Recorder);
        using var approver = await ScreenSession.OpenAsync(AcMov72ConflictGateTests.Approver, s.Recorder);
        var transfer = await AcMov72ConflictGateTests.TransferAsync(movements, "72d-outage-transfer", employee,
            HRManagement.ServiceDefaults.AcceptanceSeedIds.HqOrgUnitId, HRManagement.ServiceDefaults.AcceptanceSeedIds.Br1OrgUnitId,
            AcMov72ConflictGateTests.Today.AddDays(5));
        s.Before(new { employee, transfer });

        ScreenPage refused;
        string statusDuringOutage, linesDuringOutage, markDuringOutage;
        var stoppedAt = DateTime.UtcNow;
        await AcS2s42TrustBoundaryTests.StopAsync(HrCore);
        try
        {
            refused = await AcMov72ConflictGateTests.ApproveAsync(approver, "72d-outage-approve", "TransferRequests", transfer);
            statusDuringOutage = await AcMov72ConflictGateTests.StatusAsync("TransferRequests", transfer);
            linesDuringOutage = await AcMov72ConflictGateTests.ApprovalLinesAsync(transfer);
            markDuringOutage = await AcMov72ConflictGateTests.Db(AcMov72ConflictGateTests.MovementsDb,
                $"SELECT count(*)::text FROM \"MovementChecklists\" WHERE \"CorrelationId\"='{transfer:D}' AND \"Step\" = 1 AND \"IsCompleted\";");
        }
        finally
        {
            await AcS2s42TrustBoundaryTests.StartAsync(HrCore);
        }

        var readyAfter = DateTime.UtcNow - stoppedAt;
        var passed = await AcMov72ConflictGateTests.ApproveAsync(approver, "72d-outage-approve-again", "TransferRequests", transfer);
        var checks = new
        {
            employee,
            transfer,
            duringOutage = new { status = statusDuringOutage, approvalLines = linesDuringOutage, approvalStepMarked = markDuringOutage, refusal = refused.Alerts },
            afterRestart = new
            {
                status = await AcMov72ConflictGateTests.StatusAsync("TransferRequests", transfer),
                approvalLines = await AcMov72ConflictGateTests.ApprovalLinesAsync(transfer),
                passed.Alerts
            },
            hrCoreDownForSeconds = Math.Round(readyAfter.TotalSeconds)
        };
        s.Checks(checks);
        Assert.Equal(("0|false", "0", "0"), (statusDuringOutage, linesDuringOutage, markDuringOutage));
        Assert.Contains(AcMov72ConflictGateTests.Unreadable, refused.Alerts, StringComparison.Ordinal);
        Assert.Equal(("1|false", "1"), (checks.afterRestart.status, checks.afterRestart.approvalLines));
        s.Recorder.WriteResult("Pass");
    }
}
