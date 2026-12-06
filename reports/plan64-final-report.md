# PLAN-64 — the final settlement of a separation (SEP-E): final report

Branch `feature/plan-64-sep-final-settlement` from `origin/main` `8e99e0c9` (PLAN-63 merged, PR #66). Progress, decisions D1..D27 and every
timestamp: `reports/plan64-progress.md`. Written in English; the closing summary to the owner is in Arabic.

## 1. Summary per phase

| Phase | What it delivered | Finished (UTC) |
|---|---|---|
| P0 | Timing, keep-awake, preconditions, baseline (build, filters, inventories, demo picture, a baseline stack) | 2026-12-05 13:55 |
| P1+P2 | The inputs (HR.Core's service record over S2S, the execution's snapshot, the prorated leave balance, messages v4), the rules (`EosRule` in the version, packs `eosRules[]`, fingerprint v3, the legacy versions' interim rules), the one calculator, the ledger's mark | 14:32 |
| P3 | The governance (approve / recalculate / request payment, SoD, a state machine with its hold), the run-less final-settlement batch on PLAN-58's path, `Paid` only from its settlement, the clearance's consumer, the estate's hold, PLAN-63's follow-ups | 15:22 |
| P4 | AC-SEP-64a..i, the fixture's options, the registry's stack, CI placement, `sep064-validate.ps1`, the legacy report, the reference check | 16:19 |
| P5 | Images, the local stacks (AC-SEP-64 alone, again alone, and on a fresh stack; the other groups), the independent review and its fixes | see §18 |
| P6 | The documents, the golden cases' table | see §18 |
| P7–P9 | Local gates, the release branch and PR, the demo server, this report, the merge | §14, §18 |

## 2. Commits

`git log --reverse origin/main..` on the release branch:

- `e2c9b2b8` PLAN-63's merge note (cherry-picked); `475ba883` this plan's prompt.
- `67a0f458` feat — the inputs and the rules (P1+P2 in one commit, D8).
- `3c579b34` feat — the governance and the payment (P3).
- `59694d33` test — AC-SEP-64a..i, CI, the scripts (P4); `78b7a122` the reference check's findings.
- `69c44116` test — AC-SEP-64 on the stack (D-PAY-20's refusals, a's leave entitlement).
- `7e2151da` fix — the independent review's findings (D26).
- `40903344` test — the month's gate decided at the test.
- The documents (P6), the final report and the merge follow (§14).

## 3. Decisions applied and deviations

Each item of «Where this prompt departs from the plan's text», with its outcome:

- **A rule's regime is the service regime, in the version governing the effective date** — `EosRuleResolver`,
  `GetGoverningConfigurationAsync`; the two special regimes read `LAW_50_2004` and name it in the inputs (`RegimeNote`).
- **The special regimes follow D-SEP-2** (a pension: no gratuity) — in the law50 pack and the migration.
- **A rule's status is the framework's own** (`Interim` + an STR-002 exception); `EX-STR2-LAW53-UNCERTIFIED` added to the catalog and the
  register.
- **The legacy versions carry the interim rules** (the seed for a fresh install, the migration for existing v1 `LAW_50_2004`/`LAW_53_2021`),
  outside their v1 fingerprint (D11); a v2 version is never changed.
- **The four old fields stay in a version's content** (no v1/v2 fingerprint moves), with no C# default, read by no calculation.
- **`HashSchemaVersion` 3 = v2's content plus the rules**; a v2 version stays v2.
- **The service start is the current episode's** (a rehired employee's previous episode is never counted again).
- **The service-record endpoint has its own controller and S2S policy** (`HrCoreServiceRecordS2S`, hr-contracts and payroll only).
- **A recalculation reads HR.Core's service record again and keeps the execution's leave balance.**
- **The settlement's batch has no run** (`PaymentBatchSource.FinalSettlement`, the settlement on the batch and its one order; every reader
  of a batch's or an order's run adapted — the inventory in `reports/plan64-baseline.md`).
