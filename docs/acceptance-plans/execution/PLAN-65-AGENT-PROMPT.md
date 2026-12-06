# Task: PLAN-65 — Wave 1's live verification and the documents' truth (V1)

The deliverables:
- **Wave 1 closes on one honest live run:** one run of the `Acceptance` job on `main`, on the production-like profile, with every acceptance class that PLAN-34..64 wrote and every required AC-01..37 in it — all required scenarios `Pass`, a second pass on the same stack with the same results, and `summary.md` whose `gitSha` and images are HEAD's.
- **No acceptance test passes without proving its name:**
  - `db-checks` come from queries, never from constants;
  - no tautological assertion, and no SQL write in a scenario's script but the named ones;
  - every required scenario is tagged and repeatable;
  - architecture guards stop each of these patterns from coming back.
- **The documents say what the evidence says:**
  - every card marked «Done» in wave 1's scope carries its live evidence, its CI run and its signature, or goes back to `Blocked` by the repository's own rule;
  - the UAT packs are «Template» until they are signed;
  - a validator enforces this in CI.
- **False evidence is removed:** the unused model cited as evidence is deleted, and tests that check a text or a file rather than a behaviour are no longer counted.
- **The demo server** runs it, and its server checks pass on it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks — **both PRs of this plan** (P-15).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions in this plan**: every decision is taken (see «Decisions»). **Signatures are the owner's alone:** you never write one (P-8).

**Why this plan exists** (G-QA-09, G-QA-13 in `docs/PRG_001_QUALITY_GAP_STUDY.md`; G-WF-13 in `docs/WF_001_GAP_STUDY.md`; G-POL-16 in `docs/POL_001_GAP_STUDY.md`; G-IAM-17 in `docs/IAM_001_SCOPE_GAP_STUDY.md`; G-PAY-22 in `docs/PAY_001_GAP_STUDY.md`; G-SEP-19 in `docs/FUN_002_SEPARATION_GAP_STUDY.md`; G-OPS-16 in `docs/PRG_002_OPERATIONS_GAP_STUDY.md`):
- **AC-01..37 do not prove their names:**
  - most carry no `[RequiredAcceptance]` and run as not required on the lab profile;
  - their `db-checks` are constants (`WriteDbChecks(new { crossBranchDenied = true … })`);
  - some check one `lookup` request where the claim is about lists, details and exports (G-IAM-17);
  - AC-06 «proves» a transfer without transferring anyone;
  - AC-09 is `Blocked` since PLAN-42 took the mode away from the request.

  `tests/acceptance/ac-ownership.json` marks twenty of them `provesClaim: false`, owned by this plan.
- **The guards do not stop false evidence:** `AcceptanceSkipPatternArchitectureTests` stops «Skip» and «return after a result» only — not a constant `db-check`, a tautology, or a scenario script that writes SQL.
- **The committed evidence is stale:**
  - `acceptance-evidence/summary.md` comes from run 42287724602 of 2026-11-06, on a code tree that has moved since, so `scripts/acceptance-baseline-validate.ps1` has been red on `main` since then (PLAN-60..64 recorded it);
  - D-QA-20 says the committed evidence is replaced only from a CI run's artifact on `main`.
- **The documents claim more than the evidence:**
  - `docs/completion-backlog/` has 159 cards «Done» and 6 «Blocked», although its own rule (`README.md`, «قاعدة الإغلاق الملزِمة») sends back to `Blocked` every card without a live run, a CI-linked output and a named signature;
  - 85 documents say «ReadyForSign-off», 37 of them UAT packs with empty signature lines;
  - `SharedKernel/Payroll/ArrearsLedgerEntry.cs` is cited as evidence and used by nothing.
