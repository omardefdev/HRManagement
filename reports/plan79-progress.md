# PLAN-79 progress

Started (UTC): 2026-12-24T10:58:35Z

## Phases

| Phase | Status |
|---|---|
| P0 | done — prompt committed, readings below, the two waits fixed |
| P1 | pending |
| P2 | pending |
| P3 | pending |
| P4 | pending |
| P5 | pending |
| P6 | pending |
| P7 | pending |

## P0 facts

- Preconditions: no other session running (list_sessions: all idle); PR #85's merge on origin/main; tree clean but the untracked
  `vuln-report.txt` from an earlier scan (left, never committed); ssh `hrm` and the ED25519 host key as the prompt says; gh has the
  owner account with repo+workflow (active account is omar2def: push with the owner's token per command).
- Machine at start: on AC power, battery 76 %; disk 9.0 GB free (prune build cache before images); load 2.7; 12 GB RAM available.
- The plan file `docs/acceptance-plans/PLAN-79-…` is absent everywhere (no wave-2A package in the tree): this prompt is the
  specification (P-1).
- main's last runs: the push run of PR #85 green; the scheduled run of 2026-12-24 08:31 red only because «Acceptance images» was cut
  at its 25 minutes (CI, E2E, CodeQL green) — the wait fixed in the second commit, no scenario red.

## Readings the design rests on (P-3)

- **HR.Health controllers** (`src/Services/HRHealth/HR.Health.Web/Controllers`): MedicalRecords (clinical, hand-made scope 403),
  MedicalRecommendations (clinical; root Index checks the policy inside), EmergencyOverrides (clinical, central only),
  MedicalCommittees / MedicalCommitteeReports (committee access, central only), PeriodicMedicalChecks, HealthStatusEntries,
  HealthRetirementRecords (module policy only, writes `HrHealthWrite`), WorkplaceSafety (accidents, inspections, first aid),
  InsuranceContracts, InsuranceCards (lifecycle), Dashboard (four counts, one of them medical records), Home.
- **Lists:** org-scope list 10 rows (ceiling 10); entity-binding list 14 rows. Hard deletes: checks, accidents, contracts.
- **Scope (PLAN-52):** `AddOrgScopeFilter<TContext>(service, Configure)` + `AddSnapshotOrgScopeProvider<TContext>()`; the filter resolves
  every id of an `[OrgScoped]` action (parameters and bound-model properties named `id`/`…Id`) through the registry before the action
  runs (404 by default), 403 on `[OrgScopeCentralOnly]`; lists filter with `InOrgScopeAsync`/`WhereInOrgScope`. Model for HR.Health:
  `ContractsOrgScopeKeys` (records keyed through `EmployeeOrgUnitSnapshot`; `employeeId` → the snapshot). Coverage:
  `OrgScopeCoverageTests` (Configurations table, ceilings), reach: `OrgScopeReach.Users` (a new restricted user makes the service's
  controllers actual). HTTP harness: `Iam052PgServiceHost` + `Iam052ScopeHttp.RunAsync` (Iam053PayrollScopeHttpTests is the model).
- **Encryption model:** `PiiFieldEncryptionService` (purpose `HRManagement.PiiField.v1`, prefix `CfDJ8`), `EmployeePiiKeyRingCanary`
  (an `IHrStartupCheck`, run by `TryMigrateAsync` before migrations, in registration order after `DataProtectionStartupGuard`;
  enforced in Production or with `DataProtection:RequirePersistentKeyRing=true`; emergency switch `DataProtection:AllowKeyRingReset`,
  counter `dataprotection_key_ring_reset_total`; empty ring folder with protected data → refused without unprotecting).
  HR.Health: `AddHrDataProtection("HR.Health.Web")`; production volume `dp_hr_health:/var/hrm/dpkeys`; prod-like overlay sets
  `RequirePersistentKeyRing=true` for hr-health-web; acceptance stacks share one ring volume.
- **Write-once guard** (`MedicalWriteOnceGuard`): consent, override, attendance, report deletes; the protection of existing rows must go
  around it (raw SQL), as the prompt says.
- **Medical messages:** `IMedicalRecommendationIssued` (RecommendationType, Details, RecommendationEnum, SourceSystem),
  `IMedicalDecisionIssued` (MedicalRef, Notes, SourceSystem, CorrelationId, LegalReference), `IMedicalDecisionRevised`
  (OriginalMedicalRef, SourceSystem). Readers of the two text members: Records.Archive's two consumers (title) and HR.Contracts'
  `MedicalDecisionIssuedConsumer` (separation reason). HR.Core, HR.Movements, Payroll, Compliance read neither.
- **Old copied text (P-8):** HR.Core wrote, before PLAN-78, `MedicalDecision:<id>[ Source=X] — <retirement line> — <notes>` or
  `— <notes or code>`, and `MedicalRecommendation:<id>[ Source=X] — توصية طبية — بانتظار قرار اللجنة — <details>`, in
  `EmploymentStatusHistories.Reason` and, for limited duties, `EmploymentRecords.Notes`. The archive titles were
  `ملف طبي — قرار لجنة <code> للموظف <id>: <notes> [<ref>]` and `ملف طبي — توصية <type> للموظف <id>: <details> [<id:N>]`.
- **Copies beyond the four columns (P-3's list, counted on the demo, not rewritten):** the `EntityAuditLogs` rows of HR.Core
  (EmploymentStatusHistory/EmploymentRecord updates), HR.Contracts (SeparationRecord updates of Reason) and Records.Archive
  (ArchiveItem updates of Title) — the interceptor writes old/new values on updates only; Records.Archive's export files (ExportJobs
  with a result file: the CSV carries titles); HR.Health's own audit rows of the not-yet-redacted fields (check summary/vitals, status
  notes, retirement reason, accident description). Not copies: the separation's approval (title, type, date, employee id only), the
  separation's decision (subject from name, type and date), HR.Core's workflow approvals.
- **Restore drill:** `BACKUP_SET_VOLUMES` holds `dp_hr_health`; `ops070-restore.sh` restores every volume of the set, and the drill
  runs the production chain, so HR.Health starts with its restored ring. No stop.
- **Audit interceptor:** writes old/new values of modified, non-`[AuditRedact]` properties; added and deleted rows carry no values.

## Decisions (with reasons)

- The two waits: «Acceptance images» 25 → 40 minutes; RabbitMQ's health check timeout 20 s, 12 retries, start period 60 s
  (docker-compose.yml, which every chain extends).

## Open issues

- Disk: 9 GB free — prune build cache older than 24 h before the image builds (P-2).

## Stood still

- (none yet)

## Next step

P1: the clinical table, the policies of the three controllers, the accident's medical description (entity, migration, action, page),
the administrative models, the menu, `Tbh079ClinicalPolicyArchitectureTests`.
