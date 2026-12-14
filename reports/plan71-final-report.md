# PLAN-71 final report — leave balances at an agency's scale (LVA-B, and what is left of LVA-A)

Specification: `docs/acceptance-plans/execution/PLAN-71-AGENT-PROMPT.md` (the plan file is not in the repository). Progress, decisions
and every stop: `reports/plan71-progress.md`. Baseline: `reports/plan71-baseline.md`. PR: https://github.com/omardefdev/HRManagement/pull/76.

## 1. For the owner, first

- **Nothing waits on your decision to keep the demo working.** Two open questions are yours, both recorded, neither blocking:
  1. **Policy values are one person's edit** (the review's M2): the policy page lets one `hr-contracts` user change `CarryOverMaxDays`,
     `MaxDaysPerYear`, `UsesBalance` and `MaxDaysPerRequest`. P-8 says the policy page edits them, so this plan kept it; a second person
     for policy edits (or locking `CarryOverMaxDays` until the legal catalog) is your call, with LVA-D. While `CarryOverMaxDays` is empty
     — as it is everywhere now — the year's closing writes nothing.
  2. **The ledger is append-only by code, not by the database** (the review's L3): the architecture test fails any writer outside the
     ledger, but a database trigger refusing UPDATE/DELETE on `LeaveBalanceEntries` was not added this late (its effect on the restore
     drill and retention jobs is untested). Worth a small plan of its own.
- **Employees with no hire date:** none on the demo (all 500 have one); in the lab the job names them in its run record (none either).
- **Balances the rule could not explain:** none — on the demo the migration's 826 lines explain every balance (reconciliation 0), and
  the job refused nobody. **Old broken requests:** the demo's 68 approved requests without a transaction wait in «تقرير سلامة طلبات
  الإجازة» for a repair by two people, one at a time (never in bulk); the lab's seed has 106.
- **What you can do on the demo now** (HR.Contracts, «أرصدة الإجازات»):
  - every employee in service has an annual balance of 2026 and of 2027 without anyone typing a number — made at hire in proportion to
    the hire date, and each night by «فتح سنة الإجازات» (a dry run, then the apply; the runs' record names whom it could not serve);
  - each balance's page shows its ledger (every movement with its source, actor and note); «الفروق» lists any balance that differs from
    its lines;
  - «تعديل رصيد»: one person records days with a reason, another approves (at most 30 days either way);
  - «الأرصدة الافتتاحية»: one person checks a CSV in a dry run, another applies the same file — once per agency and year
    (`docs/HCM_002_LEAVE_OPENING_BALANCES.md`, in Arabic);
  - «بانتظار اعتمادي» and the paged, filtered leave list; «تقرير سلامة طلبات الإجازة» with its repairs by two people.
  - **The values are provisional** until the legal catalog of leave (LVA-D): every number comes from the agency's leave policy.

## 2. Summary per phase

| Phase | What it did | Commit(s) |
|---|---|---|
| P0 | Keep-awake, preconditions, the baseline (the demo's leave data, every writer and reader, the channels) | 998d757e |
| P1 | The ledger and its one writer; the approval completes only its own transaction; the cancellation credits exactly its debit; the reconciliation | 58d43f4f |
| P2 | The entitlement at hire and by the daily year opening; the closing waits for a policy value; the settlement's first-year rule | 3ffec545 |
| P3 | Adjustments and the opening file, each by two people | f5b7875a |
| P4 | Types without a balance by their policy's limits; lists at scale; the integrity report and its repair | c2c607b2, 096b07d0, d644c0e8 |
| P5 | The acceptance seed's expectations, the older classes adapted, AC-LVA-71a..h, the server checks, the documents | e3bb1d48 |
| P6 | Three local production-like stacks; one independent review and its fixes | 3242b194, e46d00d3 |
| P7 | The local gates, release/plan-71, the PR | d92e6f18, 378402e5 |
| P8 | The demo server | pending |
| P9 | The merge and this report | pending |

## 3. Commits

`origin/main` (aea4a4cb) → release/plan-71: 92180fd2 (PLAN-70's merge note), fbc6a544 (the prompt), 998d757e, 58d43f4f, 59264f05,
3ffec545, 04de7ebf, f5b7875a, ff626fb5, c2c607b2, 096b07d0, d644c0e8, 98d5bab7, e3bb1d48, 26e4fa58, 3242b194, e46d00d3, ef029943,
d92e6f18 (the `--no-ff` merge), 378402e5 (the PR body), and this report's commit.

## 4. Decisions applied and deviations

Each was recorded when made (`reports/plan71-progress.md`); none defers part of the plan.

- **The acceptance seed already wrote the leave policies** (P0 finding): P-13's first item needed only `acceptance-verify.ps1`'s new
  expectations (15 policies, 3 balance-using annual policies, 0 balances off their lines).
- **The hire date's source:** `IEmployeeCreated` had none, and HR.Core had no list of an agency's employees in service: the event gains
  an optional `ServiceStartDate` (v7; the hire date, or a recruitment hire's or rehire's appointment start), and HR.Core one internal read
  route (`GET api/internal/employees/in-service`, no model change). The job reads HR.Core, never the snapshots (the demo had none).
- **«In service»** = Active, OnLeave, Seconded, Suspended (on the demo that adds 50 balances for 2026: the OnLeave and Seconded the seed
  skipped).
- **No «no event» kind in the integrity report, and the repair publishes nothing:** the outbox cannot tell whether an `ILeaveApproved`
  was published, and Payroll's leave consumers are idempotent by message only (LVA-E).
- **AC-LVA-71g's scope negative is a 403:** no branch-scoped persona holds `hr-contracts`; the scoped query is proved on PostgreSQL
  (`Lva071ListsPostgresTests`).
- **The opening file names an employee by id or national-number hash:** HR.Core has no employee number.
- **The ledger's key includes the side** (an opening file's entitlement and used days are both `Opening` lines of one import).
- **The migration's own proof is the one test file the SQL rule treats as a migration** (it seeds the older schema by SQL).
- **The opening file's apply is one transaction for the whole file**, not one per batch as P-7 says: with one claim per agency and year,
  a later batch's failure left the file Applied and half applied with no way to finish it (the review's M4).
- **The Create page makes open years only** (the current, and the next inside the window): a past year's balance only by the opening
  file (the review's M1), so a past year's remainder never reaches a settlement on one person's action.
- **AC-SEP-64a's year before comes by a one-row opening file** (two people), so its carried-over days are proved again (the review's M3).
- **SYR-001's validator** accepted only schema version 6 of `IEmployeeCreated`; it now accepts 6 or later.
- **The shared screen client waits and resends on the gateway's 429** (as `PayrollCycleDriver` does): AC-LVA-71g's 150 requests through
  the screens passed a user's 600 a minute.

## 5. The baseline

See `reports/plan71-baseline.md`. The demo before: one agency; 425 annual 2026 balances (30 days each, 3,270 days used; 401 with used
days); 401 leave requests, the 68 approved all without a service transaction; 0 employee snapshots in HR.Contracts; 500 employees in
HR.Core (425 Active, 25 OnLeave, 25 Seconded, 15 Terminated, 10 Retired), all with a hire date (2005–2024). Every writer of a balance
(the approval, the cancellation, the Create and InitializeYear pages, the seeders) and every reader (the pages, the settlement) is listed
there, with the channels that decide a leave (page, AJAX, the separation party).

## 6. The ledger

- `LeaveBalanceEntry`: the balance, kind (Opening, Accrual, Debit, Credit, Adjustment, CarryOver, Expiry), side (Entitlement, Used),
  signed days, source (LeaveRequest, Adjustment, YearRun, OpeningImport, Migration, Seed, Repair, SingleCreate, Hire), source reference,
  actor, note; unique on (balance, kind, side, reference); forced row security.
- `LeaveBalanceLedger` is the only writer of `TotalEntitlement` and `Used`: guarded `ExecuteUpdate` row counts (never `Used` past the
  entitlement or under zero), always inside its caller's transaction (it refuses otherwise).
- The migration `LVA071_BalanceLedger`: per existing balance one `Opening` line and, with used days, one `Debit` line (source Migration,
  reference `LVA071-migration`), as the migrator under `FORCE` (lifted per statement), re-runnable. Lab proof: 5 balances in two agencies
  → 9 lines, a second run adds nothing, each agency reads only its own. Demo: pending (§13; expected 425 + 401 = 826).
- The reconciliation: a daily job (one agency at a time, a leader lock) counts balances that differ from their lines (gauge
  `leave_balance_ledger_differences`); the page «الفروق»; nothing corrects a difference automatically.
- `Lva071LedgerArchitectureTests`: constructions, assignments, set writes, bulk writes, entry writes, generic sets in product code; database
  writes in tests; SQL writes (INSERT, UPDATE, DELETE, TRUNCATE, MERGE) anywhere but the migrations — each with planted negatives.

## 7. The entitlement

- **The rule** (`LeaveEntitlementRules`, pure): the policy's `MaxDaysPerYear` × the days served in the year ÷ the days of the year,
  floored (`Leave:Accrual:Rounding`: Floor, the default, or HalfUp); the whole year for a start before 1 January; nothing for a start
  after the year. Worked: hired 2026-07-01 → 30 × 184 ÷ 365 = 15.12 → **15**; hired 2027-02-01 → 30 × 334 ÷ 365 = 27.45 → **27** in 2027.
- **The hire date** comes from the event (v7), else the snapshot's stored start, else HR.Core's service record; none → the employee is
  named in the run's record, never guessed. **«Active»** comes from HR.Core's in-service list.
- **The job:** daily, inside `TenantScope.RunForEachAsync` under a leader lock; opens the current year and, from 31 days before it, the
  next; batches of 200; a second pass makes nothing; HR.Core unreachable = a Failed run, nothing made. On PostgreSQL: 2,000 employees in
  two agencies, first pass **9,228 ms**, second pass 71 ms. On the lab stacks: every employee in service had an annual balance of 2026
  and 2027 at each stack's end (1,571 and 1,531 employees).
- **The closing:** `CarryOverMaxDays` empty writes nothing (the default); 0 expires what remains; n carries up to n days.
- **The settlement:** a balance with `EntitlementFrom` inside its year is earned from that date (entitlement × days from the start to the
  effective date ÷ days from the start to 31 December − used); a whole-year balance is PLAN-64's formula, same number, same words —
  `Sep064LeaveBalanceTests` keep every old case; AC-SEP-64 9/9 and AC-PAY-59 pass on their own fresh stacks.

## 8. The controls

- **Adjustments:** reason required; days not zero and within 30 either way (checked at record and at approval); the maker cannot decide;
  below the used days or below zero refused with the numbers; a claim by row count; one `Adjustment` line. AC-LVA-71d proves each.
- **The opening file:** CSV within 2 MB and 20,000 rows; a dry run by one person names every faulty line; the apply by another person
  with the same file (SHA-256), re-checked, in one transaction; once per agency and year; the file's used days replace only the opening
  figure, the system's own request lines stay on top (a row whose sum passes its entitlement is refused by its line). AC-LVA-71e;
  `Lva071ControlsPostgresTests` (two applies at once → one; the system's approved days kept and the leave still cancellable; a failure
  in the second batch writes nothing and leaves the file Ready).
- **The repair of old requests:** recorded with a reason by one person, approved by another, one request at a time; a new completed
  transaction of the request's own, or its own completed, or a line-only `Debit` when the used days include the request; nothing
  published again. AC-LVA-71h; `Lva071IntegrityPostgresTests` (archived transactions count as complete — the review's H1).

## 9. Types without a balance, the lists

- A type whose policy does not use a balance is measured by `MaxDaysPerRequest` and by `MaxDaysPerYear` over the approved and executed
  requests of the year, counted under `pg_advisory_xact_lock` (agency, employee, type, year) — `Lva071ConcurrentLimitTests`: two
  approvals at once, one passes. AC-LVA-71f.
- The leave list and the balances list filter, scope and page in one query; «بانتظار اعتمادي» oldest first, never the approver's own
  leave or what he recorded. `Lva071ListsPostgresTests`: 6,000 requests, a scoped page is one LIMIT query plus one count; the 5,000th
  pending request reachable on page 100. AC-LVA-71g: 150 pending requests in order on the approver's list.

## 10. AC-LVA-71a..h

Local, stack 1 (fresh): a–f passed in the first run, g and h met the gateway's 429 (fixed in the harness); **8/8 on the same stack after
every hiring class** (100 s). **The PR's run 49163796340: 8/8 on a fresh stack** (prodLike-main 118/118). AC-LVA-71's evidence of
record: the folder `AC-LVA-71` in that run's artifact `acceptance-stage-prodlike`, then in `main`'s first full green run (§12).

| | Scenario |
|---|---|
| a | A hire on 1 July gets the proportion (15) with one Accrual line; `IEmployeeCreated` again adds nothing |
| b | The year's opening from its page: a dry run, then every employee in service gets a balance; a second apply makes nothing |
| c | An approved then cancelled leave is a Debit and a Credit line; the balance equals its lines |
| d | An adjustment takes two people, a reason, and stays within its ceiling |
| e | An opening file: the dry run names line 3; the uploader cannot apply; the second person applies; a second file is refused |
| f | A sick leave without a balance is approved within its limits and refused past the yearly one |
| g | 150 pending requests: the oldest first on «بانتظار اعتمادي», all in order; a branch manager is refused every list (403) |
| h | The integrity report lists an approved request without a transaction (the indexed fixture); two people repair it; an approval without a transaction is refused before any claim, an advance's transaction untouched |

## 11. Older tests and fixtures adapted

| Test | Proved before | Proves now |
|---|---|---|
| `Ops038DemoDefectTests` | the approval on PostgreSQL moves `Used` | the same, with its Debit line |
| `Data001ConcurrencyMatrixTests` | no overdraw under parallel approvals | 10 parallel ledger debits on 5 days: 5 succeed, 5 lines |
| `Sep063ContractsCompensateTests` | the separation party cancels a leave | the same inside the bus's transaction; the Credit line asserted |
| `OutboxAtomicityIntegrationTests` | the approval and its event in one transaction | the same, the ledger inside it |
| `Iam052ServiceScopeHttpTests` | a foreign scope's writes refused | the same for adjustments and repairs |
| `Pol049LeaveChannelsTests` | every approving channel passes the engine | the same, with the policy-based limits |
| Phase7 max-duration tests | the code's per-type table | each policy's value, from the migration |
| `Sep064LeaveBalanceTests` | the settlement's leave formula | the same cases, plus the first-year rule |
| `AcPol49EngineScopeTests` 49b | an SQL balance | the accrual's balance, raised by two people if needed |
| `AcceptanceLeaverFixture` (63b, 63e, 64a) | balances typed by hand | the accrual or the Create page, then an adjustment by two people; 64a's year before by an opening file |
| `AcSep64FinalSettlementTests` 64a | > 30 leave days | > 30 again (the year before by the opening file) |
| `AcOps38VpsDemoDefectChecks` | `Used` before/after on the demo | the same, its Debit and Credit lines netting to zero, `LeaveBalanceEntries` declared |
| `AcPol49VpsChecks` | — | declares `LeaveBalanceEntries` |
| `AcV1T68` fixture list | the fixtures' index | the same, with AC-LVA-71's fixture |

## 12. Results

- Unit (the plan's filters) 333/333; architecture 447/447; integration filters 80/80; the full Testcontainers step 414 + 1 (the
  migrator image's test passed apart); the solution with `-warnaserror` 0 warnings.
- Local stacks: AC-LVA-71 8/8, AC-LVA-57, AC-POL-49, AC-SEP-60, AC-SEP-61 30/30; AC-INT-37, AC-MSG-40, AC-OPS-39, AC-SEP-60 sweep,
  AC-OPS-69 33/33; AC-15, AC-16 2/2; AC-SEP-63 8/8; AC-PAY-59 1/1; AC-SEP-64 9/9; the journey 1/1.
- The local CI steps on 6f903e8c: 93 passed, 1 not run (`Verify Docker builds`: every image was built from this tree in P6 and CI builds
  them); on the way, this machine's .NET runtime failed intermittently under load — the unit test host crashed three times (segfaults
  in `libcoreclr.so`), once with `InvalidProgramException` in EF Core's compiled accessors, and a fresh compiled regex's first match
  passed its 250 ms timeout (that test now warms its pattern); no assertion of this plan's code failed in any run.
- **The PR's run 49163796340 (6f903e8c): green**, 38 checks, 72 min; the prodlike stage 41.8 min of its 85.
- `main`'s full run after the merge: pending (the merge note).

## 13. The server

- **Before** (2026-12-13 21:09Z, read-only): running 0367e4ba8ada; 425 annual 2026 balances (12,750 days, 3,270 used, 401 with used
  days); 68 approved requests, all without a service transaction; five policies; 45 separation records (fingerprint of their frozen
  leave balances `c1c647148e12581a61129b61e6a4ea4c`). One request more was Rejected than in P0's reading (33, not 32).
- **The backup by the service:** snapshot **e57810b6** (18 databases, 16 volumes, `restic check` 10% clean); backup-nightly OK;
  off-site not configured (D-OPS-5). The picture's baseline: 40 values, 507 tables, for tag 6f903e8c6d54.
- **The GHCR build** 49163831796: success, 10 min 33 s. **The deploy** of 6f903e8c6d54: 627 s (scp 15, pull 241, up 254, bootstrap
  89, Keycloak reconcile 44 — 0 changes, all healthy 52 s after up); its smoke 51 pass, 0 fail, 2 warn.
- **The numbers, each as P-14 predicted:** the migration's **425 Opening + 401 Debit = 826 lines**; the job's runs one minute after
  start — **2026: made 50, skipped 425; 2027: made 475**, none refused (525 Accrual lines); **reconciliation 0**; the policies
  migrated (Annual from a balance; per-request limits 30, 15, 90, 60, 30; carry-over empty); FORCE on every new table; **the 45 separation
  records' frozen balances unchanged** (same fingerprint): no settlement moved.
- **The server checks** (126, one at a time; `artifacts/plan71/vps/chain.log`): the six picture checks 6/6 right after the deploy; this
  plan's three 3/3; in all **117 passed + 2 passed on their rerun alone, 5 skipped, 2 known failures**:
  - skipped, as PLAN-70 recorded: AC-IAM-50 step two, AC-UX-67 destructive form, AC-WF-43, AC-WF-44 (blocked for data: no vacant funded
    position), AC-OPS-70 off-site (D-OPS-5);
  - known failures, as PLAN-70: AC-OPS-69 app roles (the demo's posture is «demo», D-69-4; the switch is the owner's) and readiness (NOT
    READY: 10,095 + 428 audit rows with an empty agency);
  - rerun alone and passed: **AC-OPS-38 (the leave check, now expected to pass)** — its first run's ID-card part met an ssh reset at the
    key exchange; alone: a leave filed, approved and cancelled, its Debit and Credit lines netting to zero; **AC-OPS-39f** — its first
    run's recreation of every service met RabbitMQ's health flap and left the gateway and admin-logistics-web «Created»: started by hand
    at 02:05Z (the gateway down about 10 min), then the check passed alone (477 s);
  - four checks of the first pass were refused at TLS because the chain had not set the demo's host names; rerun with them, they passed.
- **The picture again, and its comparison** (02:17–02:25Z; `-Compare before-deploy plan71-pass1`): running 6f903e8c6d54, 40 values,
  512 tables (the five new ones); **106 tables moved**, each by a check that declares it or by the message bus — except six, **all the
  release's own, as P-14 wrote them down**: `__EFMigrationsHistory` 36 → 41 (the five LVA071 migrations), the three new tables created
  empty (adjustments, opening imports, repairs), `LeavePolicies` (5 rows, the migration's new columns), `LeaveYearRuns` 6 rows (the job
  ran at each of three starts — the deploy and AC-OPS-39f's two recreations — and the four later passes made nothing, 475 skipped each).
  The leave tables moved by exactly the predicted numbers: balances 425 → 950 (+525), ledger lines 1,357 = 826 + 525 + 6 (three test
  leaves of the server checks, each a Debit and a Credit; requests 256 → 259); the reconciliation still 0. Payroll's tables moved only
  by the checks that declare them.
- **The smoke** (`smoke.ps1 -RequireIntegrationWiring`, 02:28Z): 51 pass, 0 fail, 2 warn (off-site, D-OPS-5).
- **Old broken requests:** the demo's integrity report lists the 68 approved requests without a service transaction (the seed's); the
  lab's (agency A of the acceptance seed) 106, 107 with AC-LVA-71h's fixture before its repair.
- **The rollback note** (`docs/OPS_VPS_SINGLE_HOST.md`): `deploy.ps1 -Rollback` returns 0367e4ba8ada; a leave approved under the older
  images moves a balance without a line (the reconciliation shows it), so a forward deploy then needs the differences explained by
  adjustments; the data's way back is snapshot e57810b6, the owner's call.

## 14. Product defects found, and what was seen for later plans

- Found and fixed here: the approval completed «the employee's newest LeaveAdvance transaction» (an advance's or another leave's); the
  cancellation clamped `Used` at zero without a trace; the balances list skipped its scope when a type filter was set; the leave list
  filtered in memory; the differences page filtered a restricted caller after the projection (500); the integrity report would have
  listed every archived approved leave (H1); an opening file would have wiped days the system approved (H2).
- **LVA-D:** a leave that crosses 31 December debits the year of its start; carry-over and expiry wait for the legal catalog, and what
  the settlement counts once a value is set is LVA-D's and SEP's to agree; a same-year rehire keeps the year's existing balance (L1).
- **LVA-E:** the approval's event cannot be told published or not (no «no event» repair); Payroll's leave consumers are idempotent by
  message only; the approval chain is one step.
- **LVA-F** (self-service): an employee's own view of his balance can read its ledger lines; nothing of it is built here.
- **PLAN-82:** the agency import can call the opening file's dry run and apply (`LeaveOpeningBalanceImport`) or the API.

## 15. Timing

- **Wall-clock:** from 2026-12-12T06:24:16Z (P0) to the merge (the merge note); P0–P5 took 2 h 7 min (06:24–08:31Z).
- **Stops, each with its cause** (about 27 h in all):
  1. 08:41–10:27Z (1 h 46 min): the machine's network went down (DNS); the first image build failed and stopped.
  2. 10:58–11:06Z (8 min): the other project's build filled the disk; my build stopped by PID.
  3. 11:43–12:38Z (about 55 min): the network went down again (a service's build failed three tries).
  4. 13:10–13:18Z (8 min): the other project's worktree build filled the disk to 660 MB; my build stopped itself.
  5. 13:17Z: the other project's cleanup removed every unused Docker image — the 14 images built so far and the .NET bases: rebuilt,
     each then held by a sleeping container.
  6. 13:30–13:50Z (20 min): the network again (base pulls failed).
  7. about 14:00Z on the 12th to 13:39Z on the 13th (about 23 h 39 min): the network again, then the machine was shut down (14:42Z) and
     booted at 13:36Z; keep-awake and the local helpers restarted.
- **Builds and stacks:** the 16 service images on a warm cache 75–458 s each, the migrator 1,654 s; the three local stacks ready in 970,
  930 and 962 s, their runs 57, 23 and 22 min; the full Testcontainers step 20 min 49 s; the solution build 310 s.
- **Local CI:** about 3 h 50 min in all — a first run stopped for the inventory fix, two full runs (62 and 69 min) and the unit step's
  reruns after this machine's runtime crashes.
- **CI on GitHub:** the PR's run 72 min (372 job-minutes); the GHCR build 10 min 33 s (47 job-minutes); main's runs: the merge note.
- **The server:** the backup 44 s; the picture's baseline 13 min 20 s and the after-picture 8 min 24 s; the deploy 627 s; the server
  checks 21:34Z–02:16Z (about 4 h 42 min with the restart and the two reruns).
- `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 71` (before the merge; its PLAN-71 row ends at the last commit):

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
PLAN-71      20 2026-12-12 09:24 2026-12-12 09:25 2026-12-13 20:01   True 34:35

Span = first commit -> merge (or last commit if not merged). WallClock = "Started (UTC)" in the progress file -> merge.
Note: without a merge commit, a later commit with the same plan scope (for example a live-run fix) extends that plan's End.
```

## 16. Readiness for PLAN-72 and PLAN-82

- They can rely on: the ledger and its one writer (every movement a line, the reconciliation); the opening path (dry run, apply by a second
  person, once per agency and year, the API); the event's `ServiceStartDate` (v7) and HR.Core's in-service list; the integrity report.
- Provisional: every value of the leave policies (until LVA-D); the closing's carry-over (empty); policy edits by one person (§1).
