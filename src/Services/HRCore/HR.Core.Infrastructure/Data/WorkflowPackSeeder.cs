using System.Text.Json;
using HR.Core.Domain.Entities.Workflow;
using HR.Core.Domain.Enums;
using HRManagement.ServiceDefaults;
using HRManagement.SharedKernel.Tenancy;
using HRManagement.SharedKernel.Workflow;
using Microsoft.EntityFrameworkCore;

namespace HR.Core.Infrastructure.Data;

/// <summary>SEED-001: national workflow definitions (replaces per-workflow seeders).</summary>
public static class WorkflowPackSeeder
{
    private record WorkflowSeed(
        Guid Id,
        string Code,
        string Name,
        string DomainEntityType,
        string Description,
        params (int Level, string Name, string Role)[] Steps);

    private static readonly WorkflowSeed[] Workflows =
    [
        new(Guid.Parse("f0050001-0001-4000-8000-000000000001"), "ASSET-ASSIGN-APPROVAL", "موافقة تسليم عهدة", "AssetAssignment",
            "FUN-005-EXT: approval for privileged/high-value asset assignments",
            (1, "موافقة لوجستية", "hr-core"), (2, "موافقة إدارية", "hr-management-approver")),
        new(Guid.Parse("f0050002-0002-4000-8000-000000000002"), "ASSET-LOSS-APPROVAL", "موافقة فقدان أصل", "AssetLossReport",
            "FUN-005: approval before marking assets as lost",
            (1, "موافقة فقدان أصل", "admin-logistics")),
        new(Guid.Parse("f0050003-0003-4000-8000-000000000003"), "HIRE-WIZARD", "معاملة توظيف", "ServiceTransaction",
            "Contracts hire wizard",
            (1, "مراجعة HR", "hr-core"), (2, "موافقة HR", "hr-core")),
        new(Guid.Parse("f0050004-0004-4000-8000-000000000004"), "SEPARATION-WIZARD", "معاملة انفصال", "SeparationRecord",
            "Contracts separation wizard",
            (1, "مراجعة HR", "hr-core"), (2, "مراجعة قانونية", "compliance")),
        new(Guid.Parse("f0050005-0005-4000-8000-000000000005"), "ID-CARD-ISSUANCE", "إصدار بطاقة تعريف", "CardRequest",
            "ID card issuance workflow",
            (1, "إصدار أمني", "security")),
        new(Guid.Parse("f0050006-0006-4000-8000-000000000006"), "TRANSFER-APPROVAL", "موافقة نقل", "TransferRequest",
            "Employee transfer approval",
            (1, "موافقة المدير", "hr-core"), (2, "موافقة HR", "hr-core")),
        new(Guid.Parse("f0050007-0007-4000-8000-000000000007"), "RECRUITMENT-HIRE", "توظيف مرشح", "RecruitmentApplication",
            "Recruitment hire committee",
            (1, "لجنة التوظيف", "hr-core")),
        new(Guid.Parse("f0050008-0008-4000-8000-000000000008"), "DISCIPLINARY-APPROVAL", "إجراء تأديبي", "DisciplinaryAction",
            "Compliance disciplinary review",
            (1, "مراجعة امتثال", "compliance")),
        new(Guid.Parse("f0050009-0009-4000-8000-000000000009"), "IT-TICKET", "تذكرة IT", "Ticket",
            "IT support escalation",
            (1, "دعم L1", "it-support"), (2, "دعم L2", "it-support")),
        new(Guid.Parse("f0050010-0010-4000-8000-000000000010"), "RECRUITMENT-REQUISITION-APPROVAL", "اعتماد طلب شاغر", "RecruitmentRequisition",
            "HCM-002: approval workflow for staffing requisitions",
            (1, "مراجعة HR", "hr-core"), (2, "اعتماد إداري", "hr-management-approver")),
        new(Guid.Parse("f0050011-0011-4000-8000-000000000011"), "RECRUITMENT-OFFER-APPROVAL", "اعتماد خطاب عرض", "OfferLetter",
            "HCM-004: approval workflow for offer letters",
            (1, "مراجعة HR", "hr-core"), (2, "اعتماد إداري", "hr-management-approver")),
        new(Guid.Parse("f0050012-0012-4000-8000-000000000012"), "RECRUITMENT-SELECTION-COMMITTEE", "لجنة اختيار", "SelectionCommitteeSession",
            "HCM-006: selection committee quorum and HR director sign-off",
            (1, "تشكيل اللجنة", "hr-core"), (2, "نصاب اللجنة", "hr-core"), (3, "اعتماد مدير HR", "hr-management-approver")),
        new(Guid.Parse("f0050013-0013-4000-8000-000000000013"), "RECRUITMENT-APPEAL-REVIEW", "مراجعة استئناف", "RecruitmentAppeal",
            "HCM-006: independent reviewer appeal decision",
            (1, "مراجع مستقل", "compliance")),
        new(Guid.Parse("f0050014-0014-4000-8000-000000000014"), "ESTABLISHMENT-CHANGE-APPROVAL", "اعتماد تغيير ملاك", "EstablishmentChangeRequest",
            "EST-002: approval workflow for establishment catalog and funded position changes",
            (1, "مراجعة HR", "hr-core"), (2, "اعتماد إداري", "hr-management-approver")),
        // PLAN-25: move step 3 to compliance
        new(Guid.Parse("f0050015-0015-4000-8000-000000000015"), "RECRUITMENT-OFFER-OVERRIDE-APPROVAL", "اعتماد عرض استثنائي (تجاوز الجدارة)", "OfferLetter",
            "HCM-027: offers that skip merit order — three distinct approvers",
            (1, "مراجعة HR", "hr-core"), (2, "اعتماد إداري", "hr-management-approver"), (3, "اعتماد استثناء الجدارة", "hr-management-approver")),
        new(Guid.Parse("f0050016-0016-4000-8000-000000000016"), "RECRUITMENT-COMPETITION-APPROVAL", "اعتماد مسابقة توظيف", "RecruitmentCompetition",
            "HCM-031: approval of a multi-vacancy recruitment competition (the creator never approves)",
            (1, "مراجعة HR", "hr-core"), (2, "اعتماد إداري", "hr-management-approver")),
        new(Guid.Parse("f0050017-0017-4000-8000-000000000017"), "RECRUITMENT-RESULTS-APPROVAL", "اعتماد نتائج مسابقة", "CompetitionResultVersion",
            "HCM-031: competition results — committee then HR director; distinct approvers, never the person who computed the draft",
            (1, "لجنة المسابقة", "hr-core"), (2, "اعتماد مدير HR", "hr-management-approver")),
        // PLAN-60 (D-SEP-4): the separation's approval, owned by HR.Contracts (SeparationApprovalOutcomeConsumer). Seeded as version 1: a
        // code with no published version cannot be raised (EnsureVersionAsync throws), and SeedAsync adds a missing code to every
        // existing database at its next start, inside the tenant.
        new(Guid.Parse("f0050018-0018-4000-8000-000000000018"), "SEPARATION-APPROVAL", "اعتماد إنهاء خدمة", "SeparationRecord",
            "PLAN-60: separation (end of service) — HR's review, then the authority; distinct approvers, never the creator or the submitter",
            (1, "مراجعة الموارد البشرية", "hr-core"), (2, "اعتماد صاحب الصلاحية", "hr-management-approver")),
        new(Guid.Parse("f0050019-0019-4000-8000-000000000019"), "SEPARATION-APPROVAL-SENSITIVE", "اعتماد إنهاء خدمة حساس", "SeparationRecord",
            "PLAN-60: disciplinary or judicial separation — HR's review, compliance, then the authority; distinct approvers",
            (1, "مراجعة الموارد البشرية", "hr-core"), (2, "مراجعة الامتثال", "compliance"), (3, "اعتماد صاحب الصلاحية", "hr-management-approver")),
        // PLAN-75 (D-75-1): the disciplinary chain follows the penalty, owned by Compliance (DisciplinaryApprovalOutcomeConsumer) as
        // DISCIPLINARY-APPROVAL is. Seeded as PLAN-60 seeded its second code: version 1 with the full chain, raised back if a later version
        // loses a role (EnsureCrossServiceChainsAsync).
        new(Guid.Parse("f0050020-0020-4000-8000-000000000020"), "DISCIPLINARY-APPROVAL-MAJOR", "إجراء تأديبي جسيم", "DisciplinaryAction",
            "PLAN-75: a suspension (and a penalty with no name of its own) — compliance, the administrative approver, then the final authority; distinct approvers",
            (1, "مراجعة امتثال", "compliance"), (2, "اعتماد إداري", "hr-management-approver"), (3, "اعتماد السلطة التأديبية", "er-decision-authority")),
        new(Guid.Parse("f0050021-0021-4000-8000-000000000021"), "DISCIPLINARY-APPROVAL-DISMISSAL", "قرار فصل تأديبي", "DisciplinaryAction",
            "PLAN-75: a dismissal — compliance, the legal review, the administrative approver, then the final authority; distinct approvers",
            (1, "مراجعة امتثال", "compliance"), (2, "مراجعة قانونية", "hr-admin"), (3, "اعتماد إداري", "hr-management-approver"),
            (4, "اعتماد السلطة التأديبية", "er-decision-authority"))
    ];

