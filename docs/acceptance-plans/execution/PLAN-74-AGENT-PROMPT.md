# Task: PLAN-74 — A real promotion: the grade from its source, eligibility from the legal pack, and one effect in Payroll and in HR.Core (MOV-C)

The deliverables:
- **The current grade comes from Payroll,** never from what a user types: the request carries the two grades by their codes in the salary scale.
- **Eligibility comes from the employee's service regime in the legal pack:** the time in the grade, and a vacant funded position in the target grade where the regime asks for one — with a place where PLAN-76 adds its check of sanctions.
- **The position is held at the approval and occupied at the execution,** and released by a rejection or a cancellation.
- **One effect, once, in both systems:** Payroll changes the grade and the base through the applier on the decision's date (PLAN-73's service, its row and its rules); HR.Core keeps the grade in a structured record.
- **A promotion and a delegation («ندب») can be rejected and cancelled,** each with a stored reason.
- **A list for the owner** of the promotions executed before this plan — which changed nothing — and no automatic effect for them.
- **The demo server** runs it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks (P-16).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions inside this plan**: every decision is taken (see «Decisions»).

**Why this plan exists** (G-MOV-05 and the promotion's rules of G-MOV-15 in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`; the cards FUN-003, PAY-001 and EST-001):
- **A promotion is «منفَّذ» and nothing changes.** PLAN-40 made the event arrive; its meaning is still empty:
  - **HR.Core** appends a line of text to the employment record's `Notes` (`PromotionExecutedConsumer`); `EmploymentRecord` has no grade;
  - **Payroll** does not consume `IPromotionExecuted` at all: the employee's grade and base stay as they were;
  - **the establishment** does not move: no position is taken, none is freed.
- **The grade in the request is a number a user types** (`PromotionRequest.FromGrade` and `ToGrade`, two `int`s), while Payroll knows a grade by its code in a dated salary scale (`PayGrade.GradeCode`), and a funded position carries the same code (`FundedPosition.GradeCode`). Nothing ties the typed number to either.
- **The legal rules are loaded and unused:** `ServiceRegimePromotionRules.ValidatePromotion` checks the decision's reference and that the target number is not lower. The pack's `min_tenure_months` and `requires_vacancy` (24 months and a vacancy for `law50` and `law53`) are read into `PromotionRule` and asked by nobody.
- **A promotion and a delegation cannot be rejected or cancelled:** their controllers have `Approve` and `Execute` (and the delegation's `Close`) only. `DelegationRequestStatus` has no rejected or cancelled state.
- **A delegation leaves a line of `Notes` in HR.Core too,** and HR.Core never learns that it ended.
- **The tool exists:** PLAN-73 built `MovementPayEffectService`, its one row per request, its rules for the base, the date and the pending difference, and the estimate before an approval — for transfers. The applier's source `Promotion` has had no user since PLAN-53.
- **PLAN-76 (sanctions) builds on this:** it adds «a sanction in force blocks a promotion» to the eligibility built here.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..73 ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-73 is merged** (Preconditions).
- **Other tasks' work is theirs:** FIX-WF46J's PR #68, if still open; the owner's local branch `fix/candidate-notifications` (CANDIDATE-NOTIFY, postponed) and its files; the merged fix branches. Never touch them. If a session of any is running, `BLOCKED:`.
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one.

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the empty promotion reproduced by a test, the data's inventory, how grades are known in each service, how a position is taken and freed today, what PLAN-73's service gives a promotion;
  - **the grade from its source** (§1, P-4);
  - **the eligibility and the position's hold** (§2, P-5, P-6);
  - **the effect in both systems, once** (§3, P-7, P-8, P-9);
  - **the rejection and the cancellation, for both movements** (§4, P-10);
  - **AC-MOV-74a..f** (P-11);
  - **what this plan changes for older tests and checks** (P-13), each with its meaning kept;
  - **the demo server** (P-14, P-15).
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **The plan file may be absent, and that does not stop you.** The wave-2A plans were given to the owner as a package and were not in the repository when PLAN-68..73 ran; the prompt served as the specification. The same holds here (P-1).
- **Payroll applies from a saga's party step, not from the final event.** The plan has a new Payroll consumer of `IPromotionExecuted` apply the change. PLAN-73 established — and `Mov073SingleApplyArchitectureTests` enforces — that a final event applies nothing and that only a party step reaches the service; and a refusal inside an event's consumer would leave a promotion «منفَّذ» with no change of pay, the defect this plan removes. So the promotion's execution starts a small saga with Payroll as its one party, modelled on the secondment's; the final event is published when Payroll has acknowledged (P-7). PLAN-73's own readiness note asks for exactly this.
- **The grades are carried by code, not by `PayGradeId`.** A grade's id belongs to one version of the salary scale; PLAN-73 carries the code (`TransferRequest.TargetPayGradeCode`) and takes the grade in force when the new version starts. The request stores `FromGradeCode` and `ToGradeCode`; Payroll's row keeps the ids it resolved (P-4).
- **«Higher» is defined by Payroll:** `PayGrade` has no rank, and the old numbers run against the codes (the demo's `G1` is the highest grade; `ValidatePromotion` asks for a larger number). A target grade is higher when its scale value is above the current grade's in the scale in force (P-4).
- **A promotion changes the grade.** A request that names the employee's own grade — a step («مرتبة») alone — is refused at its creation: this plan computes no pay for a step, and the periodic raise inside a grade is PAY-E's (wave 2B). Its text names the working path: a manual salary-change request by two people (P-4). The step stays an optional number that HR.Core records.
- **Eligibility is measured on the decision's date,** not on the day of the click: the time in the grade is counted up to the promotion's effective date (P-5).
- **The position's hold travels through the outbox,** in the approval's own transaction, and HR.Core confirms or refuses it; a synchronous write into another service from inside the guard's transaction could leave a hold with no approval (P-6).
- **The execution also frees the position the employee held:** the plan occupies the target and does not say what becomes of the old one. An employee holds one funded position (P-6).
- **One definition of «a free position»** for recruitment, for a reinstatement and for a promotion: a position held for a promotion is not free for a requisition, and the reverse (P-6).
- **There is no `HR.Movements.Application` project:** the eligibility's rules are pure code in `HR.Movements.Domain/Services/`, and what calls other services is in `HR.Movements.Infrastructure/Services/`, as PLAN-72's eligibility is.
- **No new scope in the realm:** Payroll's grade answer joins PLAN-73's preview routes under `PayrollMovementPreviewS2S`, and HR.Core's vacancy answer joins PLAN-72's eligibility under `HrCoreMovementEligibilityS2S` — each for HR.Movements alone already. The hire date for D-74-1's fallback comes with that eligibility answer; the service-record policy (HR.Contracts and Payroll) is not widened.
- **`DelegationRequestStatus` gains its missing states,** and HR.Core learns a delegation's end by a new event `IDelegationEnded`: a structured record that never closes would be wrong from its first cancellation (P-9, P-10).
- **An executed promotion is not cancelled here.** Undoing a promotion that took effect is a new decision, not a button; the saga's own cancellation — before the execution completes — undoes Payroll's change by PLAN-73's compensation (P-10).
- **An open request recorded before this plan has no grade code:** it cannot be approved or executed; it can be cancelled (now possible) and recorded again. They are listed for the owner (P-4).
- **The backup before the deploy is the backup service's own run** (P-15).
- **No evidence is committed** (P-16), as in PLAN-69..73: the sixteen cards that wait for the owner's signature cite run 48211888199.
- **Local runs cover what this plan touches;** the full suite runs in CI (owner, 2026-11-06).
- **The work is pushed and merged by you** (P-16).

**Standing owner instruction on merges** (PLAN-38 to PLAN-73): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-16).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.**

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan74-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan74-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan74-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the baseline's reproduction and readings;
  - the image builds (the migrator's apart) and the stack starts;
  - each acceptance run: this plan's class (both runs), the classes that move employees or take positions before and after it, the cycle and settlement stacks, the reruns;
  - the GHCR build, the deploy, the server checks, and every GitHub Actions run — the PR's and `main`'s.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validators' reports) under `artifacts/plan74/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan74/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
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
  - every check green → merge (P-16), with no question to the owner;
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

You are a senior engineer of HR and payroll systems for the public sector, where a promotion is a dated legal decision with conditions, a place in the establishment and a change of pay:
- **career rules from a legal pack:** a condition read from the regime's own entry, a refusal that names the rule, its measure and its source, a hook for a rule that a later plan adds;
- **establishment control:** a funded position that is vacant, held, occupied or frozen; one definition of «free» for every reader; a hold that cannot be orphaned; an employee in one position;
- **pay profiles as dated versions:** a change through one applier with its source and reference, an estimate shown before the approval and recomputed before it is applied, a difference owed and not yet paid;
- **sagas with parties:** a command to a party, its acknowledgement or fault, a timeout, an intervention, a compensation that undoes exactly what was done, a final event that informs and does not act;
- **idempotent consumers:** one row per business key under a unique constraint, a message delivered twice or twice at once;
- **message contracts that evolve:** an added member with a default, a schema version, a consumer that accepts the earlier version and counts it;
- **service boundaries:** a fact asked of the service that owns it, through a service-only route for one caller; a write in another service through the outbox;
- **multi-tenant work under enforced row-level security:** consumers bound to an agency, tests as the application role, a migration as the migrator;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here), bash and SQL.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), and you operate the demo server through `ssh hrm-vps`, as PLAN-36..73 did.

**Where things stand** when this prompt was written (2026-12-16):
- **`main` is `e383b5c6`:** PLAN-73 merged through PR #79 at 2026-12-16T03:54Z.
  - **PLAN-73's merge note is the local branch `docs/plan-73-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan73-final-report.md` (§1, §4, §6–§10, §12, §14–§17).
- **What PLAN-73 left that this plan builds on** (Payroll is under `src/Services/Payroll/`):
  - **`MovementPayEffectService`** (`Payroll.Application/Features/Movements/`): it claims the request's row first (`MovementPayEffect`, unique on the agency, the movement's kind and the request), plans, compares with the approved estimate, stages **one** system change through the applier (`StageSystemChangeAsync`), publishes `IMovementPayEffectApplied` and saves once — in the consumer's transaction, with the party's acknowledgement. `MovementPayEffectKind` has `Transfer` and `Secondment`;
  - **`MovementPayPlanner`** and **`MovementPayRules`** (`Payroll.Domain/Services/`): the new base is the larger of the current base and the target grade's scale value, never lower, refused outside the target grade's bounds; the version starts on a month's first day, after every month settled for the employee; the rest is a pending retroactive difference, recorded and never paid (the report «الفروق الرجعية المعلّقة»);
  - **the compensation's four cases** (nothing to undo; one reverse change; refused by name when the profile changed since or a month is settled; a second one does nothing);
  - **the estimate:** `MovementPayPreviewInternalController` (`api/internal/movement-pay-preview` and `/grades`) under `PayrollMovementPreviewS2S` — scope `payroll.movement-preview`, client `svc-hr-movements` alone; HR.Movements' `MovementPayEstimateClient` (5 s, no cache; a failure refuses); the estimate stored with a transfer's approval (`TransferRequest.PayEstimateNewGradeCode`, `PayEstimateNewBase`, `PayEstimateStartsFrom` and their neighbours) and compared at the execution;
  - **the architecture test** `Mov073SingleApplyArchitectureTests` (M1–M4): only the party consumers reach the service; only the service names its source; no movement makes a `PayrollAdjustment`; a final event's consumer applies nothing;
  - **the read model** in HR.Movements (`MovementPayEffectAppliedConsumer`): what Payroll applied, per request.
