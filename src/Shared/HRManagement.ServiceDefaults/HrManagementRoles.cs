namespace HRManagement.ServiceDefaults;

/// <summary>Realm roles expected in Keycloak (create under Realm → Roles).</summary>
public static class HrManagementRoles
{
    public const string Admin = "hr-admin";

    public const string HrCore = "hr-core";

    /// <summary>وصول لقائمة الكادر الإشرافي فقط (مكافئ صف الضباط).</summary>
    public const string HrCoreSupervisory = "hr-core-supervisory";

    /// <summary>وصول لقائمة الموظفين التنفيذيين فقط (مكافئ الأفراد).</summary>
    public const string HrCoreExecutive = "hr-core-executive";
    public const string HrContracts = "hr-contracts";
    public const string HrHealth = "hr-health";

    /// <summary>FUN-004: clinical least-access — diagnosis/history fields.</summary>
    public const string HrHealthClinical = "hr-health-clinical";

    /// <summary>
    /// PLAN-78 (D-78-1): the occupational-health director — forms the medical committees, confirms their members, and approves or rejects
    /// a committee's decision he neither made nor attended. Not a clinician: he reads no clinical list.
    /// </summary>
    public const string HrHealthDirector = "hr-health-director";

    public const string HrMovements = "hr-movements";
    public const string HrTraining = "hr-training";

    /// <summary>
    /// PLAN-80 (D-TBH-11): the training approver — approves or rejects a nomination, a plan and a mission he did not make, enrolls an
    /// employee directly with a written reason, and revokes a certificate. The organiser (hr-training) prepares; he decides.
    /// </summary>
    public const string HrTrainingApprover = "hr-training-approver";
    public const string Payroll = "payroll";
    public const string PayrollProcessor = "payroll-processor";
    public const string PayrollApprover = "payroll-approver";
    public const string PayrollPoster = "payroll-poster";
    public const string PayrollReverser = "payroll-reverser";
    public const string IdCard = "idcard";
    public const string RecordsArchive = "records-archive";
    public const string AdminLogistics = "admin-logistics";
    public const string ItInfra = "it-infra";
    public const string DevAnalytics = "dev-analytics";
    public const string Compliance = "compliance";
    public const string AuthDirectory = "auth-directory";
    public const string FileStorage = "file-storage";

    /// <summary>اعتماد الإدارة العليا (تعيين، نقل، ...).</summary>
    public const string HrManagementApprover = "hr-management-approver";

    /// <summary>مدير فرع — يرى بيانات وحدته والوحدات التابعة فقط.</summary>
    public const string BranchManager = "branch-manager";

    /// <summary>موظف — بوابة الخدمة الذاتية فقط.</summary>
    public const string HrEmployee = "hr-employee";

    /// <summary>مشغّل المنصة — عبور الجهات مع تدقيق (TEN-001).</summary>
    public const string PlatformAdmin = "platform-admin";

    /// <summary>مدقق مستقل للقراءة والتحقق من الأدلة دون صلاحيات تشغيلية.</summary>
    public const string Auditor = "auditor";

    /// <summary>
    /// HCM-031 (PLAN-31): exam marker — reaches only the anonymous marking screens of HR.Core (exam numbers, never
    /// identities). Not part of the HR.Core module or read roles.
    /// </summary>
    public const string HrExamMarker = "hr-exam-marker";

    /// <summary>PLAN-43 (D-WF-4): writes and publishes workflow definitions from the national tenant. Reaches no HR.Core data.</summary>
    public const string WorkflowAdmin = "workflow-admin";

    /// <summary>PLAN-47 (D-POL-3): writes policy drafts. No default holder; hr-core and admin author too.</summary>
    public const string PolicyAuthor = "policy-author";

    /// <summary>PLAN-47 (D-POL-3): publishes policy versions it did not edit. No default holder; hr-management-approver and admin publish too.</summary>
    public const string PolicyApprover = "policy-approver";

