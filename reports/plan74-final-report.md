# PLAN-74 — final report: a real promotion — the grade from its source, eligibility from the legal pack, one effect in Payroll and in HR.Core (MOV-C)

The plan file `docs/acceptance-plans/PLAN-74-*.md` is on no branch and in no open PR: **the agent prompt
(`docs/acceptance-plans/execution/PLAN-74-AGENT-PROMPT.md`, committed in `5333e7c6`) is the specification**, as for PLAN-68..73.

PR: https://github.com/omardefdev/HRManagement/pull/80 (`release/plan-74` → `main`). Progress, stops and timings: `reports/plan74-progress.md`; the baseline: `reports/plan74-baseline.md`.

## 1. For the owner, first

**Promotions executed before this plan (0.3): none, anywhere it ran.** The demo (agency `…0001`, the only one) has **0 promotion
requests and 0 delegation requests** in any status, no execution record of either, and no line of notes from either in HR.Core (read
before the work and again just before the deploy — identical). The lab's seed makes none. **Nothing was applied, held or occupied for
an earlier request, and there is nothing for you to decide about one.**

**Open requests recorded before this plan (no grade code): none** on the demo. Had there been any, each would refuse an approval or an
execution with «طلب سابق لا يحمل درجة من الرواتب؛ يُلغى ويُسجَّل من جديد» and could be cancelled with a reason and recorded again.

**What changes for the people who use it:**
- **Nobody types a grade.** The recorder chooses the employee; the page shows the employee's grade as Payroll has it today (code,
  name, the day he entered it) and offers only the higher grades of the scale in force. The step («مرتبة») stays an optional number.
- **The approver sees, before deciding:** every eligibility check of the employee's service regime with its measure and its source
  (`docs/syr/service-regimes.json`, the field), the pay estimate (current and new base, the difference, the month it starts, any pending
  difference), and the conflicts of PLAN-72. A check that cannot be read refuses; nothing is assumed.
- **A position is held from the approval:** HR.Core takes the nearest free funded position of the target grade (the employee's unit,
  then above it) for the decision's budget year. If none is left, the request goes back to «مقدَّم» with the reason. A held position
  cannot be requisitioned or frozen.
- **The execution changes three things once:** Payroll's pay (the grade and the base, from the first open month), HR.Core's employment
  record (the grade, the step, the decision's date — no line of notes), and the establishment (the held position occupied, the one he
  held vacated). The request becomes «منفَّذ» only when Payroll has applied.
- **A promotion and a delegation can be rejected (by the approver) and cancelled (by the recorder),** each with a required reason that
  is stored and shown; a held position is released. An executed promotion, or one Payroll has already applied, is not cancelled.

**Who can be promoted on the demo today** (law50 for every open record: 24 months in the grade and a vacancy):
- **391** of the 425 active employees have 24 months in their grade **by their pay version's date**, **425 of 425 by the hire date**.
  Every demo version is a seed version (no decision applied it), so D-74-1's fallback — the hire date, said so on the page («محسوب من
  تاريخ التعيين») — is what applies to all 425.
- **No target grade has a free position:** all 75 vacant positions are under a blocking requisition (G2 5, G4 10, G5 20, G6 40), so
  **no promotion on the demo can be approved today** (it would be refused: «لا منصب ممولاً شاغراً في الدرجة المستهدفة ضمن وحدة
  الموظف أو ما فوقها»). A position freed by cancelling a requisition, or a new funded position, makes one possible.

