# Task: PLAN-68 — Wave 1's tail: evidence from `main` that can be signed, the tenant header and link-token gaps, the dated obligations, CI and server-check upkeep (V1-T)

The deliverables:
- **Evidence the owner can sign on:** wave 1's evidence of record comes from a full run on `main` itself, so every evidence folder's commit is in `main`'s history. The sixteen cards that wait for the owner's signature point to that run, and pass `scripts/v1-doc-truth-validate.ps1` the day he adds his line — with no other change.
- **No tenant from a header the client wrote:** a human user without a tenant claim reaches no tenant by sending `X-Tenant-ID`. The gateway takes the header from a service account only, and refuses to start in Production otherwise.
- **No download token in the audit or the logs:** the token of a File.Storage link is stored nowhere — not in `gateway_audit_db`, not in a container's log, not in the edge's access log — and the old audit rows are scrubbed.
- **No dated obligation surprises CI:**
  - the coverage floor due on 2026-12-29 and the four SQL-write allowances due on 2027-01-28 are closed by work;
  - everything else that falls due before 2027-07-01 reaches the owner in one file, each item with the day CI starts to fail.
- **CI and the server checks are honest and hold:** the settlement job's limit comes from measurement, one gitleaks rule covers the evidence's field names, `pol049-validate.ps1` is green and runs in CI, the server checks change nothing outside their declared scope, and the realm check no longer runs `kcadm` inside the Keycloak container.
- **The demo server** runs it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks — **both PRs of this plan** (P-16).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions inside this plan.** Two things stay the owner's alone, and you prepare them without deciding them: **the signatures** (D-V1-3) and **the legal and governance decisions on what falls due in January 2027** (D-68-5, P-4).

**Why this plan exists** (`reports/plan65-final-report.md`, §3, §9, §12, §13, §14):
- **The sixteen cards cannot be signed today.**
  - The evidence of record is PR #70's own run, 47919454105. Its folders carry GitHub's test-merge commit `7a43823c`, which is not in `main`'s history, and `v1-doc-truth-validate.ps1` requires a `Done` card's `sourceSha` to be an ancestor of `origin/main`. A card the owner signs today is refused.
  - `scripts/acceptance-baseline-validate.ps1 -Committed` accepts a run of event `pull_request` or `push` only, and the push to `main` after a merge is cut short because the pull request already tested the same tree (`scripts/ci/dedupe-push-run.sh`). So no run on `main` can produce accepted evidence.
  - The validator is part of the acceptance code tree, so changing it in the PR that carries the evidence makes that evidence stale. The rule changes in one PR, and the evidence arrives in a second one.
- **A user without a tenant claim picks his tenant.** The gateway runs `UseHrTenantId`, and `TenantIdMiddleware.ResolveTenantId` reads `X-Tenant-ID` for any caller who is not a platform admin and has no tenant claim. `GatewayAccessTokenTransform.ForwardResolvedTenant` then forwards that value to the service as a tenant the gateway resolved. A Keycloak user created by hand, or by an incomplete import, has no `tenant_id` attribute.
- **Every local download leaves a live token in the audit.** `GET api/files/links/{token}` carries its token in the path, and `GatewayAuditMiddleware` stores the path as it is (it redacts the query only). The token is valid for five minutes, in a table the agency's auditors read.
- **Dates are coming.** `docs/qa/dated-obligations.json` warns 30 days before a date and fails CI 7 days before it:
  - `Payroll.Application`'s temporary coverage floor: review by **2026-12-29**, so CI fails from **2026-12-22**;
  - the four SQL-write allowances, and 118 other items of three registers: **2027-01-28**, failing from **2027-01-21**;
  - STR-002's seven legal exceptions and its legislative watch, and two CI exclusions: **2027-01-31**, failing from **2027-01-24**; from 2027-02-01 no payroll is calculated with the interim framework pack.
- **Small things broke quietly:** `main`'s first run after PR #69 lost `prodlike-settlement` at its 25-minute limit after a 16-minute image download; gitleaks needed three entries for four ACs' field names; `scripts/pol049-validate.ps1` has been red since PLAN-59 and no CI step runs it; six of the 105 server checks fail, and the checks of PLAN-53..64 move the demo's picture on every run.
- **This is the first plan of wave 2A** (`docs/PROGRAM_COMPLETION_ROADMAP.md`, §5.2). PLAN-69..83 build on a `main` whose evidence is signable and whose CI does not turn red on a calendar day.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..65 ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-65 is merged**, both its PRs (Preconditions).
- **Other tasks' work is theirs:** FIX-WF46J's PR #68, if still open; the owner's local branch `fix/candidate-notifications` (CANDIDATE-NOTIFY, postponed) and its files. Never touch them. If a session of either is running, `BLOCKED:`.
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one.

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the plan's 0.2–0.6, the header's senders, the tokens counted, the whole horizon, the two validators, the six failing server checks, what a manual and a nightly run on `main` do;
  - **the dated obligations** (§4, P-4): the coverage floor restored, the SQL guard and the two fixtures, the four allowances closed, the two files for the owner;
  - **the tenant header** (§2, P-5): the one resolver, the option and its start-up guard, the recorded refusal, the counter, the provisioning guard;
  - **the link token** (§3, P-6): every place a path is stored or logged, the old rows' scrub, the general test over the route table;
  - **the evidence rule** (§1, P-7): the summary's new fields, the validator's rule online and offline, the committed-evidence check, their tests;
  - **CI upkeep** (§5, P-8);
  - **the server checks** (§6, P-9): the declared writes and their guard, the picture tool, the realm check, AC-OPS-38's data, the six failing checks;
  - **AC-V1T-68a..h** (P-10);
  - **the evidence from `main` and the sixteen cards** (P-15);
  - **what this plan changes for older tests and checks** (P-12), each with its meaning kept.
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **The horizon is wider than the plan says** (P-4). The plan names the four SQL-write allowances and «three» STR-002 exceptions. The registry, read on `04e6a4c3`, holds more:
  - **one item the plan missed, and the nearest:** `QA-COVERAGE-TEMPORARY-FLOORS` / `Payroll.Application`, review by 2026-12-29. This plan closes it by work, first;
  - **seven** STR-002 exceptions end on 2027-01-31, not three, and the legislative watch stamp is due the same day;
  - 118 more items are due on 2027-01-28: ten acceptance classes left out of CI, five governance exceptions, and 103 accepted CodeQL findings; two more CI exclusions are due on 2027-01-31.

  You close what work in this plan closes. **You renew nothing and move no date:** the rest goes to the owner in one file with its dates. The plan's §4 text is corrected to these counts (P4).
- **The obligations script's date parameter is `-AsOfDate`,** not the plan's `-AsOf`.
- **Whether a manual run was narrowed cannot be read from GitHub's run record** (it does not return a dispatch's inputs). The validator proves a run's fullness from the run's jobs when a token is there, and from the summary's own fields without one (P-7).
- **The plan's header inventory needs the old behaviour and a counter.** The counter is permanent (AC-V1T-68b reads it), and the header's source is a setting, so one set of images serves both: the stack runs first with the old value to count, then with the new one (P-5, P-11).
- **The token reaches more places than the audit table** (P-6): the gateway's «Gateway routed» log line, `GatewayRequestMetricsStore`'s recent errors, File.Storage's own request log, and the edge's access log (`deploy/vps/Caddyfile`). All of them are fixed. Old log lines are not rewritten: their tokens expired five minutes after they were issued; the old audit rows are scrubbed, as the plan says.
- **«Server checks 100 % Pass»** means every check whose failure is the check's own, or the server's, is fixed here (P-9). A check that fails only on this machine's network or browser is rerun alone and recorded with its cause; it is not a defect of the check.
- **Local runs cover what this plan touches;** the full suite runs in CI (owner, 2026-11-06). The proof that no caller relied on the header is the PR's full CI run with the new value, after the inventory (P-11).
- **The plan's line numbers are of 2026-12-08, on `04e6a4c3`.** Find code by its content if `main` has moved.
- **The work is pushed and merged by you** (P-16).

**Standing owner instruction on merges** (PLAN-38 to PLAN-67): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-16).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.** PLAN-64's merge came about 17 hours after its last green push.

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan68-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan68-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan68-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the baseline's inventories;
  - the image builds (the migrator's apart) and the stack starts;
  - each acceptance run: the inventory run with the old value, each class of this plan, the reruns after the switch;
  - the GHCR build and the deploy, each of the two passes of the server checks, and every GitHub Actions run — both PRs' and `main`'s full run.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validators' reports) under `artifacts/plan68/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan68/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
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

You are a senior platform and quality engineer for regulated, multi-tenant HR and payroll systems, where a tenant boundary must hold against a forged header and a green result must mean what its name says:
- **tenant isolation behind a gateway:** the tenant comes from a verified claim or a server-side session, never from client input; the header between the gateway and a service is trusted only on a proven caller; start-up guards refuse an unsafe setting;
- **audit and log hygiene:** nothing that grants access is stored in an audit row, a request log, a metrics store or an edge log; old rows are scrubbed under forced row security, proved as the migrator;
- **evidence governance:** a committed summary taken only from a full, green run on `main`, checked online and offline; cards closed only with live evidence, a CI run and the owner's signature;
- **dated obligations:** a registry that fails CI before a date, closed by work or by a recorded decision of its owner, never by moving a date;
- **CI on GitHub Actions:** stage jobs and their measured limits, required checks, artifacts and their provenance, manual and nightly runs, gitleaks rules that hide nothing;
- **the services under test:** ASP.NET Core behind the YARP gateway, PostgreSQL with tenant row security, Keycloak personas and service clients, File.Storage's signed links, Caddy at the edge;
- **operating a demo server** through SSH: backup, picture, deploy by tag from GHCR, server checks, rollback;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here) and bash.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), signed in to GitHub with push rights, and you operate the demo server through `ssh hrm-vps`, as PLAN-36..65 did.