    /// <summary>
    /// PLAN-75 (D-ER-5): inquires into the disciplinary matters assigned to him (by his employee, the <c>employee_id</c> claim) and closes
    /// them with the record of the hearing or the waiver. Reaches the inquiries' list, details and closing in Compliance, nothing else.
    /// </summary>
    public const string ErInvestigator = "er-investigator";

    /// <summary>
    /// PLAN-75 (D-ER-5): the final authority of a suspension and a dismissal (the last step of their chains in HR.Core's inbox), and the
    /// one who decides an appeal he took no part in. Reaches the inbox and Compliance's appeals' pages, nothing else.
    /// </summary>
    public const string ErDecisionAuthority = "er-decision-authority";

    /// <summary>Every role above: what a workflow step may name (PLAN-43).</summary>
    public static readonly IReadOnlyList<string> All =
    [
        Admin, HrCore, HrCoreSupervisory, HrCoreExecutive, HrContracts, HrHealth, HrHealthClinical, HrMovements, HrTraining,
        Payroll, PayrollProcessor, PayrollApprover, PayrollPoster, PayrollReverser, IdCard, RecordsArchive, AdminLogistics,
        ItInfra, DevAnalytics, Compliance, AuthDirectory, FileStorage, HrManagementApprover, BranchManager, HrEmployee,
        PlatformAdmin, Auditor, HrExamMarker, WorkflowAdmin, PolicyAuthor, PolicyApprover, ErInvestigator, ErDecisionAuthority, HrHealthDirector,
        HrTrainingApprover
    ];
}

/// <summary>Authorization policy names (one per module).</summary>
public static class HrManagementPolicies
{
    public const string GatewayDashboard = "Gateway.Dashboard";

    public const string ModuleHrCore = "Module.HrCore";
    public const string ModuleHrContracts = "Module.HrContracts";
    public const string ModuleHrHealth = "Module.HrHealth";

    /// <summary>FUN-004: read/write clinical medical fields.</summary>
    public const string HrHealthClinical = "HrHealth.Clinical";

    public const string ModuleHrMovements = "Module.HrMovements";
    public const string ModuleHrTraining = "Module.HrTraining";
    public const string ModulePayroll = "Module.Payroll";
    public const string ModuleIdCard = "Module.IdCard";
    public const string ModuleRecordsArchive = "Module.RecordsArchive";
    public const string ModuleAdminLogistics = "Module.AdminLogistics";
    public const string ModuleItInfra = "Module.ItInfra";
    public const string ModuleDevAnalytics = "Module.DevAnalytics";
    public const string ModuleCompliance = "Module.Compliance";
    public const string ModuleAuthDirectory = "Module.AuthDirectory";
    public const string ModuleFileStorage = "Module.FileStorage";
    public const string ModuleEss = "Module.Ess";

    public const string HrCoreReadOnly = "HrCore.ReadOnly";
    public const string HrCoreWrite = "HrCore.Write";

    /// <summary>
    /// PLAN-57 (§6, D-LVA-4): entering attendance and asking for a correction: hr-admin and hr-core, a branch manager included for
    /// his unit's tree. The scope of the employee is checked by <c>AttendanceDayWriter</c>.
    /// </summary>
    public const string HrCoreAttendanceWrite = "HrCore.AttendanceWrite";

    /// <summary>PLAN-57 (§6): closing an attendance period: hr-admin and hr-core. A branch closes its own tree only (the service checks the unit).</summary>
    public const string HrCoreAttendanceClose = "HrCore.AttendanceClose";

    /// <summary>
    /// PLAN-57 (§6, D-LVA-4): deciding an attendance correction: hr-admin or hr-core, and not branch-scoped (central). The server also
    /// refuses the requester.
    /// </summary>
    public const string HrCoreAttendanceCorrectionApprove = "HrCore.AttendanceCorrectionApprove";
    public const string HrCoreDelete = "HrCore.Delete";

