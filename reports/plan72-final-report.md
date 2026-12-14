# PLAN-72 — final report: a correct conflict gate for employee movements (MOV-A, the rest)

**The plan file `docs/acceptance-plans/PLAN-72-mov-movement-conflict-gate.md` is not in the repository** (no branch, remote or open
PR held it): the agent prompt `docs/acceptance-plans/execution/PLAN-72-AGENT-PROMPT.md` is the specification of record.

## 1. For the owner, first

- **Nothing waits on you to merge or deploy** (your standing instruction: the agent merges after green checks).
- **The requests the old gate was holding** (scripts/mov072-blocked-report.ps1, read as hrm_backup): **2 held** on the demo (agency 0001, read before and after the deploy, identical): **1 freed by the new rules** — loan `5C2A1DEC` (employee a471b063…), approved and never activated, for 2026-09-24 → 2026-11-25: nothing conflicts with it now, but its period has passed, so activating it, re-dating it or cancelling it is its owners' call; **1 still in conflict** — transfer `13CA6A33` (employee 0be8043f…), approved and not executed, effective 2026-06-23, which meets the employee's **active secondment `A3792CE4`** (TransferMeetsTemporary: the transfer would stay open inside it): close the secondment first, or cancel the transfer — a decision for its owners. **None was re-executed, approved, cancelled or changed by this plan.** (On the local seed, 4 held: 2 free, 2 in conflict, the same rule.)
- **Temporary movements past their end date that nobody closed:** **10** on the demo — 6 secondments (`0ADED16E`, `1D5958BC`, `2AAA289A`, `C707ACDB`, `D2ACD582` Active; `3A09425D` Approved) and 4 loans (`1B474CBB`, `7ADBFAE8` Active; `5C2A1DEC`, `6B8C27E2` Approved), their last days between 2026-08-22 and 2026-12-04. Closing them is MOV-E's (who closes, and when); this plan
  changes none of them.
- **Two consequences of D-72-2 for you to confirm** (both as the decisions read, recorded here so they are seen):
  1. A transfer dated before an approved later secondment (or loan, delegation) cannot be approved while the transfer would stay open
     into it: «for as long as the transfer is open after it». One of the two is cancelled, or the transfer executed first.
  2. An expired temporary movement that nobody closed blocks only a backdated request whose period reaches back into its own; it never
     blocks a movement that starts after its end (the exclusion constraint refuses the same overlap).
- **The demo's posture is still yours (D-69-4):** of the 129 server checks, 121 passed and 6 were skipped for data or off-site as
  before; the 2 that fail are AC-OPS-69's app roles («demo», expected «least-privilege») and readiness (10,095 + 428 gateway audit rows
  with an empty agency) — unchanged since PLAN-70, and the switch is yours.
- **Promotions have no cancel or reject action** (pre-existing; G-MOV-05/PLAN-74): a promotion recorded by mistake cannot be withdrawn
  from the pages; with this plan a pending promotion also stops a cross-regime transfer of the same employee.

## 2. Summary per phase

