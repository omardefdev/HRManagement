Started (UTC): 2026-12-14T12:11:00Z

# PLAN-72 progress — a correct conflict gate for employee movements

Main folder: /home/omar/HRManagement (the owner's Linux notebook). Branch: feature/plan-72-mov-conflict-gate from origin/main 4bae4d9f.
Keep-awake: systemd-inhibit PID in artifacts/plan72/keepawake.pid (378295). Power: AC (online=1).

## Phase status

| Phase | Status | Finished (UTC) |
|---|---|---|
| P0 baseline | done | 2026-12-14T12:25:37Z |
| P1 rules | done | 2026-12-14T12:33:49Z |
| P2 guard, check points, constraint | done | 2026-12-14T12:59:46Z |
| P3 eligibility, pages | done | 2026-12-14T13:20:14Z |
| P4 report, AC-MOV-72, older tests, documents | done | 2026-12-14T14:34:08Z |
| P5 local stack, review | next | |
| P6 PR | pending | |
| P7 demo server | pending | |
| P8 merge, final report | pending | |

## Decisions (with reasons)

- P4: AC-MOV-72's employees are its own hires (HR.Core's form, HQ), each record classified law50 through the leaver fixture's named allowance (`AcceptancePayrollRegime.ClassifyEmployeeRecordAsync`) — no screen classifies a new employee's regime; d's separated employee is a seeded Terminated one (no screen ends a service in one step), his refused request cancelled at the end; d's open separation is a leaver copy with a Draft resignation (cancelled by the fixture's clean-up). AC-IAM-50 now cancels what it approves (its old pick left two approved transfers on one seeded employee every run).
- P4: the server check that writes stops through AcceptanceGate.RequireData (Blocked evidence) when the demo has no active employee with an executed transfer — P0 found none (no transfer was ever executed on the demo); nothing is written then.

- P3.2: the page's reference of a request is the first eight characters of its id (pages showed no number before); shown as «المرجع» on the five details pages and used in every message. The digest posted back (`shownConflicts`) is a hash of the other movements' ids, so a page never carries the reference of a movement outside the caller's scope. Visibility: a transfer by both units, a loan by lending and borrowing units (and a delegate's principal scope); secondment, promotion and delegation are central-only kinds — visible to an unrestricted caller only.

- P3.1: **the open separation is asked of HR.Contracts** (HR.Core learns of a separation only at its execution): HR.Contracts' first service route `GET api/internal/employees/{id}/open-separation` under `ServicePolicies.ContractsOpenSeparationS2S` (svc-hr-movements alone, new scope `hr-contracts.lookup` with audience `api-hr-contracts`; HR.Contracts accepts that audience through `ServiceIdentity:ApiAudience` in its appsettings.json). The realm is rendered from the wiring matrix and the deploy's reconcile creates the scope, its audience mapper and the client's optional scope — no hand edit of a realm.
- P3.1: HR.Core's route `GET api/internal/employees/{id}/movement-eligibility` under `ServicePolicies.HrCoreMovementEligibilityS2S` (svc-hr-movements alone, scope hr-core.lookup it already holds). The lifecycle and service-record policies are not widened; the lifecycle allow-list exception stays (HR.Movements still does not call lifecycle-flags).
- P3.1: D-72-3 mapping — Terminated, Retired, Resigned, Deceased, Merged **and Anonymized** (a record only a separated employee becomes) → «الموظف منتهية خدمته»; Suspended → «الموظف موقوف عن العمل»; OnLeave → notice; Active, Seconded, PendingActivation are not stopped by status (D-72-3 does not name them; the conflict table decides their movements). An unknown reason, another employee's answer, a 404 → unreadable.
- P3.1: both owners are asked in parallel under one 5-second timeout (`Movements:Eligibility:TimeoutSeconds`); the shared service client's resilience (circuit breaker) stays as for every S2S client.