    /// <summary>
    /// PLAN-51 (D-51-2, decision 3): HR.Core's sensitive decisions that are not approvals of another's request (publish a requisition or its
    /// internal posting, publish competition results, revoke an offer, approve a workforce plan). Roles from configuration, by default
    /// today's: hr-admin and hr-core. <see cref="HrCoreApprove"/> would widen them to the management approver and the platform.
    /// </summary>
    public const string HrCoreDecision = "HrCore.Decision";

    // PLAN-51 (§4, D-51-2): the write and approval policy of each module, roles from Authorization:Policies:{name}:Roles; the defaults are
    // today's (the module's roles), so a single-role module changes for nobody. The module filter applies {Module}.Write to a write that
    // names no policy of its own; every write names one anyway.
    public const string HrContractsWrite = "HrContracts.Write";
    public const string FileStorageWrite = "FileStorage.Write";
    public const string PayrollWrite = "Payroll.Write";
    public const string HrMovementsApprove = "HrMovements.Approve";
    public const string HrTrainingWrite = "HrTraining.Write";
    public const string HrTrainingApprove = "HrTraining.Approve";
    public const string HrHealthWrite = "HrHealth.Write";

    /// <summary>
    /// PLAN-78 (D-78-1, P-6): the occupational-health director's acts — forming a committee, confirming its members, naming its chair, and
    /// approving or rejecting a committee's decision. That role alone, as <see cref="ComplianceAppealDecide"/> is its role alone.
    /// </summary>
    public const string HrHealthDirector = "HrHealth.Director";

    /// <summary>
    /// PLAN-78 (P-6): the committees' and the committee reports' pages — whoever passes <see cref="HrHealthClinical"/>, and the director.
    /// In <c>Authorization:AdminExcludedPolicies</c> beside the clinical policy, so hr-admin is out of it outside demo mode too.
    /// </summary>
    public const string HrHealthCommitteeAccess = "HrHealth.CommitteeAccess";
    public const string HrHealthApprove = "HrHealth.Approve";
    public const string ComplianceWrite = "Compliance.Write";
    public const string ComplianceApprove = "Compliance.Approve";
    public const string IdCardWrite = "IdCard.Write";
    public const string IdCardApprove = "IdCard.Approve";
    public const string AdminLogisticsWrite = "AdminLogistics.Write";
    public const string AdminLogisticsApprove = "AdminLogistics.Approve";
    public const string ItInfraWrite = "ItInfra.Write";
    public const string ItInfraApprove = "ItInfra.Approve";
    public const string RecordsArchiveWrite = "RecordsArchive.Write";
    public const string RecordsArchiveApprove = "RecordsArchive.Approve";
    public const string DevAnalyticsWrite = "DevAnalytics.Write";
    public const string DevAnalyticsApprove = "DevAnalytics.Approve";
    public const string AuthDirectoryWrite = "AuthDirectory.Write";
    public const string AuthDirectoryApprove = "AuthDirectory.Approve";
    /// <summary>PLAN-62: the leavers' reconciliation on demand and the identity drift report (roles configurable, D-51-2).</summary>
    public const string AuthDirectoryLeaverReconcile = "AuthDirectory.LeaverReconcile";

    /// <summary>
    /// PLAN-75 (P-5): the disciplinary inquiries' list and details: the module's users, and the investigator, who sees the inquiries
    /// assigned to his employee only (the controller filters). Used through <see cref="ModulePolicyOverrideAttribute"/>; the gateway opens
    /// only the named paths (<see cref="GatewayComplianceErPaths"/>).
    /// </summary>
    public const string ComplianceInquiryAccess = "Compliance.InquiryAccess";

    /// <summary>PLAN-75 (P-4): closing an inquiry: the investigator, and only the one assigned to it (the controller checks his employee).</summary>
    public const string ComplianceInquiryClose = "Compliance.InquiryClose";