    /// <summary>
    /// PLAN-25 (G-14): workflows kept only so old instances still resolve their pinned definition; never started again
    /// (seeded unpublished; existing databases are patched by <see cref="RetireAsync"/>).
    /// </summary>
    /// PLAN-46 (G-WF-17): four definitions with no real owner. The policy rules that fire them stay for PLAN-49 and start nothing.
    public static readonly IReadOnlySet<string> RetiredCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "HIRE-WIZARD",
        "TRANSFER-APPROVAL",
        "IT-TICKET",
        "SEPARATION-WIZARD",
        "RECRUITMENT-HIRE"
    };

    /// <summary>
    /// PLAN-43 (G-WF-06): the seeded definitions that keep one person from taking two steps. The recruitment and establishment ones
    /// stay false: AC-HCM-25d has one committee member approve two steps, and their own rules live in the gates.
    /// </summary>
    public static readonly IReadOnlySet<string> DistinctApproverCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "ASSET-ASSIGN-APPROVAL",
        "ASSET-LOSS-APPROVAL",
        "DISCIPLINARY-APPROVAL",
        // PLAN-60: one person never takes two steps of one separation.
        "SEPARATION-APPROVAL",
        "SEPARATION-APPROVAL-SENSITIVE",
        // PLAN-75 (D-75-1): every approver of a suspension's or a dismissal's chain is a different person.
        "DISCIPLINARY-APPROVAL-MAJOR",
        "DISCIPLINARY-APPROVAL-DISMISSAL"
    };

    public static async Task SeedAsync(HRCoreDbContext db, CancellationToken ct = default)
    {
        foreach (var wf in Workflows)
        {
            if (await db.WorkflowDefinitions
                    .NationalOnly()
                    .AnyAsync(d => d.TenantId == TenantDefaults.DefaultTenantId && d.Code == wf.Code, ct))
                continue;

            var steps = wf.Steps.Select(s => new WorkflowStepSnapshot
            {
                Level = s.Level,
                Name = s.Name,
                StepType = WorkflowStepType.Approval,
                RoleRequired = s.Role
            }).ToArray();

            db.WorkflowDefinitions.Add(new WorkflowDefinition
            {
                Id = wf.Id,
                TenantId = TenantDefaults.DefaultTenantId,
                Code = wf.Code,
                Name = wf.Name,
                Version = 1,
                IsPublished = !RetiredCodes.Contains(wf.Code),
                Status = RetiredCodes.Contains(wf.Code) ? WorkflowDefinitionStatus.Retired : WorkflowDefinitionStatus.Published,
                RequireDistinctApprovers = DistinctApproverCodes.Contains(wf.Code),
                ChangeReason = "seed:national",
                ValidTo = RetiredCodes.Contains(wf.Code) ? DateTime.UtcNow : null,
                DomainEntityType = wf.DomainEntityType,
                StepsJson = JsonSerializer.Serialize(steps),
                GuardrailRolesJson = "[]",
                Description = wf.Description
            });
        }

        await db.SaveChangesAsync(ct);

        await RetireAsync(db, ct);
        await BackfillGovernanceAsync(db, ct);
    }

    /// <summary>
    /// PLAN-43: idempotent start-up patch for rows older than the governance columns, and for a version the previous tag published
    /// after a rollback: published means Published, a retired code means Retired, and custody requires distinct approvers. A migration
    /// cannot do this: the table has forced row security and the migrator role carries no tenant, so its UPDATE matches no row.
    /// </summary>
    public static async Task BackfillGovernanceAsync(HRCoreDbContext db, CancellationToken ct = default)
    {
        var definitions = await db.WorkflowDefinitions
            .NationalOnly()
            .ToListAsync(ct);

        var changed = false;
        foreach (var definition in definitions)
        {
            var status = definition.IsPublished
                ? WorkflowDefinitionStatus.Published
                : definition.Status == WorkflowDefinitionStatus.Draft && RetiredCodes.Contains(definition.Code)
                    ? WorkflowDefinitionStatus.Retired
                    : definition.Status;
            var distinct = definition.RequireDistinctApprovers || DistinctApproverCodes.Contains(definition.Code);
            if (status == definition.Status && distinct == definition.RequireDistinctApprovers)
                continue;

            definition.Status = status;
            definition.RequireDistinctApprovers = distinct;
            changed = true;
        }

        if (changed)
            await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// PLAN-43 (G-WF-04): the system path to raise a national definition, for PLAN-45 and PLAN-46. When the steps of the latest published
    /// version differ from <paramref name="steps"/>, publishes a new version with no human publisher (<c>ChangeReason = seed:&lt;plan&gt;</c>)
    /// and retires the older ones; instances keep the version they pinned. Running it again changes nothing.
    /// </summary>
    /// <returns>True when a new version was published.</returns>
    public static async Task<bool> EnsureVersionAsync(
        HRCoreDbContext db,
        string code,
        IReadOnlyList<WorkflowStepSnapshot> steps,
        string plan,
        CancellationToken ct = default)
    {
        var versions = await db.WorkflowDefinitions
            .NationalOnly()
            .Where(d => d.TenantId == TenantDefaults.DefaultTenantId && d.Code == code)
            .ToListAsync(ct);
        var latest = versions.Where(d => d.IsPublished).MaxBy(d => d.Version)
            ?? throw new InvalidOperationException($"No published definition {code} to raise.");

        var current = JsonSerializer.Deserialize<List<WorkflowStepSnapshot>>(latest.StepsJson) ?? [];
        if (current.SequenceEqual(steps))
            return false;

        var now = DateTime.UtcNow;
        foreach (var older in versions.Where(d => d.IsPublished))
        {
            older.IsPublished = false;
            older.Status = WorkflowDefinitionStatus.Retired;
            older.RetiredAt = now;
            older.ChangeReason = $"seed:{plan}";
        }

        db.WorkflowDefinitions.Add(new WorkflowDefinition
        {
            TenantId = TenantDefaults.DefaultTenantId,
            Code = latest.Code,
            Name = latest.Name,
            Version = versions.Max(d => d.Version) + 1,
            IsPublished = true,
            Status = WorkflowDefinitionStatus.Published,
            PublishedAt = now,
            PublishedBy = null,
            ChangeReason = $"seed:{plan}",
            RequireDistinctApprovers = latest.RequireDistinctApprovers,
            DomainEntityType = latest.DomainEntityType,
            StepsJson = JsonSerializer.Serialize(steps),
            GuardrailRolesJson = latest.GuardrailRolesJson,
            Description = latest.Description
        });

        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>PLAN-25 (G-14): idempotent start-up patch — unpublishes retired definitions in every tenant.</summary>
    public static async Task RetireAsync(HRCoreDbContext db, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var codes = RetiredCodes.ToList();
        var published = await db.WorkflowDefinitions
            .NationalOnly()
            .Where(d => codes.Contains(d.Code) && d.IsPublished)
            .ToListAsync(ct);
        foreach (var definition in published)
        {
            definition.IsPublished = false;
            definition.Status = WorkflowDefinitionStatus.Retired;
            definition.RetiredAt ??= now;
            definition.ValidTo ??= now;
        }

        if (published.Count > 0)
            await db.SaveChangesAsync(ct);
    }

    private static readonly string[] CustodyCodes = ["ASSET-ASSIGN-APPROVAL", "ASSET-LOSS-APPROVAL"];

    private const string CustodyChainPlan = "PLAN-45";

    /// <summary>PLAN-45 (D-WF-2, D-IDA-4): the logistics officer, then the management approver, for custody and loss alike.</summary>
    public static IReadOnlyList<WorkflowStepSnapshot> CustodyChain { get; } =
    [
        new WorkflowStepSnapshot
        {
            Level = 1,
            Name = "موافقة مسؤول الأصول",
            StepType = WorkflowStepType.Approval,
            RoleRequired = HrManagementRoles.AdminLogistics
        },
        new WorkflowStepSnapshot
        {
            Level = 2,
            Name = "اعتماد إداري",
            StepType = WorkflowStepType.Approval,
            RoleRequired = HrManagementRoles.HrManagementApprover
        }
    ];

    /// <summary>
    /// PLAN-45: raises both codes to <see cref="CustodyChain"/> at every start, inside the tenant (a migration sees no row under forced row
    /// security). A later version with the same roles is left alone, because <c>workflow-admin</c> may have renamed a step. It publishes no
    /// first version, and it retires any older version it finds published, such as the single-step one of an old database.
    /// </summary>
    public static async Task EnsureCustodyChainAsync(HRCoreDbContext db, CancellationToken ct = default)
    {
        foreach (var code in CustodyCodes)
        {
            var published = await db.WorkflowDefinitions
                .NationalOnly()
                .Where(d => d.TenantId == TenantDefaults.DefaultTenantId && d.Code == code && d.IsPublished)
                .ToListAsync(ct);
            var latest = published.MaxBy(d => d.Version);
            if (latest is null)
                continue;

            if (!HasCustodyRoles(latest))
            {
                await EnsureVersionAsync(db, code, CustodyChain, CustodyChainPlan, ct);
                continue;
            }

            var now = DateTime.UtcNow;
            var older = published.Where(d => d.Version < latest.Version).ToList();
            foreach (var definition in older)
            {
                definition.IsPublished = false;
                definition.Status = WorkflowDefinitionStatus.Retired;
                definition.RetiredAt ??= now;
                definition.ChangeReason = $"seed:{CustodyChainPlan}";
            }

            if (older.Count > 0)
                await db.SaveChangesAsync(ct);
        }
    }

    private static bool HasCustodyRoles(WorkflowDefinition definition) => HasRoles(definition, CustodyChain);

    private static bool HasRoles(WorkflowDefinition definition, IReadOnlyList<WorkflowStepSnapshot> chain)
    {
        var steps = JsonSerializer.Deserialize<List<WorkflowStepSnapshot>>(definition.StepsJson) ?? [];
        return steps.OrderBy(s => s.Level).Select(s => s.RoleRequired).SequenceEqual(chain.Select(s => s.RoleRequired), StringComparer.OrdinalIgnoreCase);
    }

    private const string CrossServiceChainPlan = "PLAN-46";

    /// <summary>PLAN-46 (D-WF-1): the card office, with the requester excluded by the instance.</summary>
    public static IReadOnlyList<WorkflowStepSnapshot> CardChain { get; } =
    [
        new WorkflowStepSnapshot
        {
            Level = 1,
            Name = "مراجعة مكتب البطاقات",
            StepType = WorkflowStepType.Approval,
            RoleRequired = HrManagementRoles.IdCard
        }
    ];

    /// <summary>PLAN-46 (D-WF-1, D-ER-2): compliance, then the authority, two different people.</summary>
    public static IReadOnlyList<WorkflowStepSnapshot> DisciplinaryChain { get; } =
    [
        new WorkflowStepSnapshot
        {
            Level = 1,
            Name = "مراجعة امتثال",
            StepType = WorkflowStepType.Approval,
            RoleRequired = HrManagementRoles.Compliance
        },
        new WorkflowStepSnapshot
        {
            Level = 2,
            Name = "اعتماد صاحب الصلاحية",
            StepType = WorkflowStepType.Approval,
            RoleRequired = HrManagementRoles.HrManagementApprover
        }
    ];

    /// <summary>PLAN-60 (D-SEP-4): HR's review, then the authority.</summary>
    public static IReadOnlyList<WorkflowStepSnapshot> SeparationChain { get; } =
    [
        new WorkflowStepSnapshot { Level = 1, Name = "مراجعة الموارد البشرية", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.HrCore },
        new WorkflowStepSnapshot
        {
            Level = 2, Name = "اعتماد صاحب الصلاحية", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.HrManagementApprover
        }
    ];

    /// <summary>PLAN-60 (D-SEP-4): a disciplinary or judicial separation adds compliance between them.</summary>
    public static IReadOnlyList<WorkflowStepSnapshot> SensitiveSeparationChain { get; } =
    [
        new WorkflowStepSnapshot { Level = 1, Name = "مراجعة الموارد البشرية", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.HrCore },
        new WorkflowStepSnapshot { Level = 2, Name = "مراجعة الامتثال", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.Compliance },
        new WorkflowStepSnapshot
        {
            Level = 3, Name = "اعتماد صاحب الصلاحية", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.HrManagementApprover
        }
    ];

    /// <summary>PLAN-75 (D-75-1): a suspension and «other» — compliance, the administrative approver, then the final authority.</summary>
    public static IReadOnlyList<WorkflowStepSnapshot> MajorDisciplinaryChain { get; } =
    [
        new WorkflowStepSnapshot { Level = 1, Name = "مراجعة امتثال", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.Compliance },
        new WorkflowStepSnapshot
        {
            Level = 2, Name = "اعتماد إداري", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.HrManagementApprover
        },
        new WorkflowStepSnapshot
        {
            Level = 3, Name = "اعتماد السلطة التأديبية", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.ErDecisionAuthority
        }
    ];

    /// <summary>
    /// PLAN-75 (D-75-1): a dismissal — compliance, the legal review (hr-admin until a legal officer's role exists), the administrative
    /// approver, then the final authority.
    /// </summary>
    public static IReadOnlyList<WorkflowStepSnapshot> DismissalChain { get; } =
    [
        new WorkflowStepSnapshot { Level = 1, Name = "مراجعة امتثال", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.Compliance },
        new WorkflowStepSnapshot { Level = 2, Name = "مراجعة قانونية", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.Admin },
        new WorkflowStepSnapshot
        {
            Level = 3, Name = "اعتماد إداري", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.HrManagementApprover
        },
        new WorkflowStepSnapshot
        {
            Level = 4, Name = "اعتماد السلطة التأديبية", StepType = WorkflowStepType.Approval, RoleRequired = HrManagementRoles.ErDecisionAuthority
        }
    ];

    /// <summary>
    /// PLAN-46: raises the card and the discipline to their chains at every start, inside the tenant (a migration sees no row under forced
    /// row security). As with custody, a later version with the same roles is left alone: <c>workflow-admin</c> may have renamed a step.
    /// PLAN-60 adds the separation's two chains: a later version that lost one of D-SEP-4's roles is raised back. PLAN-75 adds the
    /// suspension's and the dismissal's chains the same way.
    /// </summary>
    public static async Task EnsureCrossServiceChainsAsync(HRCoreDbContext db, CancellationToken ct = default)
    {
        foreach (var (code, chain) in new[]
                 {
                     ("ID-CARD-ISSUANCE", CardChain), ("DISCIPLINARY-APPROVAL", DisciplinaryChain),
                     ("SEPARATION-APPROVAL", SeparationChain), ("SEPARATION-APPROVAL-SENSITIVE", SensitiveSeparationChain),
                     ("DISCIPLINARY-APPROVAL-MAJOR", MajorDisciplinaryChain), ("DISCIPLINARY-APPROVAL-DISMISSAL", DismissalChain)
                 })
        {
            var latest = (await db.WorkflowDefinitions
                    .NationalOnly()
                    .Where(d => d.TenantId == TenantDefaults.DefaultTenantId && d.Code == code && d.IsPublished)
                    .ToListAsync(ct))
                .MaxBy(d => d.Version);

            if (latest is not null && !HasRoles(latest, chain))
                await EnsureVersionAsync(db, code, chain, CrossServiceChainPlan, ct);
        }
    }
}