**The rules as built — for you to confirm:**
- **«Higher»** is decided by Payroll's scale: a target grade is higher when its scale value is above the current grade's, in the
  scale in force (the demo's `G1` is the highest). The old numbers are not used.
- **A promotion always changes the grade.** The employee's own grade is refused at the creation: «الترفيع ينقل إلى درجة أعلى؛ زيادة
  ضمن الدرجة نفسها تُطلب بطلب تغيير راتب يدوي يعتمده شخص ثانٍ» — the raise inside a grade is PAY-E's (wave 2B); until then the
  manual request by two people (PLAN-53) is the path.
- **The base never falls:** the new base is the larger of the current base and the target grade's scale value, inside the grade's
  bounds (PLAN-73's rule, D-MOV-5).
- **The time in the grade is measured on the decision's date** (the promotion's effective date), in whole months, from the day the
  employee entered his grade by an applied decision — otherwise from his hire date, with the notice.

## 2. Summary per phase

| Phase | What | Finished (UTC) |
|---|---|---|
| P0 | Keep-awake, preconditions, PLAN-73's merge note, the prompt committed; baseline: **the empty promotion reproduced on PostgreSQL**, the demo's and the lab's data, how grades and free positions are known, PLAN-73's service, the sagas | 2026-12-16 09:46 |
| P1 | The grade from Payroll (`grade-standing`), the request's grade codes, the creation form, the refusals | 10:16 |
| P2 | Eligibility from the regime (tenure on the decision's date, the vacancy, the fallback, the hook); «free» defined once; the hold in HR.Core | 11:13 |
| P3 | The saga with Payroll as its party, Payroll's promotion through PLAN-73's service, HR.Core's structured record, the delegation's record and end event | 12:03 |
| P4 | Reject and cancel for both, with reasons; the states closed everywhere (after a 5 h 57 min stop) | 18:25 |
| P5 | AC-MOV-74a..g, the older tests adapted, the server's read-only checks, the documents (after a 2 h 10 min power-off) | 21:29 |
| P6 | 16 images + the migrator, the independent review and its fixes, four production-like stacks (main twice, cycle, settlement), validators | 2026-12-17 01:00 |
| P7 | The release branch, the local CI steps (three times: a gitleaks finding forced a history rewrite before the push, then a flaky window in this plan's flow test), pre-push, push, PR #80; its first run red on AC-MOV-74g (a test race), fixed; its second run green, 20/20 | 2026-12-17 09:37 |
| P8 | The demo: the numbers again (as P0), the backup `02397658`, the picture; **the GHCR build blocked by `restic`'s CVEs in the backup image — not deployed** (the owner's choice, §16) | 2026-12-17 08:20 |
| P9 | This report and the documents; the merge; `main`'s runs (in the merge note) | see the merge note |

## 3. Commits

| Commit | What |
|---|---|
| `8af75389` | PLAN-73's merge note (cherry-picked, P-1) |
| `5333e7c6` | The PLAN-74 prompt (the specification) |
| `83d827b2` | P0 — the baseline, the reproduction |
| `e37c1433` | P1 — the grade from Payroll |
| `c772ddd8` | P2 — the eligibility and the hold |
| `415ed983` | P3 — the saga, Payroll, HR.Core |
| `1a61227b` | P4 — reject and cancel |
| `ead8fc72` | P5 — AC-MOV-74, the older tests, the server checks, the documents |
| `aafc64e7` | The independent review's fixes (H1, M1, M3, L1, L2, L3; AC-MOV-72e) |
| `c44d646c` | The review fixes in the documents |
| `6501edfb` | P6 — the stacks' fixes in the acceptance classes; the CI limit's note |
| `651ad209` | `release/plan-74` ← the feature branch (`--no-ff`) |
| `44eb0ce2` | The PR's description |
| `48692bfe` | The promotion flow's regression test waits up to 240 s for the decision's messages (once over 90 s in the full Testcontainers step under load) |
| `469f1adf` | AC-MOV-74g's two approvals from two approvers in their own sessions (PR #80's first run: one session's two pages raced on its antiforgery cookie) |
| (the next commit) | This report; the green run named in the gap study, the verification and the cards; the demo's pending deploy in the runbook |

The hashes are those after the history rewrite of P7 (one line of the progress file, §4); nothing had been pushed.

## 4. Decisions applied and deviations

Every item of «Where this prompt departs from the plan's text», as built:
- **No plan file** → this prompt is the specification (P-1); recorded at the top.
- **Payroll applies from a saga's party step, not from the final event** → `PromotionStateMachine`, Payroll its only party;
  `IPromotionExecuted` (v2) informs and applies nothing; `Mov073SingleApplyArchitectureTests` extended to the promotion (§9, §10).
- **Grades by code, not by `PayGradeId`** → `FromGradeCode`/`ToGradeCode` on the request; Payroll resolves the grade in force (§6).
- **«Higher» by Payroll's scale value** (§6).
- **A promotion changes the grade**; the own grade refused at the creation with the manual-request text (§6).
- **Eligibility on the decision's date** (§7).
- **The hold through the outbox**, confirmed or refused by HR.Core (§8).
- **The execution frees the old position** (§8).
- **One definition of «free»** for recruitment, reinstatement, promotion and the freeze (§8).
- **No `HR.Movements.Application`**: rules in `HR.Movements.Domain/Services/`, callers in `HR.Movements.Infrastructure/Services/`.
- **No new realm scope**: the reconcile reports none (§16).
- **`DelegationRequestStatus` gains Rejected/Cancelled; `IDelegationEnded`** closes HR.Core's record (§11, §12).
- **An executed promotion is not cancelled**; the saga's own cancellation compensates Payroll (§9, §12).
- **Old open requests** refuse decisions and can be cancelled (none exist, §1).
- **The backup by the service** (§16). **No evidence committed** (§13, §16). **Local runs cover what this plan touches**, the full
  suite in CI (§15). **Push and merge by the agent** (§15).

Deviations found while working (none defers part of the plan):
- **AC-MOV-74e changes the grade by a second promotion executed through the product**, not by a manual change by two people: on the
  production-like main stack AC-IAM-53a may leave the current month frozen (its registry entry), which refuses a manual change of this
  month, and a later month's change is only scheduled, not in force. The refusal under test is the same («تغيّرت درجة الموظف منذ تقديم
  الطلب») at the approval and at the execution.
- **AC-MOV-74 is 74a..g** (seven scenarios; the commit message names a..f as the prompt does): g is the last position held once by two
  approvals at once, and the own grade refused at the creation.
- **The full Testcontainers step ran once, in P7's local CI steps on the release head** (CI's filter, Release), not also in P6 — as
  PLAN-73 decided.
