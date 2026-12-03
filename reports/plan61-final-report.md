# PLAN-61 — final report: one catalog of separation types per regime, and one entry to ending a service (SEP-B)

Branch `feature/plan-61-sep-legal-types-single-entry`, released as `release/plan-61`. Prompt:
[PLAN-61-AGENT-PROMPT.md](../docs/acceptance-plans/execution/PLAN-61-AGENT-PROMPT.md); plan:
[PLAN-61-sep-legal-types-single-entry.md](../docs/acceptance-plans/PLAN-61-sep-legal-types-single-entry.md); progress record:
[plan61-progress.md](plan61-progress.md); baseline: [plan61-baseline.md](plan61-baseline.md).

> Drafted in P6, completed in P9. PR: https://github.com/omardefdev/HRManagement/pull/64.

## 1. Summary per phase

| Phase | What it did | Finished (UTC) |
|-------|-------------|----------------|
| P0 | Preconditions (no other session, `origin/main` `e569ce0a` with PLAN-60, FIX-CAREERS-REF and DEMO-PAY, SSH host key unchanged, the demo on `b48068776b84`); the baseline: the pack's rules, every path that set a terminal status, the inbound sources, the empty-employee records (none) and the dismissal markers (none), on the stack and the demo | 12:31:00 |
| P1 | The v2 catalog (`docs/syr/service-regimes.json`), its reader with the v1 fallback, `SeparationType.Death`, `SeparationTypeCatalog` (creation with the notice, submission with the evidence, execution), the record's source and evidence fields, the two SEP061 migrations under forced row security, the routing, `AllowedTypes`, the screens | 13:15:46 |
| P2 | `StatusChangeSource` on every `TryChangeStatus`; only `SeparationCompletedConsumer` sets a terminal status; the edit page and the correction refuse one; HR.Health's events set none | 13:31:57 |
| P3 | Every inbound source opens one Draft (dismissal, committee retirement, resignation, judgment) with its source and the source index; permanent refusals counted, others retried; Payroll stops deactivating on discipline, lists what it deactivated, the approver restores case by case; a case's close publishes nothing | 14:01:02 |
| P4 | AC-SEP-61a..h with `a-leaver-53` and `a-disciplined`; the older classes on the catalog; CI placement; `sep061-validate.ps1` and `sep061-disciplinary-profiles.ps1` | 14:22:55 |
| P5 | Images and stacks; two product defects and five test defects found before the first stack; the independent review (ten findings, nine applied); AC-SEP-61 twice on one stack, `main` after it, the isolated classes, s2s42, leastpriv, the script's own defect found on the stack, the Testcontainers step | 17:31:12 |
| P6 | The documents and the four gap-study status lines; `main` checked (unchanged since P0) | 17:38:14 |
| P7 | Release build, the local CI steps in a fresh clone (87/0/5 named), the pre-push check, `release/plan-61`, one push, PR #64 | 18:35:18 |
| P8 | Backup, pictures, GHCR build, deploy (first attempt), AcSep61VpsChecks 5/5, the pictures 8/8, the older checks 82/84, the smoke | 22:51:21 |
| P9 | This report, the merge, the merge note | (below) |

## 2. Commits

