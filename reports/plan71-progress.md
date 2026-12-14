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
- Finished (UTC): 2026-12-12T06:46Z (commit time)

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
- Finished (UTC): 2026-12-12T07:08Z (commit time)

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
- Finished (UTC): 2026-12-12T07:25Z (commit time)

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
- Finished (UTC): 2026-12-12T07:42Z (commit time)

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
- Finished (UTC): 2026-12-12T08:10Z (commit time)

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
- Finished (UTC): 2026-12-12T08:31Z (commit time)

## P6 — The local stacks, then the independent review (commits 3242b194, e46d00d3)

- Status: done.
- Timing: the image build started 08:35:08Z (16 services one at a time, then hr-migrate:local; free 24 GB, load 2.1 of 8). The machine
  has no .NET base images any more: the build pulls `sdk:10.0.400` and `aspnet:10.0` from mcr (~160–190 KB/s here).
- **Stand-still 08:41Z–10:27Z (1 h 46 min): the machine's network went down** (DNS `EAI_AGAIN` / `server misbehaving` on 127.0.0.53):
  the first service's build failed three times (08:42–08:43Z) and the build stopped; the reference-check subagent died on the same
  outage. Nothing was lost but the pull. Restarted 10:27:38Z with the bases pulled first (`docker pull`, eight tries a minute apart) and
  five tries per service.
- The images are built from 26e4fa58 plus uncommitted test-only changes (`-dirty` in their revision label): the two integration test
  files below and, after the start, the acceptance test files of the reference check. No file a service publishes changed.
- **The migration on demo-shaped data (P-12):** `Lva071LedgerMigrationPostgresTests` now also writes each agency's policies by SQL of
  the previous schema (Annual 30, Sick 15), checks the policies' step under FORCE (Annual from a balance, 30 a request; Sick by its limits,
  15; no carry-over), and after the approval and the cancellation runs the year-opening job on the migrated agencies as the application
  role (15 December 2026: the five migrated 2026 balances untouched, 2027 opened for them at 30, a hire of 1 July 2026 gets 15 then 30;
  a second pass adds no line; the reconciliation counts zero in both agencies). 3/3 passed (25 s with the containers).
- **The reference check (P5 step 2), its findings verified against the source and fixed:**
  1. `scripts/acceptance-lva071-integrity.ps1` returned the fixture's name only as `fixture`; `AcceptanceFixtureEvidence.Expect` reads
     `name`/`file`/`sha256`/`role` → the record now has them, as the other fixture scripts do.
  2. f and h read the refusal from a second GET of the list, but the approval's redirect (which `ScreenSession` follows) already read
     the TempData message → both assert on the page the POST lands on.
  3. h looked for the fixture's request on the first page of the integrity report, but the report is oldest start first, 50 a page
     (the API 100), and the acceptance seed has about a hundred approved requests of agency A without a transaction (all before
     2026-07-28) → h walks every page of the screen (to «الصفحة N من N») and of the API, before and after the repair, and records
     the page and the totals.
  4. g could pick a-contracts-checker's (or the maker's) own employee, whom the approver's queue leaves out by rule → both are left out
     by their `employee_id` claims.
  5. a's redelivery published `PrimaryOrgUnitId = null`, which the consumer writes over the hire's unit → the shared helper takes an
     optional unit (default unchanged) and a's redelivery carries HQ.