- **Two test fixes after the stacks** (no product change): the flow test's message window (90 → 240 s: the saga's five hops beside every
  other collection of the Testcontainers step once took longer; the same assertions) and AC-MOV-74g's second approver (its two approvals
  «at once» had shared one browser session, and its antiforgery cookie, in PR #80's first run).
- **The demo was not deployed** (§16): the release build's Trivy gate fails on `restic` in the backup image (8 HIGH, Go standard library
  and `golang.org/x/net`), and restic has no fixed release; the way out is the owner's.
- **The history of the unpushed branch was rewritten once** (P7): gitleaks read the demo's host-key fingerprint quoted in P0's progress
  line as a generic key; allowlisting is refused, so the phrase was replaced in the 13 unpushed commits (that line only) and the local
  CI steps ran again on the new head.

## 5. The baseline

`reports/plan74-baseline.md`. In short:
- **The reproduction** (`Mov074PromotionFlowPostgresTests`, three services on their own databases as their application roles, their
  real consumers, one RabbitMQ): an approved promotion executed by the controller itself left **Payroll at 400,000 in G-LOW (1 version,
  0 requests), the target position vacant, the old one occupied, HR.Core with a line of notes and no grade** — red for the reason on
  `e383b5c6`. It is now the regression, green with **450,000 · 1 active · 2 versions · 1 request · 0 adjustments in G-UP, the target
  occupied, the old position vacant, the grade on HR.Core's record, no note**.