- **This is the last plan of wave 1.** PLAN-34..64 each wrote and proved their own scenarios; this plan runs them together, makes the old ones honest, and makes the documents match.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..64, FIX-CAREERS-REF and DEMO-PAY ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-64 is merged** (Preconditions).
- **CANDIDATE-NOTIFY was started and postponed by the owner** at its N0 step 2. Its local branch `fix/candidate-notifications` and its files are the owner's: never touch them.
  - If it is running, `BLOCKED:`.
  - If it merged before this plan, keep what it set up (its final report), and its server check joins the older ones (P8).
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one (PLAN-62's P0).

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the wave-1 classes and their CI results, the committed summary's state, the cards and documents counted, what the earlier plans owed this one;
  - **the guards** (§2, P-4): the extended skip-pattern guard, `AcceptanceScriptSqlWriteTests` with its allowlist and dated obligations, the `Wave` and `Plan` traits, `ArrearsLedgerEntry` deleted, the tautologies checked gone;
  - **AC-01..37** (§1, P-5): every class of the plan's table hardened, tagged, repeatable, and moved to required (P-6);
  - **the CI scope and the live rerun** (§3, P-6): `ci-scope.json`, `acceptance-job.ps1`'s `-SkipStackUp` and `-Repeat`, `AcV1Wave1ClosureTests`, `ac-ownership.json`;
  - **the documents' truth** (§4, P-7, P-8): `scripts/v1-doc-truth-validate.ps1`, `docs/qa/v1-card-scope.json`, its CI step, `V1DocTruthValidatorTests`, every correction of the plan's §4 table, the UAT packs, the thesis register's sync, the «الحالة» lines of the eight gaps;
  - **the evidence from `main`** (§3, P-9): the run after the merge, its artifact committed, the cards' run lines;
  - **AC-V1-65a..h** (P-10);
  - **what this plan changes for older tests and checks** (P-12), each with its meaning kept.
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token (a test may add none; a product fix found by a test may, P-5's rule 3).

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **What PLAN-41..64 already did is verified, not redone** (P-3, the plan's 0.5):
  - the three tautologies of §2 are gone — `Int003ProcessSagaTests` asserts each message on its own, `HireSeparationJourneyE2ETests.cs` asserts 200 alone, and the impossible start of `Fun002SeparationRecordIntegrationTests` is a real execution;
  - PLAN-59 rewrote the payroll scripts without SQL, and PLAN-58 deleted the audit fixture;
  - AC-12, AC-21 and AC-23 run required on the prod-like profile; AC-11, AC-13, AC-24, AC-25 and AC-33 run required on the lab profile.

  The new guards make sure none of this comes back.
- **The plan's line numbers and counts are of 2026-10-30.** Find code by its content, and recount the cards and documents in P0 (159 «Done» and 6 «Blocked» cards, and 85 documents with «ReadyForSign-off», 37 of them UAT packs, when this prompt was written).
- **«`prodLike[]` = every Wave=1 class» is already true** but for AC-QA-34 and AC-QA-35, which PLAN-66 placed in the `meta` stage on purpose (D-QA-66-1): they stay there.
- **The required AC-01..37 move to the prod-like profile in a stage job of their own** (P-6), measured: the `prodlike` job is at 40 min of its 65. A class that the prod-like stack cannot carry stays required on the lab profile, with that reason in `ci-scope.json` and the final report. That reason must be a service or a set-up the stack lacks, never a red result.
- **The repeat on one stack is proved in CI for the classes this plan hardened** (their stage job runs twice on its stack, P-6), and locally for the whole prod-like run (P-10). Every class of PLAN-60..64 already proved its own repeat on one stack, and doubling every stage job's time in CI would buy nothing.
- **You never sign** (P-8). A card with its live evidence and its CI run but no signature is `Blocked` «بانتظار توقيع مالك المنتج (D-V1-3)»; the final report lists those cards for the owner, who signs each by adding its line. D-V1-3 names the owner as the signer, and a signature written by anyone else is not one.
- **The evidence from `main` arrives through a second PR** (P-9, P-15): D-QA-20 takes the committed evidence only from a run on `main`, which exists only after this plan's PR merges, and `main` takes no direct push. That PR carries the evidence, the summary, the thesis register's sync, the cards' run lines and the final report.
- **The SQL guard reads PowerShell code, not shell text** (P-4):
  - its allowlist adds `acceptance-verify.ps1` if its writes go only to temporary tables of its own (P0 confirms);
  - rule (b) of the skip-pattern guard reads C# expressions, so a server check's shell string `grep … || true` is not a tautology.
- **`pol049-validate.ps1`** (red since PLAN-59, «FAIL (28): the enforce client vs governed owners») is read in P0. If what fails is a document or a matrix that G-POL-16 corrects (§4), it turns green here; otherwise it is recorded with its owner, POL.
- **The demo server** gets this release and runs all its server checks — the 100 older ones and PLAN-64's 5 — as the closure's server evidence (P-13, P-14). Nothing is written there.
- **The work is pushed and merged by you.** The plan's DoD names `main`'s run and its artifact; the owner's standing instruction since PLAN-38 makes the merges yours (P-15).

**Standing owner instruction on merges** (PLAN-38 to PLAN-64, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-15).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.** PLAN-64's last push was at 03:20Z on 2026-12-06, and its merge came at 20:15Z, about 17 hours later. Read the cause in its merge note, record it, and do not repeat it.

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan65-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan65-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan65-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the inventories and the documents' pass;
  - the image builds (the migrator's apart) and the stack starts;
  - each acceptance run: each moved class on its first run, the hardened classes' two passes, the whole prod-like run and its repeat;
  - the GHCR build and the deploy, the server checks, and every GitHub Actions run — both PRs' and `main`'s.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the documents' pass of §4 split by gap; the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validator's reports) under `artifacts/plan65/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan65/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
- **Keep every wait short: poll a background job with calls of about five minutes at most, never one call near the tool's limit.** PLAN-55 and PLAN-56 stopped three times during one long wait on a job, each stop ended only by the owner's «Try again». PLAN-57..64 polled in short calls.
- **A wait that returns is not the end of anything: the very next action is another wait or check, in the same turn.** A turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:`. PLAN-61's one stop (about four minutes) was a turn that ended on a wait's output.
- Run **one heavy job at a time**: never an image build beside a host test run or a browser check (P-2).
- Stop a process **by its id**, never by a pattern: PLAN-53's watch loop killed its own shell with a pattern that matched itself, and PLAN-59's `pgrep -f` matched its own shell once.
- **Keep the progress file's next step exact before every long wait.** FIX-CAREERS-REF's process ended in the middle of a wait on its server chain, and the machine then rebooted: it stood still about four days, and resumed from its record. PLAN-64's session ended once while its migrator image built, and resumed from its record five minutes later.

**Waiting — for CI and for your own work.**
- **Never end the turn to wait** for CI or for work you started (a review, a build, a stack, a long check). Wait for it in the turn, as PLAN-49, PLAN-50 and PLAN-57..64 did.
- **For CI:** run `gh pr checks <n> --watch --interval 60` in the foreground with a time limit of about five minutes. When it returns because of the limit, run it again, until every check has finished. A call that returns at the limit is not a refusal: run it again.
  - **For a run that is not a PR's** (the GHCR build, `main`'s run): `gh run watch <id> --exit-status` blocks until the run ends; give it the same limit of about five minutes and run it again, or poll `gh run view <id> --json status,conclusion`.
  - Do not lean on a background watch whose end may never wake you: PLAN-52 stood still 4 h 51 min after its run had finished.
- **Then act at once:**
  - every check green → merge (P-15), with no question to the owner;
  - a red check → read its log as soon as it fails, without waiting for the other checks; fix it on the release branch, push that branch only, and wait again the same way.
- **A stage that failed from the environment** is rerun with `gh run rerun <id> --job <id>` **the same day**. The images artifact the stages share expires: FIX-CAREERS-REF's rerun four days later could not start. PLAN-62 reran a `CI` job a runner fault had broken, and PLAN-64 reran the failed jobs of a run once. Then push a commit, or close and reopen the PR, for a new full run, and record it.
- **Only if this app truly cannot keep you in the turn.** PLAN-51 ended its turn after opening the PR, believing the app would not let it poll, and then asked the owner whether to merge: the merge waited 2 h 09 min. In that case:
  1. End the turn with `WAITING-CI:` (see below), and ask nothing.
  2. On the owner's next message, whatever it says, check **once** with `gh pr checks <n>`.
  3. Every check green → merge at once. A check still running → wait for it in that turn, as above.
  4. Record the path you took, with the times. Do not use GitHub's auto-merge.
- **A run that never starts:** if the PR's run stays queued with no jobs for 15 minutes, look at GitHub's status page. During an Actions incident such a run can be neither cancelled nor rerun. Close and reopen the PR to start a new run on the same HEAD, as PLAN-50 did, and record it.
- **The app's controls:** if the owner turns on **Auto-fix** for the PR, its wake-ups are welcome, but they do not replace your waiting. Never use **Merge when ready**: it squashes, and you merge with `gh pr merge <n> --merge`. If the app's PR tools do not answer, read the checks with `gh`.
- **`WAITING-CI:`** ends the turn with a line that starts with `WAITING-CI:` and names the PR or run, the run id, its URL and the exact next step.
- Never merge on a guess.

**Blocking decisions.** When a "Stop" condition is hit:
1. Write `BLOCKED:` with the question and options.
2. Commit what is complete.
3. End the turn. **Do not guess.**

---

## Role

You are a senior quality engineer for regulated HR and payroll systems, in which a green result must mean what its name says, and a document's status must be the evidence's:
- **acceptance tests that prove behaviour:** assertions on the system's state read from its databases and its APIs, never on constants; one expected outcome per case; data unique to each run, so a scenario repeats on one stack;
- **architecture guards** that read the test code and the scripts, with their own negative tests, so a forbidden pattern cannot come back;
- **CI on GitHub Actions:** stage jobs, their stacks and limits, required checks, artifacts and their provenance, a run on `main`;
- **evidence governance:** a committed summary taken only from a CI run of `main`, fresh against the code, every scenario with its owner, nothing hidden as a skip;
- **documentation truth:** cards closed only with a live run, a CI-linked output and a named signature; UAT packs that stay templates until signed;
- **the services under test:** ASP.NET Core behind the YARP gateway, MassTransit sagas, PostgreSQL with tenant row security, Keycloak personas, the policy engine's Shadow and Enforce modes, HR.Movements' transfers;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here) and bash;
- **the GHCR release path.**

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), signed in to GitHub with push rights, and you operate the demo server through `ssh hrm-vps`, as PLAN-36..64 did.

**Where things stand** when this prompt was written (2026-12-06):
- **`main` is `87c19e26`:** PLAN-64 merged through PR #67 at 2026-12-06T20:15:46Z; PLAN-63 through PR #66; PLAN-62 through PR #65.
  - **PLAN-64's merge note is the local branch `docs/plan-64-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan64-final-report.md` (§13, §14, §16, §17, §18, §19).
