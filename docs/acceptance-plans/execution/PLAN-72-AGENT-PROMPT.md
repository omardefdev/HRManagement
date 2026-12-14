# Task: PLAN-72 — A correct conflict gate for employee movements: consecutive movements, overlapping periods, the employee's status (MOV-A, the rest)

The deliverables:
- **An employee can be moved again.** A transfer that was executed is finished and blocks nothing; a conflict is an overlap of periods between open movements, not the existence of an earlier one.
- **One definition of an open movement and one table of what conflicts with what,** for all five kinds — transfer, secondment, loan, delegation and pending promotion — checked at every approval, execution and activation, and shown to the approver before he decides.
- **The employee's status comes from its owner:** a separated or suspended employee, or one with an open separation record, is not moved; and when the status cannot be read, the movement is refused.
- **No race:** two decisions on the same employee at the same moment cannot both pass — by a lock and a database constraint, not by a check in memory.
- **A report of the requests the old gate was holding,** for the people who own them. Nothing is re-executed automatically.
- **The demo server** runs it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks (P-15).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P8** in order. **There are no owner actions inside this plan**: every decision is taken (see «Decisions»).

**Why this plan exists** (G-MOV-03, and the «one open request» part of G-MOV-14, in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`; the card FUN-003):
- **An employee who was transferred once cannot be moved again.** `MovementWorkflowRules.HasConcurrentMovementConflict` counts any other transfer that is `Approved` **or `Executed`** as a conflict, with no dates, and the controllers pass it every movement of the employee that was not cancelled, from the beginning of time. An executed transfer cannot be cancelled, so there is no way out from the pages.
- **The gate looks at the wrong things.** It ignores periods (a secondment that ends in June blocks a transfer in July), it knows three of the five kinds (not delegation, not promotion), and it runs only at a transfer's execution, a secondment's activation and a loan's execution — never at an approval. A second transfer is approved and then cannot be executed.
- **Nobody asks whether the employee may be moved.** HR.Movements never reads the employee's status: a separated or suspended employee is transferred like anyone else, against `docs/FUN_003_EXCEPTION_PATHS.md`.
- **Nothing stops two decisions at once:** the gate reads lists, checks in memory and saves, with no lock and no constraint.
- **The tests already work around it:** AC-06 picks an employee who has no movement at all, because the acceptance seed gives some employees movements and main's run 48665817885 failed on the gate.
- **Wave 1 closed the other four items of MOV-A** (the approver's reach by PLAN-50, the service-regime pack by PLAN-37, the publishing of promotion and delegation by PLAN-40, explicit policies on every write by PLAN-51), and the study still shows them open. This plan records them and closes the gate.
- **PLAN-73 (the pay effect of a movement, once) and PLAN-74 (promotion) build on this:** both need to know which movement is open for an employee on a date.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..71 ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-71 is merged** (Preconditions).
- **Other tasks' work is theirs:** FIX-WF46J's PR #68, if still open; the owner's local branch `fix/candidate-notifications` (CANDIDATE-NOTIFY, postponed) and its files; the merged branches `fix/ac06-transfer-pick` and `fix/leave-scenario-dates-at-year-end`. Never touch them. If a session of any is running, `BLOCKED:`.
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one.

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the old gate reproduced by a test, the data's inventory, every place a movement changes its state, where each fact about an employee lives;
  - **the rules** (§1, P-4): the open movement and the conflict table, for five kinds;
  - **the guard, the check points and the constraint** (§1, §3, P-5): every channel that moves a state, under one lock;
  - **the employee's eligibility from its owners** (§2, P-6);
  - **the pages** (P-7): the conflict and the eligibility shown before the decision;
  - **the report of held requests** (§4, P-8);
  - **AC-MOV-72a..f** (P-9);
  - **what this plan changes for older tests and checks** (P-11), each with its meaning kept;
  - **the demo server** (P-12, P-13).
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **The plan file may be absent, and that does not stop you.** The wave-2A plans were given to the owner as a package and were not in the repository when PLAN-68..71 ran; the prompt served as the specification. The same holds here (P-1).
- **The old gate is reproduced by a test, not on a baseline stack** (P-3). A stack of `main`'s code costs hours of image builds on this machine and proves what one test proves: the test is written first, fails on the old rule for the right reason, and stays as a regression test.
- **The gate does not live in the controllers** (P-5). Today each controller reads, checks and saves. A lock that covers the check and the save needs one place, and so does every other channel that changes a movement's state (a workflow outcome's consumer, a saga, an intervention's resume): P0 lists them, and all of them pass through the guard.
- **The employee's eligibility has more than one owner** (P-6). HR.Core holds the status; an open separation record lives in HR.Contracts unless P0 finds HR.Core already knows it. Each fact is asked of its owner, and each failure refuses. The plan names HR.Core alone.
- **The scenario that stops HR.Core has its own class in the `isolated` group** (P-9), so no other class meets a stopped service.
- **The scenarios' dates are built from today,** not the plan's «30 June» and «1 July»: an execution needs its effective date reached, and a fixed calendar date is past in one month and future in another. Main's full run after PLAN-71 failed on exactly that, near the year's end.
- **A database constraint for the temporary kinds too, where PostgreSQL offers one** (P-5): the plan's unique index covers transfers; overlapping periods of secondment, loan and delegation are refused by the guard under the lock, and by an exclusion constraint if P0 finds the three tables allow one without a redesign. If not, the lock and the guard are the proof, and the report says so.
- **The backup before the deploy is the backup service's own run** (P-13).
- **No evidence is committed** (P-14), as in PLAN-69..71: the sixteen cards that wait for the owner's signature cite run 48211888199.
- **Local runs cover what this plan touches;** the full suite runs in CI (owner, 2026-11-06).
- **The work is pushed and merged by you** (P-15).

**Standing owner instruction on merges** (PLAN-38 to PLAN-71): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-15).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.**

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan72-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan72-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan72-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the baseline's readings;
  - the image builds (the migrator's apart) and the stack starts;
  - each acceptance run: this plan's classes, the classes that move employees before and after them, the outage class, the reruns; the measured time of the eligibility call;
  - the GHCR build, the deploy, the server checks, and every GitHub Actions run — the PR's and `main`'s.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validators' reports) under `artifacts/plan72/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan72/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
- **Keep every wait short: poll a background job with calls of about five minutes at most, never one call near the tool's limit.**
- **A wait that returns is not the end of anything: the very next action is another wait or check, in the same turn.** A turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:`.
- Run **one heavy job at a time**: never an image build beside a host test run or a browser check (P-2).
- Stop a process **by its id**, never by a pattern: PLAN-53's watch loop killed its own shell with a pattern that matched itself.
- **Keep the progress file's next step exact before every long wait.** PLAN-65's machine shut down for 5 h 31 min in the middle of its server checks, and the plan resumed from its record.

**Waiting — for CI and for your own work.**
- **Never end the turn to wait** for CI or for work you started (a review, a build, a stack, a long check). Wait for it in the turn.
- **For CI:** run `gh pr checks <n> --watch --interval 60` in the foreground with a time limit of about five minutes. When it returns because of the limit, run it again, until every check has finished. A call that returns at the limit is not a refusal: run it again.
  - **For a run that is not a PR's** (the GHCR build, `main`'s full run): `gh run watch <id> --exit-status` blocks until the run ends; give it the same limit of about five minutes and run it again, or poll `gh run view <id> --json status,conclusion`.
  - Do not lean on a background watch whose end may never wake you: PLAN-52 stood still 4 h 51 min after its run had finished.
- **Then act at once:**
  - every check green → merge (P-15), with no question to the owner;
  - a red check → read its log as soon as it fails, without waiting for the other checks; fix it on the release branch, push that branch only, and wait again the same way.
- **A stage that failed from the environment** is rerun with `gh run rerun <id> --job <id>` **the same day**: the images artifact the stages share expires.
- **Only if this app truly cannot keep you in the turn:**
  1. End the turn with `WAITING-CI:` (see below), and ask nothing.
  2. On the owner's next message, whatever it says, check **once** with `gh pr checks <n>`.
  3. Every check green → merge at once. A check still running → wait for it in that turn, as above.
  4. Record the path you took, with the times. Do not use GitHub's auto-merge.
- **A run that never starts:** if a run stays queued with no jobs for 15 minutes, look at GitHub's status page. Close and reopen the PR to start a new run on the same HEAD, as PLAN-50 did, and record it.
- **The app's controls:** if the owner turns on **Auto-fix** for the PR, its wake-ups are welcome, but they do not replace your waiting. Never use **Merge when ready**: it squashes, and you merge with `gh pr merge <n> --merge`. If the app's PR tools do not answer, read the checks with `gh`.
- **`WAITING-CI:`** ends the turn with a line that starts with `WAITING-CI:` and names the PR or run, the run id, its URL and the exact next step.
- Never merge on a guess.

**Blocking decisions.** When a "Stop" condition is hit:
1. Write `BLOCKED:` with the question and options.
2. Commit what is complete.
3. End the turn. **Do not guess.**

---

## Role

You are a senior engineer of HR systems for the public sector, where a movement is an administrative decision with a date and an employee holds one place at a time:
- **movements of staff:** transfer, secondment, loan, delegation and promotion; a decision's effective date and a temporary assignment's period; which of them may run together and which exclude each other; an employee who may not be moved;
- **rules as one table:** a single definition of an open movement, a conflict as a reasoned answer rather than a yes or no, messages that name the other movement;
- **concurrency on PostgreSQL:** a transaction-level advisory lock per employee, a partial unique index and an exclusion constraint as the last word, claims by row count, tests that run two decisions at once;
- **service boundaries:** a fact is asked of the service that owns it, through a service-only route with a named policy; a short timeout; a failure that refuses instead of guessing;
- **multi-tenant work under enforced row-level security:** application roles that own nothing, tests as the application role, a migration as the migrator;
- **messaging:** state changes and their events in one transaction through the outbox, in the order the consumers expect;
- **ASP.NET Core MVC behind a gateway:** policies per action, org scope on the source and the target unit, antiforgery, Arabic pages that follow the product's interface rules;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here), bash and SQL.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), and you operate the demo server through `ssh hrm-vps`, as PLAN-36..71 did.

**Where things stand** when this prompt was written (2026-12-14):
- **`main` is `4bae4d9f`:** PLAN-71 merged through PR #76 at 2026-12-14T02:44Z (`fe7b7400`); then PR #77 fixed two acceptance scenarios' leave dates near the year's end, after `main`'s full run 49200530363 failed on one of them.
  - **PLAN-71's merge note is the local branch `docs/plan-71-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan71-final-report.md` (§1, §4, §12–§16).
- **What the last plans left that this plan builds on:**
  - **PLAN-69, the roles and the scopes:** every acceptance stack runs the applications on their `*_app` roles under enforced row-level security (RLS), with `Database:Rls:ThrowOnMissingTenant=true`; a job runs inside `TenantScope.RunForEachAsync`; a consumer is bound to an agency or named as national; raw database access applies the agency through `TenantSession`;
  - **tests and scripts** read as `hrm_backup` and write as a database's migrator: indexed fixtures (`tests/acceptance/fixtures/`, `scripts/acceptance-apply-fixture.ps1`), and a class's own SQL arrangement with `FORCE` lifted inside one transaction;
  - **PLAN-71:** a hire now makes an annual leave balance by a message; `IEmployeeCreated` is at schema version 7 (`ServiceStartDate`); HR.Core has `GET api/internal/employees/in-service` (Active, OnLeave, Seconded, Suspended); an approval that counts across rows takes a transaction-level advisory lock (`Lva071ConcurrentLimitTests`); the shared screen client of the acceptance project waits and resends on the gateway's 429 (a user's 600 requests a minute);
  - **PLAN-70, the backup:** `docker exec hrm-backup backup-now` on the demo, then `docker exec hrm-backup /opt/hrm-backup/verify-backup-catalog.sh`;
  - **PLAN-68, the server checks:** every check that writes carries `[VpsWrites]`; `scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>` before a deploy and `-Compare` after.
- **The demo server runs PLAN-71's tag `6f903e8c6d54`** (previous `0367e4ba8ada`): your rollback target, on GHCR. PR #77 changed acceptance tests only.
  - **22 containers,** 18 release images; its last deploy took 627 s; the smoke 51 passed, 0 failed, 2 warnings (the off-site copy, D-OPS-5).
  - **Its database posture is `demo`** (D-69-4, the owner's). Not this plan's; work in the posture you find.
  - **Its server checks: 126** (six compare the picture with the state before the deploy and hold only right after it). In PLAN-71's pass: 117 passed, two more on a rerun alone, five were skipped (AC-IAM-50's second step, AC-UX-67's destructive form, AC-WF-43 and AC-WF-44 for no vacant funded position, AC-OPS-70's off-site part), and two are known failures (AC-OPS-69's roles and readiness, D-69-4).
  - **AC-OPS-39f recreates every service;** twice it met RabbitMQ's health flap and left the gateway «Created» for about ten minutes. After it, check that every container is running, and start what is not.
  - **The server checks need the demo's host names set** (four were refused at TLS without them), and `VPS_TARGET_IP`.
  - **Its movements:** the demo seed and the server checks of PLAN-50..64 left transfers, secondments and loans there; P0 counts them.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
- **Dated, and not this plan's:** CI turns red on 2027-01-21 (the items due on 2027-01-28) and stays red from 2027-01-24. The owner has both files. You renew nothing and move no date.
- **The sixteen cards** wait for the owner's signature, each pointing to run 48211888199. Never touch their lines.
- **PLAN-71 took about 44 h from its start (2026-12-12T06:24:16Z) to its merge, about 27 h of it stops:**
  - the PR's run 72 min; the GHCR build 10 min 33 s; the server checks about 4 h 42 min; the local CI steps 62–69 min a run;
  - the 16 service images 75–458 s each on a warm cache, the migrator 1,654 s; stacks ready in 930–970 s; Testcontainers 20 min 49 s;
  - **its stops:** this machine's network went down four times (DNS; image builds and base pulls failed), once for a night with a shutdown; another project's builds filled the disk twice, and its cleanup removed every unused Docker image — the 14 images built so far and the .NET base images;
  - under load, this machine's .NET runtime crashed the unit test host three times (segfaults in `libcoreclr.so`): no assertion had failed; the run was repeated.
- **The owner's machine** (PLAN-53..71 progress files):
  - Linux, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last plans. Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images (16 services in about 23 min); **the migrator image through `docker compose build`** (about 20 min; retry it on NuGet connection resets; no buildx here);
  - a prod-like stack starts in 13.5–17 min; the Testcontainers step takes about 17.5 min;
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale**, and a host-side build's MSBuild nodes attach to the clone's builds: run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, run `dotnet build-server shutdown` before them and after such a failure, and stop a leftover node by its PID;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`. The browser checks launch Chromium without QUIC, probe page by page, and never run beside a build. **Never confuse the owner's containers with the acceptance stack's;**
  - **its memory:** with a prod-like stack up, about 3 GB are left;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); use the Chromium in `~/.cache/ms-playwright`;
  - **power:** read `/sys/class/power_supply/*/online` at P0 and before every long job; on battery, say so in the progress file and in one line to the owner, and go on;
  - **another project builds on this machine:** it can fill the disk or raise the load within two hours, and its cleanup prunes unused images. Read the disk and the load before every heavy step, wait for the load to fall, never clean that project's files — and **keep each image you build held by a stopped container of your own** until the stack has used it, as PLAN-71 did;
  - **the network can go down for hours:** a build that fails on a pull or a restore is retried when `getent hosts mcr.microsoft.com` answers again, each failure recorded with its time; nothing is «fixed» by changing DNS or Docker settings;
  - **`gh` here has two accounts.** The active one may be `omar2def`, which cannot push; the plans before pushed with the owner account's token per command, and left the active account as it was. Do the same; never print a token, never commit the helper.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`; a PR's run has more than thirty checks with the stages;
  - **the stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`, each with two limits (the job's, and `stage_timeout` for the step «Run the stage»; QA-066's rule): `lab-main`, `lab-rest`, `prodlike`, `prodlike-identity`, `prodlike-cycle`, `prodlike-settlement`, `prodlike-v1`, `prodlike-policy`, `prodlike-restore`, `leastpriv`, `prodlike-final` and `meta`. Each job starts its own stack, and the acceptance project runs one class at a time, in an order that changes from run to run. The `isolated` group runs each of its classes alone;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it;
  - **the E2E stack is the developer stack** (administrator connections, migrations at start, the developer seed).
- **The code today** (read on `4bae4d9f`; `HR.Movements` is under `src/Services/HRMovements/`, and has no Application project: the logic is in the controllers, the Domain and the Infrastructure):
  - **The five kinds** (`HR.Movements.Domain/Entities/`):
    - `TransferRequest`: `EmployeeId`, `FromOrgUnitId`, `ToOrgUnitId`, `EffectiveDate`, `Status` (the shared `ApprovalStatus`: pending, approved, rejected, executed and the others), `IsCancelled`, `SourceLegalRegimeId`, `TargetLegalRegimeId`, `ConflictNotes`;
    - `SecondmentRequest`, `LoanAssignmentRequest`, `DelegationRequest`: `EmployeeId`, `StartDate`, `EndDate`, a status of `Pending`, `Approved`, `Active`, `Closed`, and `IsCancelled`;
    - `PromotionRequest`: `EmployeeId`, `SourceLegalRegimeId`, grades and steps, `EffectiveDate`, a status of `Pending`, `Approved`, `Executed`, `Cancelled`, and `IsCancelled`.
  - **The gate** (`HR.Movements.Domain/Services/MovementWorkflowRules.cs`): `HasConcurrentMovementConflict` as described above; `CanCancelTransfer` refuses an executed transfer; `IsEffectiveDateReached` compares with the UTC date.
  - **Its three callers:** `TransferRequestsController.Execute`, `SecondmentRequestsController.Activate` and `LoanAssignmentRequestsController.Execute` (the last two in `MovementsExtendedControllers.cs`), each loading every non-cancelled transfer, secondment and loan of the employee, and answering «يوجد حركة متزامنة نشطة لنفس الموظف (نقل/انتداب/إعارة)».
  - **The transitions** (the same two files): a transfer's `Approve`, `Reject`, `Execute`, `Cancel`; a secondment's `Approve`, `Activate`, `Close`, `Cancel`; a loan's `Approve`, `Execute`, `Close`, `Cancel`; a promotion's `Approve`, `Execute`; a delegation's `Approve`, `Execute`, `Close`. They save in several steps, with a claim by `ExecuteUpdate` in places and no explicit transaction around a check and its save. The Infrastructure also holds `Consumers`, `Sagas` and `Messaging`.
  - **What HR.Movements asks HR.Core today:** the active regime (`IHrCoreActiveRegimeClient`) and approval delegations (`HrCoreApprovalDelegationClient`) — nothing about the employee's status.
  - **HR.Core's side:** `Employee.CurrentStatus` (`Active`, `Suspended`, `Terminated`, `Retired`, `OnLeave`, `Seconded`, `Resigned`, `Deceased`, `Merged`) and `LastSeparationRecordId`; `EmployeeLifecycleInternalController` (`GET api/internal/employees/{employeeId}/lifecycle-flags`, policy `HrCoreLifecycleS2S`: the clients of HR.Contracts and HR.Movements) and `EmployeeServiceRecordInternalController` (policy `HrCoreServiceRecordS2S`: HR.Contracts and Payroll). A service policy names its callers by client id and scope in `ServiceAuthorizationExtensions.cs`; the scope `hr-core.lookup` is one HR.Movements' service account already holds.
  - **A separation record** (`SeparationRecord`, PLAN-60) lives in HR.Contracts.
  - **The seeds:** `DemoMovementsSeeder` gives some employees movements — in the demo profile and in the acceptance seed.
  - **The tests:** `Fun003MovementsJourneyTests` (it asserts the old gate), `Syr008MovementRegimeTests`, the `Iam050…` tests, `Fun003MovementsSagaIntegrationTests`, `Msg040MovementsPublishOrderTests`; in acceptance `Ac06TransferAccessTests` (it avoids every employee with a pending, approved or executed transfer, or an approved or active secondment or loan), `AcIam50ApproverReachDelegationTests`, `AcMsg40AtomicPublishingTests`, `AcInt37ProductionWiringTests`; on the server `AcIam50VpsChecks.cs`.
  - **The personas** (`testdata/acceptance/personas.json`): `acc-a-movements` (records and executes), `acc-a-management-approver` and `acc-a-management-approver-2` (approve), `acc-br1-mgr`; a leaver with an open separation comes from `AcceptanceLeaverFixture`.
- **Lessons for every plan:**
  - **A superuser, and a table's owner without `FORCE`, skip every policy.** Every integration test of this plan connects as `hr_movements_app` on a database the migrator migrated.
  - **A lock belongs to a transaction on one connection:** `pg_advisory_xact_lock` is taken inside the transaction that checks and saves, through the context's own connection and its execution strategy; a lock taken on another connection protects nothing.
  - **A unique or exclusion constraint added to a table with data fails the migration if a row breaks it:** count first (P-3), on the lab's seed and on the demo.
  - **State and event together** (PLAN-40): a state change and its message go through the outbox in one transaction, in the order `OutboxPublishOrderingArchitectureTests` and `Msg040MovementsPublishOrderTests` keep.
  - **vstest can print a summary above «Test Run Aborted».** A run counts only with its end line. Read a failing log whole, not its tail. A test host that crashes under this machine's load is rerun; it is not a result.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in the acceptance overlays.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work: a class that leaves an employee with an open movement makes that employee unusable for another class's transfer — every class of this plan moves employees it hired itself.
  - **The clock:** a test never assumes the month it runs in. Build every date from the system's today (the product compares with the UTC date); near the year's end a «today + N days» crosses into the next year.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57);
    - **read a state only after the event that makes it,** within a window: a transfer's execution finishes through a saga;
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`);
    - **every value in `db-checks` comes from a query,** no tautology, no SQL write in a scenario script, a write only through an indexed fixture or the class's migrator arrangement.
  - **The pages follow PLAN-67's rules** (`InterfaceTextGuardTests` and its ratchets): Arabic texts, the shared layout and components, no raw enum name on a page.
  - **CI builds Release, where a nullable warning is an error:** run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure, set both limits, and look again after the PR's first runs.
  - **A new rule may belong in an inventory:** PLAN-71's first CI run failed because the policy rules' inventory did not list its new rule. Run the unit suite whole before the push; its tests scan every source file.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation`;
    - a log line that writes a value built from the request is `cs/log-forging`;
    - SQL built from text fails the injection rules: the lock's key is a parameter;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch,** in git mode. Never write a literal that looks like a key; never rewrite history after a push.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline:** unroll the items before counting.
  - **A read-only subagent cannot write files:** it returns its findings, and you write them.
  - **The machine** (P-2): the disk (remove the fresh clone of the local CI steps as soon as they end); its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag.
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`).
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD.
  - **The commit scope carries the plan's number** (`mov072`): `scripts/plan-timing.ps1` finds a plan by it.
  - **After the merge, `main`'s full run is yours to see green:** PLAN-71's failed on a date-sensitive scenario of an older class, and a small fix PR followed.
  - **The server:**
    - **the GHCR path:** images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **a fix found on the server costs a build and a deploy** (about 25 minutes): prove on the local stack what the server will do, with data shaped like the demo's;
    - **keep ssh connections few:** never poll in a tight ssh loop;
    - **run the server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`;**
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated:** run the same deploy again at once. After any recreate, check that every container is running;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan72/vps/`;
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token, as the server checks do;
    - **a new server check that writes declares it with `[VpsWrites]`;**
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce`.
  - **Before the push, and before any fix pushed to the release branch:** run the unit suite and the format check; compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack; run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. Keep each document's encoding, line endings and tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year.
  - «Agency» in this prompt is the code's tenant (`TenantId`). The pages' Arabic names for the five kinds are the views' own: read them in P0 and use them, in messages too.
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-72-mov-movement-conflict-gate.md` — the plan, **if it is there** (P-1). Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report. If it is absent, this prompt is the specification.
   - G-MOV-01, G-MOV-02, G-MOV-03, G-MOV-05, G-MOV-10 and G-MOV-14 in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`.
2. **These reports:**
   - `reports/plan71-final-report.md` and its merge note;
   - `reports/plan50-final-report.md` (the approver's reach and delegation, AC-IAM-50), `reports/plan51-final-report.md` (explicit policies on every write), `reports/plan37-final-report.md` (the service-regime pack), `reports/plan40-final-report.md` (publishing in one transaction, AC-MSG-40a);
   - `reports/plan60-final-report.md` (the separation's gate and its open record), `reports/plan64-final-report.md` (HR.Core's service record route), `reports/plan42-final-report.md` (service callers and their policies);
   - `reports/plan69-final-report.md` (§10 the stacks, §11 the guards), `reports/plan67-final-report.md` (the pages' rules), `reports/plan68-final-report.md` (§8 the fixtures, §12 the server checks).
3. **These documents:**
   - `docs/FUN_003_EXCEPTION_PATHS.md`, `docs/FUN_003_JOURNEY_MATRIX.md`, `docs/FUN_003_VERIFICATION.md`, `docs/ADR-FUN-003-movements-journey-closure.md`;
   - `docs/OPS_VPS_SINGLE_HOST.md` (the deploy, the backup service, what each plan left on the server);
   - `deploy/wiring/service-wiring.json`, `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`, `tests/acceptance/fixtures/README.md`;
   - the rows D-QA-20 and D-72-1..4 (if present) of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, FIX-WF46J's or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-71-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-71: the merges of PR #76 and PR #77 are in `git log origin/main --merges --oneline -6`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the generated env files of the acceptance stacks, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included;
   - **the wave-2A package, if the owner unpacked it without committing:** the plan files `docs/acceptance-plans/PLAN-68-…` to `PLAN-83-…`, `docs/gap-study-verification/WAVE2A_REVIEW.md`, and edits to `docs/PROGRAM_COMPLETION_ROADMAP.md` and `docs/OWNER_DECISIONS_REGISTER.md` (P-1).

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only readings at the start of P7, and go on with the local phases.
5. **A GitHub account with push rights** to `omardefdev/HRManagement` and the `repo` and `workflow` scopes is signed in with `gh` (it need not be the active one; see the machine's notes). P7 starts `deploy.yml`.

## Decisions — already taken (no owner questions)

The plan's defaults stand (its table «قرارات مطلوبة قبل التنفيذ»): the owner runs this prompt with them. If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-72-1, an open movement:**
  - a transfer that is approved and not executed;
  - a secondment, a loan or a delegation that is approved or active, and whose period has not ended;
  - a promotion that is pending: submitted or approved, and not executed.

  An executed transfer is a finished movement: it conflicts with nothing. A cancelled, rejected or closed movement is not open.
- **D-72-2, what conflicts with what:**
  - two open transfers always conflict;
  - two temporary movements (secondment, loan, delegation) conflict when their periods overlap;
  - a transfer and a temporary movement conflict when the transfer's effective date falls inside the temporary one's period, and for as long as the transfer is open after it;
  - a pending promotion does not stop a temporary movement; it stops a transfer between two different service regimes, and such an open transfer stops the promotion.
- **D-72-3, the statuses that stop a movement:** separated in any way (terminated, retired, resigned, deceased, merged into another record), suspended, and an open separation record (PLAN-60). A leave does not stop a transfer: the approver sees it as a notice.
- **D-72-4, when the status cannot be read:** the movement is refused with «تعذّر التحقق من حالة الموظف», and nothing is executed.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`. This plan commits none (P-14).

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-72-mov-conflict-gate` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits, in this order:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-71-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #76, PR #77, their runs, their merge commits, `main`'s runs after them), and say so;<br>&nbsp;&nbsp;– **the plan file, wherever it is:** on `origin/main` → nothing to do; on a branch (local or remote, or an open PR's head) → merge that branch into yours (documents only; never merge or close the owner's PR itself); uncommitted in the tree → commit exactly the package's files (Preconditions 3) as `docs(wave2a): the wave-2A plans, their review, the roadmap and the decisions register`; **nowhere → go on: this prompt is the specification,** and the final report says so in its first lines. Do not write `BLOCKED:` for it;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first;<br>&nbsp;&nbsp;– then delete `docs/plan-71-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Every commit's scope is `mov072`** (Lessons).<br>• **Never commit another task's prompt or progress file.**<br>• **One plan at a time:** no locks and no second clone (the fresh clone of the local CI steps is a tool, removed as soon as its run ends). |
| P-2 | **The machine (Linux): awake, the power, the network, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan72 --why="PLAN-72" sleep infinity`, detached. Record its PID in `artifacts/plan72/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• **The power, the network and the other project's builds:** as the machine's notes say.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images, its holding containers and this repository's build cache (by id). Never prune, stop or remove another project's images, containers, volumes or build folders, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build, every stack start and the deploy. Build an image only with at least 12 GB free; below that, prune this repository's build cache and remove this plan's unused images first. If 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it; read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; a start lost to the other project's load or to the network does not count against the three, and is recorded with its cause. No unit or solution build while a stack is up.<br>• **The images:** this plan changes HR.Movements, HR.Core (a service route), perhaps HR.Contracts (a service route), and `HRManagement.ServiceDefaults` (a service policy, a client) — which every service carries. **Plan for one full build** when P1–P4 are in, and after the review rebuild only the images a fix reaches. One service at a time from the local base images (check they are there first); the migrator through `docker compose build`, detached. Never commit a helper.<br>• **After an image build,** check that every image the stack runs was built from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why; the clone removed at once. |
| P-3 | **The baseline (plan 0.2–0.4, and what this prompt adds),** into `reports/plan72-baseline.md`.<br>• **0.2:** the build, and the plan's filters (`Fun003\|MovementWorkflowRules\|TransferWorkflowRules\|Iam050\|Syr008\|Msg040Movements`).<br>• **0.3, the old gate reproduced by a test:** a transfer executed for an employee, then a second one approved for him → the old rule answers «conflict». Written first, red against the old rule for that reason, kept as the first case of the new rules' table.<br>• **0.4, the data, read-only,** on the demo server and in the acceptance seed (`DemoMovementsSeeder`, read in code; counted on the first stack):<br>&nbsp;&nbsp;– employees with more than one movement that is not cancelled, by kind and state;<br>&nbsp;&nbsp;– requests the old gate holds today: an approved transfer, an approved secondment or an approved loan whose employee has another movement the old rule counts;<br>&nbsp;&nbsp;– **rows the new constraints would refuse:** an employee with two transfers approved and not executed; temporary movements of one employee, approved or active, whose periods overlap;<br>&nbsp;&nbsp;– active temporary movements whose end date has passed and that nobody closed.<br>• **Every place a movement's state changes:** each controller action, each consumer (a workflow outcome among them), each saga state, an intervention's resume, a seeder, a job — with what it checks today, and whether a check and its save share a transaction.<br>• **The five kinds' Arabic names** on the pages, and the status texts.<br>• **Where each fact about an employee lives, and who may read it:** the status and its history in HR.Core; what `lifecycle-flags` returns and who calls it; whether HR.Core knows an open separation record or only HR.Contracts does; a running leave (HR.Core's `OnLeave`, HR.Contracts' approved requests); which service routes HR.Movements' client may call, and whether HR.Movements has any route to HR.Contracts today (`deploy/wiring/service-wiring.json`).<br>• **Whether an exclusion constraint fits** the three temporary tables (a period from two date columns, the extension it needs, what the application role and the migrator may create), for P-5.<br>• **Who moves employees in the tests:** every acceptance, integration and E2E class and server check that creates a movement, with the employee it uses (seeded or its own) — the list P-11 works through.<br>• **The last nightly run on `main`,** and `main`'s runs after PR #77. |
| P-4 | **The rules: one definition, one table (§1, D-72-1, D-72-2).**<br>• **`MovementConflictRules`** (`HR.Movements.Domain/Services/MovementConflictRules.cs`, pure):<br>&nbsp;&nbsp;– **`OpenMovement`:** the kind, the id, the request's number or reference as the pages show it, the state, the period — its first day, and the day after its last (so a period that ends on a day and one that starts the next day do not overlap); a transfer's period starts at its effective date and has no end while it is open; a promotion's is its effective date onward while pending; the two regimes of a transfer, and a promotion's;<br>&nbsp;&nbsp;– **`IsOpen`:** one function, D-72-1, on a date;<br>&nbsp;&nbsp;– **`FindConflicts(candidate, others, onDate)`:** a list — each item the other movement, the rule that made it a conflict, and a message in Arabic that names the other movement's kind and reference. Empty means no conflict. It never returns a bare yes or no.<br>• **`Mov072ConflictRulesTests`:** the whole table — every pair of the five kinds, in both orders; periods that touch, overlap, contain and follow; every state; the cancelled and the closed; an active temporary movement past its end date; a transfer executed (never a conflict); the same-regime and the cross-regime transfer against a pending promotion; and P-3's first case.<br>• **`HasConcurrentMovementConflict` is removed,** with its test rewritten to the new rule's meaning. No second gate stays beside the new one.<br>• **The rules are settings only where the plan's risk asks for it:** the table is code with tests; what may be switched is whether a pending promotion stops a cross-regime transfer (`Movements:Conflicts:PromotionBlocksCrossRegimeTransfer`, true). Nothing else is configurable. |
| P-5 | **The guard, the check points and the constraint (§1, §3).**<br>• **`IMovementLedgerQuery`** (`HR.Movements.Infrastructure/Services/`): the employee's open movements of the five kinds, read in the database by state and date — never the whole history into memory — as `OpenMovement`s.<br>• **`MovementConflictGuard`** (the same folder): one entry for every change of a movement's state that can open, activate or execute it. Inside one transaction, through the context's execution strategy:<br>&nbsp;&nbsp;1. `pg_advisory_xact_lock` on a key made of the agency and the employee (a parameter);<br>&nbsp;&nbsp;2. the request re-read, and its state claimed by row count as the action does today;<br>&nbsp;&nbsp;3. the employee's eligibility (P-6);<br>&nbsp;&nbsp;4. the open movements read, and `FindConflicts`;<br>&nbsp;&nbsp;5. the caller's own change, its checklist and history lines, and its messages through the outbox, in today's order;<br>&nbsp;&nbsp;6. the commit. A refusal rolls everything back and returns its reasons.<br>• **The check points:** a transfer's approval and execution; a secondment's approval and activation; a loan's approval and execution; a delegation's approval and execution; a promotion's approval and execution — and every other channel P-3 found that makes the same change. A cancellation, a rejection and a close take the lock and skip the conflict check.<br>• **`Mov072TransitionArchitectureTests`:** every site in HR.Movements that sets one of the five kinds to an approved, active or executed state is inside the guard; a planted one outside fails by file and line.<br>• **The constraints** (migration `MOV072_OneOpenTransfer`, in `hr_movements_db`):<br>&nbsp;&nbsp;– a partial unique index: at most one transfer per agency and employee that is approved, not executed and not cancelled;<br>&nbsp;&nbsp;– for the three temporary kinds, an exclusion constraint per table on the employee and the period for the approved and active rows that are not cancelled, **if P-3 found it fits**; an overlap between two different kinds has no table to hold a constraint, so the lock and the guard are its proof;<br>&nbsp;&nbsp;– a violation that reaches the database anyway is answered with the conflict's message, not a 500.<br>• **Rows that break a constraint:** in the seed → the seeder is corrected, so the seeded data obey the rule; on the demo → see «Stop».<br>• **`Mov072ConflictPostgresTests`** (as `hr_movements_app`): two approvals of conflicting transfers for one employee at once → exactly one passes, the other gets the conflict's message; the same for two overlapping temporary movements, and for a transfer against a secondment; the index and the constraint refuse a row written past the guard; a refusal leaves no state, no history line and no outbox row; two employees do not wait for each other. |
| P-6 | **The employee's eligibility, from its owners (§2, D-72-3, D-72-4).**<br>• **HR.Core's route:** `GET api/internal/employees/{employeeId}/movement-eligibility` — the status today, whether it stops a movement and why, and a running leave as a notice. Its own service policy (`ServicePolicies.HrCoreMovementEligibilityS2S`): a service account with the scope HR.Movements already holds, and HR.Movements' client id **alone**. `[OrgScopeNotApplicable]` with its reason, as the other internal routes say it. No realm change is expected; if one is needed, it is made in the realm's code and arrives through the deploy's reconcile.<br>• **An open separation record:** asked of whoever P-3 found holds it. If HR.Core knows it, the same route answers. If only HR.Contracts does, HR.Contracts gains one service route for HR.Movements alone (its own policy), and the wiring files and `ProductionWiringMatrixTests` and `scripts/int037-wiring-check.ps1` follow.<br>• **`HrCoreMovementEligibilityClient`** (`HR.Movements.Infrastructure/Services/` or beside the other clients): the service client the other calls use, a short timeout (`Movements:Eligibility:TimeoutSeconds`, 5), no cache — the status is read at every approval, execution and activation. Any failure — a timeout, a refusal, an error, an answer it cannot read — is «تعذّر التحقق من حالة الموظف», and the movement is refused.<br>• **The answers:** «الموظف منتهية خدمته», «الموظف موقوف عن العمل», «للموظف قيد إنهاء خدمة مفتوح» — each as a reason of the guard's refusal. A leave: allowed, with a notice on the page.<br>• **The call is made before the lock's work that writes, inside the guard's sequence** (P-5): its time is measured and recorded (one small request per decision).<br>• **Tests:** the route's policy (HR.Movements passes; every other service client and every user is refused); each status; the client's failures (`Mov072EligibilityClientTests`); an HTTP integration test of the route as a real service token. |
| P-7 | **The pages.**<br>• **A movement's details page,** for each of the five kinds: before the buttons, a panel that says what the decision would meet — each conflict with the other movement's kind, reference and a link to it; the eligibility's reason; a leave's notice. It is read without the lock and may be stale: the decision checks again, and says so if the answer changed.<br>• **The refusal:** the action's error names every reason, in Arabic, the same texts as the panel.<br>• **The old text «يوجد حركة متزامنة نشطة لنفس الموظف» goes.**<br>• **Scope:** a link to another movement shows only what the caller may see; a movement outside his scope is named by its kind and «خارج نطاقك», without its details.<br>• **PLAN-67's rules** hold for every new text and component. |
| P-8 | **The report of held requests (§4).**<br>• **`scripts/mov072-blocked-report.ps1`** (read-only; ASCII; `-Target hrm-vps` over SSH or a local stack; reads as the role that cannot write): the requests the old gate was holding (P-3's second list), each with its kind, reference, employee id, state, and what the new rules say of it — free to proceed, or still in conflict and with what.<br>• **It changes nothing and re-executes nothing.** Its output goes under `artifacts/`, and its counts into the report and the final reply, for the people who own those requests. |
| P-9 | **AC-MOV-72a..f** (the plan's scenarios), on the production-like stack on the roles. The class is `AcMov72ConflictGateTests` (`[RequiredAcceptance]`, `[Trait("Plan","72")]`), in `prodLike[]` as `required: true`, in the group whose stack it needs, its time added to that stage's limits; the evidence folder is `AC-MOV-72`; its rows in `ac-ownership.json`. **It hires its own employees** through the product, and every date is built from today.<br>• **a:** two transfers of one employee, one after the other, each approved and executed; then a secondment after them, approved and activated — all complete.<br>• **b:** a secondment approved for a period that ends on a day D, and a transfer effective on D + 1 → approved. **Negative:** a transfer effective inside the secondment's period → refused at the approval, and the message names the secondment and its reference.<br>• **c, negative:** a first transfer approved and not executed; a second one for the same employee → refused **at its approval**, not only at an execution.<br>• **d, negative:** an employee whose service ended → refused with its reason; an employee with an open separation record (the leaver fixture) → refused with its reason. **And in `AcMov72EligibilityOutageTests`** (the `isolated` group, alone on its stack's turn): HR.Core stopped → an approval is refused with «تعذّر التحقق من حالة الموظف», nothing is saved, and in a `finally` HR.Core is started and waited for until ready.<br>• **e:** a pending promotion and a secondment → both approved. **Negative:** a pending promotion and a transfer between two different regimes → refused with its reason.<br>• **f:** two approvals at once of conflicting transfers for one employee (two approvers, `acc-a-management-approver` and `acc-a-management-approver-2`) → one passes, the other gets the conflict's message; the database holds one open transfer.<br>• **In the evidence:** each refusal's text as the page showed it, and the rows by query.<br>• **The server's part** (`AcMov72VpsChecks.cs`): read-only — the index is there; no employee has two open transfers; the report of held requests runs and its counts are recorded; and one check that writes, declared with `[VpsWrites]`: for an employee of the demo who has an executed transfer, a new transfer request is recorded, its page shows no conflict from the old one, and the request is cancelled. If the demo lets it be approved without data it lacks, it is approved before the cancellation; if not, the check says where it stopped and why. |
| P-10 | **Local testing** (the owner's rule of 2026-11-06: what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `Mov072\|MovementConflictRules\|Fun003\|Iam050\|Syr008\|Msg040\|OutboxPublishOrdering\|InterfaceTextGuard\|WriteActionsHaveExplicitPolicy\|OrgScopeCoverage\|GatewayApproverReach\|ProductionWiringMatrix` on the unit project, then the unit suite whole; the architecture project; `Mov072\|Fun003\|Iam050\|Iam052\|Msg040` on the integration project with `RUN_TESTCONTAINERS=true`, as `hr_movements_app`.<br>• **A fresh production-like stack** (`RUN_ACCEPTANCE=true`, `ACCEPTANCE_REQUIRE_ALL=true`):<br>&nbsp;&nbsp;– `journey` first, then `AcMov72ConflictGateTests`;<br>&nbsp;&nbsp;– every class P-3 found that moves an employee — `Ac06TransferAccessTests` (twice on its stack, as its stage runs it), `AcIam50ApproverReachDelegationTests`, `AcMsg40AtomicPublishingTests`, `AcInt37ProductionWiringTests`, the workflow classes that approve a movement, the separation classes that meet a moved employee — each before and after `AcMov72ConflictGateTests` where they share a stack;<br>&nbsp;&nbsp;– `AcMov72EligibilityOutageTests` alone, last, and after it every service ready again;<br>&nbsp;&nbsp;– on the stack, at the end: the seeded counts of `scripts/acceptance-verify.ps1`; no employee with two open transfers; the missing-agency counter has no sample; the report of held requests runs.<br>• **The migration on demo-shaped data:** a database with movements like the demo's (the older schema, by SQL), migrated as the migrator — the index and the constraint created, or the count that stops them known before the server.<br>• **E2E:** in CI only. Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-11 | **What this plan changes for older tests and checks** (each adapted with its meaning kept).<br>• **`Fun003MovementsJourneyTests`:** its assertion of the old gate becomes the new rule's — an executed transfer does not conflict, an open one does.<br>• **`Ac06TransferAccessTests`:** it no longer needs an employee without any movement. Keep what its meaning needs — an employee free of **open** movements, by the new definition — and say in its comment what changed; its pick must not hide a conflict the new gate would raise.<br>• **Tests and fixtures that approve or execute a movement for a seeded employee** (P-3's list): each now meets the eligibility call and the conflict check. One that fails has found either a seeded employee who is truly not movable (pick or make another, by the rule) or a defect (fix the product).<br>• **Tests that stub or skip HR.Core for HR.Movements** (integration tests of the controllers and sagas): they get the eligibility through the client's interface, never by a switch that turns the check off in the product.<br>• **The acceptance seed** (`DemoMovementsSeeder`): its movements obey the new constraints; `scripts/acceptance-verify.ps1` follows if a count moves.<br>• **`AcIam50VpsChecks.cs` and the other server checks that create a movement:** they pass the new gate, or their employee is chosen by the new definition; their declarations of what they write stay true.<br>• **`AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests, `ProductionWiringMatrixTests`, the policy and scope guards:** follow the new classes, routes, policies and limits. |
| P-12 | **The demo server's facts.**<br>• **This release changes there:** one migration in `hr_movements_db` (the index, and the constraint if it fits) with no data step; HR.Movements', HR.Core's and perhaps HR.Contracts' images with the gate and the routes. No row of the demo's data is changed by the release.<br>• **Before the deploy, from P0's numbers:** the rows that would break a constraint are zero (or the plan stopped); the report of held requests gives the requests that the new rules free and those still in conflict — written down, and compared with the same report after the deploy.<br>• **The picture** (`-Baseline -DeployTag <tag>` before the deploy): `__EFMigrationsHistory` of `hr_movements_db` moves by this plan's migration; nothing else moves by the release itself. `-Compare` after the checks says what moved, declared or not.<br>• **This plan's checks are read-only but one,** which records a transfer request and cancels it (P-9). |
| P-13 | **The demo server's deploy** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** the release branch is pushed (P6), and the running tag is on `origin/main` (`git branch -r --contains 6f903e8c6d54`).<br>• **Backup first, by the backup service:** `docker exec hrm-backup backup-now`, then the catalog's last line (`ok`, a `verified` snapshot — note its id) and `verify-backup-catalog.sh`. No manual dump.<br>• **The disk:** at least 15 GB free before the pull; below that, remove unused images of release tags older than the running one — never the running tag's or the previous one's, never Seq's volume, never a backup.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-72 -f action=build`, find its run, and wait in short polls (about 11–15 minutes). 18 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile`. Then every container running, the readiness, the migration applied, the smoke.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `6f903e8c6d54` from GHCR. The older images run with the new index in place: it refuses only what the old gate refused too (a second open transfer could not be executed; now it cannot be approved either — under the older images that surfaces as an error on the approval, which the note records). Record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: roll back, prove the demo works, and record the downtime. |
| P-14 | **The evidence and the documents.**<br>• **Nothing under `acceptance-evidence/` is committed by this plan,** and the sixteen cards' lines are not touched.<br>• **AC-MOV-72's evidence of record** is the folder `AC-MOV-72` in the artifact of the PR's last green run, and then of `main`'s first full green run after the merge: name both runs in the final report.<br>• **`docs/FUN_003_EXCEPTION_PATHS.md`:** the rows on a concurrent movement and on separation and leave rewritten to the new rules — the definition of an open movement, the conflict table, the eligibility and its refusal, the check points.<br>• **`docs/FUN_003_VERIFICATION.md` and `docs/FUN_003_JOURNEY_MATRIX.md`:** where they describe the old gate.<br>• **The «الحالة» lines** in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`: G-MOV-03 and the part of G-MOV-14 (this plan), and what wave 1 closed of MOV-A — G-MOV-01's part (PLAN-50), G-MOV-02 (PLAN-37), G-MOV-05 (PLAN-40), G-MOV-10 (PLAN-51) — each naming its run or report.<br>• **The card FUN-003:** its evidence lines name what is now live; its status follows the closure rule, and the owner's signature is his.<br>• **`docs/OPS_VPS_SINGLE_HOST.md`:** what this plan left on the server and the rollback note. |
| P-15 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P6, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P7) beside it.<br>2. Only when every check is green: `gh pr merge <n> --merge`, in the same turn.<br>3. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it. If the fix changes an image the demo runs, build and deploy that head.<br>4. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>5. **After the merge, `main`'s full run:** if it fails on a scenario — yours or an older one — fix it through a small PR from `main` (`fix/…`), waited for and merged the same way, and record it.<br>**Never** push to `main` directly, force-push, or commit evidence. |
| P-16 | **No regression of PLAN-25, PLAN-36..71, FIX-CAREERS-REF and DEMO-PAY.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs;<br>• **the payroll and the settlement:** every existing result, unit for unit;<br>• **the movements' earlier proofs:** the approver's reach and delegation (AC-IAM-50, the `Iam050…` tests), the regime pack (`Syr008MovementRegimeTests`), the publishing order (`Msg040MovementsPublishOrderTests`, AC-MSG-40a), the sagas (`Fun003MovementsSagaIntegrationTests`), AC-06;<br>• **PLAN-71's:** the leave ledger and its reconciliation, the year's opening; **PLAN-69's and PLAN-68's rules:** the roles and the guards, the hosted services' and consumers' lists, `ThrowOnMissingTenant` on the test stacks, the SQL guard and the fixtures' index, `VpsCheckWriteDeclarationArchitectureTests`; **PLAN-70's:** the backup's health, the stage `prodlike-restore`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `ScriptInvocationArchitectureTests`, `AcceptanceSkipPatternArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`, `V1DocTruthValidatorTests`;<br>• **the scripts:** the validate scripts of PLAN-50..64 and `ux067`, `syr001`, `syr003`, `pol049`; `scripts/vps/lint-compose.ps1`; `scripts/int037-wiring-check.ps1`; `scripts/v1-doc-truth-validate.ps1`. |

## Scope boundaries

**Out of scope** (from the plan):
- **The pay effect of a transfer and a secondment, once:** PLAN-73 (MOV-B).
- **The promotion itself and its eligibility:** PLAN-74 (MOV-C). This plan only counts a pending promotion among the open movements.
- **The cadre, the effective date's handling, and undoing an executed transfer by a reverse movement:** MOV-D and MOV-E (wave 2B).
- **«Edit, then approve», and what is left of branch scope:** MOV-F (wave 2B).
- **Closing a temporary movement whose end date passed:** it is shown in the baseline and the report; who closes it and when is MOV-E's.
- **The demo's posture, the dated obligations, the signatures, the cards' closure.**

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/` (the report of held requests among it);
- a generated env file; another task's prompt or progress file; a helper of the local image builds or of the push;
- test-rewritten `testdata/*/out/*.json`, or **anything under `acceptance-evidence/`**;
- a screenshot or any other image;
- any secret, token or password (templates keep their placeholders), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, FIX-WF46J's PR, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- **keep the old gate beside the new one,** or let any channel change a movement's state outside the guard;
- **loosen the rules to make a test pass:** treat an open movement as finished, skip a kind, drop a check point, shorten a period;
- **guess an employee's status:** a cache, a default of «active» on a failure, a switch that turns the eligibility off in the product, a retry that hides a refusal;
- **check outside the lock and save inside it,** or take the lock on another connection; rely on a check in memory where a constraint can hold the rule;
- **re-execute, approve, cancel or change a held request** because the report listed it; change, close or delete a movement on the demo to make a constraint fit;
- let a service other than HR.Movements read the eligibility route, or widen an existing service policy to reach it;
- widen a policy, a scope or a role to make a page or a test work; show a movement's details outside the caller's scope;
- change an existing payroll or settlement result;
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it;
- hide a product defect: a failing claim stays `Fail` with its owner;
- write SQL in a scenario script, or a fixture the index does not list;
- write a signature, mark a card «Done», touch the sixteen cards' lines, or commit evidence;
- renew an exception or move a date; do the demo's posture switch;
- add a CodeQL baseline entry, a gitleaks entry, a row to any ceiling list or allowlist, or shrink a ratchet;
- on the demo: add a realm user, write a Keycloak user, run anything inside the Keycloak container, write outside a check's declared scope, or delete a backup;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers, volumes or build folders; change the machine's DNS or Docker settings;
- print a password or a token, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, or delete a CI step;
- leave the demo server down, or HR.Core stopped on a stack, at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4). The plan file's absence is not one.
- **The demo holds rows the new constraints would refuse** (P-3): the count by kind, the employees by id, and the options — a named HR user cancels or closes them through the pages, or the owner says which stays. Found in P0, before anything is built on it; nothing on the demo is changed.
- **A fact the eligibility needs has no owner that can answer** without a change to a model another plan owns: name the fact and the options.
- **A channel that changes a movement's state cannot pass through the guard** without changing an earlier plan's design (a saga's or the workflow engine's): name it and the options.
- **An existing payroll or settlement result would change.**
- **A required class of an earlier plan turns red** on this branch for a reason this plan cannot fix without changing that plan's design (its owner named). A class that leaned on the old gate, or that moves a seeded employee, is this plan's to adapt.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-13).
- **Port 22 is still blocked when P7 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and the rollback does not bring the demo back.

