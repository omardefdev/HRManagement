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
  AC-SEP-64h leaves on a shared stack — D25); the isolated classes each alone, all green; AC-SEP-62 8/8 and AC-SEP-63 8/8 alone; s2s42
  9/10 (Ac42i, the known local-only failure without `kubectl`). The other stacks: the progress file.