- **The data:** §1 (the demo); the lab seeds no promotion or delegation.
- **0.4:** the old numbers cannot be tied to grade codes (no mapping invented); none exists on the demo.
- **How a grade and a free position were known:** Payroll's dated scale is the source; HR.Core's positions carry the same codes;
  «free» was written out three times in HR.Core (requisition, separation's compensation, lifecycle).
- **PLAN-73's service** fit a third kind unchanged (the unique key holds it); **the sagas** gave the secondment's shapes.

## 6. The grade from its source

- **Payroll's answer** (`GET api/internal/movement-pay-preview/grade-standing`, `PayrollMovementPreviewS2S`, HR.Movements' client
  alone): the grade in force on the later of today and the effective date — its code and name, the day the employee entered it (the
  earliest version of the unbroken run with that code; placeholders excluded), whether a decision applied it (an applied change request
  names that version), and the higher grades of the scale in force by value. Refusals: no profile or no grade; a grade outside the
  scale in force.
- **The request** carries `FromGradeCode`/`FromGradeNameAr` and `ToGradeCode`/`ToGradeNameAr`; the posted values are overwritten by
  Payroll's; the target must be one of Payroll's higher grades.
- **The refusals:** the own grade («الترفيع ينقل إلى درجة أعلى…»), not higher, no target, Payroll silent («تعذّرت قراءة درجة الموظف من
  الرواتب؛ لا يُقرَّر الترفيع بلا درجة»), the grade changed since the request («تغيّرت درجة الموظف منذ تقديم الطلب») — read again at
  the approval, the execution and Payroll's step.
- **The old rows** (no grade code): refused at a decision («طلب سابق لا يحمل درجة من الرواتب؛ يُلغى ويُسجَّل من جديد»); none on the demo.

## 7. The eligibility

- `PromotionEligibilityService` runs every check of the employee's regime and returns all outcomes (passed, failed, unreadable), each
  with its measure and source (`docs/syr/service-regimes.json` and the field); a regime without rules refuses on its own.
- **Time in the grade** (`TenureInGradeCheck`): whole months from the day entered to the decision's date; a month-end reaches a shorter
  month's last day. Cases proved (`Mov074EligibilityTests`): 2024-12-16 → 2026-12-16 is 24 months and passes; 2024-12-17 → 2026-12-16 is
  23 and refuses with «مدة الإشغال في الدرجة 23 شهراً، وأقل من 24 شهراً التي يطلبها نظام الخدمة law50», its measure and its source;
  29 Feb 2024 → 28 Feb 2026 is 24, → 27 Feb 2026 is 23; 31 Mar 2023 → 28 Feb 2025 is 23. The day entered unreliable → the hire date with
  «محسوب من تاريخ التعيين»; Payroll or HR.Core silent → «تعذّر حساب مدة الإشغال…» (refused, never a pass).
- **The vacancy** (`VacancyCheck`, where `requires_vacancy`): HR.Core's answer (`api/internal/employees/{id}/promotion-vacancy`,
  `HrCoreMovementEligibilityS2S`) — a free position of the target grade in the employee's unit or above, in the budget year of the
  decision's date; the position held for the same request counts while it is still vacant and unoccupied.
- **The hook** (`IPromotionEligibilityCheck`) for PLAN-76; **the evaluation's switch** `Promotion:RequireEvaluation` (off; on before a
  source is linked: «شرط التقييم مفعَّل ولا مصدر تقييم مربوط بعد»).

## 8. The position

- **One definition of «free»** (`FundedPositionAvailability.IsFree`, `FreePositions.Query`): `Vacant`, no occupant, no blocking
  requisition, no promotion's active hold, the budget year when named. Readers: the requisition's form and picker, the separation's
  compensation (reinstatement), the promotion's vacancy and hold.
- **The hold** (`PromotionPositionHolds`, `MOV074_PositionHolds`, ENABLE+FORCE row security): `IHoldPromotionPosition` staged with the
  approval through the outbox; HR.Core takes the nearest free position under the position's row lock (`FOR UPDATE`, also taken by a
  requisition's save), two unique indexes (one hold per request; one held row per position). Answers `IPromotionPositionHeld` or
  `IPromotionPositionHoldRefused` (the request back to «مقدَّم», its estimate cleared). A release (`IReleasePromotionPosition`) by a
  rejection or a cancellation; a release before its hold leaves a row that refuses a late hold.