Not a stop: the network going down, the disk filled by the other project, a test host crashing under load. Record each, wait, and go on.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process and read the power, the network, the disk and the load (P-2). Check the Preconditions.
2. `git switch -c feature/plan-72-mov-conflict-gate origin/main`. Bring in PLAN-71's merge note, the plan file if it is anywhere, and this prompt file (P-1).
3. **The baseline** (P-3) — the demo's rows first, because they can stop the plan. Two read-only subagents may take the places a state changes, and the classes that move employees.
4. If port 22 is blocked, record it, and take the demo's readings at the start of P7; the constraint's part of P2 then waits for them.

Commit: `chore(mov072): baseline — the old gate reproduced by a test, the movements on the demo and in the seed, every place a movement changes its state, where each fact about an employee lives, who moves employees in the tests`.

## P1 — The rules (§1; P-4)

- **`MovementConflictRules` with `OpenMovement`, `IsOpen` and `FindConflicts`; the whole table as tests; `HasConcurrentMovementConflict` removed and its test rewritten.**
- **Tests:** `Mov072ConflictRulesTests`, `Fun003MovementsJourneyTests`.

Commit: `feat(mov072): one definition of an open movement and one table of conflicts for the five kinds — an executed transfer is finished, a conflict is an overlap of periods between open movements, and the answer names the other movement`.