- **A new `FinalSettlement` run is refused**; the seeded and existing ones stay as history.
- **Free `CorrectionRecovery` deductions join the settlement** as recovery lines, marked like the installments.
- **No new persona**; the debt copy is a copy of `a-leaver` given an advance on HR.Contracts' path (D21).
- **AC-SEP-64f's dual role:** `a-payroll-multirole` holds every payroll role, and PLAN-58's conflict check (D-PAY-20) refuses its token
  every financial act (403) before the settlement's own rule — asserted as such (D23); the rule behind it is proved by the unit and
  integration tests.
- **The scenarios' months are the class's own** (registry stack `prodlike-settlement`, D-PAY-22 and `rehire-month`, D22).
- **AC-SEP-64g's «version without a rule» is one named SQL allowance** (a reversible re-key, undone in `finally`).
- **The golden cases' table is a committed document** (`docs/fun-separation/sep064-golden-cases.md`, kept equal to the calculation by a
  unit test).
- **The evidence of record is the PR run's artifact**; nothing committed under `acceptance-evidence/`.
- **The demo** gets the migrations and read-only checks only.
- **The work is pushed and merged by the agent** (P-18).

Other decisions, D1..D27 in the progress file — among them D5 (AC-SEP-64's own stage job), D6 (the installments' due dates allowance), D7
(an inactive `LAW_53_2021` v1 per acceptance agency), D9 (no snapshot faults the party), D16 (the clearance per separation, ordered with
the party by the separation's advisory lock), D20 (the legacy report's read-only API), D25 (AC-SEP-64h and AC-IAM-53 never share a
stack), D26 (the independent review's fixes) and D27 (AC-MSG-40e's synthetic separation now faults Payroll's party). No deviation defers
part of the plan.

## 4. The inputs

- **HR.Core's service record** (`GET api/internal/employees/{id}/service-record?asOf=`, `ServiceRecordRules.Build`): the employment records
  up to the effective date; an end-of-service marker on or after it is ignored, so a recalculation reads the same episode (D2). The
  **service start** is the current episode's — the earlier of the hire date and the first record for someone never separated, the first
  record after the last earlier marker for a rehired employee; the **interruption days** are the gaps between an ended record and the next.
- **The leave balance** (`SeparationLeaveBalanceCalculator`, D-SEP-3): the effective year's annual entitlement prorated to the effective
  date minus what was used, plus the remaining of up to `Separation:Settlement:LeaveCarryOverYears` (1) previous years; a negative balance
  pays nothing (D3).
- **The snapshot**, frozen on `SeparationRecords` in the execution's save and sent on `IStartSeparationSaga` / `IExecuteSeparationParty` v4
  (D1). A command without it (a separation older than PLAN-64, or a synthetic one) faults Payroll's party (D9).
- **The profile**: the active pay profile the separation closes, or the latest one; base and fixed allowances in force on the effective date.
- **The years**: by the calendar from the service start (moved by the interruptions) to the effective date, its day included.

## 5. The rules

`EosRule` per version: regime, separation type or `*`, gratuity mode and tiers, base, leave payout with its cap and divisor, the last days,
the tax treatment, the payee, its legal reference, status and exception. Packs: `law50-interim.json` (law50 and the two special regimes,
each with a Death rule for the estate) and the new `law53-interim.json` (0.5 up to 5 years, then 1.0). Fingerprint v3 = v2's canonical
text plus the sorted rules. The legacy v1 versions gain the same interim rules (the seed and the migration; a parity test keeps them equal
to the packs). The deciding version governs the **effective date** for the record's payroll regime (PLAN-54's order). No rule → the
party faults «لا قاعدة نهاية خدمة منشورة للنظام …/النوع …», an intervention, no settlement.

## 6. The calculation

`EndOfServiceCalculator` — pure, explained lines (basis, quantity, rate, amount, explanation, legal reference):