| Phase | What it did | Commit |
|---|---|---|
| P0 | Timing, keep-awake, preconditions; the baseline (`reports/plan72-baseline.md`): the old gate reproduced by a test (red on the old rule), the demo's and the seed's movements, every place a state changes, where each fact lives, whether an exclusion constraint fits, who moves employees in the tests | a9e0bffd |
| P1 | `MovementConflictRules`: `OpenMovement`, `IsOpen`, `FindConflicts` — the whole table as tests; the old gate removed | 160370c4 |
| P2 | `IMovementLedgerQuery`, `MovementConflictGuard` on every transition and both saga consumers, migration MOV072 (index + three exclusion constraints, `btree_gist` by the bootstrap), the architecture test, PostgreSQL tests as the application role | a85db8c0 |
| P3.1 | The eligibility from its owners: HR.Core `movement-eligibility`, HR.Contracts `open-separation` (new scope and audience), the client (5 s, no cache, every failure refuses), the wiring | 0c7cbc8c |
| P3.2 | The panel on the five details pages, the scope rule for a linked movement, every refusal in Arabic | 69497eee |
| P4 | The report of held requests; AC-MOV-72a..f, the outage class, the server checks; AC-06, AC-IAM-50 (and its server check), AC-MSG-40 adapted; ci-scope, ownership; the documents | 14bd654f, 802778b8 |
| P5 | The independent review's seven fixes; images; the production-like stack in P-10's order; the Testcontainers step | afa32f49, 581c5e39 |
| P6 | Local gates, the release branch, the PR | 9aa0aade (release/plan-72 = main 4bae4d9f + the branch `--no-ff` 924fb9ce + the PR's description) |
| P7 | The demo: backup, GHCR build, deploy, server checks, picture, smoke | — (nothing committed from the server) |
| P8 | Merge, main's full run, this report | this report's commit; the merge and main's run in the merge note |

## 3. Commits

On `release/plan-72` (merged `--no-ff` from `feature/plan-72-mov-conflict-gate` into main 4bae4d9f as 924fb9ce):

| Commit | What |
|---|---|
| 350c2cd8 | PLAN-71's merge note (cherry-picked from the local `docs/plan-71-merge-note`, as the plans before carried theirs) |
| 30055d22 | the agent prompt, the specification of record |
| a9e0bffd | P0 — the baseline and the old gate's reproduction |
| 160370c4 | P1 — the definition and the table |
| a85db8c0 | P2 — the guard, the lock, the constraints, the architecture test |
| 0c7cbc8c | P3.1 — the eligibility from its owners |
| 69497eee | P3.2 — the panel and the scope rule |
| 14bd654f | P4 — AC-MOV-72a..f, the outage class, the report, the adapted classes, the documents |
| 802778b8 | P4 — the reference check's fixes |
| afa32f49 | P5 — the independent review's seven fixes |
| 581c5e39 | P5 — the stack's results; the wiring matrix's scope-count pin 9 → 10 (Ops039, AC-OPS-39a) |
| 9aa0aade | P6 — the PR's description |
| (this commit) | P8 — this report and the documents with the measured values |

## 4. Decisions applied and deviations

| Item of «Where this prompt departs» | Outcome |
|---|---|
| The plan file may be absent | Absent everywhere; the prompt is the specification (committed from the session's text). |
| The old gate reproduced by a test, not on a baseline stack | `Mov072ConflictRulesTests.An_executed_transfer_does_not_block_a_second_transfer_of_the_same_employee`: red on the old rule («conflict»), green on the new; kept as the table's first case. |
| The gate does not live in the controllers | One guard (`MovementConflictGuard.ExecuteAtomicAsync`) for every opening and closing change: the five controllers' approvals, executions, activations, cancellations, rejections, closes and edits, a promotion's recording, the saga's end (`TransferExecutedConsumer`) and the compensation's revert (`TransferPartyAckConsumer`). `Mov072TransitionArchitectureTests` fails any opening state set outside it (13 sites; a planted one fails by file and line). |
| The eligibility has more than one owner | The status from HR.Core; the open separation record from HR.Contracts (HR.Core learns of a separation only at its execution). Each with its own policy for svc-hr-movements alone; a new scope `hr-contracts.lookup` and audience `api-hr-contracts`, rendered into the realm from the wiring matrix and created on the demo by the deploy's reconcile. |
| The outage scenario in its own isolated class | `AcMov72EligibilityOutageTests` in `prodLike` `isolated`. |
| Dates built from today | Every AC-MOV-72 date from the UTC today (the product's clock); 72d's resignation from today in Damascus (the separation's own rule). |
| An exclusion constraint where PostgreSQL offers one | **It fitted**: `btree_gist` (trusted) needs CREATE on the database, which only the administrator holds, so the bootstrap's step 3 creates it (`deploy/bootstrap/ensure-extensions.sql`, also the development init); the migration creates the three constraints as the migrator. An overlap between two different kinds has no table to hold a constraint: the lock and the guard are its proof (the lock proven by a mutant without it). |
| The backup before the deploy by the backup service | Done by the service before the deploy: `docker exec hrm-backup backup-now` at 18:38Z, **snapshot c954b164** verified (every file's SHA-256, `pg_restore --list` of 18 dumps, 18 databases, 16 volumes); `verify-backup-catalog.sh` OK (backup-nightly OK; off-site not configured, D-OPS-5). No manual dump. |
| No evidence committed | None committed; AC-MOV-72's evidence of record is in the runs named in §12. |
| Local runs cover what this plan touches | The plan's filters, the unit suite whole, the architecture project, the integration filters with Testcontainers, the production-like stack in P-10's order; the full suite in CI. |
| The work pushed and merged by the agent | Pushed once (release/plan-72, 18:37:10Z, the owner's token for that command); PR #78; the merge by `gh pr merge 78 --merge` after every check was green — the merge commit and main's runs in the merge note (`reports/plan72-progress.md` on `docs/plan-72-merge-note`). |

Further decisions (with reasons, in `reports/plan72-progress.md`): the guard's entry is named `ExecuteAtomicAsync` (a unit of work in PLAN-40's sense; the outbox scanner reads that name as one — no change to the scanner); the guard joins a consumer's transaction with a savepoint and never clears a context it does not own; D-72-3 maps an anonymized record as a separated one and leaves Active, Seconded and PendingActivation to the conflict table; a request's reference is the first eight characters of its id (pages showed no number); the page's digest is a hash so a page never carries the reference of a movement outside the caller's scope. **No deviation defers part of the plan.**

## 5. The baseline

See `reports/plan72-baseline.md`. In short: the old gate reproduced (above); the demo held 123 movements in one agency (transfers 10 pending, 20 approved, 10 rejected, 48 cancelled, **none executed**; secondments 4/4/8/4; loans 4/4/4/3; no delegation or promotion), **no row that a new constraint would refuse**, 2 requests held by the old gate, 10 temporary movements past their end not closed; the seed gives distinct employees per kind (no constraint broken; cross-kind pairs possible). Eighteen places change a movement's state (table in the baseline); none took a lock; the old gate ran at three execution points only. HR.Core holds the status; HR.Contracts alone holds an open separation; a running leave is HR.Core's `OnLeave` (a notice).

## 6. The rules

- **Open (D-72-1):** a transfer approved and not executed; a secondment, loan or delegation approved or active whose last day has not passed; a promotion pending or approved and not executed. Executed, cancelled, rejected, closed: not open.
- **The table (D-72-2):** two open transfers — always; two temporary movements of any kinds — when their periods overlap (a period ending on D and one starting on D + 1 do not); an open transfer and a temporary movement — when the temporary period reaches the transfer's effective date (a transfer's period has no end while it is open), in both orders; a pending promotion and a transfer whose target regime differs from its source — in both orders (`Movements:Conflicts:PromotionBlocksCrossRegimeTransfer`, true); a promotion and a temporary movement, a promotion and a same-regime transfer, two promotions — no rule (D-72-2 names none; PLAN-74 owns promotion).
- **The decision's date** is the earlier of today and the candidate's first day: an expired temporary movement nobody closed blocks only a backdated period that reaches into its own.
- **The answer** is a list: each other movement with its rule and an Arabic message naming its kind, reference, state and period.
- **Cases refused wrongly before, accepted now:** a second transfer after an executed one; a secondment or loan after an executed transfer; a transfer after a secondment that ended (period D, transfer D + 1); any movement of an employee whose earlier temporary movement was closed or cancelled.

## 7. The guard

Sequence, inside one transaction on the context's own connection through its execution strategy: `pg_advisory_xact_lock(key)` with key = the first 8 bytes of SHA-256(«mov072-employee|agency|employee») as a parameter → the decision's own step re-reads its request (tracker cleared first) and checks its state → (opening) the period, the eligibility, the open movements read by state and date in the database, the table → the change, its checklist and history lines and its outbox messages, in the order PLAN-40 kept → one save, commit. A refusal rolls everything back (an intermediate save included) and returns every reason. A unique or exclusion violation that reaches the database is answered with the conflict's message (the open movements read again), never a 500. In a consumer's transaction the guard joins it under a savepoint, undoes only its own entries on a refusal and leaves the commit to the owner. Check points: approval, execution, activation of the five kinds, a promotion's recording; closing decisions (cancel, reject, close, edit, the saga's end, a cancelled transfer's revert) take the lock and skip the check. Constraints: `UX_TransferRequests_OneOpenPerEmployee` (`Status = 1 AND NOT IsCancelled`, per agency and employee); `EX_{Secondment,LoanAssignment,Delegation}Requests_OpenPeriodPerEmployee` (`Status IN (1,2) AND NOT IsCancelled`, `daterange(Start, End, '[]') &&`).

## 8. The eligibility

- HR.Core `GET api/internal/employees/{id}/movement-eligibility` → `{employeeId, status, stopsMovement, stopReason, onLeave}`, policy `Service.HrCoreMovementEligibility` (service account, `hr-core.lookup`, `svc-hr-movements` alone).
- HR.Contracts `GET api/internal/employees/{id}/open-separation` → `{employeeId, hasOpenSeparation, separationRecordId}`, policy `Service.ContractsOpenSeparation` (service account, `hr-contracts.lookup`, `svc-hr-movements` alone); HR.Contracts accepts the audience `api-hr-contracts`.
- The client asks both in parallel at every decision and on each details page, 5 s (`Movements:Eligibility:TimeoutSeconds`), no cache. Separated (terminated, retired, resigned, deceased, merged, anonymized) → «الموظف منتهية خدمته»; suspended → «الموظف موقوف عن العمل»; an open separation record → «للموظف قيد إنهاء خدمة مفتوح»; a running leave → a notice; any failure (timeout, refusal, error, 404, an unreadable answer, another employee's answer, an unknown reason, an open circuit breaker) → «تعذّر التحقق من حالة الموظف».
- Measured time of the call: on the production-like stack, 122 calls (decisions and details pages, the outage included): min 3 ms, median 7 ms, p95 37 ms, max 735 ms (the hr-movements log line «PLAN-72: movement eligibility answered in … ms»); on the demo: 3 calls read at 19:26Z, 35, 41 and 257 ms, all allowed (the service's log restarted with AC-OPS-39f's recreation, so the later calls were not kept).

## 9. The pages

A panel «ما سيقابله القرار» on the five details pages, before the buttons, while an opening decision is possible: every conflict (its reason, the other movement's kind, reference, state and period, and a link) — or, outside the caller's scope, its reason, its kind and «خارج نطاقك» only; the employee's refusal reasons; a leave's notice; a line saying it is read before the decision and checked again. A transfer and a loan are in scope by both their units (and a delegate's principal scope); a secondment, promotion and delegation are central-only kinds. The refusal uses the same texts and the same redaction; when the page posted what it showed and the decision found something else, it begins «تغيّر الوضع منذ عرض الصفحة». The old text «يوجد حركة متزامنة نشطة لنفس الموظف» is gone. Every new text is Arabic and passes PLAN-67's guards.

## 10. AC-MOV-72a..f

Local, production-like stack 1 (2026-12-14, s1b 16:35:31–16:36:22Z, 6/6 in 46 s; evidence kept outside the repository under
`artifacts/plan72/runs/s1b/`); the PR's run and `main`'s full run: PR #78's run [ci 49362426659](https://github.com/omardefdev/HRManagement/actions/runs/49362426659) on 9aa0aade — prodLike-main 124/124 with AcMov72ConflictGateTests, the outage class 1/1 in its isolated group; the evidence of record is the folder AC-MOV-72 in that run's artifact (then in main's first full green run, named in the merge note).

| Scenario | What it proves | Result and what the evidence holds |
|---|---|---|
| 72a | **Moved again and again:** a hired employee transferred HQ→BR1 and executed (saga completed), then BR1→BR2 approved and executed (the old gate refused this), then seconded and activated | Pass — both transfers Executed, both sagas Completed, the secondment Active, 0 open transfers, his unit in HR.Core = BR2 |
| 72b | **Periods that touch do not conflict; periods that overlap do:** a secondment to D and a transfer from D+1 both approved; for a second employee a transfer inside the secondment shown on the details page before the decision, then refused | Pass — the panel showed the conflict; the refusal «النقل المفتوح يقع ضمن فترة حركة مؤقتة للموظف أو قبل نهايتها» naming «طلب الانتداب» and its reference; the transfer stays Pending, no approval line |
| 72c | **Two open transfers:** a second transfer while the first is approved and not executed | Pass — «للموظف نقل آخر معتمد لم يُنفّذ: طلب النقل <ref> (…)» with a link; Pending, no approval line; one open transfer in the database |
| 72d | **The employee's status from its owners:** a terminated seeded employee; a leaver with a resignation in Draft (an open separation record in HR.Contracts) | Pass — «الموظف منتهية خدمته» (and, for that seeded leaver whose own record is still open in HR.Contracts, «للموظف قيد إنهاء خدمة مفتوح» beside it: every reason); the leaver's transfer refused with «للموظف قيد إنهاء خدمة مفتوح»; both cancelled, the record cancelled by the fixture's clean-up |
| 72e | **The pending promotion (D-72-1):** a secondment approved beside a pending promotion, the promotion approved beside the secondment, then a law50→law53 transfer refused | Pass — «ترفيع قيد الاعتماد لا يجتمع مع نقل بين نظامي خدمة مختلفين: طلب الترفيع <ref> (معتمد…)»; the transfer Pending |
| 72f | **The race:** two approvers approve two transfers of one employee at the same moment (two sessions) | Pass — exactly one Approved, the other Pending with «للموظف نقل آخر معتمد لم يُنفّذ» naming the approved one; one open transfer, one approval line |
| Outage (`AcMov72EligibilityOutageTests`, isolated) | **A status that cannot be read refuses:** HR.Core stopped, an approval refused with «تعذّر التحقق من حالة الموظف», nothing changed; HR.Core started and the same approval passes | Pass, alone and last (s1d, 24 s); every service ready again (16:50:17Z) |

The classes that move employees passed before and after AC-MOV-72 on the same stack: journey, AC-06 (twice after), AC-IAM-50 5/5
(twice), AC-MSG-40 8/8 (after; its 7/8 before was a leftover parallel run of an earlier runner, see §12), AC-INT-37 8/8 (twice; it needs
its own journey run before it).

## 11. Older tests and fixtures adapted

| Test | Proved before | Proves now |
|---|---|---|
| `Fun003MovementsJourneyTests.Concurrent_movement_conflict_detected` | the old gate's «conflict» for an approved transfer and an active secondment | the new rule for the same pair (TransferMeetsTemporary), and that the same transfer once executed conflicts with nothing |
| `Ac06TransferAccessTests` | a transfer moves visibility; its pick avoided every employee with any movement (the old gate) | the same; the pick avoids exactly what the new gate refuses (an open transfer; a temporary movement reaching today; an open separation) — an employee with an executed transfer or a closed movement stays a candidate, so a wrong conflict is not hidden |
| `AcIam50ApproverReachDelegationTests` 50a, 50e | the approver's reach and the delegate's approval on behalf; left two approved transfers on one seeded employee every run | the same; the employee picked free of open movements by the new definition, and every transfer it approves cancelled in a `finally` |
| `AcIam50VpsChecks` | the same on the demo | the employee picked free of open movements and open separations |
| `AcMsg40AtomicPublishingTests` 40a | the promotion's execution and its event in one transaction | the same, for an active employee without an open separation (the execution now asks his owners) |
| `Iam050MovementApprovalOnBehalfTests`, `Msg040MovementsPublishOrderTests`, `SoD*` | approvals and publish order through the controllers | the same, with the product's guard and the eligibility given through its interface |
| `Ops069SeedsPostgresTests`, the seed | the seed applied once | unchanged: the seed obeys the constraints (distinct employees per kind) |

## 12. Results

| Where | Result |
|---|---|
| Unit (the plan's filters, P1–P5) | P1 233; P2 362 (Mov072 88); P3.1 Mov072Eligibility 33/33 + 467 guards; P3.2 380 + Mov072PanelScope 3/3; P5 the review's fixes 308/308 |
| Unit, whole | P4 8,322 + 1 (the policy inventory, regenerated); **the local CI on 9aa0aade: 8,329/8,329** |
| Architecture | 447/447 (interface text, org scope, write policy, internal routes, outbox ordering, the new transition scanner) |
| Integration, Testcontainers as `hr_movements_app` | Mov072ConflictPostgres 7/7 (the lock proven by a mutant without it), Mov072MigrationPostgres 2/2, Mov072EligibilityRouteHttp + Iam051 37/37, the plan's filters 96; **the full step 422 + 1 skipped, 1 failed — the scope-count pin, fixed (Ops039 10/10); then in the clone 423 + 1 skipped** |
| Integration, in-memory | 721 + 4 skipped (the clone) |
| The local CI steps (fresh clone of 9aa0aade, `run-steps.sh --all`) | **93 passed, 1 not run** (`Verify Docker builds`: CI builds the images), 64.6 min; pre-push PASS (gitleaks, actionlint, cilocal, forbidden, nonprod, signatures) |
| The production-like stack (local, P-10's order) | journey 1/1; AC-06 1/1 ×3; AC-IAM-50 5/5 ×2; AC-INT-37 8/8 ×2; AC-MSG-40 8/8 after (7/8 before: a leftover parallel run of an earlier runner); **AC-MOV-72a..f 6/6**; the outage class 1/1 alone, last; end checks clean (§10) |
| P-16's validate scripts | 22 of 22 exit 0 |
| **PR #78, ci 49362426659** (77 min) | **green: 39 checks, 2 skipped, none failing**; prodLike-main 124/124 in 791 s; isolated AC-INT-37 8/8, AC-MSG-40 8/8, AC-OPS-39 8/8, AC-OPS-69 8/8, AcMov72EligibilityOutageTests 1/1; AC-S2S-42 9/9; CI 57 min, meta 56 min, prodlike 40 min, prodlike-final 42 min |
| main after the merge | in the merge note |

## 13. The server

- **Before:** running 6f903e8c6d54; 123 movements in agency 0001 (as P0); 20 migrations in `hr_movements_db`; no index, no constraint;
  disk 38 GB free.
- **The backup by the service:** snapshot **c954b164** (18:38Z), verified; the catalog OK.
- **The picture's baseline** before the deploy (`-Baseline -DeployTag 9aa0aade1d53`): 40 values, 512 tables.
- **GHCR build** 49362496683: success, 15 min 13 s (19 jobs).
- **The deploy** `deploy.ps1 -Tag 9aa0aade1d53`: try 1 (18:53Z) stopped in the pull — GHCR reset the server's connection 16 times; nothing
  changed (22 containers on 6f903e8c6d54, healthy). Try 2 (18:55:12–19:05:42Z, **630 s**): pull 167 s, up 312 s, bootstrap 92 s, Keycloak
  reconcile 110 s with **3 changes** (the scope `hr-contracts.lookup`, its audience mapper, its link to `svc-hr-movements`), all healthy 7 s
  after; smoke 51 pass, 0 fail, 2 warn (off-site, D-OPS-5). The services were being recreated for about 8½ minutes (up, bootstrap,
  reconcile).
- **After:** `MOV072_OneOpenTransfer` applied (21 migrations); `UX_TransferRequests_OneOpenPerEmployee` and the three exclusion
  constraints present; `btree_gist` 1.7; the 123 movements unchanged.
- **The report of held requests, before and after: identical** — held 2, free now 1, still in conflict 1, expired not closed 10, two open
  transfers 0 (after: index 1, constraints 3).
- **Every server check, one at a time** (19:06:38–22:42:18Z, 3 h 36 min, then three reruns alone):

| Group | Checks | Result |
|---|---:|---|
| The picture checks (PLAN-57..60), right after the deploy | 6 | 6 passed |
| **AC-MOV-72 (this plan)** | 3 | the migration, index, constraints and no two open transfers — **Passed** (65 s); the report runs and writes nothing — **Passed** (42 s); an employee with an executed transfer gets a new request — **Skipped: the demo has no executed transfer** (0; the check stops before writing) |
| AC-LVA-71 | 3 | 3 passed |
| AC-INT-37 server tests | 3 | 3 passed |
| AC-IAM-50..53 | 16 | 15 passed (AC-IAM-50's transfer check, adapted here, 137 s), AC-IAM-50 step two skipped (data, known); AC-IAM-53's screens failed once on Chrome's network error page and **passed alone** (154 s) |
| AC-LVA-57, AC-PAY-54..59, AC-SEP-60..64 (the rest of them) | 47 | 47 passed — AC-LVA-57's attendance tour hung once (20-min limit) and **passed alone** (259 s) |
| AC-OPS-36..39, AC-OPS-69, AC-OPS-70, AC-TEN-48 | 21 | 18 passed (AC-OPS-38 170 s; AC-OPS-39f 436 s, every container up after it); **AC-OPS-69 app roles and readiness failed — known** («demo» posture; 10,095 + 428 gateway audit rows with an empty agency; D-69-4, the owner's switch); AC-OPS-70 off-site skipped (D-OPS-5) |
| AC-WF-43..46, AC-POL-47/49, AC-MSG-40, AC-UX-67, AC-V1T-68, AC-CAREERS-REF | 30 | 27 passed (with the rerun); AC-WF-43, AC-WF-44 and AC-UX-67's destructive form skipped (data, known); AC-WF-46's sweep check failed once (its 5,000-line log window held no cycle after the card check's 7,506 lines) and **passed alone** (24 s) |
| **Total** | **129** | **121 passed, 6 skipped, 2 failed known** |

- **The picture again** (`-Compare before-deploy plan72-pass1`): 105 tables moved; **6 outside every declared scope, each explained**:
  `__EFMigrationsHistory` of `hr_movements_db` 20 → 21 (this release); four Keycloak tables (the reconcile's three changes); `LeaveYearRuns`
  6 → 10 (PLAN-71's year opening at the deploy's start of HR.Contracts and at AC-OPS-39f's recreation, each making 0).
- **The smoke** `-RequireIntegrationWiring` after the checks: 51 pass, 0 fail, 2 warn.
- **The rollback note** is in `docs/OPS_VPS_SINGLE_HOST.md` («حارس تعارض واحد لحركات الموظفين»): `deploy.ps1 -Rollback` brings back
  6f903e8c6d54; the index and constraints stay, and under the older images the database refuses a second open transfer and two
  overlapping periods of one temporary kind with an error instead of a named message; the data's way back is snapshot c954b164.
- Nothing of the server's evidence is committed; the 36 committed evidence files the checks rewrote were restored from git.

## 14. Product defects found, and what was seen for the next plans

- **Promotions have no cancel or reject action** (pre-existing; G-MOV-05 → **PLAN-74**). With D-72-1 a pending promotion is an open movement
  that stops a cross-regime transfer, so a promotion recorded by mistake now blocks one; PLAN-74 adds the way out.
- **The hiring journey writes two `hr_core_db.AuditLogs` rows with an empty agency per run** (`DeclareCoi`, `CreateCriteriaVersion`;
  pre-existing, recorded by PLAN-68 for the owner; TENANT-01/02 of the end-of-stack verify). Not this plan's code; owner: the recruitment
  module's next plan.
- **Ten temporary movements past their end date are not closed on the demo** (6 secondments, 4 loans) → **MOV-E** (who closes an expired
  temporary movement, and when). Under D-72-2 they block only a backdated request that reaches into their period.
- **PLAN-73 (which movement is open on a date):** `IMovementLedgerQuery.OpenMovementsAsync(employee, onDate)` is that query, by kind and in
  the database; a transfer's or promotion's period has no end while it is open, a temporary one ends the day after its last day.
- **MOV-D:** the demo's held transfer is approved and dated 2026-06-23, six months past; whether such a transfer is executed late,
  re-dated or cancelled is the effective date's rule (MOV-D). Internal moves and the establishment are untouched here.
- **MOV-E:** undoing an executed transfer does not exist; the compensation's revert of a cancelled transfer is a closing decision (it never
  reopens). **MOV-F:** `xmin` on the other entities, the governance list and SLA remain; the lock and the constraints here are per employee.
- Test design seen, not a defect: AC-INT-37c inserts a card request for a random employee id per run (REF-01 at the end of a stack), and
  AC-INT-37b needs its own journey run before it (each run uses the newest appointment without a decision).

## 15. Timing

- **Started 2026-12-14T12:11:00Z.** P0 → 12:25:37Z; P1 → 12:33:49Z; P2 → 12:59:46Z; P3 → 13:20:14Z; P4 → 14:34:08Z; P5 (images, the stack, the review, Testcontainers) → 17:29Z;
  P6 (release branch, local CI, pre-push, push) 17:30–18:37Z; P7 (the demo) 18:37–22:58Z; P8 from 23:00Z (the merge's time in the merge note).
- **Stops:** the network (DNS) dropped 13:47–14:32Z (about 45 min; the reference-check agent died and was resumed); on battery 14:36–14:52Z
  (owner plugged in); disk waits 14:52–15:00Z and 15:53–16:04Z (the owner approved pruning this repository's build cache once: 5.08 GB and
  16.7 GB reclaimed); the migrator's base image stalled from mcr 15:15–15:30Z (built on the local aspnet base instead, 1,345 s); the first
  deploy's pull reset by GHCR (18:53–18:55Z).
- **The image build:** 16 services 14:36:57–15:03:01Z (one at a time, held by `plan72-hold-*`); after the review hr-movements-web 59 s and
  the migrator 1,345 s.
- **The stack:** ready in 950 s (16:06:52–16:22:42Z); the acceptance runs s1a 9 min, s1b 51 s, s1c 7 min, s1c2 3 min, s1d 25 s; the end
  checks 2 min.
- **Local gates:** the Release build 4 min 45 s; the full Testcontainers step 19 min 10 s; the local CI steps 64.6 min; pre-push 1 min 52 s.
- **Waiting for CI:** PR #78's run 77 min (18:37–19:54Z), in parallel with the server's work.
- **The GHCR build** 15 min 13 s; **the deploy** 630 s (try 2; try 1 80 s); **the server checks** 3 h 36 min plus 7 min of reruns; the
  pictures 6 min each; the smoke 1.5 min.
- **Actions minutes** (job time): PR run 419, hardening-check 2, GHCR build 63 — 484 before the docs push (the repository is public:
  0 billable).
- **`scripts/plan-timing.ps1 -From 25 -To 72`** (before the merge; times in the machine's zone, +03:00):

```

[32;1mPlan   [0m[32;1m Commits[0m[32;1m Started         [0m[32;1m FirstCommit     [0m[32;1m End             [0m[32;1m Merged[0m[32;1m Span[0m
[32;1m----   [0m [32;1m-------[0m [32;1m-------         [0m [32;1m-----------     [0m [32;1m---             [0m [32;1m------[0m [32;1m---- [0m
PLAN-25      11                  2026-10-29 20:31 2026-10-29 23:21   True 2:50 
PLAN-26      12                  2026-10-21 13:38 2026-10-21 22:49  False 9:10 
PLAN-27      11                  2026-10-21 22:57 2026-10-22 09:43  False 10:45
PLAN-28      13                  2026-10-22 10:03 2026-10-22 15:03  False 5:00 
PLAN-29      13                  2026-10-22 15:21 2026-10-22 20:36  False 5:15 
PLAN-30      21                  2026-10-23 00:45 2026-10-29 07:45  False 150:…
PLAN-31      14                  2026-10-29 10:24 2026-10-29 15:03  False 4:38 
PLAN-32       9                  2026-10-29 14:12 2026-10-29 16:31   True 2:19 
PLAN-33      11                  2026-10-29 17:49 2026-10-29 20:18   True 2:28 
PLAN-34      17 2026-10-30 02:13 2026-10-30 02:24 2026-10-30 16:11   True 13:47
PLAN-35      49 2026-10-30 16:38 2026-10-30 17:07 2026-10-31 04:21   True 11:13
PLAN-36      26 2026-10-31 16:32 2026-10-31 16:41 2026-11-01 00:13   True 7:31 
PLAN-37      23 2026-11-01 01:24 2026-11-01 01:30 2026-11-01 12:27   True 10:57
PLAN-38      18 2026-11-01 13:24 2026-11-01 13:25 2026-11-02 02:13  False 12:47
PLAN-39      13 2026-11-02 02:11 2026-11-02 02:13 2026-11-02 11:05  False 8:52 
PLAN-40      20 2026-11-02 11:01 2026-11-02 11:05 2026-11-04 11:56  False 48:51
PLAN-41      17 2026-11-04 11:48 2026-11-04 11:56 2026-11-05 15:04  False 27:08
PLAN-43      14 2026-11-06 10:12 2026-11-06 10:21 2026-11-06 19:03  False 8:42 
PLAN-44      14 2026-11-06 21:11 2026-11-06 21:20 2026-11-07 16:25  False 19:05
PLAN-45      13 2026-11-07 16:55 2026-11-07 16:56 2026-11-07 23:11  False 6:15 
PLAN-46      16 2026-11-07 23:33 2026-11-07 23:34 2026-12-07 00:37  False 697:…
PLAN-47      15 2026-11-08 15:06 2026-11-08 15:06 2026-11-09 15:30  False 24:23
PLAN-48      12 2026-11-09 18:27 2026-11-09 18:28 2026-11-10 02:18   True 7:50 
PLAN-49      11 2026-11-10 11:35 2026-11-10 11:37 2026-11-11 04:35   True 16:58
PLAN-50      14 2026-11-11 13:00 2026-11-11 13:02 2026-11-11 23:10   True 10:08
PLAN-51      15 2026-11-12 02:26 2026-11-12 02:30 2026-11-12 20:04   True 17:34
PLAN-52      12 2026-11-12 23:25 2026-11-12 23:26 2026-11-13 12:40   True 13:13
PLAN-53      17 2026-11-21 03:15 2026-11-22 15:34 2026-11-23 07:39  False 16:05
PLAN-54      17 2026-11-23 10:26 2026-11-23 10:27 2026-11-24 06:20  False 19:53
PLAN-55      15 2026-11-24 08:14 2026-11-24 08:14 2026-11-25 05:51  False 21:36
PLAN-56      19 2026-11-25 07:53 2026-11-25 07:58 2026-11-25 22:50  False 14:52
PLAN-57      29 2026-11-25 23:19 2026-11-25 23:21 2026-11-26 12:36  False 13:14
PLAN-58      18 2026-11-26 14:50 2026-11-26 14:55 2026-11-26 23:12   True 8:17 
PLAN-59      14 2026-11-27 08:19 2026-11-27 08:25 2026-11-27 14:52   True 6:27 
PLAN-60      15 2026-11-28 02:18 2026-11-28 02:25 2026-11-28 18:18  False 15:53
PLAN-61      12 2026-12-03 14:55 2026-12-03 15:02 2026-12-04 02:12  False 11:10
PLAN-62      16 2026-12-04 11:12 2026-12-04 11:13 2026-12-05 01:45  False 14:32
PLAN-63      15 2026-12-05 02:23 2026-12-05 02:29 2026-12-05 15:04  False 12:35
PLAN-64      18 2026-12-05 15:45 2026-12-05 15:51 2026-12-06 00:31   True 8:39 
PLAN-66      12 2026-11-06 20:46 2026-11-06 21:03 2026-11-07 00:36  False 3:33 
PLAN-67      15 2026-11-13 11:06 2026-11-13 18:39 2026-11-22 15:34  False 212:…
PLAN-69      20 2026-12-09 16:18 2026-12-09 16:23 2026-12-10 10:29   True 18:06
PLAN-70      16 2026-12-11 11:47 2026-12-11 11:53 2026-12-12 00:12   True 12:18
PLAN-71      22 2026-12-12 09:24 2026-12-12 09:25 2026-12-13 20:01   True 34:35
PLAN-72      11 2026-12-14 15:11 2026-12-14 15:12 2026-12-14 20:29   True 5:17 

Span = first commit -> merge (or last commit if not merged). WallClock = "Started (UTC)" in the progress file -> merge.
Note: without a merge commit, a later commit with the same plan scope (for example a live-run fix) extends that plan's End.
```

## 16. Readiness for PLAN-73 and PLAN-74

**They can rely on:**
- **One definition of an open movement** (`MovementConflictRules.IsOpen`, `OpenMovement.From(...)` for the five kinds) and **its query**
  (`IMovementLedgerQuery.OpenMovementsAsync(employee, onDate)`), by state and date in the database.
- **One guard** (`MovementConflictGuard.ExecuteAtomicAsync(decision, prepare, apply)`): any new state change of a movement goes through it
  as an opening or a closing decision; the architecture test fails an opening state set outside it. Its lock key is per agency and
  employee; its refusals are lists of Arabic reasons with the other movement's kind and reference.
- **The eligibility** (`IEmployeeMovementEligibilityCheck`): the employee's status from HR.Core and an open separation from HR.Contracts,
  5 s, no cache, any failure refuses; the panel (`MovementDecisionUi.PanelAsync`) shows the same before the decision.
- **The constraints:** one open transfer per employee; no overlap within one temporary kind.

**They must add:**
- **PLAN-74:** a cancel and a reject for promotions (closing decisions through the guard); the promotion's execution with its own rules
  (MOV-C), and whether an approved promotion stays open until it is executed (today: yes, D-72-1).
- **PLAN-73:** the open movement on a date for the other services (a read route, its policy and caller), and the closing of an expired
  temporary movement if it is decided there (today MOV-E).