    /// <summary>PLAN-75 (P-8): the appeals' list and details: the module's users, and the final authority.</summary>
    public const string ComplianceAppealAccess = "Compliance.AppealAccess";

    /// <summary>PLAN-75 (P-8): deciding an appeal: the final authority, never one who took part in the decision (the service's rule).</summary>
    public const string ComplianceAppealDecide = "Compliance.AppealDecide";

    /// <summary>
    /// PLAN-76 (P-4): a catalogue version's details: the module's users, and the disciplinary authority, who certifies it (until a legal
    /// officer's role exists, ER-D). Used through <see cref="ModulePolicyOverrideAttribute"/> on the action; the gateway opens only the
    /// named paths (<see cref="GatewayComplianceErPaths"/>).
    /// </summary>
    public const string ComplianceCatalogAccess = "Compliance.CatalogAccess";

    /// <summary>PLAN-76 (P-4): certifying a reviewed catalogue version: the disciplinary authority alone, never its editor or its reviewer.</summary>
    public const string ComplianceCatalogCertify = "Compliance.CatalogCertify";

    /// <summary>PLAN-76 (P-4): publishing a certified version: its reviewer (compliance) or its certifier (the authority), never an editor.</summary>
    public const string ComplianceCatalogPublish = "Compliance.CatalogPublish";

    /// <summary>PLAN-51 (decision 4): the DSAR requests of Compliance, formerly <c>[Authorize(Roles = compliance,platform-admin)]</c>.</summary>
    public const string ComplianceDsar = "Compliance.Dsar";

    /// <summary>PLAN-51 (decision 4): the platform operator's own gateway actions (tenant entry, platform audit), formerly <c>Roles = platform-admin</c>.</summary>
    public const string PlatformOperator = "Platform.Operator";

    /// <summary>PLAN-51 (§5, G-IAM-09): agency onboarding through the API: platform-admin only, in the service and at the gateway.</summary>
    public const string PlatformAgencyOnboarding = "Platform.AgencyOnboarding";

    /// <summary>
    /// PLAN-51 (§5, D-51-5): publishing evidence artifacts (<c>Service.EvidenceIngest</c>) is open to the service clients listed in
    /// <c>Evidence:IngestClients</c>, empty by default (nobody).
    /// </summary>
    public const string EvidenceIngestClientsKey = "Evidence:IngestClients";

    /// <summary>PLAN-43 (D-WF-4): write and publish workflow definitions: hr-admin or workflow-admin, never a service account.</summary>
    public const string WorkflowDefinitionAdmin = "Workflow.DefinitionAdmin";

    /// <summary>PLAN-43 (G-WF-05): a service account with hr-core.workflow. Which type it owns is checked per request.</summary>
    public const string WorkflowExternalStart = "Workflow.ExternalStart";

    /// <summary>PLAN-43 (G-WF-05): approve or reject a step through the API. PLAN-45 and PLAN-46 add roles; never a service account.</summary>
    public const string WorkflowStepAction = "Workflow.StepAction";

    /// <summary>PLAN-43: read workflow definitions: the HR.Core readers, and workflow-admin, which reads nothing else in HR.Core.</summary>
    public const string WorkflowDefinitionRead = "Workflow.DefinitionRead";

    /// <summary>PLAN-40: the replay of lost events (MessagingRepairController): an administrator or a platform operator.</summary>
    public const string MessagingRepair = "Messaging.Repair";
    public const string HrCoreApprove = "HrCore.Approve";

    /// <summary>PLAN-47 (D-POL-3): write policy drafts: PolicyEngine:Roles:Author (admin, hr-core, policy-author); never a service account.</summary>
    public const string PolicyAuthor = "Policy.Author";

    /// <summary>PLAN-47 (D-POL-3): publish policy versions: PolicyEngine:Roles:Approver (admin, hr-management-approver, policy-approver).</summary>
    public const string PolicyApprover = "Policy.Approver";