- **The build cache:** each service leaves about 2 GB of build-stage cache (its 732 MB context, `COPY . .` 732 MB, the publish 200–380 MB,
  the restore 160 MB), so 16 services would fill the disk. A local sweeper (never committed; PID in `artifacts/plan71/cache-sweeper.pid`)
  deletes by id, one id per call, only this build's finished build-stage entries — regular, not in use, not shared, created after
  10:27:38Z and before the service now building started; never the NuGet cache mount, never an image's (shared) layers, nothing older.
  First pass 10:46Z: 1.27 GB freed (admin-logistics-web's). The first service took 520 s (the NuGet restore into the empty cache mount).
- **P-18's validate scripts** (run while the images built; they read files only): iam050..053, lva057, pay054..056, pay058, pay059,
  sep060..064, ux067, syr003, pol049 (`-SkipTests`), `vps/lint-compose`, `int037-wiring-check`, `v1-doc-truth-validate`: all exit 0.
  **syr001-validate failed** — «IEmployeeCreated must be schema version 6»: it pinned the exact version SYR-001 introduced, and this plan
  raises the event to 7 (the service start). `Syr001LegislationTests.Validate_script_passes` runs it. Rule
  adapted to «version 6 or later» (SYR-001's meaning: the event carries the regimes it added); PASS after. The rewritten
  `testdata/syr00{1,3}/out/validate-report.json` restored.
- **The independent review (P6 step 5; one fresh subagent, read-only, run while the images built; 12 min):** 2 high, 4 medium, 6 low.
  Each checked against the code before acting (no refuter needed: both highs reproduce from the code alone).
  - **H1 (fixed):** the integrity report counted a transaction as «not completed» unless Completed — but the archive moves every approved
    leave's transaction on to Archived (`ITransactionArchived` → `TransactionArchivedConsumer`), so every leave approved through the
    product would have sat in the report, unrepairable. Archived now counts as complete. `Lva071IntegrityPostgresTests` adds an archived
    one (not listed).
  - **H2 (fixed):** applying an opening file set `Used` to the file's number, wiping days the system had debited for approved requests
    (and their cancellation then failed the ledger's guard). The file's used days now replace only the opening figure; the used-side lines
    the system wrote for its own requests (debits, credits, repairs) stay on top; a row whose sum passes its entitlement is refused by its
    line in the dry run. `An_opening_file_sets_the_earlier_used_days_and_keeps_the_days_approved_in_the_system` (PostgreSQL).
  - **M4 (fixed):** each batch of an apply committed alone (the claim with the first), so a later failure left the file half applied and
    Applied; any update failure was reported as «applied before». Now the whole file is one transaction; the applied-index violation maps
    to «applied before», another unique violation to «a balance was made meanwhile — apply again». `A_failure_in_a_later_batch_…` plants a
    database failure in the second batch: nothing written, the file Ready, a second apply whole.
  - **Deviation from P-7 (recorded):** P-7 says the apply runs «one transaction per batch»; the review's M4 showed that with a claim
    for the agency's year, a later batch's failure leaves the file Applied and half applied, and nothing can finish it (a second file
    for the year is refused; an adjustment moves the entitlement only). The apply is now one transaction for the whole file (at most
    20,000 rows), still written in batches of 200 so the tracked entities stay few. Nothing of the plan is deferred; P3's note «an apply
    that fails a row after its first batch leaves the earlier batches» no longer holds.
  - **M1 (fixed):** the Create page made a past year's balance (30 days, none used) on one person's action, which a settlement would pay.
    Create now makes only open years; a past year comes by the opening file (two people). The page and the guide say so.
  - **M3 (fixed):** AC-SEP-64a's copy is hired at M0, so the accrual gives it no year before and its proof had shrunk to «> 0». The year
    before is now loaded by a one-row opening file (a-contracts-maker's dry run, a-contracts-checker's apply; `AcceptanceLeaveBalances
    .OpeningRowAsync`), so the carried-over days and «> 30» are proved again on every fresh stack (a rerun on the same stack finds the
    year taken and records it).
  - **L2 (fixed):** the approval also refuses a transaction an advance or another request points to. **L5 (fixed):** the yearly limit
    counts Executed leaves with the Approved. **L3 (partly):** the architecture test now also reports a balance's numbers written through
    its entry (`Property(…).CurrentValue =`) in code and tests, and `TRUNCATE`/`MERGE` in SQL; planted cases added.
  - **Not fixed, recorded (open issues):** M2 — the policy page lets one person change `CarryOverMaxDays`, `MaxDaysPerYear`,
    `UsesBalance`, `MaxDaysPerRequest` (P-8 says the policy page edits them; a two-person policy change is the owner's call, with LVA-D).
    L1 — a same-year rehire keeps the year's existing (possibly settled) balance (SEP/LVA-D). L3's rest — a `Remove` of a line through a
    variable is not seen by a text rule, and nothing in the database makes the ledger append-only (a trigger was not added this late: its
    effect on the restore drill and the retention jobs is untested). L4 — AC-LVA-71g's scope negative is the 403 (no branch-scoped
    persona holds hr-contracts; the scoped filter is proved on PostgreSQL); 71e on a rerun proves the refusal only. L6 — the opening job
    pages HR.Core by skip/take: a status change during the read can skip one employee until the next daily pass.
  - After the fixes: unit filters 333/333, architecture 447/447, integration filters 80/80 (+1 skipped: needs `hr-migrate:local`, built
    last), format clean on the 14 changed .cs files.
- **Stand-still 2 (10:58Z–11:06Z):** the other project's Rust build filled the disk (7 GB → 1.6 GB free; its `target` 23 GB); the image
  build was stopped by PID at 10:58Z before the disk ran out and restarted at 11:06Z when that project emptied its folder (25 GB free).
  The build now skips images already built from this tree and waits for 12 GB free before each service; `hr-contracts-web` is built
  last, after the review's fixes.
- **Stand-still 3 (about 11:43Z–12:38Z): the network went down again** (apt could not reach archive.ubuntu.com; this session lost its
  connection too). hr-movements-web's build failed three tries (12:10, 12:20, 12:31Z); the fourth started 12:32Z once it was back.
- **Stand-still 4 (13:10Z–13:18Z):** the other project's build, this time in one of its own worktrees (its usual `target` stayed
  empty), filled the disk to 660 MB; my build stopped itself before records-archive-web (13:13:45Z, «free 2 G under 12 G») and was
  restarted at 13:18Z with 21 GB free. Built so far: 14 of 16 services (hr-movements-web took 4,591 s across the outage of stand-still 3).
- **Stand-still 5 (13:17Z): the other project's cleanup removed every Docker image no container used** — all 14 images built so far
  and the .NET base images (the build cache and the NuGet cache mount stayed). Full rebuild from 3242b194 (label `3242b194…-dirty`: only
  this progress file differs, which no image uses), each image now held by a sleeping container (`plan71-hold-<service>`, `--network
  none`, removed by name at the end) so a cleanup of unused images cannot take it.
- **Stand-still 6 (about 13:30Z–13:50Z): the network dropped again;** the aspnet pull failed eight tries and the build stopped. Restarted
  at 13:54Z.
- **Stand-still 7 (2026-12-12 ~14:00Z – 2026-12-13 13:39Z, about 23.6 h):** the network dropped again at about 14:00Z (dev-analytics-web
  failed five tries, 14:16–14:42Z), then **the machine was shut down at 14:42Z** (`last -x`: system down 17:42 local) and booted at
  13:36Z on the 13th. Keep-awake restarted (new PID in `artifacts/plan71/keepawake.pid`). The local helpers (in /tmp) were lost and
  rewritten; the three images built from 3242b194 survived, their holds restarted; the build resumed at 13:41Z.
- **The first full image build, done (13:41Z–14:16Z on the 13th for the last 13 services, the first 3 on the 12th, 13:55–13:59Z):** the
  16 services one at a time, each held by a sleeping container. Times on a warm NuGet cache: 75–458 s each (hr-core-web the longest).
  Every service image carries `3242b194…-dirty` (HEAD 3242b194 plus `reports/plan71-progress.md`, which no image uses);
  `hr-rabbitmq:local` sets no revision label (its Dockerfile has none) and was built in the same run. The migrator from 14:16Z.
- **Stack 1 (prodlike, fresh), 14:45Z:** ready in 970 s; the journey (RecruitmentToHireJourneyProdLikeE2ETests) passed in 41 s;
  **AC-LVA-71 first run: a–f passed, g and h failed with 429** — g's 150 requests through the screens (a token GET, the POST and its
  redirect each, then as many for the deletes) passed the gateway's 600 requests a minute for a-contracts-maker, and h met the same
  window. Not a product defect: the gateway's limit does its job. Fixed in the harness: `ScreenSession` (the shared screen client) now
  does what any client should and `PayrollCycleDriver` already does — on 429 it waits as long as Retry-After says and sends the same
  request again (a 429 is refused before any service sees it). g's first run left 22 pending requests (its cleanup met the 429 too):
  each run of g now tags its requests (`AC-LVA-71g-<run>-nnn`) and counts only its own.
- **Stack 1, the rest (15:04Z–15:42Z):** s1b main after AC-LVA-71 — AC-LVA-57, AC-POL-49, AC-SEP-60, AC-SEP-61: 30/30 (424 s); s1c
  isolated, each alone — AC-INT-37 8/8 (152 s), AC-MSG-40 8/8 (158 s), AC-OPS-39 8/8 (321 s), AC-SEP-60 sweep 1/1 (358 s), AC-OPS-69 8/8
  (34 s); s1d v1 — AC-15, AC-16 2/2 (66 s); **s1e AC-LVA-71 again, after all of them: 8/8 (100 s, g and h included)**; s1f compensation —
  AC-SEP-63 8/8 (542 s). So the hiring classes ran after AC-LVA-71 (s1b–s1d) and AC-LVA-71 after them (s1e).
- **Stack 1's end checks (15:42Z, read-only):** the reconciliation counts zero in every agency; 1,571 employees in service, none without
  an annual balance of 2026 or of 2027; the missing-agency counter: no sample and no warning line in the 15 services (/metrics 200 each;
  the checker first counted my own hold container `plan71-hold-hr-gateway`, which inherits the project's labels from its image — fixed
  in the helper); 52 year runs recorded (e.g. agency A: 2026 made 36, skipped 1,102; 2027 made 1,138). The stack-start verification
  passed 69/69, the new `DATA-LEAVE-POLICY` 15, `DATA-LEAVE-BALANCE-TYPE` 3 and `DATA-LEAVE-LEDGER` 0 among them; the end-of-stack verify
  fails only on the row counts the tests add (employees, leaves, contracts…), as after every run. Stack down (`acceptance-reset`).
- **Stack 2 (prodlike, fresh; the cycle), 15:45Z–16:09Z:** ready in 930 s; **AC-PAY-59 (the full monthly cycle) 1/1 (413 s)** — the
  payroll's results as the class asserts them, unchanged. End checks: reconciliation zero in every agency; 1,531 in service, none
  without a 2026 or 2027 annual balance; the counter clean in 15 services. The end verify fails only on the runs, jobs, orders and audit
  rows the cycle writes.
- **The CI limit (QA-066):** prodlike's stage 80 → 85 and job 105 → 110 (AC-LVA-71 joins its main group: 82–89 s locally); the
  `Qa066*`/`CiStepsParity` tests 139/139 and `pay059-validate` pass.
- **Stack 3 (prodlike, fresh; the settlement), 16:09Z–16:31Z:** ready in 962 s; **AC-SEP-64 9/9 (264 s)** — 64a loaded its year before
  (2025) by the one-row opening file («applied»: a-contracts-maker's dry run, a-contracts-checker's apply), so its leave payout counted
  the carried-over days and «> 30» held again. End checks: reconciliation zero, no employee in service without a 2026 or 2027 balance,
  the counter clean in 15 services. Stack down.
- **Stacks, in all:** three fresh production-like stacks (ready in 970, 930 and 962 s); every class run passed but AC-LVA-71g/h's first
  run (the gateway's 429, fixed in the harness); AC-LVA-71 passed 8/8 after the hiring classes on the same stack. AC-LVA-71's first-order
  pass of g and h on a fresh stack is left to the PR's run (no fourth local stack). No committed evidence was rewritten
  (`git status` clean but my own files).
- **The full Testcontainers step on the host, CI's command and filter** (`Category=Testcontainers&Category!=ObjectStorage`, coverage
  settings, 16:31–16:53Z): **414 passed, 1 skipped** (20 min 49 s) — the skipped one needs `HRM_MIGRATE_IMAGE`, which CI does not set;
  run apart with `HRM_MIGRATE_IMAGE=hr-migrate:local`: passed (the image with the LVA071 migrations bootstraps empty volumes, a second
  run applies nothing; 1 min 41 s).
- `origin/main` has not moved (aea4a4cb): no merge.
- Finished (UTC): 2026-12-13T16:58Z

## P7 — main, the local gates, the release branch, the PR (status: done)
- `origin/main` not moved (aea4a4cb): no merge.
- The full Testcontainers step: P6's (16:31–16:53Z, 414 + 1, the 1 passed apart); nothing it builds or tests changed since.
- `dotnet build HRManagement.slnx -c Release -warnaserror`: 0 warnings, 0 errors (310 s).
- release/plan-71 = origin/main + the feature branch (`--no-ff`, d92e6f18) + `reports/plan71-pr.md` (378402e5).
- The local CI steps on 378402e5, from 17:02Z: a fresh `git clone --local` at /home/omar/plan71-ci-clone; `run-steps.sh --all
  --continue-on-error --skip "Verify Docker builds"` (every image was built from this tree in P6 and CI builds them again; an image build
  here needs 12 GB the other project keeps taking); compiler servers and node reuse off, `dotnet build-server shutdown` first,
  `DOTNET_ROOT=$HOME/.dotnet` (the coverage step, as PLAN-64/68/70).
- **The local CI steps' first run on 378402e5 (17:02–17:58Z, stopped by its PID tree):** the validators, restore, formatting, the
  build, the EF model check, architecture 447/447 passed; **unit 8,195/8,197**: (1) `Pol049RulesInventoryTests` — the new static rules
  file `LeaveEntitlementRules.cs` had no row in `docs/policy-rules-inventory.csv` (and no mapping in `scripts/policy-inventory.ps1`):
  fixed — mapped to `Contracts.Leave` like `LeaveAndAdvanceRules`, the inventory regenerated (6edec440), Pol049 225/225; (2)
  `GatewayAuditPathRedactionTests.The_prefixes_come_from_the_setting…` — not this plan's code: the redactor's compiled regex has a 250 ms
  match timeout and under the other project's load (29 on 8 CPUs) its first match timed out and it returned the safe placeholder; alone
  24/24. The run was stopped (its remaining steps run again on the new head) and **rerun in a fresh clone of 6edec440 from 18:02Z**.
- **The local CI steps on 6edec440 (18:02–19:04Z, fresh clone):** 91 passed, 1 not run (`Verify Docker builds`, by `--skip`), 2
  failed: **Unit tests — the test host crashed** after 2,692 tests (vstest printed «Passed!» above «Test Run Aborted»): the kernel
  logged a segfault inside the .NET runtime (`libcoreclr.so`, a thread-pool worker) at 18:30:41Z, with the machine under the other
  project's load and 2.9 of 4 GB swap in use — not a test failure; and **Coverage gate** (it reads the unit run's coverage). In
  between: integration in-memory 718 + 4 skipped, Testcontainers 414 + 1, architecture 447. Both steps rerun alone in the same clone
  (`--step`, which keeps the other steps' records and rebuilds the summary), with the coverage report, from 19:05Z at load 2.7.
- **The unit step alone, again on 6edec440:** 19:05Z crashed after 3,372 tests (the runtime fault again, kernel: segfault in
  `libcoreclr.so` at the same instruction); 19:11–19:21Z the same command by hand with `--blame-crash`: **8,197/8,197 passed**;
  19:22Z crashed after 786; 19:24–19:36Z completed: 8,196/8,197 — `GatewayAuditPathRedactionTests.The_prefixes_come_from_the_setting…`
  again (a fresh compiled pattern's first match passed its 250 ms timeout under load, so the redactor returned the placeholder alone,
  by design). So: an intermittent runtime crash of this machine (5 full unit runs: 3 crashed, 2 completed) and one timing-dependent
  test (failed in 2 of the 3 completed runs). The test now warms its compiled pattern before it asserts (6f903e8c; its meaning — the
  configured prefixes — unchanged); 3/3 alone. **The local CI steps run again, in full, on 6f903e8c** (a fresh clone, from 19:43Z).
- **The full run on 6f903e8c, its unit step (20:06–20:17Z):** no crash, the redaction test passed; 8,196/8,197 — this time
  `Iam050EvaluatorDelegationTests.The_delegate_of_a_branch_scoped_principal_cannot_approve_outside_that_branch` failed with
  **`InvalidProgramException: Common Language Runtime detected an invalid program`** inside EF Core's `PropertyAccessorsFactory` (a
  compiled expression) — another fault of the runtime itself, like the two segfaults in `libcoreclr.so`. No assertion of this plan's
  code failed in any run; the machine's .NET runtime fails intermittently under load (code generation, the JIT, the thread pool).
