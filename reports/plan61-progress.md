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

## P5 — prod-like runs, the review (in progress)

- Images: the 16 service images built one at a time from 14:23:20Z, `ALL-BUILT 16 services in 1,363 s` (revision `759b84ad`). Our two
  replaced images left dangling (`9b4d7d941008`, `aa6ed0edd060`) removed by id; the other dangling images are not ours by the
  before-list and were left.
- The reference check (read-only subagent) found, before any stack:
  - **two product defects**, fixed:
    - `Employees/Edit` rendered no error for `CurrentStatus` (only a `ModelOnly` summary), so the terminal refusal's text never reached
      the user: the page now has `asp-validation-for="CurrentStatus"` beside the select;
    - `MedicalCommitteeReport.MedicalRecord` was a non-nullable navigation, so MVC's implicit `[Required]` refused every committee
      report posted from `MedicalCommitteeReports/Create` (the form never saved; no test had posted it): the navigation is nullable, the
      relationship stays required through the non-nullable `MedicalRecordId` (no model change);
  - **five test defects**, fixed in the class: 61c's steps query (the steps are `WorkflowDefinitions."StepsJson"`, `Level`/`RoleRequired`),
    61c's notice refusal asserted by its own message, 61g's legal case posted without the required `CaseNumber` (`PENDING`, replaced by
    the server), the counter's value read from the timestamp token (the exporter writes `value timestamp`), and two second-run counts
    (61e: the helper already leaves cancelled records out; 61h: one restore reason per run).
- Build `-warnaserror` 0 warnings (313 s). HR.Core and HR.Health images rebuilt for the two fixes.
- Documents of P6 drafted beside the build (the gap studies' «الحالة» lines, SYR_003, the binding, the lifecycle, the exception paths, the
  ops section without its deploy table); `.md` files are outside the images' context (`.dockerignore`).