- **The GHCR path is in force** (PR #58): the 17 release images are built in GitHub Actions and pulled by tag; **nothing is built on the server** (`docs/OPS_VPS_SINGLE_HOST.md`, «صور الإصدارات على GHCR»). The branch `ops/ghcr-release-images` and the worktree `/home/omar/HRManagement-ghcr`, if still there, are the owner's: never touch them.
- **The demo server runs PLAN-64's tag `0f59b5c63236`** (deployed 2026-12-05T23:08Z, previous `61d2711d4d20`): your rollback target, on GHCR.
  - **Its deploy:** first attempt, 10 min 20 s (the bootstrap 87 s); 16 containers healthy; the smoke 50 passed, 0 failed, 1 warning (the client-side port probe); **43 GB free** after it.
  - **Its last backup** is `/opt/hrm/backups/pre-plan64-20261205T224206Z`.
  - **Its server checks:** PLAN-64's 5 of 5; the 100 older ones 98 at the end — the two left are the known `AC_POL_47` and `AC_POL_49` migration checks (below).
  - **What the earlier checks leave on every run** is listed in `docs/OPS_VPS_SINGLE_HOST.md`: never touch it.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
  - **Its Keycloak runs in 1 GiB at about 950 MiB:** admin work runs in a one-off container of its image, on its network; the sync with Keycloak is required there (PLAN-62).
- **PLAN-64 took about 14 h 35 min from its start to its last push** (started 2026-12-05T12:45:41Z; its PR green at 01:47Z, then two limit changes and their runs until 03:20Z; merged at 20:15Z):
  - P0 1 h 9 min; P1+P2 37 min; P3 50 min; P4 57 min; P5 and P6 beside each other until 21:30Z; P7 1 h 11 min; P8 3 h 11 min;
  - one stop: the session ended while the migrator image built, and resumed from its file 5 minutes later;
  - CI: 18 checks; the PR's first run red on one scenario of AC-SEP-61c (its own clean-up left a draft; green on the rerun of the failed jobs); about 1,170 runner-minutes.
- **The owner's machine** (PLAN-53..64 progress files):
  - Linux 6.14, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last plans (11 GB at PLAN-63's start: its build cache was pruned by id). Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images (PLAN-64: 16 services in 23 min 6 s); **the migrator image through `docker compose build`** (about 20 min; PLAN-64's first attempt stopped in its EF bundles on NuGet connection resets — retry it; no buildx here, so the job's `docker build` cannot read `COPY --exclude`);
  - a prod-like stack starts in 13.5–16 min (PLAN-64 lost one start to RabbitMQ's health check under the start's load); a lab stack in about 17 min; the Testcontainers step about 17.5 min; the local CI steps 44–67 min;
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale**, and **a host-side build's MSBuild nodes attach to the clone's builds** (PLAN-63): run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, run `dotnet build-server shutdown` before them and after such a failure, and stop a leftover node by its PID;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`, and stalls over HTTP/3. The browser checks launch Chromium without QUIC, probe page by page (`Ux067PageProbe.ProbeEachAsync`), and never run beside a build. **Never confuse the owner's containers with the acceptance stack's;**
  - **its memory:** with a prod-like stack up, about 3 GB are left. PLAN-55's and PLAN-59's starts failed under load with the swap full; PLAN-62's AC-OPS-39f hit a segfault under load;
  - a full unit run was once aborted by a test host crash; it passed when rerun with `--blame`;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); the job's Chromium step uses `--with-deps` (sudo): use the Chromium in `~/.cache/ms-playwright`.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - **the triggers** (`.github/workflows/ci.yml`): a pull request to `main`, a push to `main`, every night at 02:00 UTC, and `workflow_dispatch`;
  - a PR run has 18 checks (about an hour). One acceptance stage can be rerun alone (`gh run rerun <id> --job <id>`), while its images artifact lives;
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`. The last step of `Acceptance` («Every stage job succeeded») fails when the image build or any stage failed;
  - **a commit that leaves the acceptance code tree unchanged reuses the PR's green run** (`scripts/ci/acceptance-reuse.ps1`, `reused-note.sh`): read in P0 what a push to `main` after a merge does, and what its artifact then says;
  - **the acceptance stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`, each with a time limit by QA-066's rule (about 1.5 times the measured duration):
    - `lab-main` 35 (the lab `main` group, 54 classes: AC-01..37's and the HCM, WF and EST classes) and `lab-rest` 30;
    - `prodlike` 65: the groups `journey`, `main`, `isolated` and `s2s42`. It took 40 min 35 s on PR #66, and about 52 min in a nightly run;
    - `prodlike-identity` 40: `identity` and `compensation`; `prodlike-cycle` 27; **`prodlike-settlement` 25** (PLAN-64; 10–16 min); `prodlike-final` 60 (it waits for the others and reads the run's folders); `prodlike-policy` 25; `leastpriv` 20; `meta` 60.

    Each job starts its own stack. **The acceptance project runs one class at a time,** in an order that changes from run to run;
  - **`ci-scope.json`:** `prodLike[]` 38 classes, all required; `lab[]` 59, 37 required; `excluded[]` 11 (AC-14 with COD-G; AC-17, 18, 22, 34, 35 and 36 with QA-G; the two server classes; DEMO-PAY's tool; one AC-QA-34 method), each with its owner and `reviewBy`. A class in a trx that `ci-scope.json` does not list fails the job;
  - **the payroll months registry** (PLAN-59, PLAN-64): `testdata/acceptance/payroll-months.json` by stack (`prodlike-main`, `prodlike-cycle`, `prodlike-settlement`, `lab-main`); `Pay059PayrollMonthsRegistryTests` and `scripts/pay059-validate.ps1` refuse two classes on one month of one stack. A moved class that runs payroll (AC-12, AC-21, AC-23 are there already) keeps its months on its new stack;
  - **D-QA-20:** the committed `acceptance-evidence/` is replaced only from the artifact of a CI run on `main` (`source: ci`, its run id); a local run is a draft (`source: local`). `scripts/ci/committed-evidence-check.sh` runs `acceptance-baseline-validate.ps1 -Committed` when a change touches `acceptance-evidence/`;
  - **the committed summary today:** generated 2026-11-06 from run 42287724602, code tree `54932f664e5e`, 72 folders; AC-09 and AC-12 `Blocked`, AC-21, 23 and 24 `Incomplete`, AC-17 and 18 `Stale`;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it. The Testcontainers step's filter is `Category=Testcontainers&Category!=ObjectStorage`;
  - **red on `main`:** `scripts/acceptance-baseline-validate.ps1` (the stale summary — **this plan's to turn green**, P-9) and `scripts/pol049-validate.ps1` (FAIL 28, read in P0).
- **The code today** (read on `87c19e26`; the plan was written on 2026-10-30, before PLAN-34..64 changed these files, so find code by its content, not by the plan's line numbers):
  - **AC-01..37** (`src/Tests/HRManagement.AcceptanceTests/Ac01…` to `Ac37…`):
    - `[RequiredAcceptance]` only on Ac11, Ac12, Ac13, Ac21, Ac22, Ac23, Ac25 and Ac33;
    - in `lab[]` not required: 01–10, 15, 16, 19, 20, 26–32, 37; required in `lab[]`: 11, 13, 24, 25, 33; required in `prodLike[]`: 12, 21, 23;
    - constant `db-checks` in Ac01..Ac10, Ac15 and others;
    - **AC-06** reads one lookup per manager and transfers no one;
    - **AC-09** stops at the gate: «the mode is derived by the server since PLAN-42»;
    - **AC-10** publishes as the approver (PLAN-47, D-POL-3) and asks through the owning service's identity (PLAN-42).
  - **`tests/acceptance/ac-ownership.json`** (95 ACs): this plan owns 20 with `provesClaim: false`; AC-24 and AC-25 (PLAN-58) and AC-20 (PLAN-38) are also `false`.
  - **The guards:** `AcceptanceSkipPatternArchitectureTests` (PLAN-33: no `WriteResult("Skip"…)`, no `return` after a result, `Blocked` only through `AcceptanceGate`, every scenario method asserts). There is no SQL guard over the scripts, no `sql-write-allowlist.json`, no `v1-doc-truth-validate.ps1`, no `v1-card-scope.json`, and no `Wave` or `Plan` trait on any class.
  - **The scenario scripts that write SQL:** `acceptance-quarantine-flow.ps1` (the pre-migration orphan's `INSERT` and `UPDATE`, and a `DELETE` of its quarantine entries), `acceptance-analytics-reconcile.ps1` (the injected drift's `UPDATE`), `acceptance-verify.ps1` (inserts into its counting tables — P0 confirms they are temporary). The payroll scripts are clean.
  - **The helpers:** `AcceptanceMessagingHelper.QueryAcceptancePostgresScalarAsync`; `AcceptanceHarness.RequirePersona`; `AcceptanceGate` and `RequiredAcceptanceAttribute`; the prod-like journey (`RecruitmentToHireJourneyProdLikeE2ETests`, `RecruitmentAcceptance`) and the E2E project's `RecruitmentJourney`; HR.Movements' `ITransferExecuted`; the personas `a-movements`, `br1-mgr`, `br2-mgr` (73 in all).
  - **The scripts:** `scripts/ci/acceptance-job.ps1` (`-Profile`, `-Scope`, `-Classes`, `-NoBuild`, `-Stage`, `-StageName`, `-MergeStages`, `-ListStages`) — no `-SkipStackUp`, no `-Repeat`; `scripts/acceptance-correlation-trace.ps1`; `scripts/sync-thesis-capability-verification.ps1` (maps each AC's `Pass` to the capabilities of `docs/THESIS_CAPABILITY_TRUTH_REGISTER_CURRENT.md`, reading `acceptance-evidence/` without its freshness); `scripts/acceptance-baseline-validate.ps1` (`-Committed`).
  - **The documents:** `docs/completion-backlog/` (00..15 and `README.md` with «قاعدة الإغلاق الملزِمة» and «ما لا يُقبل دليلاً»); `docs/qa/` (`dated-obligations.json`, `reopened-cards-registry.json` with 44 cards already reopened for non-behavioural tests, `test-count-registry.json`); the verification and UAT documents the plan's §4 table names, all present; `docs/AUDIT_PROTOCOL.md`.
  - **The unused model:** `src/Shared/HRManagement.SharedKernel/Payroll/ArrearsLedgerEntry.cs` (namespace `HRManagement.SharedKernel.Payroll`), beside the used `Payroll.Domain/Entities/ArrearsLedgerEntry.cs`; `docs/PAY_004_ARREARS.md` describes the former.
- **Lessons for every plan:**
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43). This plan adds no migration; if a fix needs one, lift `FORCE` per statement and prove it as the migrator.
  - **Testcontainers connects as a superuser,** so it cannot show a row-security defect. Prove such things as a non-superuser role.
  - **A migration test that seeds through today's model breaks when a later plan adds a column** (PLAN-63): seed an older schema with SQL of that schema.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in `docker-compose.acceptance-prodlike.yml`. **A class moved from the lab stack meets the prod-like stack's own values** (policy modes, approval chains, the payroll roles without `hr-admin`): read them before blaming the class.
  - **Personas:** a persona change needs `scripts/acceptance-reset.ps1` before the first start; never write `personas.json` while an image is building. Prefer data unique to each run over a new persona.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work. PLAN-64's AC-SEP-64h left current-month runs that refused AC-IAM-53a/d on a shared local stack: a payroll month belongs to one class (the registry).
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - a test posts the URL and the token the page renders (PLAN-44); an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - an approval title holds no long number (PLAN-60): test names use letters;
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57): PLAN-63's found eight defects, PLAN-64's took 21 minutes;
    - **read a state only after the event that makes it,** and **read a counter again within a window**;
    - **a test that calls a method by reflection fills no optional parameter** (PLAN-63);
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`; PLAN-64's first PR run).
  - **CI builds Release, where a nullable warning is an error** (PLAN-58's `bc4703ce`): run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure and set the limit, and look again after the PR's first runs (PLAN-64 moved `prodlike-settlement` 45 → 17 → 25 over three runs).
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation` (PLAN-53). So does an existing one that starts to write something new (PLAN-56);
    - a value whose name reads as sensitive (account, password, secret, token, national number) that flows into a log, an audit text or a stored field fails `cs/cleartext-storage-of-sensitive-information` (PLAN-55): name things by what they are;
    - a log line that writes a value built from the request or a message is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch:** a literal that looks like a key fails the check even if a later commit removes it (PLAN-56). Never write such a literal; never rewrite history after a push.
  - **The outbox guard matches a marked method by its name** (PLAN-57).
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline** (PLAN-61): unroll the items before counting, and test with 0, 1 and 2.
  - **A read-only subagent cannot write files** (PLAN-61): it returns its findings, and you write them.
  - **AC-INT-37b needs the prod-like journey to have run** (PLAN-61): locally, run `journey` before the isolated classes.
  - **The machine** (P-2): the disk; its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; helpers outside the tree; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag (PLAN-50).
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`): PLAN-60 missed a stack's end for 19 minutes.
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD (PLAN-60).
  - **The server:**
    - **the GHCR path** (PLAN-58): images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop (PLAN-56's 8-minute refusal);
    - **run the older server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`** (PLAN-59);
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated** (PLAN-40, PLAN-54, PLAN-56): run the same deploy again at once;
    - **Keycloak admin work on the demo runs in a one-off container of Keycloak's image on its network,** never inside the Keycloak container;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan65/vps/` (PLAN-48). **This matters more here: the only evidence committed by this plan comes from `main`'s run (P-9);**
    - a server check cleans up what it leaves open, and decodes a page before it compares Arabic text (PLAN-49);
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token (PLAN-55);
    - **when a plan changes what an older server check counts or who may act, that check is adapted, its meaning kept;**
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce` (PLAN-58);
    - **the older server checks are 105:** PLAN-64's 100 and its 5. These fail or flicker from this machine only. Record them, rerun them alone, and do not chase them:
      - `AC_POL_47_vps_the_migration…` (it reads a file lost with the formatted Windows machine);
      - `AC_POL_49`'s migration check (two policy drafts PLAN-59's checks left);
      - `AC_WF_46` (it reads a 5,000-line tail of a log that grows fast under the checks): it passes alone just after a sweep cycle;
      - `AC_OPS_39_vps_e_Keycloak…`, AC-OPS-39f's tour, and `AC_OPS_36e` on this machine's TLS flickers;
      - the browser tours, and AC-IAM-53's, AC-PAY-58's and AC-UX-67's screens, on `ERR_NETWORK_CHANGED` or a DNS flicker.
  - **Before the push, and before any fix pushed to the release branch:**
    - run the unit suite (its tests scan every source file) and the format check. After a test host crash, rerun it with `--blame`;
    - compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack, by psql;
    - run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
  - **The architecture project's first run after a build** takes about 2 min 25 s, outside the tests (PLAN-51).
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. **This plan edits many Arabic documents:** keep their encoding, their line endings and their tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year: between 21:00 and 24:00 UTC its date is already tomorrow's.
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-65-wave1-verification-docs.md` — **the plan; it is the specification.** Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report.
   - The eight gaps in their studies (listed under «Why this plan exists»).
2. **These reports:**
   - `reports/plan64-final-report.md` and its merge note;
   - `reports/plan41-final-report.md` (the honest baseline, D-QA-20, `ci-scope.json`, the summary), `reports/plan66-final-report.md` (the stage jobs, the reuse, the meta rule);
   - the reports that own an AC of §1: `reports/plan38-final-report.md` (AC-20), `reports/plan42-final-report.md` (AC-09's mode, AC-11, AC-13), `reports/plan45-final-report.md` (AC-11, AC-33), `reports/plan47-final-report.md` (AC-09/10), `reports/plan48-final-report.md` (AC-13, AC-14), `reports/plan49-final-report.md` (the domain in Enforce), `reports/plan52-final-report.md` (AC-02/03's refusal), `reports/plan58-final-report.md` (AC-24/25), `reports/plan59-final-report.md` (AC-12, AC-21..23).
3. **These documents:**
   - `docs/completion-backlog/README.md` (the closure rule), `docs/AUDIT_PROTOCOL.md`, `docs/CI_AND_TESTING.md`;
   - `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`, `acceptance-evidence/summary.md`, `docs/qa/dated-obligations.json`, `docs/qa/reopened-cards-registry.json`;
   - the rows D-QA-1, D-QA-4, D-QA-8, D-QA-20, D-QA-66-1 and D-V1-1..5 of `docs/OWNER_DECISIONS_REGISTER.md` (SYD-017, «no independent reviewer», is named in D-QA-1 and D-V1-3).
4. The code named in «The code today».
5. `docs/OPS_VPS_SINGLE_HOST.md` (the GHCR path, the disk).

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-64-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-64: PR #67's merge is in `git log origin/main --merges --oneline -4`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included.

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only picture at the start of P8, and go on with the local phases.
5. **`gh auth status`** shows an account with push rights to `omardefdev/HRManagement` and the `repo` and `workflow` scopes (P8 starts `deploy.yml`; P-9 may start `ci.yml` by hand).

## Decisions — already taken (no owner questions)

The owner accepted the plan's defaults on 2026-10-31 (the wave 1 survey; the rows of `OWNER_DECISIONS_REGISTER.md`). If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-QA-4, which AC-01..37 are required in CI:** 01–13, 15, 16, 19–21, 23–33 and 37. Out of CI: 17, 18 and 22 (chaos), 34 (the backup drill), 35 (performance), 36 (a human signature) — `NotRun` with QA-G's «ops-drill» (wave 2) — and 14 with COD-G (wave 2), as PLAN-48 assigned it. They stay in `excluded[]` with their owners.
- **D-V1-1, a card's status:** the repository's rule, word for word: a card without (1) a live run, (2) an output tied to a CI run, and (3) a named signature goes back to `Blocked`, «لا دليل حي».
- **D-V1-2, the UAT packs:** «ReadyForSign-off» → «Template» until the signature column is filled and every line points to its evidence (D-QA-8).
- **D-V1-3, the signer:** the owner as «مالك المنتج», by name and date, with the line «لا مراجع مستقل (SYD-017)» tied to a dated obligation. **Only he writes it.**
- **D-V1-4, AC-09 and AC-10:**
  - AC-09: Shadow on `Core.Recruitment` (its production value) through the domain's call point, not a raw API;
  - AC-10: Enforce on the domain PLAN-49 bound, published by two people as PLAN-47 changed it;
  - if PLAN-49 bound no domain to Enforce, AC-10 is `Blocked` with POL as its owner, and nothing is written over that.
- **D-V1-5, the validator's reach:** **enforced** on the cards and documents of the six areas and QA (the list of §4, P-7); **reported** only for the rest; the list only grows.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`.
- **D-QA-66-1:** the governance checks of the `meta` stage run when a change touches what they read, every night on `main`, and on every manual run.

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-65-wave1-verification-docs` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-64-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #67, its runs, its merge commit), and say so;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first, as PLAN-54..64 did;<br>&nbsp;&nbsp;– then delete `docs/plan-64-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Never commit another task's prompt or progress file,** and never touch `fix/candidate-notifications` or its files.<br>• **One plan at a time:** no locks and no second clone. |
| P-2 | **The machine (Linux): awake, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan65 --why="PLAN-65" sleep infinity`, detached. Record its PID in `artifacts/plan65/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache (by id). Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build and every stack start. Build an image only with at least 12 GB free; below that, prune this repository's build cache and remove this plan's unused images first. A watch that stops a build near 2 GB free stops it **by its PID**. If 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it (no build, no test host, no browser, no idle stack of this repository); read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; no unit or solution build while a stack is up.<br>• **The images:** one service at a time from the local base images (`acceptance-up.ps1 -UseLocalBaseImages`, and the helpers PLAN-53..64 kept outside the tree). This plan deletes a SharedKernel file and changes the tests and scripts: build every service image once from this tree, and **the migrator image** through `docker compose build`; then rebuild only the images a fix reaches. Never commit a helper.<br>• **One heavy job at a time:** never an image build beside a host test run or a browser check.<br>• **After an image build,** check that every service image and the migrator were rebuilt from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why. |
| P-3 | **The baseline (plan 0.2–0.5),** into `reports/plan65-baseline.md`.<br>• **0.2, the wave-1 classes:** every acceptance class of PLAN-34..64 (`[RequiredAcceptance]`, its `AC-<CODE>-<NN>` ids): the plan, the class, its scenarios, its file, its `ci-scope.json` entry, its last result in CI. Then every class gets `[Trait("Wave","1")]` and `[Trait("Plan","NN")]`; the classes of PLAN-66 and PLAN-67, and those before PLAN-34, get their `Plan` trait only.<br>• **0.3, the current summary:** the latest `Acceptance` artifact of `main` (`gh run download`), and `acceptance-baseline-validate.ps1` on it and on the committed one: the «before» of every AC, and what is not proved.<br>• **0.4, the cards and documents:** the counts by status in `docs/completion-backlog/` and the documents with «ReadyForSign-off», first by `grep`, then by the validator's `-ReportOnly` once it exists (P-7).<br>• **0.5, what the earlier plans owed this one:** AC-11 (PLAN-42, then a real journey in PLAN-45), AC-13 (PLAN-42, then PLAN-48), AC-10's minimum (PLAN-47), AC-20's live evidence (PLAN-38), AC-33 (PLAN-45), AC-24 and AC-25 (PLAN-58), AC-12 and the payroll scripts without SQL (AC-21..23, PLAN-59), the three tautologies of §2 — each tagged and green, or recorded `Blocked` with its owner. Nothing another plan owns is rewritten here.<br>• **The environment's reasons:** for each class P-6 moves, what it needs from its stack (services, overlays, personas, policy modes, payroll months), read before the move.<br>• **The two red validators:** what `pol049-validate.ps1`'s 28 failures are, and what `acceptance-baseline-validate.ps1` refuses.<br>• **The reuse on `main`:** what a push to `main` with an unchanged acceptance code tree runs, and what its artifact's summary names (P-9). |
| P-4 | **The guards (§2).**<br>• **`AcceptanceSkipPatternArchitectureTests`, extended** (it reads every acceptance file, not only new ones):<br>&nbsp;&nbsp;– **(a)** inside `WriteDbChecks`, `WriteAfter` and `WriteAudit`, no member whose value is a literal `true` or `false`, or a fixed `Guid` of `AcceptanceSeedIds` alone — each value comes from a variable the test read;<br>&nbsp;&nbsp;– **(b)** no C# expression `\|\| true`, `\|\| response.Status == 200` or `Consumed…() \|\| …Published…()` in any test project (string literals, such as a server check's shell command `grep … \|\| true`, are not C# expressions);<br>&nbsp;&nbsp;– **(c)** every class `ci-scope.json` lists as required carries `[RequiredAcceptance]`, and every class with it is listed as required;<br>&nbsp;&nbsp;– **(d)** every acceptance class carries its `Plan` trait, and every class of PLAN-34..64 its `Wave` trait.<br>• **`AcceptanceScriptSqlWriteTests`** (`src/Tests/HRManagement.UnitTests/Architecture/`): no `INSERT`, `UPDATE`, `DELETE` or `TRUNCATE` in a psql command of `scripts/acceptance-*.ps1` but what `tests/acceptance/sql-write-allowlist.json` names — each entry with its file, its line's content, its reason, its owner and a review date that `docs/qa/dated-obligations.json` carries (rule 2).<br>&nbsp;&nbsp;– The first list: `acceptance-reset.ps1` (the reset), `acceptance-quarantine-flow.ps1` (the pre-migration orphan, which no API makes on purpose), `acceptance-analytics-reconcile.ps1` (the drift is the scenario), and `acceptance-verify.ps1` if its writes go only to its own temporary tables.<br>&nbsp;&nbsp;– The payroll scripts stay clean.<br>• **Each guard has its own negative tests** on planted files under `testdata/qa/` (a constant `db-check`, a `\|\| true`, an `UPDATE` in a scenario script, an untagged required class): each guard red on them (AC-V1-65d).<br>• **`ArrearsLedgerEntry`:** `src/Shared/HRManagement.SharedKernel/Payroll/ArrearsLedgerEntry.cs` deleted, nothing referring to it; `docs/PAY_004_ARREARS.md` points to `Payroll.Domain/Entities/ArrearsLedgerEntry.cs` and drops the settlement that does not exist (AC-V1-65f). |
| P-5 | **AC-01..37, made to prove their names (§1).** One change per class, from the plan's table, adapted to today's code:<br>• **Ac01..Ac04:** `db-checks` from real psql queries; **AC-02 and AC-03:** one expected refusal per case, as PLAN-52 decided (403 or 404), never «either»; AC-02, AC-03 and AC-04 cover the list, the details and the export, not `lookup` alone (G-IAM-17).<br>• **Ac05:** a query scoped to the agency after `enter-tenant` and before `exit`, and two scenarios with two keys.<br>• **Ac06:** a real transfer BR1 → BR2 through HR.Movements (`a-movements` creates, a different person approves), then `ITransferExecuted`, then `br1-mgr` has lost the employee and `br2-mgr` has gained him — an employee of its own for each run.<br>• **Ac07:** a package id unique to each run; the tree counted from the database, not from the file.<br>• **Ac08:** the reconciliation's results before and after asserted in C#; the orphan's SQL stays the named allowance of P-4.<br>• **Ac09, Ac10 (D-V1-4):** through the domain's call point on the prod-like stack — AC-09 Shadow on `Core.Recruitment` (the ledger read from the database, not as a substring; the request allowed); AC-10 Enforce on PLAN-49's domain, published by two people, `v2EffectiveToClosedOnPublish` read from the database; **negative:** the same person publishing and approving → refused by the four eyes (AC-V1-65h).<br>• **Ac13, Ac20, Ac32:** the tag only (AC-13 as PLAN-42 and PLAN-48 left it; AC-20 with PLAN-38's live evidence; AC-32 is sound).<br>• **Ac15:** a real hire journey on the prod-like stack (the prod-like journey's own path), then the correlation id traced through HR.Core, the contracts, Payroll and Auth.Directory (`acceptance-correlation-trace.ps1`), its count asserted in C#.<br>• **Ac16, Ac19, Ac28:** the check moves from a script's exit code to C#: the receipts counted, the reconciliation's results, the scan's verdict — each by a query.<br>• **Ac21, Ac23:** the tag (they have it), periods unique to each run (the months registry), AC-23's profile state checked.<br>• **Ac26:** the real details call, not the search again. **Ac27:** the gate before the analysis. **Ac29:** wait for the link's expiry (a minute and a margin), then 403. **Ac30:** «no side effect» in C# (the references counted before and after). **Ac31:** the forged `CreatedAt` and `ApprovedBy` were not written. **Ac37:** 200 for br1's search, and the journey holds that request by its id.<br>• **Ac11, Ac12, Ac24, Ac25, Ac33:** no change here; P-3's 0.5 checks they are tagged and green.<br>**The rules:**<br>1. Every class of D-QA-4's list carries `[RequiredAcceptance]` (P-6 places it).<br>2. Every scenario repeats on one stack: data unique to each run, or a clean-up through the API. No `UPDATE` to reset a state.<br>3. **A product defect a hardened test finds is never hidden:** the scenario is `Fail` with its evidence and a line in the report naming its owner plan (`ac-ownership.json`). It is fixed here only if it is local and plain, with a regression test (PLAN-33's rule 8).<br>4. `ac-ownership.json`: each hardened AC `provesClaim: true` with its reason, once its scenarios assert their claim. |
| P-6 | **The CI scope, the repeat, the closure (§3).**<br>• **`ci-scope.json`:**<br>&nbsp;&nbsp;– the required AC-01..37 of D-QA-4 move from `lab[]` to `prodLike[]` as `required: true`, in a group of their own (`v1`) on a stage job of its own (`prodlike-v1`), with its limit by QA-066's rule (the local measurement, then the PR's first runs);<br>&nbsp;&nbsp;– a class the prod-like stack cannot carry stays in `lab[]`, `required: true`, with the missing service or set-up as its reason (P-3);<br>&nbsp;&nbsp;– its payroll months (AC-21, AC-23 and any other) on that stack in the registry;<br>&nbsp;&nbsp;– `ci.yml`'s matrix, `CiStepsParityTests`, and `prodlike-final`'s wait follow;<br>&nbsp;&nbsp;– the excluded ACs stay in `excluded[]` with their owners, and appear `NotRun` in the summary, never absent (rule 2).<br>• **`scripts/ci/acceptance-job.ps1`:** `-SkipStackUp` (use the running stack) and `-Repeat` (run the selected classes a second time on the same stack without a reset, the second results beside the first). **The `prodlike-v1` job runs with `-Repeat`.**<br>• **`AcV1Wave1ClosureTests`** (`[RequiredAcceptance]`, the group `final`, reading the run's folders as `AcQa41AcceptanceBaselineTests` does):<br>&nbsp;&nbsp;– **a:** every required class `Pass` in this run, with no `Stale` or `Incomplete`, and the summary's `gitSha` and images this run's;<br>&nbsp;&nbsp;– **c:** the `prodlike-v1` classes' two passes equal;<br>&nbsp;&nbsp;– **g:** the thesis register's sync, asked in `-WhatIf` on this run's summary, would write only fresh `Pass` lines;<br>&nbsp;&nbsp;– its evidence in the folder `AC-V1-65`.<br>• **`ac-ownership.json`:** the AC-V1-65 rows, and P-5's owners. |
| P-7 | **The documents' validator (§4).**<br>• **`scripts/v1-doc-truth-validate.ps1`** (ASCII, 5.1-compatible syntax; Arabic read as UTF-8): for each card and document of `docs/qa/v1-card-scope.json`:<br>&nbsp;&nbsp;– a card `Done` carries three lines: `- **الدليل الحي:** acceptance-evidence/AC-…` (the folder exists, its status `Pass`, its `gitSha` in `main`'s history), `- **تشغيل CI:** <run id>` (checked with `gh api` when a token is there), and `- **التوقيع:** <name and role> <date>`; otherwise it must be `Blocked` with a reason;<br>&nbsp;&nbsp;– a UAT pack that is not «Template» carries a filled signature table and links to its evidence;<br>&nbsp;&nbsp;– `-ReportOnly` (and `-All`) for what is outside the list.<br>• **`docs/qa/v1-card-scope.json`:** the cards and documents of the plan's §4 table (the six areas and QA). A ratchet test: it only grows.<br>• **A CI step** «Doc truth (V1)» in `scripts/ci/steps.json`, after the guards (`ci.yml` and `CiStepsParityTests` follow).<br>• **`V1DocTruthValidatorTests`** on documents under `testdata/qa/doc-truth/`: «Done» without evidence → fail; «Done» with its three lines → pass; a UAT pack «ReadyForSign-off» without a signature → fail (AC-V1-65e). |
| P-8 | **The documents' corrections (§4).**<br>• **Every row of the plan's §4 table** (G-QA-13, G-WF-13, G-POL-16, G-IAM-17, G-PAY-22, G-SEP-19, G-OPS-16), each document found by its content.<br>&nbsp;&nbsp;– The correction says what the code does today and points to the evidence: it promises nothing that is not done (rule 2);<br>&nbsp;&nbsp;– a test that reads a text, a file or a JSON value (the plan's examples: `Prod001ProductionBindingTests`' claim guards, `Sec001PortScanTests`' YAML expressions, `Wf002WorkInboxTests`' reflection) is no longer cited as evidence; `CreateViaEngineOrLegacy`, which PLAN-44 removed, leaves every list of evidence;<br>&nbsp;&nbsp;– `[x]` stays only on what the engine or the code does.<br>• **The cards in scope:**<br>&nbsp;&nbsp;– a card with its live evidence (a wave-1 AC folder `Pass` in the run of `main`) and its CI run gets those two lines and **stays `Blocked` «بانتظار توقيع مالك المنتج (D-V1-3)»**, listed in the final report for the owner;<br>&nbsp;&nbsp;– a card without live evidence → `Blocked` «لا دليل حي» with what is missing;<br>&nbsp;&nbsp;– **you write no signature, and no «Done» that needs one.**<br>• **The UAT packs:** «ReadyForSign-off» → «Template» (D-V1-2), and no other document says «ReadyForSign-off» without its signature.<br>• **`docs/qa/test-count-registry.json`:** generated in CI on HEAD. **`QA_COVERAGE_VERIFICATION.md`:** the number of the last CI run. **`QA_E2E_VERIFICATION.md`:** the corrected command, and «47 cases: one real journey and 46 surface checks» until QA-H.<br>• **The thesis register:** `scripts/sync-thesis-capability-verification.ps1` reads each AC's freshness and its «proves» column from PLAN-41's summary, and writes a capability's line only from a fresh `Pass` that proves its claim; `-Apply` runs on `main`'s evidence in the second PR (P-9) (rule 3).<br>• **The «الحالة» lines** of the eight gaps in their seven studies, each naming the plan and its evidence (rule 4).<br>• **The before and after of every card in scope** goes into the final report: its status, its lines, its reason. |
| P-9 | **The evidence from `main` (§3, D-QA-20).**<br>• **After the first PR merges,** `main`'s run on the merge commit: the push's run, or, if PLAN-66's reuse only points at the PR's run, a full run started by hand (`gh workflow run ci.yml --ref main`).<br>• **Its artifact** (`acceptance-evidence`): every required class `Pass` (AC-V1-65a), the `prodlike-v1` classes twice (c), no `Stale` or `Incomplete`, the excluded `NotRun` with their owners, `AC-V1-65` `Pass`.<br>• **A red required scenario** in that run: a test defect is fixed through a new PR; a product defect is `Fail` with its owner (P-5's rule 3). Wave 1 is **not** declared closed until a run on HEAD has every required class `Pass` (rule 1).<br>• **The second PR** (`release/plan-65-evidence`, from `main`):<br>&nbsp;&nbsp;– `acceptance-evidence/**` and `summary.md` replaced from that artifact (`source: ci`, its run id);<br>&nbsp;&nbsp;– the thesis register's sync with `-Apply`;<br>&nbsp;&nbsp;– the cards' `تشغيل CI` lines naming that run;<br>&nbsp;&nbsp;– the final report.<br>&nbsp;&nbsp;Its checks green — `committed-evidence-check.sh`, `acceptance-baseline-validate.ps1 -Committed` and the doc-truth step among them — and you merge it (P-15). |
| P-10 | **AC-V1-65a..h** (the plan's scenarios), and where each is proved.<br>• **a:** `main`'s run (P-9), read by `AcV1Wave1ClosureTests`. **Negative:** a planted failed required scenario on a local stack → the job red, and the summary names it and its owner.<br>• **b:** the required AC-01..37 `Pass` on HEAD; AC-06's transfer moves the employee's visibility. **Negative:** AC-02's `br1-mgr` asks for a BR2 employee's details and export → the decided refusal, and no row in the export.<br>• **c:** two passes on one stack with the same results: `prodlike-v1` in CI; the whole prod-like run locally (`acceptance-job.ps1 -Profile ProdLike -SkipStackUp -Repeat`).<br>• **d:** the guards green on the repository; red on the planted files (P-4).<br>• **e:** `v1-doc-truth-validate.ps1` PASS on the scope; exit 1 on a planted «Done» card without evidence and a planted «ReadyForSign-off» pack without a signature (P-7).<br>• **f:** no reference to `SharedKernel/Payroll/ArrearsLedgerEntry`; `PAY_004_ARREARS.md` points to the used entity.<br>• **g:** the register written only from a fresh `Pass`. **Negative:** a `Stale` folder → its line not written.<br>• **h:** AC-09 and AC-10 as P-5 says. |
| P-11 | **Local testing** (the owner's rule of 2026-11-06: only what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `AcceptanceSkipPattern\|AcceptanceScriptSqlWrite\|V1DocTruth\|CiStepsParity` on the unit project; `Int003\|Fun002` on the integration project (with `RUN_TESTCONTAINERS=true`); `pwsh scripts/v1-doc-truth-validate.ps1` and its `-ReportOnly -All`.<br>• **A fresh prod-like stack** (`scripts/acceptance-reset.ps1`, then `scripts/acceptance-up.ps1 -Profile ProdLike -UseLocalBaseImages -NoBuild`), under `RUN_ACCEPTANCE=true` and `ACCEPTANCE_REQUIRE_ALL=true`:<br>&nbsp;&nbsp;– the `journey` group first;<br>&nbsp;&nbsp;– each moved class alone, until each passes; then the `v1` group, and **again on the same stack** (`-SkipStackUp -Repeat`);<br>&nbsp;&nbsp;– then `main`, each class of `isolated` alone, `identity`, `compensation`, and the `s2s42` group with its overlays;<br>&nbsp;&nbsp;– `scripts/acceptance-evidence-summarize.ps1`, and `AcV1Wave1ClosureTests` on that local summary (`source: local`: it proves the test, not the claim), then `down -v`.<br>• **The cycle, settlement and policy stacks,** each on a fresh stack: `AcPay59FullCycleTests`, `AcSep64FinalSettlementTests`, `AcPol49EnforceOverlayTests` (AC-10's domain).<br>• **The lab stack:** the classes left there, and AC-11, AC-13, AC-24, AC-25 and AC-33 wherever they end.<br>• **`leastpriv`.** **E2E:** in CI only.<br>• **Then** the seeded counts of `scripts/acceptance-verify.ps1` by psql (`DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-12 | **What this plan changes for older tests and checks** (each adapted with its meaning kept).<br>• **The guards' first run on the repository** will find old patterns: each one fixed in its test (a query instead of a constant), never allowlisted, unless it is one of the named SQL allowances of P-4.<br>• **The classes moved to the prod-like profile:** their personas, overlays and months; a class whose assertion changes because the stack's value differs keeps its meaning (its claim), with the reason in the report.<br>• **`ci-scope.json`'s own tests** (`AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's), **the summary's tests** (`AcceptanceEvidenceSummaryTests`), `AcQa41AcceptanceBaselineTests` (the new `final` class beside it), `Pay059PayrollMonthsRegistryTests`.<br>• **The documents' own tests:** a test that reads a document this plan corrects (a status, a count, a phrase) follows the correction, its meaning kept, or is removed from the evidence lists if it only reads text.<br>• **The server checks:** none reads a card's status; any that reads a document this plan corrects follows. |
| P-13 | **The demo server facts this plan must respect.**<br>• **It runs Production in demo mode** (`Deployment__Mode=demo`). This release changes no schema; its images differ by the deleted SharedKernel file and nothing else that runs.<br>• **The checks add no user.** They read the release's state, and **run every server check: PLAN-64's 5 and the 100 older ones**, class by class, as the closure's server evidence (the final report's table: each class, its result, its time).<br>• **They never** execute, approve, request, pay, import, publish or change anything there; they add no realm user and write no Keycloak user.<br>• **Nothing moves:** Payroll's checksums (the demo moves money), the runs, the batches, the separations, the settlements — all as in the picture. |
| P-14 | **The demo server** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** after the release branch is pushed (P7), with the running tag on `origin/main` (`git branch -r --contains 0f59b5c63236`).<br>• **Backup first:** `pg_dumpall` under `/opt/hrm/backups/pre-plan65-<utc>/` (700/600), verified as before (every `CREATE DATABASE` statement, `SHA256SUMS`).<br>• **Before the deploy, read-only:** P-13's picture.<br>• **The disk:** at least 15 GB free before the pull (43 GB after PLAN-64). Below that, remove unused images of the release tags older than the running one — never the running tag's images, never Seq's volume; record what you removed.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-65 -f action=build`, find its run, and wait in short polls (about 14 minutes; «Waiting»). It gives 17 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed; a job red at Trivy has pushed an unsigned image: fix it and build again.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile` after PostgreSQL. Then the readiness and the smoke.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `0f59b5c63236` from GHCR. It is possible, and harmless for this release (no schema, no message change); record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: roll back, prove the demo works, and record the downtime. |
| P-15 | **Merge, by you, only after green checks — both PRs.**<br>1. **The first PR** (`release/plan-65`): push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it. Only when every check is green: `gh pr merge <n> --merge`.<br>2. **Then `main`'s run** (P-9), waited for in the same turn.<br>3. **The second PR** (`release/plan-65-evidence`): opened from `main` once that run is green; its checks waited for; merged with `gh pr merge <n> --merge` when green.<br>4. A red check: fix it on that PR's branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it.<br>5. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>**Never** push to `main` directly, force-push, or commit evidence that is not `main`'s run's. |
| P-16 | **No regression of PLAN-25, PLAN-36..64, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs;<br>• **the payroll:** every existing payroll result, unit for unit (AC-21's determinism among them);<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `PayrollWriteActionsTests`, `PayProfileWritersTests`, `Pay058SinglePaymentPathArchitectureTests`, `ScriptInvocationArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`;<br>• **the scripts:** the validate scripts `sep064`, `sep063`, `sep062`, `sep061`, `sep060`, `pay059`, `pay058`, `lva057`, `pay056`, `pay055`, `pay054`, `iam053`, `iam052`, `iam051`, `iam050`, `ux067`, `syr001` and `syr003`; `scripts/str002-control-catalog-validate.ps1`; `scripts/vps/lint-compose.ps1` (both chains); `scripts/int037-wiring-check.ps1`; **`scripts/acceptance-baseline-validate.ps1` green at the end** (P-9); `pol049-validate.ps1` as P-3 found it, or green. |

## Scope boundaries

**Out of scope** (from the plan):
- **QA-G «ops-drill» (wave 2):** the chaos, backup, performance and human-signature drills (AC-17, 18, 22, 34, 35, 36). They appear `NotRun` with their owner.
- **QA-H (wave 2):** turning the surface «journeys» into real journeys, among them the separation from the request to the vacated position (the E2E part of G-SEP-19).
- **The owning WF plan (wave 2):** replacing the reflection and existence tests of the workflow (`Wf002WorkInboxTests`, part of G-WF-13). Here they are only stopped from being cited as evidence.
- **Each plan 34..64:** its own AC scenarios. This plan only runs them together.
- **Rewriting** AC-11 (PLAN-42/45), AC-13 (PLAN-42/48), AC-12 (PLAN-59), AC-24/25 (PLAN-58), AC-33 (PLAN-45), and AC-20's live evidence (PLAN-38).
- **AC-14 and AC-EST's evidence** (wave 2, COD-G), as in PLAN-48.
- **The cards outside wave 1's areas:** reported only (D-V1-5).
- **The signatures:** the owner's (D-V1-3).

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- another task's prompt or progress file, or a helper of the local image builds;
- test-rewritten `testdata/*/out/*.json`, or **any evidence that is not the artifact of `main`'s run** (a local run's evidence, a PR run's evidence, a server check's output);
- a screenshot or any other image;
- any secret, token or password (templates keep their placeholders), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, the owner's branch `ops/ghcr-release-images`, its worktree, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- widen a policy, a scope or a role to make a page or a test work;
- **write a signature, or mark a card «Done» or a pack signed without the owner's signature;**
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it;
- hide a product defect: a failing claim stays `Fail` with its owner;
- write SQL in a scenario but through P-4's named allowances; reset a state with `UPDATE`;
- add a row to any ceiling list or allowlist beyond P-4's, or shrink a ratchet;
- declare wave 1 closed without a run on HEAD where every required class is `Pass`;
- on the demo: change anything, add a realm user, write a Keycloak user;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers or volumes;
- print a password, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, or delete a CI step;
- leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4).
- **An existing payroll result would change.**
- **A required class of an earlier plan turns red** on this branch for a reason this plan cannot fix without changing that plan's design (its owner named).
- **PLAN-49 bound no domain to Enforce** and AC-10's `Blocked` would hide a required class — record it with POL, as D-V1-4 says; stop only if the job cannot be green without it.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-14).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and neither the rollback nor the restore brings the demo back.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process (P-2). Check the Preconditions.
2. `git switch -c feature/plan-65-wave1-verification-docs origin/main`. Bring in PLAN-64's merge note, and commit this prompt file (P-1).
3. **The plan's baseline** into `reports/plan65-baseline.md` (P-3), and the demo's picture (P-13).
4. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(v1): baseline — the wave-1 classes and their CI results, the committed summary's state, the cards and documents counted, what the earlier plans owed this one`.

## P1 — The guards, the traits, the false evidence (§2; P-4)

- **The extended skip-pattern guard, `AcceptanceScriptSqlWriteTests` with its allowlist and dated obligations, the planted negatives, the `Wave` and `Plan` traits on every class, `ArrearsLedgerEntry` deleted and `PAY_004_ARREARS.md` corrected.**
- **The guards' first run:** every old pattern they find fixed in its test (P-12), the hardening of P2 included where it is the same change.
- **Tests:** the plan's unit filter; the architecture project.

Commit: `test(v1): guards against false evidence — no constant db-check, no tautology, no SQL write in a scenario script but the named ones, every required class tagged; the unused arrears model deleted`.

## P2 — AC-01..37 (§1; P-5)

- **Each class of P-5's table, hardened.** Before its first stack, **the reference check** (one read-only subagent) of its paths, fields, texts and personas against the source.
- **On the prod-like stack, one class at a time** (P-11): each until it passes, or fails with a product defect recorded with its owner.
- **`ac-ownership.json`:** `provesClaim` and the reasons.

Commit: `test(v1): AC-01..37 prove their names — queries instead of constants, one expected refusal, a real transfer and a real hire journey, the policy modes through the domain, data unique to each run`.

## P3 — The CI scope, the repeat, the closure test (§3; P-6)

- **`ci-scope.json`, the `prodlike-v1` job, `acceptance-job.ps1`'s `-SkipStackUp` and `-Repeat`, `AcV1Wave1ClosureTests`, the registry.**
- **Tests:** `AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests, `Pay059PayrollMonthsRegistryTests`, `pay059-validate.ps1`; `actionlint` on `ci.yml`.

Commit: `ci(v1): the required AC-01..37 on the prod-like profile in a stage job of their own, run twice on one stack; the wave-1 closure test`.

## P4 — The documents' truth (§4; P-7, P-8)

1. **`scripts/v1-doc-truth-validate.ps1`, `docs/qa/v1-card-scope.json`, the CI step, `V1DocTruthValidatorTests`.** Its `-ReportOnly -All` first, into the baseline's counts.
2. **The corrections of the plan's §4 table,** gap by gap (two read-only subagents may draft the findings of separate gaps; you write the files).
3. **The cards in scope, the UAT packs, the test count's registry, the coverage and E2E documents, the thesis register's sync script, the «الحالة» lines.**
4. **The validator PASS on the scope** (with the committed evidence of today, the cards whose evidence comes only from `main`'s run stay `Blocked` until P-9).

Commit: `docs(v1): the documents say what the evidence says — the cards in scope with their live evidence and CI run or Blocked with the reason, the UAT packs as templates until signed, the eight gaps' status; the doc-truth validator in CI`.

## P5 — The local stacks, then the independent review (P-11)

1. **Images and stacks.** Check the disk and the memory (P-2). Build the images, one service at a time, and the migrator. Record each stack's time to ready.
2. **The prod-like stack:** P-11's order, the `v1` group twice, the closure test on the local summary.
3. **The cycle, settlement, policy, lab and leastpriv stacks** (P-11).
4. The validate scripts of P-16, the seeded counts by psql, `down -v`, and the committed evidence restored.
5. **The full Testcontainers step on the host,** with CI's filter.
6. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan and the diff, and hunts for:
   - **a test that passes without proving its claim:** a value written rather than read; an assertion that accepts two outcomes; a scenario that cannot repeat; a hidden skip;
   - **a weakened test:** an assertion loosened, a class made not required, moved out of CI or excluded, an allowlist entry that hides a defect;
   - **a guard with a hole:** a pattern it misses, a negative test that would pass anyway, a scope it does not read;
   - **a document that claims more than its evidence:** a «Done» without its three lines, a «ReadyForSign-off» without a signature, a test of a text cited as evidence, a promise of work not done;
   - **a signature not written by the owner;**
   - **a product defect hidden** as a test change;
   - **the CI:** a limit not by QA-066's rule, the repeat not running, the closure test reading another run's folders;
   - **evidence committed that is not `main`'s run's;**
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests, and rerun only the classes the fixes touch.

Commit: `test(v1): the moved classes on the prod-like stack twice, the other groups after them; review fixes`.

## P6 — `main`

**`main`:** if `origin/main` moved (CANDIDATE-NOTIFY may have merged), merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, the months registry, the card scope).
- Rerun the guards, the doc-truth validator, and the acceptance classes the merge touched. Record what the merged change means for P8 and P-9.

Commit, only if the merge needed fixes: `fix(v1): main merged, conflicts resolved`.

## P7 — Local gates, the release branch, the first PR (P-15)

1. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P5's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror` (Lessons);
   - the local CI steps (P-2) on HEAD, the doc-truth step among them;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
2. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-65` from `main` (`--no-ff`).
   2. Write `reports/plan65-pr.md` (short), and commit it before the pre-push check compares HEAD (Lessons).
   3. `git push -u origin release/plan-65`
   4. `gh pr create --base main --head release/plan-65 --title "PLAN-65: wave 1's live verification and the documents' truth" --body-file reports/plan65-pr.md`
3. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read and fixed at once (P-15). The `prodlike-v1` job's limit is set from its first runs (QA-066's rule).

## P8 — The demo server (P-13, P-14), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-14's condition.
2. Take the backup, then **verify** it. Take the read-only picture (P-13) again — Payroll's checksums included — and compare it with P0's.
3. **The disk, then the GHCR build of `release/plan-65`, then the deploy** (P-14). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **Then check**, with evidence in `artifacts/plan65/vps/` (summarised in the final report, never in `acceptance-evidence/`). Run the server suites with nothing heavy beside them.
   1. **The release:** the running tag, everything healthy, no migration pending.
   2. **Every server check:** PLAN-64's 5 and the 100 older ones, class by class, the browser tours one at a time (Lessons); CANDIDATE-NOTIFY's too, if it merged; the checks that flicker from this machine rerun alone. Their table — class, result, time — goes into the final report as the closure's server evidence.
   3. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green.
   4. **Nothing moved:** the pictures as in step 2.
5. **If anything fails and cannot be fixed in the turn:** roll back as P-14 says, prove the demo works, and record it.

No commit of server evidence: its summary goes into the final report (P9).

## P9 — The merges, `main`'s run, the evidence PR, the final report

1. **The first merge (P-15), when every check of PR `release/plan-65` is green:** `gh pr merge <n> --merge`. Then `git switch main; git pull --ff-only`.
2. **`main`'s run** (P-9): wait for it in the turn; read its artifact; every required class `Pass`, `AC-V1-65` `Pass`. A red required scenario: P-9's rule.
3. **`reports/plan65-final-report.md`** (English), with these sections:
   1. Summary per phase.
   2. Commits (both PRs).
   3. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   4. **The wave-1 classes:** each class, its plan, its scenarios, its result in `main`'s run, its time.
   5. **AC-01..37:** each one's change, its result, its `provesClaim`; the excluded with their owners.
   6. **The guards** and their negative tests; the allowlist with its reasons and dates.
   7. **The CI:** the scope's changes, `prodlike-v1` and its limit, the repeat's two passes, the closure test.
   8. **The documents:** every card in scope before and after (status, lines, reason); the UAT packs; the corrections per gap; the thesis register's changes.
   9. **Product defects found** by the hardened tests, each with its owner plan.
   10. **AC-V1-65a..h:** each with its evidence.
   11. Unit, architecture, integration and acceptance results; **`main`'s run** (its id, its link, its artifact) as the evidence of record.
   12. **The server:** before and after, the backup location, the table of every server check, the rollback note.
   13. **For the owner:** the cards ready for your signature (each with its evidence and run lines), how to sign one (the line, D-V1-3, SYD-017), and the UAT packs that wait for it; anything else only the owner can decide.
   14. Items that other plans own, and defects for later plans.
   15. **Timing:**
       - total wall-clock;
       - active time, waiting for CI (each PR and `main`'s run), and every stop with its cause;
       - the builds, the stacks, each acceptance run, the deploy and the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 67`.
   16. **A readiness note for wave 2:** what is closed, what stays `Blocked` and why, the dated obligations, the excluded ACs' owners.
4. **The evidence PR (P-9, P-15):** `release/plan-65-evidence` from `main` with the evidence, the summary, the register's sync, the cards' run lines, and the final report; its checks green; `gh pr merge <n> --merge`.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`; `acceptance-baseline-validate.ps1 -Committed` and `v1-doc-truth-validate.ps1` green on it;
   - record both PRs' links, each check's result, both merge commits and `main`'s run in `reports/plan65-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-65-merge-note`, as the plans before did. **Do not open a third PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **One `Acceptance` run on `main`,** on the production-like profile: every required class `Pass`, the hardened classes twice on one stack with the same results, and `summary.md` committed from its artifact.
- **AC-01..37:** the required ones `Pass`; the others `NotRun` with their wave-2 owner. No `Pass` that does not prove its claim in the «proves» column.
- **The new guards are green,** with their own negative tests, and `ArrearsLedgerEntry` in `SharedKernel` is deleted.
- **`v1-doc-truth-validate.ps1` = PASS on its scope,** its step in CI; the 37 UAT packs «Template» or signed; no «ReadyForSign-off» without a signature in any document.
- **No card in scope says «Done» without its three lines,** and no signature was written by anyone but the owner.
- **The «الحالة» lines** of the eight gaps updated in their studies.
- **AC-V1-65a..h = Pass.**
- **`acceptance-baseline-validate.ps1` is green on `main`.**
- **Every existing payroll result is unchanged,** and the older classes keep their meaning (P-16).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The server** runs this release, and every server check passed on it, or is one of the known items of this machine.
- **Both merges** are done by you, through PRs, after green checks.

Then reply with a short summary in Arabic:
- is wave 1 closed: `main`'s run, its required classes, and the repeat;
- what changed in AC-01..37 — which now prove their names, and which product defects the hardened tests found, with their owners;
- the guards that stop false evidence from coming back;
- the cards: how many in scope, how many wait for the owner's signature, how many went back to `Blocked` and why;
- the UAT packs, and how the owner signs a card;
- the demo: the release and the server checks;
- AC-V1-65's result;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- both PRs' links;
- the path of the final report.