    /// <summary>PLAN-47: read policy templates and versions: the HR.Core readers, the authors and the approvers.</summary>
    public const string PolicyReader = "Policy.Reader";

    /// <summary>Cross-tenant quarantine reconciliation is restricted to platform operators.</summary>
    public const string TenantQuarantineReconcile = "TenantQuarantine.Reconcile";

    /// <summary>HCM-028 (PLAN-25 slice): recruitment appeal review — central HR and the compliance reviewer.</summary>
    public const string HrCoreAppealReview = "HrCore.AppealReview";

    /// <summary>HCM-028 (PLAN-25 slice): HR.Core work inbox — the read-only roles plus compliance (appeals only) and admin-logistics (external approvals only).</summary>
    public const string HrCoreWorkInbox = "HrCore.WorkInbox";

    /// <summary>HCM-031 (PLAN-31): the anonymous exam marking screens — the exam marker role only.</summary>
    public const string HrCoreExamMarking = "HrCore.ExamMarking";

    /// <summary>
    /// Lookup APIs shared across modules (no NationalId in responses). PLAN-51 (D-51-3): an interactive staff user (PLAN-50's definition,
    /// <c>Authorization:NonStaffRoles</c>) or a service account with <c>hr-core.lookup</c>; never <c>hr-employee</c> or the exam marker alone.
    /// </summary>
    public const string HrCoreLookup = "HrCore.Lookup";

    /// <summary>PLAN-51 (§2, P-4): any signed-in user, for files that carry no data (HR.Core's static files, those of the self-service segment).</summary>
    public const string GatewayAuthenticated = "Gateway.Authenticated";

    /// <summary>
    /// PLAN-51 (§3, D-IAM-7): the gateway's audit pages (operations, audit, audit search). Roles from <c>Gateway:Audit:Roles</c>, by default
    /// platform-admin (every agency), auditor and compliance (their own agency, filtered in <c>GatewayAuditQueryService</c>); not hr-admin.
    /// </summary>
    public const string GatewayAudit = "Gateway.Audit";

    public const string HrContractsApprove = "HrContracts.Approve";
    public const string PayrollProcess = "Payroll.Process";
    public const string PayrollApprove = "Payroll.Approve";
    public const string PayrollPost = "Payroll.Post";
    public const string PayrollReverse = "Payroll.Reverse";

    /// <summary>
    /// PLAN-53 (D-53-4): payroll reference data. Pay and deduction types change with it directly; a salary scale or a grade changes by a
    /// request it submits and <see cref="PayrollApprove"/> decides. Roles from <c>Authorization:Policies:Payroll.MasterData:Roles</c>, by
    /// default hr-admin and payroll-processor. The module role <c>payroll</c> alone never passes.
    /// </summary>
    public const string PayrollMasterData = "Payroll.MasterData";

    /// <summary>
    /// PLAN-53: cancelling a salary or reference change request: whoever passes <see cref="PayrollProcess"/>,
    /// <see cref="PayrollMasterData"/> or <see cref="PayrollApprove"/>. The handler lets a requester cancel his own request only; an
    /// approver may cancel any.
    /// </summary>
    public const string PayrollChangeCancel = "Payroll.ChangeCancel";

    /// <summary>
    /// PLAN-54 (D-PAY-12): the legal attestation of a payroll framework version. Met when the user meets the policy named by
    /// <c>Payroll:Legal:AttestorPolicy</c> (by default <see cref="PayrollApprove"/>), so a legal role's policy can take its place later
    /// without a code change. That the attestor is neither an editor nor the approver of the version is the handler's rule.
    /// </summary>
    public const string PayrollLegalAttest = "Payroll.LegalAttest";

