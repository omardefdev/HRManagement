# PLAN-61 — Baseline (P0, «المرحلة 0»)

Taken on 2026-12-03 (UTC) on the owner's Linux notebook, branch `feature/plan-61-sep-legal-types-single-entry` from `origin/main`
`e569ce0a` (DEMO-PAY merged through PR #63 after FIX-CAREERS-REF's `fcfebe20`). Generated outputs are under `artifacts/plan61/` (not
committed); this file summarises them. The two code inventories were made by read-only subagents and are condensed here.

## 0.2 — Build and the plan's filters

- `dotnet build HRManagement.slnx -warnaserror`: **0 errors, 0 warnings** (4 min 27 s).
- The plan's filter `Sep060|Syr009|Separation|Medical|Disciplinary|Data002` (as `FullyQualifiedName~…`):

| Run | Result |
|-----|--------|
| Unit | **337 passed**, 0 failed (22 s) |
| Integration (SQLite/in-memory) | **72 passed**, 14 skipped (Testcontainers-only), 0 failed (51 s) |
| Integration, `RUN_TESTCONTAINERS=true` | **86 passed**, 0 failed (87 s) |

- Red on `main` before this plan, not this plan's (recorded, not chased): `scripts/pol049-validate.ps1` **FAIL (28)**, exit 1;
  `scripts/acceptance-baseline-validate.ps1` exit 1 (the committed summary's totals: «97 ACs: 0 proven, 0 passed but not proving,
  69 stale, 4 incomplete, 24 not run»; DEMO-PAY's evidence moved it from PLAN-60's 96/23).
- The unit run rewrote `testdata/syr009/out/validate-report.json`; restored with `git checkout -- testdata/*/out`.

## 0.3 — PLAN-37 in the built image