- P2: the guard's entry is named `ExecuteAtomicAsync`: it is a unit of work in PLAN-40's sense (stages, saves and commits in one transaction) and the outbox scanner reads that name as one — no change to the scanner or its allow-list.
- P2: the guard joins an open transaction (a consumer under the bus outbox) with a savepoint and leaves the commit to the owner; otherwise it owns the transaction and refuses to start if anything is staged before it (it is the decision's unit of work).
- P2: a fail-closed placeholder `NoEligibilitySourceYet` (answers «تعذّر التحقق من حالة الموظف») is registered until P3 adds the owners' routes; it is never «movable».
- P2: the saga's end (`TransferExecutedConsumer`) is a closing decision (lock, no conflict check: the execution was checked when it was decided); the compensation's reopening of an executed transfer before its date is an opening decision (eligibility and conflicts; refused → the transfer stays as it is). Seeders are not decisions (the constraints hold them).

- **The plan file is absent** (no branch, remote or open PR holds PLAN-72-mov-movement-conflict-gate.md): the prompt is the specification (P-1); committed as docs/acceptance-plans/execution/PLAN-72-AGENT-PROMPT.md, extracted from this session's transcript text.
- PLAN-71's merge note (docs/plan-71-merge-note, 63e4778a) cherry-picked as 350c2cd8; the local branch deleted after checking its diff is on this branch.
- **The exclusion constraint fits** (baseline): btree_gist is needed and the migrator has no CREATE on hr_movements_db; the administrator's bootstrap (already before every migration) creates the extension in hr_movements_db, the migration creates the constraints as the migrator. No role gains a privilege.
- **The open separation lives only in HR.Contracts**: HR.Contracts gains one service route for HR.Movements alone (new scope hr-contracts.lookup, audience api-hr-contracts, through the realm's code and the deploy's reconcile). HR.Core gains the status route.
- **Conflict semantics** (P-4): a conflict is an overlap of periods between movements in an open state; a decision is checked on the earlier of today and the candidate's first day, so an expired, unclosed temporary movement blocks only a period that reaches back into its own (exactly what the exclusion constraint refuses); it never blocks a movement that starts after its end.
- Promotion vs promotion: D-72-2 names no rule; no conflict in this plan, noted for PLAN-74.

## Files changed

- reports/plan72-progress.md, reports/plan72-baseline.md, docs/acceptance-plans/execution/PLAN-72-AGENT-PROMPT.md
- src/Tests/HRManagement.UnitTests/Mov072ConflictRulesTests.cs (P0: the reproduction; P1: the whole table)
- P4: scripts/mov072-blocked-report.ps1; AcMov72ConflictGateTests (a, b, c, d, e, f), AcMov72EligibilityOutageTests (isolated), AcMov72VpsChecks; adapted Ac06TransferAccessTests (pick by the new definition), AcIam50ApproverReachDelegationTests (pick by the new definition, cancels what it approves), AcIam50VpsChecks (pick), AcMsg40AtomicPublishingTests (an active employee without an open separation); ci-scope.json (main + isolated), ac-ownership.json (AC-MOV-72); docs FUN_003_EXCEPTION_PATHS, FUN_003_UAT_PACK (U8), gap study status lines (G-MOV-03, -05, -10, -14), FUN-003 card, policy-rules-inventory.csv
- P3.2: HR.Movements.Web/MovementConflictVisibility.cs, MovementDecisionUi (panel, AnswerAsync, digest), Views/Shared/_MovementDecisionPanel.cshtml, the five Details views (panel, reference, digest in opening forms), the five Details actions; test Mov072PanelScopeTests
- P3.1: SharedKernel/Employment/MovementEligibility.cs; ServiceIdentity (scope, audience, two policies) and ServiceAuthorizationExtensions; HR.Core EmployeeMovementEligibilityInternalController; HR.Contracts EmployeeSeparationInternalController + appsettings ApiAudience; HR.Movements EmployeeMovementEligibilityCheck (+ clients, registration), the P2 placeholder removed; wiring matrix, docker-compose.services.yml, k8s hr-movements patch, docs/SERVICE_WIRING_MATRIX.md; HrCoreEndpoint production default list; tests Mov072EligibilityTests, Mov072EligibilityRouteHttpTests, Iam051 A18, ProductionWiringMatrixTests allow-listed policies
- P2: HR.Movements.Infrastructure/Services/{MovementLedgerQuery,MovementConflictGuard,EmployeeMovementEligibility,MovementConflictGuardRegistration}.cs; migration 20261214123803_MOV072_OneOpenTransfer (index + 3 exclusion constraints); MovementsDbContext (filtered unique index); every opening/closing action of the five controllers and the two consumers through the guard; HR.Movements.Web/MovementDecisionUi.cs; deploy/bootstrap/ensure-extensions.sql + bootstrap.sh step 3 + docker/init-service-roles.sh + make-deploy-bundle.ps1; tests: Mov072TransitionArchitectureTests, Mov072ConflictPostgresTests, Mov072MigrationPostgresTests, Mov072GuardForTests (unit + integration), constructors in Iam050/Msg040Movements/SoD tests
- P1: HR.Movements.Domain/Services/MovementConflictRules.cs (new); MovementWorkflowRules.cs (old gate removed); MovementRegimeValidationService.IsCrossRegimeTransfer (one definition); MovementKind.Secondment display «انتداب» (was «إعارة»); the three old callers use the new rules until P2; Fun003MovementsJourneyTests rewritten

## Test results

- P5 stack 1 (prod-like, -NoBuild on images 802778b8 + hr-movements/migrator afa32f49; ready 16:06:52→16:22:42Z, 950 s; bootstrap ran 3-extensions and MOV072). s1a «before» (16:25–16:34Z): journey PASS 41 s; AC-06 PASS 13 s; AC-IAM-50 5/5 2 min 39 s; AC-INT-37 8/8; AC-MSG-40 7/8 — Ac40g failed at `Assert.Equal(1, notes)` (the replay found 2 promotions): an earlier runner killed mid-class had left its `dotnet test` (AcMsg40, AcIam50) running beside s1a, restarting hr-core and executing a promotion of its own at 16:24–16:29Z; the orphans were stopped by their PIDs; AC-MSG-40 reruns alone in s1c to settle it. s1b (16:35:31–16:36:22Z): **AC-MOV-72a..f 6/6 PASS, 46 s.**
- P5 stack 1, after AC-MOV-72 (s1c 16:38:54–16:46:13Z): AC-06 twice 1/1 + 1/1 (9 s, 10 s); AC-IAM-50 5/5 (167 s); **AC-MSG-40 8/8 (114 s) — alone, Ac40g passes: s1a's failure was the orphaned run**; AC-INT-37 7/8 — Ac37b «No fresh Appointment transaction»: its query takes the newest journey appointment without a decision and s1a's Ac37b had used it (the CI stage runs the journey right before AC-INT-37, once). s1c2 (16:46:41–16:49:37Z): journey 1/1 (21 s) then **AC-INT-37 8/8** (154 s). s1d (16:49:42–16:50:07Z): **AcMov72EligibilityOutageTests 1/1 alone, last (24 s)**; HR.Core up and /health/ready 200 at 16:50:17Z.
- P5 stack 1 end checks (16:50–16:52Z, read-only): every one of the 15 services /health/ready 200 and /metrics 200, `db_command_without_tenant_total` no sample, no «ran with no agency» line; `scripts/acceptance-verify.ps1`: 43/69 — the stack-start verify passed 69/69 (stack1.log); after the runs 22 seeded counts differ by the rows the classes add (as after every run), DATA-EMP-STATUS/SITES/TENANT-VOLUMES from the same rows, and the three integrity checks PLAN-68 recorded as pre-existing: TENANT-01/02 = 4 hr_core_db.AuditLogs rows with an empty agency, written by the journey's DeclareCoi and CreateCriteriaVersion (2 per journey run, 16:25 and 16:46Z; recruitment code this plan does not touch), REF-01 = 3 card requests + their issued cards for the random employee id AC-INT-37c inserts per run (16:31, 16:44, 16:47Z). `scripts/mov072-blocked-report.ps1 -Target local`: held 4 (transfer 3, secondment 1), free now 2, still in conflict 2 (TransferMeetsTemporary), expired temporary movements not closed 42, **two open transfers 0, index 1, period constraints 3**. Eligibility call (hr-movements log, 122 decisions and pages incl. the outage): min 3 ms, median 7 ms, p95 37 ms, max 735 ms. Stack down -v (`scripts/acceptance-reset.ps1`, 16:52:46Z): 0 containers, 0 volumes; `git status` clean of evidence (the runner writes under artifacts/plan72/runs).
- P-16's validate scripts (16:53–16:55Z, files only): iam050..053, lva057, pay054..056, pay058, pay059, sep060..064, ux067, syr001, syr003, pol049 (-SkipTests), vps/lint-compose, int037-wiring-check, v1-doc-truth-validate — **all exit 0**; the rewritten testdata/syr00{1,3}/out restored.
- Release build `-warnaserror` (16:55:13–16:59:58Z): 0 warnings, 0 errors, 4 min 45 s. origin/main 4bae4d9f unchanged (contained).
- **The full Testcontainers step** (CI's filter `Category=Testcontainers&Category!=ObjectStorage`, Release, --no-build, coverage, 17:00:03–17:19:53Z, 19 min 10 s): **422 passed, 1 skipped, 1 failed**, no abort («All tests finished running»). Skipped: `Ops038BootstrapIdempotencyTests…hr_migrate_image…` (needs `HRM_MIGRATE_IMAGE`, which CI does not set; as PLAN-71). Failed: `Ops039KeycloakRealmImportTests.Production_import_has_…every_client_and_scope` — `Assert.Equal(9, Matrix.Scopes.Count)`, actual 10: the pin of the wiring matrix's scope count, and this plan adds `hr-contracts.lookup` (D-72-4) on purpose; every one of the 10 scopes was imported (the assertion before it passed). The same pin in `AcOps39KeycloakDataProtectionTests.Ac39a` (acceptance) would have failed the same way. Both set to 10 with a comment naming the scope — as PLAN-42 moved it from 8 to 9 when it added its scope (4cb066f8). No other test pins the movements client's scopes. Ops039 alone after the fix (17:22–17:29Z): **10/10**; integration and acceptance projects build with `-warnaserror` 0/0.

- P5 independent review (one fresh agent, read-only, 15:00Z; no high finding): fixed all seven — (M1) a secondment's and a transfer's Edit now run under the employee's lock and re-check «pending» (an edit never changes a request approved meanwhile); (M2) recording a promotion is an opening decision under the guard (D-72-1: pending = open) and the scanner counts PromotionRequestStatus.Pending; (L3) the compensation's revert of a cancelled transfer is a closing decision (it does not reopen); (L4) the joined (consumer) path undoes only the entries the decision changed and handles a constraint violation inside its savepoint — it never clears the owner's context; (L5) a refusal names every reason (period, status, each conflict); (L6) a period to DateOnly.MaxValue has no end instead of throwing, and a period that ends before it starts is refused at its creation; (L7) AC-MOV-72e approves the promotion too; (L8) FUN_003_VERIFICATION. Tests: Mov072ReviewFixesTests (6) and the joined-path PostgreSQL test; unit 308/308, integration 38/38. Promotions have no cancel or reject action (pre-existing): noted for PLAN-74.
- Image build 1 (802778b8, 14:36:57–15:03:01Z): 16 services, each 59–185 s (hr-core-web the longest), held by plan72-hold-*; waits for disk 14:52–15:00Z (see Stops).

- P5 reference check (read-only agent, 14:33–14:37Z after the network outage): routes, fields, personas, column types, enum values, seed facts, the saga's parties for a form-hired employee (all four acknowledge without a pay profile or directory entry), regimes, the six texts byte for byte, the alert regex, the stop/start helpers and the server helpers verified; fixed: the server check now leaves out an employee with an open separation record and reads agency 0001 only; 72d's resignation dated from today in Damascus; 72d's leaver transfer to BR1 (was HQ to HQ); a comment.

- P4: the whole unit suite 8322 passed, 1 failed (Pol049RulesInventoryTests: docs/policy-rules-inventory.csv lacked MovementConflictRules.cs — regenerated by scripts/policy-inventory.ps1, row «Movements.Workforce / محلي» like MovementWorkflowRules), 9 min 24 s.

- P4 (in progress): scripts/mov072-blocked-report.ps1 on the demo (read as hrm_backup, before the deploy, 2026-12-14T13:24Z): held 2 (transfer 1, loan 1); free now 1 (loan 5C2A1DEC); still in conflict 1 (transfer 13CA6A33 with TransferMeetsTemporary — an active secondment A3792CE4); temporary movements past their end not closed 10; two open transfers 0; index 0, constraints 0 (not deployed yet). Scope/ownership/skip/VPS-declaration guards green after one fix (a raw Skip.If replaced by AcceptanceGate.RequireData in the server check).

- P3.2: architecture 447/447 (interface text guard, org scope, internal routes), unit 380 (Mov072, Iam050, Fun003, interface/org-scope/write-policy/outbox guards); Mov072PanelScopeTests 3/3 (a branch manager sees a conflict in his scope named and linked, one outside named by kind + «خارج نطاقك» on the panel and in the refusal; «تغيّر الوضع منذ عرض الصفحة» when the posted digest differs).

- P3.1: wiring/policy/architecture guards 467 unit + 447 architecture green; Mov072EligibilityTests 33/33 (both policies admit svc-hr-movements alone, every status of D-72-3, the client's 11 failure modes refuse within the timeout, no cache); integration Mov072EligibilityRouteHttpTests + Iam051 (A18 added) 37/37 — signed JWTs through the services' own AddKeycloakJwtBearer (HR.Contracts' audience from its appsettings.json).

- P2: unit filters of P-10 362 → after the scanner fix all green (Mov072 88); bootstrap/migration guards 151 passed; integration (Testcontainers) Mov072|Fun003|Iam050|Iam052|Msg040|SoD|Data001 96 passed (2 min 38 s); Mov072ConflictPostgresTests 6/6 first run, and **with the lock removed (mutant) the cross-kind race and the two-employee tests fail** (the tests prove the lock); Mov072MigrationPostgresTests 2/2 (as a non-superuser owner under FORCE: refused without the bootstrap's btree_gist step, created after it, no row moved, down/up clean; two open transfers stop it).

- P1: unit filter (plan filters + Mov072) 233 passed; Mov072|Fun003 94 passed after formatting; solution build 0/0.

- P0: build 0/0 (4 min 35 s); unit filter 147 passed, 1 failed = the reproduction (red on purpose).

## Timing

- Image build 2 (afa32f49, the review's fixes): hr-movements-web 59 s (15:13–15:14Z); the migrator: two tries failed on mcr resets (15:14–15:28Z), then built on the local aspnet:10.0 base (RUNTIME_BASE_IMAGE, the same Ubuntu 24.04 as runtime-deps; apt still from the network) in 1,345 s (15:30–15:52Z). Disk after it: 3 GB (its build cache ~6 GB).

- Image build started 14:36:57Z (SOURCE_SHA 802778b8, 16 compose services incl. rabbitmq, then the migrator), helper in the scratchpad, log artifacts/plan72/build.log.

- Baseline readings: 12:11Z → 2026-12-14T12:25:37Z (demo SQL ~1 min; two read-only inventories 4 and 6 min in parallel).
- Build: 4 min 35 s.

## Stops

- 15:53–16:04Z: disk at 3 GB after the migrator; waited for the owner-approved prune window (cache unused 1 h) and ran exactly that command: 16.7 GB reclaimed (18 GB free).

- From 15:15Z: the migrator's base-image pull from mcr.microsoft.com crawled then stalled (connection reset at 15:21Z, 0 B after 250 s on the retry); the helper retries; nothing heavy runs meanwhile. (PLAN-71's hr-migrate:local had been removed for disk at 14:5xZ, so the stack waits for this build.)

- 14:52–15:0xZ: the image build waited for disk (11 GB < 12). Freed by: PLAN-71's replaced acceptance images and its unused hr-migrate:local removed by id; `dotnet clean` of this repository's bin/obj (6.3 GB → 3 GB back); then, **with the owner's answer «Prune repo build cache»** (asked through the app at ~15:00Z after the session's permission check declined it), `docker builder prune -af --filter until=1h` — all 104 entries were this repository's own by their descriptions; 5.08 GB reclaimed (16 GB free). AC power back at 14:52Z.

- 14:43Z: battery 37 % and falling about 1 %/min under the build (load 18); the owner told in one line. Disk 14 GB; build-cache pruning beyond replaced images was declined by the session's permission classifier (a prune of this repository's cache unused for 1 h, then by id) — not retried; if the build waits under 12 GB the owner is asked.

- 2026-12-14T14:36Z: **on battery** (AC offline, 53 %, discharging) when the image build started; noted to the owner in one line; the work goes on (PLAN-69: a battery power-off is possible — the next step below is kept exact).

- 2026-12-14 ~13:47Z → 14:32Z (about 45 min): this machine's network dropped (DNS EAI_AGAIN); the read-only reference-check agent died on it and the session stood still until the network came back. Resumed the agent at 14:33Z.

## Server changes and undo commands

- none (P0 read-only: SELECTs as the database superuser through docker exec, no write).

## Open issues

- AC-IAM-50a/50e leave two Approved transfers on one seeded employee (OFFSET 7): the new gate refuses the second → adapt (P-11).
- AcIam50VpsChecks picks a demo employee by offset across agencies: pick by the new definition (P-11).
- No executed transfer exists on the demo: AC-MOV-72's server check must say where it stops if none.

## Next step

P6: release/plan-72 from origin/main (4bae4d9f) with the feature branch merged `--no-ff` and reports/plan72-pr.md committed; the local CI steps in a fresh `git clone --local` of its head (`run-steps.sh --all --continue-on-error --skip "Verify Docker builds"`, compiler servers and node reuse off, `dotnet build-server shutdown` first, DOTNET_ROOT=$HOME/.dotnet), then `plan035-prepush.ps1 -Head release/plan-72` with the skipped steps named; push with the owner's token; `gh pr create`.
