# PLAN-64 — baseline (P0; plan 0.2–0.4)

Taken on `feature/plan-64-sep-final-settlement` from `origin/main` `8e99e0c9` (PLAN-63 merged), 2026-12-05.

## 0.2 The build and the plan's filter

- `dotnet build HRManagement.slnx -warnaserror`: 0 warnings, 0 errors, 5 min 39 s.
- Filter `EndOfService|Eos|PayrollEngine_CalculateEndOfService|ContractSeparationChain|Pay00|Sep063`:
  - unit: **104/104** passed (40 s);
  - integration (in-memory; Testcontainers not enabled): **13 passed, 8 skipped** (the `Sep063CompensationPostgresTests`
    PostgreSQL cases, which run under `RUN_TESTCONTAINERS=true`), 0 failed.

## 0.3 The dependencies and their adapters

See «Readers of a batch's run» and «The paths» below for the full lists; the names found:

| Plan's assumption | Found on `8e99e0c9` | Adapter (this prompt) |
|---|---|---|
| PLAN-54: a framework version per `RegimeCode`, importable | `PayrollConfiguration` (`RegimeCode`, `HashSchemaVersion` 1/2), packs `docs/syr/payroll-framework-packs/` (`schema.v1.json`, `law50-interim.json` only), `PayrollFrameworkPackValidator`/`Mapper`, `PayrollConfigurationVersioning.ResolveGoverning(candidates, day, regime)` | rules as `EosRule` children; `HashSchemaVersion` 3 for a version with rules; a new `law53-interim.json`; the governing version of the **effective date** |
| PLAN-58: `PaymentBatchIssuer` (the one maker, explicit source) and `SettlePaymentBatchHandler` | both present; the batch and its orders require a run (and an order a salary line) | the run-less final-settlement batch (P-8): `PaymentBatchSource.FinalSettlement`, the settlement on the batch and order, run and line optional, every reader adapted |
| PLAN-63: `DeactivatedBySeparationId` | on `EmployeePayProfile`; the separation's deduction carries `SourceReference=SeparationRecordId={id}` | used as is |
| HR.Core `service-record` in `EmployeeLifecycleInternalController` under `HrCoreInternalS2S` | that controller's class policy is `HrCoreLifecycleS2S` (hr-contracts, hr-movements; no Payroll) | its own controller `EmployeeServiceRecordInternalController` under a new `HrCoreServiceRecordS2S` (scope `hr-core.lookup`, clients hr-contracts and payroll) |
| `ApprovedInterim` | the framework's `PayrollLegalValueStatus.Interim` with its STR-002 exception | the framework's own status |

## 0.4 The data — the demo (read-only, 2026-12-05T12:54Z, `artifacts/plan64/sep064-picture.sh`)

The demo runs `61d2711d4d20` (PLAN-63), 49 GB free. Full output: `artifacts/plan64/p0-picture-demo.txt` (not committed).

