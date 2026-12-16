# Task: PLAN-73 — A movement's pay effect, applied once and correctly: one point of application, through the salary-change applier (MOV-B)

The deliverables:
- **One point of application in Payroll** for a transfer and a secondment: the saga's party step. The final event checks and never applies.
- **Every change of pay from a movement goes through PLAN-53's applier,** with the source «نقل», the request as its reference and the decision's effective date — a dated, audited version of the pay profile, never a direct edit and never a one-off payment.
- **Idempotent by the request:** a redelivered message, a resume after a timeout or a late acknowledgement changes nothing more — by a unique constraint, not by a text marker.
- **The effect is computed and shown before the approval,** and nobody types it at the execution. A difference the grade does not justify is a manual salary-change request by two people (PLAN-53).
- **No free financial impact,** and no allowance from a transfer until allowances have their own inputs.
- **A list for the owner** of what was applied twice before this plan — and no correction without his decision.
- **The demo server** runs it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks (P-15).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P8** in order. **There are no owner actions inside this plan**: every decision is taken (see «Decisions»).

**Why this plan exists** (G-MOV-04, G-MOV-12 and the Payroll part of G-MOV-07 in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`; `docs/PAYROLL_SALARY_CHANGE.md` §13; the cards FUN-003 and PAY-001):
- **Payroll applies a transfer twice.** `TransferPartyConsumer` (the saga's party step) and `TransferExecutedConsumer` (the final event) both send `HandleTransferExecutedCommand` with the same amounts. A transfer with a difference of 50,000 raises the base salary by 100,000 and adds one-off payments of 100,000.
- **The handler is wrong even once.** `HandleTransferExecutedHandler` adds a `PayrollAdjustment` — a one-off payment — of the salary and the allowance difference together, **and** adds the salary difference to `BaseSalary` by a direct assignment. Its `marker` is a text nobody checks. It writes the unit and the regime code straight onto the profile.
- **A compensation does nothing:** `if (!m.Compensate)` skips the work, and the acknowledgement says «payroll:transfer-compensate». A transfer that is rolled back leaves its pay effect in place.
- **A secondment follows the same pattern:** applied by the party step and again by `SecondmentExecutedConsumer`, as an adjustment of `SecondmentAllowancePercent` of the base salary.
- **The right tool exists and the transfer does not use it:** `IPayProfileChangeApplier.ApplySystemChangeAsync` with the sources `Transfer` and `Promotion` (PLAN-53) — only the activation of a contract calls it today.
- **The amounts are typed by the executor, after the approval.** `TransferRequestsController.Execute` takes `salaryChange`, `allowanceChange` and `financialNotes` from its form; `TransferFinancialImpactsController.Create` adds a free impact of any value. The approver decides without seeing a number, and the number that is paid is one nobody approved.
- **The effect takes the moment of the click as its date** (`ExecutedAt`), not the decision's effective date.
- **PLAN-74 (promotion) builds on this:** it applies its pay effect the same way.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..72 ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-72 is merged** (Preconditions).
- **Other tasks' work is theirs:** FIX-WF46J's PR #68, if still open; the owner's local branch `fix/candidate-notifications` (CANDIDATE-NOTIFY, postponed) and its files; the merged fix branches. Never touch them. If a session of any is running, `BLOCKED:`.
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one.

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the doubling reproduced on PostgreSQL, the data's inventory with amounts, every writer of a pay profile from a movement, the applier's rules for a system change, how a month's calculation reads versions;
  - **one point of application, and its idempotency** (§1, P-4);
  - **the effect through the applier, on the decision's date** (§2, P-5), the retroactive difference (P-6) and the compensation (P-7);
  - **the estimate before the approval, and no free entry** (§3, P-8, P-9);
  - **AC-MOV-73a..f** (P-10);
  - **what this plan changes for older tests and checks** (P-12), each with its meaning kept;
  - **the demo server** (P-13, P-14).
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **The plan file may be absent, and that does not stop you.** The wave-2A plans were given to the owner as a package and were not in the repository when PLAN-68..72 ran; the prompt served as the specification. The same holds here (P-1).
- **A transfer request has no target grade today** (its fields are the two units, the dates and the regimes). «The execution sends the target grade, not an amount» needs the grade recorded on the request, by the one who records it, and seen by the approver (P-8).
- **The applier knows three kinds of change — the base salary, the grade, or both — and neither the unit nor the regime code,** which the old handler wrote straight onto the profile. A transfer inside one grade changes the unit only, so the applier gains what it lacks, and the movement path writes nothing to a profile by itself (P-5).
- **How the base is «computed from the target grade» is made exact** (P-5): the base rises to the target grade's scale value when that is higher, and never falls by a transfer; a base above the target grade's ceiling is refused in the estimate. The plan says «from the grades' table and its bounds».
- **A date inside a month** (P-6): if a month's calculation reads one version of the profile for the whole month, an effective date that is not a month's first day is handled like a date in a settled month — applied from the next month's first day, the part of a month recorded as a pending difference. P0 reads which it is.
- **An approved estimate that no longer holds at the execution refuses** (P-9): Payroll computes again at the execution, and a different result faults the party step by name instead of applying a number nobody approved.
- **A compensation restores only its own change** (P-7): if the profile was changed again after the transfer, the compensation faults by name and asks for a person, instead of overwriting the later change.
- **An old message's amounts are ignored and counted** (P-5): a party command or a final event of the earlier version that still carries `SalaryChange` applies no amount.
- **The secondment pays nothing, whatever `SecondmentAllowancePercent` says** (D-MOV-6): the old handler paid that percent as a one-off; P0 reads its value on the demo, and the report says what stops being paid.
- **The estimate's route has its own policy for HR.Movements alone,** as PLAN-72's eligibility routes did; HR.Movements calls Payroll for the first time, so the wiring and the realm's scope follow, through the deploy's reconcile.
- **The scenario on a settled month may be its own class on the stack where a month can be settled** (P-10): the months come from the months' registry.
- **The backup before the deploy is the backup service's own run** (P-14).
- **No evidence is committed** (P-15), as in PLAN-69..72: the sixteen cards that wait for the owner's signature cite run 48211888199.
- **Local runs cover what this plan touches;** the full suite runs in CI (owner, 2026-11-06).
- **The work is pushed and merged by you** (P-15).

**Standing owner instruction on merges** (PLAN-38 to PLAN-72): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-15).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.**

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan73-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan73-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan73-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the baseline's reproduction and readings;
  - the image builds (the migrator's apart) and the stack starts;
  - each acceptance run: this plan's classes, the classes that move employees before and after them, the cycle and settlement stacks, the reruns;
  - the GHCR build, the deploy, the server checks, and every GitHub Actions run — the PR's and `main`'s.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validators' reports) under `artifacts/plan73/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan73/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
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

You are a senior engineer of payroll and HR systems for the public sector, where a salary changes only by a dated, audited decision and a message that arrives twice must pay once:
- **pay profiles as dated versions:** a change as a request with a source and a reference, a version that starts on a date, a frozen run that reads its own snapshot, a difference that is owed and not yet paid;
- **idempotent consumers:** one row per business key under a unique constraint, a claim by row count, an acknowledgement that carries its evidence, a compensation that undoes exactly what was done;
- **sagas with parties:** a command per party, its acknowledgement or fault, a resume after a timeout, a final event that informs and does not act;
- **controls on money:** a number shown to the one who approves, frozen with his approval, and recomputed before it is applied; no amount typed by the one who executes; an exception by two people;
- **message contracts that evolve:** an added member with a default, a schema version, a consumer that accepts the earlier version and counts it;
- **service boundaries:** an estimate asked of the service that owns the money, through a service-only route with a named policy for one caller;
- **multi-tenant work under enforced row-level security:** consumers bound to an agency, tests as the application role, a migration as the migrator;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here), bash and SQL.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), and you operate the demo server through `ssh hrm-vps`, as PLAN-36..72 did.

**Where things stand** when this prompt was written (2026-12-15):
- **`main` is `9b551e2a`:** PLAN-72 merged through PR #78 at 2026-12-14T23:25Z.
  - **PLAN-72's merge note is the local branch `docs/plan-72-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan72-final-report.md` (§1, §4, §7, §8, §12–§16).