## P2 — The guard, the check points, the constraint (§1, §3; P-5)

- **`IMovementLedgerQuery`, `MovementConflictGuard`, every transition of P-3's list through it, the migration, the constraint's answer as a message, the architecture test.**
- **Tests:** `Mov072ConflictPostgresTests` as `hr_movements_app`; `Mov072TransitionArchitectureTests`; the migration from an older schema as the migrator; `Msg040`, `Iam050`, `Fun003MovementsSagaIntegrationTests` green.

Commit: `feat(mov072): every decision on a movement passes one guard — a lock per employee, the conflict check and the save in one transaction, at each approval, execution and activation, on every channel; one open transfer per employee by a database constraint`.

## P3 — The employee's eligibility, and the pages (§2; P-6, P-7)

1. **The route and its policy in HR.Core (and HR.Contracts if the open separation lives only there), the client, its place in the guard, the three refusals and the notice.** Tests: the policy's callers, each status, `Mov072EligibilityClientTests`, the HTTP test as a service token, the wiring tests.

   Commit: `feat(mov072): a separated or suspended employee, or one with an open separation, is not moved — the status is asked of its owner at every decision, and a status that cannot be read refuses`.
2. **The panel on the five details pages, the refusal's texts, the scope's rule for a linked movement.** Tests: the interface guard, the scope guard.

   Commit: `feat(mov072): the approver sees what his decision would meet — each conflict with a link to the other movement, the employee's status, a leave's notice`.