- **Settlements (10, all `DemoPayrollSeeder`'s, typed, every one with a seed `SeparationRecordId`, none with an inputs snapshot):**
  Approved 3 (net 4,477,000.00), Draft 3 (8,754,667.00), Paid 4 (7,027,333.00). **All ten become legacy** (P-7).
- **`AdvanceFinalRecovery` deductions: none.** The demo's 500 deductions are the seed's `DED-*` codes, all applied. Nothing for the
  migration's marking step or the legacy report's deduction list.
- **Unapplied `AdvanceRecovery` / `CorrectionRecovery` of employees in a terminal status (Terminated, Retired, Resigned, Deceased): none.**
- **Framework versions** (tenant `…0001`): `LAW_50_2004` v1 (schema 1, Published, from 2000-01-01, active — **governs every date**);
  `LAW_53_2021` v1 (schema 1, Published, from 2000-01-01); `CIVIL_SERVICE_2026` v1 (schema 1, Published); `LAW_50_2004_CHK54` v1..v14
  (schema 2, **Approved, never published** — PLAN-54's server checks; `ResolveGoverning` takes Published and Superseded only, so none governs).
  **The migration's rules step will meet two v1 versions:** `LAW_50_2004` and `LAW_53_2021` (the codes the packs carry rules for);
  the fourteen v2 drafts and `CIVIL_SERVICE_2026` are never changed.
- **Runs:** Regular 32 (status 8 = Posted 25, 2 = 5, 1 = 1, 4 = 1); **no `FinalSettlement` run**.
- **Batches:** 7 (Legacy 6: Pending 1, Processed 5; PayrollRunPosted 1: Settled 1); orders 425; files 2.
- **Separations:** Cancelled 7, Draft 10, Executing 16 (the seed's, no saga row); sagas 0.
- **Checksums** (count:md5 of every row): EmployeePayProfiles 425 `6211c6a2…`, EndOfServiceSettlements 10 `9be44771…`, DeductionRecords
  500 `67124a48…`, PayrollRuns 32 `ef722785…`, PayrollAdjustments 131 `6c40d81b…`, SalaryLines 5,950 `e041f6fd…`, PaymentBatches 7
  `5fac3810…`, PaymentOrders 425 `f175205a…`, PayrollConfigurations 17 `0f774cb5…` (the full list in the artifact).
- **Last migrations:** payroll `SEP063_PayProfileSeparationMarker`; hr_contracts `SEP063_ContractsCompensationMarkers`; hr_core
  `SEP063_SeparationEffects`.

**The prediction for P8:** `SEP064_SettlementGovernance` gives the interim rules to `LAW_50_2004` v1 and `LAW_53_2021` v1 (their
fingerprints unchanged: v1 hashes no rules), marks the ten settlements legacy, marks no deduction; `SEP064_SeparationServiceSnapshot`
adds columns only (no separation of the demo has a snapshot; none is executed there).

## The readers of a batch's run and an order's run and line (P-8; one read-only inventory, ~10 min)

`PaymentBatch.PayrollRunId` (required, FK to runs, unique index `IX_PaymentBatches_Run_BankRef` with the bank reference),
`PaymentOrder.PayrollRunId` and `SalaryLineId` (no database FK; index (run, employee); the idempotency key `payroll:{run}:{line}`).
33 product files depend on them. What each does for a batch with no run, and the adapter:

| Reader | Today | With no run (unadapted) | Adapter |
|---|---|---|---|
| `PaymentBatchIssuer.IssueAsync` | run-only; refuses any source but `PayrollRunPosted` | n/a | a second entry for a settlement (one order, the verified account), source `FinalSettlement` |
| `PaymentBatchLedger.CheckAsync` | payable = the run's lines | payable 0 → every send/ack/settle/reject «Broken» | payable = the settlement's net payable |
| `PaymentBatchSod.RefusalAsync` | sender ≠ run creator, approvers, funding decider | NullReference | sender ≠ the settlement's approver and recalculator (and creator when a person) |
| `ProcessPaymentBatchHandler`, `SubmitHeldPaymentOrdersHandler` | load the posted run; fraud scan of the run; gate; the run's job phase | «run not posted» forever; NullReference at the job | the settlement's branch: approved/payment-requested settlement, the employee's fraud scan, the gate, no job |
| `PaymentDisbursementGate.EvaluateAsync` | alerts and holds by run, employees from the run's lines | holds nobody; run-less alerts stop it | the settlement's employee: his holds, his critical alerts, his pinned account's retirement |
| `PaymentBatchFileWriter` / `PaymentBatchFileBuilder` | `FirstAsync` of the run; run id and period in each row | InvalidOperation / ArgumentNull (500) | the settlement's row: no run id, the effective date as period |
| `PaymentOrderCoordinator` legacy path | makes orders from the run's lines when none exist and the source is not `PayrollRunPosted` | would enter it (makes nothing) | only for `Legacy` and `Seeded` |
| `HeldOrderRepinning` | the order's line's account | skips the order (stays Held) | a settlement order is made only with a verified account; a held one is skipped by design and named |
| `BankAccountPinning.RetiredAndNotReleasedAsync`, `DisbursedLineIdsAsync` | line-driven | compile change only | line-driven (unchanged); the gate's settlement branch checks the pinned account |
| `CreateFundingDecisionHandler` | the batch's run and lines | 404 | refused for a settlement batch (no partial funding of one order) |
| `PaymentOrderService` (test-only caller) | the batch's run's lines | NullReference | run batches only |
| Reversal, cancel, `PayrollRunLifecycle`, run read API, run views | run-scoped queries | exclude a settlement batch | unchanged |
| `PaymentBatchesController`/API, `PaymentBatchHeldReport`, batch views | `Include(PayrollRun)`, run links | broken links, null run id in JSON | a link to the settlement; `endOfServiceSettlementId` in the JSON |
| `SettlePaymentBatchHandler`, `RejectPaymentBatchHandler`, `AckPaymentBatchHandler` | no run read | only through the ledger | `Paid` / back to `Approved` for a settlement batch |
| `Pay058SinglePaymentPathArchitectureTests` | the issuer called from `PostPayrollRunHandler` only | — | names `RequestEosPaymentHandler` as the second caller |

52 test files read a batch's or an order's run (unit 11, integration 25, acceptance 11 with `PayrollCycleDriver` and the VPS checks);
all keep a run's batch, so they compile against `Guid?` and keep their meaning.

## The paths (one read-only inventory, ~12 min)

- **Settlements created:** `EndOfServiceCalculation.CreateSettlement` (from `HandleSeparationCompletedHandler` and the dead
  `CalculateEndOfServiceHandler`); `EndOfServiceController.Create` POST (binds the entity; in
  `tests/architecture/entity-binding-allowlist/payroll.txt`); `DemoPayrollSeeder.SeedEndOfServiceAsync` (10 typed rows, a third each
  Paid/Approved/Draft). The acceptance seeder writes none.
- **Read:** the party's evidence (`eos:{id}` or `payroll:settled` when none), the compensation, the approve and mark-paid handlers,
  `DisciplinaryDeactivations` (a settlement refuses the restore), `PayrollReportsController` exports, `PayrollExportJobService`, the
  org-scoped Index (`tests/architecture/org-scope-allowlist/payroll.txt`), `Plan034ScopedIndexTests`.
- **Approved / paid:** `ApproveEosSettlementCommand` (no test sends it); `MarkEosSettlementPaidCommand`
  (`PayrollRunLifecycleIntegrationTests.MarkPaid_WhenApproverIsPayer_ReturnsError`). No URL of the page in any test, script or server check.
- **The calculations:** `EndOfServiceCalculation` (tests `Phase2Tests` 219-290, `PayrollEnginePipelineTests.Termination_EOS_NeverNegative`,
  `PayrollRegimeAndRulesTests` 25-35, `Phase7_BusinessLogicDepthTests` 67-95); `CalculateEndOfServiceReal` (tests only);
  `CalculateEndOfServiceCommand` (no sender). `Pay056NetComputationArchitectureTests` and `pay056-validate.ps1` allowlist its subtraction.
- **`AdvanceFinalRecovery`:** made by the separation's handler only; recovered by `AdvanceRecoveryRule` (with `AdvanceRecovery`);
  rejected by PLAN-63's compensation by its marker; tests `PayrollFinancialInvariantsTests`, `Sep063PayrollCompensateTests`.
- **`AdvanceRecovery`:** `HandleAdvanceApprovedHandler` (due dates from the approval day, monthly). **`CorrectionRecovery`:**
  `CorrectionRunHandlers` (free until a posted correction; `CorrectionRecoveryGate`).
- **The loader** (`PayrollPartitionInputLoader`): unapplied or this run's, approved, due by the period's end — no type filter, no settled filter.
- **The four old fields** are read by: `EndOfServiceCalculation` (the only calculation), the field sources (`GovernedFields`), the pack
  validator/mapper, the v1 and v2 hashes, the clone, the seed, the legal register seed, the edit page and view models, the packs and
  the register JSON; tests `Gov002LegalGoldenPackTests`, `Pay054*`, `Pay054FrameworkHttpTests`.
- **«Legacy or current»:** `IsLegacyFramework` (`HashSchemaVersion < 2`) read by the hash, the clone, the engine's statutory and tax
  rules, governance (fingerprint, interim, approve, attest), the reference data, the indicators (`>= Current`), the interim gate, the
  funding decision (`>= Current`), the export service, the controllers and views. The v2 canonical writes `Schema = CurrentHashSchemaVersion`.
  **Adapter:** `CurrentHashSchemaVersion` stays 2; a new `RulesHashSchemaVersion` 3; every «>= 2» answer unchanged for v2 and true for v3.
- **Counting deductions:** unit `LeaveAdvanceConsumersTests`, `Pay054ManualInputApprovalTests`, `DisciplinaryActionConsumerTests`,
  `PayrollDisciplinaryNoDeactivationTests`, `Sep063PayrollCompensateTests`; integration `MassTransitConsumerTests`, `Pay056*`,
  `Pay054MigrationPostgreSqlTests`; server checks `AcPay54VpsChecks.Pay54Inputs`, `AcPay56VpsChecks.Pay56FreeInputs`.
- **Server checks:** none of the 25 `*VpsChecks.cs` reads a settlement, the page or `MarkPaid`. `AcSep60` (acceptance) counts a
  leaver's settlements (`PayrollFootprintAsync`, `AgencyPayrollWritesAsync`).
- **The writers' lists:** `Pay054FrameworkWritersTests` (constructors: seed, clone, engine helper, importer; schema setters: the
  entity's default, the clone, the importer); `PayProfileWritersTests` (six; `HandleSeparationCompletedHandler` already named for PLAN-64).

## 0.4 The data — a fresh prod-like stack (main's images, 2026-12-05T13:54Z)

Reset + up 13:37:21Z → 13:53:55Z (16 min 34 s), verification Pass; read by psql with the same script; then `acceptance-reset.ps1`.

- **Settlements: 24, all `DemoPayrollSeeder`'s** (the acceptance seeder runs it for agencies A, B, C): Approved 7, Draft 7, Paid 10, every
  one with a seed `SeparationRecordId`, none with a snapshot. All become legacy (the seed itself marks them so from this release).
- **`AdvanceFinalRecovery`: none.** The 1,500 seeded deductions are the agencies' `AGENCY-X-DED-*` codes. **Unapplied
  `AdvanceRecovery` / `CorrectionRecovery` of employees in a terminal status: none.**
- **Framework versions:** one per agency, `LAW_50_2004` v1 (schema 1, Published, from 2000-01-01, active). **No `LAW_53_2021` version
  in an acceptance agency** (Program's three-version seed runs only on an empty database without the acceptance seeder): a law-53
  separation would find no version. This plan's acceptance seeder adds the seed's `LAW_53_2021` v1, inactive, per agency (a run still
  takes the active law-50 version first, so no payroll result moves) — decision D7.
- **Runs:** Regular 36 (status Posted), Correction 12 (four statuses × 3 agencies), **FinalSettlement 9** (statuses 3, 6, 8 × 3
  agencies, `SeedScenarioRunsAsync`): they stay as history; a new one is refused from this release.
- **Batches:** 36 (Seeded: Processed 33, Acked 3); orders 72; files 0; bank accounts 0.
- **Separations:** Draft 30, Executing 56 (the seed's, no saga row); sagas 0.
