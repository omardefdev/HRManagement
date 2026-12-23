# PLAN-78 progress

Started (UTC): 2026-12-23T07:03:09Z

## Phases
- P0: done (preconditions, branch, prompt committed, readings below)
- P1: next

## Preconditions (P0)
- No other session running (three idle peer sessions only). Main folder. origin/main = 5a66c0be (PR #84's merge).
- Tree clean. ssh hrm-vps → hrm; the ED25519 host fingerprint matches the prompt's. gh: owner account omardefdev has repo+workflow (active account is omar2def: push with the owner's token per command).
- Machine at start: on battery (96 %), 11 GB free on / (build cache prune needed before image builds), load 2.4, 10 GB RAM available.
- The plan file docs/acceptance-plans/PLAN-78-*.md is absent (and no wave-2A package in the tree): this prompt is the specification (P-1).
- main's last runs: the scheduled run of 2026-12-22 08:38 was red (CI: the known-vulnerabilities scan, the YamlDotNet advisory PLAN-76 fixed the same day; every other stage followed from the build). PR #84's run and main's push runs since are green: nothing to fix first.

## Readings (P-3)
- HR.Health has no application project; controllers work on HealthDbContext (bus outbox, consumerOutbox). Default route = MedicalRecommendations/Index (clinical).
- Consent: four fields of MedicalRecord; HealthPrivacyRules.HasActiveConsent(record, DateTime?) uses DateTime.UtcNow. RecordConsent has no form. Edit copies the four fields and EmployeeId from the post (mass assignment). Details' «حذف» posts to Delete (absent; Cancel exists).
- Override: bool emergencyOverride on MedicalRecommendations/Create and MedicalCommitteeReports/Create, one audit line. Recommendation Edit changes EmployeeId and type.
- Committee: MedicalCommitteeReportsController (HealthExtendedControllers.cs) — GET actions under the module policy only, POST under HrHealthWrite (non-clinical hr-health holds it). Create writes HealthRetirementRecord / HealthStatusEntry (MedicalDecisionWorkflow) and publishes IMedicalDecisionIssued for Retirement and LimitedDuties with Notes = Findings. Edit changes everything.
- Policies: ModuleHrHealth = admin|hr-health|hr-health-clinical (assertion). HrHealthClinical = RolesPolicy(admin, clinical); AdminExcludedPolicies [HrHealth.Clinical] in HR.Health appsettings.Production/Staging and docker-compose.acceptance-prodlike.yml (Iam051 tests read all three). Model of a role: commit a9628f27 (realm manifest role + demo users, HrManagementRoles + All, AcceptanceRoleCatalog, AcceptancePersonaCatalog count, personas.json).
- File attach: Compliance DisciplinaryInquiriesController.Close — IFileReferenceClient.RegisterReferenceAsync(fileId, BuildHolderKey(HrFileServices.X, entity, id, field)) before the save; refusal → message, nothing saved. AddHrFileReferenceClient needs Integration__FileStorageBaseUrl. Wiring model: hr-training (url, scope file-storage.references, registration AddHrFileReferenceClient, call file-storage.references) → service-wiring.json, docker-compose.services.yml, deploy/k8s/base/<svc>/wiring-patch.yaml, docs/SERVICE_WIRING_MATRIX.md (rendered); the realm's client scopes are rendered from the manifest at deploy.
- Consumers of IMedicalDecisionIssued: HR.Core (history + «مهام محدودة» EmploymentRecord + Active for RETURN_TO_WORK; DecisionNote copies Notes into the history row), HR.Contracts (Draft for MEDICAL_RETIREMENT, reason = Notes), Records.Archive. Of IMedicalRecommendationIssued: HR.Core (history + limited-duties record), Payroll (approved System adjustment of MedicalCompensationDefaultAmount), Compliance, Records.Archive.
- Revision model: HR.Contracts DisciplinaryDismissalAppealConsumer (Draft → CancelSeparationCommand; else ProcessIntervention once, PostCompletionIssue when Completed).
- Payroll: a regular run takes adjustments with PayrollRunId null (or its own), TargetSourceRunId null, Approved (PayrollPartitionInputLoader); a cancelled run sets PayrollRunId back to null (PayrollRepository). ManualInputApproval.RejectForCancelledSeparation is the one setter outside a person's decision; Pay054 guard: only ManualInputCommands.cs assigns ApprovalStatus/Origin (new rows default Approved/System).
- MedicalCompensationDefaultAmount: PayrollConfiguration, hash service (two places), versioning copy, field source, pack validator, view model, Edit view. Stays; the form gets the «unused» note.
- HR.Movements DistributionPlansController.Approve: HrMovementsApprove, status set, no gate.
- RLS migration models: ER076_SanctionCatalog (TenantRlsMigrationHelper.EnableRls), IDA077_CardUniqueness.DataStep (lift FORCE inside DO, restore) and its Postgres test (migrate to previous, plant, owner role non-superuser, migrate, second run).
- AC-SEP-61f: a-clinician records consent by posting RecordConsent; a-health posts MedicalCommitteeReports/Create Retirement → Draft; single recommendations + committee LimitedDuties → no record.
- Outbox: OutboxPublishArchitectureTests' controller list (MedicalCommitteeReportsController.cs, HealthExtendedControllers.cs are in it); staging goes in an HR.Health service.
- Fixture model: AC-IDA-77-report-aged.sql + scripts/acceptance-ida077-age-report.ps1 + index.json (sha256) + README + AcV1T68 list.

## Decisions (with reasons)
- HrHealthCommitteeAccess = RolesPolicy(admin, hr-health-clinical, hr-health-director) and listed in HR.Health's AdminExcludedPolicies (Production, Staging, prodlike compose): the administrator's exclusion from the clinical policy holds for it (P-6).
- HrHealthDirector = RolesPolicy(hr-health-director) alone (as ComplianceAppealDecide).

## Open issues
- none

## Next step
- P1.1: svc-hr-health's scope and call; MedicalConsent + TBH078_Consents migration; the record's page forms; input models; Cancel button; seeders.
