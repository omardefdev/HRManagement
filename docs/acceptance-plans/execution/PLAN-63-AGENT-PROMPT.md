# Task: PLAN-63 — The separation saga: a true cancel and compensation, HR.Core's effects, and rehire (SEP-D)

The deliverables:
- **The position is vacated** on the effective date, with a `Vacated` version that carries the decision's number, so a vacancy requisition can open on it.
- **A cancel and its compensation are true:**
  - cancelling an executing separation gives every party back its state from before this separation, **literally**, and touches nothing older — the pay profile, the contract and the position included;
  - the record, its transaction and the saga agree on the outcome;
  - a resume after a failed compensation finishes the compensation, never the separation;
  - a party's command that runs after its saga was cancelled is undone too.
- **No silent failure in HR.Core:**
  - its party checks that the status can change before it acknowledges;
  - a refusal after the completion opens an intervention;
  - the employee's pending requests (leaves, advances) close at the execution.
- **Rehire by rule:** an explicit move from a terminal status to `PendingActivation` with a recorded eligibility, and the login enabled again with the default role only.
- **AC-SEP-63a..h pass** on the production-like profile, required in CI.
- **The demo server** runs it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks.

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions in this plan**: every decision is taken (see «Decisions»).

**Why this plan exists:**
- **The position is never vacated** (G-SEP-05, `docs/FUN_002_SEPARATION_GAP_STUDY.md`):
  - HR.Core's party is an empty acknowledgement;
  - its completion consumer does not touch the position, and a vacancy requisition needs a `Vacant` one.
- **A cancel does not undo what it should** (G-SEP-07):
  - the compensation is not limited to what the separation did. IDCard restores every urgently revoked card to `Active` (a lost one included); IT.Infra restores every revoked permission of the employee; Payroll cancels a draft settlement and leaves the profile closed;
  - a compensation that faults goes to an intervention whose resume then sends `Compensate=false`, executing the separation again;
  - late acknowledgements are dropped, and `Cancelled` tells the record nothing, so the record stays where it was;
  - PLAN-62 (its D16) let the intervention's cancel start the compensation, but left the record's own end to this plan;
  - PLAN-62's AC-SEP-62g found that a party's held command runs after its saga was cancelled.