- **The occupancy:** on `IPromotionExecuted` v2 HR.Core occupies the held position and vacates the one the employee held, with the
  establishment's version lines, in one save; an older promotion's late event changes nothing and releases its hold.
- **Races proved on PostgreSQL** (`hr_core_app`): two holds of the last position at once (one wins); a requisition and a hold of the
  same position, both orders; a release before the hold; the freeze of a held position refused; a held position frozen under its hold
  no longer answers as the vacancy. On the stack: AC-MOV-74g (two approvals at once, one hold).

## 9. The execution

- **The saga** (`PromotionStateMachine`, `PromotionSagaStates`): correlated by the execution attempt (`ExecutionId`; the first attempt is
  the request's id, a later one is new); states AwaitingParties → Completed, or AwaitingIntervention on a fault or the timeout (30 min),
  Compensating → Cancelled on the intervention's cancel. Its start reads the request and sends nothing unless it is the request's
  current attempt of an approved request (a lost or stale start ends cancelled).
- **Completed** publishes `IPromotionExecuted` v2 with the deterministic message id of PLAN-40 and its ledger row in the saga's own save;
  HR.Movements marks the request executed through the guard.
- **What blocks a new execution or a cancellation:** a staged start (15 min grace), a running saga, a completed one (Payroll applied;
  «طبّق نظام الرواتب أثر هذا الترفيع…»). A cancelled attempt does not.
- **The compensation** goes to Payroll whenever its step was sent; the request stays approved with its hold and can be executed again
  by a new attempt.
- **The replay** (PLAN-40's tool) republishes a version 2 event for rows with grade codes and a version 1 for older ones.
- **The execution's last checks:** the status, no attempt blocking, the date reached, the hold confirmed, the stored estimate, the grade
  and every eligibility check again, **Payroll's estimate read again and equal to the approved one** (otherwise «تغيّر الأثر المالي لهذا
  الترفيع منذ اعتماده…»), the checklist.

## 10. Payroll's part

- `MovementPayEffectKind.Promotion` (2); one row per attempt under PLAN-73's unique index.
- `PlanPromotionAsync`: the grade still the request's, the target higher by value in the scale in force at the new version's start,
  then PLAN-73's rules: **the base** = max(current, the target's value), inside its bounds; **the date** = the decision's date if it is a
  1st, else the next 1st, skipping every month settled for the employee; **the pending difference** for the days in between, reported
  («الفروق الرجعية المعلّقة») and not paid (PAY-H). Worked cases on the stacks: 74a (an open month: the base raised to the target's scale
  value from the decision's month), 74b (a settled month: the version from the first open month, the pending difference in the report, a redelivery
  changes nothing).
- **The estimate** (`/promotion`) stored with the approval; `ApplyPromotionAsync` applies only if its own result equals it; source
  «ترفيع», reference `PromotionRequest:{id}`; `IMovementPayEffectApplied` feeds HR.Movements' read model.
- **The compensation** (`CompensatePromotionAsync`): one reverse change, once; nothing applied → recorded so a late step applies nothing;
  a later change → refused by name (never overwritten).
- **The architecture test** (`Mov073SingleApplyArchitectureTests`) names the promotion's party consumer as the only path, and plants a
  second path to prove it fails.

## 11. HR.Core's record

- `EmploymentRecord.PayGradeCode`, `GradeStep`, `GradeEffectiveFrom`, `GradePromotionRequestId` (`MOV074_EmploymentGrade`); the
  employee's page shows «الدرجة (بحسب آخر ترفيع)» and nothing for an employee never promoted.
- `PromotionExecutedConsumer` (v2: the record, the occupancy; idempotent by the inbox and the record's state; v1 writes nothing and is
  counted `hrcore_movement_legacy_message_total`).
- **The delegation:** `DelegationRecords` (one per request; Active, Ended, Cancelled) written by `DelegationExecutedConsumer`, closed by
  `IDelegationEnded` (on Close, and on the cancellation of an active one); an end that arrives first leaves the record closed.

## 12. Reject and cancel

