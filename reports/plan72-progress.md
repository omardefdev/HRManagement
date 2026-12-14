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
| P4 report, AC-MOV-72, older tests, documents | next | |
| P5 local stack, review | pending | |
| P6 PR | pending | |
| P7 demo server | pending | |
| P8 merge, final report | pending | |

## Decisions (with reasons)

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
- P3.2: HR.Movements.Web/MovementConflictVisibility.cs, MovementDecisionUi (panel, AnswerAsync, digest), Views/Shared/_MovementDecisionPanel.cshtml, the five Details views (panel, reference, digest in opening forms), the five Details actions; test Mov072PanelScopeTests
- P3.1: SharedKernel/Employment/MovementEligibility.cs; ServiceIdentity (scope, audience, two policies) and ServiceAuthorizationExtensions; HR.Core EmployeeMovementEligibilityInternalController; HR.Contracts EmployeeSeparationInternalController + appsettings ApiAudience; HR.Movements EmployeeMovementEligibilityCheck (+ clients, registration), the P2 placeholder removed; wiring matrix, docker-compose.services.yml, k8s hr-movements patch, docs/SERVICE_WIRING_MATRIX.md; HrCoreEndpoint production default list; tests Mov072EligibilityTests, Mov072EligibilityRouteHttpTests, Iam051 A18, ProductionWiringMatrixTests allow-listed policies
- P2: HR.Movements.Infrastructure/Services/{MovementLedgerQuery,MovementConflictGuard,EmployeeMovementEligibility,MovementConflictGuardRegistration}.cs; migration 20261214123803_MOV072_OneOpenTransfer (index + 3 exclusion constraints); MovementsDbContext (filtered unique index); every opening/closing action of the five controllers and the two consumers through the guard; HR.Movements.Web/MovementDecisionUi.cs; deploy/bootstrap/ensure-extensions.sql + bootstrap.sh step 3 + docker/init-service-roles.sh + make-deploy-bundle.ps1; tests: Mov072TransitionArchitectureTests, Mov072ConflictPostgresTests, Mov072MigrationPostgresTests, Mov072GuardForTests (unit + integration), constructors in Iam050/Msg040Movements/SoD tests
- P1: HR.Movements.Domain/Services/MovementConflictRules.cs (new); MovementWorkflowRules.cs (old gate removed); MovementRegimeValidationService.IsCrossRegimeTransfer (one definition); MovementKind.Secondment display «انتداب» (was «إعارة»); the three old callers use the new rules until P2; Fun003MovementsJourneyTests rewritten

## Test results

- P3.2: architecture 447/447 (interface text guard, org scope, internal routes), unit 380 (Mov072, Iam050, Fun003, interface/org-scope/write-policy/outbox guards); Mov072PanelScopeTests 3/3 (a branch manager sees a conflict in his scope named and linked, one outside named by kind + «خارج نطاقك» on the panel and in the refusal; «تغيّر الوضع منذ عرض الصفحة» when the posted digest differs).

- P3.1: wiring/policy/architecture guards 467 unit + 447 architecture green; Mov072EligibilityTests 33/33 (both policies admit svc-hr-movements alone, every status of D-72-3, the client's 11 failure modes refuse within the timeout, no cache); integration Mov072EligibilityRouteHttpTests + Iam051 (A18 added) 37/37 — signed JWTs through the services' own AddKeycloakJwtBearer (HR.Contracts' audience from its appsettings.json).

- P2: unit filters of P-10 362 → after the scanner fix all green (Mov072 88); bootstrap/migration guards 151 passed; integration (Testcontainers) Mov072|Fun003|Iam050|Iam052|Msg040|SoD|Data001 96 passed (2 min 38 s); Mov072ConflictPostgresTests 6/6 first run, and **with the lock removed (mutant) the cross-kind race and the two-employee tests fail** (the tests prove the lock); Mov072MigrationPostgresTests 2/2 (as a non-superuser owner under FORCE: refused without the bootstrap's btree_gist step, created after it, no row moved, down/up clean; two open transfers stop it).

- P1: unit filter (plan filters + Mov072) 233 passed; Mov072|Fun003 94 passed after formatting; solution build 0/0.

- P0: build 0/0 (4 min 35 s); unit filter 147 passed, 1 failed = the reproduction (red on purpose).

## Timing

- Baseline readings: 12:11Z → 2026-12-14T12:25:37Z (demo SQL ~1 min; two read-only inventories 4 and 6 min in parallel).
- Build: 4 min 35 s.

## Stops

- none so far.

## Server changes and undo commands

- none (P0 read-only: SELECTs as the database superuser through docker exec, no write).

## Open issues

- AC-IAM-50a/50e leave two Approved transfers on one seeded employee (OFFSET 7): the new gate refuses the second → adapt (P-11).
- AcIam50VpsChecks picks a demo employee by offset across agencies: pick by the new definition (P-11).
- No executed transfer exists on the demo: AC-MOV-72's server check must say where it stops if none.

## Next step

P4: scripts/mov072-blocked-report.ps1; adapt Ac06, AcIam50 (50a/50e cancel or pick free employees), AcIam50VpsChecks, AcMsg40 promotions; AcMov72ConflictGateTests + AcMov72EligibilityOutageTests + AcMov72VpsChecks; ci-scope.json, ac-ownership.json; documents (FUN_003_*, gap study status lines, OPS doc draft); reference check by a read-only subagent before the first stack.