    /// <summary>
    /// PLAN-55 (P-8): the operator's repair of pay profiles (<c>api/payroll/admin</c>): administrators only. No other payroll
    /// policy fits: the repair is neither a processor's nor an approver's act.
    /// </summary>
    public const string PayrollRepair = "Payroll.Repair";

    /// <summary>
    /// PLAN-56 (D-PAY-18): cancelling a payroll run that is not posted: exactly whoever passes <see cref="PayrollProcess"/> or
    /// <see cref="PayrollApprove"/>, and no one else. Which of the two a given run needs is decided on the run's state: the processor
    /// cancels what was not sent for review, and a run under review or approved is cancelled by the approver.
    /// </summary>
    public const string PayrollRunCancel = "Payroll.RunCancel";

    /// <summary>
    /// PLAN-82 (P-7): the pages of a file of salaries and accounts: exactly whoever passes <see cref="PayrollProcess"/> (he uploads) or
    /// <see cref="PayrollApprove"/> (he applies), and nobody else of the module.
    /// </summary>
    public const string PayrollImport = "Payroll.Import";

    /// <summary>
    /// PLAN-58 (D-PAY-3): the independent review before a posting: opening and closing a run's review record. Roles from
    /// <c>Payroll:Audit:ReviewerRoles</c> (comma-separated; <c>auditor</c> by default). The reviewer reaches the review screens, a run's
    /// read and the two review API writes, and nothing else; he is never the run's creator, approver or poster (the handler's rule).
    /// </summary>
    public const string PayrollAuditReview = "Payroll.AuditReview";

    /// <summary>PLAN-58 (D-PAY-3): reading a payroll run: the module's users, and the reviewer (<see cref="PayrollAuditReview"/>).</summary>
    public const string PayrollRunRead = "Payroll.RunRead";

    public const string HrManagementApprove = "HrManagement.Approve";

    /// <summary>
    /// PLAN-50 (D-IAM-1, D-MOV-2): the four approval screens of the five movement types (list, details, approve, reject): the module role,
    /// the management approver, and an active delegate of the management approver (D-50-3). Used through <see cref="ModulePolicyOverrideAttribute"/>.
    /// </summary>
    public const string HrMovementsApprovalAccess = "HrMovements.ApprovalAccess";

    /// <summary>PLAN-50: create, edit, execute, activate, close and cancel a movement: Admin or hr-movements, explicitly.</summary>
    public const string HrMovementsWrite = "HrMovements.Write";

    /// <summary>
    /// PLAN-50 (§4): the gateway's coarse layer for the named approval paths only: an interactive user with a valid tenant_id and at least one
    /// role of the platform that is not a non-staff role (<c>Authorization:NonStaffRoles</c>). The service decides.
    /// </summary>
    public const string GatewayApprovalReach = "Gateway.ApprovalReach";

    /// <summary>
    /// PLAN-67 (D-67-3, P-6): the gateway's lookup of user names (<c>POST api/user-names/by-ids</c>): an interactive staff user, by PLAN-50's one
    /// definition (the same requirement as <see cref="GatewayApprovalReach"/>). No service account, no new scope.
    /// </summary>
    public const string GatewayUserNames = "Gateway.UserNames";

    public const string HrContractsHireView = "HrContracts.HireView";
    public const string HrContractsHireExecute = "HrContracts.HireExecute";

    /// <summary>Manage temporary approval delegations (IAM-003).</summary>
    public const string ManageDelegations = "SoD.ManageDelegations";

    /// <summary>Admin force-delete / retention / reconcile for File.Storage (FILE-001).</summary>
    public const string FileStorageForceDelete = "FileStorage.ForceDelete";

    /// <summary>EVD-003: read evidence artifacts (independent assessor / assurance).</summary>
    public const string EvidenceRead = "Evidence.Read";

    /// <summary>AC-26: view full national ID (not branch-manager scoped readers).</summary>
    public const string PiiViewNationalId = "Pii.ViewNationalId";
}