- **What the earlier plans left:**
  - **PLAN-72:** one guard (`MovementConflictGuard.ExecuteAtomicAsync(decision, prepare, apply)`) for every opening and closing change of a movement's state — the promotion's and the delegation's `Create`, `Approve`, `Execute` and `Close` pass it; `Mov072TransitionArchitectureTests`; a promotion is open while pending or approved (`MovementConflictRules`); the exclusion constraints on the temporary movements name their open states by number; the employee's eligibility (`IEmployeeMovementEligibilityCheck`: the status from HR.Core, an open separation from HR.Contracts); the panel before the buttons (`MovementDecisionUi.PanelAsync`);
  - **PLAN-50:** who approves — the approval's policy (`HrManagementApprove` with `HrMovementsApprovalAccess`), acting on behalf, never the creator and never the subject;
  - **PLAN-40:** the promotion's and the delegation's events are staged in the outbox with the execution (`MovementExecutedEvents`, a deterministic message id, a ledger entry), and can be replayed (`MovementsMessagingRepair`);
  - **PLAN-64:** a separation frees the employee's position and a reinstatement takes one back (`SeparationHrCoreEffectsService`), through `EstablishmentService.AssignEmployee` and `VacatePosition`;
  - **PLAN-59:** `testdata/acceptance/payroll-months.json` gives every acceptance class its payroll months (its rule `seed-settled`: the seed's last posted month, read and never run — AC-MOV-73d uses it);
  - **PLAN-69:** every acceptance stack runs the applications on their `*_app` roles under enforced row-level security (RLS), with `Database:Rls:ThrowOnMissingTenant=true`; a consumer is bound to an agency or named as national (`Ops069ConsumerTenantBindingTests`, `scripts/ops069-agency-bound-consumers.json`);
  - **PLAN-70 and PLAN-68:** `docker exec hrm-backup backup-now` on the demo; every server check that writes carries `[VpsWrites]`; `scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>` before a deploy and `-Compare` after.
- **The demo server runs PLAN-73's tag `1b56b51a4c4b`** (previous `9aa0aade1d53`): your rollback target, on GHCR. The merged head differs from it by a fix to a server check (test code) and by documents.
  - **22 containers,** 18 release images; its last deploy took 594 s (pull 275 s, bootstrap 85 s, the Keycloak reconcile 42 s with three changes); the smoke 51 passed, 0 failed, 2 warnings (the off-site copy, D-OPS-5).
  - **Its database posture is `demo`** (D-69-4, the owner's). Not this plan's.
  - **Its server checks: 133** (six compare the picture with the state before the deploy and hold only right after it). In PLAN-73's pass: 125 passed (five of them on a rerun alone), six were skipped (data, or the off-site copy), and two are known failures (AC-OPS-69's roles and readiness, D-69-4). They took 2 h 19 min, and the reruns 8 min.
  - **Its Keycloak restarted once during that pass** (exit 0, by its restart policy; its 1 GiB limit is tight): the sign-in was refused for a minute, and the checks that met it passed alone. If it happens again, record it and rerun them alone.
  - **Its movements:** no executed transfer, no row in `MovementPayEffects`. Its promotions and delegations are counted in P0.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy — this plan changes Payroll's code.
- **Dated, and not this plan's:** CI turns red on 2027-01-21 (the items due on 2027-01-28) and stays red from 2027-01-24. The owner has both files. You renew nothing and move no date.
- **The sixteen cards** wait for the owner's signature, each pointing to run 48211888199. Never touch their lines.
- **PLAN-73 took 17 h 26 min** from its start (2026-12-15T10:28:30Z) to its merge:
  - P0–P4 took about 5 h; the 16 service images 26 min (one at a time), the migrator 21 min; each stack about 14 min to ready; the local CI steps about 64 min, **run twice** (the pre-push check wants the summary of HEAD itself);
  - the PR's run 70 min, green; the GHCR build 13 min 31 s;
  - **its stops, 4 h 22 min together:** the notebook powered off at the end of its battery (37 min); **1 h 38 min waiting for the owner's answer about pruning Docker's old build cache** (P-2 settles it now); the session stood still for 2 h 07 min with a stack up.
- **The owner's machine** (PLAN-53..73 progress files):
  - Linux, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last plans. Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images (16 services in about 23 min); **the migrator image through `docker compose build`** (about 20 min; retry it on NuGet connection resets; no buildx here);
  - a prod-like stack starts in 13.5–17 min; the Testcontainers step takes about 17.5 min;
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale**, and a host-side build's MSBuild nodes attach to the clone's builds: run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, run `dotnet build-server shutdown` before them and after such a failure, and stop a leftover node by its PID;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`. The browser checks launch Chromium without QUIC, probe page by page, and never run beside a build. **Never confuse the owner's containers with the acceptance stack's;**
  - **its memory:** with a prod-like stack up, about 3 GB are left;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); use the Chromium in `~/.cache/ms-playwright`;
  - **power:** read `/sys/class/power_supply/*/online` and the battery's `capacity` at P0 and before every long job; on battery, say so in the progress file and in one line to the owner, and go on — but start no image build and no stack below 30 %: say so in one line and wait for the power;
  - **another project builds on this machine:** it can fill the disk or raise the load within two hours, and its cleanup prunes unused images. Read the disk and the load before every heavy step, wait for the load to fall, never clean that project's files — and **keep each image you build held by a stopped container of your own** until the stack has used it;
  - **the network can go down for an hour or more:** a build that fails on a pull or a restore is retried when `getent hosts mcr.microsoft.com` answers again, each failure recorded with its time; nothing is «fixed» by changing DNS or Docker settings;
  - **`gh` here has two accounts.** The active one may be `omar2def`, which cannot push; the plans before pushed with the owner account's token per command, and left the active account as it was. Do the same; never print a token, never commit the helper.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`;
  - **the stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`, each with two limits (the job's, and `stage_timeout` for the step «Run the stage»; QA-066's rule): `lab-main`, `lab-rest`, `prodlike`, `prodlike-identity`, `prodlike-cycle`, `prodlike-settlement`, `prodlike-v1`, `prodlike-policy`, `prodlike-restore`, `leastpriv`, `prodlike-final` and `meta`. Each job starts its own stack, and the acceptance project runs one class at a time, in an order that changes from run to run. The `isolated` group runs each of its classes alone. The production-like main group had 130 scenarios in PR #79's run (43 min);
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it;
  - **the E2E stack is the developer stack** (administrator connections, migrations at start, the developer seed).
- **The code today** (read on `e383b5c6`; HR.Movements is under `src/Services/HRMovements/`, HR.Core under `src/Services/HRCore/`):
  - **The requests** (`HR.Movements.Domain/Entities/`):
    - `PromotionRequest`: the employee, `SourceLegalRegimeId` (HR.Core's active regime, read at the creation), `FromGrade`, `ToGrade`, `FromStep`, `ToStep` (four `int`s), `TransitionDecisionRef` (required), `EffectiveDate`, `Status` (`PromotionRequestStatus`: `Pending`, `Approved`, `Executed`, `Cancelled`), `IsCancelled`, `CancelledAt`, `CancellationReason`, `RequestedBy`;
    - `DelegationRequest`: the employee, `HostOrg` (a text), `StartDate`, `EndDate`, `Terms`, `Status` (`DelegationRequestStatus`: `Pending`, `Approved`, `Active`, `Closed`), and the same cancellation members — which nothing sets.
  - **Their controllers** (`HR.Movements.Web/Controllers/MovementsExtendedControllers.cs`): `PromotionRequestsController` (`Create` under `HrMovementsWrite`, with `PromotionRegimeValidationService.Validate`; `Approve`; `Execute` — it sets `Executed`, adds a `MovementExecutionRecord` and publishes `IPromotionExecuted` through `MovementExecutedEvents.PublishPromotionExecutedAsync`, all inside the guard) and `DelegationRequestsController` (`Create`, `Approve`, `Execute` → `Active` and `IDelegationExecuted`, `Close`). Both are central-only for a scoped user. Their form models are in `HR.Movements.Web/Models/MovementForms.cs`.
  - **The rules:** `ServiceRegimePromotionRules` (`src/Shared/HRManagement.SharedKernel/Legal/`): `GetRules(regime)` → `PromotionRule(Regime, MinTenureMonths, RequiresVacancy, BonusCode, GradeStructure)`; `ValidatePromotion`. The pack (`docs/syr/service-regimes.json`, `promotion_rules`): `law50` and `law53` 24 months, `special_banking` 36, `special_judiciary` 60, each with `requires_vacancy` true.
  - **The contracts** (`src/Shared/HRManagement.MessageContracts/`): `IPromotionExecuted` (version 1: the request, the employee, the regime, the four numbers, the decision's reference, `EffectiveDate`) and `IDelegationExecuted` (version 1). The transfer's and the secondment's saga commands are in `Commands/ProcessSagaCommands.cs`; a loan has `ILoanAssignmentEnded`, a delegation has no end event.
  - **The sagas** (`HR.Movements.Infrastructure/Sagas/TransferSecondmentStateMachines.cs`): the secondment's is the small one — its parties from `SecondmentSagaOptions.MandatoryParties`, a timeout, an intervention (`IProcessInterventionRequested`), a resume, a cancel with a compensation, a final event. A transfer stays «معتمد» while its saga runs, and HR.Movements' own `TransferExecutedConsumer` marks it executed through the guard (`Consumers/SagaSupportConsumers.cs`).
  - **Payroll's movement consumers** (`Payroll.Infrastructure/Consumers/PayrollEventConsumers.cs`): `TransferPartyConsumer` and `SecondmentPartyConsumer` apply; `TransferExecutedConsumer` and `SecondmentExecutedConsumer` check `HasEffectAsync` and count. None for a promotion.
  - **HR.Core:** `PromotionExecutedConsumer` and `DelegationExecutedConsumer` (`HR.Core.Infrastructure/Consumers/`) each append to `Notes`; `EmploymentRecord` (the position's title and code, the unit, the dates, `LegalRegimeId`, `Notes`); `FundedPosition` (`PositionCode`, `GradeCode`, `BudgetYear`, `Status` — `Vacant`, `Occupied`, `Frozen` — `OrgUnitId`, `OccupantEmployeeId`); a position is free today when it is `Vacant`, has no occupant and no requisition in `RequisitionWorkflowRules.BlockingStatuses` — a test written out in the separation's reinstatement and, by its parts, in the requisition's lifecycle; `EmployeeMovementEligibilityInternalController` (PLAN-72's answer for HR.Movements).
  - **Payroll's grades:** `PayGrade` (`GradeCode`, `BaseSalary`, `MinSalary`, `MaxSalary`, in a dated `SalaryScale`); a new hire's pay profile starts on his contract's start date (the contract's activation through the applier). The demo's scale: `G1` (1,200,000) down to `G10` (180,000).
  - **The tests:** `Mov073…` (unit, integration and architecture), `Mov072…`, `Msg040MovementsPublishOrderTests`, `Msg040ClassAPublishOrderTests`, `Msg040ReplayTests`, `DeterministicMessageIdTests`, `Iam050MovementApprovalPolicyTests`, `Iam050MovementApprovalOnBehalfTests`, `Fun003MovementsSagaIntegrationTests`; in acceptance `AcMsg40AtomicPublishingTests` (its scenario 40a inserts an approved promotion and executes it, and asserts one note in the employment record), `AcMov72ConflictGateTests`, `AcMov73FinancialEffectTests`, `AcIam50ApproverReachDelegationTests`.
  - **The personas** (`testdata/acceptance/personas.json`): `acc-a-movements` (records and executes), `acc-a-management-approver` and `acc-a-management-approver-2`, `e2e-payroll-processor`, `e2e-payroll-approver`.
- **Lessons for every plan:**
  - **Money has one writer.** A pay profile changes only through the applier, and a movement's pay only through `MovementPayEffectService`, from a party step.
  - **Idempotency is a constraint, not a marker:** a unique index on the business key, an insert that either wins or finds the earlier row, and a test that delivers the message twice — and twice at once.
  - **State and event together** (PLAN-40): a state change and its message go through the outbox in one transaction, in the order `OutboxPublishOrderingArchitectureTests` keeps. A write another service must make because of your decision is a message in that same transaction, never a call from inside it.
  - **A contract changes by addition** (REL-004): a new member with a default, the schema version raised, every consumer of the earlier version still working; `Rel004CompatibilityTests` and `docs/EVENT_PUBLISHER_INVENTORY.md` follow.
  - **A text built from data must fit its column:** PLAN-73 found a run that answered 500 because a snapshot's text overflowed 128 characters. Give every new text column its length, and test the longest value.
  - **A superuser, and a table's owner without `FORCE`, skip every policy.** Every integration test of this plan connects as the service's `*_app` role on a database the migrator migrated. A new tenant table is `ENABLE` and `FORCE` with the standard policy.
  - **A consumer needs its agency** (PLAN-69): a new consumer joins the agency-bound list, and its receipt carries its message's agency. A saga's state carries its agency too.
  - **vstest can print a summary above «Test Run Aborted».** A run counts only with its end line. Read a failing log whole, not its tail. A test host that crashes under this machine's load is rerun; it is not a result.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in the acceptance overlays.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run,** and a class may run twice on one stack. A class never relies on what another class did, and leaves nothing that changes another class's work: every class of this plan promotes employees it hired itself, into positions it made itself, and takes payroll months only from the months' registry.
  - **The clock:** a test never assumes the month it runs in. Build every date from the system's today; near the year's end a «today + N days» crosses into the next year, and a position belongs to a budget year.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57). PLAN-73's found a real defect;
    - **read a state only after the event that makes it,** within a window: a promotion's hold, its execution and HR.Core's record each arrive by a message;
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`);
    - **every value in `db-checks` comes from a query,** no tautology, no SQL write in a scenario script, a write only through an indexed fixture or the class's migrator arrangement — **and never a pay profile, a change request, an effect row, a hold or an occupancy by SQL.**
  - **The pages follow PLAN-67's rules** (`InterfaceTextGuardTests` and its ratchets): Arabic texts, the shared layout and components, no raw enum name on a page.
  - **CI builds Release, where a nullable warning is an error:** run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure, set both limits, and look again after the PR's first runs.
  - **A new rule, policy, route, consumer or status may belong in an inventory or a pinned count:** run the unit suite whole and the full Testcontainers step before the push.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation`;
    - a value whose name reads as sensitive (a salary, an account) that flows into a log fails `cs/cleartext-storage-of-sensitive-information`: log ids and counts, not amounts;
    - a log line that writes a value built from the request or a message (a reason somebody typed) is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch,** in git mode. Never write a literal that looks like a key; never rewrite history after a push.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline:** unroll the items before counting.
  - **A read-only subagent cannot write files:** it returns its findings, and you write them.
  - **The machine** (P-2): the disk (remove the fresh clone of the local CI steps as soon as they end); its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag.
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`).
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn.
  - **The local CI steps run once:** make the release branch and commit the PR's description first, then run the steps on that HEAD — the pre-push check compares the summary's commit with HEAD (PLAN-73 ran them twice, 64 min each).
  - **The commit scope carries the plan's number** (`mov074`): `scripts/plan-timing.ps1` finds a plan by it.
  - **After the merge, `main`'s full run is yours to see green.**
  - **The server:**
    - **the GHCR path:** images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **a pull that GHCR resets changes nothing:** run the same deploy again;
    - **a fix found on the server costs a build and a deploy** (about 25 minutes): prove on the local stack what the server will do;
    - **keep ssh connections few:** never poll in a tight ssh loop;
    - **run the server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`,** with the demo's host names and `VPS_TARGET_IP` set;
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated:** run the same deploy again at once. After any recreate (AC-OPS-39f among them), check that every container is running;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan74/vps/`;
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token, as the server checks do;
    - **a new server check that writes declares it with `[VpsWrites]`;** this plan's own checks are read-only;
    - **a check's helper drops an empty line:** a query that can return an empty text returns a word instead (`coalesce(…, 'none')`) — PLAN-73's one fix after its push. In a psql concatenation, `||` with a `NULL` gives `NULL`.
  - **Before the push, and before any fix pushed to the release branch:** run the unit suite and the format check; compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack; run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. Keep each document's encoding, line endings and tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year.
  - «Agency» in this prompt is the code's tenant (`TenantId`). «The applier» is `IPayProfileChangeApplier`. «The service» is `MovementPayEffectService`. «The hold» is a funded position reserved for one approved promotion. «Delegation» is «الندب» (`DelegationRequest`), not the delegation of an approval (PLAN-50).
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-74-mov-real-promotion.md` — the plan, **if it is there** (P-1). Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report. If it is absent, this prompt is the specification.
   - G-MOV-05, G-MOV-09 and G-MOV-15 in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md`; `docs/PAYROLL_SALARY_CHANGE.md` (§13 and what PLAN-73 added); `docs/EST_001_ESTABLISHMENT.md`.
2. **These reports:**
   - `reports/plan73-final-report.md` and its merge note; `reports/plan72-final-report.md` (the guard, the eligibility, the constraints);
   - `reports/plan40-final-report.md` (publishing in one transaction, the replay, the party acknowledgements), `reports/plan50-final-report.md` (the approver's reach, acting on behalf), `reports/plan64-final-report.md` (the position at a separation and a reinstatement), `reports/plan37-final-report.md` (the regime pack and its readers);
   - `reports/plan53-final-report.md` and `reports/plan55-final-report.md` (the applier, the profile's versions, the contract's activation), `reports/plan59-final-report.md` (the months' registry);
   - `reports/plan69-final-report.md` (§9 messages, §10 the stacks, §11 the guards), `reports/plan67-final-report.md` (the pages' rules), `reports/plan68-final-report.md` (§8 the fixtures, §12 the server checks).
3. **These documents:**
   - `docs/syr/service-regimes.json` (the regimes and `promotion_rules`), `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/FUN_003_EXCEPTION_PATHS.md`, `docs/FUN_003_JOURNEY_MATRIX.md`, `docs/FUN_003_RECONCILIATION_CHECKLIST.md`;
   - `docs/OPS_VPS_SINGLE_HOST.md` (the deploy, the backup service, what each plan left on the server);
   - `deploy/wiring/service-wiring.json`, `testdata/acceptance/payroll-months.json`, `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`;
   - the rows D-MOV-3, D-MOV-5, D-MOV-6, D-MOV-8, D-PAY-6, D-QA-20 and D-74-1..4 (if present) of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today» and in «What PLAN-73 left».

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, FIX-WF46J's or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-73-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-73: the merge of PR #79 is in `git log origin/main --merges --oneline -6`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the generated env files of the acceptance stacks, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included;
   - **the wave-2A package, if the owner unpacked it without committing:** the plan files `docs/acceptance-plans/PLAN-68-…` to `PLAN-83-…`, `docs/gap-study-verification/WAVE2A_REVIEW.md`, and edits to `docs/PROGRAM_COMPLETION_ROADMAP.md` and `docs/OWNER_DECISIONS_REGISTER.md` (P-1).

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only readings at the start of P8, and go on with the local phases.
5. **A GitHub account with push rights** to `omardefdev/HRManagement` and the `repo` and `workflow` scopes is signed in with `gh` (it need not be the active one; see the machine's notes). P8 starts `deploy.yml`.

## Decisions — already taken (no owner questions)

The plan's defaults stand (its table «قرارات مطلوبة قبل التنفيذ»): the owner runs this prompt with them. If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-MOV-3, the eligibility's values:** from `service-regimes.json` as they are (`law50` and `law53`: 24 months and a vacancy). They are shown on the request's page with their source.
- **D-74-1, the time in the grade:** counted from the start of the current grade — the date of the pay-profile version that entered it — not from the hire. Without a reliable date (imported data): from the hire date, with a notice to the approver.
- **D-74-2, the vacancy:** a funded position, `Vacant`, in the target grade, in the employee's unit or above it; held at the approval and occupied at the execution.
- **D-74-3, the yearly evaluation:** not a condition until the evaluation cycle exists (TBH-F, wave 3); behind `Promotion:RequireEvaluation=false`.
- **D-74-4, the base after a promotion:** the target grade's opening base from the grades' table, unless the current base is higher, which then stays (a promotion never lowers pay).
- **D-MOV-6 and D-MOV-8 (PLAN-73):** a delegation has no pay effect; a retroactive difference is recorded and not paid until PAY-H.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`. This plan commits none (P-16).

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-74-mov-promotion` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits, in this order:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-73-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #79, its runs, its merge commit, `main`'s runs after it), and say so;<br>&nbsp;&nbsp;– **the plan file, wherever it is:** on `origin/main` → nothing to do; on a branch (local or remote, or an open PR's head) → merge that branch into yours (documents only; never merge or close the owner's PR itself); uncommitted in the tree → commit exactly the package's files (Preconditions 3) as `docs(wave2a): the wave-2A plans, their review, the roadmap and the decisions register`; **nowhere → go on: this prompt is the specification,** and the final report says so in its first lines. Do not write `BLOCKED:` for it;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first;<br>&nbsp;&nbsp;– then delete `docs/plan-73-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Every commit's scope is `mov074`** (Lessons).<br>• **Never commit another task's prompt or progress file.**<br>• **One plan at a time:** no locks and no second clone (the fresh clone of the local CI steps is a tool, removed as soon as its run ends). |
| P-2 | **The machine (Linux): awake, the power, the network, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan74 --why="PLAN-74" sleep infinity`, detached. Record its PID in `artifacts/plan74/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• **The power, the network and the other project's builds:** as the machine's notes say.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images, its holding containers and this repository's build cache. Never prune, stop or remove another project's images, containers, volumes or build folders, or the owner's dev containers.<br>• **Docker's old build cache, without asking:** the owner approved pruning it in PLAN-72 and again in PLAN-73, where waiting for his answer cost 1 h 38 min. When the disk needs it, run `docker builder prune -f --filter until=24h` (the build cache only — never `docker system prune`, never an image or a volume that is not this plan's), and record what it freed.<br>• **The disk:** read `df -h /` and `docker system df` before every image build, every stack start and the deploy. Build an image only with at least 12 GB free; below that, prune as above and remove this plan's unused images first. If 12 GB cannot be reached without touching other projects' images or volumes: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it; read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; a start lost to the other project's load or to the network does not count against the three, and is recorded with its cause. No unit or solution build while a stack is up.<br>• **The images:** this plan changes HR.Movements, Payroll, HR.Core, the shared message contracts and the shared kernel — which every service carries. **Plan for one full build** when P1–P5 are in, and after the review rebuild only the images a fix reaches. One service at a time from the local base images (check they are there first); the migrator through `docker compose build`, detached, on the local base if the registry stalls. Never commit a helper.<br>• **After an image build,** check that every image the stack runs was built from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, **once, on the release branch's HEAD** (Lessons), with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why; the clone removed at once. |
| P-3 | **The baseline (plan 0.2–0.4, and what this prompt adds),** into `reports/plan74-baseline.md`.<br>• **0.2:** the build, and the plan's filters (`Promotion\|ServiceRegime\|Mov072\|Mov073\|Msg040\|Iam050Movement`).<br>• **The empty promotion, reproduced:** an integration test with the real consumers on PostgreSQL — an approved promotion executed → HR.Core's record gains a line of notes and no grade, Payroll's profile is unchanged, no position moves. Written first, red on today's code for that reason, kept as a regression test with the right outcome.<br>• **0.3, the data, read-only,** on the demo server and — on the first stack — in the lab:<br>&nbsp;&nbsp;– promotions by status, and the executed ones with their employee, numbers and date: **the list for the owner**;<br>&nbsp;&nbsp;– open promotions (pending or approved), which will have no grade code after this plan;<br>&nbsp;&nbsp;– delegations by status, and the active ones past their end date;<br>&nbsp;&nbsp;– employees with an active pay profile and no grade, and employees with no active profile;<br>&nbsp;&nbsp;– funded positions by grade, status and budget year, the ones under a blocking requisition, and employees who occupy none or more than one;<br>&nbsp;&nbsp;– **how many employees on the demo meet 24 months in their grade** by the version's date, and how many by the hire date — the difference D-74-1's fallback makes.<br>• **0.4, the grades:** whether the numbers in existing requests can be tied to a `GradeCode` at all (the demo's codes run `G1` highest to `G10`, the old rule asks for a larger number): the table, or the statement that they cannot — no mapping is invented.<br>• **How a grade is known in each service:** Payroll's scale in force and its versions; how the hire maps a position's grade to a pay grade; what marks a pay-profile version as entered by a decision, by a seed or by an import (for D-74-1's «reliable date»); how a run of versions in one grade is recognised (a transfer inside the grade makes a new version).<br>• **The establishment:** every reader and writer of a position's status and occupant; how a budget year bounds what recruitment may take; how a requisition holds a position; whether a funded position can be made through the product by the acceptance personas, and how.<br>• **PLAN-73's service for a promotion:** what the planner, the rules, the estimate's route, the compensation and the architecture test need to take a third kind; what `StageSystemChangeAsync` does with the source `Promotion`.<br>• **The sagas:** the secondment's state, its table, its support consumers, its intervention's resume and cancel, how a second start for one request is met, and what the replay (`MovementsMessagingRepair`) republishes for a promotion.<br>• **The statuses:** how `PromotionRequestStatus` and `DelegationRequestStatus` are stored, and every place that names an open state by its number (PLAN-72's constraints, `MovementConflictRules`, the server checks, the reports).<br>• **Who records, approves or executes a promotion or a delegation in the tests** — the list P-13 works through.<br>• **The acceptance class's own data** (P-11): how a hire gets `law50` as his regime; whether the product records a contract that started more than 24 months ago, and what the months' registry says for such an employee; how the class makes its positions.<br>• **The last nightly run on `main`,** and `main`'s runs after PR #79. |
| P-4 | **The grade from its source (§1).**<br>• **Payroll answers for HR.Movements** (beside PLAN-73's preview routes, under `PayrollMovementPreviewS2S`; no new scope): for an employee and a date — his grade in force (its code and name), **the day he entered it** (the start of the earliest version in the unbroken run of versions with that grade), whether that date is reliable (P-3's reading), and the grades of the scale in force that are **higher**: a scale value above his grade's. The paid base is not part of this answer: it appears only in the estimate, to the approver.<br>• **`PromotionRequest`** (migration `MOV074_PromotionGrades`): `FromGradeCode`, `ToGradeCode`, the stored estimate (as a transfer's: the new grade, the new base, the start, the pending difference, when), and the hold's state (P-6). `FromGrade` and `ToGrade` are no longer written and stay for the old rows; `ToStep` stays an optional number with no pay meaning.<br>• **The creation:** the form shows the current grade read from Payroll — read-only — and offers the higher grades as a list; nothing about a grade is typed, and a posted `FromGradeCode` is ignored (the server reads it again). Refused by name: no active pay profile or no grade («لا درجة للموظف في الرواتب؛ تُستكمل بطلب تغيير راتب أو بالاستيراد»); Payroll unreachable (no guess); a target that is not higher; the employee's own grade («الترفيع ينقل إلى درجة أعلى؛ زيادة ضمن الدرجة نفسها تُطلب بطلب تغيير راتب يدوي يعتمده شخص ثانٍ»).<br>• **At the approval and at the execution** the grade is read again: if it is no longer the request's `FromGradeCode` → «تغيّرت درجة الموظف منذ تقديم الطلب», nothing changes.<br>• **`ValidatePromotion`** keeps the form's checks (the decision's reference, the regime has rules) and takes the grades' order from Payroll's answer, not from two numbers; its old overload stays for the old rows' tests or is removed with them.<br>• **An open request without a grade code** (recorded before this plan): its page says «طلب سابق لا يحمل درجة من الرواتب؛ يُلغى ويُسجَّل من جديد»; `Approve` and `Execute` refuse it; `Cancel` works (P-10).<br>• **The pages** show the grade's code and name, never a bare number for a new request; the lists and the details of old rows show what they hold.<br>• **Tests:** `Mov074GradeMappingTests` (higher and not higher, the same grade, a grade missing from the scale in force, an old row), the route's policy as real service tokens (HR.Movements passes, every other client and every user is refused). |
| P-5 | **The eligibility (§2, D-MOV-3, D-74-1, D-74-3).**<br>• **`IPromotionEligibilityCheck`** (`HR.Movements.Domain/Services/`): one check, one named outcome — passed, or failed with the rule's name, the measure found, the measure required and the source (the regime and the pack). **`PromotionEligibilityService`** runs every registered check and returns **all** that failed, never the first alone. PLAN-76 registers its check here; nothing else needs to change for it.<br>• **`TenureInGradeCheck`:** whole months from the day the employee entered his grade to **the promotion's effective date**, against the regime's `MinTenureMonths`. Exactly the required months to the day passes; a day less fails. With an unreliable date (D-74-1): from the service's start date that HR.Core's eligibility answer now carries, and the outcome is marked «محسوب من تاريخ التعيين» for the approver.<br>• **`VacancyCheck`:** when the regime's `RequiresVacancy` is true — a free position in the target grade, in the employee's unit or above it (P-6). When false, no position is asked or held.<br>• **`EvaluationCheck`** (D-74-3): `Promotion:RequireEvaluation` is false by default and the check passes. Set to true, it fails by name («شرط التقييم مفعَّل ولا مصدر تقييم مربوط بعد») — it never passes unseen. The acceptance overlays keep the default.<br>• **A regime without promotion rules** refuses, as today.<br>• **When:** the creation shows the outcomes and does not refuse for them (a request may be recorded ahead of its date); **the approval and the execution refuse** on any failed check, with every reason. The panel (`MovementDecisionUi.PanelAsync`) shows each check, its measure and its source beside the conflicts and the estimate.<br>• **A failure to know refuses:** Payroll or HR.Core unreachable is a failed check with its own text, never a pass.<br>• **Tests:** `Mov074EligibilityTests` (the months' boundaries, a leap day, the fallback and its mark, each regime of the pack, vacancy asked and not asked, the flag both ways, several failures returned together, a registered extra check). |
| P-6 | **The position: one definition of «free», the hold, the occupancy (§2, D-74-2).**<br>• **«Free», in one place in HR.Core** (a rule every reader calls): `Vacant`, no occupant, not frozen, no requisition in a blocking status, **no hold for a promotion** — and inside the budget year recruitment itself accepts (P-3). The requisition's lifecycle and the separation's reinstatement use it, so a held position cannot be requisitioned and a requisitioned one cannot be held.<br>• **The hold** (a tenant table in `hr_core_db`, `ENABLE` and `FORCE`; migration `MOV074_EmploymentGrade` or its own): the position, the promotion request, the employee, when. **One hold per position and one per request,** each by a unique index.<br>• **HR.Core's answer for HR.Movements** (beside PLAN-72's eligibility, under `HrCoreMovementEligibilityS2S`): whether a free position exists for an employee and a grade — in his unit or an ancestor, the nearest first, then by code — and which. Read-only; the panel and the checks use it.<br>• **At the approval,** in the guard's transaction: the request becomes approved and a command to hold goes out through the outbox. HR.Core's consumer takes the nearest free position under the unique indexes and answers: **held** (the position's id and code, stored on the request) or **refused** («لم يعد في الدرجة المستهدفة منصب شاغر»). A refusal returns the request to «قيد الانتظار» through the guard, with its reason on the page. Two approvals for the last position: one is held, the other returned.<br>• **An approved request shows its hold:** «بانتظار تأكيد حجز المنصب», then the position's code. `Execute` refuses until the hold is confirmed, when the regime asks for a vacancy.<br>• **At the execution's end** (P-9): the held position becomes `Occupied` by the employee, the hold ends, and **the position he occupied before is vacated** — through `EstablishmentService`, each with its establishment log line. An employee who occupied none only takes the new one.<br>• **A rejection or a cancellation releases the hold** by a command in the same transaction; a release of nothing is a no-op.<br>• **Every one of these messages is idempotent by the request,** and its consumer is agency-bound.<br>• **Tests:** `Mov074PositionHoldPostgresTests` as `hr_core_app` (a hold, two at once for one position, a release, an occupancy with the old position vacated, a requisition against a held position and a hold against a requisitioned one, the unit's ancestors, a redelivered command). |
| P-7 | **The execution: a saga with Payroll as its party (§3).**<br>• **`PromotionStateMachine`** (beside the secondment's, its state in its own table with the agency; options `PromotionSagaOptions`, mandatory party `Payroll`): started by `Execute` through the outbox inside the guard, after the last checks (the status, the date reached, the checklist, the grade unchanged, the eligibility, the hold confirmed). The request stays «معتمد» while the saga runs, as a transfer does; a second `Execute` for a running or finished request does nothing.<br>• **The contracts** (by addition, in `Commands/ProcessSagaCommands.cs`, with their rows in the publisher inventory): `IStartPromotionSaga`, `IExecutePromotionParty` (the request, the employee, the decision's date, the two grade codes, the approved estimate, `Compensate`), `IPromotionPartyCompleted`, `IPromotionPartyFaulted`, the resume, the cancel and the timeout — the secondment's shapes.<br>• **Payroll acknowledged → the saga publishes `IPromotionExecuted`** (version 2: the grade codes, the step, the held position, beside the members it has) with the deterministic message id and the ledger entry PLAN-40 gave it. **HR.Movements' own consumer of it** marks the request «منفَّذ» through the guard, writes the execution record and completes the checklist's step — as `TransferExecutedConsumer` does for a transfer.<br>• **Payroll faulted, or the timeout:** the intervention the sagas already have, with Payroll's reason on the request's page. **Resume** sends the party's command again. **Cancel** sends the compensation (PLAN-73's four cases) and leaves the request «معتمد» with its hold, to be executed again or cancelled (P-10). Payroll is compensated whenever its step was sent, acknowledged or not (PLAN-73's finding).<br>• **The replay** (`MovementsMessagingRepair`) republishes the final event of an executed promotion in its version 2 shape from the request's row; a replay can never change pay (P-8).<br>• **`Mov072TransitionArchitectureTests`** still holds: every change of the request's state is inside the guard — the saga's end and the hold's refusal among them.<br>• **Tests:** `Mov074PromotionSagaTests` (the test harness: completed, faulted then resumed, timed out, cancelled with a compensation, a second start), and its PostgreSQL test with the real consumers (P-8). |
| P-8 | **Payroll's part (§3, D-74-4, D-MOV-8).**<br>• **`MovementPayEffectKind.Promotion`,** and the row's reference `PromotionRequest:{id}`.<br>• **`PromotionPartyConsumer`** — the only caller for a promotion — calls the service's `ApplyPromotionAsync` and `CompensatePromotionAsync`, and acknowledges with `payroll:promotion:{changeRequestId}`; a refusal faults the party with its reason.<br>• **The plan** (`MovementPayPlanner`, a promotion's entry): the employee's grade in force must be the command's `FromGradeCode` (else the fault «تغيّرت درجة الموظف منذ تقديم الطلب»); the target must be higher; **the base by `MovementPayRules.NewBase`** — D-74-4 is PLAN-73's rule: the larger of the paid base and the target grade's scale value, never lower, refused outside the target grade's bounds; **the date and the pending difference by PLAN-73's rules** unchanged. The unit and the regime do not move.<br>• **One system change** through `StageSystemChangeAsync`: the kind `BaseSalaryAndGrade` (or `PayGrade` when the base stays), the source `Promotion`. A promotion always changes the grade, so it is never applied without the estimate its approval stored: a different result at the execution → «التقدير المعتمد لم يعد صحيحاً؛ يلزم اعتماد جديد», nothing applied.<br>• **The estimate before the approval:** PLAN-73's preview route answers for a promotion too (the same answer, with the promotion's checks), HR.Movements stores it with the approval and shows it in the panel; unavailable → the approval is refused.<br>• **`PromotionExecutedConsumer` (Payroll's):** applies nothing. It checks that the request has its row and counts `movement_pay_effect_missing_total{kind="promotion"}` when it has none; a version 1 message is counted in `movement_legacy_message_total`.<br>• **`IMovementPayEffectApplied`** is published for a promotion as for a transfer; HR.Movements' read model shows it on the promotion's page (what was applied, from when, the pending difference).<br>• **The pending report** lists promotions with transfers.<br>• **`Mov073SingleApplyArchitectureTests`** grows: the promotion's party consumer is the third caller; only the service names the source `Promotion`; the promotion's final event applies nothing — each with its planted violation.<br>• **Tests:** `Mov074PromotionEffectPostgresTests` as `payroll_app` (the party step, then the final event, then both again; the command twice at once; a stale estimate; a grade changed in between; a date in a settled month; the compensation, twice; the versions, the change requests and the adjustments counted before and after each), and the service's unit tests beside PLAN-73's. |
| P-9 | **HR.Core's record (§3).**<br>• **`EmploymentRecord`** gains `PayGradeCode`, `GradeStep` and `GradeEffectiveFrom` (migration `MOV074_EmploymentGrade`), each with its length. Payroll stays the source of the grade; these record the last promotion's decision, and an employee never promoted has none — the employee's page says «بحسب آخر ترفيع» and shows nothing for him.<br>• **`PromotionExecutedConsumer` (HR.Core's):** for a version 2 message — the grade, the step and the decision's date on the open employment record; the hold turned into an occupancy and the old position vacated (P-6); **no line of `Notes`.** Idempotent by the request (the inbox, and a state that a second delivery finds done). A version 1 message (no grade code) writes nothing and is counted. Existing lines of notes stay as they are.<br>• **The delegation's record:** a tenant table in `hr_core_db` (the employee, the request — unique — the host, the period, its state: active, ended or cancelled, when). `DelegationExecutedConsumer` writes it instead of a note; a new event **`IDelegationEnded`** (published by HR.Movements with a `Close` and with the cancellation of an active delegation, through the outbox and the guard, with its deterministic id and ledger entry) closes it. No pay effect (D-MOV-6).<br>• **The employee's page in HR.Core** shows the recorded grade and his delegations.<br>• **Both consumers are in the agency-bound list;** the new event has its row in `docs/EVENT_PUBLISHER_INVENTORY.md`.<br>• **Tests:** HR.Core's consumers on PostgreSQL as `hr_core_app` (version 2, version 1, twice), the delegation's record through its states. |
| P-10 | **Reject and cancel (§4).**<br>• **The states:** `PromotionRequestStatus` gains `Rejected`; `DelegationRequestStatus` gains `Rejected` and `Cancelled` — added at the end, so no stored value moves; a cancellation also sets the cancellation members both entities have. **A new state is not an open state:** PLAN-72's constraints, `MovementConflictRules`, the server checks and the reports that name open states by number stay right (a test for each).<br>• **`Reject`** (both controllers): under the approval's policy — `HrManagementApprove` with `HrMovementsApprovalAccess`, PLAN-50's acting rules, never the creator and never the subject — for a pending request; **the reason is required** (the server refuses an empty one, whatever the form sent) and stored with who and when.<br>• **`Cancel`** (both controllers): under `HrMovementsWrite`, with a required reason:<br>&nbsp;&nbsp;– **a promotion** that is pending or approved, and whose saga is not running (a running one is cancelled through its intervention, P-7); an executed promotion has no cancel;<br>&nbsp;&nbsp;– **a delegation** that is pending, approved or active; cancelling an active one publishes `IDelegationEnded`.<br>• **Both pass the guard as closing decisions** (the employee's lock, no conflict check), and a promotion's rejection or cancellation releases its hold in the same transaction (P-6).<br>• **The pages:** the buttons by the state and the caller's rights, a reason field, the stored reason on the details; the lists' default filters treat the new states as closed.<br>• **The checklist** (`MovementChecklistDefaults`) closes with the decision, as the other movements' do.<br>• **Tests:** the policies (who may and who may not, on behalf, the creator, the subject), the empty reason, each state's allowed actions, the hold's release, the architecture and policy guards. |
| P-11 | **AC-MOV-74a..f** (the plan's scenarios), on the production-like stack on the roles. The class is `AcMov74PromotionTests` (`[RequiredAcceptance]`, `[Trait("Plan","74")]`), in `prodLike[]` as `required: true`, in the main group unless a scenario needs another stack, its time added to that stage's limits; the evidence folder is `AC-MOV-74`; its rows in `ac-ownership.json`.<br>• **Its own data, through the product:** employees of `law50` it hires itself — one whose contract, and so his grade, started more than 24 months before the promotion's date, one 12 months before; funded positions it makes itself in the target grade, fresh for every run (a second run on the same stack must pass). If the product cannot make one of them (P-3), that one alone comes from an indexed fixture (`tests/acceptance/fixtures/`, PLAN-68) on the class's own rows, named in the report — never a pay profile, a hold or an occupancy. Payroll months only from `payroll-months.json` (its own entry, validated by `scripts/pay059-validate.ps1`).<br>• **a:** an eligible promotion — the creation page shows the current grade from Payroll; the approver's panel shows the checks, their source and the estimate; after the approval the position is held; after the execution there is one pay-profile version with the source «ترفيع», the new grade and D-74-4's base, starting by the date's rule; HR.Core's employment record carries the grade and its date and no new note; the target position is occupied by him and the one he held is vacant; no `PayrollAdjustment`.<br>• **b:** a promotion dated in a month settled for the employee → the version from the first open month, the difference in the pending report. **Negative:** `IPromotionExecuted` delivered again, and the party's command sent again → no second version, no second occupancy; the missing-effect counter does not grow.<br>• **c, negative:** 12 months in the grade under `law50` → the approval refuses, naming the rule, the months found and required and the source; with no free position in the target grade → refused; with both → both reasons together.<br>• **d:** a pending promotion rejected with a reason → «مرفوض», the reason on its page; an approved one cancelled with a reason → its hold is released and the position is free again (a second request can hold it). **Negative:** a rejection and a cancellation with an empty reason → refused by the server.<br>• **e, negative:** the employee's grade changed after the request was recorded (a manual change by two people, `e2e-payroll-processor` and `e2e-payroll-approver`) → the approval refuses with its text; and changed between the approval and the execution → the execution refuses, nothing applied.<br>• **f:** an approved delegation cancelled with a reason → «ملغى»; an active one cancelled → HR.Core's record is closed.<br>• **Also:** a request for the employee's own grade is refused at its creation; two approvals for the last free position → one held, one returned to pending.<br>• **In the evidence:** the versions, the change requests, the effect rows, the holds and the positions by query; the pages' texts as shown; never a salary of an employee other than the class's own.<br>• **The server's part** (`AcMov74VpsChecks.cs`, read-only): the migrations and the unique indexes are there; since the deploy no promotion is executed without its effect row; every hold belongs to an approved promotion, and no position is both held and under a blocking requisition; no employee occupies two positions by this plan; the creation page loads and shows a grade from Payroll; the open requests without a grade code are counted. The checks execute nothing. |
| P-12 | **Local testing** (the owner's rule of 2026-11-06: what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `Mov074\|Mov073\|Mov072\|PromotionEligibility\|ServiceRegime\|Msg040\|DeterministicMessageId\|Iam050Movement\|Rel004\|OutboxPublishOrdering\|Ops069\|InterfaceTextGuard\|WriteActionsHaveExplicitPolicy\|OrgScopeCoverage\|ProductionWiringMatrix\|PayProfileWriters` on the unit project, then the unit suite whole; the architecture project; `Mov074\|Mov073\|Mov072\|Fun003\|Msg040\|Sep064` on the integration project with `RUN_TESTCONTAINERS=true`, as the application roles.<br>• **A fresh production-like stack** (`RUN_ACCEPTANCE=true`, `ACCEPTANCE_REQUIRE_ALL=true`):<br>&nbsp;&nbsp;– `journey` first, then `AcMov74PromotionTests`, **twice**;<br>&nbsp;&nbsp;– every class P-3 found that records, approves or executes a promotion or a delegation, or takes a position — `AcMsg40AtomicPublishingTests`, `AcMov72ConflictGateTests`, `AcMov73FinancialEffectTests`, `AcIam50ApproverReachDelegationTests`, `Ac06TransferAccessTests`, `AcInt37ProductionWiringTests`, and the recruitment and separation classes that take or free a position on that stack — before and after this plan's class where they share a stack;<br>&nbsp;&nbsp;– on the stack, at the end: the seeded counts of `scripts/acceptance-verify.ps1`; every executed promotion has its effect row; every hold has its approved request; no employee in two positions; the missing-effect and missing-agency counters have no sample.<br>• **The cycle and settlement stacks,** fresh: `AcPay59FullCycleTests` and `AcSep64FinalSettlementTests` — no payroll result and no settlement result moves, and a reinstatement still takes its position.<br>• **E2E:** in CI only (the promotion's creation form changed: read which tours use it, and adapt). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-13 | **What this plan changes for older tests and checks** (each adapted with its meaning kept).<br>• **`AcMsg40AtomicPublishingTests` 40a** (and its insert of a promotion row): its meaning — the execution's message commits with the execution and reaches HR.Core once — now reads: the saga's start is staged with the execution, the final event is delivered once, and HR.Core has its structured record once. Its promotion is made so that it can execute under the new rules (through the product, or its row and its hold by an indexed fixture — P-11's rule).<br>• **`Msg040…` publish-order and replay tests, `DeterministicMessageIdTests`:** the promotion's execution stages a saga start; the final event is version 2; the delegation gains an end event.<br>• **Tests and classes that record a promotion with typed numbers** (`AcMov72ConflictGateTests`' pending promotion against a transfer between two regimes, `Mov072…`, `Iam050…`, `Iam052MovementsDelegateScopeHttpTests`, `GatewayApproverReachTests`, the E2E tours): the form has no number to type; an employee in them needs a grade in Payroll, or the test meets the named refusal where that was not its subject.<br>• **HR.Core's consumer tests** that assert a line of notes: the structured record.<br>• **`Mov073SingleApplyArchitectureTests`, `Mov072TransitionArchitectureTests`, `Rel004CompatibilityTests`, the publisher inventory's test, `Ops069ConsumerTenantBindingTests` and its list, `ProductionWiringMatrixTests` and `scripts/int037-wiring-check.ps1` (new calls, no new scope), the policy and scope guards, `GatewayApproverReachTests` (the new actions), `AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests, `Pay059PayrollMonthsRegistryTests`:** follow the new consumers, saga, routes, actions, states, classes and months.<br>• **The seeds** that make promotions or delegations (`DemoMovementsSeeder` and the acceptance seed): a seeded open promotion carries grade codes that exist in the seeded scale, or is seeded closed; no seed writes a hold or an occupancy that the product's rule would refuse; `scripts/acceptance-verify.ps1` follows if a count moves.<br>• **The server checks and reports** that read promotions or delegations by a status number (`AcIam50VpsChecks.cs`, `AcMov72VpsChecks.cs`, `scripts/mov072-blocked-report.ps1`), and the picture tool's values: adapted, their meaning kept. |
| P-14 | **The demo server's facts.**<br>• **This release changes there:** migrations in `hr_movements_db` (the request's grade codes, estimate and hold; the saga's state), `hr_core_db` (the employment record's grade, the holds, the delegations' records) and — only if the row needs a column — `payroll_db`, with no data step; the images of every service (the shared contracts and kernel); new queues for the saga and the new consumers. **No change in the realm** (no new scope): the reconcile reports none.<br>• **Before the deploy, from P0's numbers:** the list for the owner (the executed promotions) and the open requests without a grade code are final; nothing on the demo is corrected, held or occupied by the release.<br>• **Payroll's picture** just before the deploy, and after it: no checksum of a run, a line or a profile moves by the release itself.<br>• **The picture** (`-Baseline -DeployTag <tag>`): the migration histories of the databases above and the new, empty tables move; nothing else moves by the release itself. `-Compare` after the checks says what moved, declared or not.<br>• **This plan's checks are read-only.** |
| P-15 | **The demo server's deploy** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** the release branch is pushed (P7), and the running tag is on `origin/main` (`git branch -r --contains 1b56b51a4c4b`).<br>• **Backup first, by the backup service:** `docker exec hrm-backup backup-now`, then the catalog's last line (`ok`, a `verified` snapshot — note its id) and `verify-backup-catalog.sh`. No manual dump.<br>• **The disk:** at least 15 GB free before the pull; below that, remove unused images of release tags older than the running one — never the running tag's or the previous one's, never Seq's volume, never a backup.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-74 -f action=build`, find its run, and wait in short polls (about 11–15 minutes). 18 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`; again at once if the pull is reset or it stops at `keycloak-reconcile`. Then every container running, the readiness, the migrations applied, the reconcile's result (none expected), the smoke.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `1b56b51a4c4b` from GHCR. **Under the older images a promotion executes the old way** — a note, no pay, no position — a hold made under the new images is never turned into an occupancy, and a row in a new state reads as a number: the note says so, and that after a rollback no promotion or delegation is decided until the forward deploy. The new tables and columns stay, unused. Record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: roll back, prove the demo works, and record the downtime. |
| P-16 | **The evidence, the documents, and the merge.**<br>• **Nothing under `acceptance-evidence/` is committed by this plan,** and the sixteen cards' lines are not touched. AC-MOV-74's evidence of record is the folder `AC-MOV-74` in the artifact of the PR's last green run, and then of `main`'s first full green run after the merge: name both runs in the final report.<br>• **The documents:**<br>&nbsp;&nbsp;– `docs/FUN_003_EXCEPTION_PATHS.md`, `docs/FUN_003_JOURNEY_MATRIX.md`, `docs/FUN_003_RECONCILIATION_CHECKLIST.md`, `docs/FUN_003_VERIFICATION.md`: the promotion's journey — the grade, the checks and their source, the hold, the saga, the rejection and the cancellation; the delegation's record and its end;<br>&nbsp;&nbsp;– `docs/PAYROLL_SALARY_CHANGE.md`: the promotion through the same service — its rule, its date, its compensation;<br>&nbsp;&nbsp;– `docs/EST_001_ESTABLISHMENT.md`: «free», the hold, the occupancy by a promotion;<br>&nbsp;&nbsp;– `docs/EVENT_PUBLISHER_INVENTORY.md`: the new and changed contracts;<br>&nbsp;&nbsp;– the «الحالة» lines of G-MOV-05 (its meaning) and the promotion's part of G-MOV-15 in `docs/FUN_003_MOVEMENTS_GAP_STUDY.md` — each naming the run; and what of G-MOV-09 the delegation's end event closes, without claiming the rest;<br>&nbsp;&nbsp;– the cards FUN-003, PAY-001 and EST-001: their evidence lines name what is now live; their status follows the closure rule, and the owner's signature is his;<br>&nbsp;&nbsp;– `docs/OPS_VPS_SINGLE_HOST.md`: what this plan left on the server and the rollback note.<br>• **Merge, by you, only after green checks:**<br>&nbsp;&nbsp;1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>&nbsp;&nbsp;2. Only when every check is green: `gh pr merge <n> --merge`, in the same turn.<br>&nbsp;&nbsp;3. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it. If the fix changes an image the demo runs, build and deploy that head.<br>&nbsp;&nbsp;4. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>&nbsp;&nbsp;5. **After the merge, `main`'s full run:** if it fails on a scenario — yours or an older one — fix it through a small PR from `main` (`fix/…`), waited for and merged the same way, and record it.<br>**Never** push to `main` directly, force-push, or commit evidence. |
| P-17 | **No regression of PLAN-25, PLAN-36..73, FIX-CAREERS-REF and DEMO-PAY.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs;<br>• **the payroll and the settlement:** every existing payroll result and settlement result, unit for unit — the full cycle (AC-PAY-59), AC-21's determinism, AC-SEP-64;<br>• **PLAN-73's proofs:** one point of application, the transfer's effect, estimate and compensation, the pending report (`Mov073…`, AC-MOV-73) — unchanged for transfers and secondments;<br>• **the applier's earlier proofs:** the manual request by two people (AC-IAM-53), the contract's activation, the frozen run's snapshot;<br>• **the movements' earlier proofs:** PLAN-72's gate, guard and constraints (`Mov072…`, AC-MOV-72), the approver's reach (AC-IAM-50), the regime pack (`Syr008MovementRegimeTests`), the publishing order and the replay (`Msg040…`, AC-MSG-40), AC-06;<br>• **the establishment's and recruitment's proofs:** a requisition takes a free position, a hire occupies it, a separation frees it and a reinstatement takes one back (PLAN-64) — by the one definition of «free»;<br>• **PLAN-71's:** the leave ledger; **PLAN-69's and PLAN-68's rules:** the roles and the guards, the consumers' list, `ThrowOnMissingTenant` on the test stacks, the SQL guard and the fixtures' index, `VpsCheckWriteDeclarationArchitectureTests`; **PLAN-70's:** the backup's health, the stage `prodlike-restore`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `ScriptInvocationArchitectureTests`, `AcceptanceSkipPatternArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`, `V1DocTruthValidatorTests`;<br>• **the scripts:** the validate scripts of PLAN-50..64 and `ux067`, `syr001`, `syr003`, `pol049`; `scripts/vps/lint-compose.ps1`; `scripts/int037-wiring-check.ps1`; `scripts/v1-doc-truth-validate.ps1`. |

## Scope boundaries

**Out of scope** (from the plan):
- **The check of sanctions in the eligibility:** PLAN-76 (ER-B), through the hook built here.
- **The yearly evaluation as a condition:** TBH-F (wave 3). This plan builds its switch, off.
- **The numbered administrative decision and its document:** MOV-G (wave 3).
- **Paying the retroactive differences:** PAY-H (wave 2B). This plan records them.
- **The promotion's bonus (`bonus_code`) and the periodic raise inside a grade:** PAY-E (wave 2B).
- **Undoing an executed promotion.**
- **A delegation's pay:** D-MOV-6 waits for the legal decision.
- **Applying anything for the promotions executed before this plan:** the owner's decision.
- **The other parties' compensation and the rest of the temporary movements' ends:** MOV-E (wave 2B).
- **Filling HR.Core's grade for employees never promoted:** the grade's source is Payroll.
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
- **take a grade from what a user typed or posted,** or invent a mapping from the old numbers to a grade;
- **write a pay profile outside the applier,** reach the service from anything but a party step, or let a final event apply anything;
- **apply an amount or a base somebody typed,** lower a base by a promotion, pay a bonus, a step or a delegation, or make a `PayrollAdjustment` from a movement;
- **pay a retroactive difference,** or change a settled run, its lines or its snapshot;
- **approve or execute past a failed check,** pass a check because a service did not answer, or soften a value of the legal pack — in the pack, in a setting or in a test's configuration;
- **change the legal pack** (`docs/syr/service-regimes.json`);
- **hold or occupy a position by a call from inside another service's transaction,** hold one position twice, leave an employee in two positions, or take a position under a blocking requisition;
- **apply, hold or record anything for a promotion executed before this plan,** or correct one — on the demo or anywhere — without the owner's decision;
- delete or rewrite existing lines of `Notes`;
- change an existing payroll or settlement result;
- widen the service-record policy, the grades' lookup policy or any other policy, scope or role to make a page or a test work; show a salary outside the caller's scope, or write one into a log;
- remove a member from a message contract, or change one's meaning; renumber a stored state;
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it;
- hide a product defect: a failing claim stays `Fail` with its owner;
- write SQL in a scenario script, or a fixture the index does not list;
- write a signature, mark a card «Done», touch the sixteen cards' lines, or commit evidence;
- renew an exception or move a date; do the demo's posture switch;
- add a CodeQL baseline entry, a gitleaks entry, a row to any ceiling list or allowlist, or shrink a ratchet;
- on the demo: add a realm user, write a Keycloak user, run anything inside the Keycloak container, record, approve, execute, reject or cancel a movement, write outside a check's declared scope, or delete a backup;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers, volumes or build folders (the old build cache excepted, P-2); change the machine's DNS or Docker settings;
- print a password or a token, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, or delete a CI step;
- leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4). The plan file's absence is not one.
- **PLAN-73's service cannot take a promotion** without changing what it guarantees for a transfer (its row's key, its one save, its compensation): name what breaks and the options.
- **Applying a promotion would alter an existing payroll or settlement result** (a run already settled, a snapshot, a settlement) — as opposed to a later, open month.
- **«Higher» cannot be told from what the grades' tables hold** in the lab or on the demo (two grades with one scale value, an employee's grade missing from the scale in force, in a way P-4's rule cannot read): name the case, with nothing changed.
- **One definition of «free» cannot be given to recruitment and the separation** without changing PLAN-64's or the recruitment plans' design: name what breaks and the options.
- **A required class of an earlier plan turns red** on this branch for a reason this plan cannot fix without changing that plan's design (its owner named). A class that leaned on typed grade numbers, on the note in HR.Core or on a direct execution is this plan's to adapt.
- **12 GB free for an image build cannot be reached** without touching other projects' images or volumes, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-15).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and the rollback does not bring the demo back.

Not a stop: finding promotions executed before this plan (they go on the list for the owner); finding that nobody on the demo meets the time in the grade (a number for the report); the network going down; the disk filled by the other project; a test host crashing under load. Record each, wait, and go on.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process and read the power, the network, the disk and the load (P-2). Check the Preconditions.
2. `git switch -c feature/plan-74-mov-promotion origin/main`. Bring in PLAN-73's merge note, the plan file if it is anywhere, and this prompt file (P-1).
3. **The baseline** (P-3): the reproduction's test first, then the readings. Two read-only subagents may take the establishment's readers and writers, and the saga's and the replay's paths.
4. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(mov074): baseline — the empty promotion reproduced on PostgreSQL, promotions and delegations on the demo and in the lab, how a grade and a free position are known today, what PLAN-73's service gives a promotion`.

## P1 — The grade from its source (§1; P-4)

- **Payroll's answer (the grade in force, the day it was entered, the higher grades); the request's grade codes and its migration; the creation form and its refusals; the grade read again at the approval and the execution; the old rows and their page.**
- **Tests:** `Mov074GradeMappingTests`; the route's policy as real service tokens; the creation's refusals; the interface, policy and wiring guards.

Commit: `feat(mov074): a promotion's grade comes from Payroll — the request carries grade codes of the salary scale, the target is chosen from the higher grades, nothing about a grade is typed, and a grade that changed since the request refuses the decision`.

## P2 — The eligibility and the position's hold (§2; P-5, P-6)

1. **The checks and their service, the panel, the approval's and the execution's refusals, the evaluation's switch.** Tests: `Mov074EligibilityTests`.

   Commit: `feat(mov074): promotion eligibility from the employee's service regime — the time in the grade on the decision's date and a vacant position where the regime asks, every failed rule returned with its measure and its source, and a hook for later checks`.
2. **«Free» in one place; the hold's table and its unique indexes; HR.Core's answer; the hold, its confirmation and its refusal through the outbox; the release.** Tests: `Mov074PositionHoldPostgresTests`; the recruitment's and the separation's own tests on the one definition.

   Commit: `feat(mov074): a promotion holds a funded position at its approval — one definition of a free position for recruitment, reinstatement and promotion, one hold per position and per request, confirmed or refused by HR.Core through the outbox`.

## P3 — The effect in both systems, once (§3; P-7, P-8, P-9)

1. **The saga and its contracts; `Execute` starts it; HR.Movements' consumer of the final event; the intervention's resume and cancel; the replay.** Tests: `Mov074PromotionSagaTests`, `Mov072TransitionArchitectureTests`, the publish-order tests.

   Commit: `feat(mov074): a promotion executes through a saga with Payroll as its party — the request is executed when Payroll has applied, a fault or a timeout opens an intervention, and a cancel undoes Payroll's change`.
2. **Payroll: the kind, the party consumer, the planner's entry, the estimate for a promotion and its storage with the approval, the final event's check, the architecture test.** Tests: `Mov074PromotionEffectPostgresTests`, the service's unit tests, `Mov073SingleApplyArchitectureTests`.

   Commit: `feat(mov074): Payroll applies a promotion once — the grade and the base through the applier on the decision's date with the source and the request as its reference, the approved estimate recomputed, the retroactive difference pending; the final event checks and never applies`.
3. **HR.Core: the employment record's grade, the final event's consumer with the occupancy and the old position vacated, the delegation's record and `IDelegationEnded`, the employee's page.** Tests: HR.Core's consumers on PostgreSQL; `Rel004CompatibilityTests`, the inventory's test, the consumers' list.

   Commit: `feat(mov074): HR.Core keeps a promotion's grade in a structured record, occupies the held position and frees the old one; a delegation has its own record that its end closes — no more lines of notes`.

## P4 — Reject and cancel, for a promotion and a delegation (§4; P-10)

- **The new states; `Reject` and `Cancel` on both controllers through the guard; the hold's release; the delegation's end event on a cancellation; the pages.**
- **Tests:** the policies, the empty reason, each state's allowed actions, PLAN-72's constraints and open states with the new values, the guards.

Commit: `feat(mov074): a promotion and a delegation can be rejected and cancelled, each with a required, stored reason — by the approver and by the recorder, through the guard, releasing the held position`.

## P5 — AC-MOV-74, the older tests, the server checks, the documents (P-11, P-13, P-16)

1. **Every test, class, seed and check of P-13 adapted.**
2. **`AcMov74PromotionTests`, its entry in the months' registry, `ci-scope.json`, `ac-ownership.json`; `AcMov74VpsChecks.cs`.** Before the first stack, **the reference check** (one read-only subagent) of the class's paths, fields, texts and personas against the source.
3. **The documents** of P-16, as far as they can be written before the server phase.
4. **Tests:** `AcceptanceCiScope`, `CiStepsParity`, QA-066's, `Pay059PayrollMonthsRegistry`, `scripts/pay059-validate.ps1`; then the unit suite whole.

Commit: `test(mov074): AC-MOV-74a..f; the tests that typed a grade number, read a note in HR.Core or executed a promotion directly assert the grade from Payroll, the structured record and the saga`.

## P6 — The local stacks, then the independent review (P-12)

1. **The image build** (P-2). Check the power, the network, the disk and the load. Record each stack's time to ready.
2. **P-12's order,** each stack ending with its checks.
3. The validate scripts of P-17, `down -v`, and the committed evidence restored.
4. **The full Testcontainers step on the host,** with CI's filter, read to its end line.
5. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan if present, and the diff, and hunts for:
   - **a promotion that still changes nothing, or changes twice:** a path that marks a request executed without Payroll's acknowledgement; a second version, a second occupancy or a second record from a redelivery, a resume, a replay, two clicks or two messages at once;
   - **a grade from the wrong place:** a posted code trusted, a stale grade applied, the wrong scale's grade, «higher» decided by a number;
   - **a check that passes when it should not:** the months' boundary, the wrong date measured, the fallback used silently, a service's silence read as a pass, a failed check dropped from the list, the switch misread;
   - **a position that goes wrong:** a hold with no approved request or an approved request with no hold; a position held twice or held and requisitioned; an employee in two positions or in none after a promotion; a release that frees another request's hold; a budget year crossed;
   - **money:** the base lowered, the bounds skipped, an estimate applied without being recomputed, a path to the applier outside the service, an adjustment, a settled run touched, a compensation that overwrites a later change;
   - **a state that goes wrong:** a rejected or cancelled request still open for the conflict rules or the constraints, an executed promotion cancelled, a running saga cancelled around its intervention, a state changed outside the guard;
   - **the messages:** a member removed or re-meant, a consumer of the earlier version broken, a message published outside its state's transaction, a consumer without its agency, a saga state without its agency;
   - **a leak:** a salary in a log line or on the recorder's page, a reason somebody typed written raw into a log, an answer readable by another caller or outside the page's scope;
   - **an older test whose meaning was lost** in its adaptation; a weakened test; a product defect hidden as a test change;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests; rebuild only the images a fix reaches, and rerun only the classes the fixes touch.

Commit: `test(mov074): the production-like, cycle and settlement stacks with a promotion through the saga, the classes that move employees or take positions before and after it; review fixes`.

## P7 — `main`, the release branch, the local gates, the PR (P-16)

1. **`main`:** if `origin/main` moved, merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, `steps.json`, `payroll-months.json`). Rerun the guards and the classes the merge touched. Commit only if the merge needed fixes: `fix(mov074): main merged, conflicts resolved`.
2. **The release branch first:** merge the feature branch into a new `release/plan-74` from `main` (`--no-ff`), write `reports/plan74-pr.md` (short) and commit it. Every gate below runs on this HEAD.
3. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P6's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror`;
   - the local CI steps (P-2), once;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
4. **In the same turn as the pre-push check:**
   1. `git push -u origin release/plan-74`
   2. `gh pr create --base main --head release/plan-74 --title "PLAN-74: a real promotion — the grade from Payroll, eligibility from the legal pack, one effect in Payroll and HR.Core" --body-file reports/plan74-pr.md`
5. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read whole and fixed at once (P-16). The stage limits are looked at again after the first runs.

## P8 — The demo server (P-14, P-15), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-15's condition; read the disk on this machine too.
2. **The backup by the service,** verified, its snapshot's id noted. Take the picture's baseline and Payroll's picture (P-14), and read the demo's numbers again against P0's.
3. **The disk, the GHCR build of `release/plan-74`, then the deploy** (P-15). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **The numbers:** the migrations applied, the indexes present, the reconcile's result, Payroll's picture unchanged, the promotions and positions as before.
5. **Then check**, with evidence in `artifacts/plan74/vps/` (summarised in the final report, never in `acceptance-evidence/`), with nothing heavy beside the suites:
   1. **The release:** the running tag, every container running and healthy, no migration pending, `backup-nightly` OK.
   2. **Every server check, class by class** — the 133 older ones and this plan's — with the demo's host names and `VPS_TARGET_IP` set; the browser tours one at a time; the checks that flicker from this machine, from RabbitMQ's health flag or from a Keycloak restart rerun alone; after AC-OPS-39f, every container running. The known items are recorded as PLAN-73 recorded them.
   3. **The picture again** (`-Compare`): nothing moved by the release but its migrations' lines and its new tables.
   4. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green (`backup-offsite` warns, as before).
   5. Their table — class, result, time — goes into the final report.
6. **If anything fails and cannot be fixed in the turn:** roll back as P-15 says, prove the demo works, and record it. A fix to a server check found here goes onto the release branch (P-16), and the check is rerun.

No commit of server evidence: its summary goes into the final report (P9).

## P9 — The merge and the final report

1. **The merge (P-16), when every check of PR `release/plan-74` is green:** `gh pr merge <n> --merge`, in the same turn. Then `git switch main; git pull --ff-only`.
2. **`main` after the merge:** the push's run, and the next full run — the nightly one if it starts while you work, or a manual one (`gh workflow run ci.yml --ref main`) if the session would otherwise end without it. Wait for it in the turn; a failure in it is handled as P-16's point 5 says; name the run in the report with AC-MOV-74's result in it.
3. **`reports/plan74-final-report.md`** (English), with these sections:
   1. **For the owner, first:**
      - **the promotions executed before this plan** (0.3): by agency, who and when — they changed nothing in pay, in the grade or in the establishment, and nothing was applied for them: what to do with each is his decision;
      - **the open requests recorded before this plan,** which must be cancelled and recorded again;
      - **what changes for the people who use it:** nobody types a grade; the approver sees the checks, their source and the pay estimate; a position is held from the approval; a promotion and a delegation can be rejected and cancelled with a reason;
      - **who can be promoted on the demo today:** how many employees meet the time in their grade by the version's date and by the hire date (D-74-1), and how many target grades have a free position;
      - **the rules as built, for him to confirm:** «higher» by the scale value; a promotion always changes the grade, and a raise inside a grade goes by a manual request of two people until PAY-E; the base never falls; the time in the grade is measured on the decision's date.
   2. Summary per phase.
   3. Commits.
   4. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   5. **The baseline:** the reproduction, the data's inventory, 0.4's answer, how grades and free positions were known, the readings of PLAN-73's service and of the sagas.
   6. **The grade from its source:** Payroll's answer, the request's members, the refusals, the old rows.
   7. **The eligibility:** each check with worked cases at its boundaries, the fallback, the hook, the switch.
   8. **The position:** the one definition and who uses it, the hold's table and indexes, the messages, the occupancy and the vacated position, the races proved.
   9. **The execution:** the saga's states, its contracts, the intervention, the compensation, the replay.
   10. **Payroll's part:** the kind, the plan with worked cases (the base, the date, the pending difference), the estimate, the architecture test.
   11. **HR.Core's record:** the grade's members, the consumers, the delegation's record and its end event.
   12. **Reject and cancel:** the states, who may, what each releases.
   13. **AC-MOV-74a..f:** each with its evidence, and how the class made its employees and positions.
   14. **Older tests, seeds and checks adapted,** each with what it proved before and proves now.
   15. Unit, architecture, integration and acceptance results; the PR's run and `main`'s full run.
   16. **The server:** before and after, the backup's snapshot, the migrations, the reconcile, Payroll's picture, the table of every server check, the picture's comparison, the rollback note.
   17. **Product defects found,** each with its owner plan; what was seen for PLAN-76 (its check on the hook), PAY-E (the bonus, the raise inside a grade), PAY-H (the pending differences), MOV-D (the effective date and HR.Core's dates), MOV-E (the other parties, the temporary movements' ends), MOV-G (the decision's document) and PLAN-82 (employees without a grade).
   18. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the image build, each stack, each acceptance run, the GHCR build, the deploy and the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 74`.
   19. **A readiness note for PLAN-75 and PLAN-76:** what the disciplinary plans can rely on (the eligibility's hook, the guard, the reject and cancel pattern, HR.Core's structured records), and what they must add.
4. **The documents** of P-16. The report and these documents reach `main` in the PR; what is known only after the merge (the merge commit, `main`'s run) goes into the merge note.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR's link, each check's result, the merge commit and `main`'s runs in `reports/plan74-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-74-merge-note`, as the plans before did. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID, and remove your holding containers (P-2).

## Definition of done

- **An executed promotion changes the grade and the base in Payroll and the grade in HR.Core, once, on the decision's date,** and the target position is occupied and the old one free.
- **No promotion without the time in the grade and a vacancy, by the employee's regime,** and every reason is shown with its source.
- **Nothing about a grade is typed,** and a grade that changed refuses the decision.
- **A promotion and a delegation can be rejected and cancelled,** each with a stored reason, and a held position is released.
- **Payroll's change comes only from the saga's party step, through PLAN-73's service;** a message delivered again changes nothing.
- **What was executed before this plan is listed for the owner,** with no automatic effect.
- **AC-MOV-74a..f = Pass** in the PR's run and in `main`'s full run; the server's checks pass.
- **Every existing payroll and settlement result is unchanged,** and the older classes keep their meaning (P-17).
- **The «الحالة» lines** of G-MOV-05 and the part of G-MOV-15 are updated.
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- **what the owner must do, first** — nothing, or what only he can decide; the promotions executed before this plan, and the open requests to record again;
- what was wrong, in plain words: a promotion was «منفَّذ» and nothing changed;
- how a promotion works now: where the grade comes from, what is checked and from which source, what the approver sees, the held position, and what happens at the execution in Payroll, in HR.Core and in the establishment;
- the rules as built, for him to confirm (the higher grade, the raise inside a grade, the base, the date of the time in the grade);
- who can be promoted on the demo today, by the numbers;
- rejecting and cancelling a promotion and a delegation;
- the demo: the release, the server checks;
- AC-MOV-74's result;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR's link;
- the path of the final report.
