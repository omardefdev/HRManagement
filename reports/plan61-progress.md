Started (UTC): 2026-12-03T11:55:41Z

# PLAN-61 — progress (checkpoint)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-61-sep-legal-types-single-entry` from
`origin/main` `e569ce0a` (DEMO-PAY merged through PR #63 after FIX-CAREERS-REF's `fcfebe20`; the prompt says `fcfebe20`).
Keep-awake: `systemd-inhibit` PID in `artifacts/plan61/keepawake.pid` (1509766).

## P0 — preconditions, branch, baseline

Preconditions (2026-12-03T11:56Z):
1. No other session running (`list_sessions`: CANDIDATE-NOTIFY not running, postponed by the owner at its N0 step 2, unmerged, its branch
   `fix/candidate-notifications` local only; DEMO-PAY merged, PR #63). Session started on `docs/demo-pay-merge-note` (a merge-note branch).
2. `origin/main` = `e569ce0a` holds `753c1ef3` (PLAN-60, PR #61), `fcfebe20` (FIX-CAREERS-REF, PR #62) and `e569ce0a` (DEMO-PAY, PR #63).
3. Working tree clean (only this progress file untracked). No `global.json`/`tmp-vendors.html` edits.
4. `ssh -o BatchMode=yes hrm-vps whoami` = `hrm`; host key ED25519 `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (unchanged).
   The demo runs `b48068776b84` (16 containers with that tag), 28 G free on its `/`.
5. `gh`: `omardefdev` active, scopes `repo`, `workflow`.
6. Today 2026-12-03 < 2027-01-31 (STR-002).

Decisions recorded at P0:
- **DEMO-PAY merged before this plan** (prompt: "if one merged, keep what it set up"): its merge note `docs/demo-pay-merge-note`
  (`05f75dc8`) is cherry-picked too, beside PLAN-60's (`4c96ae42`) and FIX-CAREERS-REF's (`b524f28f`); the three branches deleted after
  checking their content is on this branch. What it set up and this plan keeps: realm users `e2e-payroll-approver-2`,
  `e2e-payroll-poster`, `e2e-auditor`, `e2e-auditor-2`; 500 of 500 demo employment records classified `law50`; M1 = 2026-10 posted and
  settled, M2 = 2026-11 closed with no run; 424 `DPAY` accounts in force. Its server checks (`AcPay55`, `AcPay56`, `AcLva57` adapted)
  join the older ones in P8. The P-16 deactivation list on the demo uses `e2e-payroll-approver` (a demo payroll approver).
- The prompt was pasted into the session: written to `docs/acceptance-plans/execution/PLAN-61-AGENT-PROMPT.md` from the session's text and
  committed (`dd1e0c95`).

P0 results (details in `reports/plan61-baseline.md`):
- Build 0/0 (4 min 27 s); filters unit 337, integration 72 (+14 skipped), Testcontainers 86 — all green. `pol049-validate` FAIL (28) and
  `acceptance-baseline-validate` exit 1 on `main` (recorded).
- Inventories (two read-only subagents, ~5 min and ~12 min, in parallel with the build): condensed into the baseline (they could not
  write files: read-only mode).
- 0.3 Pass on a baseline stack from the existing images (ready in 906 s, first attempt; down in 6 s).
- 0.4: no empty-employee record and no dismissal marker on the stack or the demo; the demo's one open `EndOfContract` Draft (law50) will
  be refused by the catalog (listed for the owner).
- Personas: `a-leaver-53` = HQ 62, `a-disciplined` = HQ 36. Month window `2032-01..2032-06`.
- Demo picture `artifacts/plan61/vps/picture-p0.txt` (12:12Z). Server changes: none.
- Finished P0 (UTC): 2026-12-03T12:31:00Z

## P1 — the catalog, the record's fields, the migrations

- Next step: P1 — the pack v2 (`docs/syr/service-regimes.json`), the reader (`ServiceRegimeSeparationRules`, v1 fallback,
  `GetTypeRule`, death), `SeparationType.Death`, `SeparationTypeCatalog`, the record's fields and the two SEP061 migrations, the
  factory/edit/submission/execution checks, the routing, `AllowedTypes`, the screens, then the tests P-12 adapts.
- P1 in progress (13:2xZ): pack v2 written (only the `separation_rules` block, the file's style kept; new SHA `f6ca5beb…`); reader v2 with v1
  fallback; `SeparationType.Death` (the seeder now names its seven types, so the seed is unchanged); `SeparationSourceKind`; the record's
  ten fields; migrations `20261203123352_SEP061_SeparationSourceAndEvidence` and `20261203123442_SEP061_CancelEmptyEmployeeSeparations`
  (no BOM; FORCE lifted and restored); `SeparationTypeCatalog`; the gate's refusal kinds (`SeparationGateResult`); factory/edit/submit/
  execute checks; routing; `AllowedTypes`; the screens (`_SeparationTypeFields.cshtml`, `separation-types.js`, Details, list). HR.Contracts.Web
  builds clean. Next: solution build, then the tests (new and adapted).
- Decisions in P1:
  - an inbound Draft whose employee has several open contracts is created without a contract (HR chooses at the edit; the submission
    requires the choice) — a dismissal or a judgment is never lost for want of a contract choice;
  - a sourced record keeps its source's employee and type at the edit (`SourceLockedMessage`); it is cancelled with a reason if wrong;
  - a notice exception reason is stored only when the date is short (so it never routes a record sensitive for nothing);
  - the factory stamps `CreatedAt` from the separation clock, so the request date (Damascus) is the creation's on every later check.
- P1 tests: unit 2,078/2,078 (the separation, regime, medical, disciplinary, lifecycle, payroll filters; `Sep061TypeCatalogTests` new);
  integration 247 (+43 skipped); Testcontainers 293/293 (`Sep061MigrationPostgreSqlTests` 2, `Sep061RollbackReadingTests` 2 new);
  architecture guards 246/246 (`InterfaceTextGuard`, `OrgScopeCoverage` after two fixes: no loop-filled cell, the date via
  `HrDateInputValue`, `[NotOrgScopeKey]` on the evidence file); `has-pending-model-changes` clean; format clean (47 files);
  `syr003-validate` and `syr001-validate` PASS.
- Tests adapted in P1 (meaning kept, P-12): the integration driver's default type is `Termination` (it executes records effective today
  or earlier; the type is not its point) and each type carries its evidence; `Sep060RecordIntegrityTests`' Dto a termination;
  `Sep060ExecutionTests`/`Fun002SeparationRecordIntegrationTests`: the regime is taken away after the approval (the execution's check is
  still the one proved; message now the catalog's fail-closed one; HR.Core unavailable no longer throws — the recorded defect is gone);
  `Fun002 … law50 …`: three regime reads (creation, submission, execution); `Syr009 … law53_rejects_invalid_type`: law53 now allows
  retirement, refusal case = law50's `contract_end`; the gate stubs return their refusal's kind; the PLAN-60 unit harness registers the
  catalog and drafts carry their evidence and the clock's creation date.
- The evidence scan (`EvidenceFileId`, P-5): the shared `_FileUploadWidget`, held through `IFileReferenceClient` after a create/edit.
- Finished P1 (UTC): (see the next line)
- P1 finished at 2026-12-03T13:15:46Z
- Next step: P2 — StatusChangeSource, TryChangeStatus's required source and its rules, the edit and its page, the correction, the legal lifecycle, HR.Core's two medical consumers, MapSeparationType's death; Sep061StatusSourceTests, TerminalStatusSourceTests.

## P2 — the single entry to terminal statuses

- `StatusChangeSource` (HR.Core.Domain/Enums); `TryChangeStatus(..., StatusChangeSource source, bool allowAdminOverride = false)`, the source
  rule judged first (`SourceAllows`), the override bends the table only; message «الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.».
- Callers: Edit `ManualEdit` (refusal keeps the status, links to the wizard's Step1 with the employee chosen; the `else` branch no longer
  writes the status back), correction `Correction` (refused at creation too: `CreateRequest`, a string or a number), legal lifecycle
  `LegalLifecycle` ×3, `SeparationCompletedConsumer` `SeparationCompleted`, HR.Core's `MedicalDecisionIssuedConsumer` `Medical` (only
  `RETURN_TO_WORK` → Active). The recommendation consumer no longer calls it at all (D-TBH-1; its LimitedDuties record stays).
- Edit page: the list offers Active, Suspended, OnLeave, Seconded, and the employee's own status when it is another (PendingActivation or
  ended), shown by its name. `SeparationWizard/Step1?employeeId=` opens with the employee chosen (Damascus's today).
- Tests: `Sep061StatusSourceTests` (every source × every target, the override, the corrections, the medical consumers on SQLite, death →
  Deceased), `TerminalStatusSourceTests` (Roslyn syntax; two real-source checks and seven negative cases), `MedicalEmploymentEffectRulesTests`
  (flipped: no Retired from a committee or a recommendation), `EmployeeLifecycleServiceTests` and `Data002EmployeeLifecycleTests` (the
  source). Unit 2,173/2,173; integration 247 (+43 skipped); architecture 246/246.
- Finished P2 (UTC): 2026-12-03T13:31:57Z
- Next step: P3 — the inbound handler and its refusal kinds, the dismissal consumer, the medical/judicial/resignation consumers, the finality badges; Payroll's handler, the report and the restore, the script; the close's guard and the inventory.

## P3 — the inbound sources, Payroll, Compliance

- Inbound (`ProcessSeparationRequestHandler`): the source (`SeparationRecordSource`) checked first (a redelivery opens nothing); PLAN-60's
  idempotency kept for a source without an id; the refusal judged by its kind — permanent (EmployeeMissing/Unknown/ServiceEnded) logged
  and counted (`separation_inbound_rejected{source,reason}`, meter `HRManagement.Separation`, added to `OpenTelemetryExtensions`), no
  throw; `OpenRecord` → the reference appended to `LaterSourceReferences` (no duplicate line; a concurrent second delivery of the same
  source that meets the open-record index first is recognised and appends nothing); `SourceAlreadyRecorded` (the source index) →
  nothing; the rest thrown (broker retry/error).
- Consumers: `DisciplinaryDismissalSeparationConsumer` (new; Dismissal only; Damascus date of `IssuedAt`); HR.Contracts'
  `MedicalDecisionIssuedConsumer` (MEDICAL_RETIREMENT only, report id from CorrelationId); `LegalJudgmentIssuedConsumer` (case id from
  CorrelationId, JudgmentRef); `ResignationSubmittedConsumer` (Ess).
- Payroll: the deactivation removed from `HandleDisciplinaryActionHandler` (deduction and marker stay); `ListDisciplinaryDeactivations`
  and `RestoreDisciplinaryDeactivation` (reason ≥ 20, refused after a settlement or for an unlisted profile, 409 during a calculation,
  idempotent, history snapshot + `EntityAuditLog` + `SecurityAudit`); `PayrollDisciplinaryDeactivationsController`
  (`api/payroll/disciplinary-deactivations`, `[OrgScopeCentralOnly]`, `PayrollApprove`, antiforgery GET); `PayProfileWritersTests`: the
  handler leaves, the restore's handler enters — the list stays at 6 (net zero; the ceiling does not grow).
- Compliance: `LegalCasesController.Close` — a closed case changes nothing; no publication (the bus dependency removed).
- `scripts/sep061-disciplinary-profiles.ps1` (ASCII; list by default; `-Apply -ProfileIds -Reason`; cookie or token).
- Docs touched now (the inventory's rule R4): `EVENT_PUBLISHER_INVENTORY.md`, `MESSAGE_EVENT_MATRIX.md`.
- Tests: `Sep061InboundMappingTests` (unit, 17), `Sep061InboundSeparationPostgresTests` (Testcontainers, 2: the race through a
  rendezvous interceptor, the index), `PayrollDisciplinaryNoDeactivationTests` + `Sep061DisciplinaryRestoreTests` (unit), 
  `Sep061ComplianceCloseTests` (unit; the unit project now references Compliance.Web as it does four other web projects). Adapted:
  `Sep060RecordIntegrityTests`' two inbound tests (P-7 flipped them: the open record takes the reference; an ended service is counted, not
  thrown — a retryable refusal, HR.Core silent, still throws).
- Results: full unit suite 7,645/7,645 (8 min 21 s); full architecture 444/444; separation filters integration 247 (+45 skipped);
  Testcontainers 295 (two adapted tests then fixed and rerun green).
- Finished P3 (UTC): 2026-12-03T14:01:02Z
- Next step: P4 — personas a-leaver-53 (HQ 62) and a-disciplined (HQ 36) and their counts; the fixture's law53 copies; AcSep61LegalTypesSingleEntryTests a..h; the AC-SEP-61 months window (2032-01..06); the older classes (AcSep60, AcInt37, AcS2s42, AcSep60VpsChecks); ci-scope/ac-ownership; sep061-validate.ps1 (-SelfTest), sep060-validate.ps1's second allowance.

## P4 — acceptance, the older classes, CI, the scripts

- Personas: `a-leaver-53` (HQ 62) and `a-disciplined` (HQ 36); `ApprovedRegularPersonas["AGENCY-A"]` 52; `acceptance-verify.ps1`
  `DATA-AUTH` 73 and `DATA-DIRECTORY` 64 (each persona with an employee adds a directory entry, as `a-leaver` did).
- The fixture: `CreateAsync(template, recorder, marker)`; a law53 template's copy is classified law53 through
  `AcceptancePayrollRegime.ClassifyEmployeeRecordAsync` (the transition row, the copy's open unclassified exceptions, the record's regime —
  as the seed classifies a record) and has no contract (`LeaverCopy.HasContract`/`FormContract`).
- `AcSep61LegalTypesSingleEntryTests` (a..h, `[RequiredAcceptance]`, `Sep60Scenario.StartForAsync(AC-SEP-61, templates…)`);
  `AcceptanceLegacyDeactivation.CloseAsTheOldCodeDidAsync` (h's allowance); `AcceptanceMessagingHelper.PublishDisciplinaryActionTakenAsync`
  and `PublishLegalJudgmentIssuedAsync`; months registry `AC-SEP-61` window 2032-01..2032-06.
- Older classes (P-12): AC-SEP-60 b, d, f → Termination; a, c, e, g, i → Resignation +31 days (`ResignationNoticeDays`) with the
  letter's reference (`RecordFields` adds each type's evidence); h keeps Disciplinary +7 with its decision's reference. AC-S2S-42h:
  Termination today, the regime set before each creation (the held employee too). AC-INT-37a/37e: the letter's reference (their dates
  are 50/60 days ahead already). `AcSep60VpsChecks`: Damascus +31 with the letter's reference; its release check asserts SEP060 applied and
  nothing pending (a later plan's migration may follow it); its backfill count excludes PLAN-61's own server-check record.
- Report fix (found while writing h): each closed profile pairs with its nearest marker (another dismissal minutes apart named the wrong
  action); a unit test pins it.
- CI: `ci-scope.json` (prodLike main, required), `ac-ownership.json` AC-SEP-61. The `prodlike` job's limit is set in P5 from the measurement.
- Scripts: `sep061-validate.ps1` PASS, `-SelfTest` 25 defects refused; `sep060-validate.ps1` the second allowance — PASS, `-SelfTest` 23
  (was 21); `pay059-validate.ps1` PASS.
- Tests: unit (personas, months, CI scope, Sep061, payroll disciplinary) 384/384; integration persona readers 8/8; acceptance project builds.
- A read-only subagent checks the class's string references against the source before the first stack (PLAN-57's lesson).
- Finished P4 (UTC): 2026-12-03T14:22:55Z
- Next step: P5 — apply the subagent's findings; disk/memory; build every image one at a time and the migrator; acceptance-reset; the prod-like stack; AC-SEP-61 twice, the main group, the isolated classes alone, s2s42; leastpriv; the scripts on the stack; Testcontainers step; the independent review.