- **HR.Core fails silently** (the rest of G-SEP-13): its completion consumer only warns when the status cannot change, and fixes the employment type to `Permanent`. HR.Contracts is no party, so nothing closes the leaver's pending leaves and advances; `ISeparationStepCompleted` has no consumer.
- **A leaver cannot be rehired** (G-SEP-14): a terminal status moves only to `Anonymized`; the hire's link of an existing employee does not change his status; PLAN-62 keeps a separated login disabled until this plan.
- **PLAN-60 gave the record its state machine, PLAN-61 the terminal statuses' single source, PLAN-62 the true cut-off and clearance.** This plan makes the end of each separation consistent, whatever path it takes. PLAN-64 (the settlement) and PLAN-65 (the rerun of wave 1) build on it.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..62, FIX-CAREERS-REF and DEMO-PAY ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-62 is merged** (Preconditions).
- **CANDIDATE-NOTIFY was started and postponed by the owner** at its N0 step 2. Its local branch `fix/candidate-notifications` and its files are the owner's: never touch them.
  - If it is running, `BLOCKED:`.
  - If it merged before this plan, keep what it set up (its final report), and its server check joins the older ones (P8).
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one (PLAN-62's P0).

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **HR.Core's party** (§1, P-4):
    - `SeparationEffect` and its migration; `SeparationHrCoreEffectsService`;
    - the party, its check, its vacate and its compensation;
    - `DecisionNumber` from the decision to the version;
    - the completion consumer's employment type, its eligibility and its published refusal; the intervention it opens;
    - the repair endpoint and its script;
  - **the saga** (§2, P-5): `IsCompensating`, the `Compensated` flag, the late acknowledgements, the compensation's timeout, the end that tells the record, the old sagas;
  - **the record's cancel** (§2, P-6): `Compensating`, `CancelSeparationCommand` after the execution, the intervention's cancel through it, the finalized consumer's `Cancelled`;
  - **every party's compensation by marker** (§2, P-7): IDCard, IT.Infra, Payroll, HR.Core, HR.Contracts, and their migrations;
  - **rehire** (§4, P-8): the eligibility, `EmployeeLifecycleService.Rehire`, the hire's link, the login enabled again;
  - **HR.Contracts as a party** (§3, P-9): the pending requests, its compensation, `ISeparationStepCompleted` retired;
  - **the tests:** the plan's unit classes, its PostgreSQL classes, and what P-4..P-9 add;
  - **AC-SEP-63a..h** (P-11), required, with the fixture's history (P-10);
  - **the scripts** `sep063-validate.ps1` (with `-SelfTest`) and `sep063-vacate-orphan-positions.ps1` (P-14);
  - **the documents** of the plan's Deliverables, and the «الحالة» lines of G-SEP-05, G-SEP-07, G-SEP-13 (the rest) and G-SEP-14 (P-15);
  - **what this plan changes for older tests and server checks** (P-12), each with its meaning kept;
  - **from its first commit:** every new action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **`a-leaver-2` and `a-leaver-disc` are copies, not personas** (P-10).
  - A rehire needs the eligibility a completed separation records, and a persona's seeded employee is never separated.
  - So the rehire subjects are copies of `a-leaver`, separated by the journey itself: an eligible one, a disciplinary one, and a death (which also proves PLAN-61's `Death` executed to `Deceased`).
  - No persona is added.
- **Two fixtures use named SQL allowances where no screen exists** (P-10): a copy's funded position (no screen assigns an existing employee to one), and the «someone else» of AC-SEP-63g. AC-SEP-63d's `Retired` is the plan's own «تجهيز SQL موثق». Each is listed with its reason in `sep063-validate.ps1`.
- **What earlier plans already did is not done twice:**
  - PLAN-60 removed the dead cancel path (`SeparationWorkflowRules.CanCancel`) and its test;
  - PLAN-62 replaced Admin.Logistics' «reopen everything returned» with its marker;
  - PLAN-62's `Withdrawn` is the plan's «`Cancelled`» result for a compensated clearance item.
- **A late execution acknowledgement after a cancel is answered with that party's compensation** (P-5), not ignored. This is AC-SEP-62g's finding: the bus runs a party's commands concurrently (`ConcurrentMessageLimit` 8), so a held execution can land after its cancel.
- **The compensation has a timeout of its own** (P-5): the plan's AC-SEP-63c stops a party during a compensation, and only a timeout brings that to an intervention.
- **A saga started before this release is never compensated by the new rules** (P-5, P-6). The plan's risk row («فصل سابق لـ PLAN-63 — تعويض يدوي») is held in the saga, which knows when it started, rather than in each party, which cannot tell «nothing to undo» from «older».
  - A record executing with no saga at all (the demo's 16 seed records) cannot be cancelled either.
- **The contract keeps its status and end date from before the separation** (P-9): the plan names `TerminatedBySeparationId` only, and a literal restore needs both.
- **Payroll's separation deduction is marked by its `SourceReference`, and a compensation sets it `Rejected`** with its reason (P-7): there is no «cancelled» deduction, and a row is never deleted.
- **A newer active pay profile makes Payroll's compensation fault** (P-7). The plan says only «no reactivation»; a silent skip would end the cancel with the profile still closed and no word of it.
- **The record's other paths learn `Compensating`** (P-6): the intervention's resume, the intervention's status consumer, and the start-up reconciler (`SeparationStatusReconciler`), which would otherwise set a compensating record back to `Executing` at the next start.
- **A separation's step for HR.Contracts' party** (P-9): `PendingRequestsClosed`, as PLAN-62 added `InsuranceClosed`. Every mandatory party has its item (`Sep060DecisionAndChecklistTests.cs`).
- **An employee separated before this release has no recorded eligibility:** a rehire treats him as `RequiresReview` (P-8).
- **The `RequiresReview` rehire's review is recorded by the approver himself, in his own session** (P-8): an action under a policy that requires `hr-management-approver`. HR.Core cannot look up another user's roles, so a name typed by the hirer would prove nothing. It stays the plan's two audited fields, not an engine approval as G-IDA-09's grant is; that is recorded for wave 2.
- **PLAN-62's records left in `AwaitingIntervention` after their saga's cancel are closed** by the migration (P-6): they are the D16 leftovers the plan's end now covers.
- **AcSep63 runs alone** (P-13): it stops services and recreates `hr-contracts-web`.
- **The evidence of record is the PR run's artifact** (D-QA-20): nothing is committed under `acceptance-evidence/AC-SEP-63/`.
- **The demo** gets the repair's dry run, a refused cancel and read-only checks (P-16). Nothing is executed, cancelled, compensated, rehired or repaired there.
- **The work is pushed and merged by you.** The plan's DoD says «local commits only; PLAN-35 is the owner's». The owner's standing instruction since PLAN-38 replaces that (P-18).

**Standing owner instruction on merges** (PLAN-38 to PLAN-62, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-18).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan63-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan63-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan63-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the inventories, the image builds (the migrator's apart), the stack starts and the migrations' first run;
  - each acceptance run (each AC-SEP-63 run apart, the second one included), and each service stop, start and recreation inside it;
  - the GHCR build and the deploy, and every GitHub Actions run.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files) under `artifacts/plan63/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan63/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
- **Keep every wait short: poll a background job with calls of about five minutes at most, never one call near the tool's limit.** PLAN-55 and PLAN-56 stopped three times during one long wait on a job, each stop ended only by the owner's «Try again». PLAN-57..62 polled in short calls.
- **A wait that returns is not the end of anything: the very next action is another wait or check, in the same turn.** A turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:`. PLAN-61's one stop (about four minutes) was a turn that ended on a wait's output.
- Run **one heavy job at a time**: never an image build beside a host test run or a browser check (P-2).
- Stop a process **by its id**, never by a pattern: PLAN-53's watch loop killed its own shell with a pattern that matched itself, and PLAN-59's `pgrep -f` matched its own shell once.
- **Keep the progress file's next step exact before every long wait.** FIX-CAREERS-REF's process ended in the middle of a wait on its server chain, and the machine then rebooted: it stood still about four days, and resumed from its record.

**Waiting — for CI and for your own work.**
- **Never end the turn to wait** for CI or for work you started (a review, a build, a stack, a long check). Wait for it in the turn, as PLAN-49, PLAN-50 and PLAN-57..62 did.
- **For CI:** run `gh pr checks <n> --watch --interval 60` in the foreground with a time limit of about five minutes. When it returns because of the limit, run it again, until every check has finished. A call that returns at the limit is not a refusal: run it again.
  - **For the GHCR build** (P8): `gh run watch <id> --exit-status` blocks until the run ends; give it the same limit of about five minutes and run it again, or poll `gh run view <id> --json status,conclusion`.
  - Do not lean on a background watch whose end may never wake you: PLAN-52 stood still 4 h 51 min after its run had finished.
- **Then act at once:**
  - every check green → merge (P-18), with no question to the owner;
  - a red check → read its log as soon as it fails, without waiting for the other checks; fix it on the release branch, push that branch only, and wait again the same way.
- **A stage that failed from the environment** is rerun with `gh run rerun <id> --job <id>` **the same day**. The images artifact the stages share expires: FIX-CAREERS-REF's rerun four days later could not start. PLAN-62 reran a `CI` job a runner fault had broken (a corrupted assembly name in 34 tests that start PowerShell). Then push a commit, or close and reopen the PR, for a new full run, and record it.
- **Only if this app truly cannot keep you in the turn.** PLAN-51 ended its turn after opening the PR, believing the app would not let it poll, and then asked the owner whether to merge: the merge waited 2 h 09 min. In that case:
  1. End the turn with `WAITING-CI:` (see below), and ask nothing.
  2. On the owner's next message, whatever it says, check **once** with `gh pr checks <n>`.
  3. Every check green → merge at once. A check still running → wait for it in that turn, as above.
  4. Record the path you took, with the times. Do not use GitHub's auto-merge.
- **A run that never starts:** if the PR's run stays queued with no jobs for 15 minutes, look at GitHub's status page. During an Actions incident such a run can be neither cancelled nor rerun. Close and reopen the PR to start a new run on the same HEAD, as PLAN-50 did, and record it.
- **The app's controls:** if the owner turns on **Auto-fix** for the PR, its wake-ups are welcome, but they do not replace your waiting. Never use **Merge when ready**: it squashes, and you merge with `gh pr merge <n> --merge`. If the app's PR tools do not answer, read the checks with `gh`.
- **`WAITING-CI:`** ends the turn with a line that starts with `WAITING-CI:` and names the PR, the run id, its URL and the exact next step.
- Never merge on a guess.

**Blocking decisions.** When a "Stop" condition is hit:
1. Write `BLOCKED:` with the question and options.
2. Commit what is complete.
3. End the turn. **Do not guess.**

---

## Role

You are a senior .NET engineer for HR systems in which ending a person's service, and undoing that end, must leave every service consistent and every older record untouched:
- **process sagas** (MassTransit state machines on PostgreSQL):
  - parties dispatched together and acknowledged out of order;
  - compensation in reverse order of completion, limited by markers;
  - a mode the saga keeps across interventions; timeouts and late or stale acknowledgements;
  - an end that tells every owner of the outcome;
- **the outbox and the inbox:** events published with their save, consumers that run concurrently, idempotence by key;
- **the establishment:** funded positions, their versions with a decision's reference, vacancies;
- **an employee's lifecycle:** terminal statuses from one source, and a rule-bound way back (rehire);
- **payroll that never moves money by itself:** a profile restored with its history snapshot, a settlement or a deduction already approved refused with a reason;
- **EF Core 10 with PostgreSQL:** tenant tables under forced row security, data migrations that lift `FORCE` per table and are proved as a non-superuser migrator, partial unique indexes;
- **ASP.NET Core MVC behind the YARP gateway:** named policies, org-scope stances, antiforgery on every write;
- **acceptance tests on Docker Compose and in CI stage jobs,** including tests that stop services and recreate one, and leave the stack as they found it;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here) and bash;
- **the GHCR release path.**

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), signed in to GitHub with push rights, and you operate the demo server through `ssh hrm-vps`, as PLAN-36..62 did.

**Where things stand** when this prompt was written (2026-12-05):
- **`main` is `47991f7f`:** PLAN-62 merged through PR #65 at 2026-12-04T22:44:32Z; PLAN-61 through PR #64 at 2026-12-03T23:10:48Z; DEMO-PAY through PR #63.
  - **PLAN-62's merge note is the local branch `docs/plan-62-merge-note`** on the owner's machine. PLAN-62 cherry-picked PLAN-61's and deleted its branch.
  - Read the note and `reports/plan62-final-report.md` (§3, §10, §14, §17, §19).
- **The GHCR path is in force** (PR #58): the 17 release images are built in GitHub Actions and pulled by tag; **nothing is built on the server** (`docs/OPS_VPS_SINGLE_HOST.md`, «صور الإصدارات على GHCR»). The branch `ops/ghcr-release-images` and the worktree `/home/omar/HRManagement-ghcr`, if still there, are the owner's: never touch them.
- **The demo server runs PLAN-62's tag `6c2989498f62`** (deployed 2026-12-04T18:34:06Z, previous `efcac7c22d4f`): your rollback target, on GHCR.
  - **The deploy:** every container healthy after it (16); **21 GB were free before its pull**, so expect less now (P-17); its smoke 50 passed, 0 failed, 1 warning (the client-side port probe); its last backup is `/opt/hrm/backups/pre-plan62-20261204T175749Z`.
  - **What the earlier checks leave on every run** is listed in `docs/OPS_VPS_SINGLE_HOST.md`: never touch it.
  - **The sync with Keycloak is required there now** (PLAN-62): `auth-directory-web`'s readiness depends on it. Its 500 directory logins have no Keycloak user (425 active; 75 inactive — Terminated 15, Retired 10, OnLeave 25, Seconded 25).
  - **Its custody:** 220 open assignments (100 `Active` with an old `ReturnedAt` from the old parties) and 200 devices assigned.
  - **Its separations:** 29 records:
    - Draft 10;
    - Executing 16, from the seed, **with no saga row**;
    - Cancelled 3.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
  - **Its Keycloak runs in 1 GiB, at about 950 MiB:** admin work runs in a one-off container of its image, on its network (`scripts/vps/add-demo-user.sh`'s header).
- **PLAN-62 took about 14 h 32 min to its merge** (started 2026-12-04T08:12:37Z):
  - P0 38 min; P1–P3 about 2 h; P4 57 min (of it the reference check, 20 min);
  - P5 4 h 17 min: images, three stacks, leastpriv, the Testcontainers step, the review;
  - P7 1 h 54 min (two runs of the local CI steps in a fresh clone);
  - P8 4 h 22 min, of which 3 h 21 min the older server checks (88 of 90, and 5 of 5 new);
  - CI 3 h 42 min over three runs, beside P8: two races in the test's reads that CI found, and one runner fault; about 1,000 runner-minutes;
  - no stop.
- **The owner's machine** (PLAN-53..62 progress files):
  - Linux 6.14, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last ten plans. Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images (PLAN-62: 16 services in 22.5 min); **the migrator image through `docker compose build`** (21 min; no buildx here, so the job's `docker build` cannot read `COPY --exclude`);
  - a prod-like stack starts in about 15.5 min; the Testcontainers step takes about 17.5 min; the local CI steps 44–47 min;
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale** (Razor parse errors on unchanged files): run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, and `dotnet build-server shutdown` after such a failure;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`, and stalls over HTTP/3. The browser checks launch Chromium without QUIC, probe page by page (`Ux067PageProbe.ProbeEachAsync`), and never run beside a build. **Never confuse the owner's containers with the acceptance stack's**, the only ones AC-SEP-63 stops;
  - **its memory:** with a prod-like stack up, about 3 GB are left (PLAN-60's unit builds were killed then). PLAN-55's and PLAN-59's starts failed under load with the swap full; PLAN-62's AC-OPS-39f hit a segfault under load;
  - a full unit run was once aborted by a test host crash; it passed when rerun with `--blame`;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); the job's Chromium step uses `--with-deps` (sudo): use the Chromium in `~/.cache/ms-playwright`.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - a PR run has 17 checks (about an hour). One acceptance stage can be rerun alone (`gh run rerun <id> --job <id>`), while its images artifact lives;
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`. The last step of `Acceptance` («Every stage job succeeded») fails when the image build or any stage failed;
  - a commit that leaves the code tree unchanged reuses the PR's green run;
  - **the acceptance stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `.github/workflows/ci.yml`, each with a time limit by QA-066's rule (about 1.5 times the measured duration):
    - `lab-main` 35 and `lab-rest` 30;
    - `prodlike` 65: the groups `journey`, `main`, `isolated` and `s2s42` on one stack. It took 35 min 0 s on PR #65, and about 52 min in the nightly run of 2026-12-04;
    - **`prodlike-identity` 47** (PLAN-62's D22): the group `identity` (`AcSep62AccessClearanceTests`) on a stack of its own. It took 21 min 1 s; `prodlike-final` waits for it;
    - `prodlike-cycle`, `prodlike-final`, `prodlike-policy`, `leastpriv`, `meta`.

    Each job starts its own stack. **The acceptance project runs one class at a time,** in an order that changes from run to run;
  - **the prod-like groups:** `journey` (it hires people into agency A first); `main` (19 classes, PLAN-61's `AcSep61LegalTypesSingleEntryTests` among them); `isolated` (8 classes, **each alone in its own test process**); `identity`; `s2s42`, `cycle`, `final`, `pol49`, `leastpriv`;
  - **D-QA-20:** the evidence of record is the PR run's artifact `acceptance-evidence`. Nothing of a local run is committed;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it. The Testcontainers step's filter is `Category=Testcontainers&Category!=ObjectStorage`;
  - **red on `main` and not this plan's:** `scripts/pol049-validate.ps1` and `scripts/acceptance-baseline-validate.ps1`. Record their state before and after; do not chase them.
- **From PLAN-40..62** (their final reports and readiness notes):
  - **PLAN-40 (D-40-6), `PartyAckFlow`:** a transient failure with retries left rethrows and publishes nothing; a business failure, or the last attempt, rolls the party's work back to a savepoint and publishes `*PartyFaulted` once.
  - **PLAN-57:** the outbox guard matches a marked method by its name; every published type is in `docs/EVENT_PUBLISHER_INVENTORY.md` (R4 of `OutboxPublishOrderingArchitectureTests`).
  - **PLAN-53, PLAN-55:**
    - `PayProfileWritersTests` names every writer of a pay profile with its owner, and fails on a new one or a named one that no longer writes;
    - `EmployeePayProfileRules.CreateHistorySnapshot` keeps the profile's history.
  - **PLAN-60:**
    - the record's state machine (`SeparationWorkflowRules`: `Allowed`, `OpenStatuses`, `RefusalFor`) and its partial unique index `IX_SeparationRecords_Tenant_Employee_Open`;
    - `ExecuteSeparationCommand`'s order of checks, which ends the linked contract at the effective date (`SeparationRecordSupport.TerminateLinkedContractAsync`) and starts the saga in one save;
    - `CancelSeparationCommand` from `Draft`, `PendingApproval` or `Approved` only;
    - the decision `DEC-SEP-YYYY-#####` (`AdministrativeDecision.DecisionNumber`);
    - `SeparationSagaFinalizedConsumer` completes the record on success;
    - the dead cancel path and its test were removed then.
  - **PLAN-61:**
    - `StatusChangeSource` (`ManualEdit`, `Correction`, `Medical`, `SeparationCompleted`, `LegalLifecycle`, and `Rehire`, unused until this plan);
    - `TerminalStatusSourceTests`;
    - the catalog: `Termination` has no notice, a `resignation` needs 30 days (or an exception and the sensitive chain), `Death` needs its certificate;
    - **the execution to `Deceased` was left to this plan to prove.**
  - **PLAN-62:**
    - the Auth.Directory cut-off with its snapshot and owner (`IdentityLeaverService`: `CutOffAsync`, `RestoreAsync` — the compensation by owner — and `ReturnAfterStatusAsync`);
    - the status safety net never re-enables a login a separation disabled, and `AuthUsers/Edit` refuses one (D21) — **until this plan's rehire**;
    - the clearance (`SeparationClearanceItem`, `Withdrawn`; Admin.Logistics' and IT.Infra's devices marked by `PendingSeparationRecordId`, their compensation by marker);
    - HR.Health the eighth party, with its card marker; `ISeparationCompleted` version 3, explicit;
    - **D16:** the intervention's cancel of a separation publishes `ICancelSeparationSaga` (`HrContractsApprove`, a reason of 20 characters or more). The saga compensates; **the record stays `AwaitingIntervention`** (this plan's);
    - D12: the saga dedupes its parties; D19: a late acknowledgement replaces the finalize's placeholder of its item;
    - **AC-SEP-62g's finding:** HR.Health's held commands ran after both sagas were `Cancelled`, their acknowledgements ignored, `InsuranceClosed` left open;
    - the fixture's options `AccountAsync`, `CustodyAsync`, `DeviceAsync`, `InsuranceAsync` and `LinkedEmployeesSqlListAsync`; AC-SEP-62 alone in `prodlike-identity`.
- **The code today** (read on `47991f7f`; the plan was written on 2026-10-30, so find code by its content where a line moved):
  - **The saga** (`HR.Contracts.Infrastructure/Sagas/SeparationStateMachine.cs`, 352 lines; its state in `ContractsDbContext.SeparationSagaStates`):
    - `SeparationSagaState` has no `IsCompensating` and no `DecisionNumber`;
    - `MandatoryParties` (eight; also written out in `HR.Contracts.Web/appsettings.json`); `PartyTimeoutMinutes` 30;
    - all parties are dispatched together; `Cancel` in `AwaitingParties` or `AwaitingIntervention` → `StartCompensation` (the completed parties, in reverse order of completion, and Auth.Directory when it faulted) → `Compensating`, or `Cancelled` when none;
    - **in `Compensating`, any `PartyCompleted` counts** (execution or compensation alike), and a `PartyFaulted` opens an intervention;
    - **`Resume` in `AwaitingIntervention` re-dispatches the pending parties with `Compensate = false` and goes to `AwaitingParties`**, even after a compensation fault;
    - `AwaitingIntervention` ignores `PartyCompleted` and `PartyFaulted`; `Compensating` has no timeout;
    - `Cancelled` publishes nothing; the state `Faulted` is unused;
    - `ISeparationSagaFinalized` (in the same file) has `SeparationRecordId` and `Success`; its consumer returns on `Success=false`.
  - **The record:**
    - `SeparationStatus`: Draft, PendingApproval, Approved, Rejected, Executing, AwaitingIntervention, Completed, Cancelled (text);
    - `Executing` → `AwaitingIntervention` or `Completed`; `AwaitingIntervention` → `Executing`;
    - `SeparationWorkflowRules.ExecutingCancelMessage` («إلغاء فصل قيد التنفيذ يتطلب مسار التعويض (PLAN-63)») and `ExecutionCancelReasonMinLength` 20;
    - `CancelSeparationHandler` (`SeparationRecordHandlers.cs`) cancels from `Draft`, `PendingApproval` (its instance withdrawn) or `Approved`;
    - the publisher's `CancelSeparationSagaAsync` has no caller; `ProcessInterventionsController.Cancel` publishes `ICancelSeparationSaga` itself for a separation (D16);
    - the transaction (`ServiceTransaction`) allows `Executing` → `Cancelled`.
  - **HR.Contracts' own party** (`SagaSupportConsumers.cs`): `ContractsSeparationPartyConsumer` acknowledges `contracts:ack`, but `ProcessParties.Contracts` is in no party list, so it never runs.
  - **`ISeparationStepCompleted`:** published by `PublishSeparationStepCompletedAsync` (from `SeparationChecklistException.cs`), with no consumer.
  - **The leaves and advances** (HR.Contracts):
    - `LeaveRequest` and `AdvanceRequest` with `ApprovalStatus` (Pending, Approved, Rejected, Cancelled, Executed), no engine instance;
    - `CancelLeaveRequestHandler` cancels an approved leave (the balance credited back, the transaction cancelled, `PublishLeaveCancelledAsync`), and Payroll's and HR.Core's `LeaveCancelledConsumer` consume it.
  - **HR.Core:**
    - its separation party (`ProcessPartyAckConsumers.cs`) acknowledges `hrcore:ack` and does nothing;
    - `SeparationCompletedConsumer` writes `EmploymentType.Permanent`, and only warns when `TryChangeStatus` refuses;
    - `EstablishmentService.VacatePosition` (Occupied → Vacant) is never called by a separation; `FundedPositionVersionService.AppendFromPositionAsync(position, operationType, effectiveFrom, …, decisionReference)`; `EstablishmentOperationType.Vacated`;
    - a vacancy requisition needs a `Vacant` position (`RequisitionWorkflowRules`);
    - **no screen assigns an existing employee to a funded position**: only the hire closure does (`FundedPositionsController` has `Create`, `Freeze`, `Unfreeze`);
    - `EmploymentStatusRules`: a terminal status moves only to `Anonymized`; `PendingActivation` → Active, Terminated, Resigned, Deceased;
    - `RecruitmentHireClosureService.HireExistingEmployeeAsync` links an existing employee (about `:225`) without changing his status;
    - `IEmployeeStatusChanged` carries `OldStatus` and `NewStatus` as text;
    - its last migration is `LVA057_AttendancePeriods`.
  - **IDCard:** its party revokes the employee's `Active` and `Lost` cards (`Revoked`, `UrgentRevoke`); its compensation restores every urgently revoked card of the employee to `Active`. The last migration is `WF046_CardRequestApproval`.
  - **IT.Infra:** its party revokes every live permission (`SystemPermissionRecord.RevokedAt`, in `IT.Infrastructure.Domain`), and its compensation restores **every** revoked permission of the employee; its devices follow PLAN-62's marker. The last migration is `SEP062_DevicePendingSeparation`.
  - **Admin.Logistics:** its compensation clears this separation's marks and withdraws its items (PLAN-62).
  - **Payroll:**
    - `SeparationPartyConsumer` (`PayrollEventConsumers.cs`) runs `HandleSeparationCompletedHandler`, and its compensation only cancels a `Draft` settlement;
    - the handler snapshots the profile, sets `IsActive=false` and `EffectiveTo`, adds the settlement (`Draft`), an `AdvanceFinalRecovery` deduction and a zero adjustment;
    - `EosStatus`: Draft, Approved, Paid, Cancelled; `DeductionRecord.SourceReference`; `ManualInputApprovalStatus`: Approved, PendingApproval, Rejected;
    - the last migration is `PAY058_DisbursementGovernance`.
  - **Auth.Directory:** `IdentityLeaverService` (above); `EmployeeStatusChangedConsumer`. **HR.Health** and **Records.Archive** have their compensations.
  - **The messages** (`HRManagement.MessageContracts/Commands/ProcessSagaCommands.cs`): `IStartSeparationSaga` and `IExecuteSeparationParty` (no decision number); `ISeparationPartyCompleted` (no `Compensated`); `ISeparationPartyFaulted`.
  - **The bus** (`MassTransitExtensions`): `ConcurrentMessageLimit` 8 per endpoint, so a party's commands are not processed in order.
  - **The policies:** `HrContractsApprove` and `HrContractsWrite` (`hr-admin`, `hr-contracts`); `HrCoreDelete` (`hr-admin` only).
  - **The tests that pin today's refusal of cancelling an executing record** (under `src/Tests/`): `Sep060ExecutionTests` (about `:330`), `ContractLifecycleIntegrationTests` (about `:273`), `Fun002SeparationRecordIntegrationTests` (about `:165`), `SeparationWorkflowRulesTests` (in `Phase7_BusinessLogicDepthTests.cs`, about `:403`), `Sep060SeparationStateMachineTests` (about `:76`).
  - **Where the record follows its saga today** (HR.Contracts):
    - `SeparationRecordsController.Cancel` (`HrContractsApprove`, antiforgery) sends `CancelSeparationCommand(Id, Reason, ActorUserId)`. The record's page shows the cancel when `SeparationPanelModel.CanCancel` (`CanApprove` and `SeparationWorkflowRules.IsCancellable`, from `CancellableStatuses`);
    - `ProcessInterventionsController` is `[OrgScopeCentralOnly]`; its `Resume` and `Cancel` are under `HrContractsWrite`, and the separation's cancel also checks `HrContractsApprove` inline. **Its `Resume` moves the record `AwaitingIntervention` → `Executing`, whatever the saga is doing;**
    - `SeparationInterventionStatusConsumer` moves the record `Executing` → `AwaitingIntervention` when an intervention opens. `ProcessInterventionRequestedConsumer` opens one intervention per saga at a time (`Open`, `Resolved`, `Cancelled`);
    - `SeparationStatusSync.TransitionAsync` moves the record and its `ServiceTransaction` together; a status with no transaction state writes a history row;
    - `SeparationPartyAckChecklistConsumer` completes a party's item unless the saga's state name is `Compensating` or `Cancelled`;
    - **`SeparationStatusReconciler` runs at every start** (`SeparationWorkflowRules.ReconcileFromLegacyFlags`, `LegacyStatus`):
      - a record `Executing` or `AwaitingIntervention` whose saga ended `Completed` or `Cancelled` is set to that end **directly, its transaction untouched**;
      - a started record whose status is not in `IsExecutedOrLater` is set from its saga's state name, and an unknown name means `Executing`.
  - **The tables:** a new tenant table gets its row security with `TenantRlsMigrationHelper.EnableRls`.
  - **The jobs and metrics:** as PLAN-62 found them (`AdvisoryLockKeys`; a counter reaches `/metrics` only on a meter `OpenTelemetryExtensions` lists).
  - **The documents:** `docs/PROCESS_SAGAS.md`, `docs/FUN_002_RECONCILIATION_CHECKLIST.md`, `docs/FUN_002_EXCEPTION_PATHS.md`, `docs/EMPLOYEE_LIFECYCLE.md`, `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/MESSAGE_EVENT_MATRIX.md`, `docs/fun-separation/journey-matrix.json`.
  - **STR-002:** the interim legal pack's exceptions expire on 2027-01-31, and the dashboard has warned since 2026-12-02. AC-SEP-63b's restored profile is read, not calculated; record the date.
- **Lessons for every plan:**
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43). Lift `FORCE` inside the migration for each statement, on each table it reads or writes, as SEP060 does, and prove it as the migrator. This plan's migrations change data (P-5, P-6).
  - **Testcontainers connects as a superuser,** so it cannot show a row-security defect. Prove such things as a non-superuser role.
  - **A new PostgreSQL test uses the connection strings of `PostgreSqlFixture`,** whose idle connections close after seconds. Make sure CI's Testcontainers filter picks up your new classes.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in `docker-compose.acceptance-prodlike.yml`. The `Sagas` section is in `appsettings.json`, which every environment reads.
  - **Personas:** a persona change needs `scripts/acceptance-reset.ps1` before the first start; never write `personas.json` while an image is building. This plan adds none (P-10).
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work: here, every service running as its compose files define it, no saga waiting, no position or request left changed.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - a test posts the URL and the token the page renders (PLAN-44); an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - an approval title holds no long number (PLAN-60): test names use letters;
    - **run a read-only reference check of the class's paths, fields and texts against the source before the first stack** (PLAN-57): PLAN-61's found seven defects, PLAN-62's took 20 minutes;
    - **read a state only after the acknowledgement that makes it** (PLAN-62's CI found a test reading the roles between a compensation's enable and its giving back of the roles), and **read a counter again within a window** (the exporter's scrape cache).
  - **CI builds Release, where a nullable warning is an error** (PLAN-58's `bc4703ce`): run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure and set the limit.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation` (PLAN-53). So does an existing one that starts to write something new (PLAN-56): give it the token check, and update its clients;
    - a value whose name reads as sensitive (account, password, secret, token, national number) that flows into a log, an audit text or a stored field fails `cs/cleartext-storage-of-sensitive-information` (PLAN-55): name things by what they are;
    - a log line that writes a value built from the request or a message is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch:** a literal that looks like a key fails the check even if a later commit removes it (PLAN-56). Never write such a literal; never rewrite history after a push.
  - **The outbox guard matches a marked method by its name** (PLAN-57): two methods with one name confuse it. A new publisher of a type needs its row (`ILeaveCancelled`'s new one, `ISeparationPostCompletionFaulted`).
  - **A consumer runs in its inbox's transaction** (MSG-040): an exception rolls back everything it saved. A status meant to survive a failure commits on the last attempt, as `PartyAckFlow` does (PLAN-40).
  - **The bus runs up to eight messages of one endpoint at once:** never rely on the order of two commands to one party; make each step idempotent and limited by its key.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline** (PLAN-61): unroll the items before counting, and test with 0, 1 and 2.
  - **A read-only subagent cannot write files** (PLAN-61): it returns its findings, and you write them.
  - **AC-INT-37b needs the prod-like journey to have run** (PLAN-61): locally, run `journey` before the isolated classes.
  - **The machine** (P-2): the disk (PLAN-53 filled it once); its memory under a stack start (PLAN-55, PLAN-59) and with a stack up (PLAN-60); stale compiler servers; never delete build outputs while a step uses them; helpers outside the tree; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag (PLAN-50).
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`): PLAN-60 missed a stack's end for 19 minutes.
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD (PLAN-60).
  - **The server:**
    - **the GHCR path** (PLAN-58): images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop (PLAN-56's 8-minute refusal);
    - **run the older server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`** (PLAN-59: a tour that hung silently cost 39 minutes and a rerun of 27 checks);
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated** (PLAN-40, PLAN-54, PLAN-56), leaving the application containers created and not started: run the same deploy again at once;
    - **Keycloak admin work on the demo runs in a one-off container of Keycloak's image on its network,** never inside the Keycloak container (DEMO-PAY, PLAN-61, PLAN-62);
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan63/vps/` (PLAN-48);
    - a server check cleans up what it leaves open, and decodes a page before it compares Arabic text (PLAN-49);
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token (PLAN-55);
    - **when a plan changes what an older server check counts or who may act, that check is adapted, its meaning kept** (PLAN-58's `64dfffff`, PLAN-60's `AcWf43VpsChecks.cs`);
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce` (PLAN-58);
    - **the older server checks are 95:** PLAN-62's 90 and its 5. These fail or flicker from this machine only (PLAN-55..62, FIX-CAREERS-REF, DEMO-PAY). Record them, rerun them alone, and do not chase them:
      - `AC_POL_47_vps_the_migration…` (it reads a file lost with the formatted Windows machine);
      - `AC_POL_49`'s migration check (two policy drafts PLAN-59's checks left);
      - `AC_WF_46` (it reads a 5,000-line tail of a log that grows fast under the checks): it passes alone just after a sweep cycle;
      - `AC_OPS_39_vps_e_Keycloak…`, and `AC_OPS_36e` on this machine's TLS flickers;
      - the browser tours, and AC-IAM-53's and AC-PAY-58's screens, on `ERR_NETWORK_CHANGED`.
  - **Before the push, and before any fix pushed to the release branch:**
    - run the unit suite (its tests scan every source file) and the format check. After a test host crash, rerun it with `--blame`;
    - compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack, by psql;
    - run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
  - **The architecture project's first run after a build** takes about 2 min 25 s, outside the tests (PLAN-51).
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year: between 21:00 and 24:00 UTC its date is already tomorrow's. A separation's dates are Damascus's (PLAN-61).
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-63-sep-saga-compensation-core-effects.md` — **the plan; it is the specification.** Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report.
   - `docs/FUN_002_SEPARATION_GAP_STUDY.md`: G-SEP-05, G-SEP-07, G-SEP-13 and G-SEP-14.
2. **These reports:**
   - `reports/plan62-final-report.md` (§3, §10, §14, §17, §19) and its merge note;
   - `reports/plan60-final-report.md` (the record, the execution, the parties), `reports/plan61-final-report.md` (the single entry, the catalog);
   - `reports/plan40-final-report.md` (`PartyAckFlow`), `reports/plan53-final-report.md` and `reports/plan55-final-report.md` (the pay profile's writers), `reports/plan57-final-report.md` (the outbox guard).
3. **These documents:**
   - `docs/PROCESS_SAGAS.md`, `docs/FUN_002_RECONCILIATION_CHECKLIST.md`, `docs/FUN_002_EXCEPTION_PATHS.md`, `docs/EMPLOYEE_LIFECYCLE.md`;
   - `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/MESSAGE_EVENT_MATRIX.md`, `docs/fun-separation/journey-matrix.json`;
   - the rows D-SEP-6, D-SEP-7, D-WF-1, D-51-2, D-S2S-4 and D-QA-20 of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».
5. `docs/CI_AND_TESTING.md` (the local policy) and `docs/OPS_VPS_SINGLE_HOST.md` (the GHCR path, the disk).

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-62-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-62: the merge of `release/plan-62` is in `git log origin/main --merges --oneline -4`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included.

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only picture at the start of P8, and go on with the local phases.
5. **`gh auth status`** shows an account with push rights to `omardefdev/HRManagement` and the `repo` and `workflow` scopes (P8 starts `deploy.yml`).
6. **Today is before 2027-01-31** (STR-002), or the owner renewed the interim exceptions.

## Decisions — already taken (no owner questions)

The owner accepted the plan's defaults on 2026-10-31 (the wave 1 survey; the rows of `OWNER_DECISIONS_REGISTER.md`). If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-SEP-6, the cancel window:**
  - an `Executing` or `AwaitingIntervention` separation may be cancelled, with a reason of 20 characters or more, by `HrContractsApprove`;
  - a `Completed` one only by a corrective decision (wave 2).
- **An approved or paid settlement:** no automatic reversal of money. The party faults with «تسوية معتمدة — يلزم عكس مالي», into an intervention.
- **A position given to someone else before the cancel:** never written over. HR.Core's party faults, into an intervention.
- **Approved future leaves at the cancel:**
  - pending requests return to `Pending`;
  - the approved leaves the execution cancelled are listed in the compensation's evidence, for manual re-entry;
  - `ILeaveApproved` is never published again by the compensation.
- **D-SEP-7, rehire eligibility:**
  - `Resignation`, `Retirement`, `EndOfContract`, `Medical` → `Eligible`;
  - `Termination`, `Judicial`, `Disciplinary` → `RequiresReview`: a reason and the approval of an `hr-management-approver` who is not the hirer;
  - `Death` → no rehire.
- **D-WF-1:** every decision that ends a person's service passes an approval on the server (PLAN-60's chains, unchanged here).
- **D-51-2:** the module's two policies and their configurable roles.
- **D-S2S-4:** a check that cannot answer refuses.
- **D-QA-20:** the evidence of record is the PR run's artifact.

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-63-sep-saga-compensation-core-effects` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-62-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #65, its run, its merge commit), and say so;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first, as PLAN-54..62 did;<br>&nbsp;&nbsp;– then delete `docs/plan-62-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Never commit another task's prompt or progress file,** and never touch `fix/candidate-notifications` or its files.<br>• **One plan at a time:** no locks and no second clone. |
| P-2 | **The machine (Linux): awake, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan63 --why="PLAN-63" sleep infinity`, detached. Record its PID in `artifacts/plan63/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache. Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build and every stack start.<br>&nbsp;&nbsp;– Build an image only with at least 12 GB free. Below that, prune this repository's build cache and remove this plan's unused images first;<br>&nbsp;&nbsp;– a watch that stops a build near 2 GB free stops it **by its PID**;<br>&nbsp;&nbsp;– if 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line — the owner frees space.<br>• **The memory, before a stack start:**<br>&nbsp;&nbsp;– nothing heavy beside it: no build, no test host, no browser, no idle stack of this repository;<br>&nbsp;&nbsp;– read `uptime` and `free -m` first, and start only when the load is below the number of CPUs;<br>&nbsp;&nbsp;– a start that fails from the load (a health check timing out, a 401 during the identity sync, a segfault) is retried after the load falls, three times at most, each failure and its cause recorded;<br>&nbsp;&nbsp;– no unit or solution build while a stack is up.<br>• **The images:** one service at a time from the local base images (`acceptance-up.ps1 -UseLocalBaseImages`, and the helpers PLAN-53..62 kept outside the tree).<br>&nbsp;&nbsp;– This plan changes ServiceDefaults (the party base's flag), MessageContracts, HR.Contracts, HR.Core, IDCard, IT.Infra, Payroll and Auth.Directory (six migrations in five services), and the tests;<br>&nbsp;&nbsp;– build every service image once from this tree, and **the migrator image** through `docker compose build`;<br>&nbsp;&nbsp;– then rebuild only the images a fix reaches. Never commit a helper.<br>• **One heavy job at a time:** never an image build beside a host test run or a browser check.<br>• **After an image build,** check that every service image and the migrator were rebuilt from this tree. A failed build leaves stale images, and a `-NoBuild` run on them proves nothing.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers off (see «Where things stand»), naming each step not run and why. |
| P-3 | **The baseline (plan 0.2–0.3),** into `reports/plan63-baseline.md`.<br>• **0.2:** the build, and the plan's filter `Int003\|Fun002\|G3Separation\|SagaPartyCompensation\|SeparationSagaCompensation\|Sep06` on the unit and integration projects, green or each failure recorded.<br>• **0.3, the data, on a fresh prod-like stack and on the demo (read-only):**<br>&nbsp;&nbsp;– funded positions `Occupied` by an employee in a terminal status (they feed the repair, P-4);<br>&nbsp;&nbsp;– employees in a terminal status with an `Active` contract;<br>&nbsp;&nbsp;– the saga rows by state, those in `Compensating` named;<br>&nbsp;&nbsp;– records `AwaitingIntervention` whose saga is `Cancelled` (PLAN-62's D16 leftovers, P-6), transactions still `Executing` whose record and saga are `Cancelled`, and records `Executing` with no saga row;<br>&nbsp;&nbsp;– settlements by status; pay profiles closed by a separation (their marker does not exist yet: by the separation's history snapshot);<br>&nbsp;&nbsp;– pending and approved leaves and advances of employees in a terminal status.<br>• **The paths:** every test, helper and server check that cancels, compensates or resumes a separation, counts its parties or items, hires an existing employee, or reads `ISeparationStepCompleted`; and the five tests that pin today's refusal (P-12).<br>• **The repair's prediction** on the stack and on the demo: the positions it would vacate. |
| P-4 | **HR.Core's party: the position and the status (plan §1).**<br>• **`SeparationEffect`** (`HR.Core.Domain/Entities/SeparationEffect.cs`) and `<ts>_SEP063_SeparationEffects` (no byte order mark; the tenant column and row security; the employee's rehire columns of P-8 in the same migration):<br>&nbsp;&nbsp;– one row per separation: `SeparationRecordId` (unique), `EmployeeId`, `VacatedPositionId`, `PreviousEmploymentStatus`, `ExecutedAt`, `CompensatedAt`.<br>• **`SeparationHrCoreEffectsService.ExecuteAsync`** (`HR.Core.Infrastructure/Services/Separation/`):<br>&nbsp;&nbsp;– the employee exists;<br>&nbsp;&nbsp;– `EmploymentStatusRules.CanTransition(current, MapSeparationType(type))`, or an Arabic exception naming both statuses — a business failure, so the party faults;<br>&nbsp;&nbsp;– the position the employee occupies vacated (`VacatePosition`), with `AppendFromPositionAsync(Vacated, EffectiveDate, decisionReference: DecisionNumber)`;<br>&nbsp;&nbsp;– the `SeparationEffect` saved in the same save; idempotent by the record's id.<br>• **The party** (`ProcessPartyAckConsumers`, through the party base): the evidence `hrcore:vacated:{positionId}`, or `hrcore:no-position` (rule 2, not an error).<br>• **Its compensation:** the position occupied again when it is still `Vacant` and no vacancy requisition is open on it — an `Occupied` version «تعويض فصل ملغى», `CompensatedAt` set. Otherwise it faults: «المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم تدخل».<br>• **`DecisionNumber`** on `IStartSeparationSaga` and `IExecuteSeparationParty` (`=> null`) and on the saga's state, filled by `ExecuteSeparationCommand` from the record's decision.<br>• **`SeparationCompletedConsumer` (HR.Core):**<br>&nbsp;&nbsp;– the employment type from the employee's last `EmploymentRecord`;<br>&nbsp;&nbsp;– the rehire eligibility (P-8);<br>&nbsp;&nbsp;– a refused transition is never only a warning: it publishes `ISeparationPostCompletionFaulted` (`SeparationRecordId`, `Reason`) through its outbox (its row in the inventory).<br>• **`SeparationPostCompletionFaultedConsumer`** (`HR.Contracts.Infrastructure/Consumers/`):<br>&nbsp;&nbsp;– it opens a `ProcessIntervention` of type `Separation` («تعذر تطبيق الحالة في HR.Core: …») and sets `SeparationRecord.PostCompletionIssue = true`;<br>&nbsp;&nbsp;– the record stays `Completed`: this intervention is a person's to resolve (no resume, no cancel), and the record's page shows the issue.<br>• **The repair:**<br>&nbsp;&nbsp;– `POST api/establishment/admin/vacate-separated` (`HrCoreDelete`; its controller `[OrgScopeCentralOnly]` with its reason; antiforgery, with its antiforgery GET): the positions `Occupied` by an employee in a terminal status, listed (`dryRun`, the default) or vacated with a `Vacated` version «PLAN-63: إصلاح فصل سابق»;<br>&nbsp;&nbsp;– `scripts/sep063-vacate-orphan-positions.ps1` (`-DryRun` by default; `-Apply` to vacate).<br>• **Rules:** the vacate happens in the party, not at the completion, so the compensation covers it (rule 1); the unit's head and the delegations are not touched here (rule 3, wave 2). |
| P-5 | **The saga: the mode, the late acknowledgements, the end (plan §2).**<br>• **`SeparationSagaState`:**<br>&nbsp;&nbsp;– `IsCompensating`, set by `StartCompensation`;<br>&nbsp;&nbsp;– `CompensatesByMarker`, true for a saga this release starts (false for an older row);<br>&nbsp;&nbsp;– `DecisionNumber` (P-4).<br>• **`<ts>_SEP063_SeparationSagaCompensation`** (HR.Contracts): the columns; an existing row in `Compensating` → `IsCompensating = true`; with P-6's changes. `FORCE` lifted per table for its statements and put back, proved as the migrator.<br>• **`ISeparationPartyCompleted.Compensated`** (`=> false`), set by every publisher of the acknowledgement: `SeparationPartyAckConsumerBase` (`PartyAckConsumerBase.cs`, six parties) and the parties that publish their own (HR.Core's, Payroll's, HR.Contracts').<br>• **The saga takes an acknowledgement in its own mode:** an execution acknowledgement while executing, a compensation acknowledgement while compensating.<br>• **`Resume`:** `Compensate = IsCompensating`; back to `Compensating` when compensating, to `AwaitingParties` otherwise. It re-sends only the pending parties (a faulted party stays pending). **A resume that finds nothing pending** ends the saga by its mode.<br>• **A late acknowledgement:**<br>&nbsp;&nbsp;– in `AwaitingIntervention`, when it matches the mode, it is recorded (`MarkCompleted`); when nothing is left pending, the saga ends by its mode (the completion, or the end of the compensation). **The intervention it leaves without a resume is closed** by `SeparationSagaFinalizedConsumer`: `Resolved`, «اكتملت الأطراف بعد التدخل (النظام)»;<br>&nbsp;&nbsp;– **an execution acknowledgement in `Compensating`, in `Cancelled`, or in an intervention while compensating** is answered with that party's compensation: a command that ran after its saga's cancel (AC-SEP-62g's finding). In `Compensating`, the cancel then waits for its compensated acknowledgement.<br>• **The compensation's timeout:** the same `PartyTimeoutMinutes`, scheduled by `StartCompensation`. It opens an intervention, `IsCompensating` kept.<br>• **The end:** `Cancelled` publishes `ISeparationSagaFinalized(Success=false, Cancelled=true)`; the unused state `Faulted` goes. No `ISeparationCompleted` goes out from `Compensating` or after (rule 3, a test of state).<br>• **The checklist:** `SeparationPartyAckChecklistConsumer` reads the flag and `IsCompensating`, not the saga's state name: a compensation's acknowledgement, or any acknowledgement while compensating, completes no item.<br>• **A saga started before this release** (`CompensatesByMarker=false`): a cancel that reaches it compensates nothing, and opens an intervention «فصل سابق لـ PLAN-63 — تعويض يدوي» (the record's command refuses first, P-6).<br>• **Rules 1 and 2:**<br>&nbsp;&nbsp;– the compensation commands go out in reverse order of completion;<br>&nbsp;&nbsp;– every compensation is idempotent and limited to its `SeparationRecordId`.<br>• **`Sagas:Separation:LegacyCompensationAckParties`** (empty by default): a party named there may acknowledge a compensation without the flag (an older service still deployed); every use is logged.<br>• **A cancel that reaches the saga before its start is retried, never lost** (its missing instance). |
| P-6 | **The record's cancel, and its end (plan §2).**<br>• **`SeparationStatus.Compensating`** («قيد التعويض»), added at the end:<br>&nbsp;&nbsp;– `Executing` or `AwaitingIntervention` → `Compensating` → `Cancelled`;<br>&nbsp;&nbsp;– `Compensating` → `AwaitingIntervention` on a fault or a timeout; `AwaitingIntervention` → `Compensating` on a resume while compensating;<br>&nbsp;&nbsp;– **an open status:** the partial unique index's filter includes it (the migration recreates the index);<br>&nbsp;&nbsp;– the direct move `Executing` → `Cancelled` stays refused: a cancel goes through `Compensating`. `ExecutingCancelMessage` no longer names a plan;<br>&nbsp;&nbsp;– every move goes through `SeparationStatusSync.TransitionAsync`, so the transaction follows (it stays `Executing` with a history row while compensating).<br>• **`CancelSeparationCommand` after the execution** (D-SEP-6):<br>&nbsp;&nbsp;– from `Executing` or `AwaitingIntervention`: `HrContractsApprove` and a reason of 20 characters or more. `CancellableStatuses` gains both, so the record's page offers the cancel there;<br>&nbsp;&nbsp;– `ICancelSeparationSaga` through the outbox (`CancelSeparationSagaAsync`), and the record `Compensating` with its actor, in one save;<br>&nbsp;&nbsp;– from `AwaitingIntervention`, it closes the record's open intervention (`Cancelled`, with the reason), whichever page it came from;<br>&nbsp;&nbsp;– `Completed` → «يلزم قرار تصحيحي لإلغاء فصل مكتمل» (wave 2);<br>&nbsp;&nbsp;– a record executing with no saga row (the demo's seed), or with a saga from before this release → «فصل سابق لـ PLAN-63 — تعويض يدوي», nothing changed.<br>• **One cancel path:** `ProcessInterventionsController.Cancel` for a separation goes through `CancelSeparationCommand`, in place of PLAN-62's direct publish.<br>• **The intervention's other moves:**<br>&nbsp;&nbsp;– its `Resume` moves the record to `Compensating` when the saga is compensating (`IsCompensating`), to `Executing` otherwise;<br>&nbsp;&nbsp;– `SeparationInterventionStatusConsumer` moves a `Compensating` record to `AwaitingIntervention` too.<br>• **`SeparationSagaFinalizedConsumer`:** `Cancelled=true` → the record `Cancelled` and its transaction `Cancelled` (by `SeparationRecordId`, in one save), its open clearance items `Withdrawn`, its clearance status recomputed, an intervention left open closed (P-5). `Success=true` stays as it is.<br>• **The start-up reconciler** (`SeparationStatusReconciler`, every start):<br>&nbsp;&nbsp;– `IsExecutedOrLater` and its list of running statuses include `Compensating`, and `LegacyStatus` maps a saga's `Compensating` to `Compensating`. Otherwise it would set a compensating record back to `Executing` at the next start;<br>&nbsp;&nbsp;– its rule for a saga ended `Cancelled` cancels the transaction too, as the finalized consumer does.<br>• **PLAN-62's leftovers:** a record left `AwaitingIntervention` after its saga's cancel is set to `Cancelled` by the reconciler at the next start, its transaction left `Executing`. The migration closes both — such a record still waiting, and a transaction still `Executing` whose record and saga are `Cancelled` — with «PLAN-63: إلغاء سابق اكتمل تعويضه». P-3 counts them (expected: none on the demo).<br>• **The record's page:** the cancel for the approver with its reason, `Compensating` and its parties, and `PostCompletionIssue`.<br>• **The five tests that pin today's refusal flip** (P-12). |
| P-7 | **Every party's compensation, by its marker (plan §2).**<br>• **IDCard:**<br>&nbsp;&nbsp;– `IssuedCard.RevokedBySeparationId` and `StatusBeforeSeparation`, set by the party;<br>&nbsp;&nbsp;– the compensation gives back what the party changed on the cards this separation marked — the status (`StatusBeforeSeparation`), `RevokedAt` and `UrgentRevoke` — and only on those: a card that was `Lost` goes back to `Lost`, never to `Active`, and an older urgent revocation stays;<br>&nbsp;&nbsp;– `<ts>_SEP063_CardSeparationMarkers`.<br>• **IT.Infra:**<br>&nbsp;&nbsp;– `SystemPermissionRecord.RevokedBySeparationId`, set by the party;<br>&nbsp;&nbsp;– the compensation restores only the marked permissions; the devices follow PLAN-62;<br>&nbsp;&nbsp;– `<ts>_SEP063_PermissionSeparationMarker`.<br>• **Payroll:**<br>&nbsp;&nbsp;– `EmployeePayProfile.DeactivatedBySeparationId`, set by `HandleSeparationCompletedHandler`; the handler's `AdvanceFinalRecovery` deduction carries the separation in its `SourceReference`;<br>&nbsp;&nbsp;– the compensation reactivates the marked profile (`IsActive=true`, `EffectiveTo=null`, a history snapshot) — a new named writer in `PayProfileWritersTests`, with its reason. When a newer active profile exists, it reactivates nothing and faults: «يوجد ملف أجر أحدث — يلزم تدخل»;<br>&nbsp;&nbsp;– the separation's unapplied deductions (`AppliedInRunId` empty) → `Rejected` with «تعويض فصل ملغى» in `DecisionNote`; the `Draft` settlement (found by `SeparationRecordId`) → `Cancelled`. The handler's zero `PayrollAdjustment` stays: it moves no money;<br>&nbsp;&nbsp;– an `Approved` or `Paid` settlement, or a separation deduction already applied in a run → it faults: «تسوية معتمدة — يلزم عكس مالي»;<br>&nbsp;&nbsp;– `<ts>_SEP063_PayProfileSeparationMarker`.<br>• **HR.Core:** P-4. **HR.Contracts' party:** P-9.<br>• **Verified only:** Admin.Logistics (PLAN-62's marker), Auth.Directory (`RestoreAsync`), HR.Health (its card marker), Records.Archive.<br>• **Rule 1, per party:** a unit test plants a historical row the separation did not change (an old lost card, an old revoked permission, an older inactive profile, an old returned custody, an older pending request) and proves the compensation leaves it. |
| P-8 | **Rehire (plan §4).**<br>• **The eligibility** on `Employee` (in `SEP063_SeparationEffects`):<br>&nbsp;&nbsp;– `RehireEligibility` (`Eligible`, `RequiresReview`, `Ineligible`; empty for a separation from before this release), `LastSeparationRecordId`, `LastSeparationType`;<br>&nbsp;&nbsp;– set by `SeparationCompletedConsumer` from `Separation:Rehire:EligibilityByType` (D-SEP-7).<br>• **`EmployeeLifecycleService.Rehire`:**<br>&nbsp;&nbsp;– `Terminated`, `Resigned` or `Retired` → `PendingActivation`, with the source `StatusChangeSource.Rehire` only;<br>&nbsp;&nbsp;– `Deceased`, `Merged` and `Anonymized` are refused;<br>&nbsp;&nbsp;– `TerminalStatusSourceTests` follows: `Rehire` is the one way out of a terminal status.<br>• **The hire's link** (`RecruitmentHireClosureService`, about `:225`), for an employee in a terminal status:<br>&nbsp;&nbsp;– `Eligible` → `Rehire`;<br>&nbsp;&nbsp;– `RequiresReview`, or no eligibility recorded (separated before this release) → only with a recorded review whose approver is not the hirer;<br>&nbsp;&nbsp;– `Ineligible`, or `Deceased` → refused with its message;<br>&nbsp;&nbsp;– the hire's page says why, and what is missing.<br>• **The review** (the plan's two audited fields, `RehireReviewReason` and `RehireApproverId`) **is recorded by the approver himself, in his own session:** an action on the employee's page under a named policy that requires `hr-management-approver` (D-51-2's configurable roles), with antiforgery and its org-scope stance. The reason has 20 characters or more; the approver is the signed-in user. HR.Core cannot look up another user's roles, and a name typed by the hirer would prove nothing.<br>• **Auth.Directory:** `IdentityLeaverService.ReactivateForRehireAsync`, called by `EmployeeStatusChangedConsumer` on a terminal → `PendingActivation` change:<br>&nbsp;&nbsp;– only the logins a separation disabled (`IdpDisabledBySeparationId` set, PLAN-62's readiness note); a login disabled for another reason (security) stays disabled, and its evidence says so;<br>&nbsp;&nbsp;– `enabled=true` and the default role only: the old roles are never given back, and the snapshot (`IdpRemovedRolesJson`) is not used;<br>&nbsp;&nbsp;– the disable fields and the snapshot cleared, `IsActive=true`;<br>&nbsp;&nbsp;– the hire party (PLAN-62) treats a login still being re-enabled as transient.<br>• **The previous episode** (its record, its settlement) is never deleted or changed. Closing its deductions is PLAN-64's. |
| P-9 | **HR.Contracts as a party (plan §3).**<br>• **`ProcessParties.Contracts` first in `MandatoryParties`,** in the code and in `appsettings.json` (nine parties).<br>• **A new step `PendingRequestsClosed`** («إغلاق الطلبات المعلقة»), `PartyAck`, the party `HR.Contracts`, added at the end — as PLAN-62 added `InsuranceClosed`: records not executed get it; the journey matrix follows.<br>• **`ContractsSeparationPartyConsumer`** (through `PartyAckFlow`):<br>&nbsp;&nbsp;– the employee's pending leave and advance requests → `Cancelled` «إنهاء خدمة», with `CancelledBySeparationId`;<br>&nbsp;&nbsp;– his approved leaves that start after the effective date → cancelled through the leave's own cancellation (the balance credited back, the transaction cancelled, `ILeaveCancelled` published — its new publisher's row in the inventory), with the same marker;<br>&nbsp;&nbsp;– the evidence `contracts:leave={n}:advance={m}`.<br>• **The contract's marker,** set by `ExecuteSeparationCommand` when it ends the linked contract: `Contract.TerminatedBySeparationId`, `StatusBeforeSeparation`, `EndDateBeforeSeparation`.<br>• **Its compensation:**<br>&nbsp;&nbsp;– the contract back to its status and end date from before;<br>&nbsp;&nbsp;– the pending requests with this marker back to `Pending`;<br>&nbsp;&nbsp;– the approved leaves it cancelled listed in its evidence, for manual re-entry; no `ILeaveApproved` again.<br>• **`<ts>_SEP063_ContractsCompensationMarkers`:** the contract's and the requests' markers, and `PostCompletionIssue`.<br>• **`ISeparationStepCompleted`:** no longer published; the interface `[Obsolete]`. |
| P-10 | **The leaver fixture; no new persona.**<br>• **`AcceptanceLeaverFixture`** learns new options, made on the products' own screens, by the people who own them:<br>&nbsp;&nbsp;– **a funded position:** through a hire on the hire path when the scenario can afford one (as AC-HCM-29 hires; the hired person is then the leaver). Otherwise, **one named SQL allowance** occupies a vacant agency-A position with the copy and writes its `Occupied` version: no screen assigns an existing employee to a position;<br>&nbsp;&nbsp;– **an active contract,** activated on HR.Contracts' own path, so the copy has an active, priced pay profile;<br>&nbsp;&nbsp;– **an old lost card** (issued through IDCard's approval, as AC-WF-46 drives it, then reported lost) beside an active one;<br>&nbsp;&nbsp;– **an old returned custody** (PLAN-62's custody, returned with proof) and **an old revoked IT permission** (granted, then revoked, on IT's screens);<br>&nbsp;&nbsp;– **a pending leave, an approved leave starting after the effective date, and a pending advance.**<br>• **The rehire subjects are copies separated by the journey itself:**<br>&nbsp;&nbsp;– an eligible one: a resignation with its notice exception, or a retirement;<br>&nbsp;&nbsp;– a disciplinary one;<br>&nbsp;&nbsp;– a death, with its certificate: PLAN-61's `Death` proved executed to `Deceased`.<br>• **`personas.json` stays at 73.**<br>• **Two more named SQL allowances:** AC-SEP-63d's `Retired` (the plan's «تجهيز SQL موثق»), and AC-SEP-63g's «someone else» in the vacated position, undone in its cleanup.<br>• **Every allowance is listed** in `sep063-validate.ps1` with its reason.<br>• **The templates are never changed.** |
| P-11 | **AC-SEP-63a..h** (`AcSep63SagaCompensationTests`; `[RequiredAcceptance]`; the eight evidence elements; a new copy per scenario; nothing left open; repeatable on one stack). **Every service it stops or recreates is back as its compose files define it at the end, whatever happened.** A scenario that needs a saga still waiting holds one party back: its service stopped before the execution. **When a scenario then cancels, the held execution runs as soon as the service starts, and is answered with its compensation (P-5): the scenario waits for that compensation's acknowledgement before it ends.**<br>• **a (the vacate):**<br>&nbsp;&nbsp;– a copy that occupies a funded position, executed (`Termination`, today) to `Completed`;<br>&nbsp;&nbsp;– the position `Vacant`, its `Vacated` version carrying the decision's number; the party's evidence `hrcore:vacated:{positionId}`;<br>&nbsp;&nbsp;– `central-a` creates a vacancy requisition on it (cancelled at the end).<br>• **b (the cancel while executing):**<br>&nbsp;&nbsp;– the copy with its history and requests, executed with `hr-health-web` stopped;<br>&nbsp;&nbsp;– `a-contracts-checker` cancels it with a reason on the record's page → `Compensating`, then `Cancelled`;<br>&nbsp;&nbsp;– then: the pay profile active again with its amounts as before, the contract `Active` with its earlier end date, the position occupied by the copy, the old lost card `Lost` and the other `Active`, the old returned custody still returned, the old revoked permission still revoked, the pending leave and advance `Pending`, the transaction `Cancelled`;<br>&nbsp;&nbsp;– **negative:** no `ISeparationCompleted` in the whole path (HR.Core's status unchanged; Auth.Directory's safety net never ran);<br>&nbsp;&nbsp;– then `hr-health-web` started → its held execution's late acknowledgement is answered with its compensation (its card as before).<br>• **c (the compensation interrupted):**<br>&nbsp;&nbsp;– `hr-contracts-web` recreated with `Sagas__Separation__PartyTimeoutMinutes=1` (an overlay file);<br>&nbsp;&nbsp;– a copy executed with `hr-health-web` stopped; once IDCard acknowledged, `idcard-web` stopped and the separation cancelled;<br>&nbsp;&nbsp;– → the compensation times out into its intervention, `IsCompensating` kept, the record `AwaitingIntervention`;<br>&nbsp;&nbsp;– the intervention resumed **while `idcard-web` is still stopped** → the record and the saga `Compensating` again. Resumed after the start instead, the late acknowledgement would have ended the saga by itself (P-5), and the resume would prove nothing;<br>&nbsp;&nbsp;– `idcard-web` started → the compensation completes → `Cancelled`. If the one-minute timeout comes first, the late acknowledgement ends it the same way;<br>&nbsp;&nbsp;– **negative:** the resume never executed: after the cancel, the record is never `Executing` again and the saga never back in `AwaitingParties`; IDCard's cards are back to their earlier status. The harness test checks the message itself;<br>&nbsp;&nbsp;– both services restored.<br>• **d (the status refused):**<br>&nbsp;&nbsp;– a copy approved and decided while `Active`, then `Retired` by its named allowance, then executed;<br>&nbsp;&nbsp;– → HR.Core's party `Faulted` with the transition's message, the record `AwaitingIntervention`, its intervention naming the party — no silent warning;<br>&nbsp;&nbsp;– cleanup: cancelled through its intervention, with a reason → `Cancelled`.<br>• **e (the pending requests):**<br>&nbsp;&nbsp;– the copy with a pending leave, a pending advance and an approved leave starting after the effective date, executed;<br>&nbsp;&nbsp;– → all three `Cancelled` with this separation's marker; the approved leave's balance credited back;<br>&nbsp;&nbsp;– Payroll consumed `ILeaveCancelled` (its inbox's record of that message); the party's evidence `contracts:leave=2:advance=1`.<br>• **f (rehire):**<br>&nbsp;&nbsp;– an eligible copy, separated by the journey → `Eligible`;<br>&nbsp;&nbsp;– `central-a` hires it on the recruitment path, linking the record → `PendingActivation`, then `Active` after the hire saga;<br>&nbsp;&nbsp;– its Keycloak user enabled with `hr-employee` and `default-roles-*` only, none of its old roles;<br>&nbsp;&nbsp;– **negatives:** a disciplinary copy without a review → refused; after `a-management-approver` records the review with its reason → accepted; `central-a` cannot record a review (403); a death copy (executed to `Deceased`) → refused, always.<br>• **g (the position taken):**<br>&nbsp;&nbsp;– a copy with a position, executed with `hr-health-web` stopped → its position vacated (the party's evidence);<br>&nbsp;&nbsp;– the position given to someone else (its named allowance), then the separation cancelled;<br>&nbsp;&nbsp;– → HR.Core's compensation `Faulted` («المنصب أُسند لغيره …»), the record `AwaitingIntervention`; the new assignment intact;<br>&nbsp;&nbsp;– cleanup: the other assignment undone (the same allowance), the intervention resumed → `Cancelled`; `hr-health-web` started.<br>• **h (the late acknowledgement):**<br>&nbsp;&nbsp;– `hr-contracts-web` with the one-minute timeout; `hr-health-web` and `records-archive-web` stopped → the saga times out into its intervention;<br>&nbsp;&nbsp;– `hr-health-web` started → its late acknowledgement recorded;<br>&nbsp;&nbsp;– the intervention resumed → only Records.Archive sent again: HR.Health is not, and executed once (its inbox and its card show one execution);<br>&nbsp;&nbsp;– `records-archive-web` started → `Completed`; both services restored.<br>• **The class leaves** every service as defined, no saga waiting, no intervention open, no requisition open, and no position or request it changed. |
| P-12 | **What this plan changes for older tests and checks** (each adapted with its meaning kept; a test whose premise flipped changes, with its reason in the report).<br>• **The five tests that pin «إلغاء فصل قيد التنفيذ يتطلب مسار التعويض (PLAN-63)»** (`Sep060ExecutionTests`, `ContractLifecycleIntegrationTests`, `Fun002SeparationRecordIntegrationTests`, `SeparationWorkflowRulesTests` in `Phase7_BusinessLogicDepthTests.cs`, `Sep060SeparationStateMachineTests`): their premise flipped. Each now proves the cancel's new rule: accepted from `Executing` and `AwaitingIntervention` with its policy and reason (to `Compensating`), refused without them, refused from `Completed` with the corrective decision's message; the direct move `Executing` → `Cancelled` still refused.<br>• **The reconciler's tests** (`Sep060RollbackMappingTests`, `Sep060RollbackReadingTests`, `Sep060SeparationStateMachineTests`): `Compensating` is executed-or-later, and a saga ended `Cancelled` cancels the transaction too.<br>• **The ninth party and its item:** the tests that count parties or items (`Sep060DecisionAndChecklistTests.cs`, `Fun002SeparationJourneyTests.cs`, `Sep060ExecutionTests`, and the integration saga tests that set their own parties) follow; an executed separation now waits for HR.Contracts' party too.<br>• **The sagas' tests:** `Sep062SagaCompensationTests`, `G3SeparationMidSagaFailureIntegrationTests`, `Fun002SeparationSagaIntegrationTests` and `Int003ProcessSagaTests` follow the mode, the flag and the end.<br>• **The parties' compensation tests** (IDCard, IT.Infra, Payroll) move to their markers.<br>• **AC-SEP-62g:** its records now end `Cancelled` (not `AwaitingIntervention`), and HR.Health's held command is compensated; its meaning (the logins given back exactly; a security-disabled one kept) stays.<br>• **AC-SEP-60, AC-SEP-61:** their item counts and parties; any cancel they make.<br>• **The guards:** `PayProfileWritersTests` (the new writer), `TerminalStatusSourceTests` (the rehire), `OutboxPublishOrderingArchitectureTests` (the new publishers), `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, the TEN-002 tests (the new table).<br>• **The hire's tests** (`RecruitmentHireClosure*`) follow the link's rule.<br>• **The server checks:** a check that reads a separation's parties, items or end reads the new state, its meaning kept. |
| P-13 | **CI placement and local testing.**<br>• **`tests/acceptance/ci-scope.json`:** `AcSep63SagaCompensationTests` in `prodLike[]`, `required: true`, run alone (it stops services and recreates `hr-contracts-web`):<br>&nbsp;&nbsp;– in the `prodlike-identity` job's stack after AC-SEP-62, as a group of its own;<br>&nbsp;&nbsp;– or, if that job's measured time would pass 60 minutes, in a stage job of its own. Then `ci-scope.json`, the matrix of `ci.yml`, `CiStepsParityTests` and `prodlike-final`'s wait follow.<br>• `ac-ownership.json`: `AC-SEP-63` (PLAN-63, `provesClaim: true`, its reason).<br>• **The job's limit** follows QA-066's rule: the local measurement first, then the PR's first run, about 1.5 times the measured duration.<br>• **The new PostgreSQL classes** carry `Category=Testcontainers`, so that CI's filter runs them.<br>• **Local testing** (the owner's rule of 2026-11-06): only what this plan touches; the full suite runs once in CI.<br>• **The plan's own filters** (its «Verification»), on the host: `Sep063\|SeparationStateMachine\|EmploymentStatusRules\|Rehire\|SagaPartyCompensation` on the unit project, and `Sep063\|Int003\|Fun002\|G3Separation\|RecruitmentHireClosure` on the integration project (with `RUN_TESTCONTAINERS=true`).<br>• **A fresh prod-like stack** (`scripts/acceptance-reset.ps1`, then `scripts/acceptance-up.ps1 -Profile ProdLike -UseLocalBaseImages -NoBuild`), under `RUN_ACCEPTANCE=true` and `ACCEPTANCE_REQUIRE_ALL=true`:<br>&nbsp;&nbsp;– the migrations' counts and the repair's dry run against P-3; then `scripts/sep063-vacate-orphan-positions.ps1 -Apply` on that stack, its result recorded (the plan's DoD);<br>&nbsp;&nbsp;– the `journey` group first;<br>&nbsp;&nbsp;– `AcSep63SagaCompensationTests` alone, then **again alone on the same stack**;<br>&nbsp;&nbsp;– `AcSep62AccessClearanceTests` alone;<br>&nbsp;&nbsp;– then the `main` group; then each class of `isolated` alone; then the `s2s42` group with its overlays and recreated services;<br>&nbsp;&nbsp;– `scripts/acceptance-evidence-summarize.ps1`, then `down -v`.<br>• **`leastpriv`** (six migrations): `AcOps38FirstBootTests` and `AcTen48LeastPrivilegeTests`.<br>• **The lab stack's `journey` and `main` groups:** the parties' changes are theirs too.<br>• **E2E:** in CI only.<br>• **Then** the seeded counts of `scripts/acceptance-verify.ps1` by psql (`DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-14 | **Scripts.**<br>• Every new or changed `.ps1` is ASCII-only, 5.1-compatible in syntax, and runs here with `pwsh -NoProfile -File …`.<br>• **`scripts/sep063-validate.ps1`** has a `-SelfTest` with planted defects, as `sep062-validate.ps1` does. It checks at least:<br>&nbsp;&nbsp;– the class required in its group, with `[RequiredAcceptance]`;<br>&nbsp;&nbsp;– `Resume` sends `Compensate = IsCompensating`; no `ISeparationCompleted` is published from `Compensating` or after; `Cancelled` publishes its finalization;<br>&nbsp;&nbsp;– every compensation of IDCard, IT.Infra, Payroll, HR.Core and HR.Contracts filters on its marker; none restores by the employee alone;<br>&nbsp;&nbsp;– every publisher of `ISeparationPartyCompleted` sets `Compensated`;<br>&nbsp;&nbsp;– the only cancel of a separation after its execution is `CancelSeparationCommand`;<br>&nbsp;&nbsp;– `Compensating` is open, executed-or-later and known to `LegacyStatus` (the start-up reconciler);<br>&nbsp;&nbsp;– HR.Contracts' party in the parties, in the code and in the settings; `Compensating` and `PendingRequestsClosed` the last values of their enums;<br>&nbsp;&nbsp;– `ISeparationStepCompleted` published nowhere;<br>&nbsp;&nbsp;– the six migrations exist without a byte order mark, and the two that change data lift and restore `FORCE`;<br>&nbsp;&nbsp;– no SQL write in `AcSep63*` or the fixture but the named allowances (P-10).<br>• **`scripts/sep063-vacate-orphan-positions.ps1`:**<br>&nbsp;&nbsp;– it lists by default (`-DryRun`), and vacates only with `-Apply`;<br>&nbsp;&nbsp;– it signs in with a session's cookie or a bearer token (the demo's password grant is closed);<br>&nbsp;&nbsp;– it unrolls the lists (tested with 0, 1 and 2 items). |
| P-15 | **The documents** (the plan's Deliverables).<br>• `docs/PROCESS_SAGAS.md`: the compensation, the resume, the late acknowledgements, the nine parties.<br>• `docs/FUN_002_RECONCILIATION_CHECKLIST.md`: the compensation table, by party and marker.<br>• `docs/FUN_002_EXCEPTION_PATHS.md`: the cancel by status, the old sagas, the rehire.<br>• `docs/EMPLOYEE_LIFECYCLE.md`: the `Rehire` move.<br>• `docs/EVENT_PUBLISHER_INVENTORY.md` and `docs/MESSAGE_EVENT_MATRIX.md`: `ISeparationPostCompletionFaulted`, `ILeaveCancelled`'s new publisher, `ISeparationStepCompleted` retired.<br>• `docs/OPS_VPS_SINGLE_HOST.md`: PLAN-63's section — the release, the migrations, the demo's checks and what they leave, the rollback note, the repair's list for the owner.<br>• **The «الحالة» lines** of G-SEP-05, G-SEP-07, G-SEP-13 (the rest) and G-SEP-14. Each names the plan and its evidence (the folder `AC-SEP-63` of the PR run). |
| P-16 | **The demo server facts this plan must respect.**<br>• **It runs Production in demo mode** (`Deployment__Mode=demo`). The six migrations run there in P8; P0's picture says what they will meet (the seed's 16 records `Executing` with no saga row; no D16 leftovers expected).<br>• **The checks add no user.** They:<br>&nbsp;&nbsp;– read the releases' state: the migrations, the readiness, the saga's settings (nine parties);<br>&nbsp;&nbsp;– run the repair's **dry run** (`hradmin`): its list goes into the final report for the owner, who decides (the script's `-Apply` command written beside it);<br>&nbsp;&nbsp;– refuse one cancel: a seed record `Executing` with no saga, by a user with `HrContractsApprove` → «فصل سابق لـ PLAN-63 — تعويض يدوي», nothing changed;<br>&nbsp;&nbsp;– open a separation record's page: its status, parties and items read.<br>• **They never** execute, cancel, compensate or resume a separation there, rehire anyone, run the repair with `-Apply`, or write a Keycloak user.<br>• **Nothing else moves:** Payroll's checksums (the demo moves money), the positions, the contracts, the employees and the separations by status, the cards and the permissions — all as in the picture. |
| P-17 | **The demo server** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** after the release branch is pushed (P7), with the running tag on `origin/main` (`git branch -r --contains 6c2989498f62`).<br>• **Backup first:** `pg_dumpall` under `/opt/hrm/backups/pre-plan63-<utc>/` (700/600), verified as before (every `CREATE DATABASE` statement, `SHA256SUMS`).<br>• **Before the deploy, read-only:** P-16's picture, again if P0 took it.<br>• **The disk:** at least 15 GB free before the pull.<br>&nbsp;&nbsp;– Below that, remove unused images of the release tags older than the running one, as the OPS document's disk section says. Never the running tag's images (your rollback), and never Seq's volume;<br>&nbsp;&nbsp;– record what you removed.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-63 -f action=build`, find its run (`gh run list --workflow deploy.yml --limit 1`), and wait in short polls (about 10–14 minutes; «Waiting»).<br>&nbsp;&nbsp;– It gives 17 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed;<br>&nbsp;&nbsp;– a job red at Trivy has pushed an unsigned image: fix it and build again.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile` after PostgreSQL. **Its bootstrap applies the six SEP063 migrations.**<br>• **Right after the deploy:** the readiness and the smoke; the migrations' data changes (expected none on the demo) read.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `6c2989498f62` from GHCR. It is possible, and not advised: fix forward. `OPS_VPS_SINGLE_HOST.md` says so.<br>&nbsp;&nbsp;– The previous tag ignores the new columns and the new table;<br>&nbsp;&nbsp;– it does not know `Compensating` or `PendingRequestsClosed`: a record in that status, or carrying that item, fails its separation pages there (EF refuses an unknown enum name);<br>&nbsp;&nbsp;– its saga ignores the `Compensated` flag.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn:<br>&nbsp;&nbsp;– roll back to the previous tag, or fix forward;<br>&nbsp;&nbsp;– restore the backup only if data was damaged;<br>&nbsp;&nbsp;– prove the demo works, and record the downtime. |
| P-18 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check (Lessons).<br>2. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>3. Only when every check is green: `gh pr merge <n> --merge`.<br>4. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it.<br>5. `main` is strict: if another PR merges first, merge `origin/main` into the release branch and wait for the rerun.<br>**The evidence of record is the PR run's artifact:** link it in the merge note, and commit no evidence. Never push to `main` directly, never force-push. |
| P-19 | **No regression of PLAN-25, PLAN-36..62, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67.** These stay green:<br>• **the journeys:** the hire journey and its saga (`HireWizard`, AC-HCM-25a..h, `Hcm025PanelServerParityTests`, AC-HCM-29), the recruitment journeys and AC-HCM-30/31, the leave and advance requests, the contract lifecycle;<br>• **the separations:** AC-SEP-60a..i, AC-SEP-61a..h and AC-SEP-62a..h (adapted as P-12 says);<br>• **the approvals:** PLAN-46's two owners (`Wf046CardApprovalTests`, `Wf046DisciplinaryApprovalTests`, AC-WF-46 with the orphan class), `AcWf43`, `AcWf44`, `AcWf45`, `AcPol47`, both `AcPol49` classes, both `AcTen48` classes;<br>• **the other classes:** `AcIam50`..`AcIam53`, `AcPay54`..`AcPay56`, `AcPay58`, AC-PAY-59, AC-12, AC-21, AC-23, `AcLva57`, `AcUx67`, `AcS2s42`, `AcMsg40`, `AcInt37`, `AcOps38`, `AcOps39`, `AcQa41`;<br>• **every existing payroll result,** unit for unit;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `PayrollWriteActionsTests`, `PayProfileWritersTests`, `HrContractsSeparationPostPoliciesTests`, `TerminalStatusSourceTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`;<br>• **the scripts:** the validate scripts `sep062`, `sep061`, `sep060`, `pay059`, `pay058`, `lva057`, `pay056`, `pay055`, `pay054`, `iam053`, `iam052`, `iam051`, `iam050`, `ux067`, `syr001` and `syr003`; `scripts/vps/lint-compose.ps1` (both chains); `scripts/int037-wiring-check.ps1`. `pol049-validate.ps1` and `acceptance-baseline-validate.ps1` are red on `main` already: record their state before and after. |

## Scope boundaries

**Out of scope** (from the plan):
- **PLAN-64:** the settlement's formula, the single advances ledger, and no second deduction after a rehire (closing the previous episode's deductions).
- **Wave 2 (G-SEP-17):** the unit's head and the delegations of a leaver, the reports, DSAR.
- **Wave 2 (G-SEP-18, SEP-G):** the parties' timeouts from the matrix and their SLA follow-up; the scheduled execution.
- **Wave 2:** cancelling after `Completed` (a corrective decision); an engine approval for a `RequiresReview` rehire.
- **PLAN-40:** publishing events after the last save, in general.

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- another task's prompt or progress file, or a helper of the local image builds;
- test-rewritten `testdata/*/out/*.json`, or evidence from a local run;
- a screenshot or any other image;
- any secret, token or password (templates keep their placeholders, `__SVC_SECRET__` or `${…}`), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, the owner's branch `ops/ghcr-release-images`, its worktree, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- widen a policy, a scope or a role to make a page or a test work;
- let a compensation touch a row its separation did not change, or restore by the employee alone;
- publish `ISeparationCompleted` from a compensation, or let a resume execute a separation that is being compensated;
- move money by a compensation, or reverse an approved or paid settlement automatically;
- write over a position another employee now occupies;
- give a rehired login its old roles;
- delete or change a previous episode's record or settlement;
- write SQL to a separation's status, a saga's state, a party's marker or a compensation's result in a test — the migrations' tests plant their own data on their own database; this plan's acceptance code writes SQL only through its named allowances (P-10);
- add a row to any ceiling list: they only shrink;
- on the demo: execute, cancel, compensate or resume a separation; rehire anyone; run the repair with `-Apply`; add a realm user; write a Keycloak user;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers or volumes;
- print a password, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, delete a CI step, exclude a class, or mark a class not required to get green;
- leave a service stopped or recreated on a stack at the end of a test; leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4).
- **A data change of a migration cannot be proved as the migrator** under forced row security.
- **An existing payroll result would change,** and the cause cannot be removed without changing the plan's design.
- **AC-HCM-25's assertions, `Hcm025PanelServerParityTests`, or the meaning of AC-SEP-60, AC-SEP-61 or AC-SEP-62** would need to change.
- **No funded position of agency A is free** for the fixture, by the hire path or the allowance.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-17).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and neither the rollback nor the restore brings the demo back.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process (P-2). Check the Preconditions.
2. `git switch -c feature/plan-63-sep-saga-compensation-core-effects origin/main`. Bring in PLAN-62's merge note, and commit this prompt file (P-1).
3. **The plan's baseline** into `reports/plan63-baseline.md` (P-3), and the demo's picture (P-16).
4. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(sep063): baseline — the positions left occupied by leavers, the sagas by state, the records left waiting after a cancel, the paths that cancel or compensate, the demo's picture`.

## P1 — HR.Core's party and the saga (plan §1, §2; P-4, P-5)

- **`SeparationEffect` and its migration; `SeparationHrCoreEffectsService`; the party and its compensation; `DecisionNumber`; the completion consumer's changes and `ISeparationPostCompletionFaulted` with its consumer; the repair endpoint and its script.**
- **The saga's mode, flag, late acknowledgements, timeout, end and old sagas; the saga's migration.**
- **Tests:**
  - `Sep063SagaCompensationTests` (MassTransit's test harness): the resume while compensating; a late acknowledgement in each state; an acknowledgement in the wrong mode; a stale execution after the cancel answered with its compensation; the compensation's timeout; `Cancelled` publishing its finalization; no `ISeparationCompleted` from a compensation; an old saga's cancel;
  - `Sep063HrCoreCompensateTests` (with a planted historical position version);
  - with `RUN_TESTCONTAINERS=true`: `Sep063SeparationEffectPostgresTests` (the vacate and its row in one save; the message twice → one row) and the saga migration's test as the migrator;
  - `dotnet ef migrations has-pending-model-changes` clean for HR.Core and HR.Contracts.

Commit: `feat(sep063): HR.Core's party vacates the position with the decision's number and checks the status first; the saga keeps its mode, answers late and stale acknowledgements, times out a compensation, and tells the record its end`.

## P2 — The record's cancel and the parties' compensation (plan §2, §3; P-6, P-7, P-9)

- **`Compensating`; `CancelSeparationCommand` after the execution; the intervention's cancel through it; the finalized consumer's `Cancelled`; PLAN-62's leftovers closed.**
- **IDCard's, IT.Infra's and Payroll's markers and compensations; HR.Contracts' party, its marker, its compensation; `PendingRequestsClosed`; `ISeparationStepCompleted` retired.**
- **Tests:**
  - `Sep063IdCardCompensateTests`, `Sep063ItInfraCompensateTests`, `Sep063AdminLogisticsCompensateTests` (verified), `Sep063PayrollCompensateTests`, `Sep063ContractsCompensateTests`: each with a planted historical row it leaves;
  - with `RUN_TESTCONTAINERS=true`: `Sep063CompensationPayrollPostgresTests` (a newer profile → no reactivation) and the record and transaction `Cancelled` in one save; the HR.Contracts migration's test as the migrator (PLAN-62's leftovers, the index's filter, `FORCE` back on);
  - the five flipped tests (P-12); `PayProfileWritersTests`, `OutboxPublishOrderingArchitectureTests`, `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, the TEN-002 tests;
  - `dotnet ef migrations has-pending-model-changes` clean for IDCard, IT.Infra, Payroll and HR.Contracts.

Commit: `feat(sep063): one cancel path for an executing separation, through Compensating to Cancelled with its transaction; every party's compensation limited to its own marker; HR.Contracts the first party, closing the pending requests`.

## P3 — Rehire (plan §4; P-8)

- **The eligibility; `EmployeeLifecycleService.Rehire`; the hire's link and its two fields; `ReactivateForRehireAsync` and the status consumer.**
- **Tests:** `Sep063RehireRulesTests` (every type → its eligibility; each link's outcome; the empty eligibility; the approver not the hirer); `TerminalStatusSourceTests`; the hire's tests; the identity service's rehire (the default role only, the snapshot unused).

Commit: `feat(sep063): rehire by rule — the eligibility a completed separation records, the move from a terminal status to PendingActivation, the hire's link with its review, the login enabled with the default role only`.

## P4 — Acceptance, the older classes, CI, the scripts (P-10..P-14)

1. **The fixture's options** and **`AcSep63SagaCompensationTests`**, with its overlay file and its own compose list.
2. **The older classes** P-12 names.
3. **CI scope:** the class in its group, `ac-ownership.json`, the job's first limit from the local measurement (P5).
4. **`scripts/sep063-validate.ps1`** with its `-SelfTest`, and **`scripts/sep063-vacate-orphan-positions.ps1`**.
5. **The reference check** (one read-only subagent): the class's paths, fields, texts and personas against the source, before the first stack (Lessons).

Commit: `test(sep063): AC-SEP-63a..h with the leaver's history and the rehire subjects; the older classes on the cancel, the ninth party and the end; CI placement; sep063-validate and the orphan positions script`.

## P5 — Acceptance on the local stacks, then the independent review (P-13)

1. **Images and stacks.** Check the disk and the memory (P-2). Build the images, one service at a time, and the migrator. Record each stack's time to ready, and the migrations' run.
2. **The prod-like stack:** P-13's order. Record each scenario's people, ids and times; each service stopped, started or recreated; what each held command did; the repair's dry run and its `-Apply`.
3. **leastpriv,** and the lab stack's `journey` and `main` groups.
4. `scripts/sep063-validate.ps1` (and `-SelfTest`), `scripts/sep062-validate.ps1`, `scripts/sep061-validate.ps1` and `scripts/sep060-validate.ps1` (and theirs), the seeded counts by psql, `down -v`, and the committed evidence restored.
5. **The full Testcontainers step on the host,** with CI's filter.
6. **Independent review** (one fresh subagent), before the push, so that the server's images carry its fixes. It reads this prompt, the plan and the diff, and hunts for:
   - **the saga:**
     - a resume that executes a separation being compensated;
     - an acknowledgement taken in the wrong mode;
     - a late or stale acknowledgement lost, or a stale execution left standing;
     - an `ISeparationCompleted` after a cancel;
     - an end the record and its transaction do not follow;
     - a compensation with no timeout;
     - an old saga compensated by the new rules;
   - **the compensations:**
     - one that touches a row its separation did not change, or restores by the employee alone;
     - one that moves money or reverses an approved settlement;
     - one that writes over a taken position;
     - one that is not idempotent under two concurrent deliveries;
   - **the record:** a second cancel path; a cancel without its policy or reason; `Compensating` outside the open index;
   - **HR.Core:** a party that acknowledges a status it cannot set; a refusal after the completion left as a warning; a vacate outside the party;
   - **rehire:** a way out of a terminal status but `Rehire`; old roles given back; a `RequiresReview` without its approver, or with the hirer as approver; a previous episode changed;
   - **who may act:** a new action without its explicit policy, stance or antiforgery check;
   - **the migrations:** a data change that matches nothing as the migrator; `FORCE` left lifted; something the previous tag cannot run beside (P-17);
   - **the tests:** one changed to pass rather than to keep its meaning; a SQL write beyond the named allowances;
   - **isolation:** a service left stopped or recreated, a saga left waiting, an intervention or a requisition left open;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests, and rerun only the classes the fixes touch.

Commit: `test(sep063): AC-SEP-63a..h pass on the prod-like stack, twice, with the other groups after them; the repair run on the stack; review fixes`.

## P6 — The documents, `main` (P-15)

1. **The documents** P-15 lists, and the final report's draft up to the server's section, so that the local gates run on the documents too.
2. **`main`:** if `origin/main` moved (CANDIDATE-NOTIFY may have merged), merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, the compose chains, the bundle list, the inventory).
   - If another task added migrations to one of this plan's DbContexts, rebuild and recheck the models.
   - Rerun the unit, architecture and integration tests and the acceptance classes the merge touched. Record what the merged change means for P8.

Commit: `docs(sep063): the saga's compensation, resume and late acknowledgements; the compensation table by marker; the cancel by status; the rehire move; G-SEP-05, G-SEP-07, G-SEP-13 and G-SEP-14's status` (and, only if the merge needed fixes, `fix(sep063): main merged, conflicts resolved`).

## P7 — Local gates, the release branch, the PR (P-18)

1. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P5's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror` (Lessons);
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
2. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-63` from `main` (`--no-ff`).
   2. Write `reports/plan63-pr.md` (short), and commit it before the pre-push check compares HEAD (Lessons).
   3. `git push -u origin release/plan-63`
   4. `gh pr create --base main --head release/plan-63 --title "PLAN-63: a true cancel and compensation, HR.Core's effects, and rehire" --body-file reports/plan63-pr.md`
3. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read and fixed at once (P-18).

## P8 — The demo server (P-16, P-17), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-17's condition.
2. Take the backup, then **verify** it. Take the read-only picture (P-16) again — Payroll's checksums included — and compare it with P0's.
3. **The disk, then the GHCR build of `release/plan-63`, then the deploy** (P-17). Record the build's run id and duration, the deploy's stretches (the bootstrap's migrations apart), the downtime, and the time to all healthy.
4. **Then check**, with evidence in `artifacts/plan63/vps/` (summarised in the final report, never in `acceptance-evidence/`). Run the server suites with nothing heavy beside them. The new checks go in a file `AcSep63VpsChecks.cs` (the partial class `AcOps36VpsBootTests`, tests `AC_SEP_63_vps_…`), and leave nothing open.
   1. **The release:** the running tag, everything healthy, the six SEP063 migrations in their databases' history, none pending; the saga's nine parties.
   2. **The migrations' data:** what they changed on the demo (expected: nothing), `FORCE` back on.
   3. **The repair's dry run,** its list for the owner (P-16).
   4. **The refused cancel** of a seed record with no saga (P-16); nothing changed.
   5. **A record's page:** its status, parties and items read.
   6. **Nothing else moved:** the pictures as in step 2.
   7. **Everyone else is unchanged:**
      - the 95 older server checks pass, class by class, with the browser tours one at a time (Lessons);
      - CANDIDATE-NOTIFY's checks too, if it merged;
      - `scripts/vps/smoke.ps1 -RequireIntegrationWiring` is green; `AcOps36VpsBootTests` (36j excepted) and `AcInt37VpsServerTests` pass;
      - the checks that flicker from this machine are rerun alone.
5. **If anything fails and cannot be fixed in the turn:** roll back or fix forward as P-17 says, prove the demo works, and record it.

Commit (pushed to the release branch): `test(sep063): the demo server on this release — the migrations, the nine parties, the repair's dry run, a cancel without a saga refused; PLAN-36..62 server checks still green`.

## P9 — The final report, the merge (by you), the merge note

1. **`reports/plan63-final-report.md`** (English), with these sections:
   1. Summary per phase.
   2. Commits.
   3. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome, and anything else. No deviation defers part of the plan.
   4. **HR.Core's party:** the check, the vacate, the version, the compensation; the completion consumer; the post-completion intervention.
   5. **The saga:** the mode, the flag, the late and stale acknowledgements, the compensation's timeout, the end, the old sagas.
   6. **The record's cancel:** the command, its rules and messages, `Compensating`, the finalized consumer, PLAN-62's leftovers.
   7. **The compensations, party by party:** the marker, what is given back, what faults.
   8. **HR.Contracts as a party:** the requests, the contract, the evidence, the compensation.
   9. **Rehire:** the eligibility, the move, the link, the login.
   10. **AC-SEP-63a..h:** each scenario with its people, its calls, its stopped services, and what it proved; both runs on one stack; the other groups after it.
   11. The existing tests and checks that changed, each with the meaning it keeps.
   12. The guards and their own negative tests.
   13. Unit, architecture, integration and acceptance results; the PR run's artifact link as the evidence of record.
   14. **The server:** before and after, changes and their undo, the backup location, the migrations' result, the rollback note.
   15. **Changes for operators and API clients:**
       - the cancel of an executing separation, its policy and reason;
       - `Compensating`; the post-completion issue;
       - the rehire's fields; the repair endpoint and script;
       - the parties' new evidence; `ISeparationStepCompleted` retired.
   16. **For the owner:** the repair's list on the demo, and the command that applies it.
   17. Items that other plans own (Scope boundaries), and defects for later plans.
   18. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the build, migration, acceptance and deploy times; each run of AC-SEP-63, and each service stopped or recreated in it;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 67`.
   19. **A readiness note:**
       - **PLAN-64:** the separation's deductions and their marker, the settlement's statuses at a cancel, the previous episode after a rehire, `ISeparationClearanceStatusChanged`;
       - **PLAN-65:** the rerun of wave 1 with the nine parties;
       - the fixture's new options, and `AcSep63`'s place in CI.

   Commit it on the release branch with the documents' last changes. A commit that leaves the code tree unchanged reuses the PR's green run.
2. **The merge (P-18), when every check is green:** `gh pr merge <n> --merge`.
3. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR link, each check result, the merge commit and the post-merge run in `reports/plan63-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-63-merge-note`, as the plans before did, so the next plan brings it in. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **No compensation in any party touches a row its separation did not change;** a stale execution after a cancel is undone too.
- **There is one cancel path for a separation after its execution,** `CancelSeparationCommand`.
- **The record, its transaction and the saga agree at every end:** completion, cancel, intervention.
- **Every completed separation leaves its position `Vacant`** with its decision's number, and the repair ran on the acceptance stack, its result recorded.
- **Rehire works by rule,** with no manual change to the database.
- **AC-SEP-63a..h = Pass** under `ACCEPTANCE_REQUIRE_ALL=true`:
  - locally twice on one stack, each run alone, with the other groups passing after them;
  - on the PR run, required, its folder `AC-SEP-63` with the eight elements of each scenario.
- **The six migrations are proved as the migrator** (leastpriv), and the two that change data lift and restore `FORCE`.
- **The «الحالة» lines** of G-SEP-05, G-SEP-07, G-SEP-13 (the rest) and G-SEP-14 name the plan and its evidence.
- **Every existing payroll result is unchanged,** and the older classes keep their meaning (P-19).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The server** runs this code. Its migrations changed nothing they should not, a cancel without a saga is refused, nothing else moved, and the repair's list is with the owner.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- what happens to the position now, and what the vacancy requisition finds;
- what a cancel of an executing separation gives back, party by party, and what it refuses (an approved settlement, a taken position, an old separation);
- what a resume and a late acknowledgement do now, and what happened to AC-SEP-62g's held command;
- the pending requests at the execution;
- the rehire: who may come back, the review, the login;
- the demo: the repair's list (and the command to apply it), and the refused cancel;
- AC-SEP-63's result;
- the deviations in plain words (the copies instead of personas, the named allowances, the old sagas, the stale commands, the demo's limits);
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR link;
- the path of the final report.
