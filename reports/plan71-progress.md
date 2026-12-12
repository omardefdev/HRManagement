Started (UTC): 2026-12-12T06:24:16Z

# PLAN-71 progress — leave balances at an agency's scale

Main folder: /home/omar/HRManagement (the owner's Linux notebook). Branch: feature/plan-71-lva-balances from origin/main aea4a4cb.

## P0 — Timing, keep-awake, preconditions, baseline

- Keep-awake: systemd-inhibit PID in artifacts/plan71/keepawake.pid (1179405), started 2026-12-12T06:24Z.
- Power at P0: on AC (ACAD online=1). Disk at P0: 35 GB free of 233 GB. Load at P0: 14.1 on 8 CPUs (another project's rustc build); RAM 9.5 GB available, swap 3.8/4 GB used.
- Preconditions:
  1. No other session running: five idle Claude Code processes (three in this folder, two in the other project), none with child processes; the only active one is this session. Main folder, started on docs/plan-70-merge-note. PASS.
  2. origin/main = aea4a4cb, the merge of PR #75 is in its merges. PASS.
  3. Working tree clean (no owner edits present). PASS.
  4. ssh hrm-vps whoami = hrm; the host fingerprint in known_hosts matches the one in the prompt; StrictHostKeyChecking ask. PASS.
  5. gh: account omardefdev signed in (repo, workflow), not active (active: omar2def). Push with its token per command. PASS.
- The plan file docs/acceptance-plans/PLAN-71-*.md is on no branch (local, remote) and not in the tree: this prompt is the specification (P-1).
- Commits: cherry-picked PLAN-70's merge note (92180fd2); the prompt written from the session's text (fbc6a544); docs/plan-70-merge-note deleted after the cherry-pick.

- Baseline readings (P-3): the demo's two read-only psql reads took 15 s (one ssh each); the two read-only inventories (subagents) 6 min 39 s
  and 12 min 11 s, in parallel; the build of main's code (aea4a4cb, -warnaserror) 3 min 48 s, 0 errors; the plan's unit filters
  (Leave|Ops038|Lva057|SeparationLeaveBalance|Sep064) 414 passed, 0 failed, 1 min 18 s. Written to reports/plan71-baseline.md;
  the inventories' notes under artifacts/plan71/baseline/.
- Disk during P0: 35 GB free at 06:24Z, 15 GB at 06:40Z, 11 GB at 06:46Z — the other project's build is filling the disk (not touched).
  Docker holds 8 images (the owner's dev containers only): no HRM image or base image is left locally; the P6 build pulls its bases.
- Findings that change the plan's assumptions (each recorded as a decision):
  1. The acceptance seed already writes the five leave policies per agency and an annual 2026 balance per payable employee
     (DemoContractsSeeder run per agency): P-13's «the acceptance seed gains the leave policies» needs no new seed data.
  2. IEmployeeCreated has no hire date and HR.Core has no route that lists an agency's in-service employees with hire dates: the event
     gains an optional ServiceStartDate (v7), and HR.Core gains one internal read route (no model change), under the service-record
     policy's callers (hr-contracts, payroll). Not a Stop condition (no change to HR.Core's model).
  3. A rehire republishes IEmployeeCreated and keeps the old HireDate: the event's service start is the new appointment's start.
  4. «In service» (who the job opens a year for): Active, OnLeave, Seconded, Suspended. On the demo that adds 50 balances for 2026
     (the 25 OnLeave and 25 Seconded the seed skipped).
  5. The outbox cannot tell whether an ILeaveApproved was published; Payroll's leave consumers are idempotent by message only: the
     integrity report has no «no event» kind and the repair publishes nothing (both recorded for LVA-E).
  6. No branch-scoped persona can open HR.Contracts (acc-br1-mgr gets 403): AC-LVA-71g's scope negative is that 403 on every page,
     plus the scoped query's integration test.
  7. The demo's HR.Contracts has 0 employee snapshots: the job must read in-service employees from HR.Core, never from snapshots.
- Finished (UTC): 2026-12-12T06:50Z

## P1 — The ledger, and the approval's own transaction (commit 58d43f4f)

- Built: LeaveBalanceEntry (+ kinds Opening/Accrual/Debit/Credit/Adjustment/CarryOver/Expiry, sides, sources), LeaveBalance.EntitlementFrom,
  LeaveBalanceLedger (the only writer; guarded row counts; refuses outside a transaction), migration LVA071_BalanceLedger (table under
  ENABLE+FORCE, data step as the migrator with FORCE lifted per table: an Opening line per balance and a Debit line for used days, source
  LVA071-migration; ON CONFLICT DO NOTHING so a second run adds nothing), the approval (a request without its own transaction is refused
  before the engine and the claim: «الطلب بلا معاملة خدمة؛ راجع تقرير سلامة الطلبات»; the newest-LeaveAdvance search is gone; a
  cancelled/rejected/archived transaction is refused; a Completed one stays a no-op as before), the cancellation (Credit line: exactly the
  request's Debit lines, or — for a leave approved before the ledger — what the older clamp gave), LeaveBalanceReconciliation +
  LeaveBalanceReconciliationJob (daily, leader lock 4_001_016, TenantScope.RunForEachAsync, log + gauge leave_balance_ledger_differences),
  pages LeaveBalances/Details (the ledger) and LeaveBalances/Differences (HrContractsWrite), DemoContractsSeeder through the ledger,
  Lva071LedgerArchitectureTests (product: construction/assignment/set writes/bulk writes/generic set; tests: database writes; everywhere:
  SQL writes; planted negatives by file and line).
- Decisions: the ledger's unique key is (LeaveBalanceId, Kind, Side, SourceRef) — Side added so an opening file's entitlement and used
  days can both be Opening lines of one import; the migration's own proof (Lva071LedgerMigrationPostgresTests) is the one file the SQL rule
  treats as «the migrations» (it seeds the older schema by SQL, as the prompt requires); the reconciliation job is «in-project» in the
  restore drill (reads only); keys Leave:Reconciliation:Enabled/IntervalMinutes.
- Tests adapted: Pol049LeaveChannelsTests, Ops038DemoDefectTests, Data001ConcurrencyMatrixTests (10 parallel ledger debits on 5 days: 5
  succeed, 5 lines), Sep063ContractsCompensateTests (consumer inside a transaction as the bus runs it; the Credit line asserted),
  OutboxAtomicityIntegrationTests, Iam052ServiceScopeHttpTests, AcPol49EngineScopeTests 49b (the SQL insert replaced by the Create page;
  revisited in P5); TestDataFactory.CreateLeaveBalance removed.
- Results: solution build -warnaserror 0 errors (49 s, incremental); integration (RUN_TESTCONTAINERS) Lva071|Ops038|Data001|Sep063|Iam052|
  OutboxAtomicity 28/28 (1 min 52 s, then the migration test alone after a setup fix: 9 s); unit filters 557 (1 fail fixed: the migration
  proof named) -> Lva071 17/17; architecture project 447/447; format whitespace clean.
- Finished (UTC): 2026-12-12T07:20Z

## P2 — The entitlement at hire, the year's opening and closing, the settlement's rule (commit 3ffec545)

- Built: LeaveEntitlementRules (pure; Floor/HalfUp by Leave:Accrual:Rounding); IEmployeeCreated v7 ServiceStartDate (optional, at the end;
  REL-004 inventory schemaVersion 7; the matrix row) set by both HR.Core publishers (the Create form/import: HireDate; recruitment hire and
  rehire: the appointment's expected start); HR.Core GET api/internal/employees/in-service (skip/take, total; Active, OnLeave, Seconded,
  Suspended — EmploymentStatusInService; policy HrCoreServiceRecordS2S, no model change) and its client method; the snapshot's shadow
  column ServiceStartDate and LeaveYearRuns (migration LVA071_EmployeeSnapshotDates, RLS); LeavePolicy UsesBalance/MaxDaysPerRequest/
  CarryOverMaxDays (migration LVA071_PolicyLimits, data step as the migrator: Annual alone uses a balance, MaxDaysPerRequest = the code's
  old table, carry-over empty) and the seed's policies with the same values; LeaveEntitlementService (EnsureAsync for one employee;
  OpenYearAsync for an agency: HR.Core's list read whole, a dry run or an apply in batches of 200 with one transaction each, a batch that
  meets a balance made meanwhile is written again without it; a run record; HR.Core unreachable = Failed run, nothing made, thrown);
  LeaveYearClosingService (per balance, its own transaction; empty value writes nothing); LeaveYearRunner; LeaveYearOpeningJob (daily,
  leader lock 4_001_017, TenantScope.RunForEachAsync, hosted list, restore-drill switch Leave__YearOpening__Enabled in both drill overlays
  and the isolation file); EmployeeCreatedConsumer (snapshot start, this year and next inside the window; HR.Core 404 = refusal logged,
  unreachable = throw); LeaveBalancesController.Create (no free number: the policy's entitlement through the service; previous/current/
  next-in-window; scope) and InitializeYear (GET dry run, POST apply, unrestricted scope only, recent runs shown); the settlement's
  first-year rule (a balance with EntitlementFrom is earned from it; a whole-year balance: same number and same words).
- Decisions: the leave year's «today» is Damascus's (UTC+3); opening window 31 days (from 1 December); the job reads HR.Core's list, never
  the snapshots (the demo has none); the event's start wins over HR.Core's hire date (a rehire's new start); the closing per balance in its
  own transaction, idempotent through the ledger's key (closing-<year>); the run record keeps refused employees by id in its Details.
- Results: solution build -warnaserror 0 errors; unit filters (Lva071|Sep064|Rel004|Phase6|Ops069|Ops070|Pol049Leave|ProductionWiring|
  Fun029) 416/416; architecture 447/447 (after the empty-table texts); integration Lva071|Sep063|Ops038 all pass;
  Lva071YearOpeningPostgresTests: first pass over 2,000 employees in two agencies (2026 and 2027) 9,228 ms, second pass 71 ms (nothing
  made), HR.Core unreachable for agency A: A fails by name with a Failed run, B goes on. Sep064LeaveBalanceTests: every old case unchanged
  plus the exact basis of a whole-year balance and four first-year cases.
- Finished (UTC): 2026-12-12T07:55Z

## P3 — Adjustments and the opening file, each by two people (commit f5b7875a)

- Built: LeaveBalanceAdjustment and LeaveOpeningImport (migration LVA071_Adjustments, both under RLS; one applied file per agency and year
  by a filtered unique index); LeaveAdjustmentService (reason required; days non-zero and within Leave:Adjustments:MaxDays = 30 either way,
  checked at record and again at approval; maker cannot approve or reject; below-used/below-zero refused with the numbers; a claim by row
  count; one Adjustment line in the same transaction; a ledger refusal after the claim rolls the claim back); LeaveOpeningBalanceImport
  (CSV read as bytes within Leave:OpeningImport:MaxBytes 2 MB and MaxRows 20,000, never a path, no value logged; employee by employee_id
  or national_id_hash matched against HR.Core's in-service list of the agency, which now carries the hash; scope per row; type uses a
  balance; current or previous year, one year per file; 0..366 and used <= entitlement; no duplicate; dry run writes only the record with
  the SHA-256; apply by a second person, same hash, re-checked, claim + batches of 200; existing accrued balances brought to the file's
  numbers with Opening lines in guard-safe order); LeaveBalancesController Adjust/Adjustments/ApproveAdjustment/RejectAdjustment
  (OrgScopeId LeaveBalanceAdjustment) and Opening/OpeningDryRun/OpeningApply; LeaveBalancesApiController (api/leave-balances and
  api/hr-contracts/leave-balances: antiforgery, opening/dry-run, opening/apply); views Adjust, Adjustments, Opening; the ledger page shows
  adjustments; ContractsOrgScopeKeys: LeaveBalanceAdjustment by employee, importId NotKey.
- Decisions/deviations: HR.Core has no employee number at all, so the file names an employee by his id in the system or by the national
  number's hash (no employee number exists to match); the gateway already maps every mutating hr-contracts path to HrContractsApprove
  (the deciding paths included) — no mapping change was needed; an apply that fails a row after its first batch leaves the earlier batches
  (one transaction per batch, as the prompt sets) and names the line.
- Fixed on the way: the differences page filtered a restricted caller after the projection (500 in IAM-052's scope test): the filter now
  runs before it.
- Results: build -warnaserror 0; unit Lva071 57/57, guards (GatewayApprover|WriteActions|OrgScope|Ops069|Ops070|ProductionWiring|
  Antiforgery) 288/288; architecture 447/447; integration Lva071 (incl. Lva071ControlsPostgresTests: two approvals at once -> one line,
  beside a debit; two applies at once -> one) and Iam052ServiceScope 3/3 (foreign adjustment approve/reject 403; differences 200).
- Finished (UTC): 2026-12-12T08:40Z

## P4 — Types without a balance, the lists, the integrity report (commits c2c607b2, 096b07d0, and the repair commit)

- P4.1 (c2c607b2): ValidateRequestLimit/ValidateLeaveLimits/UsesBalance (no policy: Annual alone uses a balance — D-71-1's default — and
  any other type without a policy is refused); the code's GetMaxDuration/ValidateMaxDuration removed; the approval counts the year's
  approved days of a non-balance type under pg_advisory_xact_lock keyed (agency, employee, type, year) inside its transaction; a
  cancellation of a non-balance type gives nothing to an older balance of that type; the policies page edits UsesBalance,
  MaxDaysPerRequest, CarryOverMaxDays (with the provisional note). Tests Lva071LimitsTests (5), Lva071ConcurrentLimitTests (two approvals
  at once: one passes the yearly limit); Phase7's max-duration tests adapted (the values are now each policy's, from the migration).
- P4.2 (096b07d0): GetLeaveRequestsQuery(filter, allowed units, page) and GetPendingForApproverQuery — filters, scope (the request's unit,
  as its own page checks it) and page in one query with the total; «بانتظار اعتمادي» (HrContractsApprove; not his own leave, not what he
  recorded; oldest first); the balances list paged, scope always applied (it was skipped when a type filter was set), types not in use
  marked. Lva071ListsPostgresTests: 6,000 requests (5,000 in agency A over four units), a scoped page = one LIMIT query with the unit
  inside it plus one count; the queue's first item the oldest, the 5,000th reachable on page 100.
- P4.3: LeaveIntegrityService (report: no transaction / transaction not completed / no Debit line unless covered by the migration's line;
  scoped; paged; no «no event» kind — the outbox cannot tell; repair by two people, request by request: a new completed transaction of the
  request's own with a reference number, or its own completed, or a line-only Debit when the used days include the request — else refused
  with the numbers; nothing published), LeaveRequestRepair (migration LVA071_IntegrityRepairs, RLS, one pending per request and kind),
  pages Integrity/Repairs and actions RecordRepair/ApproveRepair/RejectRepair, API GET api/(hr-contracts/)leave-requests/integrity-report.
  Tests Lva071IntegrityPostgresTests and the rollback proof (older images move Used without a line → reconciliation 1, report lists it,
  two people repair, reconciliation 0).
- Results: build -warnaserror 0; unit 469/469 in the leave/guard filters; architecture 447/447; integration Lva071 14/14, Iam052 3/3.
- Finished (UTC): 2026-12-12T09:35Z

## P5 — The acceptance seed, the older tests, AC-LVA-71, the server checks (commit e3bb1d48)

- The acceptance seed already writes the five policies per agency (found in P0); with PLAN-71 the seed sets UsesBalance/MaxDaysPerRequest
  and writes its balances through the ledger. scripts/acceptance-verify.ps1 now expects 15 policies, 3 balance-using annual policies, and
  0 balances that differ from their lines.
- AcceptanceLeaveBalances (new helper): read; wait for the accrual; Create page; adjust to a number by two people (maker records, checker
  approves); EnsureRemaining. AcceptanceLeaverFixture.RequestsAsync (63b/63e) and .Settlement.LeaveBalanceAsync (64a) adapted (accrual or
  Create, then two people); AC-SEP-64a asserts > 30 when the year before exists, else > 0; AcPol49 49b final form; AcOps38's server leave
  check declares LeaveBalanceEntries and asserts its Debit/Credit lines net to zero; AcPol49VpsChecks declares LeaveBalanceEntries.
- AcLva71LeaveBalancesTests a..h (prodLike main, required), fixture AC-LVA-71-approved-without-transaction (+ scripts/acceptance-lva071-
  integrity.ps1, index, README; AcV1T68's fixture list), ac-ownership row; AcLva71VpsChecks (three read-only checks).
- Documents: HCM_002_ATTENDANCE.md leave section; HCM_002_LEAVE_OPENING_BALANCES.md (Arabic guide).
- Results: build -warnaserror 0; guards (AcceptanceCiScope|CiStepsParity|VpsCheckWrite|AcceptanceScriptSqlWrite|ScriptInvocation|
  AcceptanceSkipPattern|Qa066|Lva071|AcOwnership|Fixture) 270/270; gitleaks over the branch: no leaks (14 commits).
- A read-only reference check of the new acceptance code is running (subagent).
- Finished (UTC): 2026-12-12T10:55Z

## Next step
P6 — images: check disk/load; build the 16 service images and hr-migrate:local (base images are gone from this machine: pull mcr's
sdk 10.0.400 / build); then the prod-like stack (acceptance-job.ps1 -Stage prodLike:journey,prodLike:main with -KeepStack or the class
filters), AcLva71 first after journey; the classes that hire in two orders; cycle and settlement stacks; migration on demo-shaped data.