- **States** added at the end: promotion Rejected 4; delegation Rejected 4, Cancelled 5 — closed for PLAN-72's conflict rules, its
  constraints and its report (tests read each).
- **Reject** (the approver: `HrManagementApprove`, PLAN-50's acting rules — never the creator, never the subject; a pending request);
  **Cancel** (the recorder: `HrMovementsWrite`; a promotion pending or approved with no attempt blocking; a delegation pending, approved
  or active). Each needs a reason (server-checked, ≤ 500), stored with who and when, shown on the page; through the guard.
- **What each releases:** a promotion's hold (`IReleasePromotionPosition`); an active delegation's record (`IDelegationEnded`
  «Cancelled»). The gateway lets the approver reach Reject; Cancel stays the recorder's.

## 13. AC-MOV-74a..g

Each scenario makes its own employees by the hire path (a contract and a pay profile from a start 25 months back, or 12 for the
too-short case) and its own positions through the establishment's flow (central-a's form, submitted, approved in two steps); its target
grades are grades with no free position in the employee's unit chain, so only positions it made are ever held; any it leaves free is
frozen at its end (so a second run on the same stack still finds its targets).
- **74a** an eligible promotion: the checks and the estimate before the approval, the position held, one version in Payroll (source
  «ترفيع»), HR.Core's grade, the target occupied and the old position vacant, no note.
- **74b** dated in a settled month: the version from the first open month, the pending difference reported, a redelivery of the party
  command changes nothing.
- **74c** too little time in the grade, no free position, and both at once: every reason with its source; the hire-date notice.
- **74d** a rejection and a cancellation with their reasons; the cancellation frees the held position, which a third request holds.
- **74e** a grade changed since the request refuses the approval and the execution; nothing applied.
- **74f** a delegation cancelled with a reason; an active one's cancellation closes HR.Core's record.
- **74g** the own grade refused at the creation; two approvals at once for the last position hold it once.