- **What PLAN-72 left that this plan builds on:**
  - **one guard** (`MovementConflictGuard.ExecuteAtomicAsync(decision, prepare, apply)`): every opening and closing change of a movement's state passes it — the controllers, the saga's end (`TransferExecutedConsumer` of HR.Movements) and the compensation's revert (`TransferPartyAckConsumer`); `Mov072TransitionArchitectureTests` fails an opening state set outside it. An edit of a request passes it too;
  - **the open movement** (`MovementConflictRules.IsOpen`) and its query (`IMovementLedgerQuery.OpenMovementsAsync(employee, onDate)`);
  - **the eligibility** (`IEmployeeMovementEligibilityCheck`): the status from HR.Core and an open separation from HR.Contracts, each by its own service policy for `svc-hr-movements` alone; a new scope reached the realm from the wiring matrix (`deploy/wiring/service-wiring.json`) and the demo by the deploy's reconcile;
  - **the panel** a decision's page shows before the buttons (`MovementDecisionUi.PanelAsync`);
  - **a request's reference** on the pages is the first eight characters of its id.
- **What the earlier plans left:**
  - **PLAN-53/55/56, the pay profile:** `IPayProfileChangeApplier` (`CheckAsync`, `ApplyAsync`, `ApplySystemChangeAsync`); a change is a `PayProfileChangeRequest` row with its kind, source, reference and effective date; the profile is versioned by date; a frozen, approved or posted run reads its snapshot; `PayProfileWritersTests` lists who may write a profile;
  - **PLAN-59, the months:** `testdata/acceptance/payroll-months.json` gives every acceptance class its payroll months in agency A by stack (`Pay059PayrollMonthsRegistryTests`, `scripts/pay059-validate.ps1`);
  - **PLAN-69:** every acceptance stack runs the applications on their `*_app` roles under enforced row-level security (RLS), with `Database:Rls:ThrowOnMissingTenant=true`; a consumer is bound to an agency or named as national (`Ops069ConsumerTenantBindingTests`); a receipt carries its message's agency;
  - **PLAN-70 and PLAN-68:** `docker exec hrm-backup backup-now` on the demo; every server check that writes carries `[VpsWrites]`; `scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>` before a deploy and `-Compare` after.
- **The demo server runs PLAN-72's tag `9aa0aade1d53`** (previous `6f903e8c6d54`): your rollback target, on GHCR. The merged head differs from it by documents only.
  - **22 containers,** 18 release images; its last deploy took 630 s on its second try (the first stopped in the pull: GHCR reset the connection 16 times, and nothing had changed); the Keycloak reconcile applies the realm's changes; the smoke 51 passed, 0 failed, 2 warnings (the off-site copy, D-OPS-5).
  - **Its database posture is `demo`** (D-69-4, the owner's). Not this plan's.
  - **Its server checks: 129** (six compare the picture with the state before the deploy and hold only right after it). In PLAN-72's pass: 121 passed (four of them on a rerun alone), six were skipped (data, or the off-site copy), and two are known failures (AC-OPS-69's roles and readiness, D-69-4). They took 3 h 36 min.
  - **Its movements:** 123 in agency 0001, and **no executed transfer**; one approved transfer and ten temporary movements past their end date wait for their owners.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy — this plan changes Payroll's code.
