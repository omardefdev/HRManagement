# PLAN-61 — final report: one catalog of separation types per regime, and one entry to ending a service (SEP-B)

Branch `feature/plan-61-sep-legal-types-single-entry`, released as `release/plan-61`. Prompt:
[PLAN-61-AGENT-PROMPT.md](../docs/acceptance-plans/execution/PLAN-61-AGENT-PROMPT.md); plan:
[PLAN-61-sep-legal-types-single-entry.md](../docs/acceptance-plans/PLAN-61-sep-legal-types-single-entry.md); progress record:
[plan61-progress.md](plan61-progress.md); baseline: [plan61-baseline.md](plan61-baseline.md).

> Drafted in P6, completed in P9. PR: (P7).

## 1. Summary per phase

| Phase | What it did | Finished (UTC) |
|-------|-------------|----------------|
| P0 | Preconditions (no other session, `origin/main` `e569ce0a` with PLAN-60, FIX-CAREERS-REF and DEMO-PAY, SSH host key unchanged, the demo on `b48068776b84`); the baseline: the pack's rules, every path that set a terminal status, the inbound sources, the empty-employee records (none) and the dismissal markers (none), on the stack and the demo | 12:31:00 |
| P1 | The v2 catalog (`docs/syr/service-regimes.json`), its reader with the v1 fallback, `SeparationType.Death`, `SeparationTypeCatalog` (creation with the notice, submission with the evidence, execution), the record's source and evidence fields, the two SEP061 migrations under forced row security, the routing, `AllowedTypes`, the screens | 13:15:46 |
| P2 | `StatusChangeSource` on every `TryChangeStatus`; only `SeparationCompletedConsumer` sets a terminal status; the edit page and the correction refuse one; HR.Health's events set none | 13:31:57 |
| P3 | Every inbound source opens one Draft (dismissal, committee retirement, resignation, judgment) with its source and the source index; permanent refusals counted, others retried; Payroll stops deactivating on discipline, lists what it deactivated, the approver restores case by case; a case's close publishes nothing | 14:01:02 |
| P4 | AC-SEP-61a..h with `a-leaver-53` and `a-disciplined`; the older classes on the catalog; CI placement; `sep061-validate.ps1` and `sep061-disciplinary-profiles.ps1` | 14:22:55 |
| P5 | Images and stacks; two product defects and five test defects found before the first stack; the independent review (ten findings, nine applied); AC-SEP-61 twice on one stack, `main` after it, the isolated classes, s2s42, leastpriv, the script's own defect found on the stack, the Testcontainers step | 17:31:12 |
| P6 | The documents and the four gap-study status lines; `main` checked | (P6) |
| P7 | Local gates, `release/plan-61`, the PR | (P7) |
| P8 | The demo server on this release | (P8) |
| P9 | This report, the merge, the merge note | (P9) |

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
| (P6) | docs(sep061): the lifecycle's one terminal source, the inbound paths, discipline without payroll effects, the catalog; G-SEP-02, G-SEP-10, G-ER-02 and G-ER-03's status |

## 3. Decisions applied and deviations

Each item of the prompt's «Where this prompt departs», with its outcome:

- **Inbound refusals (P-7):** permanent ones (no employee, an unknown one, one whose service ended) are logged and counted in
  `separation_inbound_rejected{source,reason}`, never retried; the others (HR.Core silent, a legal hold, no classified regime, a type the
  regime refuses) throw and are retried. Proved by `Sep061InboundMappingTests` and AC-SEP-61g (the counter rises by one for an empty
  judgment, no record).
- **The empty-employee cleanup (P-5):** `SEP061_CancelEmptyEmployeeSeparations` cancels such records and their open transactions; proved
  as a `NOSUPERUSER NOBYPASSRLS` migrator by `Sep061MigrationPostgreSqlTests`; it matched nothing on the stacks (86 records, none empty)
  and (P8) on the demo.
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
- **The demo** gets the read and refusal checks, one Resignation drafted and cancelled, the deactivations listed (P8).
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
- **Listed:** on the stacks, AC-SEP-61h's legacy profile only (restored by the test); on the demo (P8).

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

**The PR run (P7):** (the evidence of record: the `AC-SEP-61` folder of its `prodlike` artifact.)

## 13. The server

(P8.)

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

## 16. Timing

(P9.)

## 17. Readiness note

(P9.)
