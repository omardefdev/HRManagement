Started (UTC): 2026-12-05T12:45:41Z

# PLAN-64 progress (checkpoint)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-64-sep-final-settlement` from `origin/main`
= `8e99e0c9` (PLAN-63 merged, PR #66).

## P0 — timing, keep-awake, preconditions, baseline

- Keep-awake: `systemd-inhibit --what=sleep:idle --who=plan64 ... sleep infinity`, PID 2108500 (`artifacts/plan64/keepawake.pid`).
- Preconditions (2026-12-05T12:46Z):
  1. No other session running: seven Claude Code processes in this folder, six idle sessions of earlier plans (0.9–1.9 % CPU, no
     dotnet/compose children) and this one. On `main`, clean tree (only this progress file untracked).
  2. `git fetch origin`: `origin/main` = `8e99e0c9`; the merge of `release/plan-63` (PR #66) is in `--merges -4`.
  3. Working tree clean.
  4. `ssh -o BatchMode=yes hrm-vps whoami` → `hrm`; ED25519 host key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` in known_hosts.
  5. `gh auth status`: `omardefdev` active, scopes `repo`, `workflow`.
  6. Today 2026-12-05 (UTC) < 2027-01-31 (STR-002's interim exceptions expire on 2027-01-31: every rule of this plan is interim).
- The prompt was pasted into the session: written to `docs/acceptance-plans/execution/PLAN-64-AGENT-PROMPT.md` from the session's
  text and committed (`475ba883`). PLAN-63's merge note cherry-picked (`e2c9b2b8`, same content as `1028fc10`); the local branch
  `docs/plan-63-merge-note` deleted after checking.
- CANDIDATE-NOTIFY: not running, not merged (`fix/candidate-notifications` untouched).
- Disk at start: 34 GB free of 233 GB. **This machine has lost its local images** (only 6 images of other projects and the owner's dev
  containers): the base images are bootstrapped again (the SDK pulled, the gateway built from MCR and tagged as the local runtime).
- 0.2 baseline: build 0 errors, 0 warnings, 5 min 39 s; unit filter 104/104 (40 s); integration filter 13 passed, 8 skipped
  (Testcontainers off), 0 failed (23 s).
- Inventories: two read-only subagents in parallel (the batch's run readers ~10 min; the settlement and framework paths ~12 min);
  summaries in `reports/plan64-baseline.md`.
- Demo read-only picture (12:54Z, `artifacts/plan64/sep064-picture.sh`): in the baseline. Port 22 open.
- Images for the baseline stack (main's code): first attempt 13:01:51Z — the gateway bootstrap from MCR took 510 s (slow download),
  then the SDK tag was missing (BuildKit had the layers, not the image): `docker pull` (6 s), tagged, build restarted 13:11:10Z.

- Baseline stack (main's images): images 13:11:10Z → 13:36:14Z (16 services, 25 min 4 s, after the 510 s bootstrap); reset + up
  13:37:21Z → 13:53:55Z (16 min 34 s), verification Pass; read; `acceptance-reset.ps1` 7.5 s. In the baseline.
- Commit `chore(sep064): baseline …` folded into P1's (the baseline file is committed with it).
- Finished (UTC): 2026-12-05T13:55Z (P0).

## P1 + P2 — the inputs, the rules, the calculation (one commit, D8)

- Commit `67a0f458`. Build 0/0; unit filters (Sep064, EndOfServiceCalculator, Pay054, Pay056Net, Sep063, the moved tests, wiring,
  S2S) 526 → all green after the adaptations; integration in-memory (Sep06*, ContractSeparationChain, Pay003, MassTransit,
  Idempotent, EndToEndRelease, G3, Fun002, Int003, host validation) 104 passed, 24 skipped; Testcontainers (Sep064, Sep063
  compensation, Pay054 empty database and migration) 13/13 after the v3 adaptation. `has-pending-model-changes` clean for Payroll and
  HR.Contracts. Format clean on the 83 changed .cs files. `str002-control-catalog-validate` PASS.
- Finished (UTC): 2026-12-05T14:32Z (P1+P2).

## P3 — the governance, the payment, PLAN-63's follow-ups

- Commit `3c579b34`. Build 0/0 (`-warnaserror`); `has-pending-model-changes` clean for Payroll; format clean on the changed files.
- Files: the settlement's handlers (`ApproveEosSettlementCommand`, `RecalculateEndOfServiceCommand`, `RequestEosPaymentCommand`;
  `CalculateEndOfServiceCommand`, `MarkEosSettlementPaidCommand` and `Views/EndOfService/Create.cshtml` removed), the controller (three
  POST acts with their policies), the page (`Details.cshtml`, `EosSettlementDisplay`), the run-less batch (`PaymentBatch`, `PaymentOrder`,
  `PaymentBatchIssuer`'s second entry, the ledger, the SoD, the gate's settlement branch, the bank file, the coordinator, the order
  service, the pinning and re-pinning, the funding refusal, the settle/reject/return handlers), `SeparationClearanceStatusConsumer`,
  `PayrollRepository.LockSeparationAsync`, the migration `20261205144451_SEP064_SettlementGovernance` (regenerated, D17),
  `scripts/syr001-validate.ps1` (D19), tests.
- Tests: `Sep064SettlementStateTests` (unit) green; `Sep064PaymentPathTests` 5/5 (in-memory); `Sep064SettlementPostgresTests` 7/7
  (Testcontainers: the data step as migrator, one save, the loader after a rehire, one settlement per separation, the clearance before
  the settlement and out of order, the lock between the party and the consumer, two approvals at once); architecture 444/444 after the
  page's interface-text fix; `Pay058SinglePaymentPathArchitectureTests` 12/12; `syr001-validate` PASS (its rewritten report restored).
- The full unit suite once (10 min 16 s): 7882/7883 — `Pol049RulesInventoryTests` wanted the two new rules files
  (`EosInterimRules.cs`, P2's, and `EosSettlementRules.cs`) in `docs/policy-rules-inventory.csv`: `scripts/policy-inventory.ps1`
  regenerated it → green.
- Integration (Testcontainers on) over Sep064|Sep063|Pay054|Pay055|Pay056|Pay058|ContractSeparationChain|Pay003|PayrollRunLifecycle|
  OutboxAtomicity|PaymentOrder|Fun002|G3Separation|Int003: 262/267 (4 min 58 s). The five: three PLAN-54 HTTP assertions and one
  PostgreSQL reload expected the imported law-50 pack to be v2 — it now carries its `eosRules` and is v3 (premise changed: the
  assertion names `RulesHashSchemaVersion`, the reload includes the rules); `ContractSeparationChain`'s host could not build the
  recalculation handler (no `IHrCoreServiceRecordClient`): `PayrollIntegrationTestSetup` registers the refusing client. All 16 rerun green.
- Server changes: none. Open issues: none from P3.
- Finished (UTC): 2026-12-05T15:22Z (P3).

## Design decisions (with reasons)

- **D1 The messages' v4** carry `ServiceStartDate`, `ServiceInterruptionDays`, `LeaveDaysBalance`, `LeaveBalanceBasis` (all `=> null`),
  `SchemaVersion => 4`. The interruption days are the service record's summary Payroll needs for the years (P-4's «minus the
  interruptions»); the rest is the prompt's list.
- **D2 The service record takes `asOf`** (the effective date): an end-of-service marker record (`SeparationCompletedConsumer`'s
  «إنهاء خدمة» row) on or after it is ignored, so a recalculation after the saga completed reads the same episode as the execution did.
  `CurrentEpisodeStart` = the first employment record after the last earlier marker; none when no marker precedes the records.
- **D3 A negative leave balance** (more leave used than the prorated entitlement) pays nothing: the payout is `max(0, …)` and the
  negative balance stays in the inputs and the line's basis. Recovering over-used leave is no rule of this plan (no legal source).
- **D4 The run-less batch** (from the readers' inventory): the issuer's second entry `IssueAsync(settlement, account, …)` (so the
  architecture test's regex names its second caller); one order with the key `eos:{settlement:N}:{attempt}`; the ledger's payable = the
  settlement's net payable; the SoD for a settlement (sender ≠ approver, recalculator, a person creator); the employee's own fraud check
  and the gate's settlement branch (his holds, his critical alerts, his pinned account); the bank file's settlement row (no run id, the
  effective date as period); no funding decision for a settlement batch (refused with its reason); the coordinator's legacy path for
  `Legacy`/`Seeded` only; the views link to the settlement.
- **D5 One stage job of its own for AC-SEP-64** (`prodlike-settlement`, registry stack `prodlike-settlement`): the class posts a full
  regular month of agency A (scenarios a and d share it) and runs nine separations; on `prodlike` (65, measured 40–52) or
  `prodlike-identity` (40, measured 25.5) it would not stay under the job's limit. Its months on its own stack: D-PAY-22 for the posted
  month M0, the next month for a's unpaid days, the current month for h's calculated-then-cancelled run.
- **D6 Scenario a's «advance partly applied»** needs installments due by M0's end; `HandleAdvanceApprovedHandler` makes them due from
  the approval day on, and no screen back-dates an advance. A named SQL allowance moves the copy's installments' **due dates** (not a
  marker) back so the posted run of M0 applies three of six (the plan's «6 أقساط سُدد منها 3»). Listed in `sep064-validate.ps1`.

- **D7 The acceptance seed gains an inactive `LAW_53_2021` v1 per agency** (the seed's values with the law-53 interim rules): an
  acceptance agency had only `LAW_50_2004`, so every law-53 separation (AC-SEP-61's, AC-SEP-64b) would find no version and fault. A run
  takes the active law-50 version first (`ResolveGoverning`), so no payroll result moves. The demo already holds `LAW_53_2021` v1
  (Program's three-version seed).
- **D8 P1 and P2 in one commit:** the separation's handler used the removed static calculation; the inputs, the rules and the
  calculator land together so every commit builds and keeps its tests' meaning (PLAN-63's D11).
- **D9 Payroll's party faults on a message with no snapshot** (`ServiceStartDate` and `LeaveDaysBalance` both absent) and on no service
  start; the separation id is required (a settlement is keyed by it).
- **D10 The FinalPay of a multi-month unpaid period** is one line per month, each prorated by the version's basis (WorkingDays: the
  period's working days with the version's non-working days and holidays; Calendar30: the days over the version's divisor), the
  monthly amount being the base and the fixed allowances in force on the effective date. The first unpaid day is the day after the
  last posted regular period that paid him, never before the counted service or his first pay in it (a rehired employee's previous
  episode is not paid again).
- **D11 The legacy (v1) versions' rules are not part of their v1 fingerprint**, and the framework's interim gate reads none of a legacy
  version's values; the settlement checks its rule's own exception besides the version's gate.

- **D12 The run-less final-settlement batch:** `PaymentBatch.PayrollRunId`, `PaymentOrder.PayrollRunId` and `SalaryLineId` nullable;
  `EndOfServiceSettlementId` on both; the batch's reference `EOS-{settlement:N}-{attempt}` (unique with the settlement), the order's
  key `eos:{settlement:N}:{attempt}`; `PaymentBatchSource.FinalSettlement`. A run's batch is unchanged (tested beside one).
- **D13 The settlement's separation of duties:** the approver is none of its makers (the calculator — the system for the party's — and
  every recalculator); the sender (`process`) is neither its approver nor a maker; approve = `Payroll.Approve`, recalculate =
  `Payroll.Process`, request payment = `Payroll.Post`.
- **D14 `Paid` only in `SettlePaymentBatchHandler`,** when a final-settlement batch is settled in full by the four-eyes decision; a
  rejection or a return (four eyes) takes the settlement back to «معتمدة» with «أعيدت دفعة الصرف: …», its batch cleared; a new request
  makes the next attempt.
- **D15 A hold is a status with its stage:** `OnHold` keeps `StatusBeforeHold`; the clearance (not `Closed`) and the estate hold it.
  A held settlement is approved or recalculated at its stage (AC-SEP-64e's «payroll-approver approves» while the custody is open); its
  payment request is refused with the hold's reason, and a batch whose settlement became held does not leave (`process` answers it).
- **D16 The clearance per separation** (`SeparationClearanceStates`, the latest by `ChangedAt`), heard before or after the settlement;
  the party and the consumer take the separation's advisory lock. Payroll's consumers run in MassTransit's consumer outbox
  (`AddPostgresOutbox(consumerOutbox: true)`, ReadCommitted), so the lock is held in production as in the test.
- **D17 The Payroll migration regenerated** as `20261205144451_SEP064_SettlementGovernance` for the batch and order columns (P1's
  `20261205140613` never left this branch or a test container); its data step unchanged.
- **D18 The settlement page names its codes** (the separation type by HR.Contracts' names, the clearance, the legal references) through
  `EosSettlementDisplay`; the interface-text allowlist only shrinks.
- **D19 `syr001-validate.ps1`** checks the handler's builder resolves the governing version of the effective date by
  `PayrollRegimeCode` (`GetGoverningConfigurationAsync`) instead of today's version by regime.

- **D20 The legacy report reads a read-only API** (`GET api/payroll/end-of-service/legacy-report`, `Module.Payroll`, central scope;
  beside it `GET …/settlements/{id}`, the settlement with its current lines and receivables, which AC-SEP-64 and the server checks read):
  the script signs in with a session's cookie or a bearer token by variable name (PLAN-62's pattern), writes its CSV under
  `artifacts/sep064/`, and is tested with lists of 0, 1 and 2.
- **D21 AC-SEP-64's copies:** a and d are hired on AC-HCM-29's path from M0's first day (a priced profile in M0's posted run); e is hired
  from the previous month's first day (its last days unpaid: a net to pay); b is the a-leaver-53 template's copy (the only law53 path —
  a hire classifies its record by the offer's source, law50) with an earlier record from 2019: its profile is the placeholder a copy
  without a contract has, so its amounts are 0 and the years per tier are what it proves; c, f, g, h, i and e's negative are copies of
  a-leaver (c's receivable is then the whole advance: «an advance larger than its entitlement»). g's governing version is found by
  PLAN-54's order in SQL; a and d share M0 through a once-only setup in the class.
- **D22 The registry's stack `prodlike-settlement`** (the seed's two entries extended to it) and a rule `rehire-month` for h's run; the
  stage job `prodlike-settlement` (group `settlement`, after `cycle` in `order[]`), `prodlike-final` waits for it; first limit 45 min,
  to be set from P5's measurement and the PR's first run.

- **D23 a-payroll-multirole's refusals are D-PAY-20's** (403 from Payroll's conflict check: no token with conflicting payroll roles passes a
  financial act). AC-SEP-64e's negative asserts both refusals (approve, request) and nothing changed; AC-SEP-64f asserts the multirole's
  recalculation and approval refused, then payroll-processor recalculates (revision 2), his approval is refused (he holds no approval) and
  payroll-approver, another person, approves. The settlement's own rule behind the policy (a maker never approves, the approver never asks
  the payment) is the second layer, proved by `Sep064SettlementStateTests` and `Sep064PaymentPathTests`.
- **D24 a's leave payout:** the fixture gains an annual entitlement option (HR.Contracts' `LeaveBalances/Create`, a-contracts-maker): 30
  days for the effective year (prorated at the execution) and the year before (carried over, D-SEP-3), so a's payout is by a real balance.

- **D25 AC-SEP-64h and AC-IAM-53 cannot share a stack:** h calculates and cancels a regular run of the current month, and AC-IAM-53a refuses a
  month with any regular run. CI keeps them apart (prodlike-settlement vs prodlike); locally AC-IAM-53a and d are left to the PR run.
- **D26 The independent review's fixes** (see P5): repinning, the run's write, the correction reversal, the current batch, the concurrent
  request, the open last tier; the legacy installments reported rather than migrated (no existing row's meaning changes by a migration).

- **D27 AC-MSG-40e's synthetic separation** (no record, no snapshot) now faults Payroll's party into an intervention instead of closing a
  seeded employee's pay profile as the old party did; left as it is (its outbox assertions are unchanged), named in the PR.

## P4 — acceptance, CI, scripts

- Written: `AcSep64FinalSettlementTests` (a..i), `AcceptanceLeaverFixture.Settlement.cs` (hired copy with a start, earlier employment
  record, advance, verified account, custody return; the fixture made `partial`), `AcceptancePayrollMonths.SettlementStack`, the
  registry's stack and entry, `ci-scope.json` (group, stage job, class, `prodlike-final`'s wait), `ci.yml`'s matrix entry,
  `ac-ownership.json` AC-SEP-64, `EndOfServiceApiController`, `scripts/sep064-validate.ps1` (PASS, -SelfTest 19 planted defects
  refused), `scripts/sep064-legacy-settlements-report.ps1` (-SelfTest PASS). pay059-validate PASS; unit guards (Pay059, Qa066, CiSteps)
  151/151; acceptance meta tests 40/40; acceptance project builds; format clean.
- A note on this machine: the Razor source generator failed in two untouched services after long sessions (stale compiler servers):
  `dotnet build-server shutdown` and `-nodeReuse:false` cleared it.
- Commits `59694d33` (P4) and `78b7a122` (the reference check's findings).
- The reference check (one read-only subagent, 21 min): every route, field, policy, column type, JSON name, Arabic text and the class's
  recalculation matched the source; three fixes — e's «refused while held» read the hold banner (now the page's `eos-error` only), g's
  intervention row is written by a second consumer (now polled), the custody's return redirects on refusal too (now its assignment's
  status checked); and a clean-up of the recruitment path's leftovers (the commencement watcher's Hire intervention, an open AC-HCM-29
  requisition). Its months: M0 = 2026-08 on a fresh stack (a: 2026-09-15, d: 2026-08-20), h's month 2026-12.
- Finished (UTC): 2026-12-05T16:19Z (P4).

## P5 — the local stacks

- Images from `59694d33` (16 services, one at a time): 15:53:57Z → 16:17:03Z (23 min 6 s), `artifacts/plan64/p5-images.log`.
- Stack 1 (ProdLike, local bases, no build): the first `up` failed at 16:21:20Z — RabbitMQ's health check timed out (5 s) while sixteen
  services declared their queues (4 GB of RAM free beside the owner's containers); the reset and `up` again: 16:22:03Z → 16:38:16Z,
  verification Pass.
- The migrations on the fresh stack (P-3): `SEP064_SettlementGovernance` and `SEP064_SeparationServiceSnapshot` applied; 24 settlements,
  24 legacy (the baseline's 24); each agency's `LAW_50_2004` v1 holds 6 interim rules and `LAW_53_2021` v1 2; no AdvanceFinalRecovery
  (the baseline's none).
- AC-SEP-64 run 1 (alone): 16:38:37Z → 16:42:56Z (4 min 13 s), 7/9. e's negative and f failed on 403: a-payroll-multirole's token carries
  every payroll role, and Payroll's conflict check (PLAN-58, D-PAY-20) refuses such a token every financial act before the settlement's
  own rule (D23). The tables were right (a: 11 working days of 2026-09 = 200 000, three unapplied installments −15 000, 20.55 years, no
  gratuity; d: 7 working days of August's posted gross recovered −127 272.73; c: the whole advance a receivable of 100 000; b: 7.93 years in
  two tiers) — but every leave balance was 0: the copies had no annual entitlement (D24).
- Run 2 (alone, the same stack, after the fixes): 16:48:21Z → 16:51:59Z, **9/9** (3 min 32 s; M0 = 2026-09). Run 3 (alone again, the same
  stack): 16:52:20Z → 16:55:43Z, **9/9** (3 min 17 s; M0 = 2026-10; a: FinalPay 11 days 200 000, LeavePayout 56.22 days 749 600, no
  gratuity over 20.71 years, AdvanceRecovery −15 000 → net 934 600; d: OverpaymentRecovery 7 days −133 333.33). Commit `69c44116`.
  Each run leaves its M0 posted with its pending batch (the registry's rule), and nothing else live.
- The independent review (one subagent) started 16:57Z on `git diff origin/main...HEAD`, beside the stack runs.
- Journey group (the plan's order put it first; AC-SEP-64 went first here so its fixes could be made on a fresh stack): 16:57:09Z → 22 s,
  1/1.
- Main group (19 classes): 16:57:40Z → 17:19:06Z (21 min 19 s), 100/102. AC-IAM-53a and d refused by their own guard: «Agency A already has
  a Regular payroll run covering 2026-12» — the three cancelled runs AC-SEP-64h made of the current month on this shared stack (AC-IAM-53
  counts any regular run of its month). In CI they are on different stacks (prodlike vs prodlike-settlement); AC-IAM-53 reruns alone on
  the next fresh stack (D25).
- The independent review (13 min) found: (1) a requested settlement's draft order whose pinned account is retired was never repinned
  (the settlement branch repinned held orders only) and its batch held at every sending — stuck; (2) a run that loaded an installment
  before a settlement committed could still apply it (the write's check read only `AppliedInRunId`); (3) reversing a posted correction
  whose free recovery a settlement took deleted that recovery; (4) legacy settlements deducted the outstanding advances without marking
  them; hardening: an older batch of a settlement could pass the sending checks, two concurrent payment requests answered 500, a closed
  last gratuity tier was accepted. Fixes (D26): the settlement branch repins a draft or held order whose account is gone; the run's write
  refuses a settled deduction; a settled recovery counts as applied for the reversal guard and is never deleted by a release; the sending,
  the gate, `Paid` and the return act only on the settlement's current batch; a concurrent request answers «تغيّرت التسوية…»; the last tier
  must be open; (4) is reported, not migrated — the legacy report lists the open installments of employees with a legacy settlement and a
  recovery marked by a legacy settlement never paid, for a person to review. Not changed: an ack reusing a channel reference across two
  attempts of one settlement meets the attempt's unique index (no money moves; PLAN-58's ack); `RecalculatedBy` keeps the latest
  recalculator only; the service record's fallback when a marker has no later record (no rehire path makes one).
- The fixes built and tested: unit filters 739/739, integration (Testcontainers on) 216/216 with the three new tests, architecture
  444/444, format clean, `sep064-validate` PASS; commit `7e2151da`. The payroll image rebuilt alone (109 s) and payroll-web recreated on
  the running stack (`artifacts/plan64/recreate.ps1`, local helper).
- AC-SEP-64 run 4 on the fixed image: 7/9 Pass; a and d Blocked — no ended month left on this stack (runs 1–3 took 2026-08..10, AC-12 of
  the main group 2026-11), and they were *skipped*: the gate decides «required» by walking the stack to the test, and inside the shared
  month's set-up there is none. Fixed (`40903344`): the month's refusal is decided at the test method (also h's run); run 5 on the same
  stack: a and d now **fail** as blocked required scenarios, the other seven pass. a and d are proven again on the next fresh stack.
- The golden cases' document written from the unit cases (`SEP064_WRITE_GOLDEN=1`; the test keeps it equal to the calculation).
- Isolated, each alone 18:09:15Z → 18:27:15Z: AcInt37 8/8, AcMsg40 8/8, AcWf44 5/5, AcWf45 8/8, AcWf46 9/9, AcPol47 1/1, AcOps39 8/8,
  AcSep60OutcomeSweep 1/1. AcSep62 alone 8/8 (9 min 29 s); AcSep63 alone 8/8 (6 min 15 s). s2s42 (overlays -s2s42 + -wf46; hr-core-web,
  admin-logistics-web, idcard-web recreated) 18:43:57Z → 18:47:29Z: 9/10 — Ac42i the known local-only failure (no `kubectl`).
- AC-MSG-40e publishes a synthetic `IStartSeparationSaga` (a new record id, no snapshot): Payroll's party now faults on it (D9) and its
  saga waits in an intervention («رسالة فصل بلا لقطة خدمة»). The class asserts the two parties' outbox only, so its meaning holds; no class
  reads open interventions stack-wide (D27).
- Evidence summaries of runs 2 and 3: AC-SEP-64 9/0/0 complete ("stale" locally: images from 59694d33, payroll from 7e2151da). After the
  class's runs the stack held its three posted months (2026-08..10) with their pending batches, its cancelled current-month runs, no
  re-keyed rule, no open intervention of its own.
- Cycle stack (fresh, 18:48:47Z → 19:02:29Z): AC-SEP-64 run 6 first, with the review-fixed payroll image, **9/9** (3 min 44 s; a and d
  re-proven). AC-PAY-59 after it: failed at its step 5 — «after the close, 1 employee of the run has no closed attendance»: AC-SEP-64h's
  rehired copy (Active again, its new profile from 2026-12-19) was put in AC-PAY-59's month (2026-09) at a full month by the run's loader,
  which takes an active profile whatever its start (older than this plan; a finding for later plans), and the attendance close does not
  cover him. a's copy, separated on 2026-09-15, had **no** line in that run (its profile closed): no double payment of the last days. In
  CI AC-PAY-59 has its own stack; AC-PAY-59 and AC-IAM-53 rerun together on a fresh stack without AC-SEP-64.
- leastpriv via `scripts/ci/acceptance-job.ps1 -Stage prodLike:leastpriv -NoBuild` 19:19:53Z: stopped at the stack — `hr-migrate:local`
  missing and the legacy builder cannot `COPY --exclude`; the migrator built through Compose (BuildKit), as PLAN-63 did.
- The migrator's first build (19:21Z) hit my 30-min limit in its EF bundles after NuGet connection resets (`MIG_EXIT 124`); retried
  after the lab runs with BuildKit's finished layers.
- Lab stack 19:37:22Z → 19:54:44Z (17 min 22 s), verification Pass; journey 1/1 (24 s); main 54 classes 159 passed + 1 skipped
  (Ac09's shadow-policy case, not required, as in PLAN-62/63) 19:55:21Z → 20:09:10Z (13 min 45 s) — AC-24 and AC-25 (the payment path)
  green; reset (down, volumes deleted).
- Documents committed (P6): `5f554a2a`. `origin/main` unchanged (`8e99e0c9`): no merge needed.
- The migrator's second build (20:10Z) was killed with the session that ran it (it ended at ~20:30Z, exit 137, no reboot); the session
  resumed at 20:35Z from this file. The build restarted detached (`setsid nohup`) at 20:36Z. Two `reports/tenant-assignment-*.json` files
  a lab class wrote (`scripts/assign-tenants.ps1`) moved under `artifacts/plan64/local-run-reports/` (local-run evidence, never committed).
- Migrator built 20:36Z → 20:56:46Z (20 min, `hr-migrate:local` 5.12 GB). leastpriv (`acceptance-job.ps1 -Stage prodLike:leastpriv
  -NoBuild`) 20:57Z → 21:07:23Z: stack 221 s, AcOps38FirstBoot + AcTen48LeastPrivilege **9/9**, guard PASS, nothing left.
- A fresh prod-like stack for AC-PAY-59 and then AC-IAM-53 alone (no AC-SEP-64 on it) started 21:08Z.
- That stack 21:07:45Z → 21:23:18Z; AC-PAY-59 **1/1** (6 min 38 s), AC-IAM-53 alone **5/5** (25 s): their earlier failures were the
  shared stack's (AC-SEP-64h's current-month runs and rehired copy), D25. Reset (down, volumes deleted); nothing left.
- P5 in sum: AC-SEP-64 9/9 three times (runs 2, 3 alone on one stack; run 6 on a fresh stack with the review-fixed image); journey,
  main (but AC-IAM-53 there, proved apart), isolated each alone, AC-SEP-62, AC-SEP-63, s2s42 (Ac42i local-only), cycle (apart), leastpriv,
  lab journey and main (AC-24, AC-25) green.
- Finished (UTC): 2026-12-05T21:30Z (P5).

## P6 — the documents

- Commit `5f554a2a` (19:27:15Z): PAYROLL_CONFIG_VERSIONING, the FUN_002 journey matrix and reconciliation checklist, the event inventory
  and message matrix, the golden cases' document, the gap studies' status lines (G-SEP-08, G-SEP-09, G-PAY-14), the OPS section (the
  server's results in P8), the final report's draft. `origin/main` = `8e99e0c9`, unchanged: no merge.
- Finished (UTC): 2026-12-05T19:27Z (P6; committed beside P5's last stack runs).

## P7 — local gates, the release branch, the PR (started 2026-12-05T21:33Z)

- The host's Release build `-warnaserror` and the full Testcontainers step are the CI steps' own `Build` and `Integration tests
  (Testcontainers)`, run in the fresh clone below (one pass, natively, CI's filter).
- `release/plan-64` from `origin/main` `8e99e0c9` + the feature merged `--no-ff` (`8aa635f2`) + the PR's description (`0f59b5c6`).
- CI steps in a fresh clone of `0f59b5c6` (`/home/omar/plan64-ci-clone`, `run-steps.sh --all --continue-on-error --skip "Verify Docker
  builds"`, with `UseSharedCompilation=false UseRazorBuildServer=false MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0`),
  started 21:31:32Z, detached; summary under `artifacts/plan64/ci-local-run1`.
- Early P8 look (read-only): the demo runs `61d2711d4d20` (16 containers, healthy; on `origin/main`), 49 GB free, the ED25519 key as pinned.
  P0's prediction for the migrations' data: LAW_50_2004 v1 gains 6 rules, LAW_53_2021 v1 2, the others none; the 10 seeded settlements
  become legacy; no AdvanceFinalRecovery exists. `artifacts/plan64/sep064-picture-v2.sh` takes the picture over each row as JSON minus the
  columns the migrations add (so before/after compare like for like).
- `AcSep64VpsChecks.cs` written (release, migrations' data, rules, pages and 404s, legacy report); and a trap fixed before P8: PLAN-62's
  and PLAN-59's server checks took the last *file* of the Migrations folder as the newest migration, and `Sep064SettlementGovernanceData.cs`
  sorts after the timestamps — both now read migration ids only. Committed in P8.
- CI steps run 1 (clone of `0f59b5c6`) 21:31:32Z → 22:38:44Z (67 min): 90 passed, 1 failed, 1 not run — `Generate coverage report`
  failed for the environment (the global ReportGenerator found only the system .NET 9: no `DOTNET_ROOT`); re-run alone in the clone with
  `DOTNET_ROOT=$HOME/.dotnet` (single-step mode keeps the other results) → passed. Final: **91 passed, 1 not run** (`Verify Docker
  builds`: the images were built here one at a time; CI builds them). Unit 7886, architecture 444, integration in-memory 718 (+4
  skipped), **Testcontainers 369 (+1 skipped)**, Build (Release, `-warnaserror`) green.
- `plan035-prepush.ps1 -AllowNotRun "Verify Docker builds" -Branch release/plan-64` on `0f59b5c6`: gitleaks, actionlint, cilocal,
  forbidden, nonprod, signatures — PASS.
- **One push** 22:41Z of `release/plan-64`; **PR #67** https://github.com/omardefdev/HRManagement/pull/67, bound in the app, Auto-fix on.
- Finished (UTC): 2026-12-05T22:41Z (P7).

## P8 — the demo server (started 2026-12-05T22:42Z)

- Server changes (with their undo), as they are made:
  1. 22:42:06Z backup `/opt/hrm/backups/pre-plan64-20261205T224206Z` (700, files 600): `pg_dumpall.sql` 112,453,672 bytes, 17
     `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified. Undo: delete the folder when not needed.
  2. `/tmp/sep064-picture-v2.sh` copied to the server (read-only script). Undo: `rm /tmp/sep064-picture-v2.sh`.
- Picture before (22:42Z, `artifacts/plan64/p8-picture-before.txt`): the counts of P0 (profiles 425, deductions 500, runs 32, lines 5950,
  batches 7, orders 425, accounts 465, versions 17, employees 500, separations 33 — Cancelled 7, Draft 10, Executing 16 — no saga,
  settlements Approved 3 / Draft 3 / Paid 4, no AdvanceFinalRecovery).
- GHCR build: `gh workflow run deploy.yml --ref release/plan-64 -f action=build` → run 47578441739 (head `0f59b5c63236`), queued 22:42:59Z.
  It ran 22:42:59Z → 22:57:07Z (14 min 8 s): 16 build-and-push jobs green (with the migrator), rollback and deploy skipped.
- Deploy `scripts/vps/deploy.ps1 -Tag 0f59b5c63236` started 22:58Z (`artifacts/plan64/p8-deploy1.log`). Its undo:
  `scripts/vps/deploy.ps1 -Rollback` (back to `61d2711d4d20`; possible, not advised).
- **Deploy** `0f59b5c63236` (previous `61d2711d4d20`), first attempt, 22:57:51Z → 23:08:11Z (10 min 20 s): images pulled, bootstrap 87 s
  (the two SEP064 migrations by their migrator roles), Keycloak reconcile, healthy; smoke **50 pass, 0 fail, 1 warn** (the client-side
  port check, as before).
- **Picture after** (23:08Z, `artifacts/plan64/p8-picture-after.txt`) against before: every checksum (rows minus the SEP064 columns)
  identical — nothing moved; `eos legacy=10 of 10`; rules: `LAW_50_2004` v1 6, `LAW_53_2021` v1 2, `CIVIL_SERVICE_2026` v1 and the 14
  `LAW_50_2004_CHK54` v2 drafts 0 — exactly P0's prediction; both migrations the newest of their databases.
- **AcSep64VpsChecks** (sep064.env, each alone, 23:09Z → 23:14:06Z): **5/5 first run** — the release; the migrations' data and FORCE on
  the seven tables; the rule of each regime and type in the version governing today (interim, with its exception and reference; Death →
  the estate); the legacy settlements' pages as e2e-payroll-processor («قديمة», no act offered), Create GET/POST and MarkPaid 404, the
  settlements' checksum unchanged; the legacy report (API and script, the session's cookie by variable): **10 legacy settlements (Paid 4,
  Draft 3, Approved 3), no AdvanceFinalRecovery, no open installment to review** — the owner's list
  (`artifacts/plan64/vps/legacy-settlements-20261205T231358Z.csv`).
- **The eight picture checks** (older.env + sep062.env with the tag moved, each alone): 5/8 at first — PAY-59's and SEP-60's stored
  values were PLAN-63's (09:17Z); the demo gained two runs and their 425 lines before this plan's P0 (12:54Z: 32 runs, 5950 lines) and one
  more linked separation (SEP-60 «linked» 3 → 4). This plan did not take those checks' values before its deploy; its own before/after
  picture proves nothing moved across the deploy, so the values were refreshed from the checks' readings after it (runs `32|69c7…`,
  lines `5950|a528…`, linked 4) → **8/8**.
- Commit `936f12a8` (AcSep64VpsChecks; PLAN-62's and PLAN-59's newest-migration reading), gitleaks and forbidden PASS, pushed 23:26Z.
- **The 100 older server checks** (PLAN-63's 95 + AC-SEP-63's five; older.env + sep062.env + sep063.env, each alone) started 23:25:23Z.
- PR #67's first run (47578321423, on `0f59b5c6`; its prodlike-settlement job already green in 11 min 13 s) was cancelled by the push
  of `936f12a8`. The run on `936f12a8` (47582441093) failed its unit step at
  `ScriptInvocationArchitectureTests`: the new legacy-report server check called `pwsh -File` without `-ExecutionPolicy Bypass` (my local
  CI steps ran on `0f59b5c6`, before that file). Fixed in `9038da4b` (the guard and the unit architecture namespace 393/393 locally),
  gitleaks and forbidden PASS, pushed 23:50:41Z.
- PR run 47584575577 on `9038da4b` (23:50Z → 01:04Z): 16 jobs green — CI (unit, architecture, integration, Testcontainers), CodeQL,
  E2E, Gitleaks, every acceptance stage incl. **prodlike-settlement (AC-SEP-64)**, prodlike-cycle, identity, policy, leastpriv, lab-main,
  lab-rest, meta, final — and `Acceptance stage (prodlike)` red on one scenario: AC-SEP-61c's clean-up «d360e499… is Draft after the
  cancellation» (its own pre-execution cancel of a record; a path this plan does not touch; green on the local stack's main group). The
  other 101 of main and every isolated/s2s42 class green. The failed jobs re-run (`gh run rerun --failed`) 01:05:26Z.
- GitHub was unreachable from here for a moment (~00:00Z, `error connecting to api.github.com`); the next calls answered.
- **The 100 older server checks** (each alone, 23:25:23Z → 01:34:04Z, 2 h 9 min): **95/100** at first. Rerun alone 01:35Z:
  AC-IAM-53's screens tour (`net::ERR_NAME_NOT_RESOLVED` in Chromium: this machine's DNS flicker) and AC-OPS-39f (its browser tour after
  recreating every service hung 20 min, the blame limit) — both **pass**; AC-WF-46's sweeps check reads a sweep cycle from idcard-web's
  log, and idcard-web had just been recreated by AC-OPS-39f — rerun once a 10-minute cycle has passed. The two left, as in PLAN-61..63:
  `AC_POL_47` the migration (`artifacts/plan47/vps/fingerprint-before.json` gone with the Windows machine) and `AC_POL_49` the migration
  (`Core.Recruitment`, `IDCard.Lifecycle` drafts from PLAN-59's checks).
- AC-WF-46 rerun at 01:46Z still read no cycle (8 s, the first cycle after the recreation not yet logged); rerun at 01:49:54Z
  **passed** (15 s) → the older checks **98/100** (only `AC_POL_47` and `AC_POL_49`, the known environment items).
- PR run 47584575577 attempt 2 (the failed jobs, 01:05Z → 01:47Z): `Acceptance stage (prodlike)` green → **18/18 checks green**,
  MERGEABLE/CLEAN on `9038da4b`.
- The server checks' rewrites of committed `acceptance-evidence/` (AC-INT-37, MSG-40, OPS-36/38/39) and of `testdata/*/out/` restored
  with `git checkout`; their four stray `summary.md` files and `reports/msg040-replay-server-20261206T000422Z.json` moved to
  `artifacts/plan64/vps/stray/` (not committed).
- Server changes left by P8 and their undo: the backup folder `/opt/hrm/backups/pre-plan64-20261205T224206Z` (delete when no longer
  needed); `/tmp/sep064-picture-v2.sh` (removed 2026-12-06T01:56:10Z, P9; disk 43 GB free); the deploy of `0f59b5c63236` (undo: `scripts/vps/deploy.ps1 -Rollback`, not
  advised — the SEP064 migrations' data would stay). No separation executed, no settlement approved/recalculated/requested/paid, no
  batch, no framework version imported/published, no rule changed, no realm user, no Keycloak write.
- Finished (UTC): 2026-12-06T01:52Z (P8).

## P9 — the final report, the merge (started 2026-12-06T01:53Z)

- `reports/plan64-final-report.md` completed: §13 results (local CI, PR #67's runs), §14 the server (98/100 older checks, 8/8
  pictures, 5/5 PLAN-64), §18 timing (phases, builds, stacks, AC-SEP-64's runs and payroll months, deploy, Actions minutes:
  build 50, PR runs 295 + 104 cancelled, 719 two attempts) with `scripts/plan-timing.ps1 -From 25 -To 67`.
- `.github/workflows/ci.yml`: `prodlike-settlement`'s limit 45 → 17 from its measured 11 min 13 s and 10 min 12 s on PR #67's runs
  47578321423 and 47584575577 (QA-066's rule, about 1.5 times the longer); then 25 (below): Qa066/CiSteps unit tests 138/138, `pay059-validate` PASS, actionlint 0. A change under `.github/` moves the acceptance code
  tree's hash, so the PR's run after this commit runs every stage again.
- Commits `a27360fd` (the limit 17) and `230029d1` (the final report, the runbook's server table, this file); gitleaks, forbidden,
  actionlint PASS; pushed 02:03:59Z. Run 47596273011 on `230029d1` (02:04Z → 03:15Z): **18/18 green**, MERGEABLE/CLEAN — but
  `prodlike-settlement` took **16 min 6 s** (its stage step 13 min against 7 on the earlier runs: the runners' load), a minute under
  its new limit. Not merged on that margin: the limit 17 → **25** (QA-066's rule on the longest of the three runs, 16 min 6 s), and
  CI again.
- Commits `7c782858` (the limit 25) and `7289eba0` (the report and this file), gitleaks, forbidden, actionlint PASS, pushed 03:22:05Z. Run
  47602890227 on `7289eba0`: every job green but `Acceptance stage (prodlike)`: AC-WF-46j «تعذّر الوصول إلى محرك الاعتماد» right after
  the s2s42 overlay recreated the services (the known s2s42 flake of PLAN-56, PLAN-62, PLAN-63 and FIX-CAREERS-REF; green on this PR's
  two earlier runs; a path this plan does not touch). The session was idle until 19:32Z; the images artifact still valid (to
  2026-12-07T03:40Z): the failed jobs re-run 19:33:43Z.
- Run 47602890227 attempt 2 (the failed jobs, 19:33Z → 20:14:53Z): `Acceptance stage (prodlike)` green → **18/18 green** on
  `7289eba0`, MERGEABLE/CLEAN. `prodlike-settlement` 14 min 10 s on this run (limit 25).

### The merge

- PR #67 https://github.com/omardefdev/HRManagement/pull/67 merged with `gh pr merge 67 --merge` at 2026-12-06T20:15:46Z, every check
  green on its head `7289eba0` (MERGEABLE, CLEAN, 18/18): Acceptance pass (35s); Acceptance images pass (17m53s); Acceptance stage
  (lab-main) pass (23m33s); Acceptance stage (lab-rest) pass (16m49s); Acceptance stage (leastpriv) pass (7m28s); Acceptance stage
  (meta) pass (40m57s); Acceptance stage (prodlike) pass (37m4s); Acceptance stage (prodlike-cycle) pass (17m52s); Acceptance stage
  (prodlike-final) pass (47m23s); Acceptance stage (prodlike-identity) pass (22m36s); Acceptance stage (prodlike-policy) pass (13m35s);
  Acceptance stage (prodlike-settlement) pass (14m10s); CI pass (41m26s); CodeQL pass (16m59s); Dedupe post-merge run pass (7s); E2E
  pass (16m33s); Gitleaks pass (50s); Reuse check pass (29s).
- Its runs: 47578321423 (`0f59b5c6`, cancelled by the next push; prodlike-settlement already green), 47582441093 (`936f12a8`, unit
  `ScriptInvocationArchitectureTests`, cancelled by the fix), 47584575577 (`9038da4b`: AC-SEP-61c's clean-up flake, then 18/18 on the
  re-run), 47596273011 (`230029d1`, 18/18 but prodlike-settlement 16 min 6 s of its limit 17), 47602890227 (`7289eba0`: AC-WF-46j's
  s2s42 flake, then 18/18 on the re-run). The GHCR build 47578441739 (`0f59b5c63236`, deployed on the demo; the commits after it touch
  tests, CI limits and documents only).
- Actions minutes (job time): the build 50; the PR runs 295, 104, 719, 359, 681 — 2,208 in all.
- **Merge commit** `87c19e26fa74` on main; `main` = `origin/main` = `87c19e26fa74` after `git pull --ff-only`.
- **Post-merge run** 47696528720 on main: success, 20:15:49Z → 20:16:56Z (the green run reused).
- main's scheduled run 47636563212 (10:05Z, on `8e99e0c9`, before this merge) failed on the same AC-WF-46j flake: a follow-up for its
  readiness wait after the s2s42 overlay (not this plan's path).
- Merged by agent on owner instruction (UTC): 2026-12-06T20:15:46Z

## Next step (exact)

PLAN-64 is merged. Nothing left but stopping the keep-awake (PID 2108500) — done at the end of this turn. The backup folder
`/opt/hrm/backups/pre-plan64-20261205T224206Z` stays on the demo until the owner deletes it.