- **Dated, and not this plan's:** CI turns red on 2027-01-21 (the items due on 2027-01-28) and stays red from 2027-01-24. The owner has both files. You renew nothing and move no date.
- **The sixteen cards** wait for the owner's signature, each pointing to run 48211888199. Never touch their lines.
- **PLAN-72 took 11 h 14 min** from its start (2026-12-14T12:11:00Z) to its merge:
  - P0–P4 took 2 h 23 min; the 16 service images 26 min (one at a time, each held by a stopped container), the migrator 1,345 s; the stack ready in 950 s; the full Testcontainers step 19 min; the local CI steps 64.6 min;
  - the PR's run 77 min, green at its first try (39 checks); the GHCR build 15 min 13 s;
  - **its stops:** the network (DNS) down for 45 min; 16 min on battery; two waits for the disk (the owner approved pruning this repository's build cache once); the migrator's base image stalled from the registry (built on the local base instead).
- **The owner's machine** (PLAN-53..72 progress files):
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
  - **another project builds on this machine:** it can fill the disk or raise the load within two hours, and its cleanup prunes unused images. Read the disk and the load before every heavy step, wait for the load to fall, never clean that project's files — and **keep each image you build held by a stopped container of your own** until the stack has used it;
  - **the network can go down for an hour or more:** a build that fails on a pull or a restore is retried when `getent hosts mcr.microsoft.com` answers again, each failure recorded with its time; nothing is «fixed» by changing DNS or Docker settings;
  - **`gh` here has two accounts.** The active one may be `omar2def`, which cannot push; the plans before pushed with the owner account's token per command, and left the active account as it was. Do the same; never print a token, never commit the helper.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`; a PR's run has about 39 checks with the stages;
  - **the stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`, each with two limits (the job's, and `stage_timeout` for the step «Run the stage»; QA-066's rule): `lab-main`, `lab-rest`, `prodlike`, `prodlike-identity`, `prodlike-cycle`, `prodlike-settlement`, `prodlike-v1`, `prodlike-policy`, `prodlike-restore`, `leastpriv`, `prodlike-final` and `meta`. Each job starts its own stack, and the acceptance project runs one class at a time, in an order that changes from run to run. The `isolated` group runs each of its classes alone;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it;
  - **the E2E stack is the developer stack** (administrator connections, migrations at start, the developer seed).
- **The code today** (read on `9b551e2a`; Payroll is under `src/Services/Payroll/`, HR.Movements under `src/Services/HRMovements/`):
  - **Payroll's movement consumers** (`Payroll.Infrastructure/Consumers/PayrollEventConsumers.cs`):
    - `TransferPartyConsumer` (`IExecuteTransferParty`, for the party `Payroll`): inside `PartyAckFlow.RunAsync`, when `Compensate` is false it sends `HandleTransferExecutedCommand(EmployeeId, FromOrgUnitId, ToOrgUnitId, ExecutedAt, SalaryChange, AllowanceChange, PayrollRegimeCode)`; then it publishes `ITransferPartyCompleted` with the evidence `payroll:transfer` or `payroll:transfer-compensate`;
    - `TransferExecutedConsumer` (`ITransferExecuted`): the same command again;
    - `SecondmentPartyConsumer` and `SecondmentExecutedConsumer`: `HandleSecondmentExecutedCommand`, the same way.
  - **The handlers** (`Payroll.Application/Features/InboundEvents/InboundEventHandlers.cs`):
    - `HandleTransferExecutedHandler`: an adjustment of the salary and the allowance difference together («نقل من … إلى …»); the profile's `OrgUnitId` and `RegimeCode` set directly; a history snapshot and `BaseSalary += salaryChange`; and a zero adjustment «تسجيل نقل». Its marker is `Transfer-{EmployeeId}-{yyyyMMdd}`;
    - `HandleSecondmentExecutedHandler`: an adjustment of `SecondmentAllowancePercent` of the base («بدل انتداب»), and a zero adjustment «انتداب لدى …»;
    - the activation of a contract in the same file calls `ApplySystemChangeAsync`.
  - **The applier** (`Payroll.Application/Features/PayProfileChanges/`): `ApplySystemChangeAsync(employeeId, kind, source, sourceReference, proposedBaseSalary, proposedPayGradeId, effectiveFrom)`; the kinds `BaseSalary`, `PayGrade`, `BaseSalaryAndGrade`; the sources `Manual`, `Api`, `ContractActivated`, `Promotion`, `Transfer`, `Correction`; `PayProfileChangeRules` holds the month-start rule (an option), the grade's bounds (`IsOutsideGradeBounds`, an option to allow outside them) and what a settled month is (a run whose period contains the date, with the employee on its lines, frozen, approved or posted).
  - **The entities:** `EmployeePayProfile` (`PayGradeId`, `BaseSalary`, `EffectiveFrom`, `EffectiveTo`, `OrgUnitId`, `RegimeCode`), `PayGrade` (`GradeCode`, `BaseSalary`, `MinSalary`, `MaxSalary`, in a `SalaryScale`), `PayrollAdjustment`.
  - **The grades' lookup:** `PayGradeLookupInternalController` (`api/internal/pay-grades`, policy `PayrollGradeLookup`), called by HR.Core's recruitment.
  - **The contracts** (`src/Shared/HRManagement.MessageContracts/`): `IExecuteTransferParty` (schema version 2: the request, the employee, the two units, the party, `ExecutedAt`, `SalaryChange`, `AllowanceChange`, `PayrollRegimeCode`, `Compensate`); `ITransferExecuted` (version 3: the same amounts, the regimes, the request's id as an optional member); `IExecuteSecondmentParty` (version 1: `ActivatedAt`, `Compensate`); `ISecondmentExecuted` (version 1). No service but Payroll and HR.Movements reads the amounts.
  - **HR.Movements:** `TransferRequestsController.Execute(id, salaryChange, allowanceChange, financialNotes, shownConflicts)` — inside the guard it adds a `TransferFinancialImpact` when an amount is not zero, and publishes `IStartTransferSaga` with the amounts; the state machines are in `HR.Movements.Infrastructure/Sagas/TransferSecondmentStateMachines.cs`; `TransferFinancialImpactsController` has `Index` and a `Create` under `HrMovementsWrite`; `TransferFinancialImpact` holds `SalaryChange`, `AllowanceChange`, `Notes`, `CalculatedAt`. HR.Movements calls Payroll nowhere today.
  - **The tests:** `Iam053…` (the applier and its state machine), `Pay055ProfileVersioningTests`, `PayProfileWritersTests`, `Int003ProcessSagaTests`, `Fun003MovementsSagaIntegrationTests`, `Syr008MovementRegimeTests`, `ContractsTransferExecutedConsumerTests`, `HRCoreTransferExecutedConsumerTests`; in acceptance `AcIam53SalaryChangeTests`, `Ac06TransferAccessTests`, `AcMov72ConflictGateTests`, `AcPay59FullCycleTests`.
  - **The personas** (`testdata/acceptance/personas.json`): `acc-a-movements` (records and executes), `acc-a-management-approver` and `acc-a-management-approver-2`, `e2e-payroll-processor`, `e2e-payroll-approver`.
- **Lessons for every plan:**
  - **Money has one writer.** A pay profile changes only through the applier; `PayProfileWritersTests` is the list. A handler that assigns a profile's field is the defect this plan removes — do not add another.
  - **Idempotency is a constraint, not a marker:** a unique index on the business key, an insert that either wins or finds the earlier row, and a test that delivers the message twice — and twice at once.
  - **State and event together** (PLAN-40): a state change and its message go through the outbox in one transaction, in the order `OutboxPublishOrderingArchitectureTests` keeps. A party's acknowledgement is published by the same save as its work.
  - **A contract changes by addition** (REL-004): a new member with a default, the schema version raised, every consumer of the earlier version still working; `Rel004CompatibilityTests` and `docs/EVENT_PUBLISHER_INVENTORY.md` follow.
  - **A superuser, and a table's owner without `FORCE`, skip every policy.** Every integration test of this plan connects as `payroll_app` or `hr_movements_app` on a database the migrator migrated. A new tenant table is `ENABLE` and `FORCE` with the standard policy.
  - **A consumer needs its agency** (PLAN-69): a new consumer joins the agency-bound list, and its receipt carries its message's agency.
  - **vstest can print a summary above «Test Run Aborted».** A run counts only with its end line. Read a failing log whole, not its tail. A test host that crashes under this machine's load is rerun; it is not a result.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in the acceptance overlays.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work: every class of this plan moves employees it hired itself, and takes payroll months only from the months' registry.
  - **The clock:** a test never assumes the month it runs in. Build every date from the system's today; near the year's end a «today + N days» crosses into the next year; a payroll month comes from the registry.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57);
    - **read a state only after the event that makes it,** within a window: a transfer's execution finishes through a saga, and Payroll's part arrives by a message;
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`);
    - **every value in `db-checks` comes from a query,** no tautology, no SQL write in a scenario script, a write only through an indexed fixture or the class's migrator arrangement — **and never a pay profile, a change request or an effect row by SQL.**
  - **The pages follow PLAN-67's rules** (`InterfaceTextGuardTests` and its ratchets): Arabic texts, the shared layout and components, no raw enum name on a page.
  - **CI builds Release, where a nullable warning is an error:** run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure, set both limits, and look again after the PR's first runs.
  - **A new rule, policy, scope or route may belong in an inventory or a pinned count:** run the unit suite whole and the full Testcontainers step before the push (PLAN-71 and PLAN-72 each met one).
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation`;
    - a value whose name reads as sensitive (an account, a salary in a log line) that flows into a log fails `cs/cleartext-storage-of-sensitive-information`: log ids and counts, not amounts;
    - a log line that writes a value built from the request or a message is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch,** in git mode. Never write a literal that looks like a key; never rewrite history after a push.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline:** unroll the items before counting.
  - **A read-only subagent cannot write files:** it returns its findings, and you write them.
  - **The machine** (P-2): the disk (remove the fresh clone of the local CI steps as soon as they end); its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag.
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`).
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD.
  - **The commit scope carries the plan's number** (`mov073`): `scripts/plan-timing.ps1` finds a plan by it.
  - **After the merge, `main`'s full run is yours to see green.**
  - **The server:**
    - **the GHCR path:** images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **a pull that GHCR resets changes nothing:** run the same deploy again;
    - **a fix found on the server costs a build and a deploy** (about 25 minutes): prove on the local stack what the server will do;
    - **keep ssh connections few:** never poll in a tight ssh loop;
    - **run the server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`,** with the demo's host names and `VPS_TARGET_IP` set;
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated:** run the same deploy again at once. After any recreate (AC-OPS-39f among them), check that every container is running;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan73/vps/`;
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token, as the server checks do;
    - **a new server check that writes declares it with `[VpsWrites]`;** this plan's own checks are read-only;
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce`.
  - **Before the push, and before any fix pushed to the release branch:** run the unit suite and the format check; compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack; run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. Keep each document's encoding, line endings and tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year.
  - «Agency» in this prompt is the code's tenant (`TenantId`). «The applier» is `IPayProfileChangeApplier`. «The party step» is Payroll's handling of `IExecuteTransferParty` or `IExecuteSecondmentParty`.
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-73-mov-financial-effect-once.md` — the plan, **if it is there** (P-1). Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report. If it is absent, this prompt is the specification.
   - G-MOV-04, G-MOV-07 and G-MOV-12 in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`; `docs/PAYROLL_SALARY_CHANGE.md` (all of it, §13 above all).
2. **These reports:**
   - `reports/plan72-final-report.md` and its merge note;
   - `reports/plan53-final-report.md` (the applier, D-PAY-6, the system change), `reports/plan55-final-report.md` (the profile's versions, the contract's activation through the applier), `reports/plan56-final-report.md` (the frozen run and its snapshot), `reports/plan59-final-report.md` (the months' registry, the full cycle);
   - `reports/plan40-final-report.md` (publishing in one transaction, the party acknowledgements), `reports/plan42-final-report.md` (service callers and their policies), `reports/plan37-final-report.md` (the regime pack and `PayrollRegimeCode`);
   - `reports/plan69-final-report.md` (§9 messages, §10 the stacks, §11 the guards), `reports/plan67-final-report.md` (the pages' rules), `reports/plan68-final-report.md` (§8 the fixtures, §12 the server checks).
3. **These documents:**
   - `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/FUN_003_EXCEPTION_PATHS.md`, `docs/FUN_003_RECONCILIATION_CHECKLIST.md`, `docs/PAY_001_GAP_STUDY.md` (where it names the transfer's consumer);
   - `docs/OPS_VPS_SINGLE_HOST.md` (the deploy, the backup service, what each plan left on the server);
   - `deploy/wiring/service-wiring.json`, `testdata/acceptance/payroll-months.json`, `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`;
   - the rows D-PAY-6, D-QA-20, D-MOV-5, D-MOV-6, D-MOV-8 and D-73-1 (if present) of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, FIX-WF46J's or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-72-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-72: the merge of PR #78 is in `git log origin/main --merges --oneline -6`.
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

- **D-MOV-5, where a transfer's pay effect comes from:** Payroll computes it from the target grade when it differs from the employee's grade (the grades' table and its bounds). A transfer inside the same grade changes the unit and not the base. Any other value is a manual salary-change request with a second approver.
- **D-MOV-6, a secondment's and a loan's pay:** no effect until it is decided in law. The percent in the settings stays unused by a movement, and the treatment is recorded as a reference line with no amount — not a payment.
- **D-MOV-8, a retroactive effect:** for an effective date in a settled month, the change is applied from the first open month, and the difference is recorded as «a pending retroactive difference» with its amount in a report. It is not paid until PAY-H (wave 2B).
- **D-73-1, allowances:** a transfer applies no allowance until allowance inputs are defined in PAY-G (wave 2B). The field leaves the execution form.
- **D-PAY-6 (PLAN-53):** an administrative decision's change of pay is recorded as a system change, applied at once, with its source and its reference.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`. This plan commits none (P-15).

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-73-mov-financial-effect` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits, in this order:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-72-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #78, its runs, its merge commit, `main`'s runs after it), and say so;<br>&nbsp;&nbsp;– **the plan file, wherever it is:** on `origin/main` → nothing to do; on a branch (local or remote, or an open PR's head) → merge that branch into yours (documents only; never merge or close the owner's PR itself); uncommitted in the tree → commit exactly the package's files (Preconditions 3) as `docs(wave2a): the wave-2A plans, their review, the roadmap and the decisions register`; **nowhere → go on: this prompt is the specification,** and the final report says so in its first lines. Do not write `BLOCKED:` for it;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first;<br>&nbsp;&nbsp;– then delete `docs/plan-72-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Every commit's scope is `mov073`** (Lessons).<br>• **Never commit another task's prompt or progress file.**<br>• **One plan at a time:** no locks and no second clone (the fresh clone of the local CI steps is a tool, removed as soon as its run ends). |
| P-2 | **The machine (Linux): awake, the power, the network, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan73 --why="PLAN-73" sleep infinity`, detached. Record its PID in `artifacts/plan73/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• **The power, the network and the other project's builds:** as the machine's notes say.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images, its holding containers and this repository's build cache (by id). Never prune, stop or remove another project's images, containers, volumes or build folders, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build, every stack start and the deploy. Build an image only with at least 12 GB free; below that, prune this repository's build cache and remove this plan's unused images first. If 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it; read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; a start lost to the other project's load or to the network does not count against the three, and is recorded with its cause. No unit or solution build while a stack is up.<br>• **The images:** this plan changes Payroll, HR.Movements, the shared message contracts and `HRManagement.ServiceDefaults` (a service policy, a client) — which every service carries. **Plan for one full build** when P1–P4 are in, and after the review rebuild only the images a fix reaches. One service at a time from the local base images (check they are there first); the migrator through `docker compose build`, detached, on the local base if the registry stalls. Never commit a helper.<br>• **After an image build,** check that every image the stack runs was built from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why; the clone removed at once. |
| P-3 | **The baseline (plan 0.2–0.4, and what this prompt adds),** into `reports/plan73-baseline.md`.<br>• **0.2:** the build, and the plan's filters (`PayProfileChange\|Iam053\|Pay055\|Int003\|Fun003\|Syr008\|TransferExecuted\|PayProfileWriters`).<br>• **0.3, the doubling reproduced on PostgreSQL:** an integration test with the real consumers — a transfer with a difference of 50,000 through the party step and then the final event → the base +100,000 and adjustments of 100,000. Written first, red on today's code for that reason, kept as a regression test with the right numbers. The same for a secondment, and for a compensation that undoes nothing.<br>• **0.4, the data, read-only,** on the demo server and — on the first stack — in the lab:<br>&nbsp;&nbsp;– `PayrollAdjustments` whose reason starts with «نقل من», «تسجيل نقل», «بدل انتداب» or «انتداب لدى», by count and sum, and which of them were paid in a posted run;<br>&nbsp;&nbsp;– the profile history snapshots whose marker starts with `Transfer-`, and the base before and after each;<br>&nbsp;&nbsp;– the `TransferFinancialImpacts` rows, by who made them (the execution or the free page);<br>&nbsp;&nbsp;– executed transfers and activated secondments, and for each whether its effect was applied once, twice or not at all;<br>&nbsp;&nbsp;– the value of `SecondmentAllowancePercent` in each agency's active configuration.<br>&nbsp;&nbsp;**The list for the owner** is made from these, with amounts; nothing is corrected.<br>• **Every writer of a pay profile and every maker of an adjustment from a movement** (`PayProfileWritersTests`' list read against the code), and every reader of the amounts on the contracts.<br>• **The applier's rules for a system change:** whether the month-start rule applies to it; what it does with a date in a settled month and with a date before the current version; how it supersedes an open request; what it publishes; what a refusal leaves.<br>• **How a month's calculation reads the profile:** one version for the month or each version for its days, and what a frozen run keeps — for P-6.<br>• **How money is rounded** in Payroll, and where.<br>• **The saga:** the parties of a transfer and of a secondment and their order, what a resume after a timeout resends, what a late acknowledgement meets, how a compensation is started and what it sends, and what `PartyAckFlow` and the inbox already guarantee.<br>• **The grades:** how an employee's grade is known to HR.Core and to Payroll, how HR.Core's recruitment maps a position's grade to a pay grade, and what the lab's and the demo's scales hold.<br>• **Who moves employees and who settles months in the tests** (the classes and their entries in the months' registry) — the list P-12 works through.<br>• **The last nightly run on `main`,** and `main`'s runs after PR #78. |
| P-4 | **One point of application, and its idempotency (§1).**<br>• **`MovementPayEffect`** (`Payroll.Domain/Entities/`, migration `MOV073_MovementPayEffects`; a tenant table, `ENABLE` and `FORCE`): one row per movement request — the kind (transfer, secondment), the request's id, the employee, the decision's effective date and the date applied from, the outcome (a change request's id, or «no change» with its reason), the values before and after (grade, base, unit, regime), the pending retroactive difference if any, the compensation's state and its change request. **A unique index on `(TenantId, MovementType, MovementRequestId)`.**<br>• **`MovementPayEffectService`** (`Payroll.Application/Features/Movements/`): `ApplyAsync` and `CompensateAsync`. `ApplyAsync` inserts the request's row first; a second caller finds it and returns its outcome without doing anything. The row, the applier's change, the event `IMovementPayEffectApplied` and the party's acknowledgement are written by one save.<br>• **`TransferPartyConsumer` and `SecondmentPartyConsumer`:** the only callers. They acknowledge with the evidence `payroll:transfer:{changeRequestId}` (or `payroll:transfer:no-change`, `payroll:secondment:no-change`), and a refusal faults the party with its reason.<br>• **`TransferExecutedConsumer` and `SecondmentExecutedConsumer` (Payroll's):** they apply nothing. They check that the request has its row; if it has none, the counter `movement_pay_effect_missing_total{kind}` rises and a warning names the request. A message without a request id is counted the same way. No path from them reaches the applier.<br>• **`HandleTransferExecutedHandler`, `HandleSecondmentExecutedHandler` and their commands are removed.** No `PayrollAdjustment` is made by a movement — neither the amounts nor the zero «تسجيل» lines.<br>• **`PayProfileWritersTests`** loses the transfer handler from its list; **`Mov073SingleApplyArchitectureTests`:** in Payroll, only the two party consumers reach `MovementPayEffectService`, only the service calls the applier with the source `Transfer`, and no consumer of a movement's message adds a `PayrollAdjustment`; a planted one fails by file and line. |
| P-5 | **The effect through the applier, on the decision's date (§2, D-MOV-5, D-MOV-6, D-73-1).**<br>• **What a transfer changes:** the unit always; the regime code when the transfer carries one (PLAN-37); the grade and the base when the request names a target grade that differs from the profile's.<br>• **The base's rule** (`MovementPayRules`, pure, in Payroll's Domain; `Mov073PayRulesTests`): with a different target grade, the new base is the larger of the current base and the target grade's scale value (`PayGrade.BaseSalary`) — **a transfer never lowers the base.** A result outside the target grade's bounds is refused by name (the applier's own bounds rule, with its option as configured). Without a target grade, or with the same one, the base does not change.<br>• **All of it is one system change through the applier** — the source `Transfer`, the reference `TransferRequest:{id}`, the date of P-6 — so it becomes one dated version of the profile with its change request row. The applier gains what a transfer needs and it lacks: the unit and the regime code as part of a system change (a kind, or optional members beside the existing ones — choose what keeps `ApplyAsync`'s manual path and the contract's activation unchanged), with its rules and tests in the applier's own suites. **The service assigns no field of a profile itself.**<br>• **A transfer that changes nothing of pay** (the same unit recorded twice cannot happen; the same grade, no regime) still makes its version when the unit changes; a movement with nothing to change records «no change».<br>• **A secondment (and a loan, if it has a Payroll party):** «no change» with the reason «لا أثر مالي حتى يُعتمد قانونياً» — no amount, whatever `SecondmentAllowancePercent` holds. The setting stays in the configuration and is read by no movement path; its page says so.<br>• **No allowance:** `AllowanceChange` is not read.<br>• **The contracts** (by addition, REL-004):<br>&nbsp;&nbsp;– `IStartTransferSaga`, `IExecuteTransferParty` (version 3) and `ITransferExecuted` (version 4) gain `EffectiveDate` and the target grade's code; `IExecuteSecondmentParty` (version 2) gains its period's first day. `ExecutedAt` stays for the audit;<br>&nbsp;&nbsp;– `SalaryChange` and `AllowanceChange` stay on the contracts, are sent empty, and are read by nobody;<br>&nbsp;&nbsp;– **an earlier-version message:** its date is `ExecutedAt`'s day, its amounts are ignored, and the counter `movement_legacy_message_total{kind,reason}` says which; a non-zero amount in it is logged by the request's id (not the amount) for a manual request if one is needed;<br>&nbsp;&nbsp;– `IMovementPayEffectApplied` (new): the request, the employee, the outcome, the values before and after, the date applied from, the pending difference. Its row in `docs/EVENT_PUBLISHER_INVENTORY.md`.<br>• **HR.Core's, HR.Contracts' and Auth.Directory's parties and consumers** take the new members they need (the decision's date) or ignore them; none of them reads an amount today. |
| P-6 | **The date applied from, and the pending difference (§2, D-MOV-8).**<br>• **The decision's date** is the transfer's `EffectiveDate`.<br>• **A settled month** is the applier's own definition (a run whose period contains the date, with the employee on its lines, frozen, approved or posted). For an effective date in one: the version starts on the first day of the employee's first open month, and the difference for the settled stretch is the pending retroactive difference.<br>• **A date inside an open month:** if P-3 found that the calculation takes each version for its days, the version starts on the date itself. If it takes one version for the whole month, the version starts on the first day of the next month, and the days from the date to the month's end are a pending difference too. Record which, with the reading that showed it.<br>• **The pending amount** (`MovementPayRules`): the monthly difference of the base, for each settled or skipped month whole, and for a part of a month by its days over the month's days; rounded as Payroll rounds money. Zero when the base does not change.<br>• **`MovementPayEffect.PendingRetroAmount`** holds it with the stretch it covers. **It is not paid:** no adjustment, no line in a run.<br>• **The report:** `GET api/payroll/movement-retro-pending` (a payroll policy that reads; org scope as Payroll's reports have it; paged) and a page in Payroll that lists the pending differences by employee, movement and stretch — for PAY-H.<br>• **A date in the future** (an execution ahead of its date cannot happen: the execution needs its date reached) and **a date before the profile's current version:** the applier's answer is the party's fault, by name. |
| P-7 | **The compensation (§1).**<br>• **`CompensateAsync`** (the party step with `Compensate` true): a claim by row count on the request's row.<br>&nbsp;&nbsp;– **No row, or «no change»:** nothing to undo; the acknowledgement says so (`payroll:transfer-compensate:none`).<br>&nbsp;&nbsp;– **Applied, and the profile in force is still the transfer's version:** one reverse system change — the source `Correction`, the reference `TransferRequest:{id}:compensate` — that restores the values before (grade, base, unit, regime) from the same date; the row marked compensated with that change's id; the pending difference cleared; `IMovementPayEffectApplied` published with the outcome «compensated».<br>&nbsp;&nbsp;– **Applied, and the profile was changed again since** (a raise, another movement): the party faults with «تغيّر ملف الأجر بعد النقل؛ التعويض يحتاج مراجعة يدوية», nothing is changed, and the request goes to the intervention the saga already has. A later change is never overwritten.<br>&nbsp;&nbsp;– **A second compensation:** finds the row compensated and does nothing.<br>• **A compensation inside a settled month** follows P-6 the other way: the reverse version starts where the forward one started.<br>• **Tests:** `Mov073CompensationTests`, and on PostgreSQL in `Mov073TransferPayEffectPostgresTests`. |
| P-8 | **The estimate before the approval (§3, D-MOV-5).**<br>• **The request carries its target grade:** `TransferRequest.TargetPayGradeCode` (optional; migration in `hr_movements_db`), chosen on the create and edit pages from the agency's grades; empty means «the same grade». It is changed only while the request is pending, through the guard, like any edit.<br>• **Payroll's routes for HR.Movements alone** (`api/internal/movement-pay-preview`, with the agency's grades for the pages' list): for an employee, a target grade and a date — the current grade and base, the new ones, the difference, whether the result is inside the grade's bounds, whether the date is in a settled month and where the change would start, and the pending difference it would leave. Read-only; computed by the same `MovementPayRules` and the applier's `CheckAsync`. Their own service policy (`ServicePolicies.PayrollMovementPreviewS2S`): HR.Movements' client alone; the existing grades' lookup policy is not widened. The wiring matrix, the realm's scope and `ProductionWiringMatrixTests` follow; the scope reaches the demo by the deploy's reconcile.<br>• **The client** in HR.Movements: a short timeout; no cache. **A failure does not guess:** the panel says «تعذّر حساب الأثر المالي», and a transfer with a target grade is not approved without its estimate. A transfer without a target grade needs no estimate to be approved (the base does not change), and its panel says that.<br>• **The approval** (inside the guard): the estimate is read again, **stored with the approval** on the request (the current and new grade and base, the difference, the start, the pending difference, the time), and shown on the details page from then on. A refusal by the bounds refuses the approval with its reason.<br>• **The panel** (`MovementDecisionUi.PanelAsync`): the estimate beside the conflicts and the eligibility — a rise, no change, or a refusal in words; a decrease cannot appear (P-5).<br>• **The exception's path is on the page:** «فرق لا تبرره الدرجة يُطلب بطلب تغيير راتب يدوي في الرواتب، ويعتمده شخص ثانٍ», with the transfer's reference to quote. |
| P-9 | **The execution, and no free entry (§3, G-MOV-12, D-73-1).**<br>• **`TransferRequestsController.Execute`** loses `salaryChange`, `allowanceChange` and `financialNotes` — from its signature, its form and its view. It sends the request's target grade and effective date; a posted field of those names is not bound and changes nothing.<br>• **At the execution Payroll computes again** by the same rule. If its result differs from the estimate stored with the approval (the grade, the new base or the start), the party faults with «التقدير المعتمد لم يعد صحيحاً؛ يلزم اعتماد جديد», nothing is applied, and the saga's own path for a faulted party follows. The stored estimate travels in the party command for that comparison — as what was approved, never as an instruction to pay.<br>• **`TransferFinancialImpactsController`:** `Create` goes (the page and the POST: 404); `Index` stays as a read page. **`TransferFinancialImpact` becomes a read model** filled by HR.Movements' consumer of `IMovementPayEffectApplied` (agency-bound, in the consumers' list; idempotent by the request): what Payroll applied, when, and the pending difference. The execution no longer writes it. Existing rows stay as they are, marked as entered by hand before this plan.<br>• **The gateway's path rules, the policy guards and the navigation** follow the removed action. |
| P-10 | **AC-MOV-73a..f** (the plan's scenarios), on the production-like stack on the roles. The class is `AcMov73FinancialEffectTests` (`[RequiredAcceptance]`, `[Trait("Plan","73")]`), in `prodLike[]` as `required: true`, in the group whose stack it needs, its time added to that stage's limits; the evidence folder is `AC-MOV-73`; its rows in `ac-ownership.json`. **It hires its own employees** with a contract and a pay profile through the product, builds every date from today, and takes payroll months only from `payroll-months.json` (its own entry, validated by `scripts/pay059-validate.ps1`).<br>• **a:** a transfer to a higher grade — the estimate is on the approver's page; after the execution there is one version of the profile with the source «نقل», starting on the effective date's rule; the base rose by the difference **once**; the grade and the unit are the new ones; no `PayrollAdjustment` exists for the employee from the movement; the read model shows what was applied.<br>• **b, negative:** `ITransferExecuted` delivered again, the saga resumed after a timeout, and a late acknowledgement → no second version, no change; `movement_pay_effect_missing_total` has no sample.<br>• **c:** a transfer inside the same grade → the unit alone changes, in one version. **Negative:** a target grade whose bounds the result leaves → refused in the estimate, the approval refused with the reason; and, with the estimate made stale between the approval and the execution by a manual change of two people, the execution's party faults with its text and nothing is applied.<br>• **d:** a transfer whose effective date lies in a month settled for the employee → the version starts on the first open month's first day, the difference is in the pending report with its amount, and no adjustment and no run line pays it. If a month can be settled only on the cycle's stack, this scenario is the class `AcMov73SettledMonthTests` there, with its own entry in the registry.<br>• **e, negative:** a POST to `TransferFinancialImpacts/Create` → 404; an execution with a forged `salaryChange` field → ignored, the base as the rule gives it.<br>• **f:** a compensation of a transfer whose effect was applied → one reverse change, the profile's values as before. **Negative:** the compensation delivered again → nothing.<br>• **A secondment activated** in the class → «no change», no adjustment.<br>• **In the evidence:** the versions, the change requests and the effect rows by query; the pages' texts as shown; never a full salary of a seeded employee other than the class's own.<br>• **The server's part** (`AcMov73VpsChecks.cs`, read-only): the migrations and the unique index are there; since the deploy no `PayrollAdjustment` was made by a movement and no profile was written outside the applier (by the change requests' count against the versions'); the missing-effect counter has no sample; the free-impact page answers 404; the pending report loads for a payroll user. The demo has no executed transfer, so no check executes one. |
| P-11 | **Local testing** (the owner's rule of 2026-11-06: what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `Mov073\|PayProfileChange\|Iam053\|Pay055\|PayProfileWriters\|Int003\|Fun003\|Syr008\|Mov072\|Rel004\|OutboxPublishOrdering\|Ops069\|InterfaceTextGuard\|WriteActionsHaveExplicitPolicy\|OrgScopeCoverage\|ProductionWiringMatrix` on the unit project, then the unit suite whole; the architecture project; `Mov073\|Iam053\|Fun003\|Msg040\|Pay054\|Mov072` on the integration project with `RUN_TESTCONTAINERS=true`, as the application roles.<br>• **`Mov073TransferPayEffectPostgresTests`** (real consumers in the test harness, as `payroll_app`): the party step, then the final event, then both again; the same command twice at once; a resume; an earlier-version message with an amount; the compensation, twice; the base, the versions, the change requests and the adjustments counted before and after each.<br>• **A fresh production-like stack** (`RUN_ACCEPTANCE=true`, `ACCEPTANCE_REQUIRE_ALL=true`):<br>&nbsp;&nbsp;– `journey` first, then `AcMov73FinancialEffectTests`;<br>&nbsp;&nbsp;– every class P-3 found that executes a transfer or activates a secondment, or reads a salary change — `Ac06TransferAccessTests` (twice on its stack), `AcMov72ConflictGateTests`, `AcIam50ApproverReachDelegationTests`, `AcIam53SalaryChangeTests`, `AcMsg40AtomicPublishingTests`, `AcInt37ProductionWiringTests` — before and after this plan's class where they share a stack;<br>&nbsp;&nbsp;– on the stack, at the end: the seeded counts of `scripts/acceptance-verify.ps1`; no adjustment made by a movement; every profile version has its change request; the missing-effect counter has no sample; the missing-agency counter has no sample.<br>• **The cycle and settlement stacks,** fresh: `AcPay59FullCycleTests` and `AcSep64FinalSettlementTests` — no payroll result and no settlement result moves; and `AcMov73SettledMonthTests` if it lives there.<br>• **E2E:** in CI only (a page whose form lost three fields is in its tours: read which, and adapt). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-12 | **What this plan changes for older tests and checks** (each adapted with its meaning kept).<br>• **Tests that assert the old handler** (an adjustment per transfer, `BaseSalary` raised by the amount, the marker's text; `Phase3Tests`, `Pay003ReconciliationTests`, `Syr008MovementRegimeTests` and what P-3 found): each asserts the new truth — one version through the applier, no adjustment — or, where it tested the regime code's change, that the regime changes in that version.<br>• **`Int003ProcessSagaTests` and `Fun003MovementsSagaIntegrationTests`:** the saga's messages carry the new members; Payroll's party is exercised with the real service where the test's meaning needs it, never with a stub that applies an amount.<br>• **Tests and acceptance classes that execute a transfer with `salaryChange` in the form** (AC-06, AC-MOV-72, AC-IAM-50, the E2E tours): the form has no such field; a class that needs a pay effect names a target grade.<br>• **`ContractsTransferExecutedConsumerTests`, `HRCoreTransferExecutedConsumerTests`, the directory's:** the new version of the event; none read an amount.<br>• **`PayProfileWritersTests`, `Rel004CompatibilityTests`, the publisher inventory's test, `Ops069ConsumerTenantBindingTests`, `ProductionWiringMatrixTests`, the policy and scope guards, `AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests, `Pay059PayrollMonthsRegistryTests`:** follow the removed handler, the new consumer, route, policy, scope, classes and months.<br>• **The seeds** that make adjustments or impacts for a movement (`DemoMovementsSeeder`, Payroll's demo seed): they obey the new rule — no adjustment from a movement; `scripts/acceptance-verify.ps1` follows if a count moves.<br>• **The server checks** that read adjustments or impacts by a movement's marker, and the picture tool's values that count them: adapted, their meaning kept. |
| P-13 | **The demo server's facts.**<br>• **This release changes there:** a migration in `payroll_db` (the effects' table and its index) and one in `hr_movements_db` (the target grade, the stored estimate, the read model's columns), with no data step; Payroll's, HR.Movements' and the other services' images (the shared contracts); one new service scope in the realm through the reconcile. No row of the demo's data is changed by the release.<br>• **Before the deploy, from P0's numbers:** the list for the owner (0.4) is final — on the demo there is no executed transfer, so it may be empty for transfers; activated secondments and what `SecondmentAllowancePercent` paid them are counted.<br>• **Payroll's picture** just before the deploy, and after it: no checksum of a run, a line or a profile moves by the release itself.<br>• **The picture** (`-Baseline -DeployTag <tag>`): `__EFMigrationsHistory` of the two databases moves by this plan's migrations, and the realm's tables by the reconcile's change; nothing else moves by the release itself. `-Compare` after the checks says what moved, declared or not.<br>• **This plan's checks are read-only.** |
| P-14 | **The demo server's deploy** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** the release branch is pushed (P6), and the running tag is on `origin/main` (`git branch -r --contains 9aa0aade1d53`).<br>• **Backup first, by the backup service:** `docker exec hrm-backup backup-now`, then the catalog's last line (`ok`, a `verified` snapshot — note its id) and `verify-backup-catalog.sh`. No manual dump.<br>• **The disk:** at least 15 GB free before the pull; below that, remove unused images of release tags older than the running one — never the running tag's or the previous one's, never Seq's volume, never a backup.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-73 -f action=build`, find its run, and wait in short polls (about 11–15 minutes). 18 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`; again at once if the pull is reset or it stops at `keycloak-reconcile`. Then every container running, the readiness, the migrations applied, the reconcile's changes as expected, the smoke.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `9aa0aade1d53` from GHCR. **Under the older images a transfer executed with an amount doubles again,** and a movement executed under them has no effect row: the note says so, and that after a rollback no transfer with a pay difference is executed until the forward deploy. The new tables and columns stay, unused. Record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: roll back, prove the demo works, and record the downtime. |
| P-15 | **The evidence, the documents, and the merge.**<br>• **Nothing under `acceptance-evidence/` is committed by this plan,** and the sixteen cards' lines are not touched. AC-MOV-73's evidence of record is the folder `AC-MOV-73` in the artifact of the PR's last green run, and then of `main`'s first full green run after the merge: name both runs in the final report.<br>• **The documents:**<br>&nbsp;&nbsp;– `docs/PAYROLL_SALARY_CHANGE.md` §13: the transfer moved to the applier — the one point of application, the rule of the base, the date and the pending difference, the compensation; what the promotion will do the same way (PLAN-74);<br>&nbsp;&nbsp;– `docs/FUN_003_EXCEPTION_PATHS.md`, `docs/FUN_003_RECONCILIATION_CHECKLIST.md`, `docs/FUN_003_VERIFICATION.md`: the estimate, the execution without amounts, the manual exception, the read model;<br>&nbsp;&nbsp;– `docs/EVENT_PUBLISHER_INVENTORY.md`: the contracts' new versions and the new event;<br>&nbsp;&nbsp;– the «الحالة» lines of G-MOV-04, G-MOV-12 and the Payroll part of G-MOV-07 in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`, and the transfer's line in `docs/PAY_001_GAP_STUDY.md` — each naming the run;<br>&nbsp;&nbsp;– the cards FUN-003 and PAY-001: their evidence lines name what is now live; their status follows the closure rule, and the owner's signature is his;<br>&nbsp;&nbsp;– `docs/OPS_VPS_SINGLE_HOST.md`: what this plan left on the server and the rollback note.<br>• **Merge, by you, only after green checks:**<br>&nbsp;&nbsp;1. Push the release branch **once**, in P6, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P7) beside it.<br>&nbsp;&nbsp;2. Only when every check is green: `gh pr merge <n> --merge`, in the same turn.<br>&nbsp;&nbsp;3. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it. If the fix changes an image the demo runs, build and deploy that head.<br>&nbsp;&nbsp;4. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>&nbsp;&nbsp;5. **After the merge, `main`'s full run:** if it fails on a scenario — yours or an older one — fix it through a small PR from `main` (`fix/…`), waited for and merged the same way, and record it.<br>**Never** push to `main` directly, force-push, or commit evidence. |
| P-16 | **No regression of PLAN-25, PLAN-36..72, FIX-CAREERS-REF and DEMO-PAY.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs;<br>• **the payroll and the settlement:** every existing payroll result and settlement result, unit for unit — the full cycle (AC-PAY-59), AC-21's determinism, AC-SEP-64;<br>• **the applier's earlier proofs:** the manual request by two people (AC-IAM-53, the `Iam053…` tests), the contract's activation (`ContractActivatedConsumerTests`, PLAN-55's versions), the frozen run's snapshot (PLAN-56);<br>• **the movements' earlier proofs:** PLAN-72's gate, guard and constraints (`Mov072…`, AC-MOV-72), the approver's reach (AC-IAM-50), the regime pack (`Syr008MovementRegimeTests`), the publishing order (`Msg040MovementsPublishOrderTests`, AC-MSG-40a), AC-06;<br>• **PLAN-71's:** the leave ledger; **PLAN-69's and PLAN-68's rules:** the roles and the guards, the consumers' list, `ThrowOnMissingTenant` on the test stacks, the SQL guard and the fixtures' index, `VpsCheckWriteDeclarationArchitectureTests`; **PLAN-70's:** the backup's health, the stage `prodlike-restore`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `ScriptInvocationArchitectureTests`, `AcceptanceSkipPatternArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`, `V1DocTruthValidatorTests`;<br>• **the scripts:** the validate scripts of PLAN-50..64 and `ux067`, `syr001`, `syr003`, `pol049`; `scripts/vps/lint-compose.ps1`; `scripts/int037-wiring-check.ps1`; `scripts/v1-doc-truth-validate.ps1`. |

## Scope boundaries

**Out of scope** (from the plan):
- **The promotion itself and its consumer:** PLAN-74 (MOV-C).
- **Allowances, and a movement's inputs to payroll:** PAY-G (wave 2B).
- **Paying the retroactive differences:** PAY-H (wave 2B). This plan records them.
- **The effective date's field on the transfer form, the daily job and the establishment:** MOV-D (wave 2B).
- **The whole saga and the compensation of every party:** MOV-E (wave 2B). This plan makes Payroll's party undo its own change.
- **A secondment's or a loan's pay treatment in law:** D-MOV-6 waits for the legal decision.
- **Correcting what was applied twice before this plan:** the owner's decision, by a manual request.
- **The demo's posture, the dated obligations, the signatures, the cards' closure.**

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/` (the list for the owner among it: its numbers go into the report);
- a generated env file; another task's prompt or progress file; a helper of the local image builds or of the push;
- test-rewritten `testdata/*/out/*.json`, or **anything under `acceptance-evidence/`**;
- a screenshot or any other image;
- any secret, token or password (templates keep their placeholders), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, FIX-WF46J's PR, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- **write a pay profile outside the applier,** or make a `PayrollAdjustment` from a movement — an amount or a zero line;
- **let the final event apply anything,** or leave a second path to the applier from a movement's message;
- **rely on a marker or a check in memory for idempotency;** apply before the request's row is won;
- **apply an amount somebody typed:** from the execution's form, from a free impact, from an earlier-version message, from the stored estimate without computing again;
- **lower a base by a transfer,** apply an allowance, or pay a secondment;
- **pay a retroactive difference,** or change a settled run, its lines or its snapshot;
- **overwrite a later change with a compensation,** or undo what the request did not do;
- **correct, reverse or repay anything that was applied before this plan** — on the demo or anywhere — without the owner's decision;
- change an existing payroll or settlement result;
- widen the grades' lookup policy, or let a caller other than HR.Movements read the estimate;
- remove a member from a message contract, or change one's meaning;
- widen a policy, a scope or a role to make a page or a test work; show a salary outside the caller's scope, or write one into a log;
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it;
- hide a product defect: a failing claim stays `Fail` with its owner;
- write SQL in a scenario script, or a fixture the index does not list;
- write a signature, mark a card «Done», touch the sixteen cards' lines, or commit evidence;
- renew an exception or move a date; do the demo's posture switch;
- add a CodeQL baseline entry, a gitleaks entry, a row to any ceiling list or allowlist, or shrink a ratchet;
- on the demo: add a realm user, write a Keycloak user, run anything inside the Keycloak container, execute a transfer or activate a secondment, write outside a check's declared scope, or delete a backup;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers, volumes or build folders; change the machine's DNS or Docker settings;
- print a password or a token, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, or delete a CI step;
- leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4). The plan file's absence is not one.
- **The applier cannot take the unit or the regime into a system change** without changing PLAN-53's or PLAN-55's design for the manual request or the contract's activation: name what breaks and the options.
- **Applying a movement's change would alter an existing payroll or settlement result** (a run already settled, a snapshot, a settlement) — as opposed to a later, open month.
- **The base's rule of P-5 cannot be computed from what the grades' tables hold** in the lab or on the demo (no scale value, an employee without a grade in a way the rule cannot read): name the case, with nothing changed.
- **A required class of an earlier plan turns red** on this branch for a reason this plan cannot fix without changing that plan's design (its owner named). A class that leaned on the old handler or on the execution's amounts is this plan's to adapt.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-14).
- **Port 22 is still blocked when P7 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and the rollback does not bring the demo back.

Not a stop: finding that something was applied twice before this plan (it goes on the list for the owner); the network going down; the disk filled by the other project; a test host crashing under load. Record each, wait, and go on.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process and read the power, the network, the disk and the load (P-2). Check the Preconditions.
2. `git switch -c feature/plan-73-mov-financial-effect origin/main`. Bring in PLAN-72's merge note, the plan file if it is anywhere, and this prompt file (P-1).
3. **The baseline** (P-3): the reproduction's tests first, then the readings. Two read-only subagents may take the writers and readers, and the saga's paths.
4. If port 22 is blocked, record it, and take the demo's readings at the start of P7.

Commit: `chore(mov073): baseline — the doubled pay effect reproduced on PostgreSQL, what movements wrote to pay on the demo and in the lab, every writer of a profile from a movement, the applier's rules for a system change, how a month reads versions`.

## P1 — One point of application, through the applier (§1, §2; P-4, P-5)

- **`MovementPayEffect` and its index, `MovementPayRules`, `MovementPayEffectService.ApplyAsync`, the applier's unit and regime, the two party consumers as the only callers, the final events checking only, the old handlers and commands removed, the secondment's «no change», the architecture test.**
- **Tests:** `Mov073PayRulesTests`, `Mov073PayEffectServiceTests`, `Mov073SingleApplyArchitectureTests`, `PayProfileWritersTests`; the applier's own suites with the new members; `Mov073TransferPayEffectPostgresTests` as `payroll_app` (P0's reproduction now with the right numbers; twice; twice at once); the migration as the migrator.

Commit: `feat(mov073): a movement's pay effect is applied once, by the saga's party step alone, through the salary-change applier — one dated version with the source and the request as its reference, one row per request under a unique index; the final event checks and never applies, and a movement makes no one-off payment`.

## P2 — The contracts, the date applied from, the pending difference, the compensation (§2, §1; P-5, P-6, P-7)

1. **The contracts' new members and versions, the earlier version's handling and its counter, `IMovementPayEffectApplied`, the publisher inventory.** Tests: `Rel004CompatibilityTests`, the inventory's test, an earlier-version message through each consumer.

   Commit: `feat(mov073): movement messages carry the decision's date and the target grade — added members, earlier versions still accepted with their amounts ignored and counted; Payroll announces what it applied`.
2. **The date's rule, the pending amount, its report and page.** Tests: `Mov073PayRulesTests` (a settled month, a part of a month, several months, rounding), the report's policy and scope.

   Commit: `feat(mov073): a transfer dated in a settled month applies from the first open month, and the difference is recorded as pending in a report — never paid here`.
3. **`CompensateAsync` and its four cases.** Tests: `Mov073CompensationTests`, and on PostgreSQL.

   Commit: `fix(mov073): a compensated transfer undoes its own pay change, once — and refuses by name when the profile was changed again since`.

## P3 — The estimate before the approval, the execution without amounts (§3; P-8, P-9)

- **The target grade on the request and its pages; Payroll's routes and their policy, the wiring and the scope; the client; the estimate stored with the approval and shown in the panel; the execution's form without amounts and the comparison at the execution; the free impact's `Create` removed; the read model's consumer.**
- **Tests:** `Mov073PreviewTests`; the routes' policy as real service tokens (HR.Movements passes, every other client and every user is refused); the approval with and without a target grade, with the estimate unavailable, with a result outside the bounds; a forged field at the execution; the 404; the consumer twice; the interface, policy, scope, approver-reach and wiring guards.

Commit: `feat(mov073): the approver sees the pay effect before he decides, and nobody types it — the estimate is computed by Payroll from the target grade, stored with the approval and recomputed at the execution; the free financial impact and the execution's amount fields are gone`.

## P4 — AC-MOV-73, the older tests, the server checks, the documents (P-10, P-12, P-15)

1. **Every test, class, seed and check of P-12 adapted.**
2. **`AcMov73FinancialEffectTests` (and `AcMov73SettledMonthTests` if needed), their entries in the months' registry, `ci-scope.json`, `ac-ownership.json`; `AcMov73VpsChecks.cs`.** Before the first stack, **the reference check** (one read-only subagent) of the classes' paths, fields, texts and personas against the source.
3. **The documents** of P-15, as far as they can be written before the server phase.
4. **Tests:** `AcceptanceCiScope`, `CiStepsParity`, QA-066's, `Pay059PayrollMonthsRegistry`, `scripts/pay059-validate.ps1`; then the unit suite whole.

Commit: `test(mov073): AC-MOV-73a..f; the tests that asserted the doubled effect or typed an amount at the execution assert the one version through the applier`.

## P5 — The local stacks, then the independent review (P-11)

1. **The image build** (P-2). Check the power, the network, the disk and the load. Record each stack's time to ready.
2. **P-11's order,** each stack ending with its checks.
3. The validate scripts of P-16, `down -v`, and the committed evidence restored.
4. **The full Testcontainers step on the host,** with CI's filter, read to its end line.
5. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan if present, and the diff, and hunts for:
   - **a second application that survives:** another consumer or handler that reaches the applier or a profile, a retry that passes the row, two deliveries at once, a resume that sends a different key, a redelivered compensation;
   - **money written outside the applier:** a field assigned, an adjustment made, a seed, a migration; a version without its change request;
   - **an amount nobody approved:** a path from the form, the free impact, an earlier-version message or the stored estimate to what is applied; an approval that passes without its estimate;
   - **a wrong number:** the base lowered, the bounds skipped, the rounding, a part of a month, the pending amount's months, a date before the current version, the wrong first open month;
   - **a settled result touched:** a run, a line or a snapshot changed by a backdated version;
   - **a compensation that harms:** a later change overwritten, a reverse applied twice, a reverse dated wrongly;
   - **the messages:** a member removed or re-meant, a consumer of the earlier version broken, an acknowledgement published outside its work's save, an event published twice;
   - **a leak:** a salary in a log line, an estimate readable by another caller or outside the page's scope;
   - **an older test whose meaning was lost** in its adaptation; a weakened test; a product defect hidden as a test change;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests; rebuild only the images a fix reaches, and rerun only the classes the fixes touch.

Commit: `test(mov073): the production-like, cycle and settlement stacks with the pay effect through the applier, the classes that move employees before and after it; review fixes`.

## P6 — `main`, the local gates, the release branch, the PR (P-15)

1. **`main`:** if `origin/main` moved, merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, `steps.json`, `payroll-months.json`). Rerun the guards and the classes the merge touched. Commit only if the merge needed fixes: `fix(mov073): main merged, conflicts resolved`.
2. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P5's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror`;
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
3. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-73` from `main` (`--no-ff`).
   2. Write `reports/plan73-pr.md` (short), and commit it before the pre-push check compares HEAD.
   3. `git push -u origin release/plan-73`
   4. `gh pr create --base main --head release/plan-73 --title "PLAN-73: a movement's pay effect, applied once — one point of application, through the salary-change applier" --body-file reports/plan73-pr.md`
4. **Start waiting** for the checks («Waiting»), and begin P7 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read whole and fixed at once (P-15). The stage limits are looked at again after the first runs.

## P7 — The demo server (P-13, P-14), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-14's condition; read the disk on this machine too.
2. **The backup by the service,** verified, its snapshot's id noted. Take the picture's baseline and Payroll's picture (P-13), and read the demo's numbers again against P0's.
3. **The disk, the GHCR build of `release/plan-73`, then the deploy** (P-14). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **The numbers:** the migrations applied, the index present, the reconcile's changes, Payroll's picture unchanged.
5. **Then check**, with evidence in `artifacts/plan73/vps/` (summarised in the final report, never in `acceptance-evidence/`), with nothing heavy beside the suites:
   1. **The release:** the running tag, every container running and healthy, no migration pending, `backup-nightly` OK.
   2. **Every server check, class by class** — the 129 older ones and this plan's — with the demo's host names and `VPS_TARGET_IP` set; the browser tours one at a time; the checks that flicker from this machine or from RabbitMQ's health flag rerun alone; after AC-OPS-39f, every container running. The known items are recorded as PLAN-72 recorded them.
   3. **The picture again** (`-Compare`): nothing moved by the release but its migrations' lines and the realm's change.
   4. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green (`backup-offsite` warns, as before).
   5. Their table — class, result, time — goes into the final report.
6. **If anything fails and cannot be fixed in the turn:** roll back as P-14 says, prove the demo works, and record it. A fix to a server check found here goes onto the release branch (P-15), and the check is rerun.

No commit of server evidence: its summary goes into the final report (P8).

## P8 — The merge and the final report

1. **The merge (P-15), when every check of PR `release/plan-73` is green:** `gh pr merge <n> --merge`, in the same turn. Then `git switch main; git pull --ff-only`.
2. **`main` after the merge:** the push's run, and the next full run — the nightly one if it starts while you work, or a manual one (`gh workflow run ci.yml --ref main`) if the session would otherwise end without it. Wait for it in the turn; a failure in it is handled as P-15's point 5 says; name the run in the report with AC-MOV-73's result in it.
3. **`reports/plan73-final-report.md`** (English), with these sections:
   1. **For the owner, first:**
      - **what was applied twice or wrongly before this plan** (0.4): by agency, the counts and the amounts, what of it was paid in a posted run — and that nothing was corrected: a correction is his decision, by a manual request;
      - **what changes for the people who use it:** the executor types no amount; the approver sees the estimate; a difference the grade does not justify goes by a manual request of two people; a secondment pays nothing from a movement (and what the setting used to pay);
      - **the base's rule** as built (it never falls by a transfer), for him to confirm;
      - the pending retroactive differences, if any exist after the tests, and that they wait for PAY-H.
   2. Summary per phase.
   3. Commits.
   4. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   5. **The baseline:** the reproduction's numbers, the data's inventory, the writers and readers, the applier's rules as read, how a month reads versions.
   6. **One point of application:** the row and its index, the service, the two callers, the final events, what was removed, the architecture test.
   7. **The effect:** the rule of the base with worked cases, what the applier gained, the date's rule and which reading decided it, the pending amount with a worked case, the report.
   8. **The compensation:** its four cases.
   9. **The contracts:** each new member and version, the earlier version's handling, the new event.
   10. **The estimate and the execution:** the target grade, the routes and their policy, the stored estimate, the comparison at the execution, what left the form, the read model.
   11. **AC-MOV-73a..f:** each with its evidence.
   12. **Older tests, seeds and checks adapted,** each with what it proved before and proves now.
   13. Unit, architecture, integration and acceptance results; the PR's run and `main`'s full run.
   14. **The server:** before and after, the backup's snapshot, the migrations, the reconcile, Payroll's picture, the table of every server check, the picture's comparison, the rollback note.
   15. **Product defects found,** each with its owner plan; what was seen for PLAN-74 (the promotion through the same service), PAY-G (allowances, the secondment's setting), PAY-H (the pending differences), MOV-D (the effective date) and MOV-E (the other parties' compensation).
   16. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the image build, each stack, each acceptance run, the GHCR build, the deploy and the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 73`.
   17. **A readiness note for PLAN-74:** what the promotion can rely on (the service, the row, the rules, the estimate's route, the compensation), and what it must add.
4. **The documents** of P-15. The report and these documents reach `main` in the PR; what is known only after the merge (the merge commit, `main`'s run) goes into the merge note.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR's link, each check's result, the merge commit and `main`'s runs in `reports/plan73-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-73-merge-note`, as the plans before did. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID, and remove your holding containers (P-2).

## Definition of done

- **No path in Payroll changes a base, a grade, a unit or a regime from a movement except the applier,** and the final event applies nothing.
- **A message delivered again changes nothing,** by a unique constraint in the database; a compensation undoes its own change once.
- **No free entry of a pay effect:** the execution's form has no amount, the free impact's page is gone, and the approver sees the estimate that is stored with his approval and computed again at the execution.
- **No one-off payment from a movement, no allowance, no pay for a secondment;** a retroactive difference is recorded and not paid.
- **The list of what was applied twice before this plan is in the report for the owner;** nothing was corrected.
- **AC-MOV-73a..f = Pass** in the PR's run and in `main`'s full run; the server's checks pass.
- **Every existing payroll and settlement result is unchanged,** and the older classes keep their meaning (P-16).
- **The «الحالة» lines** of G-MOV-04, G-MOV-12 and the part of G-MOV-07 are updated.
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- **what the owner must do, first** — nothing, or what only he can decide; and what was applied twice before this plan, with its numbers;
- what was wrong, in plain words, with one example in numbers (a difference of 50,000 before and after);
- how a transfer changes pay now: who chooses the grade, what the approver sees, what the executor no longer types, and the exception's path;
- the rule of the base, and that a transfer never lowers it;
- the date: what happens to a transfer dated in a month already settled, and the pending differences;
- a message that arrives twice, and a transfer that is rolled back;
- secondments: that they pay nothing from a movement, and what changed;
- the demo: the release, the server checks;
- AC-MOV-73's result;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR's link;
- the path of the final report.
