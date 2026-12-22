namespace HRManagement.ServiceDefaults;

/// <summary>Stable PostgreSQL advisory lock keys for singleton background jobs.</summary>
public static class AdvisoryLockKeys
{
    public const long FileScanProcessor = 4_001_001;
    public const long FileGarbageCollector = 4_001_002;
    public const long GatewayAuditRetention = 4_001_003;
    public const long AuditWormExporter = 4_001_004;
    public const long InboxRetention = 4_001_005;
    public const long FileReferenceOutbox = 4_001_006;
    public const long SiemDetector = 4_001_007;
    public const long GatewayAuditChain = 4_001_008;
    /// <summary>FUN-029 (J): HR.Contracts hire commencement watch.</summary>
    public const long HireCommencementWatch = 4_001_009;
    /// <summary>PLAN-45: Admin.Logistics, the approval start of waiting custody and loss requests.</summary>
    public const long AssetApprovalStartRetry = 4_001_010;
    /// <summary>PLAN-46: IDCard, the owner-side sweep of card requests.</summary>
    public const long CardRequestApprovalSweep = 4_001_011;
    /// <summary>PLAN-46: Compliance, the owner-side sweep of disciplinary actions.</summary>
    public const long DisciplinaryApprovalSweep = 4_001_012;
    /// <summary>PLAN-53: Payroll, the activation of the scheduled salary changes that are due.</summary>
    public const long PayProfileChangeActivation = 4_001_013;

    /// <summary>PLAN-60: one replica per cycle sweeps the separation approvals HR.Contracts missed (WorkflowApprovalSweepJob).</summary>
    public const long SeparationApprovalSweep = 4_001_014;
    /// <summary>PLAN-62: Auth.Directory, the daily reconciliation of leavers' Keycloak users (IdentityLeaverReconciliationJob).</summary>
    public const long IdentityLeaverReconciliation = 4_001_015;
    /// <summary>PLAN-71: HR.Contracts, the daily count of leave balances that differ from their ledger lines.</summary>
    public const long LeaveBalanceReconciliation = 4_001_016;
    /// <summary>PLAN-71: HR.Contracts, the daily opening (and closing) of the leave year for every employee in service.</summary>
    public const long LeaveYearOpening = 4_001_017;
    /// <summary>PLAN-75: Compliance, the finality of notified disciplinary decisions whose appeal window has ended.</summary>
    public const long DisciplinaryFinality = 4_001_018;

    /// <summary>PLAN-76 (P-8): the return of disciplinary suspensions whose last day passed (HR.Core).</summary>
    public const long DisciplinarySuspensionReturn = 4_001_019;

    /// <summary>PLAN-77 (P-7): IDCard, an active card past its last day becomes expired.</summary>
    public const long IdCardExpiry = 4_001_020;
}