Locally: 7/7 twice on one fresh production-like stack (3 min 13 s, 2 min 26 s). In CI: **a..g = Pass in PR #80's green run
[ci 50009498515](https://github.com/omardefdev/HRManagement/actions/runs/50009498515)** (the main group 137/137); `main`'s full run: in the merge note. Evidence of record: the
folder `AC-MOV-74` of those runs' artifacts (nothing committed).

## 14. Older tests, seeds and checks adapted

| Test | Proved before | Proves now |
|---|---|---|
| AC-MSG-40a | an approved promotion (inserted) executed, one outbox row, one note in HR.Core | a promotion recorded, approved and executed through the product: the attempt, one ledger row, one receipt in HR.Core, HR.Core's structured record (no note), a redelivery skipped |
| AC-MSG-40g | a lost event replayed once | the same; a version 1 replay is received by HR.Core and writes nothing |
| AC-MOV-72e | a pending promotion beside an approved secondment, and a cross-regime transfer refused by it | the same, with an eligible employee and a held position (the promotion approved beside the secondment) |
| AC-IAM-50a | the approver reaches a promotion's approval | the same with the new form; an approved promotion cancelled at its end |
| AC-INT-37e | the creation form through the gateway | the new form (the grade from Payroll) |
| Iam052 HTTP | the delegate's scope (403/200) | unchanged in meaning (legacy rows) |
| Msg040MovementsPublishOrder | execute publishes then saves; executed | the saga's start then one save; the request stays approved; the estimate read again |
| ServiceRegime / Mov072 / Iam050 pinned counts | the numbers' validation; the policies' counts | the decision reference only; counts 41→45, 16→18 with the new actions |

## 15. Results

- Unit 8,457/8,457 (Release, local CI); architecture 447/447; integration in memory 735 (+4 skipped); **Testcontainers 449 (+1
  skipped), 22 min 47 s**; the plan's filters (P-12) green at every phase.
- Production-like stack 2 (fresh): the journey 1/1; AC-SEP-60 8/8 before and after; **AC-MOV-74 7/7 twice**; AC-MSG-40 8/8; AC-MOV-72
  6/6; AC-MOV-73 6/6; AC-IAM-50 5/5; AC-IAM-53 5/5; AC-06 1/1; AC-INT-37 8/8. Cycle stack: **AC-PAY-59 1/1**. Settlement stack:
  **AC-SEP-64 9/9**.
- **PR #80:** first run [ci 49979474886](https://github.com/omardefdev/HRManagement/actions/runs/49979474886) — 17 pass, 3 red from one
  failure, AC-MOV-74g (its two approvals «at once» shared one browser session: the first page answered 400; fixed in `469f1adf`); the
  second run **[ci 50009498515](https://github.com/omardefdev/HRManagement/actions/runs/50009498515) — green, 20/20** (CI 36m56s,
  CodeQL 15m44s, Acceptance images 21m36s, E2E 19m08s, lab-main 23m14s, lab-rest 16m04s, leastpriv 9m28s, meta 19m05s, **prodlike
  49m53s — main group 137/137 with AC-MOV-74a..g**, prodlike-cycle 19m14s, prodlike-final 48m03s, prodlike-identity 24m09s,
  prodlike-policy 11m57s, prodlike-restore 17m28s, prodlike-settlement 15m26s, prodlike-v1 19m50s, Gitleaks, the reuse check, the
  dedupe job). `main`'s full run: in the merge note.

## 16. The server

**Not deployed — the demo still runs `1b56b51a4c4b`, unchanged.** Before the deploy, as P8 asks:
- SSH as `hrm`, the host's key as the prompt names it; the running tag on `origin/main`; the demo's disk 25 GB free.
- The demo's numbers read again with P0's queries just before (01:09Z): **identical to P0's** in the three databases — no promotion, no
  delegation, no free position in any grade; the list for the owner is empty.
- **The backup by the service:** run `20261217T045552Z` ok, **snapshot `02397658` (verified)**, 18 databases, 16 volumes; off-site not
  configured (D-OPS-5); `verify-backup-catalog.sh` OK.
- The picture's baseline (before deploying `44eb0ce22a4e`): running `1b56b51a4c4b`, 40 values, 513 tables.

**The release build failed at its image scan, twice** (deploy.yml run `49979495206`, and the rerun of its failed job): every service image
was built and passed; **`hr-backup` stops at Trivy (HIGH/CRITICAL, exit code 1): 8 HIGH in `usr/local/bin/restic`** — Go's standard
library and `golang.org/x/net` (CVE-2026-97044 and the CVE-2026-9704x/9705x group; fixed in Go 1.26.12/1.27.5 and x/net 0.64.0). The
backup image takes restic from the pinned official `restic/restic:0.20.0` (OPS-070), and 0.20.0 (2026-11-19) is restic's latest release.
Nothing of this plan touches that image; the same gate blocks `main`'s next release build.

**The owner's choice** (the plan's server checks, the picture's comparison and the smoke follow the deploy):
1. Rebuild restic 0.20.0 from source in `docker/backup/Dockerfile` with a pinned, patched Go toolchain and `golang.org/x/net` 0.64.0 — a
   change to OPS-070's backup image, proved by its restore drill (`prodlike-restore`), as its own small PR; then deploy this release.
2. Wait for restic's next release, re-pin, then deploy.
3. A dated Trivy exception for these CVEs (an allowlist entry this plan may not add).

Not taken: the documented emergency build on the server (`build-on-host`), which skips the image scan.

**The rollback note** (for when it is deployed) is in `docs/OPS_VPS_SINGLE_HOST.md`: under the older images a promotion executes the old
way (a note, no pay, no position); a hold made under the new images is never turned into an occupancy; a row in a new state reads as a
number — so no promotion or delegation is decided after a rollback until the forward deploy.

## 17. Product defects found

- **Found and fixed here** (the independent review): a cancel or a second execution between Payroll's apply and the final event (H1); a
  lost saga start that blocked a request for ever (M3); the freeze of a held position (M1); a stale estimate that looped at Payroll (L1);
  an older promotion's late event overwriting a newer grade (L2); a delegation's end arriving before its record (L3).
- **Seen, not this plan's** (recorded for the owner): hr-core-web's `/metrics` exports few meters recorded off the request path (2
  MassTransit series where payroll-web has 845; this plan's `hrcore_movement_legacy_message_total` is counted and logged but not
  exported); after the stacks' tests, `acceptance-verify.ps1` finds 29 audit rows of the recruitment path with an empty tenant
  (assessment criteria versions, a conflict-of-interest declaration) and one ID card of AC-INT-37 for an employee HR.Core does not have;
  no saga (transfer, secondment, promotion) has a timeout while compensating (L4: a shared design limit).
- **For the plans after:**
  - **PLAN-76** (discipline): the eligibility's hook takes its check (a penalty in force refuses, with its source); the evaluation's
    switch waits for an evaluation source.
  - **PAY-E:** the raise inside a grade (the step) and the promotion's bonus code; today the step is a recorded number only.
  - **PAY-H:** the pending differences of promotions join the transfers' in «الفروق الرجعية المعلّقة», unpaid.
  - **MOV-D:** HR.Core's dates (the employment record keeps the decision's date; no new record is opened for a promotion).
  - **MOV-E:** the other parties and the temporary movements' ends (only the delegation's end is closed here).
  - **MOV-G:** the decision's document and each value's legal source.
  - **PLAN-82:** employees without a grade (none on the demo) are refused by name.