1. **FinalPay** — one line per unpaid month, from the day after the last posted regular period that paid him (never before the service
   start or his first pay) to the effective date, prorated by the version's basis (D10); 0 when a posted run covered the date. A regular
   run never pays a leaver's last days again: his profile is closed at the effective date and inactive profiles are not in a run
   (checked on the stack: the September run that followed a's separation had no line for him).
2. **LeavePayout** — `max(0, min(balance, cap)) × base ÷ the rule's divisor` (no cap = «pending ratification»).
3. **Gratuity** — none for a regime with a pension; by the rule's tiers otherwise (the last tier open).
4. **OverpaymentRecovery** — a posted line's gross × the working days after the effective date ÷ the period's working days; the free
   correction recoveries.
5. **AdvanceRecovery** — every unapplied installment once, in one line; marked `SettledBySettlementId` in the settlement's save, excluded
   by the run's loader, refused by a run's write that loaded it before the settlement committed.
6. **Tax** — only for a taxable rule, by the version's brackets.
7. **Net** = entitlements + recoveries: positive → `NetPayable`; negative → `ReceivableAmount` and one `EmployeeReceivable` (never cut to 0).

Determinism: the inputs' JSON and the rule make `InputsHash` (SHA-256); the same inputs give the same lines and hash.

## 7. The governance

Fields: `CalculatedBy` (null = the party), `RecalculatedBy/At/Reason`, `ApprovedBy/At`, `PaymentRequestedBy/At`, `PaymentBatchId`,
`BankAccountId`, `PaidAt`, `PaymentReturnReason`, `Revision` (the lines keep every revision), `ClearanceStatus`, `PayeeKind`,
`StatusBeforeHold`, `HoldReason`, `FrameworkVersionId`, `EosRuleId`, `InputsJson`, `InputsHash`, `IsLegacy`. The state machine: Draft →
Approved → PaymentRequested → Paid; `OnHold` at any stage before Paid, its stage kept; `Cancelled` by the compensation. SoD: the approver
is none of its makers; the requester is neither the approver nor a maker; the sender of its batch is neither (D13). Every settlement older
than PLAN-64 is legacy and read-only.

## 8. The payment

`RequestEosPaymentCommand` (approved, not held, employee payee, a positive net, a verified account) → the issuer's second entry makes the
batch (`EOS-{settlement}-{attempt}`, source FinalSettlement, no run) and its one order (`eos:{settlement}:{attempt}`). Every reader of a
batch's or order's run and line adapted: the ledger's sum rule, the SoD, the gate's settlement branch (the employee's holds, critical
alerts, a shared or retired account), the bank file (an empty run column, the effective date as period), the coordinator, the order
service, the pinning and repinning (a retired pinned account follows the newly verified one), the funding decision (refused for a
settlement's batch), the views. `Paid` only in `SettlePaymentBatchHandler`, for the settlement's current batch; a rejection or return takes
it back to Approved with its reason. `SeparationClearanceStatusConsumer` holds a settlement «بانتظار براءة الذمة» until Closed (the latest by
`ChangedAt`, before or after the settlement, ordered with the party by the separation's advisory lock); an estate's settlement is held
«بانتظار حصر الإرث» and its payment refused.

## 9. PLAN-63's follow-ups

- **The compensation** cancels a Draft or held-Draft settlement, releases its installments' and recoveries' marks and cancels its
  receivable; an Approved, PaymentRequested or Paid stage faults «تسوية معتمدة — يلزم عكس مالي» (no money moved).
- **The rehire**: the previous episode's settlement, lines and marked installments stay; the new episode's first run applies none of them
  (AC-SEP-64h, `Sep064SettlementPostgresTests`); the next settlement counts the current episode only.
- **The older `AdvanceFinalRecovery` deductions**: the migration marks one settled when its separation's settlement exists (PLAN-63's
  marker, or the employee's one settlement); the rest, a recovery marked by a legacy settlement never paid, and the open installments of
  employees with a legacy settlement are listed by `sep064-legacy-settlements-report.ps1` for a person to review.

## 10. AC-SEP-64a..i

People: payroll-processor, payroll-approver, a-payroll-approver-2, a-payroll-poster, a-payroll-multirole, the auditors (M0's review),
a-contracts-maker, a-contracts-checker, central-a, a-compliance, a-management-approver, a-logistics-maker (its checker for the custody).
Every value asserted is computed in the class from the rule's row and the scenario's inputs; each scenario's table is in its evidence
(`db-checks-64x.json`).

| | Scenario | Proved |
|---|---|---|
| a | law50, hired at M0's start with a record from 2006, an advance of 6 installments (3 applied by M0's posted run), resigned in M0+1 | years from 2006 by the calendar, no gratuity, FinalPay of M0+1's unpaid days, LeavePayout by a real balance, one AdvanceRecovery for the 3 unapplied, a reference on every line, the hash; no AdvanceFinalRecovery |
| b | an a-leaver-53 copy with a record from 2019, EndOfContract | law53, years from 2019, gratuity by the tiers (its placeholder profile has base 0: the years per tier are what it proves) |
| c | a copy with an advance of 100 000 | AdvanceRecovery of every installment, net < 0 → a receivable of −net, net payable 0 |
| d | hired at M0's start, M0 posted in full, resigned on M0's 20th | OverpaymentRecovery = the posted gross × the working days after ÷ M0's working days; FinalPay 0 |
| e | hired the previous month, a verified account, custody | held while the custody is open (approved at its stage, its payment refused with the hold); the custody returned → Closed → the request → one batch, one order to the verified account → process, ack, the settlement by two people → Paid; the multirole's approve and request refused (D-PAY-20) |
| f | a copy terminated | Create GET/POST and MarkPaid → 404; the multirole's recalculation and approval → 403; payroll-processor recalculates (revision 2), his approval → 403; payroll-approver approves |
| g | the governing version's law50 rules re-keyed (the allowance) | the party Faulted with the missing rule's message, an intervention, no settlement; the rules put back, the intervention resumed → the settlement → Completed |
| h | a copy settled with 6 unapplied installments, rehired | the rehire month's run (calculated, then cancelled): his line has none of the previous episode's installments |
| i | a copy's Death with its certificate | PayeeKind Estate, OnHold «بانتظار حصر الإرث», approved at its stage, its payment refused |

Months (registry stack `prodlike-settlement`): M0 by D-PAY-22 (2026-08 on a fresh stack), left posted with its pending batch; h's month is
the rehire's start (2026-12), its run cancelled. Local runs: run 1 7/9 (the multirole's 403s; zero leave balances → D23, D24); runs 2 and 3
alone on the same stack 9/9 (3 min 32 s, 3 min 17 s); run 4 on the review-fixed image 7/9, a and d blocked (no month left on that stack)
and skipped → the gate decided at the test; run 5, a and d fail as blocked required scenarios; run 6 on a fresh stack with the fixed image
9/9 (3 min 44 s).

## 11. The existing tests and checks that changed

- The removed calculations' tests (`Phase2Tests`, `Phase7`, `PayrollEngine_CalculateEndOfServiceReal*`) moved to `EndOfServiceCalculator`
  with values from a rule; `PayrollEnginePipelineTests` (a debt beyond the entitlement is a receivable).
- `Sep063PayrollCompensateTests`, `Sep063CompensationPostgresTests` (the new statuses and marks); `ContractSeparationChain*`,
  `MassTransitConsumerTests`, `IdempotentConsumerTests`, `OutboxAtomicityIntegrationTests` (v4, the snapshot, the lock); the hosts that do
  not recalculate hold a refusing service-record client.
- PLAN-54: `Pay054HashV2Tests`, `Pay054CloneCarriesEverythingTests`, `Pay054FrameworkPackImporterTests`, `Pay054FrameworkGovernanceTests`,
  `Pay054EmptyDatabaseFirstRunPostgreSqlTests`, `Pay054FrameworkHttpTests` (an imported law50 pack is now v3), `Pay054V2RunPostgreSqlTests`
  (its reload includes the rules), `AcPay54LegalFrameworkTests` (the rules counted).
- PLAN-56/58: `Pay058SinglePaymentPathArchitectureTests` (the issuer's second caller), `PayrollRunLifecycleIntegrationTests`,
  `Pay056ReviewFixTests` (a correction whose recovery a settlement took is not reversed).
- Guards: `InterfaceTextGuardTests` (the settlement page names its codes), `Pol049RulesInventoryTests` (the inventory regenerated),
  `syr001-validate.ps1` (the governing lookup), `pay056-validate.ps1` / `Pay056NetComputationArchitectureTests`.
- AC-SEP-60g keeps its meaning (a rejection writes nothing in Payroll). AC-MSG-40e's synthetic separation now faults Payroll's party
  (D27); its outbox assertions are unchanged.

## 12. The guards and their own negative tests

`scripts/sep064-validate.ps1` (`-SelfTest`: 19 planted defects refused): the class required, alone in its group and stage job, owned by
PLAN-64, its months in the registry; no old path left; no settlement made outside the separation's handler and the seeds; no legal number
in the calculator; the old fields read only by the version's own content; no `AdvanceFinalRecovery` created; the loader excludes settled
deductions; `Paid` only in the settle handler; two issuer callers; the packs' interim rules cite catalog exceptions and the parity test
exists; the two migrations without a BOM, FORCE restored; no SQL write in the class but its three named allowances.
`sep064-legacy-settlements-report.ps1 -SelfTest` (lists of 0, 1 and 2). `pay059-validate.ps1`, `Pay059PayrollMonthsRegistryTests`,
`Qa066WorkflowTests` and `AcceptanceCiScopeTests` over the new stage job.

## 13. Results

The PR run's artifact (folder `AC-SEP-64`) is the evidence of record (§14). Locally:

- Unit: the full suite at P3 7882/7883 (one inventory guard, fixed); the plan's filters after the review 739/739.
- Architecture 444/444. Integration (Testcontainers on) over the plan's areas: 262/267 at P3 (the five fixed), 216/216 after the review.
- Acceptance on the local prod-like stack: AC-SEP-64 (§10); journey 1/1; main 100/102 (AC-IAM-53a/d refused by the current-month runs
  AC-SEP-64h leaves on a shared stack — D25 — and 5/5 alone on a fresh stack); the isolated classes each alone, all green; AC-SEP-62
  8/8 and AC-SEP-63 8/8 alone; s2s42 9/10 (Ac42i, the known local-only failure without `kubectl`); AC-PAY-59 1/1 on its own fresh stack;
  leastpriv 9/9 (guard PASS); lab journey 1/1 and main 159 + 1 skipped (Ac09's shadow case, not required) with AC-24 and AC-25.
- Local CI steps in a fresh clone of `0f59b5c6`: 91 passed, 1 not run (`Verify Docker builds`) — unit 7886, architecture 444,
  integration in-memory 718 (+4 skipped), Testcontainers 369 (+1 skipped), the Release build `-warnaserror`; `plan035-prepush` PASS.
- **PR #67** (https://github.com/omardefdev/HRManagement/pull/67): run 47584575577 on `9038da4b` — attempt 1 (23:50Z → 01:04Z) every job
  green but `Acceptance stage (prodlike)`, one scenario of AC-SEP-61c whose own clean-up cancel left a Draft record (a path this plan does
  not touch; green locally); attempt 2 of the failed jobs (01:05Z → 01:47Z) green: **18/18 checks, mergeable, clean**. AC-SEP-64's job
  `prodlike-settlement` 10 min 12 s (11 min 13 s on the first run, `47578321423`, on `0f59b5c6`; 16 min 6 s on run `47596273011`, on
  `230029d1`, all 18 checks green, its stage step 13 min against 7: its limit 45 → 17 → 25 by QA-066's rule, about 1.5 times the
  longest). Before it, the run on `936f12a8` failed `ScriptInvocationArchitectureTests` (the new server check's
  `pwsh -File` lacked `-ExecutionPolicy Bypass`; fixed in `9038da4b`). The evidence of record: that run's artifact, folder `AC-SEP-64`.

## 14. The server

- **Before** (2026-12-05, P0 12:54Z and again 22:42Z): the demo ran `61d2711d4d20` (PLAN-63, on `origin/main`), 16 containers healthy,
  49 GB free, the pinned ED25519 key. 10 seeded settlements (Approved 3, Draft 3, Paid 4); no AdvanceFinalRecovery; the versions
  `LAW_50_2004` v1 (active), `LAW_53_2021` v1, `CIVIL_SERVICE_2026` v1 and 14 `LAW_50_2004_CHK54` v2 drafts; 32 runs, 7 batches.
- **Backup** `/opt/hrm/backups/pre-plan64-20261205T224206Z` (700, files 600): `pg_dumpall.sql` 112,453,672 bytes with 17 `CREATE
  DATABASE`, `env.backup`, `SHA256SUMS` verified. Undo: delete the folder when not needed.
- **Build** on GitHub Actions (`deploy.yml`, `action=build`, run 47578441739): 22:42:59Z → 22:57:07Z (14 min 8 s), every image job green.
- **Deploy** `0f59b5c63236` (= `release/plan-64` at `0f59b5c6`): 22:57:51Z → 23:08:11Z (10 min 20 s), first attempt; bootstrap 87 s (the
  two SEP064 migrations by their migrator roles); smoke 50 pass, 0 fail, 1 warn (the client-side port check, as before).
- **The migrations' result**, exactly P0's prediction: `LAW_50_2004` v1 gained 6 interim rules and `LAW_53_2021` v1 2; no other version;
  the 10 settlements legacy; no AdvanceFinalRecovery to mark; FORCE back on the seven tables. Every other checksum (rows as JSON minus
  the columns the migrations add) identical before and after: nothing moved.
- **Checks** (evidence under `artifacts/plan64/vps/`, local): `AcSep64VpsChecks` **5/5** at once; the eight picture checks **8/8** — their
  stored values were PLAN-63's (09:17Z) and the demo had since gained two runs and their lines (before this plan's P0) and one linked
  separation; this plan did not read those checks before its deploy, but its own before/after picture (rows as JSON minus the new columns)
  proves nothing moved across it, so their values were refreshed from the readings after it. **The 100 older checks** (PLAN-36..63, each
  alone, 2 h 9 min): 95 at first; AC-IAM-53's tour (a DNS flicker here), AC-OPS-39f (a tour that hung) and AC-WF-46's sweeps (its service
  just recreated; rerun after a 10-minute cycle) pass alone → **98/100**; the two left are PLAN-61..63's known environment items
  (`AC_POL_47` the migration: its local fingerprint file left with the Windows machine; `AC_POL_49` the migration: two drafts from
  PLAN-59's checks). Final smoke `-RequireIntegrationWiring` 50 pass, 0 fail, 1 warn; 16 containers on `0f59b5c63236`, healthy; 43 GB free.
- **Rollback note**: `scripts/vps/deploy.ps1 -Rollback` brings back `61d2711d4d20`; possible, not advised — that tag does not know
  `OnHold`, `PaymentRequested` or `PaymentBatchSource.FinalSettlement` (a settlement or batch carrying one fails its pages there), reads
  the v4 messages as v3, and shows Create and MarkPaid again. Fix forward; restore the backup only if data was damaged.

## 15. Changes for operators and API clients

- **The settlement's page** (`ui/payroll/EndOfService/Details/{id}`): the lines with their basis and reference, the rule, the inputs, the
  hold, the receivable, the batch. Acts (POST, antiforgery): `Approve` (`Payroll.Approve`), `Recalculate` with `reason` ≥ 20 characters
  (`Payroll.Process`), `RequestPayment` (`Payroll.Post`). A token with conflicting payroll roles passes none (D-PAY-20).
- **Gone**: `EndOfService/Create` (GET and POST) and `MarkPaid` — 404. «مدفوعة» comes from the final-settlement batch's settlement.
- **Payment batches**: a new source `FinalSettlement` (3); a batch and its orders may have no run and no salary line and then carry
  `endOfServiceSettlementId` (`GET api/payroll/payment-batches/{id}` shows it); such a batch takes no funding decision.
- **Statuses**: `OnHold` (with the held stage) and `PaymentRequested`; `EmployeeReceivable` (Open/Cancelled) for a negative net.
- **New read-only API**: `GET api/payroll/end-of-service/settlements/{id}`, `GET api/payroll/end-of-service/legacy-report` (Module.Payroll,
  central scope).
- **S2S**: `GET api/internal/employees/{id}/service-record?asOf=` on HR.Core (policy `Service.HrCoreServiceRecord`: hr-contracts and payroll,
  scope `hr-core.lookup`), in the wiring matrix.
- **Messages**: `IStartSeparationSaga` and `IExecuteSeparationParty` v4 (`ServiceStartDate`, `ServiceInterruptionDays`, `LeaveDaysBalance`,
  `LeaveBalanceBasis`); Payroll consumes `ISeparationClearanceStatusChanged`.
- **A new `FinalSettlement` payroll run is refused** («التسوية النهائية تُحسب في صفحة التسوية، لا في تشغيل»).

## 16. For the owner

- **The legacy report on the demo**: 10 legacy settlements (Paid 4, Draft 3, Approved 3), no AdvanceFinalRecovery, no open installment
  to review (`artifacts/plan64/vps/legacy-settlements-20261205T231358Z.csv`, local). Nothing to decide on the demo now.
- **The golden cases' table** for the legal and payroll signatures: `docs/fun-separation/sep064-golden-cases.md` (cases a, b, c, d and
  a death; a signature table at its end).
- **The law 53 exception** `EX-STR2-LAW53-UNCERTIFIED` (catalog and register) needs its legal and payroll signatures like law 50's.
- **The interim rules expire with STR-002's exceptions on 2027-01-31**: the signed rules must replace them before then (a new version
  imported, approved, attested and published), or the settlements of later effective dates fault their party.

## 17. Items other plans own, and defects for later plans

- Wave 2: the estate's heirs and their payment; charging a lost asset to the leaver; collecting a receivable; the signed rules; a tax on
  end-of-service where a regime says so; the self-service view of one's settlement.
- PAY-I (wave 2): the automatic bank channel (send and acknowledgements).
- **Found here, for a later plan**: the run's loader takes an *active* pay profile whatever its start — a rehired employee whose new
  profile starts after the period was paid a full month in a past month's run on the shared local stack (§13; older than this plan,
  exposed by PLAN-63's rehire). An ack that reuses a channel reference across two attempts of one settlement meets the attempt's unique
  index (no money moves). `RecalculatedBy` keeps the latest recalculator only.

## 18. Timing

- **Total wall-clock**: started 2026-12-05T12:45:41Z (the progress file's first line); the merge time is in the progress file's merge
  note. Phases (UTC, finished): P0 13:55, P1+P2 14:32, P3 15:22, P4 16:19, P6 19:27 (beside P5's stacks), P5 21:30, P7 22:41, P8 01:52
  (2026-12-06).
- **Active time and stops**: one stop — the session ended at about 20:30Z while the migrator image built (the build killed, exit 137, no
  reboot) and resumed from the progress file at 20:35Z (5 min). GitHub was unreachable for a moment near 00:00Z. Waiting for CI: the PR's
  run 23:50Z → 01:47Z (with one re-run of the failed jobs), during which the demo's checks ran.
- **Builds**: the solution 14 s to ~8 min (incremental to Release in the clone); the 16 acceptance images 23 min 6 s (one at a time), the
  payroll image again 1 min 49 s; the migrator 20 min (after a 30-min attempt stopped in its bundles by NuGet resets and one killed with
  the session).
- **Stacks**: prod-like 16 min 13 s (after a first `up` lost to RabbitMQ's health check under the start's load), 13 min 42 s, 15 min 33 s;
  lab 17 min 22 s; leastpriv 3 min 41 s (its job 10 min).
- **AC-SEP-64**: run 1 4 min 13 s (7/9), run 2 3 min 32 s (9/9), run 3 3 min 17 s (9/9), run 4 1 min 38 s and run 5 1 min 30 s (a and d
  without a month on an exhausted stack), run 6 3 min 44 s (9/9, fresh stack, review-fixed image); in CI 11 min 13 s, 10 min 12 s and 16 min 6 s with its stack.
  **Payroll runs in it**: each full run posts one regular month M0 of agency A (2026-08, 09, 10 on the first stack; 2026-08 on the fresh
  one) with its pending batch, and calculates then cancels one current-month run (h); e pays one final-settlement batch.
- **Other groups**: journey 22 s; main 21 min 19 s; isolated 18 min; AC-SEP-62 9 min 29 s; AC-SEP-63 6 min 15 s; s2s42 3 min 32 s;
  AC-PAY-59 6 min 38 s; AC-IAM-53 25 s; lab main 13 min 45 s. Local CI steps 67 min. The independent review 13 min; the reference check
  21 min.
- **Deploy**: GHCR build 14 min 8 s; deploy 10 min 20 s (bootstrap 87 s); the server checks: PLAN-64's 5 min, the pictures 8 min, the 100
  older 2 h 9 min, the reruns 6 min.
- **Actions minutes** (job time, from the API): the build 50; the PR runs 295 (cancelled), 104 (cancelled), 719 (two attempts); the run
  after the final report follows.
- `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 67` (before the merge; times in the machine's zone, +03):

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
PLAN-46      15 2026-11-07 23:33 2026-11-07 23:34 2026-11-28 07:17  False 487:…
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
PLAN-64      13 2026-12-05 15:45 2026-12-05 15:51 2026-12-06 00:31   True 8:39 
PLAN-66      12 2026-11-06 20:46 2026-11-06 21:03 2026-11-07 00:36  False 3:33 
PLAN-67      15 2026-11-13 11:06 2026-11-13 18:39 2026-11-22 15:34  False 212:…

Span = first commit -> merge (or last commit if not merged). WallClock = "Started (UTC)" in the progress file -> merge.
Note: without a merge commit, a later commit with the same plan scope (for example a live-run fix) extends that plan's End.
```

## 19. A readiness note

- **PLAN-65**: the rerun of wave 1 sees, at every executed separation, a calculated settlement with its lines, its hold (clearance or
  estate), its receivable when the net is negative, and `eos:{settlement}` as Payroll's evidence; a separation without a snapshot or a rule
  faults into an intervention.
- **Wave 2**: the estate's payment, a loss's charge, a receivable's collection, the signed rules (see §16).
- **The fixture** gained: a hired copy with a start date, an earlier employment record, an advance, an annual entitlement, a verified
  account, the custody's return. **The months** AC-SEP-64 holds: D-PAY-22's month on `prodlike-settlement` (left posted with its pending
  batch) and its rehire month (cancelled). **In CI**: the stage job `prodlike-settlement` (group `settlement`), required;
  `prodlike-final` waits for it.