**Where things stand** when this prompt was written (2026-12-08):
- **`main` is `04e6a4c3`:** PLAN-65 merged through PR #69 at 2026-12-07T17:20:26Z (`add3eba1`), and its evidence through PR #70.
  - **PLAN-65's merge note is the local branch `docs/plan-65-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan65-final-report.md` (§1, §2, §3, §7, §9, §11–§16).
- **The wave-2A plans** (PLAN-68..83, their review, the roadmap's §5.2 and the register's wave-2A section) were written on 2026-12-08 and given to the owner as a package. They may be on `main`, on a branch, or uncommitted in the main folder (P-1).
- **The evidence of record today** is PR #70's run **47919454105** (event `pull_request`, on `fa224c3c`, test-merge commit `7a43823c`). `main`'s push run **47877645784** was green on its second attempt.
- **The sixteen cards ready for the owner's signature:** QA-003, QA-004, FUN-001, FUN-002, WF-001, WF-002, IAM-001, IAM-002, IAM-003, IAM-004, PROD-001, PAY-001, SYR-005, DOM-001, INT-001 and INT-003. Each is `Blocked` «بانتظار توقيع مالك المنتج (D-V1-3)» with its «الدليل الحي» and «تشغيل CI» lines. Twenty-one other cards in scope have no live evidence, and 46 UAT packs are «Template».
- **The GHCR path is in force:** the 17 release images are built in GitHub Actions and pulled by tag; **nothing is built on the server** (`docs/OPS_VPS_SINGLE_HOST.md`, «صور الإصدارات على GHCR»).
- **The demo server runs PLAN-65's tag `59015cd07ac0`** (previous `0f59b5c63236`): your rollback target, on GHCR.
  - **Its deploy:** 10 min 25 s; the smoke 50 passed, 0 failed, 1 warning (the client-side port probe); **37 GB free** after it.
  - **Its last backup** is `/opt/hrm/backups/pre-plan65-20261207T144713Z`.
  - **Its server checks: 99 of 105.** The six that failed:
    - `Server_realm_has_every_matrix_client_and_the_sync_is_idempotent` (`AcInt37VpsServerTests`): it runs `kcadm` with `docker exec` inside the Keycloak container, which runs in 1 GiB at about 950 MiB, and gets no output;
    - `AC_OPS_38_vps_leave_approval_and_id_card_creation_work_on_the_demo_server`: no employee there has an Annual 2027 balance of 10 days with no leave on 2027-01-03..05;
    - `AC_POL_47_vps_the_migration…` (it reads a file lost with the formatted Windows machine) and `AC_POL_49_vps_the_migration…` (two policy drafts that PLAN-59's checks left);
    - `AC_IAM_53_vps_the_salary_and_reference_change_screens…` (this machine's network) and `AC_UX_67_vps_every_key_page…` (its browser tour hung twice).
  - **The older checks moved the picture** after the deploy: PayrollRuns 34 → 36, SalaryLines 6375 → 6800, PayrollAdjustments 136 → 139, EmployeeBankAccounts 469 → 473, PayrollConfigurations 18 → 19, dual-control 9 → 10, PolicyTemplateVersions 93 → 97, TransferRequests 76 → 78, SeparationRecords 35 → 37, the policy ledger 309 → 324. The checks of `AcPay59VpsChecks.cs` and `AcSep60VpsChecks.cs` read their expected picture from environment variables (`PAY059_VPS_*`, `SEP060_VPS_*`), filled by hand from a script under `artifacts/`.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
  - **Keycloak admin work on the demo** runs in a one-off container of Keycloak's image, on its network; the sync with Keycloak is required there (PLAN-62).
- **PLAN-65 took 24 h 08 min** from its start (2026-12-06T22:39:47Z) to its last merge, 5 h 31 min of it the machine's shutdown:
  - PR runs took 64–77 min; `main`'s run 94 min with its rerun; the GHCR build 14 min 43 s; the 100 older server checks 4 h 05 min; local stacks 15–17 min to ready; the local CI steps in a fresh clone 59 min;
  - results: unit 7917, architecture 444, integration 718, Testcontainers 369;
  - the owner chose «Allowlist + new run» for gitleaks on 2026-12-08: three entries of `.gitleaks.toml` (path and line) for AC-IAM-52, AC-SEP-62, AC-SEP-63 and AC-TEN-48.
- **The owner's machine** (PLAN-53..65 progress files):
  - Linux, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last plans. Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images (16 services in about 23 min); **the migrator image through `docker compose build`** (about 20 min; retry it on NuGet connection resets; no buildx here);
  - a prod-like stack starts in 13.5–17 min; the Testcontainers step takes about 17.5 min;
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale**, and a host-side build's MSBuild nodes attach to the clone's builds: run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, run `dotnet build-server shutdown` before them and after such a failure, and stop a leftover node by its PID;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`. The browser checks launch Chromium without QUIC, probe page by page, and never run beside a build. **Never confuse the owner's containers with the acceptance stack's;**
  - **its memory:** with a prod-like stack up, about 3 GB are left;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); use the Chromium in `~/.cache/ms-playwright`.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - **the triggers** (`.github/workflows/ci.yml`): a pull request to `main`, a push to `main`, every night at 02:00 UTC (`schedule`), and `workflow_dispatch` with two narrowing inputs, `simulate_missing` and `classes`;
  - a PR run has 19 checks. The required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`;
  - **a push to `main` whose tree a pull request already tested** skips the heavy jobs (`scripts/ci/dedupe-push-run.sh`). **A PR commit that leaves the acceptance code tree unchanged** reuses that PR's newest green full `pull_request` run (`scripts/ci/acceptance-reuse.ps1`, which writes `artifacts/ci/run-identity.json` with `event` and `scope`: `full` or `narrowed`); it never reuses a push, a manual, a nightly or a narrowed run;
  - **the acceptance code tree** (`Get-AcceptanceCodeTree`) is the hash of `git ls-tree -r` without `acceptance-evidence/`, `reports/` and `docs/`. So a script is in the tree, and a card or a report is not;
  - **the stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`: `lab-main`, `lab-rest`, `prodlike`, `prodlike-identity`, `prodlike-cycle`, `prodlike-settlement` (limit 25), `prodlike-v1` (run twice on its stack, limit 30), `prodlike-final` (it waits for the others), `prodlike-policy`, `leastpriv` and `meta`. Each job starts its own stack, and the acceptance project runs one class at a time, in an order that changes from run to run;
  - **the `meta` stage** (D-QA-66-1) runs on a pull request only when it changes what the stage reads (`metaRule.triggerPaths`: `.github/**`, `.gitleaks.toml`, `docs/qa/**`, the validators and others); it runs every night on `main` and on every manual run;
  - **the summary** (`scripts/acceptance-evidence-summarize.ps1`) writes `summary.json` with `source`, `ciRunId`, `ciEvent` (from `GITHUB_EVENT_NAME`), `codeTree` and `repository`; `EvidenceRecorder` writes `ciRunId` and `ciEvent` into each folder's `metadata.json`. Neither writes the run's ref or its inputs;
  - **`scripts/ci/committed-evidence-check.sh`** runs `acceptance-baseline-validate.ps1 -Committed` when a pull request or a push changes `acceptance-evidence/`;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it. The coverage gate is `scripts/check-coverage.sh`, reading `coverage-floors.json`;
  - **red on `main`:** `scripts/pol049-validate.ps1` (FAIL 28; PLAN-67's `NameAr` changed the catalog's shape under PLAN-49's patterns), which no CI step runs.
- **The code today** (read on `04e6a4c3`):
  - **The validators:**
    - `scripts/acceptance-baseline-validate.ps1`, under `-Committed`: asks `gh api repos/<repo>/actions/runs/<id>` for `.repository.full_name`, `.conclusion` and `.event`, and refuses an event other than `pull_request` or `push`; `-SkipRunLookup` leaves the lookup out, and nothing then checks the event;
    - `scripts/v1-doc-truth-validate.ps1`: a `Done` card's evidence folder is `Pass`, its `metadata.json`'s `sourceSha` is an ancestor of `origin/main`, its `ciRunId` equals the card's run line (the run checked green with `gh api` when a token is there), and its signature line is present; `-SkipRunLookup` and `-SkipHistory` are for tests.
  - **The tenant:**
    - `src/Shared/HRManagement.ServiceDefaults/TenantIdMiddleware.cs` (`HeaderName` = `X-Tenant-ID`): `ResolveTenantId` returns, for a platform admin, his session's tenant or none; otherwise the tenant claim; otherwise **the header**;
    - `TenantContext.ResolveImpersonatedTenantId`: for a platform operator, the session item, then **the header**, then `TenantIdFlow`. In a service the session item does not exist (`UsePlatformTenantSession` runs at the gateway only), so this header read is how a service learns a platform admin's session tenant from the gateway;
    - `GatewayAccessTokenTransform.ForwardResolvedTenant` removes the client's header and writes the tenant the gateway resolved;
    - the gateway's pipeline (`src/Gateway/HRManagement.Gateway/Program.cs`): `UsePlatformTenantSession`, `UseHrTenantId`, `UseGatewayAccessTokenRefresh`, `UseAuthorization`, `GatewayUserNameRegistryMiddleware`, `UseGatewayAudit`;
    - every service calls `UseHrTenantId`; outside Development it also runs `UseHrGatewayCallerProof` (`GatewayCallerProofMiddleware`: a request is a service account's, `ServiceCallerPrincipal.IsServiceAccount`, or proven to come from the gateway, or it gets 403).
  - **The token:**
    - `src/Services/FileStorage/File.Storage.Web/Controllers/FilesApiController.cs`: `[HttpGet("links/{token}")]`, the only route with a token in its path today;
    - `src/Gateway/HRManagement.Gateway/Middleware/GatewayAuditMiddleware.cs`: redacts sensitive query values, stores `Path` as it is;
    - the gateway's `Program.cs`: the log line «Gateway routed {Method} {Path} -> {StatusCode} in {Elapsed}ms», and `GatewayRequestMetricsStore.Record(pathValue, …)`, which also keeps recent errors with their path;
    - `deploy/vps/Caddyfile`: the edge logs each request as JSON to stdout.
  - **The SQL allowances** (`tests/acceptance/sql-write-allowlist.json`, four `Open` entries, `reviewBy` 2027-01-28):
    - `SQLW-AC08-ORPHAN-INSERT` (`scripts/acceptance-quarantine-flow.ps1`) and `SQLW-AC19-DRIFT-UPDATE` (`scripts/acceptance-analytics-reconcile.ps1`): the write is the scenario;
    - `SQLW-VERIFY-BREAKDOWN-TEMP` and `SQLW-VERIFY-REFERENCES-TEMP` (`scripts/acceptance-verify.ps1`): inserts into temporary tables the script creates itself;
    - the guard is `AcceptanceScriptSqlWriteTests` (`src/Tests/HRManagement.UnitTests/Architecture/`); it also fails on an entry that matches no statement any more.
  - **The dated obligations:** `docs/qa/dated-obligations.json` (defaults `warnDays` 30, `failDays` 7), checked by `scripts/qa/dated-obligations-check.ps1` (`-AsOfDate`, `-Registry`) and `DatedObligationsTests`. Its rule: an obligation changes only by its status and a recorded decision, never by moving its date.
  - **The coverage floor:** `coverage-floors.json` has `floors["Payroll.Application"]` = 73 and one `temporaryFloors` entry (`ratchetTo` 75, measured 73.6 on 2026-10-30, `reviewBy` 2026-12-29, status `Temporary`, closed by `Restored`; decision D-QA-13; owner «payroll (PLAN-56..59)», all merged since).
  - **STR-002:** `docs/str-legal/control-catalog.json` holds seven `Active` exceptions that end on 2027-01-31 (`EX-STR2-TAX-INTERIM`, `EX-STR2-LAW50-UNCERTIFIED`, `EX-STR2-LAB-MULTI-INTERIM`, `EX-STR2-PEN-SEPARATE-INTERIM`, `EX-STR2-PRV-DPIA-INTERIM`, `EX-STR2-ARC-RETENTION-INTERIM`, `EX-STR2-LAW53-UNCERTIFIED`); `docs/str-legal/legislative-watch-stamp.json` has `nextDue` 2027-01-31. They are enforced by the CI horizon, by `PayrollLegalControlGuard` (from the day after `expiresOn`, a framework version that cites the exception is not approved, attested, published or calculated), by `AcPay54LegalFrameworkTests` (AC-PAY-54a), and the watch by `LegalControlStartupValidator` in Production when `EnforceLegislativeWatch` is on.
  - **The server checks** are partial classes around `AcOps36VpsBootTests` and `AcInt37VpsServerTests` (`Ac*VpsChecks.cs` in `src/Tests/HRManagement.AcceptanceTests/`), run only with `VPS_SSH_HOST=hrm-vps`.
  - **The personas** (`testdata/acceptance/personas.json`): `acc-central-a` (tenant A), `acc-negative-no-tenant` (a Keycloak user with no `tenant_id` attribute); the service client `svc-payroll`.
- **Lessons for every plan:**
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43). This plan scrubs old audit rows: read in P0 whether the audit table is under forced row security; if it is, lift `FORCE` per statement, and prove the scrub as the migrator role.
  - **Testcontainers connects as a superuser,** so it cannot show a row-security defect. Prove such things as a non-superuser role.
  - **A migration test that seeds through today's model breaks when a later plan adds a column** (PLAN-63): seed an older schema with SQL of that schema.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in `docker-compose.acceptance-prodlike.yml` — the header's source and the redacted prefixes among them.
  - **Personas:** a persona change needs `scripts/acceptance-reset.ps1` before the first start; never write `personas.json` while an image is building. This plan needs no new persona.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57);
    - **read a state only after the event that makes it,** and **read a counter again within a window**: the gateway writes its audit rows after the response;
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`);
    - **every value in `db-checks` comes from a query,** no tautology, no SQL write in a scenario script (PLAN-65's guards read every acceptance file).
  - **CI builds Release, where a nullable warning is an error:** run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule** (about 1.5 times the measured duration): a class added to a group adds its time; measure, set the limit, and look again after the PR's first runs.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation`;
    - a value whose name reads as sensitive (token, secret, password, account) that flows into a log, an audit text or a stored field fails `cs/cleartext-storage-of-sensitive-information`: **this plan works next to a token on purpose — pass the redacted path, never the token, and name things by what they are;**
    - a log line that writes a value built from the request is `cs/log-forging`: the redacted path is still request text, so log it the way the gateway's existing lines do;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch:** a literal that looks like a key fails the check even if a later commit removes it. Never write such a literal; never rewrite history after a push. **The negative case of AC-V1T-68g builds its fake secret at run time, in a temporary folder, and commits nothing** (P-10).
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline:** unroll the items before counting, and test with 0, 1 and 2.
  - **A read-only subagent cannot write files:** it returns its findings, and you write them.
  - **The machine** (P-2): the disk; its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag.
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`).
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD.
  - **The server:**
    - **the GHCR path:** images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop;
    - **run the server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`;**
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated:** run the same deploy again at once;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan68/vps/`. **The only evidence this plan commits comes from `main`'s full run (P-15);**
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token;
    - **when a plan changes what an older server check counts or who may act, that check is adapted, its meaning kept;**
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce`.
  - **Before the push, and before any fix pushed to the release branch:** run the unit suite (its tests scan every source file) and the format check; compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack, by psql; run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. Keep each document's encoding, line endings and tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year: between 21:00 and 24:00 UTC its date is already tomorrow's. The obligations script counts days in UTC; Payroll's legal gate counts them in Damascus.
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-68-wave1-tail-main-evidence-obligations.md` — **the plan; it is the specification.** Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report.
   - `docs/gap-study-verification/WAVE2A_REVIEW.md` and §5.2 of `docs/PROGRAM_COMPLETION_ROADMAP.md` (which plan owns what in wave 2A).
2. **These reports:**
   - `reports/plan65-final-report.md` and its merge note;
   - `reports/plan41-final-report.md` (the honest baseline, D-QA-20, the summary), `reports/plan66-final-report.md` (the stage jobs, the reuse, the dedupe, the meta rule);
   - `reports/plan42-final-report.md` (the gateway's proof and the service callers), `reports/plan48-final-report.md` (tenant least privilege), `reports/plan34-final-report.md` (QA-034's registry, D-QA-13), `reports/plan54-final-report.md` (the interim legal gate), `reports/plan62-final-report.md` (identity provisioning and the reconciliation).
3. **These documents:**
   - `docs/qa/dated-obligations.json` and every file it registers that has a date before 2027-07-01;
   - `docs/STR_002_CONFLICT_EXCEPTION_REGISTER.md`, `docs/str-legal/control-catalog.json`, `docs/str-governance/decision-log.json` (how a renewal was recorded once: `PG-OPS38-OBJECTSTORAGE-CI`);
   - `docs/ADR-QA-002-risk-based-coverage.md`, `docs/CI_AND_TESTING.md`, `docs/completion-backlog/README.md` (the closure rule);
   - `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`, `tests/acceptance/sql-write-allowlist.json`, `.gitleaks.toml`;
   - the rows D-QA-13, D-QA-18, D-QA-20, D-QA-66-1, D-V1-3 and D-68-1..6 of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».
5. `docs/OPS_VPS_SINGLE_HOST.md` (the GHCR path, the disk, what the server checks leave on every run).

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, FIX-WF46J's or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-65-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-65: the merges of PR #69 and PR #70 are in `git log origin/main --merges --oneline -6`.
3. **The plan file can be read** (P-1): `docs/acceptance-plans/PLAN-68-wave1-tail-main-evidence-obligations.md` is on `origin/main`, or on a branch of this repository, or uncommitted in the main folder. If it is nowhere: `BLOCKED:`, one line asking the owner for the wave-2A package.
4. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included;
   - **the wave-2A package, if the owner unpacked it without committing:** the sixteen plan files `docs/acceptance-plans/PLAN-68-…` to `PLAN-83-…`, `docs/gap-study-verification/WAVE2A_REVIEW.md`, and edits to `docs/PROGRAM_COMPLETION_ROADMAP.md` and `docs/OWNER_DECISIONS_REGISTER.md` (P-1).

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
5. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only picture at the start of P8, and go on with the local phases.
6. **`gh auth status`** shows an account with push rights to `omardefdev/HRManagement` and the `repo` and `workflow` scopes (P8 starts `deploy.yml`; P9 starts `ci.yml` on `main`).

## Decisions — already taken (no owner questions)

The plan's defaults stand (its table «قرارات مطلوبة قبل التنفيذ»): the owner runs this prompt with them. If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-68-1, the evidence of record from `main`:** `acceptance-baseline-validate.ps1 -Committed` accepts, beside `pull_request` and `push`, a green run on `refs/heads/main` of event `workflow_dispatch` with no narrowing input, or of event `schedule`. CI writes the event, the ref and the inputs into the summary, so the rule is also checked offline.
- **D-68-2, the tenant's source at the gateway:** the gateway never takes `X-Tenant-ID` from a human user. A user with no tenant claim and no platform session has no tenant: he sees nothing, and the refusal is recorded with its reason. Services read the header as today — only a gateway-proven request or a service account reaches them (PLAN-42).
- **D-68-3, paths that carry tokens:** a setting `GatewayAudit:RedactedPathSegments`, default `["/api/files/links/"]`; the segment after each prefix is stored as `[redacted]`. Old rows of `gateway_audit_db` are scrubbed by a data migration.
- **D-68-4, the four SQL allowances:**
  - the two temporary-table writes close because the guard learns that a write into a table the same script made with `create temp table` is not a write into the system;
  - AC-08's and AC-19's writes move into named scenario fixtures under `tests/acceptance/fixtures/`, applied by one runner the guard knows; their entries close.
- **D-68-5, the STR-002 exceptions:** a legal decision, the owner's alone. You renew no exception and move no date. If the owner states his decision in this session, record it in his words and apply exactly that. Otherwise they stay, and the final report opens with them.
- **D-68-6, the server checks that write:** each one writes only inside a named test scope and declares what it writes; the stored picture is refreshed by one tool after each deploy, never by hand.
- **D-V1-3, the signer:** the owner as «مالك المنتج», by name and date. **Only he writes it.**
- **D-QA-13:** a temporary coverage floor is ratcheted back by its review date; `globalThreshold` is never lowered.
- **D-QA-18:** a CodeQL finding is fixed or justified by its owner; never answered with a new baseline entry.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`.
- **D-QA-66-1:** the governance checks of the `meta` stage run when a change touches what they read, every night on `main`, and on every manual run.

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-68-wave1-tail` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits, in this order:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-65-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #69, PR #70, their runs, their merge commits), and say so;<br>&nbsp;&nbsp;– **the wave-2A plans, if `origin/main` does not hold them:** if they are on a branch (local or remote, or an open PR's head), merge that branch into yours — it holds documents only, and you never merge or close the owner's PR itself; if they are uncommitted in the tree, commit exactly the package's nineteen files (Preconditions 4) as `docs(wave2a): the sixteen wave-2A plans, their review, the roadmap and the decisions register`. Record which case it was;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first;<br>&nbsp;&nbsp;– then delete `docs/plan-65-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Never commit another task's prompt or progress file.**<br>• **One plan at a time:** no locks and no second clone (the fresh clone of the local CI steps and the throwaway worktree of P-15 are tools, removed after use). |
| P-2 | **The machine (Linux): awake, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan68 --why="PLAN-68" sleep infinity`, detached. Record its PID in `artifacts/plan68/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache (by id). Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build and every stack start. Build an image only with at least 12 GB free; below that, prune this repository's build cache and remove this plan's unused images first. If 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it; read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; no unit or solution build while a stack is up.<br>• **The images:** one service at a time from the local base images (`acceptance-up.ps1 -UseLocalBaseImages`, and the helpers PLAN-53..65 kept outside the tree). This plan changes `HRManagement.ServiceDefaults`, which every service carries, and adds a migration: build every service image once from this tree, and **the migrator image** through `docker compose build`; then rebuild only the images a fix reaches. Never commit a helper.<br>• **After an image build,** check that every service image and the migrator were rebuilt from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why. |
| P-3 | **The baseline (plan 0.2–0.6, and what this prompt adds),** into `reports/plan68-baseline.md`.<br>• **0.2:** the build, and the plan's filters on the unit and acceptance projects.<br>• **0.3, the header's senders, by reading:** every place in `src/`, `scripts/` and the test projects that sets `X-Tenant-ID`, each classified by caller kind (a human with a claim, a human without one, anonymous, a platform admin, a service account) and by where the request goes (the gateway, or a service directly). The live half comes with the first stack (P-5, P-11).<br>• **How a service learns a platform admin's session tenant:** confirm that it is the header the gateway writes, read by `TenantContext.ResolveImpersonatedTenantId`, and list who else reads the header.<br>• **0.4, the tokens stored:** `select count(*) from "GatewayAuditEntries" where "Path" like '/api/files/links/%'` on the demo server, read-only (on the local stack, with the first stack). And every other place a request path is stored or logged: the gateway's log line, `GatewayRequestMetricsStore`, each service's request log at its configured level, the edge's access log, and whether Seq receives them. Read whether the audit table is under forced row security.<br>• **0.5, the horizon:** `pwsh -NoProfile -File scripts/qa/dated-obligations-check.ps1 -AsOfDate <date>` for 2026-12-21, 2026-12-22, 2027-01-20, 2027-01-21, 2027-01-23, 2027-01-24 and 2027-07-01: the exact first failing day of each group, and every open item due before 2027-07-01 with its owner (P-4). For each item, also what stops outside CI on its date (a start-up check, Payroll's gate, the CodeQL gate), and whether the demo server enforces it (`EnforceLegislativeWatch` there).<br>• **The coverage floor:** `Payroll.Application`'s line coverage as the coverage gate printed it in the last green `CI` job on `main` (`gh run view <id> --log`), and in PR #70's run.<br>• **0.6, the two validators:** each of `pol049-validate.ps1`'s 28 failures with its cause; the pinned gitleaks (`scripts/ci/gitleaks.sh`) on the committed evidence without the three PLAN-65 entries: what it reports, by field name.<br>• **Manual and nightly runs on `main`:** what a `workflow_dispatch` run without inputs runs (no dedupe, no reuse, every stage job, the `meta` stage), and the last five nightly runs (`gh run list --workflow ci.yml --event schedule --limit 5`): if the nightly run is red, why — that is what your full run on `main` will meet, and its cause is fixed in this plan (P-8).<br>• **The settlement job:** `prodlike-settlement`'s durations in the last ten green runs, the image download apart from the tests.<br>• **The six failing server checks,** each read in its code, and each server check that writes, with what it writes (P-9). |
| P-4 | **The dated obligations (§4, D-68-4, D-68-5).**<br>**Closed by work, in this plan:**<br>• **The coverage floor (2026-12-29; CI fails from 2026-12-22) — first, in P1.**<br>&nbsp;&nbsp;– If the measured coverage of `Payroll.Application` is at least 75: `floors` back to 75, the `temporaryFloors` entry `Restored` with the measured value, its date and the run it came from; `docs/ADR-QA-002-risk-based-coverage.md` says so.<br>&nbsp;&nbsp;– If it is below 75: write unit tests for behaviour of `Payroll.Application` that no test covers yet (the gate's report names the uncovered files) until the PR's own coverage gate is green at 75, then restore as above. A test that asserts nothing, or covers lines without checking their result, is not one.<br>&nbsp;&nbsp;– Never lower a floor, never move the date. **If this plan's first PR cannot merge before 2026-12-22,** say so in the progress file the day you see it: every other PR will fail the horizon step from that day.<br>• **The four SQL allowances (2027-01-28):**<br>&nbsp;&nbsp;– `AcceptanceScriptSqlWriteTests` learns that a write into a table the same script created with `create temp table` (or `create temporary table`), earlier in the same psql command or session, is not a write into the system. `SQLW-VERIFY-BREAKDOWN-TEMP` and `SQLW-VERIFY-REFERENCES-TEMP` become `Closed`, each with its reason and date. Planted cases: a temp table created in another script, or a permanent table of the same name → still refused;<br>&nbsp;&nbsp;– `tests/acceptance/fixtures/AC-08-pre-migration-orphan.sql` and `AC-19-read-model-drift.sql` hold the two scenario writes, with their parameters passed by the runner (psql variables), never pasted into the SQL;<br>&nbsp;&nbsp;– `scripts/acceptance-apply-fixture.ps1` applies one fixture as the migrator role, and writes the fixture's name and its SHA-256 into the scenario's evidence. The guard knows this runner by name: it refuses any SQL write in a `scripts/**/acceptance-*.ps1` file, and any fixture the index does not list;<br>&nbsp;&nbsp;– `tests/acceptance/fixtures/README.md`: for each fixture, its scenario, why no interface makes that state on purpose, and its owner;<br>&nbsp;&nbsp;– `SQLW-AC08-ORPHAN-INSERT` and `SQLW-AC19-DRIFT-UPDATE` become `Closed`. No entry stays `Open`, and `QA-ACCEPTANCE-SQL-WRITES` no longer fails on any date. AC-08 and AC-19 pass with the fixtures, twice on one stack as before.<br>**Raised to the owner, with nothing changed** (no status, no date, no renewal, no new baseline entry):<br>• **`docs/str-legal/STR002-EXPIRY-2027-01-31.md`** (Arabic): the seven exceptions and the legislative watch. For each: what it covers, what stops and on which day (the CI horizon from 2027-01-24; Payroll's gate from 2027-02-01 in Damascus; AC-PAY-54a; Production's start-up for the watch, and whether the demo enforces it), and the two paths the plan names — certified values imported by PLAN-54's four-eyes path, or a renewal by a recorded owner decision with the signing roles of the catalog. No recommendation between them, and no decision the owner did not state.<br>• **`docs/qa/DATED-OBLIGATIONS-HORIZON-2027.md`** (Arabic): every other open item due before 2027-07-01, grouped by its day:<br>&nbsp;&nbsp;– **2027-01-28:** the ten acceptance classes left out of CI (`ci-scope.json`'s `excluded[]`), each with the plan that owns its work today per the roadmap (six of them still name «QA-G», which the roadmap replaced); the five open governance exceptions (`SCM-REVIEW-COUNT-0`, `SCM-UNSIGNED-COMMITS`, `SCM-MERGE-COMMITS`, `SUP001-DEPENDABOT-ALERTS-TOKEN`, `CI-PLAYWRIGHT-UBUNTU-2404-PIN`), each with its `closeWhen`; the 103 open CodeQL findings, counted by rule and by service, with a first triage by rule (what the finding is, what a fix looks like, how large) — **a triage, not a fix and not a justification;**<br>&nbsp;&nbsp;– **2027-01-31:** the `ObjectStorage` test category and `DemoPayrollPreparation`;<br>&nbsp;&nbsp;– **later:** `EX-MIG001-UNSUPPORTED-ACCESS` (2027-06-30).<br>&nbsp;&nbsp;For each group: the first day CI warns and the first day it fails, what else stops, what closes it, who owns it, and the form a renewal takes in that register — or that the register has no renewal form (`excluded[]` has no status; the CodeQL baseline has `Open` and `Fixed` only).<br>• **The final report opens with both files' dates.**<br>• **The plan's §4** is corrected to these counts, and its two commands to `-AsOfDate`. |
| P-5 | **The tenant header (§2, D-68-2).**<br>• **One resolver.** `TenantIdMiddleware.ResolveTenantId` decides, with a setting `TenantResolution:AcceptHeaderFrom`; `TenantContext.ResolveImpersonatedTenantId` reads what the middleware resolved (`TenantIdFlow`), never the header itself. The table, one unit test per row (`TenantIdMiddlewareResolutionTests`):<br>&nbsp;&nbsp;– **at the gateway (`ServiceAccountsOnly`):** a human with a claim → his claim, whatever header he sent; a human without a claim, with or without a header → none; anonymous, with a header → none; a platform admin with a session → the session's tenant; a platform admin without a session, with a header → none; a service account with a header → the header's tenant; a service account without one → its claim, or none;<br>&nbsp;&nbsp;– **in a service (`Services`):** the same as today for a caller with a claim; a platform admin whose request the gateway forwarded → the forwarded header's tenant; a service account → the header's tenant.<br>• **The defaults:** `ServiceAccountsOnly` in the gateway's settings for every environment, `Services` in each service; mirrored in `docker-compose.acceptance-prodlike.yml` and the other acceptance overlays that set gateway values (Lessons).<br>• **The start-up guard** (`ProductionConfigurationGuard`): in Production the gateway refuses to start with any value but `ServiceAccountsOnly`, naming the key. A test with each value.<br>• **The recorded refusal:** a request from a non-service caller that carries `X-Tenant-ID` while the gateway resolved another tenant, or none, goes on without the header's tenant, and its audit row carries the reason `client-tenant-header-ignored` (through `OrgScopeDenialContext`, as PLAN-65 wired denials into the audit). The header's value is not stored.<br>• **The counter** `tenant_header_resolution_total{caller}`: one count for every request whose tenant came from the header, by caller kind. It stays in the product.<br>• **The inventory before the switch (plan rule 1):** the first local stack runs the gateway with `TenantResolution__AcceptHeaderFrom=Services` (today's behaviour) through the groups of P-11; the counter must show no human and no anonymous caller. A caller it shows is moved to a claim or a session first, with its test. Then the gateway is recreated with `ServiceAccountsOnly`, and the same classes run again.<br>• **`/careers` does not change:** its tenant comes from the portal's session (`CandidatePortalSession`), not from the header.<br>• **The provisioning guard** (`IdentityProvisioningService`, PLAN-62): no Keycloak user is created for an employee without a tenant; the reconciliation counts the users without a `tenant_id` attribute and shows them. Platform admins have none by design: they are counted apart.<br>• **Acceptance scripts and tests that send the header:** each keeps working by what it really is (a service client's token, or a persona with a claim); none is fixed by loosening the rule. |
| P-6 | **The link token (§3, D-68-3).**<br>• **`GatewayAuditPathRedactor`** (`src/Gateway/HRManagement.Gateway/Middleware/`): replaces the segment after each prefix of `GatewayAudit:RedactedPathSegments` (default `["/api/files/links/"]`) with `[redacted]`. Cases: with and without a trailing slash, a different letter case, an encoded slash, a prefix at the end of the path, a path that only looks alike.<br>• **Every place the gateway keeps a path uses the redacted one:** the audit row, the «Gateway routed» log line, and `GatewayRequestMetricsStore` (its per-path counts and its recent errors).<br>• **File.Storage:** its request log does not write the raw path of that route at any level it runs with (P0 reads the levels; the fix is a redacting step in its pipeline or a filter on its request log, not a lower log level for the whole service).<br>• **The edge** (`deploy/vps/Caddyfile`, and the local chain's file if it logs the same way): the access log's `request>uri` passes through a filter that rewrites the same prefix (Caddy's `filter` log encoder with a `regexp` field filter). `scripts/vps/lint-compose.ps1` and the chain's checks stay green.<br>• **The data migration in `gateway_audit_db`:** rewrites the old rows by the same rule, once, idempotent; under forced row security it lifts `FORCE` per statement (Lessons); an integration test on PostgreSQL, run as the migrator role, with rows before and after; the number changed on each stack and on the demo goes into the report. Old log lines are not rewritten (their tokens expired).<br>• **The general test** (`GatewayAuditPathRedactionTests`): every route of every service whose template holds a `{token}` or `{code}` segment is either under a redacted prefix, or in a named exception with its reason (a code that grants nothing by itself). A new route with a token fails until it is classified.<br>• **The link itself does not change:** its lifetime, its signature (`LocalFileLinkSigner`) and its answer stay as PLAN-65 left them. |
| P-7 | **The evidence rule (§1, D-68-1).**<br>• **The summary's fields:** `scripts/acceptance-evidence-summarize.ps1` and `EvidenceRecorder` write, beside `ciEvent`, the run's ref (`ciRef`, from `GITHUB_REF`) and its inputs (`ciInputs`: `simulate_missing` and `classes` as the run received them, empty on other events). `ci.yml` passes the inputs to the steps that write them. `artifacts/ci/run-identity.json` keeps its `scope`.<br>• **`acceptance-baseline-validate.ps1 -Committed`:**<br>&nbsp;&nbsp;– accepts event `pull_request` or `push` as today;<br>&nbsp;&nbsp;– accepts `workflow_dispatch` and `schedule` only when the run's branch is `main` and its commit is in `origin/main`'s history, its conclusion is `success`, and it was a full run;<br>&nbsp;&nbsp;– **fullness, with a token:** every stage job of `stageJobs[]` concluded `success` in the run's last attempt (`gh api repos/<repo>/actions/runs/<id>/jobs`), and none was skipped; **without one:** `ciRef` is `refs/heads/main` and `ciInputs` are empty in `summary.json`. The two never disagree silently: with a token, a summary whose fields contradict the run fails too;<br>&nbsp;&nbsp;– each refusal names its cause: «a narrowed manual run», «a manual run on <ref>, not on main», «stage job <name> did not succeed».<br>• **`scripts/ci/committed-evidence-check.sh`** follows the same rule and holds none of its own: it runs the validator.<br>• **`v1-doc-truth-validate.ps1`'s history rule is not loosened.** Only the evidence's source changes.<br>• **Tests** (`AcQa41AcceptanceBaselineTests` and the validator's unit fixtures): a full manual run on `main` → accepted; a nightly run on `main` → accepted; `classes` not empty → refused; `simulate_missing` set → refused; a manual run on another branch → refused; a red run → refused; a summary that says `main` for a run that was not → refused with a token.<br>• **A rerun inside the run is accepted** when the job succeeded in its last attempt (the plan's rule 3), as in run 47877645784. |
| P-8 | **CI upkeep (§5).**<br>• **`prodlike-settlement`'s limit:** from P0's measurement by QA-066's rule, with the image download measured apart: the test step gets its own limit, and the job's limit adds the longest download seen and a margin. If the other stage jobs share the same shape (one matrix), they get the same structure with their own numbers; no limit is lowered below its rule.<br>• **One gitleaks rule for the evidence:** one allowlist entry for `^acceptance-evidence/`, matching a whole line whose field name is one of a closed list (`keycloakUserId`, `KeyPosition`, `KeyPositionId`, `leaveKey`, `key`) and whose value is a GUID or a code of the form `ACC-…` — nothing else. It replaces PLAN-65's three entries. `generic-api-key` still fires on any other value in the evidence (AC-V1T-68g's negative).<br>• **`scripts/pol049-validate.ps1`:** its patterns follow the catalog's shape after PLAN-67 (`NameAr`); every one of the 28 failures is explained by that shape, or is a real disagreement that is then fixed where it is wrong; a planted domain in the catalog without the registry → FAIL by name (AC-V1T-68f). It becomes a step of `scripts/ci/steps.json` (`ci.yml` and `CiStepsParityTests` follow), run with `-SkipTests` if the step list already runs those unit tests.<br>• **`tests/acceptance/ac-ownership.json`:** AC-06's text says a seeded law-50 employee is transferred, as the class does since the review.<br>• **A red nightly or manual run on `main`** (P-3): its cause is fixed here, whatever stage it is in, because P-15's run is one of those.<br>• **`ci.yml` changes** pass `actionlint` (`scripts/ci/actionlint.sh`). |
| P-9 | **The server checks (§6, D-68-6).**<br>• **Declared writes:** every server check that writes on the demo carries a declaration — an attribute naming its tables and its scope (the `CHK*` months and codes of the server's months registry, or the named records it creates). `VpsCheckWriteDeclarationArchitectureTests` reads the server-check files: a check whose code posts, puts, deletes, imports or runs a write through SSH without a declaration fails, with a planted case.<br>• **`scripts/vps/refresh-picture.ps1`:** reads the demo's picture, read-only, and writes one git-ignored file under `artifacts/` holding every stored value the checks expect (`PAY059_VPS_*`, `SEP060_VPS_*`, and the others P0 found). The checks read that file when the variables are not set. It replaces the hand-filled script; `docs/OPS_VPS_SINGLE_HOST.md` says when to run it (after each deploy, and after a pass of the checks that write).<br>• **The picture outside the declared scopes does not move** between two passes of all the checks (AC-V1T-68h): the tool's `-Compare` prints what moved, by table, and separates declared from undeclared.<br>• **The realm check** (`Server_realm_has_every_matrix_client_and_the_sync_is_idempotent`): `kcadm` runs in a one-off sibling container of Keycloak's image on the server's network, the admin password reaching it on stdin as today, never on a command line; nothing runs inside the Keycloak container.<br>• **AC-OPS-38's leave data:** the check creates what it needs through the product's own path (an API or a page), for an employee of its declared scope, and removes or closes it after. If that needs what PLAN-71 builds (LVA-B), the check is recorded as not run with that reason and owner, by the mechanism the server checks already use for a blocked check — never as `Pass`.<br>• **`AC_POL_47…` and `AC_POL_49…`:** each fixed in the check, its meaning kept: one reads what the server holds instead of a file of a machine that no longer exists; the other does not depend on drafts another check left (that check cleans up, or this one counts by its own scope).<br>• **`AC_IAM_53…` and `AC_UX_67…`** (this machine's network and browser): rerun alone, one at a time; a cause in the check itself (a wait without a limit, a page probed while another loads) is fixed.<br>• **This plan's own server checks** (`AcV1T68VpsChecks.cs`, read-only but for the audit rows any request leaves): a signed-in demo user who sends another agency's `X-Tenant-ID` sees his own agency only, and his audit row carries the reason; no row of `GatewayAuditEntries` holds a link's token after the deploy; the gateway's and File.Storage's logs since the deploy hold no path of that route with a token; the gateway runs with `ServiceAccountsOnly`. They add no user. |
| P-10 | **AC-V1T-68a..h** (the plan's scenarios), and where each is proved. The class is `AcV1T68WaveOneTailTests` (`[RequiredAcceptance]`, `[Trait("Plan","68")]`), in `prodLike[]` as `required: true`, in the group whose stack it needs, its time added to that stage job's limit by QA-066's rule; its evidence folder is `AC-V1T-68`; its rows in `ac-ownership.json`.<br>• **a:** in the class, the validator on fixtures (P-7's cases) and on this run's own summary fields; after the merge, P-15's run and its evidence PR's green checks. **Negative:** a narrowed run and a run on another branch refused by name; a card that points to the test-merge evidence `7a43823c` refused by the history rule, as today.<br>• **b:** `acc-central-a` sends tenant B's header → sees tenant A only; `svc-payroll` calls a service's internal route with tenant A's header → it works. **Negative:** `acc-negative-no-tenant` sends tenant A's header through the gateway → an empty employee list and 404 on a details page, the audit row with `client-tenant-header-ignored`, and the counter unchanged.<br>• **c:** a download through a local link → the file arrives, and the audit row's path is `/api/files/links/[redacted]`. **Negative:** the same token searched in `gateway_audit_db`, and in the logs of the gateway's and File.Storage's containers → zero.<br>• **d:** the SQL guard green with no `Open` entry; AC-08 and AC-19 pass with their fixtures, whose names and hashes are in the evidence. **Negative:** an `INSERT` planted in an acceptance script outside the fixtures folder → the guard fails and names the line.<br>• **e:** `dated-obligations-check.ps1 -AsOfDate 2027-01-22` → no failure from `QA-ACCEPTANCE-SQL-WRITES`, and none from `QA-COVERAGE-TEMPORARY-FLOORS` on 2026-12-30. **Negative:** a planted registry with an item due in 5 days → failure by its id.<br>• **f:** `pol049-validate.ps1` PASS, its CI step green. **Negative:** the planted domain → FAIL by name.<br>• **g:** the pinned gitleaks with the repository's configuration on the evidence of P-15's run → zero. **Negative:** a secret-shaped value in an evidence file under a field that is not on the list → reported. The fake value is put together at run time in a temporary folder scanned with `--no-git`; nothing of it is in the repository.<br>• **h:** on the demo, after the deploy: every server check, twice; the picture outside the declared scopes unchanged between the passes; the realm check `Pass`. **Negative:** a planted check that writes a table it did not declare → the architecture test fails. |
| P-11 | **Local testing** (the owner's rule of 2026-11-06: only what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `TenantIdMiddleware\|GatewayTenantHeaderForwarding\|GatewayAuditPathRedaction\|Pol049\|AcceptanceScriptSqlWrite\|DatedObligations\|CiStepsParity\|VpsCheckWriteDeclaration\|ProductionConfigurationGuard` on the unit project; `AcQa41AcceptanceBaseline\|AcceptanceEvidenceSummary\|AcceptanceCiScope` where they live; the scrub's integration test with `RUN_TESTCONTAINERS=true`; `pwsh scripts/pol049-validate.ps1`; the obligations script with P-10's dates.<br>• **A fresh prod-like stack** (`scripts/acceptance-reset.ps1`, then `scripts/acceptance-up.ps1 -Profile ProdLike -UseLocalBaseImages -NoBuild`), under `RUN_ACCEPTANCE=true` and `ACCEPTANCE_REQUIRE_ALL=true`:<br>&nbsp;&nbsp;– **first with the gateway on `Services`** (P-5's inventory): the `journey` group, then the classes that send the header or cross tenants — AC-01..05, AC-13, the `s2s42` group, `AcTen48LeastPrivilegeTests` on its stack, the careers and portal classes, and any class P-3's reading named — and the counter read by caller kind;<br>&nbsp;&nbsp;– **then the gateway recreated on `ServiceAccountsOnly`:** the same classes again, `AcV1T68WaveOneTailTests`, AC-08 and AC-19 twice on that stack, and the classes that download a file through a link (AC-29 among them);<br>&nbsp;&nbsp;– the counts of P-3's 0.4 on that stack, before and after the scrub's migration (a row planted by a real download made before the redaction is switched on, or by the integration test — never by a SQL write in a scenario script);<br>&nbsp;&nbsp;– then `down -v`, and the committed evidence restored.<br>• **The local VPS chain** (`deploy/vps/.env.vps-local`), if the edge's log filter needs proof before the server: one download through Caddy, and the edge's log line read.<br>• **Then** the seeded counts of `scripts/acceptance-verify.ps1` by psql (its temp-table inserts still run). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-12 | **What this plan changes for older tests and checks** (each adapted with its meaning kept).<br>• **Tests that passed a tenant by header as a human or anonymous caller** (unit, integration, acceptance, E2E): each moves to what the caller really has — a claim, a session, or a service client's token. A test that asserted «the header selects the tenant» for a human now asserts the opposite, by name.<br>• **Tests that read an audit row's or a log line's path** for the link route follow the redaction.<br>• **`AcceptanceScriptSqlWriteTests`' own negative tests** and PLAN-65's planted files follow the new rule (the fixtures folder, the temp tables); none is deleted to make the guard green.<br>• **AC-08 and AC-19:** the same state as before, made by the fixture; their assertions unchanged.<br>• **`AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests, `AcceptanceEvidenceSummaryTests`, `AcQa41AcceptanceBaselineTests`, `V1DocTruthValidatorTests`, `DatedObligationsTests`:** follow the new step, the new fields and the closed entries.<br>• **The server checks** that read the picture from the environment keep doing so when the variables are set; the file is the default. |
| P-13 | **The demo server facts this plan must respect.**<br>• **It runs Production in demo mode** (`Deployment__Mode=demo`). **This release changes behaviour there:** the gateway stops taking the header from a human (read on the demo, before the deploy, how many Keycloak users of the realm have no `tenant_id` attribute, and who they are by role — platform admins are expected; anyone else is listed for the owner, and no user is changed), the audit rows are scrubbed by a migration, and the edge's log format changes.<br>• **The picture before and after the deploy** (read-only): the running tag, Payroll's checksums, the counts of P-9's tool, the count of P-3's 0.4.<br>• **The checks that write do so only in their declared scopes.** They add no realm user and write no Keycloak user. Your own checks are read-only.<br>• **Nothing outside those scopes moves** between the two passes. |
| P-14 | **The demo server** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** after the release branch is pushed (P7), with the running tag on `origin/main` (`git branch -r --contains 59015cd07ac0`).<br>• **Backup first:** `pg_dumpall` under `/opt/hrm/backups/pre-plan68-<utc>/` (700/600), verified as before (every `CREATE DATABASE` statement, `SHA256SUMS`).<br>• **The disk:** at least 15 GB free before the pull (37 GB after PLAN-65). Below that, remove unused images of the release tags older than the running one — never the running tag's images, never Seq's volume; record what you removed.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-68 -f action=build`, find its run, and wait in short polls (about 15 minutes). It gives 17 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed; a job red at Trivy has pushed an unsigned image: fix it and build again.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile` after PostgreSQL. The edge's new log format arrives with the deploy's files; check that Caddy loaded it. Then the readiness and the smoke.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `59015cd07ac0` from GHCR. The scrub is one-way and harmless under the older images (they store new rows unredacted again); the header rule goes back with the images. Record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: roll back, prove the demo works, and record the downtime. |
| P-15 | **The evidence from `main`, and the sixteen cards (§1).**<br>• **After the first PR merges:** one full run on the merge commit of `main` — `gh workflow run ci.yml --ref main` with no inputs, found with `gh run list --workflow ci.yml --branch main --event workflow_dispatch --limit 1`. If a nightly run on that same commit is already running or green, it serves as well: do not start a second one.<br>• **It must be green in every job,** the `meta` stage included, each stage job of `stageJobs[]` at least once. A job that fails from the environment is rerun the same day; a red required scenario is a defect: a test defect is fixed through a new PR and a new full run; a product defect stays `Fail` with its owner, and the cards are not repointed.<br>• **If `main` moves** with a change to the acceptance code tree before the evidence PR merges, the evidence is stale: a new full run on the new head.<br>• **The evidence PR** (`release/plan-68-evidence`, from `main`), changing **no file of the acceptance code tree** (only `acceptance-evidence/`, `docs/` and `reports/`):<br>&nbsp;&nbsp;– `acceptance-evidence/**` and the summary replaced from that run's artifact (`source: ci`, its run id, `ciEvent`, `ciRef`, empty `ciInputs`);<br>&nbsp;&nbsp;– the thesis register's sync with `-Apply`;<br>&nbsp;&nbsp;– **the sixteen cards:** the «الدليل الحي» and «تشغيل CI» lines of each point to that run's folders and its id. **Their status stays `Blocked` «بانتظار توقيع مالك المنتج (D-V1-3)», and no signature is written;**<br>&nbsp;&nbsp;– the final report and the two files for the owner, if not merged already.<br>• **The dry run of the signature, never committed:** in a throwaway worktree under `artifacts/plan68/` (`git worktree add`, removed after), each of the sixteen cards gets the status `Done` and a line marked as a test in place of the signature; `v1-doc-truth-validate.ps1` runs there with the history check and the run lookup on → PASS for all sixteen. Record its output. Then the same with one card pointing to PR #70's evidence → refused by the history rule. Remove the worktree and check `git status` and `git worktree list`.<br>• **Then, on `main`:** `acceptance-baseline-validate.ps1 -Committed` and `v1-doc-truth-validate.ps1` green. |
| P-16 | **Merge, by you, only after green checks — both PRs.**<br>1. **The first PR** (`release/plan-68`): push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it. Only when every check is green: `gh pr merge <n> --merge`.<br>2. **Then `main`'s full run** (P-15), waited for in the same turn.<br>3. **The second PR** (`release/plan-68-evidence`): opened from `main` once that run is green; its checks waited for; merged with `gh pr merge <n> --merge` when green.<br>4. A red check: fix it on that PR's branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it.<br>5. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>**Never** push to `main` directly, force-push, or commit evidence that is not `main`'s full run's. |
| P-17 | **No regression of PLAN-25, PLAN-36..67, FIX-CAREERS-REF and DEMO-PAY.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs — the tenant classes (AC-01..05, AC-13, `AcTen48LeastPrivilegeTests`, `AcS2s42TrustBoundaryTests`), the platform session's, the careers portal's and the file classes above all;<br>• **the payroll:** every existing payroll result, unit for unit;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `ScriptInvocationArchitectureTests`, `AcceptanceSkipPatternArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`, `V1DocTruthValidatorTests`;<br>• **the scripts:** the validate scripts of PLAN-50..64 and `ux067`, `syr001`, `syr003`; `scripts/str002-control-catalog-validate.ps1` and `scripts/str002-control-runtime-validate.ps1` (unchanged: you touch no exception); `scripts/vps/lint-compose.ps1` (both chains); `scripts/int037-wiring-check.ps1`; `scripts/acceptance-baseline-validate.ps1` and `scripts/v1-doc-truth-validate.ps1` green at the end. |

## Scope boundaries

**Out of scope** (from the plan):
- **AC-14** (the dated structure on a fixed date): COD-G, wave 2B.
- **The drills** AC-17, 18, 22, 35, 36 and OPS-001/002/005, NFR-001/002: OPS-F and OPS-H (wave 2B), OPS-I (wave 3). **AC-34 and the restore drill:** PLAN-70.
- **The screen that classifies an employee's service regime** (AC-06's leftover): PLAN-82.
- **The twenty-one cards without live evidence:** their plans in waves 2A and 2B.
- **The signatures and the UAT packs:** the owner's (D-V1-3).
- **The final legal values** for payroll and end of service: PAY-E (wave 2B), by the owner's decision.
- **Every renewal, closure or fix of an obligation this plan does not close by its own work** (P-4): the CodeQL findings' fixes, the governance exceptions, the CI exclusions, the Playwright pin, STR-002. They are the owner's to decide, and you report them.

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/` (the picture file and the throwaway worktree among them);
- another task's prompt or progress file, or a helper of the local image builds;
- test-rewritten `testdata/*/out/*.json`, or **any evidence that is not the artifact of `main`'s full run** (a local run's, a PR run's, a server check's output);
- a screenshot or any other image;
- any secret, token or password (templates keep their placeholders), a real link token, or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, FIX-WF46J's PR, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- **write a signature, or mark a card «Done»** outside the throwaway worktree of P-15;
- **renew an exception, move a date, change an obligation's status without the work that closes it, or record a decision the owner did not state;**
- add a CodeQL baseline entry, a gitleaks entry beyond P-8's one rule, a row to any ceiling list or allowlist, or shrink a ratchet;
- lower a coverage floor or `globalThreshold`, or write a test that covers lines without checking a result;
- loosen `v1-doc-truth-validate.ps1`'s history rule, or accept a narrowed run, a run on another branch or a red run as evidence;
- let any caller but a service account choose a tenant by header at the gateway; widen a policy, a scope or a role to make a page or a test work;
- store or log a link's token, in a test's evidence too: evidence shows the redacted path and a count;
- write SQL in a scenario script, or a fixture the index does not list; reset a state with `UPDATE`;
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it;
- hide a product defect: a failing claim stays `Fail` with its owner;
- on the demo: add a realm user, write a Keycloak user, or write outside a check's declared scope;
- run anything inside the demo's Keycloak container;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers or volumes;
- print a password or a token, or rotate a secret that exists on the server;
- weaken a guard or delete a CI step;
- leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 5).
- **The inventory finds a human or anonymous caller of the product itself** (not a test) that depends on the header at the gateway, and moving it to a claim or a session would change that feature's design: name the caller and the options.
- **An existing payroll result would change.**
- **A required class of an earlier plan turns red** on this branch for a reason this plan cannot fix without changing that plan's design (its owner named).
- **`Payroll.Application` cannot reach 75** without tests that assert nothing: say what is uncovered and why, and stop before 2026-12-22 matters to other work.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-14).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and neither the rollback nor the restore brings the demo back.
- **`main`'s full run cannot be green** for a cause outside this repository's reach (a GitHub incident that lasts, a quota): the first PR stays merged, the cards stay as they are, and the line says what to rerun.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process (P-2). Check the Preconditions.
2. `git switch -c feature/plan-68-wave1-tail origin/main`. Bring in PLAN-65's merge note, the wave-2A plans if `main` lacks them, and this prompt file (P-1).
3. **The baseline** into `reports/plan68-baseline.md` (P-3), and the demo's read-only picture (P-13). Two read-only subagents may take the header's senders and the path sinks.
4. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(v1t): baseline — the tenant header's senders, the stored link tokens, the dated horizon to mid-2027, the two red validators, the six failing server checks, what a full run on main runs`.

## P1 — The dated obligations closed by work, and the two files for the owner (§4; P-4)

1. **The coverage floor first** (2026-12-29): restored from the measurement, or after the tests that bring it to 75.
2. **The SQL guard's temp-table rule, the two fixtures, their runner and index, the four entries `Closed`.**
3. **`docs/str-legal/STR002-EXPIRY-2027-01-31.md` and `docs/qa/DATED-OBLIGATIONS-HORIZON-2027.md`,** and the plan's §4 corrected.
4. **Tests:** `AcceptanceScriptSqlWrite`, `DatedObligations`, the obligations script on P-10's dates, the coverage gate's script on the last CI report if you added tests.

Commit: `test(v1t): the dated obligations closed by work — Payroll.Application's coverage floor restored, the acceptance scripts hold no SQL write (temp tables understood, AC-08 and AC-19 through named fixtures); the January horizon and STR-002 raised to the owner with their dates`.

## P2 — The tenant header (§2; P-5)

- **The one resolver and its table, the setting and its defaults, the start-up guard, the recorded refusal, the counter, the provisioning guard and the reconciliation's count.**
- **Tests:** `TenantIdMiddlewareResolutionTests` (a row each), `GatewayTenantHeaderForwarding`, the guard's, the audit reason's; the older tests of P-12.

Commit: `fix(ten): the gateway takes X-Tenant-ID from a service account only — one resolver, a start-up guard in Production, the ignored header recorded with its reason, a counter by caller kind; no identity is provisioned without a tenant`.

## P3 — The link token (§3; P-6)

- **`GatewayAuditPathRedactor` on every place a path is kept, File.Storage's request log, the edge's log filter, the scrub migration, the general test over the route table.**
- **Tests:** `GatewayAuditPathRedactionTests`; the migration's integration test as the migrator role; `scripts/vps/lint-compose.ps1`.

Commit: `fix(file): no link token in the audit or the logs — the gateway redacts the segment after each configured prefix in its audit rows, its request log and its metrics, File.Storage and the edge do the same, old audit rows are scrubbed; every route with a token is classified`.

## P4 — The evidence rule and CI upkeep (§1, §5; P-7, P-8)

1. **The summary's fields, the validator's rule online and offline, the committed-evidence check, their tests.**
2. **`prodlike-settlement`'s limit, the one gitleaks rule, `pol049-validate.ps1` green and in the step list, AC-06's ownership text, the nightly run's red cause if any.**
3. **Tests:** `AcQa41AcceptanceBaseline`, `AcceptanceEvidenceSummary`, `CiStepsParity`, `AcceptanceCiScope`, QA-066's; `actionlint`; the pinned gitleaks on the committed evidence with the new rule.

Commit: `ci(v1t): a full green run on main is evidence of record — the run's event, ref and inputs in the summary, the validator refuses a narrowed run or another branch by name; the settlement job's limit from measurement, one gitleaks rule for the evidence's field names, pol049-validate green and in CI`.

## P5 — The server checks' code, and AC-V1T-68 (§6; P-9, P-10)

- **The write declarations and their architecture test, `scripts/vps/refresh-picture.ps1`, the realm check through a sibling container, AC-OPS-38's data, the two migration checks, `AcV1T68VpsChecks.cs`.**
- **`AcV1T68WaveOneTailTests`, its place in `ci-scope.json`, its stage job's limit, `ac-ownership.json`.** Before its first stack, **the reference check** (one read-only subagent) of its paths, fields, texts and personas against the source.
- **Tests:** `VpsCheckWriteDeclaration`, `AcceptanceCiScope`, `CiStepsParity`.

Commit: `test(v1t): AC-V1T-68a..h; the server checks declare what they write, read their picture from one tool, and run kcadm from a sibling container`.

## P6 — The local stack, then the independent review (P-11)

1. **Images and stack.** Check the disk and the memory (P-2). Build the images, one service at a time, and the migrator. Record the stack's time to ready.
2. **P-11's order:** the inventory run on `Services` and its counter, the switch to `ServiceAccountsOnly`, the same classes again, this plan's class, AC-08 and AC-19 twice, the link classes, the counts before and after the scrub.
3. The validate scripts of P-17, the seeded counts by psql, `down -v`, and the committed evidence restored.
4. **The full Testcontainers step on the host,** with CI's filter.
5. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan and the diff, and hunts for:
   - **a way to a tenant by header that survives:** a caller kind the table misses, a second reader of the header, a service that trusts it without the gateway's proof, a setting that defaults open, an environment the guard does not cover;
   - **a token that survives:** a sink the redaction misses, an encoding that slips past the prefix, a test or an evidence file that stores a token, a route with a token left unclassified;
   - **evidence accepted that should not be:** a narrowed run, another branch, a red run, a summary that can be edited to pass offline, the history rule loosened;
   - **an obligation changed without its work:** a status set, a date moved, a renewal, a decision the owner did not state, a floor lowered, a coverage test that asserts nothing;
   - **a guard with a hole:** the temp-table rule accepting a permanent table, a fixture outside the index, a server check that writes without a declaration;
   - **a gitleaks rule that hides a real secret,** or a secret-shaped literal committed;
   - **a signature written,** or a card marked «Done»;
   - **a weakened test,** a product defect hidden as a test change;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests, and rerun only the classes the fixes touch.

Commit: `test(v1t): the header inventory and the switch on the prod-like stack, this plan's class, AC-08 and AC-19 through their fixtures; review fixes`.

## P7 — `main`, the local gates, the release branch, the first PR (P-16)

1. **`main`:** if `origin/main` moved, merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, `steps.json`, the obligations registry). Rerun the guards and the classes the merge touched. Commit only if the merge needed fixes: `fix(v1t): main merged, conflicts resolved`.
2. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P6's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror`;
   - the local CI steps (P-2) on HEAD, the new `pol049` step among them;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
3. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-68` from `main` (`--no-ff`).
   2. Write `reports/plan68-pr.md` (short), and commit it before the pre-push check compares HEAD.
   3. `git push -u origin release/plan-68`
   4. `gh pr create --base main --head release/plan-68 --title "PLAN-68: wave 1's tail — evidence from main, the tenant header and link-token gaps, the dated obligations" --body-file reports/plan68-pr.md`
4. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read and fixed at once (P-16). The stage jobs' limits are looked at again after the first runs (QA-066's rule). This PR changes what the `meta` stage reads, so that stage runs on it.

## P8 — The demo server (P-13, P-14), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-14's condition.
2. Take the backup, then **verify** it. Take the read-only picture (P-13) — Payroll's checksums, the users without a tenant attribute, the token count — and compare it with P0's.
3. **The disk, then the GHCR build of `release/plan-68`, then the deploy** (P-14). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **Then check**, with evidence in `artifacts/plan68/vps/` (summarised in the final report, never in `acceptance-evidence/`). Run the server suites with nothing heavy beside them.
   1. **The release:** the running tag, everything healthy, no migration pending, the scrub's count, the gateway's setting, the edge's log format.
   2. **`scripts/vps/refresh-picture.ps1`,** then **every server check, class by class** — the 105 older ones and this plan's — the browser tours one at a time; the checks that flicker from this machine rerun alone.
   3. **The picture again, then the second pass of every check, then the picture a third time** (AC-V1T-68h): what moved, declared or not.
   4. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green.
   5. Their table — class, result of each pass, time — goes into the final report.
5. **If anything fails and cannot be fixed in the turn:** roll back as P-14 says, prove the demo works, and record it. A fix to a server check found here goes onto the release branch (P-16), and the check is rerun.

No commit of server evidence: its summary goes into the final report (P9).

## P9 — The merge, `main`'s full run, the evidence PR, the final report

1. **The first merge (P-16), when every check of PR `release/plan-68` is green:** `gh pr merge <n> --merge`. Then `git switch main; git pull --ff-only`.
2. **`main`'s full run** (P-15): start it, or take the nightly run on the same commit; wait for it in the turn; read its artifact; every required class `Pass`, `AC-V1T-68` `Pass`. A red job or scenario: P-15's rule.
3. **`reports/plan68-final-report.md`** (English), with these sections:
   1. **For the owner, first:**
      - the sixteen cards, each with its evidence folder and its run, and the one line he adds to sign each (D-V1-3, SYD-017);
      - **STR-002:** the seven exceptions and the legislative watch — warning from 2027-01-01, CI red from 2027-01-24, no payroll with the interim pack from 2027-02-01 — and the two paths; whether the demo's services start after 2027-01-31;
      - **the January horizon:** each group with its count, the day CI turns red (2027-01-21 or 2027-01-24), what closes it and who owns it;
      - the users without a tenant attribute found on the demo, if any but platform admins.
   2. Summary per phase.
   3. Commits (both PRs).
   4. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   5. **The evidence rule:** the summary's fields, the validator's cases, the run of record (its id, link, event, ref, artifact), the dry run of the signature and its refusal case.
   6. **The tenant header:** the inventory by caller kind before the switch, the table and its tests, the guard, the counter's readings, what older tests changed and why.
   7. **The link token:** every sink and its fix, the rows scrubbed on each stack and on the demo, the route table's classification.
   8. **The obligations:** the coverage floor (measured, tests added if any), the SQL guard and the fixtures, the registry's state on 2026-12-22, 2027-01-22 and 2027-01-24 as the script prints it.
   9. **CI upkeep:** the settlement limit and its measurement, the gitleaks rule, `pol049-validate.ps1`'s 28 causes, the nightly run's state.
   10. **AC-V1T-68a..h:** each with its evidence.
   11. Unit, architecture, integration and acceptance results.
   12. **The server:** before and after, the backup location, the table of every server check over two passes, what moved and under which declaration, the six former failures one by one, the rollback note.
   13. **Product defects found,** each with its owner plan; items that other plans own.
   14. **Timing:**
       - total wall-clock;
       - active time, waiting for CI (each PR and `main`'s full run), and every stop with its cause;
       - the builds, the stack, each acceptance run, the deploy and each pass of the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 68`.
   15. **A readiness note for PLAN-69:** what it can rely on (the header rule, the evidence rule, the picture tool), and what is dated.
4. **The evidence PR (P-15, P-16):** `release/plan-68-evidence` from `main` with the evidence, the summary, the register's sync, the sixteen cards' two lines and the final report; the dry run of the signature recorded; its checks green; `gh pr merge <n> --merge`.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`; `acceptance-baseline-validate.ps1 -Committed` and `v1-doc-truth-validate.ps1` green on it;
   - record both PRs' links, each check's result, both merge commits and `main`'s full run in `reports/plan68-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-68-merge-note`, as the plans before did. **Do not open a third PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **The sixteen cards point to evidence from a full run on `main`,** every folder's commit in `main`'s history; the dry run shows each would pass with a signature; **no signature was written.**
- **`acceptance-baseline-validate.ps1 -Committed` accepts that run** and refuses a narrowed run, another branch and a red run by name, online and offline.
- **No human or anonymous caller gets a tenant from the header at the gateway;** the start-up guard enforces it in Production; the refusal is recorded; the counter shows service accounts only.
- **No link token in `gateway_audit_db` or in any log** the stack writes; the old rows are scrubbed, on the demo too.
- **`Payroll.Application`'s floor is 75 and `Restored`;** no entry of `sql-write-allowlist.json` is `Open`; the obligations script does not fail on 2026-12-22 or 2027-01-20.
- **The owner has both files:** STR-002 and the January horizon, each item with its dates. Nothing in them was renewed, moved or decided by you.
- **`pol049-validate.ps1` is green and a CI step;** the settlement job's limit comes from measurement; one gitleaks rule serves the evidence.
- **The server** runs this release; every server check passed twice, or is one of this machine's network items rerun alone; the picture outside the declared scopes did not move.
- **AC-V1T-68a..h = Pass,** with the folder `acceptance-evidence/AC-V1T-68/` from `main`'s run.
- **Every existing payroll result is unchanged,** and the older classes keep their meaning (P-17).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **Both merges** are done by you, through PRs, after green checks.

Then reply with a short summary in Arabic:
- **what the owner must do, first:** the sixteen cards and how to sign one; the STR-002 decision with its three dates; the January horizon with the day CI turns red and what each group needs;
- the evidence: `main`'s full run, and that the cards now pass with a signature;
- the tenant header: what the inventory found, what changed, and what a user without a tenant now sees;
- the link token: where it was kept, and how many old rows were scrubbed;
- the obligations closed: the coverage floor and the four SQL writes;
- CI: the settlement limit, the gitleaks rule, `pol049-validate.ps1`;
- the demo: the release, the server checks over two passes, the six former failures;
- AC-V1T-68's result;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- both PRs' links;
- the path of the final report.