## 18. Timing

- **Total wall-clock:** Started 2026-12-16 09:22:07Z → the PR green 2026-12-17 09:37Z: **24 h 15 min** (the merge: in the merge note).
- **Stops, 11 h 07 min in all:** 12:17 → 18:14Z (5 h 57 min, the session stopped with «Something went wrong» after P3, until the owner's
  message); 19:16 → 21:27Z (2 h 10 min, the notebook powered off during P5's build, until «اكمل»); 2026-12-17 05:05 → 08:05Z (3 h 00 min,
  the network dropped and the session failed; the notebook slept at 06:40Z and powered off at 06:43Z, until the owner's message).
- **Active time:** about 13 h 08 min, of which waiting for this machine's work (builds, stacks, the three local CI runs) is about 5 h and
  for GitHub (the PR's two runs, the GHCR build) about 1 h 45 min; the rest is writing, reading and fixing.
- **Measured:** the reproduction ~1 h 05 min (P0); the 16 images ~45 min with the NuGet-mount retry and one restart at a clean label,
  the migrator 24 min; stacks to ready 15 min 36 s, 15 min 40 s, 15 min 50 s (one failed start at load 49), 15 min 30 s; AC-MOV-74 3 min
  13 s and 2 min 26 s, the related chain 21 min, AC-PAY-59 6 min 41 s, AC-SEP-64 4 min 12 s; the local CI steps 70, 70 and 71 min (the
  Testcontainers step 22 min 47 s, 24 min 43 s, 22 min 35 s); the pre-push check 2 min; the backup 33 s; the GHCR build 15 min (failed at
  the scan) and its rerun.
- **Actions minutes:** PR run 1 394.4, PR run 2 369.4, the GHCR build (two attempts) 109.8 — about **874 job-minutes** before the
  documents' run and `main`'s run (in the merge note).
- **`scripts/plan-timing.ps1 -From 25 -To 74`:** in the merge note (it reads the merge commit).

## 19. Readiness for PLAN-75 and PLAN-76

They can rely on: the eligibility's hook (`IPromotionEligibilityCheck`, every outcome shown with its source); `MovementConflictGuard`
for any state change of a movement (the employee's lock, the re-read, the outbox in the same transaction); the reject and cancel
pattern (required reason, who and when, closed states for the conflict rules); HR.Core's structured records (the grade, the
delegation) instead of notes; the saga's attempt pattern when a decision must reach Payroll once. They must add: the penalty's own
record and its effect on eligibility (a check through the hook), its notice and appeal, and — for a penalty that touches pay — a party
step through `MovementPayEffectService`'s pattern, never a final event.