| Commit | Message |
|--------|---------|
| `31d48af7`, `072d7698`, `dc3a3f59` | the three earlier plans' merge notes (PLAN-60, FIX-CAREERS-REF, DEMO-PAY), brought in as each plan's note says |
| `dd1e0c95` | docs(sep061): the agent prompt for PLAN-61, written from the session's text |
| `f485753d` | chore(sep061): baseline |
| `5a777b2b` | feat(sep061): the separation types catalog per regime with death … the SEP061 migrations under forced row security |
| `fdb73217` | feat(sep061): terminal statuses come from the separation journey only … |
| `6df1ce5b` | feat(sep061): every inbound source opens one Draft … Payroll stops deactivating on discipline and lists what it deactivated |
| `759b84ad` | test(sep061): AC-SEP-61a..h with the law53 and dismissal personas … |
| `cddfcdf7` | test(sep061): AC-SEP-61a..h pass on the prod-like stack, twice, with the main group after them; review fixes |
| `2e2b4b73` | docs(sep061): the lifecycle's one terminal source, the inbound paths, discipline without payroll effects, the catalog; G-SEP-02, G-SEP-10, G-ER-02 and G-ER-03's status |
| `d54f88ce` | docs(sep061): the PR's description |
| `efcac7c2` | Merge feature/plan-61-sep-legal-types-single-entry into release/plan-61 (`--no-ff`, tree = `d54f88ce`'s) |
| `7849edbe` | test(sep061): the demo server on this release — … PLAN-36..60 server checks still green |
| (this report's commit) | docs(sep061): the final report |

## 3. Decisions applied and deviations

Each item of the prompt's «Where this prompt departs», with its outcome:

- **Inbound refusals (P-7):** permanent ones (no employee, an unknown one, one whose service ended) are logged and counted in
  `separation_inbound_rejected{source,reason}`, never retried; the others (HR.Core silent, a legal hold, no classified regime, a type the
  regime refuses) throw and are retried. Proved by `Sep061InboundMappingTests` and AC-SEP-61g (the counter rises by one for an empty
  judgment, no record).
- **The empty-employee cleanup (P-5):** `SEP061_CancelEmptyEmployeeSeparations` cancels such records and their open transactions; proved
  as a `NOSUPERUSER NOBYPASSRLS` migrator by `Sep061MigrationPostgreSqlTests`; it matched nothing on the stacks (86 records, none empty)
  and on the demo (0 cancelled, as P0 predicted).
- **AC-SEP-61h's first half** is the migration test; the scenario keeps the report and the restore on a legacy deactivation re-created by
  the class's named SQL allowance (`AcceptanceLegacyDeactivation`).
- **Two new personas** (`a-leaver-53`, HQ 62; `a-disciplined`, HQ 36): `DATA-AUTH` 73, `DATA-DIRECTORY` 64.
- **The law53 copies have no contract,** their regime set by the fixture's named allowance (`ClassifyEmployeeRecordAsync`).
- **The report and the restore** live in their own controller, `api/payroll/disciplinary-deactivations` (`PayrollApprove`,
  `[OrgScopeCentralOnly]`, antiforgery GET).
- **A single medical recommendation changes no status** (D-TBH-1): `FitnessForDuty` → `Active` is gone with the rest.
- **The architecture test covers direct writes** of `CurrentStatus` too.
- **`LaterSourceReferences`** holds an inbound reference that met an open record (append-only, one line each, no duplicate).
- **An inbound Draft skips the notice at creation;** its source reference is its evidence; HR meets the notice and the evidence at the
  submission.
- **The special regimes' types cite no source** (`legal_source_id: null`), status `ApprovedInterim`, shown «المرجع: بانتظار التصديق».
- **AC-SEP-61e's calculation** is a regular run of the class's own month window (2032-01..06), cancelled through the API.
- **PLAN-60's executing scenarios moved to `Termination`;** its other scenarios use a resignation 31 days ahead with the letter's reference.
- **The demo** got the read and refusal checks, one Resignation drafted and cancelled, the deactivations listed — 5/5 at the first run.
- **The merge is the agent's** (P-18).

Other decisions taken during the work (each in the progress record with its phase):

- An inbound Draft whose employee has several open contracts is created without one; HR chooses at the edit, and the submission
  requires it.
- A sourced record's employee and type are locked at the edit (`SourceLockedMessage`).
- A notice-exception reason is stored only when the date is short; the factory stamps `CreatedAt` from the separation clock.
- The disciplinary submission asks the finality line (20 characters or more) for a record whose source is Compliance only.
- **The restore's «calculation in progress» is a job `Pending` or `Running`** (P5): every seeded agency carries a Paused resumable job,
  and a paused job's employees are frozen in its input snapshot, so a restore while it waits does not enter it. P-8's 409 stays for the
  two states that can still read the profiles.
- **The restore also refuses an employee Payroll already separated** (review finding 1): a separation that met no active profile writes
  only Payroll's `SeparationCompleted-{employee}` marker, no settlement.
- **Two product defects found by the reference check** and fixed: the employee edit page rendered no field error for `CurrentStatus`
  (the refusal's text never reached the user), and `MedicalCommitteeReport.MedicalRecord`'s non-nullable navigation made MVC refuse
  every committee report posted from its page (never posted by a test before).
- **A defect of this plan's own script, found on the stack:** `sep061-disciplinary-profiles.ps1` counted any list as one entry
  (PowerShell 7 returns a JSON array as one object); fixed by unrolling the items, checked for 0, 1 and 2.
- **Review finding 6 not applied** (the cleanup also cancels a Completed or Executing record with an empty employee): P-5's wording; such
  a record ended no real service.

No deviation defers part of the plan.

## 4. The catalog

**The pack's v2** (`separation_rules[].types[]`, SHA-256 `f6ca5beb316432034663892b4de53ccf2b217ccb15b23df7b8e7564144e44740`):

| Regime | Types | Resignation notice | Source |
|--------|-------|--------------------|--------|
| `law50` | resignation, retirement, termination, medical, disciplinary, judicial, death | 30 days | `SYR-LAW-50-2004` |
| `law53` | the seven + `contract_end` | 30 days | `SYR-LAW-53-2021` |
| `special_banking` | the seven | 30 days | none (not in the register) |
| `special_judiciary` | the seven | 60 days | none |

Every type: `approval` `sensitive` for disciplinary and judicial, `standard` otherwise; `evidence` `resignation_letter`,
`medical_report_ref`, `decision_ref`, `judgment_ref`, `death_certificate` (none for retirement, termination, contract_end); `article`
`null`; `status` `ApprovedInterim`. The reader keeps v1 (`allowed_types[]`) for a rolled-back image; an unknown status or approval
path fails closed (pending review, sensitive).

**The checks** (`SeparationTypeCatalog.Judge`), at five points (creation, inbound creation, edit, submission, execution):

| Rule | Refusal |
|------|---------|
| The regime cannot be read (HR.Core silent, no row of the employee's own) | «تعذّر التحقق من نظام خدمة الموظف — لم يُنفَّذ الإجراء.» |
| A type the regime does not list | «نوع الإنهاء (…) غير مسموح لنظام الخدمة (…).» — before any record |
| A rule `PendingLegalReview` (unless `Separation:LegalCatalog:AllowPendingLegalReview`, Development only) | the pending-review message |
| The notice (creation, edit, submission): effective date ≥ request date + notice, both in Damascus | «مهلة الإشعار لنوع الإنهاء (استقالة) 30 يوماً: …» unless a reason of 20 characters or more |
| The evidence (submission): the reference, and for a death its date = the effective date | the evidence's own message |

**The routing** (`SeparationApprovalRouting.CodeFor`): `SEPARATION-APPROVAL-SENSITIVE` for a sensitive rule, a notice exception, or a
Compliance source; `SEPARATION-APPROVAL` otherwise.

**The screens:** the wizard's Step 1 and the create/edit forms list the employee's types from `SeparationRecords/AllowedTypes`
(`separation-types.js`) with each type's notice, evidence and status; the record's page shows the interim badge, «المادة: قيد الإسناد»
and the source.

## 5. The single entry

- **The sources** (`StatusChangeSource`): `ManualEdit`, `Correction`, `Medical`, `SeparationCompleted`, `LegalLifecycle`, `Rehire`. The
  source is required on every `TryChangeStatus`; `Terminated/Retired/Resigned/Deceased` only from `SeparationCompleted`, `Anonymized`
  and `Merged` only from `LegalLifecycle`; `allowAdminOverride` bends the transition table, never the source rule.
- **The callers:** `EmployeesController.Edit` (`ManualEdit`: the terminal statuses are not offered and are refused with a link to the
  wizard's first step for this employee), `EmployeeCorrectionService` (`Correction`: refused at creation and at approval),
  `EmployeeLegalLifecycleService` (`LegalLifecycle` ×3), `SeparationCompletedConsumer` (`SeparationCompleted`, death → `Deceased`),
  HR.Core's `MedicalDecisionIssuedConsumer` (`Medical`: only `RETURN_TO_WORK` → `Active`).
- **The direct writes:** none terminal outside `EmployeeLifecycleService`; the computed writes are named by method and receiver (the
  seeds' new employees, the leave schedule's Active/OnLeave, the edit page's view models, an attendance form).
- **The architecture test** `TerminalStatusSourceTests` reads every call and every write with Roslyn's syntax trees.
- **The medical effects:** before, a committee's retirement and a recommendation set `Retired`; after, a committee's retirement opens a
  Medical Draft in HR.Contracts and the employee stays `Active` until the journey completes; a recommendation and limited duties change
  nothing.

## 6. The inbound sources

| Consumer | Event | Draft |
|----------|-------|-------|
| `DisciplinaryDismissalSeparationConsumer` (new) | `IDisciplinaryActionTaken`, `Dismissal` only | `Disciplinary`, effective the Damascus date of `IssuedAt`, source Compliance + the action id, `DisciplinaryAction:{id}` |
| `MedicalDecisionIssuedConsumer` | `IMedicalDecisionIssued`, `MEDICAL_RETIREMENT` only | `Medical`, source Health + the report id, `MedicalCommitteeReport:{id}` (no reference without an id) |
| `ResignationSubmittedConsumer` | `IResignationSubmitted` (no producer yet: G-SEP-15, wave 2) | `Resignation`, source Ess, `Resignation:{id}` |
| `LegalJudgmentIssuedConsumer` | `ILegalJudgmentIssued` (no publisher after PLAN-61) | `Judicial`, source Judicial + the case id, the judgment's reference |

- **Refusals:** permanent (empty, unknown, ended) counted and dropped; the rest thrown for the broker's retry and error queue.
- **The open record:** the reference appended to `LaterSourceReferences` (a redelivery appends nothing).
- **Under concurrency:** the source index `IX_SeparationRecords_Tenant_Source` and PLAN-60's open-record index; a second delivery that
  meets either is recognised (`Sep061InboundSeparationPostgresTests`, a rendezvous interceptor racing two deliveries).

## 7. Discipline and payroll

- **The deactivation removed** from Payroll's `HandleDisciplinaryActionHandler` (the deduction and the 0-amount marker stay):
  `PayProfileWritersTests` lists the writers (the handler left, the restore entered; six, as before).
- **The report** (`GET api/payroll/disciplinary-deactivations`): each closed profile paired with the nearest dismissal marker within five
  minutes, for an employee with no active profile and no separation in Payroll (no settlement, no `SeparationCompleted-` marker).
- **The restore** (`POST …/{profileId}/restore`, reason ≥ 20 characters): refused for a profile not listed, an employee settled or
  separated in Payroll, another active profile, or while a job is Pending or Running (409); the history snapshot, the profile active from
  where it stopped, an `EntityAuditLog` and a `SecurityAudit` entry; a concurrent second restore writes nothing.
- **Listed:** on the stacks, AC-SEP-61h's legacy profile only (restored by the test); **on the demo: none** (no dismissal ever reached
  Payroll there). Nothing to restore for the owner.

## 8. The judgment

- `LegalCasesController.Close`: no publication (the bus dependency removed); closing a closed case changes nothing («القضية مغلقة مسبقاً»).
- `docs/EVENT_PUBLISHER_INVENTORY.md` and `docs/MESSAGE_EVENT_MATRIX.md`: `ILegalJudgmentIssued` without a publisher;
  `IDisciplinaryActionTaken` consumed by HR.Contracts.
- The counter: meter `HRManagement.Separation`, `separation_inbound_rejected_total{source,reason}`, exported on `/metrics`.

## 9. AC-SEP-61a..h

`AcSep61LegalTypesSingleEntryTests`, `[RequiredAcceptance]`, group `main` of the prod-like profile, under `ACCEPTANCE_REQUIRE_ALL=true`.
The people act through the pages and the APIs with the tokens they render; SQL in the class reads only, except its named allowances.
Figures from the second local run on stack 2.

| Scenario | People and calls | What it proved |
|----------|------------------|----------------|
| **61a** death | `a-contracts-maker` creates a `Death` for a law50 copy with the certificate's number and date (= the effective date) and submits it; a second Death without the number is submitted | the first goes to `SEPARATION-APPROVAL` with its evidence and `ApprovedInterim`; the second stays `Draft` with «رقم شهادة الوفاة وتاريخها مطلوبان عند التقديم.» |
| **61b** contract end | `a-contracts-maker` creates `EndOfContract` for a law53 copy, then for a law50 copy | law53: a `Draft`, `ApprovedInterim`; law50: refused on the form «نوع الإنهاء (انتهاء عقد) غير مسموح لنظام الخدمة (القانون الأساسي للعاملين في الدولة).», no record, no transaction, the contract untouched |
| **61c** notice | `a-contracts-maker`: a Resignation exactly 30 days ahead (Damascus), one 5 days ahead without a reason, the same with a reason | the boundary is accepted on the standard chain; without a reason refused by the notice message, no record; with a reason stored and routed to `SEPARATION-APPROVAL-SENSITIVE` (steps hr-core, compliance, hr-management-approver) |
| **61d** the edit page | `central-a` opens a copy's `Employees/Edit` and posts `Terminated` from the page's own form and token | the list offers Active, Suspended, OnLeave, Seconded only; the post is refused «الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.» with the journey's link; the status and its history unchanged |
| **61e** dismissal | `a-compliance` creates a `Dismissal` for `a-disciplined`; `a-compliance-2` and `a-management-approver` approve it from HR.Core's inbox; `payroll-processor` creates and calculates a run of 2032-01 and cancels it; the event re-published with a new message id | one `Disciplinary` Draft, source Compliance, `DisciplinaryAction:<id>`, 151 ms after the approval, «تحقق من نهائية القرار» on its page; the pay profile's row unchanged after Payroll consumed the event; his line in the run; the redelivery consumed by both services and still one record |
| **61f** medical | `a-clinician` records the consent on each copy's medical record; `a-health` records a committee «Retirement» for copy 1; `a-clinician` issues single Retirement and LimitedDuties recommendations, and `a-health` a committee «LimitedDuties», for copy 2 | one `Medical` Draft (source Health, the report) 189 ms after the report, copy 1 still `Active`; copy 2: no record, `Active` |
| **61g** the case's close | `a-compliance` creates a legal case and closes it, then posts the close again; a judgment with an empty employee is published | nothing recorded within the window, the counter unchanged by the close; the second close changes nothing; the empty judgment raises `separation_inbound_rejected{source="Judicial",reason="EmployeeMissing"}` by one and records nothing |
| **61h** the report and the restore | a legacy deactivation re-created for `a-disciplined` (the named allowance); `payroll-approver` lists it; `payroll-processor` tries the restore; `payroll-approver` restores it with a reason | listed with its action; the processor 403; the approver's restore: active again, one history snapshot with the reason, the audit entry, no longer listed |

**Runs:** run 1 8/8 (2 min 32 s) and run 2 8/8 (2 min 04 s) on stack 2, then the rest of `main` (18 classes) 94/94 on the same
stack. The debug run on stack 1 (before the review) had found the two failures §3 names (61f's second medical record, 61h's paused job).

## 10. The existing tests and checks that changed

Each keeps its meaning (P-12):

| Test or check | Change | The meaning it keeps |
|---------------|--------|----------------------|
| AC-SEP-60 b, d, f | `Termination` effective today | they execute; a resignation effective today now needs a notice exception, which would change their chain |
| AC-SEP-60 a, c, e, g, i | `Resignation` 31 days ahead with the letter's reference | the journey, the cancellation by state, the sweep |
| AC-SEP-60h | `Disciplinary` +7 with the decision's reference | the sensitive chain |
| AC-S2S-42h | `Termination` today, the regime set before each creation | the gate's refusal under a legal hold |
| AC-INT-37a, 37e | the letter's reference | a law50 resignation created on the production-like profile |
| `AcSep60VpsChecks` | Damascus +31 with the letter's reference; the release check asserts SEP060 applied and nothing pending; its backfill count leaves PLAN-61's check record out | PLAN-60's server checks |
| The integration driver (`SeparationJourneyDriver`) | default type `Termination`, each type with its evidence | it executes records effective today or earlier |
| `Sep060ExecutionTests`, `Fun002SeparationRecordIntegrationTests` | the regime taken away after the approval; the fail-closed message | the execution's own check |
| `Syr009RegimeLifecycleTests` | law53 allows retirement now; the refusal case is law50's `contract_end` | a type outside the regime is refused |
| `Sep060RecordIntegrityTests` (two inbound tests) | an open record takes the reference; an ended service is counted, not thrown | no second record, no lost event |
| `MedicalEmploymentEffectRulesTests` | no `Retired` from a committee or a recommendation | the medical effect rules |
| `EmployeeLifecycleServiceTests`, `Data002EmployeeLifecycleTests` | the source on every call | the transition table |
| `PayProfileWritersTests` | the disciplinary handler left the list, the restore entered | the writers of a pay profile are named (six) |
| `S2s042LifecycleGateTests`, the PLAN-60 unit harness | the gate's refusal kind; the catalog registered | the gate's answers |
| `sep060-validate.ps1` | two named allowances (the leaver fixture's law53 classification, the legacy deactivation) | SQL in tests only through named allowances; `-SelfTest` 23 |
| `acceptance-verify.ps1` | `DATA-AUTH` 73, `DATA-DIRECTORY` 64 | the seeded identities |

## 11. The guards and their own negative tests

- `TerminalStatusSourceTests`: seven planted negatives (no literal source, no source at all, a restricted source elsewhere, a terminal
  literal, a computed write outside the list, an initializer, a listed method writing an employee instead of its view model).
- `scripts/sep061-validate.ps1 -SelfTest`: 25 planted defects refused.
- `scripts/sep060-validate.ps1 -SelfTest`: 23.
- `PayProfileWritersTests`: the writer list.

## 12. Results

**Local (P5):**

| Suite | Result |
|-------|--------|
| Build `-warnaserror` | 0 warnings, 0 errors (305 s) |
| Unit, PLAN-61's filters | 2,212/2,212; then the guards and `Sep061*`/`PayrollDisciplinary*` 160/160 after the review |
| Integration, PLAN-61's filters | 247 passed, 45 skipped (Testcontainers-gated) |
| Testcontainers step (CI's filter) | 349 passed, 1 skipped (15 min 8 s) |
| AC-SEP-61 on stack 2 | 8/8, then 8/8 again on the same stack |
| The rest of `main` on the same stack | 94/94 (18 classes) |
| Isolated, each alone | AC-SEP-60i 1/1, the prod-like journey 1/1, AC-INT-37 8/8, AC-MSG-40 8/8, AC-WF-46 9/9 |
| s2s42 with its overlays | AC-S2S-42 8/9 (42i needs `kubectl`: local only), AC-WF-46 orphan 1/1 |
| leastpriv (`acceptance-job.ps1 -Stage prodLike:leastpriv -NoBuild`) | 9/9 (709 s) |
| Seeded counts | `DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86 |
| `sep061-validate` / `-SelfTest` | PASS / 25 planted defects refused |
| `sep060-validate` / `-SelfTest` | PASS / 23 |
| `pay059-validate` | PASS |

**The PR run** (run 47175408410 on `efcac7c2`, 18:34:55Z → 19:37:51Z): **16 of 16 checks green**. The `prodlike` stage in 35 min 34 s
(its limit 65): the journey 1/1, **`main` 102/102** (AC-SEP-61a..h with the 18 other classes, 10 min 24 s), the isolated classes and
s2s42 green; `prodlike-final`, `prodlike-cycle`, `prodlike-policy`, `leastpriv`, the lab stages and the meta stage green. **The evidence of
record** is that run's `acceptance-evidence` artifact (id 15766526189: the `AC-SEP-61` folder with the eight elements of each scenario);
its totals: 58 proven, 25 passed but not proving, 8 stale, 6 not run, 0 fail, 1 blocked — the gate passed.

## 13. The server

**Before:** tag `b48068776b84` (FIX-CAREERS-REF's, with DEMO-PAY's data), 16 containers healthy, 27 G free; no separation record with an
empty employee, no dismissal marker in Payroll, 27 separation records (Draft 10, Executing 16, Cancelled 1), one open law50
`EndOfContract` Draft from the seed. **After:** tag `efcac7c22d4f`, 16 containers healthy; the same data, and one more cancelled record
(the check's).

| # | Time (UTC) | Change | Undo |
|---|-----------|--------|------|
| 1 | 18:35:48 | Backup `/opt/hrm/backups/pre-plan61-20261203T183548Z` (700/600): `pg_dumpall.sql` 93,795,178 bytes, 17 `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified | delete the folder when not needed |
| 2 | 18:37:26–18:49:38 | GHCR build (run 47175884267), 19/19 green, tag `efcac7c22d4f` | none |
| 3 | 18:56:44–19:03:51 | Deploy, first attempt, 421 s (scp 11, pull 113, up 166, bootstrap 87, Keycloak reconcile 17, healthy 16); smoke 50/0/1 | `scripts/vps/deploy.ps1 -Tag b48068776b84` |
| 4 | 19:28, 19:30 | The checks' Resignation drafted and cancelled («PLAN-61 server check»), never submitted | none needed (cancelled) |

- **The migrations' result:** both SEP061 migrations applied by the table owner at the bootstrap; 0 records cancelled (P0's
  prediction); the ten columns, the source index, `FORCE` back on the three tables; all 27 records `Manual`.
- **The checks:** the fingerprint; the eight picture checks after the deploy 8/8 (nothing moved); `AcSep61VpsChecks` 5/5 at the first
  run; the older checks (below); the smoke.
- **The deactivations for the owner:** none on the demo (the list is empty). The owner's one open item there: the seed's law50
  `EndOfContract` Draft, which the catalog refuses at submission — cancel it with a reason or change its type.
- **The rollback note:** `b48068776b84` runs on this schema (proved by `Sep061RollbackReadingTests`): its inserts take `SourceKind`
  `Manual`, it writes no source so it never meets the index, it reads its own v1 pack. It does not know `Death`: a Death record stops its
  separation pages. The old paths return with it (a terminal status from the edit page, the disciplinary deactivation, the case's close
  publishing an empty judgment). The migrations are not reverted. Fix forward.

**The older server checks** (each alone, after the pictures, 19:31:33Z → 22:46:10Z, 3 h 15 min): 79 of 84, then three rerun alone and
passed (AC-IAM-53's and AC-PAY-58's screens: this machine's browser flicker; `AC_OPS_39_vps_e`: its `kcadm` inside the demo's Keycloak
cut by its 60 s limit while Keycloak sat at 947.6 MiB of 1 GiB) — **82 of 84**. The two, as PLAN-60 recorded them: `AC_POL_47` the
migration (its local fingerprint file was lost with the Windows machine) and `AC_POL_49` the migration (two policy-template drafts left
by PLAN-59's server run, before this deploy). The smoke with mandatory wiring after them: 50 pass, 0 fail, 1 warn.

## 14. Changes for operators and API clients

- **Types by regime** as in §4; a type outside the employee's regime is no longer offered and is refused by the server.
- **The evidence:** the record's evidence reference, date and optional file; required at the submission.
- **The notice:** a resignation sooner than its notice needs a reason (20 characters or more) and goes through the sensitive chain.
- **The employee edit page** no longer offers Terminated, Retired, Resigned or Deceased; it shows the refusal under the status and links
  to the separation wizard for the employee. **A correction** that sets one is refused.
- **Inbound Drafts** carry their source and reference («تحقق من نهائية القرار» on a disciplinary one); their employee and type are
  locked.
- **Payroll:** `GET api/payroll/disciplinary-deactivations` and `POST …/{profileId}/restore` (`PayrollApprove`), and
  `scripts/sep061-disciplinary-profiles.ps1` (lists by default).
- **HR.Health:** the committee report form saves again.

## 15. Items other plans own, and defects for later plans

- Wave 2: the ESS resignation's producer (G-SEP-15), the decision's finality (G-ER-01), a case linked to an employee with an explicit
  outcome (G-ER-03's remainder), the transfer to another body, the automatic retirement at age.
- PLAN-62 (the parties' truth), PLAN-63 (`Deceased` execution, `Rehire`, the compensation), PLAN-64 (the settlement by type and regime).
- Defects found, for later plans: a committee's `LIMITED_DUTIES` makes HR.Core open a regime-less employment record, which can leave the
  employee's regime unreadable; `MedicalRecords/Create` allows a second active medical record for an employee who has one, and a
  recommendation then reads an arbitrary one; a redelivered `IDisciplinaryActionTaken` makes Payroll write another 0-amount marker (no
  sum changes).
- Found by the server checks, for a later plan: `AC_OPS_39_vps_e` runs `kcadm` inside the demo's Keycloak container (1 GiB limit, ~950 MiB
  used after 19 h): its 60 s limit cut it once — it should run in a sibling container on Keycloak's network, as DEMO-PAY's
  `add-demo-user.sh` does; `AC_POL_47`'s migration check needs a new fingerprint baseline (the old one was lost with the Windows machine);
  `AC_POL_49`'s migration check meets two drafts PLAN-59's server run left.
- **For the owner on the demo:** the seed's one open law50 `EndOfContract` Draft is refused by the catalog at submission or execution —
  cancel it with a reason or change its type.

## 16. Timing

**Total wall-clock:** started 2026-12-03T11:55:41Z; this report at about 22:55Z, the merge after it (its time is in the merge note):
about 11 h.

| Phase | From → to (UTC) | Duration |
|-------|-----------------|----------|
| P0 | 11:55:41 → 12:31:00 | 35 min |
| P1 | → 13:15:46 | 45 min |
| P2 | → 13:31:57 | 16 min |
| P3 | → 14:01:02 | 29 min |
| P4 | → 14:22:55 | 22 min |
| P5 | → 17:31:12 | 3 h 08 min |
| P6 | → 17:38:14 | 7 min |
| P7 | → 18:35:18 | 57 min |
| P8 | → 22:51:21 | 4 h 16 min |
| P9 | → about 23:00 | about 10 min, then the merge |

**Active time, waiting and stops:**
- Waiting for CI: the PR run (1 h 03 min) ran beside P8's server work, so it cost no wall-clock of its own; the P8/P9 push reuses it.
- The long stretches were the machine's: the images (16 services one at a time 1,363 s; two rebuilds of two images 263 s and 248 s), the
  migrator (1,243 s), two prod-like stacks (919 s and 988 s), the fresh-clone CI steps (48 min 9 s), and on the server the picture
  checks (19 min before and 19 min after the deploy) and the older checks (3 h 15 min, one at a time from this machine's link).
- **One stop:** the turn ended once (about 15:13Z) on a wait's output rather than a reply; it resumed at the owner's «Try again» about
  4 minutes later. No other stop; nothing waited on the owner.

**Build, migration, acceptance and deploy times:**
- Builds `-warnaserror`: Debug 313 s and 305 s (after the review), Release 300 s; the GHCR build 12 min 12 s (run 47175884267).
- Migrations: both SEP061 migrations inside the stacks' start-up and the demo's bootstrap (87 s for the whole bootstrap); proved as the
  migrator by leastpriv (709 s for the job) and `Sep061MigrationPostgreSqlTests`.
- AC-SEP-61: the debug run on stack 1 (2 min 17 s, 6/8 before the fixes), then 2 min 32 s and 2 min 04 s on stack 2 (8/8 each); in CI
  within `main`'s 10 min 24 s. The rest of `main` locally 17 min 57 s.
- The deploy 421 s (scp 11, pull 113, up 166, bootstrap 87, Keycloak reconcile 17, healthy 16; the downtime is the up and bootstrap
  stretch, about 4.5 min).

**Actions minutes:** the PR run 286 job-minutes (16 jobs); the GHCR build 52.5 job-minutes (19 jobs); the P8/P9 push reuses the PR run.

**`pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 67`** (local time, UTC+3; before the merge):

```
Plan    Commits Started          FirstCommit      End              Merged Span
PLAN-59      14 2026-11-27 08:19 2026-11-27 08:25 2026-11-27 14:52   True 6:27
PLAN-60      15 2026-11-28 02:18 2026-11-28 02:25 2026-11-28 18:18  False 15:53
PLAN-61      10 2026-12-03 14:55 2026-12-03 15:02 2026-12-04 01:51  False 10:49
```

## 17. Readiness note

- **PLAN-62 (the parties' truth):** every separation now starts as a Draft from one factory, with `SourceKind` and its reference; a
  party's acknowledgement can trust that a terminal status in HR.Core always followed a completed journey. Payroll's party is the only
  path that ends a pay profile.
- **PLAN-63 (`Deceased`, `Rehire`, the compensation):** `death` is in every regime's catalog, checked from creation (certificate number
  and date = the effective date) and mapped to `Deceased` by `SeparationCompletedConsumer` (proved by unit tests; its execution on a
  stack is PLAN-63's proof). `StatusChangeSource.Rehire` exists for the rehire path. The cleanup migration's cancellation of a
  Completed empty-employee record (P-5's wording) is the kind of after-execution cancel PLAN-63's compensation should govern.
- **PLAN-64 (the settlement by type and regime):** the record carries `LegalRuleStatus` and the rule (`SeparationTypeRule`) has the
  regime, evidence and approval path a settlement rule can key on. The law53 copies of `AcceptanceLeaverFixture` have **no contract**
  (only law50 test contract types are seeded): a settlement scenario for law53 needs a law53 contract type first.
- **PLAN-65 (wave 1 rerun):** AC-SEP-61 is required in `main`; its fixture templates are `a-leaver` (law50) and `a-leaver-53`
  (law53, HQ 62), and `a-disciplined` (HQ 36) is the dismissal's subject with an active, priced profile — its profile is restored at
  the end of every 61h run, so later classes see it active.
- **The catalog's hooks:** `Separation:LegalCatalog:AllowPendingLegalReview` (false outside Development); binding a type to its official
  text means its article, the certified hash and `status: Certified`, with `sep061-validate.ps1` changed in the same plan.
