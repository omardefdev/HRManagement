using System.ComponentModel.DataAnnotations;

namespace HRManagement.SharedKernel.Exports;

public enum ExportJobStatus
{
    [Display(Name = "قيد الانتظار")]
    Pending = 0,
    [Display(Name = "قيد التنفيذ")]
    Running = 1,
    [Display(Name = "مكتمل")]
    Completed = 2,
    [Display(Name = "فشل")]
    Failed = 3,
    [Display(Name = "ملغى")]
    Cancelled = 4
}

/// <summary>PERF-004: authorization snapshot captured at enqueue; re-checked on download.</summary>
public sealed class ExportAuthSnapshot
{
    public Guid UserId { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ScopeOrgUnitId { get; set; }
    public string? ScopeIdsHash { get; set; }

    /// <summary>PLAN-52 (P-7): the requester's scope when the job was queued (<see cref="ExportScopeKinds"/>); a job runs without the user, so it
    /// applies this. A restricted requester's job with none recorded exports nothing.</summary>
    public string? ScopeKind { get; set; }
    public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();
}

/// <summary>PLAN-52 (P-7): the values of <see cref="ExportAuthSnapshot.ScopeKind"/>.</summary>
public static class ExportScopeKinds
{
    public const string Unrestricted = "unrestricted";
    public const string Restricted = "restricted";
    public const string Denied = "denied";
}

public sealed class ExportJobOptions
{
    public const string SectionName = "ExportJobs";

    public int ChunkSize { get; set; } = 500;
    public int ResultRetentionHours { get; set; } = 24;
    public int DownloadPresignMinutes { get; set; } = 15;
    public int LeaseSeconds { get; set; } = 120;
    public string ArtifactBucket { get; set; } = "exports";

    /// <summary>PLAN-81 (P-14): the most rows of one file of the archive's inventory; above it the job gives one ZIP of consecutive files.</summary>
    public int InventoryRowsPerFile { get; set; } = 50_000;
}

public static class ExportJobTemplates
{
    public const string PayrollRunCsv = "payroll.run.csv";
    public const string PayrollBulkPayslips = "payroll.bulk.payslips";
    public const string PayrollRegister = "payroll.register.csv";
    public const string PayrollEosCsv = "payroll.eos.csv";
    public const string HrCoreEmployeesCsv = "hrcore.employees.csv";
    /// <summary>HCM-032 (PLAN-32): recruitment applications detail, scoped, names only for HrCoreWrite.</summary>
    public const string HrCoreRecruitmentApplicationsCsv = "hrcore.recruitment.applications.csv";
    public const string ContractsLeaveCsv = "contracts.leave.csv";
    public const string ContractsAdvanceCsv = "contracts.advance.csv";
    public const string ComplianceComplaintsCsv = "compliance.complaints.csv";
    public const string AnalyticsWorkforceCsv = "analytics.workforce.csv";
    public const string ArchiveInventoryCsv = "archive.inventory.csv";
    public const string Version1 = "1";
}

public sealed class ExportJobStatusDto
{
    public Guid Id { get; set; }
    public string ExportType { get; set; } = "";
    public ExportJobStatus Status { get; set; }
    public int TotalCount { get; set; }
    public int ProcessedCount { get; set; }
    public string? Error { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public bool HasResult { get; set; }
    public string TemplateCode { get; set; } = "";
    public string TemplateVersion { get; set; } = "";
}