- **The unit step rerun alone on 6f903e8c (20:52–21:02Z, load 3): 8,197/8,197.** The local CI summary of 6f903e8c: **93 passed, 1 not
  run** (`Verify Docker builds`), `ok: true`. Pre-push (`plan035-prepush.ps1 -AllowNotRun "Verify Docker builds" -Branch
  release/plan-71`): gitleaks, actionlint, cilocal, forbidden, nonprod, signatures — PASS.
- 21:05:29Z release/plan-71 pushed (6f903e8c; the owner's token for that command through a local credential helper, the active gh
  account unchanged); **PR #76** https://github.com/omardefdev/HRManagement/pull/76; its CI run 49163796340.
- Finished (UTC): 2026-12-13T21:06Z

## P8 — The demo server (status: done)
Server changes, each with its undo, as made:
- 21:06:13Z GHCR build of release/plan-71: deploy.yml run 49163831796 (action=build, tag 6f903e8c6d54). Undo: none (images in GHCR).
- 21:06:50–21:07:34Z the backup by the service (`docker exec hrm-backup backup-now`): ok, **snapshot e57810b6**, 18 databases, 16
  volumes, restic check (10%) no errors; `verify-backup-catalog.sh`: backup-nightly OK, backup-offsite NOT-CONFIGURED (D-OPS-5). The
  way back for the data. Undo: none (a backup).