## P4 — The report, AC-MOV-72, the older tests, the documents (§4; P-8, P-9, P-11, P-14)

1. **`scripts/mov072-blocked-report.ps1`.**
2. **Every class and fixture of P-11 adapted; the seed corrected if P-3 found it breaks a constraint.**
3. **`AcMov72ConflictGateTests` and `AcMov72EligibilityOutageTests`, their places in `ci-scope.json`, `ac-ownership.json`; `AcMov72VpsChecks.cs`.** Before the first stack, **the reference check** (one read-only subagent) of the classes' paths, fields, texts and personas against the source.
4. **The documents** of P-14, as far as they can be written before the server phase.
5. **Tests:** `AcceptanceCiScope`, `CiStepsParity`, QA-066's, `VpsCheckWriteDeclaration`; then the unit suite whole.

Commit: `test(mov072): AC-MOV-72a..f, the eligibility outage in its own isolated class, a read-only report of the requests the old gate held; the classes that leaned on the old gate adapted`.

## P5 — The local stack, then the independent review (P-10)

1. **The image build** (P-2). Check the power, the network, the disk and the load. Record the stack's time to ready.
2. **P-10's order,** the stack ending with its checks, and the outage class last.
3. The validate scripts of P-16, `down -v`, and the committed evidence restored.
4. **The full Testcontainers step on the host,** with CI's filter, read to its end line.
5. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan if present, and the diff, and hunts for:
   - **a movement that can still be blocked wrongly:** an executed transfer, a closed or expired temporary movement, a cancelled request, a period that only touches another;
   - **a conflict that can still pass:** a pair of kinds the table misses, a check point without the guard, a channel outside it (a consumer, a saga, a resume), a state set after the commit;
   - **a race that survives:** a check before the lock, a second connection, two employees' keys colliding, a constraint that does not cover what the guard claims, a refusal that leaves a state, a history line or a message behind;
   - **a status guessed:** a default on failure, a cache, a path that skips the call, a test switch in the product; the route readable by another caller;
   - **a deadlock or a long wait:** the lock held across the call to another service for longer than its timeout, two guards nested;
   - **a page that leaks:** a movement outside the caller's scope shown through a conflict's link or message;
   - **the messages:** a state change whose event is published outside its transaction or in another order;
   - **an older test whose meaning was lost** in its adaptation (AC-06 above all); a weakened test; a product defect hidden as a test change;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests; rebuild only the images a fix reaches, and rerun only the classes the fixes touch.