- Debug stack (stack 1: reset + up 919 s, 15:19:40Z → 15:35:02Z): the start-up line on HR.Contracts, HR.Core and HR.Movements reads
  `sha256=f6ca5beb… separationRules=4` (the v2 pack); `SEP061_SeparationSourceAndEvidence` and `SEP061_CancelEmptyEmployeeSeparations`
  are the last two migrations of `hr_contracts_db`; 86 seeded records, all `Manual`, none with an empty employee (P0's prediction: the
  cleanup changes nothing on a fresh stack); `FORCE` on the three tables; the source index partial on `SourceEntityId IS NOT NULL`.
  A debug run of AC-SEP-61 on it: a, b, c, d, e, g Pass on their first run (137 s); f and h failed:
  - 61f: HR.Health opens a medical record for every new employee (`EmployeeCreatedConsumer`), the test made a second one, and a
    recommendation reads «the employee's record» without choosing, so it met the one without consent. The test now uses the copy's own
    record (made from the page only if none arrives within 30 s) and asserts one active record per copy. (Two active medical records for
    one employee are possible from `MedicalRecords/Create`: a defect for a later plan, not this one's.)
  - 61h: the restore answered 409 «calculation in progress» — every seeded agency has a Paused resumable job (`AcceptancePayrollSeeder`).
    **Decision:** a calculation in progress is a job `Pending` or `Running`; a paused job's employees are frozen in its input snapshot
    (`PayrollRunJobHandlers`, taken when it starts), so a profile restored while it waits does not enter it. P-8's 409 stays for those two.
  Stack 1 down (8 s) at 15:44:18Z.
- **The independent review** (one subagent, read-only, on the branch's diff): ten findings; applied —
  1. (high) the restore could re-enable pay for an employee already separated: a separation after the dismissal met no active profile,
     so Payroll wrote only its `SeparationCompleted-{employee}` marker and no settlement. The list leaves out, and the restore refuses
     («نُفّذ إنهاء خدمة الموظف في الرواتب: لا يُعاد ملفه.»), an employee with that marker as well as a settlement; unit test added.
  2. `TerminalStatusSourceTests` keyed its allowed writers by method only, and read `x = vm.CurrentStatus` as an enum literal: the
     writers are now keyed by method and receiver (`EmployeesController.Edit (vm)`, `(new EmployeeEditViewModel)` — the one entry split,
     no new place), a literal is only `<PascalCase>Status.Value`; a planted `employee.CurrentStatus = vm.CurrentStatus` in `Edit` is refused.
  3. an unknown `status` or `approval` in the pack failed open: the parser reads only `Certified`/`ApprovedInterim` (any case), anything
     else as `PendingLegalReview`; an unknown approval path routes sensitive and makes the type pending; unit test added.
  4. 61e compared the profile before Payroll had consumed the event and waited a fixed 10 s for the redelivery: it now waits for
     Payroll's marker of the action, and for the second message HR.Contracts' `InboxState` row (consumed) and Payroll's second marker.
  5. `ResolveRegimeAsync` fell back to another employee's row: only the employee's own row counts, a foreign answer is `Unverified`.
  7. the open record's duplicate line was compared raw against the cleaned stored line: `HasLaterSourceReference` compares cleaned.
  8. a committee message without a report id got the placeholder evidence `MEDICAL_RETIREMENT`: no source reference, so no evidence;
     HR enters the report's reference before the submission.
  9. two concurrent restores: the profile's `xmin` already refuses the second save (no duplicate rows); the refusal and the one-active
     index's violation now answer a refusal instead of a 500.
  10. the three inbound consumers pass `context.CancellationToken`.
  Not applied: 6 (the cleanup also cancels a Completed or Executing record with an empty employee) — P-5 decided «a record with an
  empty employee not cancelled → Cancelled»; such a record ended no real service, and P0 found none on the stack or the demo.
- Build 2 `-warnaserror` 0 warnings (305 s); HR.Contracts and Payroll images rebuilt (248 s; the only readers of the changed code —
  `ServiceRegimeSeparationRules` is read by HR.Contracts alone); migrator unchanged (no migration changed). Unit filter 2,212 and
  integration filter 247 (+45 skipped) green, then `TerminalStatusSourceTests`/`Sep061`/`PayrollDisciplinary` 160/160 after item 2's
  second hole; `sep061-validate` PASS, `-SelfTest` 25.
- Stack 2 (the recorded runs) started 16:01:20Z.
- **Stack 2** (`acceptance-reset.ps1`, then `acceptance-up.ps1 -Profile ProdLike -NoBuild -RequireCleanBaseline`): ready in 988 s
  (16:01:20Z → 16:17:55Z), first attempt; its verification Pass (`DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86).
- **AC-SEP-61 run 1** (16:17:59Z → 16:20:31Z): **8/8**. **Run 2 on the same stack** (16:20:31Z → 16:22:35Z): **8/8**.
- **The rest of `main` on the same stack** (18 classes, AC-SEP-60 first; 16:22:35Z → 16:40:32Z): **94/94**, none skipped.
- **The isolated classes, each alone:** AC-SEP-60i (the sweep) 1/1 (5 min 47 s); AC-INT-37 7/8 at first — 37b needs the prod-like
  journey to have run (CI's `journey` stage runs first; the chain had skipped it): the journey 1/1 (40 s), then AC-INT-37 **8/8**;
  AC-MSG-40 8/8; AC-WF-46 9/9.
- **s2s42** (overlays `-s2s42.yml` and `-wf46.yml`, hr-core-web, admin-logistics-web and idcard-web recreated): AC-S2S-42 8/9 —
  **42h passed** (the legal hold on the catalog's path); 42i fails here only for want of `kubectl` (P-14's known local-only failure);
  AC-WF-46 orphan 1/1.
- `scripts/sep061-disciplinary-profiles.ps1` on stack 2 (list, `e2e-payroll-approver` by password grant): **a defect found and fixed** —
  PowerShell 7 returns a JSON array as one object, so `@(Invoke-RestMethod …)` counted any list as one entry (an empty one printed
  «1 pay profile(s)» with blank fields); the items are now unrolled (checked for 0, 1 and 2 items). Listed after the fix: **0** (61h
  restored its legacy profile in both runs).
- `acceptance-evidence-summarize.ps1` on both runs' folders: AC-SEP-61 complete (8/0/0, the eight elements of each scenario), «stale»
  only because the local images came from a changed tree (the PR run is the evidence of record).
- Stack 2 down with its volumes (8 s) at 17:00:43Z.
- QA-066: the `prodlike` job's limit 60 → **65** (PR #61's 39m57s + AC-SEP-61's ~3.5 min in CI, ×1.5); `pay059-validate` PASS.
- `AcSep61VpsChecks.cs` written for P8 (release, migrations' data, catalog and three refusals, one Resignation drafted and cancelled,
  the deactivations listed read-only); `AcSep61LegalTypesSingleEntryTests.RenderedFields` made internal for it.
- leastpriv started 17:00:50Z.
- leastpriv (`scripts/ci/acceptance-job.ps1 -Profile ProdLike -Stage prodLike:leastpriv -NoBuild`, 17:00:50Z → 17:12:41Z, 709 s):
  `AcOps38FirstBootTests` and `AcTen48LeastPrivilegeTests` **9/9** (5 min 58 s): the SEP061 migrations applied as the migrator under
  forced row security, a second migrator run applies nothing. No `hrm-leastpriv` container or volume left.
- **The full Testcontainers step on the host** (CI's filter `Category=Testcontainers&Category!=ObjectStorage`, 17:13:39Z → 17:29:58Z):
  **349 passed, 1 skipped** (`Ops038BootstrapIdempotencyTests`, gated on its own image run; leastpriv proved the same), 15 min 8 s.
- `AcSep61VpsChecks.cs` compiles (`-warnaserror`); format clean on every changed C# file; the test-rewritten `testdata/*/out` restored.
- `origin/main` = `e569ce0a` (unchanged since P0): no merge needed in P6.
- Finished P5 (UTC): 2026-12-03T17:31:12Z
- Next step: P6 — commit the documents (the four «الحالة» lines, SYR_003, the binding, the lifecycle, the two exception paths, the ops
  section without its deploy table) and the final report's draft; then P7 — the Release build, the local CI steps in a fresh clone,
  `plan035-prepush.ps1`, `release/plan-61`, the push, the PR.

## P6 — the documents, `main`

- The documents of P-15: the four «الحالة» lines (G-SEP-02's legal part ✅ with AC-SEP-61a..c and ⚠️ kept for the articles pending;
  G-SEP-10 ✅ with 61d..f; G-ER-02 and G-ER-03 ⚠️ «احتُويت» with 61e/61h and 61g plus the migration test), `SYR_003_SERVICE_REGIMES.md`
  (the catalog's section), `docs/syr/legal-source-binding.md` (the values stand until the official text; what binding a type means),
  `EMPLOYEE_LIFECYCLE.md` (the one source of a terminal status), `FUN_002_EXCEPTION_PATHS.md` (four rows and the inbound sources),
  `FUN_004_EXCEPTION_PATHS.md` (three rows), `OPS_VPS_SINGLE_HOST.md` (PLAN-61's section; its deploy table in P8). The inventory and the
  matrix were updated in P3. `.md` files are outside the images (`.dockerignore`).
- The final report's draft (`reports/plan61-final-report.md`) up to the server's section.
- `main`: `origin/main` = `e569ce0a`, unchanged since P0: nothing to merge.
- Finished P6 (UTC): 2026-12-03T17:38:14Z
- Next step: P7 — the Release build `-warnaserror`; the local CI steps in a fresh clone (compiler servers off); `plan035-prepush.ps1`;
  `release/plan-61` (`origin/main` + the feature `--no-ff`); `reports/plan61-pr.md`; the push; the PR.

## P7 — local gates, the release branch, the PR

- Testcontainers: P5's run (17:13:39Z → 17:29:58Z, 349/350, 1 skipped) stands — after it only documents, reports and the PR's
  description changed.
- The PR's description committed first (`d54f88ce`: the pre-push check compares the local CI summary's commit with HEAD).
- Release build `-warnaserror`: 0 warnings, 0 errors (300 s).
- Local CI steps in a fresh clone of `d54f88ce` (`/home/omar/plan61-ci-clone`, compiler servers off; `run-steps.sh --all
  --continue-on-error`, 17:44:17Z → 18:32:26Z, 48 min 9 s): **87 passed, 0 failed, 5 not run and named** (Integration tests
  (Testcontainers): run natively, 349/1; Coverage gate, Install ReportGenerator, Generate coverage report: they follow it; Verify Docker
  builds: images built here one at a time). Unit 7,652, architecture 444, integration (in-memory) 692 passed and 4 skipped.
- `plan035-prepush.ps1` (18:33Z, 75 s): gitleaks, actionlint, cilocal (the five named by `-AllowNotRun`), forbidden, nonprod,
  signatures — PASS.
- `release/plan-61` = `origin/main` `e569ce0a` + the feature merged `--no-ff` (`efcac7c2`, tree `e4083e10` identical to `d54f88ce`'s).
  **One push** 18:34:46Z. **PR #64** opened 18:34:52Z (https://github.com/omardefdev/HRManagement/pull/64), bound in the app.
- Finished P7 (UTC): 2026-12-03T18:35:18Z
- Next step: P8 — SSH and P-17's condition; the backup (verified) and the picture; the older checks' picture values on the old tag; the GHCR build of release/plan-61, the deploy; AcSep61VpsChecks; the older server checks; the smoke.

## P8 — the demo server

| # | Time (UTC) | Change | Undo |
|---|-----------|--------|------|
| 1 | 18:35:48 | Backup `/opt/hrm/backups/pre-plan61-20261203T183548Z` (700, files 600): `pg_dumpall.sql` 93,795,178 bytes, 17 `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified (18 s) | delete the folder when not needed |
| 2 | 18:37:26–18:49:38 | GHCR build of `release/plan-61` (`action=build`, run 47175884267): 19 of 19 jobs green, tag `efcac7c22d4f` | none |
| 3 | 18:56:44–19:03:51 | Deploy `scripts/vps/deploy.ps1 -Tag efcac7c22d4f` (previous `b48068776b84`), first attempt, 421 s: scp 11, pull 113, up 166, bootstrap 87 (the two SEP061 migrations by the table owner), Keycloak reconcile 17, healthy 16; smoke 50 pass, 0 fail, 1 warn (the client-side port probe) | `scripts/vps/deploy.ps1 -Tag b48068776b84` (or `-Rollback`); possible, not advised — see OPS «التراجع» |

- SSH with host-key checking on; the pinned ED25519 key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` matched. The running tag
  `b48068776b84` is on `origin/main`; 27 G free on the demo's `/` (P-17: ≥ 15).
- The picture again (`picture-pre-deploy.txt`): as P0's (P0's one wrong column aside): no record with an empty employee, no dismissal
  marker; contracts Active 470, Expired 15, Terminated 15; employees 0:425, 2:15, 3:10, 4:25, 5:25.
- The older checks' «as before this deploy» values taken on the old tag (18:37–18:56Z) by their own read-only picture checks
  (AC-PAY-54, -55, -56, -58, -59, AC-LVA-57, AC-SEP-60's backfill and «nothing moved»; the three that need their variables failed as
  expected and recorded the values) → `artifacts/plan61/vps/older.env` (33 values) and `sep061.env` (`SEP061_VPS_TAG=efcac7c22d4f`,
  `EMPTY=0`, `DEACTIVATIONS=0`).
- `Server_services_log_the_repository_legal_pack_fingerprint` right after the deploy (19:04Z): **Pass**.
- **The picture checks again after the deploy, before anything writes** (19:04:31Z → 19:23:19Z, each alone, with `older.env`):
  **8/8** — AC-PAY-54/55/56/58 migrations and money as before, AC-PAY-59 nothing moved, AC-LVA-57 no record/run/line changed,
  AC-SEP-60's backfill (`Draft|t|10`, `Executing|f|16`, 1 link) and «nothing else moved» (Payroll's six checksums, the contracts and
  the employees by status).
- **`AcSep61VpsChecks`** (19:23:27Z → 19:31:15Z, each alone): **5/5, first run** —
  - the release: 16 containers on `efcac7c22d4f`, all healthy, both SEP061 migrations applied and the last of the tree, hr-contracts-web's
    line `sha256=f6ca5beb… separationRules=4`;
  - the migrations' data: no empty-employee record open, 0 cancelled by PLAN-61 (as P0 predicted), the ten columns, the source index,
    `FORCE` on the three tables; 27 records, all `Manual`;
  - the catalog: `AllowedTypes` for a law50 demo employee — the seven types, all `ApprovedInterim`, resignation 30 days, no
    `contract_end`; `EndOfContract` refused with the law50 message, a resignation 5 days ahead without a reason refused by its notice,
    the employee's records 1 before and after (no record created); `e2e-delegate-hr` posts `Terminated` on `Employees/Edit` of an active
    employee with no realm user: no terminal option offered, refused with the journey's link, the row and its history unchanged;
  - one Resignation (`e2e-maker-contracts`, record `1d5c401f-…`, effective 2027-01-03, the letter's reference): `Draft|Manual|
    ApprovedInterim`, no instance, then cancelled «PLAN-61 server check: cancelled as drafted (never submitted)»; no check record left
    open;
  - the deactivations (`e2e-payroll-approver`, GET only): **0 listed** (as the picture predicted: no dismissal ever reached Payroll on the
    demo); nothing restored.
- The demo's one open `EndOfContract` Draft (law50, the seed's) stays as it was: the catalog will refuse it at submission or execution —
  listed for the owner (cancel it with a reason, or change its type).
- The older server checks started 19:31:33Z (84, each alone, `--blame-hang-timeout 20m`).
- **PR #64's checks** (run 47175408410, 18:34:55Z → 19:37:51Z, 1 h 3 min): **16 of 16 green** (`gh pr checks`). The `prodlike` stage
  18:51:27Z → 19:27:01Z (35 min 34 s of its 65): journey 1/1, **`main` 102/102** (AC-SEP-61a..h with the 18 other classes, 10 min 24 s),
  the isolated classes and s2s42 green. The evidence of record: the run's `acceptance-evidence` artifact (id 15766526189), totals
  58 proven, 25 passed but not proving, 8 stale, 6 not run, 0 fail, 1 blocked; the gate passed.
- **The older server checks** (PLAN-36..60, FIX-CAREERS-REF and DEMO-PAY's: `AcOps36VpsBootTests` and its partials, `AcInt37VpsServerTests`;
  36j excepted; the eight picture checks and the fingerprint ran first, above; each alone, `--blame-hang-timeout 20m`;
  19:31:33Z → 22:46:10Z, 3 h 15 min): **79 of 84**; three rerun alone and passed (22:46:57Z → 22:49:54Z): AC-IAM-53's and AC-PAY-58's
  screens (`chromewebdata/` at sign-in, a 60 s navigation timeout — this machine's browser flicker) and `AC_OPS_39_vps_e` (its `kcadm`
  inside the demo's Keycloak, cut by its `timeout 60` while Keycloak sat at 947.6 MiB of its 1 GiB; Keycloak itself healthy, no restart,
  not OOM-killed). **82 of 84.** The two: `AC_POL_47` the migration (reads `artifacts/plan47/vps/fingerprint-before.json`, lost with the
  Windows machine, since PLAN-53) and `AC_POL_49` the migration (the drafts `Core.Recruitment` and `IDCard.Lifecycle` left by PLAN-59's
  server run on 2026-11-27, before PLAN-60's and this deploy) — both as PLAN-60 recorded them.
- `scripts/vps/smoke.ps1 -RequireIntegrationWiring` (22:50:44Z): 50 pass, 0 fail, 1 warn (the client-side port probe).
- The committed evidence the server suites rewrote restored with git (`acceptance-evidence/*/vps/`), their untracked summaries removed;
  today's MSG-040 replay report moved to `artifacts/plan61/vps/`.
- `docs/OPS_VPS_SINGLE_HOST.md`: PLAN-61's section completed (what the migrations did, the backup, the deploy table, what the checks leave).
- Finished P8 (UTC): 2026-12-03T22:51:21Z
- Next step: P9 — the final report completed; the P8 and P9 commits on release/plan-61, one push (code tree unchanged: the run is reused); the merge when green; the merge note on docs/plan-61-merge-note; keep-awake stopped.

## P9 — the final report, the merge, the merge note

- `reports/plan61-final-report.md` committed on the release branch (`2b2efc73`) with P8's documents (`7849edbe`); only documents and
  reports changed since the green run, so run 47221944893 on `2b2efc73` reused it (16 of 16 green, CodeQL included, 22:52:53Z →
  23:10:00Z).
- **PR #64** https://github.com/omardefdev/HRManagement/pull/64 — every check green on `2b2efc73`: Acceptance, Acceptance images, the
  stages lab-main, lab-rest, leastpriv, meta, prodlike, prodlike-cycle, prodlike-final, prodlike-policy, CI, CodeQL, Dedupe post-merge run,
  E2E, Gitleaks, Reuse check. Merge state CLEAN.
- **Merged by agent on owner instruction (UTC): 2026-12-03T23:10:49Z** — `gh pr merge 64 --merge`, merge commit `e75e1ed54af7`.
- `main` = `origin/main` = `e75e1ed54af7` (`git pull --ff-only`). The post-merge run 47224879091 (23:10:52Z → 23:11:38Z): success (the
  dedupe found the PR's tested tree: 2 jobs ran, 7 skipped).
- The demo runs `efcac7c22d4f` (the release branch's head before the report commits; same code tree as `main`'s).
- This note is committed on the local branch `docs/plan-61-merge-note` (not pushed, no second PR): the next plan brings it in.
- Keep-awake (`systemd-inhibit`, PID 1509766) stopped after this note.