A baseline prod-like stack was started from the images on this machine (no image built at P0): `hr-contracts-web` and the migrator from
`46314a05` (PLAN-60's review fixes), payroll and compliance from `92f0c997`, hr-core and the gateway from `f5cd7209` (FIX-CAREERS-REF).
Their service code is `main`'s (DEMO-PAY changed tests and demo tools only). Inside `hrm-acceptance-hr-contracts-web-1`:
- `/app/seed-packs/syr003-service-regimes-v1/regimes.json` is there, SHA-256 `afc1cee06e0d77f1a8bc8cfcbb6a19608b5dfa2429c8c2a25c54b6692cc0e8dd`
  = `docs/syr/service-regimes.json`'s;
- `Integration__HrCoreBaseUrl=http://hr-core-web:8080`;
- the start-up line: `LegalPack loaded pack=syr003-service-regimes-v1 source=Content sha256=afc1cee0… regimes=4 separationRules=4
  movementTypes=4 promotionRules=4 article159Patterns=1`.

**Pass.** P5 checks it again on the images built from this plan's tree.

The stack: `acceptance-reset.ps1`, then `acceptance-up.ps1 -Profile ProdLike -NoBuild -RequireCleanBaseline`: ready in **906 s**
(12:10:44Z → 12:25:50Z), first attempt, one-minute load 6.6 at the start; brought down with its volumes (6 s).

## 0.4 — The data (`artifacts/plan61/vps/picture.sh`; the stack's `artifacts/plan61/p0-stack-picture.txt`, the demo's `artifacts/plan61/vps/picture-p0.txt`)

| Item | Fresh prod-like stack | Demo (read only, 12:12Z, tag `b48068776b84`) |
|------|----------------------|------------------------------------------------|
| Separation records with `EmployeeId = Guid.Empty` (all / not cancelled) | 0 / 0 | 0 / 0 |
| Records by type/status | 86: Draft 30, Executing 56 (every type, the seed cycles all seven) | 27: Draft 10, Executing 16, Cancelled 1 (PLAN-60's server check) |
| Open (not executed) `EndOfContract` records the v2 catalog will refuse (law53 only) | 4 Drafts, their employees have **no open employment record** (no regime: refused by the fail-closed rule) | **1 Draft, its employee `law50`** — listed for the owner: refused at submission or execution |
| Dismissal markers in Payroll (`… Dismissal … DisciplinaryAction-*`): employees / with no active profile / with an EOS settlement | 0 / 0 / 0 | 0 / 0 / 0 (17 `Warning` markers only) |
| Employees in a terminal status / with no `Completed` record | 86 (Terminated 44, Retired 42) / 86 | 25 (Terminated 15, Retired 10) / 25 — all the seed's |
| Pending corrections asking for a status | 0 | 0 |
| Legal cases by status | 0: 4, 1: 5, 2: 6 | 0: 3, 2: 2 |
| Disciplinary actions (type: count) | 60, all `ApprovalStatus` 0 | Warning 22, Suspension 4, Dismissal 4, Other 7 — all approved before the engine (seed), none reached Payroll as a dismissal |
| Committee reports by recommendation / recommendations by type | 19/22/34/15 by both | 10/6/4/10 by both |
| Open employment records by regime | law50 1,531 | law50 500 (DEMO-PAY classified every one) |

So on the demo the cleanup migration (`SEP061_CancelEmptyEmployeeSeparations`) will match **nothing**, and the deactivation report will
list **nothing** (no dismissal ever reached Payroll there). The demo's pictures for P-16 (contracts by status, employees by status, the
payroll checksums) are in `picture-p0.txt`; P8 takes them again from the backup's moment.

## Inventories (read-only subagents; condensed)

### The paths that set an employee's status (HR.Core)

`EmployeeLifecycleService.TryChangeStatus(employee, newStatus, reason, changedBy, history, allowAdminOverride = false)`
(`HR.Core.Domain/Services/EmployeeLifecycleService.cs:8`) — **8 production calls in 6 files**:

| # | Caller | Target | Override |
|---|--------|--------|----------|
| 1 | `EmployeesController.Edit` (POST, `:393`) | the form's status | no |
| 2 | `SeparationCompletedConsumer` (`:56`) | `MapSeparationType(m.SeparationType)` | no |
| 3 | `MedicalDecisionIssuedConsumer` (`:58`) | `MEDICAL_RETIREMENT` → Retired, `RETURN_TO_WORK` → Active | no |
| 4 | `MedicalRecommendationIssuedConsumer` (`:56`) | `Retirement` → Retired, `FitnessForDuty` → Active | no |
| 5 | `EmployeeCorrectionService.ApplyApproved` (`:106`) | the correction's `CurrentStatus` | **yes** |
| 6–8 | `EmployeeLegalLifecycleService` `TryAnonymize` (`:34`), `TryMerge` (`:71`), `TryUnmerge` (`:99`, restore `Active`) | Anonymized, Merged, Active | `TryUnmerge` yes |

Direct writes of `CurrentStatus` (production): `EmployeesController.Create` (`Active`, a new record), `EmployeesController.Edit`'s `else`
branch (`:420`, writes the unchanged value back), `DataImportController.ImportEmployees` (`Active`, new), `RecruitmentHireClosureService`
(`PendingActivation`, new), `LeaveApprovedConsumer` (`OnLeave`), `LeaveCancelledConsumer` (`Active`), `HireCaseCompletedDiwanConsumer`
(`Active`), `LeaveScheduleReconciler.Transition` (computed `Active`/`OnLeave`), and the two seeders (`DemoDataSeeder.BuildEmployees`,
`AcceptanceDataSeeder.SeedEmployeesAsync`, computed). No `ExecuteUpdate`, raw SQL or migration writes it. None of the non-seeder
writes assigns a terminal value.

Found on the way (recorded; P2 acts on the first two):
- `Views/Employees/Edit.cshtml:86-94` hard-codes six options (Active, Suspended, Terminated, Retired, OnLeave, Seconded); an employee
  in a status not listed posts the first option.
- `EmployeeCorrectionService.CreateRequest` accepts `CurrentStatus` unvalidated; `ApplyApproved` applies it with the override.
- No test covers HR.Core's two medical consumers, the edit's status path, or a status correction.

### Every path that creates, submits or executes a separation

- **Creation:** four entries, all through `SeparationRecordFactory.CreateAsync` — the wizard's `Step1`, the form's `Create`
  (`CreateSeparationRecordHandler`), `ProcessSeparationRequestHandler` (three consumers: Judicial, Medical, Resignation) — and the seeder
  (`DemoContractsSeeder.SeedSeparationsAsync`, every type under any regime, past dates). The edit (`UpdateSeparationRecordHandler`)
  changes the type and the date with no regime check; the submission (`SeparationApprovalService.SubmitAsync`) checks the subject
  only; the execution checks the type only when `SourceLegalRegimeId` is empty (`SeparationRegimeValidationService`, its only caller).
- **The v1 pack refuses** Medical, Judicial and Disciplinary for every regime: today an inbound medical or judicial request would only be
  refused at execution.
- **Tests that meet the catalog** (P-12 adapts them):
  - unit: `Sep060ApprovalTests` (its harness drafts Resignations 2026-12-31 directly, no regime client registered), `Sep060DecisionAndChecklistTests`, `Syr009RegimeLifecycleTests` (law53 `retirement` refused today, allowed by D-SEP-1), `S2s042LifecycleGateTests` (only the factory and the seeder build a record), `HrContractsSeparationPostPoliciesTests` (every POST pinned), `Fun002SeparationJourneyTests`;
  - integration: `SeparationJourneyDriver` (always Resignation; dates 2026-06-30, 2026-11-01, 2026-11-20, 2026-12-01, 2026-12-15), `ContractLifecycleIntegrationTests` (7), `Fun002SeparationRecordIntegrationTests` (6; NoRegime and Unavailable cases now fail at creation; `Assert.Single(regimes.Requests)`), `Sep060ExecutionTests` (14; NoRegime cases), `Sep060RecordIntegrityTests` (default 2026-12-31 — 28 days; the inbound Judicial/Medical test), `Sep060SeparationPostgresIntegrationTests`, `Int003ProcessSagaTests`, `EndToEndReleaseWorkflowSmokeIntegrationTests`, `Sep060MigrationPostgreSqlTests`'s raw insert (new columns must be nullable or defaulted);
  - acceptance: `AcSep60*` (a, c, e, g, h, i +7 days; b, d, f today; h Disciplinary), `AcS2s42` 42h (Step1 effective today; its regime set **after** creation; the held employee never classified), `AcInt37` 37a (+50) and 37e (+60, UTC), `AcSep60VpsChecks` (UTC +30, an empty Submit form); `AcMsg40` publishes the saga's message directly (no record: unaffected). `AcQa34PushableBaselineTests` pins the integration tests' names.
- **The forms post:** `EmployeeId`, `ContractId`, `SeparationType` (enum name), `EffectiveDate` (yyyy-MM-dd), `Reason`; the Submit form has
  only its hidden inputs and the token.

## The personas' employees (P-10)

Agency A, site HQ (`AcceptanceSeedCatalog`, 326 HQ employees; a persona's employee is the site's list at its ordinal). Ordinals 0–25, 30
and 40–50 are personas'. Classes pick seeded employees by `NationalId` with offsets 7 and 13, by `CreatedAt` first, or by the lowest or
highest `EmployeeId` of the active pay profiles (payroll classes, AC-IAM-53 the highest). No test names an employee number. On the stack
(read 12:2xZ), every candidate in 26–39 and 51–81 is Active, `law50`, with one Active contract, one active priced profile and no
separation. Chosen:

| Persona | Ordinal | Employee | Why |
|---------|---------|----------|-----|
| `a-leaver-53` | HQ 62 | `7c4eaa1b-21cb-d048-bd42-f4414814f936` | Active, never separated; rank 534 of 1,102 among agency A's active profiles by `EmployeeId`, 63rd by `NationalId`: no class's pick reaches it. It is only read (its unit and grade) by the fixture; the copy's own record is classified `law53` (P-10). |
| `a-disciplined` | HQ 36 | `867c4455-790c-7c46-8193-c8d7882cd35a` | Active, `law50`, active priced profile (base 456,000), one Active contract, no separation; rank 576 of 1,102 by `EmployeeId` (the middle: neither the lowest nor the highest any payroll class takes), 37th by `NationalId` (beyond the offsets 7 and 13). |

Queries: `artifacts/plan61/tools` (F# listing of the catalog through `dotnet fsi`) and the `psql` reads recorded in the progress file.

## The month window (AC-SEP-61e)

`payroll-months.json` on `prodlike-main` gives: the seed 2025-08..2026-07 (posted), the seed's scenarios 2026-08..2027-02, AC-LVA-57
2025-01..07, AC-IAM-53 the current month, AC-PAY-54 2031-01..07, AC-PAY-55 2029-05..06, AC-PAY-56 2028-01..06, AC-PAY-58 2030-01..12,
AC-12 D-PAY-22, AC-21 2024-01..06, AC-22 2024-07..12, AC-23 current+2. The stack holds no run after 2027-02. **Chosen: the window
`2032-01`..`2032-06`** (the class takes the first month with no live regular run, as AC-21 does), free on every stack.