- 21:09Z the demo's leave numbers again (read-only, `artifacts/plan71/vps/demo-leave-before.txt`): 425 annual 2026 balances, 12,750
  days, 3,270 used, 401 with used days — as P0; requests Approved 68 (all without a transaction), Executed 33, Pending 33, Cancelled
  89, **Rejected 33 (P0's table says 32: one request was rejected on the demo since)**; the five policies as P0; 45 separation
  records, the fingerprint of their frozen leave balances and bases `c1c647148e12581a61129b61e6a4ea4c` (to compare after the deploy).
  So P-14's predictions stand: 425 Opening + 401 Debit = 826 migration lines; the opening job 50 balances for 2026 and 475 for 2027.
- 21:07:46–21:21:06Z the picture's baseline (`refresh-picture.ps1 -Baseline -DeployTag 6f903e8c6d54 -Label before-deploy -NoBuild`):
  running 0367e4ba8ada, 40 values, 507 tables (`artifacts/vps/picture.env`). PLAN-71 changed no picture code, so the older Debug build
  of the acceptance tests that the tool runs takes the same picture.
- 21:06:13–21:16:46Z GHCR build 49163831796 (6f903e8c6d54): success, 20 jobs, 10 min 33 s.
- **21:21:22–21:33:22Z `deploy.ps1 -Tag 6f903e8c6d54`: exit 0, 627 s** (scp 15 s, pull 241 s, up 254 s, bootstrap 89 s,
  keycloak-reconcile 44 s — 0 changes, all healthy 52 s after up); deployed 6f903e8c6d54 (previous 0367e4ba8ada). The deploy's smoke:
  51 pass, 0 fail, 2 warn (backup-offsite not configured, D-OPS-5). Undo: `scripts/vps/deploy.ps1 -Rollback` (0367e4ba8ada from GHCR;
  the older images ignore the new tables and columns; a leave approved under them moves a balance without a line, which the
  reconciliation shows — a forward deploy then needs the differences explained by adjustments; the data's way back is snapshot
  e57810b6 by `scripts/ops070-restore.sh`, the owner's call).
- **The numbers after the deploy (21:34Z, read-only; `artifacts/plan71/vps/demo-leave-after.txt`) — every one as P-14 predicted:**
  the five LVA071 migrations applied; the migration's lines **425 Opening (12,750 days) + 401 Debit (3,270 days) = 826**; the job's
  runs 21:31:11Z **2026: Completed, made 50, skipped 425, refused 0** and 21:31:15Z **2027: Completed, made 475** (525 Accrual lines,
  15,750 days); balances 2026: 475 (14,250 / used 3,270), 2027: 475; **reconciliation 0**; the policies as migrated (Annual from a
  balance, 30 a request; Maternity 90, Other 30, Sick 15, Unpaid 60; carry-over empty); FORCE on all six tables; **the 45 separation
  records' frozen leave balances unchanged** (fingerprint `c1c647148e12581a61129b61e6a4ea4c` before and after). No closing (no value).
- **The PR's run 49163796340 on 6f903e8c (21:05:54–22:17:36Z, 72 min): GREEN** — 38 checks pass, none failing, mergeable CLEAN:
  Acceptance images 22m26s, lab-main 23m4s, lab-rest 16m13s, leastpriv 10m43s, meta 30m22s, prodlike 45m10s (the stage step 41.8 min
  of its 85; **prodLike-main 118/118 in 893 s, AC-LVA-71a..h on a fresh stack among them**), prodlike-cycle 18m12s, prodlike-identity
  28m2s, prodlike-policy 10m38s, prodlike-restore 17m8s, prodlike-settlement 12m36s, prodlike-v1 19m18s, prodlike-final, CI 35m30s,
  CodeQL 20m19s, E2E 14m26s, Gitleaks 59s. The prodlike limits (85/110) stand.
- 21:34:42Z the server checks started: 126, one at a time (`artifacts/plan71/vps/list.txt`: the six picture checks first, then this
  plan's three, then the 117 others; each `dotnet test --filter FullyQualifiedName=… --blame-hang-timeout 20m`, 30 min limit, stdin
  closed); results in `artifacts/plan71/vps/chain.log`. The six picture checks right after the deploy: **6/6** (70–250 s each); this
  plan's three: **3/3** (every employee in service has an annual balance of 2026 and 2027; every balance equals its lines and the
  migration wrote 425 + 401 lines; the job's record holds both completed openings).
- 21:54–21:58Z four checks failed with a TLS handshake refusal: the chain had not set `VPS_APP_DOMAIN`/`VPS_SSO_DOMAIN`, so they asked
  the server for the default `hr.hrm.test` (the ops doc lists both as required). Nothing reached the application. The chain stopped by
  PID at 21:58Z and restarted from AC_CAREERS_REF with `hr.161-97-185-71.sslip.io`/`sso.161-97-185-71.sslip.io`: AC_CAREERS_REF and
  AC_IAM_50's transfer then passed.
- **The chain's end (02:03:47Z):** of the 126 — 6 picture checks and this plan's 3 first, then 117 — **117 passed, 5 skipped, 4 failed** (the four
  TLS refusals of the first pass not counted: they reran): skipped as PLAN-70 recorded them (blocked for data: AC-IAM-50 step two, AC-UX-67 destructive form, AC-WF-43, AC-WF-44;
  AC-OPS-70 off-site, D-OPS-5); AC-OPS-69 app roles («demo», expected «least-privilege») and readiness (NOT READY: 10,095 + 428 audit rows
  with an empty agency) — known, as PLAN-70 (D-69-4: the demo's posture is demo; the switch is the owner's); **AC-OPS-38 (the leave
  check)**: its ID-card part's ssh was reset by the server at the key exchange (`kex_exchange_identification`), after its leave part;
  **AC-OPS-39f**: its recreation of every service met RabbitMQ unhealthy (the flap my notes record), and its own `up -d` could not start
  the gateway and admin-logistics-web (left «Created»).
- **02:05:11Z repair (a server change):** `docker start hrm-hr-gateway hrm-admin-logistics-web` — both healthy, 22 containers running.
  Keycloak's database settings checked intact (presence and length only). The gateway was down about 10 min (01:55–02:05Z). Undo: none
  needed (the deploy's own containers, as created by the check's compose call with the deploy's file list).
- 02:05–02:16Z rerun alone: **AC-OPS-38 passed** (201 s: a leave filed, approved and cancelled; its Debit and Credit lines net to zero)
  and **AC-OPS-39f passed** (477 s); 22 containers running, all healthy.
- 02:17–02:25Z the picture after the checks (`-Label plan71-pass1`): running 6f903e8c6d54, 40 values, 512 tables. `-Compare
  before-deploy plan71-pass1`: 106 tables moved; 6 «outside every declared scope», all six the release's own as P-14 wrote them
  (`__EFMigrationsHistory` 36 → 41; the three new empty tables; `LeavePolicies`' new columns; `LeaveYearRuns` 6 rows — the job at each of
  three starts, the four later passes made nothing). Balances 425 → 950 (+525), lines 1,357 (826 + 525 + 6 from three test leaves),
  requests 256 → 259, reconciliation 0 (`artifacts/plan71/vps/demo-after-checks.txt`).
- 02:28Z `smoke.ps1 -RequireIntegrationWiring`: 51 pass, 0 fail, 2 warn (backup-offsite, D-OPS-5).
- The committed `acceptance-evidence/` files the checks rewrote (40) restored from git; their four new summary.md files moved to
  `artifacts/plan71/vps/evidence-extra/`; a server check's replay file (`reports/msg040-replay-server-*.json`) moved to
  `artifacts/plan71/vps/`. Nothing of evidence committed.
- The documents: `docs/OPS_VPS_SINGLE_HOST.md` (what PLAN-71 left on the server, the rollback note), the gap study's «الحالة» lines
  (G-LVA-01, G-LVA-02, G-LVA-12 in part; naming run 49163796340), card HCM-002's evidence line; `hcm002-validate` and
  `v1-doc-truth-validate` pass. The final report written (`reports/plan71-final-report.md`).
- Finished (UTC): 2026-12-14T02:32Z
- P8 step 1 (read-only, 17:02Z): SSH to hrm-vps answers (host key as known); 22 containers up, 44 GB free, load 3.4; the running tag
  0367e4ba8ada is on origin/main.

## P9 — the merge (the merge note)
Merged by agent on owner instruction (UTC): 2026-12-14T02:44:19Z
- PR #76 https://github.com/omardefdev/HRManagement/pull/76 (release/plan-71 → main), merged with `gh pr merge 76 --merge` as
  **fe7b74006fa0** after every check of its last run was green: run 49198780521 on aeaa9610 (the report and the documents; the
  acceptance stages reused from 49163796340): Acceptance, Acceptance images, Acceptance stage lab-main, lab-rest, leastpriv, meta,
  prodlike, prodlike-cycle, prodlike-final, prodlike-identity, prodlike-policy, prodlike-restore, prodlike-settlement, prodlike-v1, CI,
  CodeQL, Dedupe post-merge run, E2E, Gitleaks, Reuse check — 20/20 pass. 49163796340 (6f903e8c) ran every stage in full: 38 checks,
  72 min; prodLike-main 118/118 with AC-LVA-71a..h on a fresh stack.
- main = origin/main = fe7b74006fa0. main's push run 49200455498: green (the post-merge dedupe, 67 s).
- **main's full run 49200530363** (workflow_dispatch on fe7b74006fa0, 02:45:00–03:55:19Z, 70 min): **RED on one older class only —
  AC-MSG-40d**, and on what follows from it (prodlike-final's AC-V1-65a «every required class passed», and the Acceptance summary).
  **AC-LVA-71a..h passed in it** (prodLike-main 118/118); every other stage green. The cause is a date in AC-MSG-40d, not this plan:
  it takes «today + 20 days», and when that falls in the next year it uses 20 December of this year; from 2026-12-14 (UTC) that is
  six days ahead, inside the seeded annual policy's 7-day notice, which the approval has checked since before PLAN-71 (aea4a4cb's
  `ValidateLeavePolicy`), so the approval is refused and no outbox row appears («The outbox row must be committed while the broker is
  down»). It passed on 2026-12-13 (the PR's run and the local stacks: 20 December was then 7 days ahead). It fails every run until the
  year turns — tonight's nightly too. Fix (its owner, MSG-40/PLAN-40's test): pick a day at least the policy's notice ahead in a year
  that has the employee's balance. Not fixed here (no second PR); offered as a follow-up.
- AC-LVA-71's evidence of record: the folder `AC-LVA-71` in the artifact `acceptance-stage-prodlike` of PR run 49163796340, then of
  main's run 49200530363 (8/8 in both; the run itself red on AC-MSG-40d as above).
- The network dropped again on 2026-12-14 about 03:10–04:40Z (the run finished meanwhile; read at 04:42Z).
- After the merge: the `plan71-hold-*` containers (19) removed by name; the local CI clone removed; keep-awake stopped by its PID.

## Next step
None for PLAN-71. Follow-up: AC-MSG-40d's date (red on main from 2026-12-14 until the year turns).