Commit: `test(mov072): the production-like stack with the new gate, the classes that move employees before and after it, the migration on demo-shaped data; review fixes`.

## P6 — `main`, the local gates, the release branch, the PR (P-15)

1. **`main`:** if `origin/main` moved, merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, `steps.json`). Rerun the guards and the classes the merge touched. Commit only if the merge needed fixes: `fix(mov072): main merged, conflicts resolved`.
2. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P5's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror`;
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
3. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-72` from `main` (`--no-ff`).
   2. Write `reports/plan72-pr.md` (short), and commit it before the pre-push check compares HEAD.
   3. `git push -u origin release/plan-72`
   4. `gh pr create --base main --head release/plan-72 --title "PLAN-72: a correct conflict gate for movements — consecutive movements, overlapping periods, the employee's status" --body-file reports/plan72-pr.md`
4. **Start waiting** for the checks («Waiting»), and begin P7 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read whole and fixed at once (P-15). The stage limits are looked at again after the first runs.

## P7 — The demo server (P-12, P-13), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-13's condition; read the disk on this machine too.
2. **The backup by the service,** verified, its snapshot's id noted. Take the picture's baseline (P-12), read the demo's movements again against P0's, and run the report of held requests.
3. **The disk, the GHCR build of `release/plan-72`, then the deploy** (P-13). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **The numbers:** the migration applied, the index (and the constraint) present, the report of held requests after the deploy against the one before.
5. **Then check**, with evidence in `artifacts/plan72/vps/` (summarised in the final report, never in `acceptance-evidence/`), with nothing heavy beside the suites:
   1. **The release:** the running tag, every container running and healthy, no migration pending, `backup-nightly` OK.
   2. **Every server check, class by class** — the 126 older ones and this plan's — with the demo's host names and `VPS_TARGET_IP` set; the browser tours one at a time; the checks that flicker from this machine or from RabbitMQ's health flag rerun alone; after AC-OPS-39f, every container running. The known items are recorded as PLAN-71 recorded them.
   3. **The picture again** (`-Compare`): nothing moved by the release but its migration's line.
   4. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green (`backup-offsite` warns, as before).
   5. Their table — class, result, time — goes into the final report.
6. **If anything fails and cannot be fixed in the turn:** roll back as P-13 says, prove the demo works, and record it. A fix to a server check found here goes onto the release branch (P-15), and the check is rerun.

No commit of server evidence: its summary goes into the final report (P8).

## P8 — The merge and the final report

1. **The merge (P-15), when every check of PR `release/plan-72` is green:** `gh pr merge <n> --merge`, in the same turn. Then `git switch main; git pull --ff-only`.
2. **`main` after the merge:** the push's run, and the next full run — the nightly one if it starts while you work, or a manual one (`gh workflow run ci.yml --ref main`) if the session would otherwise end without it. Wait for it in the turn; a failure in it is handled as P-15's point 5 says; name the run in the report with AC-MOV-72's result in it.
3. **`reports/plan72-final-report.md`** (English), with these sections:
   1. **For the owner, first:** anything only he can decide; **the requests the old gate was holding** — how many on the demo, how many the new rules free, how many are still in conflict and with what — for the people who own them; the temporary movements past their end date that nobody closed.
   2. Summary per phase.
   3. Commits.
   4. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   5. **The baseline:** the old gate's reproduction, the data's numbers, every place a state changes, where each fact lives.
   6. **The rules:** the definition and the table as built, with the cases that were refused wrongly before.
   7. **The guard:** its sequence, the check points and channels, the lock's key, the constraints (and whether the exclusion constraint fitted), the architecture test.
   8. **The eligibility:** the route or routes and their policies, the client, the refusals, the measured time of the call.
   9. **The pages:** the panel, the texts, the scope's rule.
   10. **AC-MOV-72a..f:** each with its evidence, and the outage class.
   11. **Older tests and fixtures adapted,** each with what it proved before and proves now.
   12. Unit, architecture, integration and acceptance results; the PR's run and `main`'s full run.
   13. **The server:** before and after, the backup's snapshot, the migration, the report of held requests before and after, the table of every server check, the picture's comparison, the rollback note.
   14. **Product defects found,** each with its owner plan; what was seen for PLAN-73 (which movement is open on a date), PLAN-74 (the pending promotion), MOV-D, MOV-E (closing an expired temporary movement, undoing an executed transfer) and MOV-F.
   15. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the image build, the stack, each acceptance run, the GHCR build, the deploy and the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 72`.
   16. **A readiness note for PLAN-73 and PLAN-74:** what they can rely on (the open movement's definition and query, the guard, the eligibility), and what they must add.
4. **The documents** of P-14. The report and these documents reach `main` in the PR; what is known only after the merge (the merge commit, `main`'s run) goes into the merge note.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR's link, each check's result, the merge commit and `main`'s runs in `reports/plan72-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-72-merge-note`, as the plans before did. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID, and remove your holding containers (P-2).

## Definition of done

- **An employee is transferred, seconded, lent and delegated again and again;** an executed transfer blocks nothing.
- **A conflict is refused with a named reason** at the approval and at the execution or activation, for the five kinds, on every channel — and shown to the approver before he decides.
- **No movement for an employee who is separated, suspended or has an open separation record;** a status that cannot be read refuses.
- **Two decisions at once cannot both pass:** the lock, and one open transfer per employee by a database constraint.
- **The old gate is gone,** and no state changes outside the guard.
- **The requests the old gate held are in a report;** none was changed.
- **AC-MOV-72a..f = Pass** in the PR's run and in `main`'s full run; the server's checks pass.
- **Every existing payroll and settlement result is unchanged,** and the older classes keep their meaning (P-16).
- **The «الحالة» lines** of G-MOV-03, the part of G-MOV-14, and what wave 1 closed of MOV-A are updated.
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- **what the owner must do, first** — nothing, or what only he can decide; and the requests the old gate was holding, with their numbers;
- what was wrong with the old gate, in plain words, and what an employee can do now that he could not;
- the rules: what is an open movement, and what conflicts with what, with one example of each;
- the employee's status: who is not moved, and what happens when the status cannot be read;
- the race: how two decisions at once are stopped;
- what the approver sees before he decides;
- the demo: the release, the server checks;
- AC-MOV-72's result;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR's link;
- the path of the final report.
