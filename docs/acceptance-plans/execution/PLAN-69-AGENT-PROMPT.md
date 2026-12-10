# Task: PLAN-69 — Every service on its production database role, under enforced row-level security (OPS-D)

The deliverables:
- **Every application connects as its `*_app` role, under enforced row-level security (RLS),** on the lab and production-like acceptance stacks and in CI, then on the demo server. Only `hrm-bootstrap` uses the administrator account.
- **System work runs under RLS with no general bypass:**
  - background jobs process each agency inside that agency;
  - seeds write each agency inside that agency;
  - the public `/careers` portal reads published rows through an explicit policy, and everything about a candidate inside the portal session's agency;
  - inbox receipts are recorded with the message's agency.
- **The agency is applied on every database command,** not only when a connection opens. A command with no agency returns nothing, and is counted.
- **Live proof:** every required acceptance class — AC-01..05 among them — passes with the production roles, and AC-20 proves its claim on the production-like stack.
- **The demo server** runs it in the `least-privilege` posture, with its picture unchanged.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks (P-17).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions inside this plan**: every decision is taken (see «Decisions»). Two things would need the owner, and each is a Stop condition: a case that cannot run agency by agency (D-69-1's alternative), and rows on the demo with an empty or unknown agency (D-69-4).

**Why this plan exists** (G-OPS-05, the RLS part of G-OPS-12, and what is left of G-OPS-02, in `docs/PRG_002_OPERATIONS_GAP_STUDY.md`; AC-20 in `tests/acceptance/ac-ownership.json`; G2's condition «العزل وRLS مثبتة»):
- **The stacks that prove isolation run as the database administrator.** The services of the lab and production-like stacks connect with `Username=${POSTGRES_USER}` (`docker-compose.services.yml`) — in CI that is `hrm_ci`, a superuser, and a superuser is exempt from every RLS policy. So AC-01..05 and every other class pass on EF's query filter alone.
  - Only the small `hrm-leastpriv` stack runs the `*_app` roles, with `Seed__Profile: None` and nine scenarios, because «acceptance seeds write rows for three agencies, which enforced row level security may refuse» (`docker-compose.acceptance-leastpriv.yml`).
  - AC-20's row says so itself: `provesClaim: false`.
- **The demo server runs as the administrator too:** `Deployment__DbPosture: demo` (`docker-compose.vps-demo.yml`), and `deploy/vps/remote-deploy.sh` refuses `HRM_DB_POSTURE=least-privilege` in demo mode «before wave 2 (OPS-D)».
- **The agency is set once per connection.** `NpgsqlTenantSessionInterceptor` runs `set_config('app.current_tenant', …, false)` when a connection opens, and does nothing when there is no agency. A context that keeps its connection and moves to another agency (a seed for three agencies, a job that loops) keeps writing as the first one, and the policy's `WITH CHECK` refuses the rest.
- **The system bypass removes EF's filter only.** `IgnoreTenantFilterForSystem` calls `IgnoreQueryFilters()`; under RLS the query still returns nothing. The file scan job reads its queue that way: every uploaded file would stay `PendingScan`. Offers would never expire, and `/careers` would show no posting.
- **A receipt can be lost silently.** `DbContextIntegrationMessageInbox.TryRecordAsync` stages a receipt with the empty agency when the message carries none, the policy refuses it, and the `catch (DbUpdateException)` meant for a duplicate swallows the refusal.
- **PLAN-68 closed the gateway side** (the agency never comes from a client's header). This plan closes the database side. PLAN-70 (backup and restore under RLS) and the G2 gate (PLAN-83) build on it.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..68 ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-68 is merged**, both its PRs (Preconditions).
- **Other tasks' work is theirs:** FIX-WF46J's PR #68, if still open; the owner's local branch `fix/candidate-notifications` (CANDIDATE-NOTIFY, postponed) and its files. Never touch them. If a session of either is running, `BLOCKED:`.
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one.

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the bypass inventory, every piece of system work that touches the database, the trial run under RLS, the demo's readiness;
  - **the agency on every command** (§1, P-4);
  - **system work agency by agency** (§2, P-5): the known agencies, the loop, every background job, the maintenance and provisioning paths;
  - **the seeds** (§2, P-6);
  - **`/careers`** (§3, P-7);
  - **messages and receipts** (§4, P-8), and the file-reference outbox's delivery, which PLAN-68 found broken;
  - **the stacks and CI on the production roles** (§5, P-9): both acceptance stacks, the E2E stack, the tests' and scripts' own database access;
  - **the guards** (P-10);
  - **AC-OPS-69a..h** (P-11);
  - **the demo server in the `least-privilege` posture** (§6, P-14, P-15);
  - **what this plan changes for older tests and checks** (P-13), each with its meaning kept.
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **The plan file may be absent, and that does not stop you.** The wave-2A plans were given to the owner as a package and were not in the repository when PLAN-68 ran; the owner then said «افعل المناسب», and the prompt served as the specification. The same holds here (P-1).
- **The plan's counts are of 2026-12-08.** Read on `4668ae29`, the bypass enum is `SystemTenantBypassPurpose`, with about 105 call sites outside the tests: `PublicCareersPortal` 38, `BackgroundQueueProcessing` 32, `SeedInitialization` 31, `OrganizationMaintenance` 2, `TenantProvisioning` 1, and `NationalSharedRead` 3 inside the national extension. Recount in P0, and find code by its content.
- **The inventory is wider than the bypass.** A job that reads a table with no agency and no bypass is in no list today, and returns nothing under RLS without an error. So P0 lists every hosted service (18 files today), every consumer and saga, every start-up task and every database access outside EF's interceptor — and the trial run's counter names the rest (P-3, P-4).
- **«No role holds `BYPASSRLS`» means no application role and no new role.** `hrm_backup` holds it since PLAN-38, because `pg_dump` refuses tables under RLS without it; it is read-only, and PLAN-70 owns it. `scripts/sql/ten002c-harden-tenant-rls.sql` keeps refusing it on every `*_app` role.
- **«No agency» has two meanings, and only one is an error** (P-4): a read that is public on purpose (`/careers`' published rows, the national shared tables) runs in a declared public scope; a command with neither an agency nor that scope is the accident the counter counts and the test stacks refuse.
- **The trial run comes after the first change, not before it** (P-3): the per-command interceptor and its counter are built first, so one set of images gives the trial run its list by table. The plan's «before any change» meant before the conversions, and that still holds.
- **The demo moves in two steps, and the way back is the posture** (P-15): first this release under the `demo` posture it runs today, then the switch to `least-privilege` — so a failure names its cause. The way back is tried once, on the demo, before the switch counts as done.
- **The readiness check stops on business rows** (P-14). Receipts the inbox wrote with the empty agency before this plan are a named technical exception: counted, reported, left as they are.
- **No evidence is committed** (P-16). The committed evidence of record is `main`'s run 48211888199, which the sixteen cards that wait for the owner's signature cite; replacing it would change the lines of cards he may be signing. AC-OPS-69's evidence is the artifact of the PR's run and of `main`'s next full run, named in the final report.
- **Local runs cover what this plan touches** — here that is most of the production-like stack. The full suite, on every stage, runs in CI (owner, 2026-11-06).
- **The work is pushed and merged by you** (P-17).

**Standing owner instruction on merges** (PLAN-38 to PLAN-68): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-17).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.**

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan69-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan69-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan69-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the baseline's inventories;
  - each of the three image builds (the migrator's apart), and each stack's start with the bootstrap's share of it;
  - each acceptance run: the trial run under RLS, each group on each stack after the conversions, this plan's class, the reruns;
  - the GHCR build, each step on the demo (the release, the switch, the way back, forward again) with its downtime, the server checks, and every GitHub Actions run — the PR's and `main`'s.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validators' reports) under `artifacts/plan69/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan69/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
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
  - every check green → merge (P-17), with no question to the owner;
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

You are a senior platform and data engineer for regulated, multi-tenant HR and payroll systems, where an agency's rows must be unreachable from another agency even when the application's own filter is wrong:
- **PostgreSQL row-level security:** `ENABLE` and `FORCE`, `USING` and `WITH CHECK`, permissive policies for a narrow public read, table ownership, role attributes, default privileges; what a superuser, an owner and `BYPASSRLS` each skip;
- **the session's agency:** `set_config` at session scope, what a rolled-back transaction undoes, what a pooled connection keeps and resets, one setting per command without a round trip that is not needed;
- **Entity Framework Core and Npgsql:** connection and command interceptors, query filters and what removing them does not do, scopes and contexts in background work;
- **system work in a multi-tenant product:** jobs that loop over agencies with one scope each, seeds, provisioning, queues, idempotent consumers and their receipts, a message's agency in its header;
- **least-privilege operations:** a bootstrap that creates roles and migrates as the migrator, applications that own nothing, a start-up guard that refuses the administrator, moving a live demo from one posture to another and back;
- **acceptance and CI:** production roles on every stack, tests that read through a role that cannot write, stage limits from measurement;
- **the services under test:** ASP.NET Core behind the YARP gateway, MassTransit on RabbitMQ, Keycloak personas, File.Storage's scan queue, the recruitment portal;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here), bash and SQL.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), signed in to GitHub with push rights, and you operate the demo server through `ssh hrm-vps`, as PLAN-36..68 did.

**Where things stand** when this prompt was written (2026-12-09):
- **`main` is `4668ae29`:** PLAN-68 merged through PR #71 at 2026-12-09T02:17:11Z (`4f4bf961`), and its evidence through PR #72 (2026-12-09T05:23Z).
  - **PLAN-68's merge note is the local branch `docs/plan-68-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan68-final-report.md` (§4, §6, §9, §11–§15).
- **What PLAN-68 left that this plan builds on:**
  - **the agency's source:** `TenantResolution.Resolve` decides it in one place. The gateway runs `TenantResolution:AcceptHeaderFrom=ServiceAccountsOnly` (a claim wins; a platform admin's agency comes from his session; a service account's from the header; nobody else's), and the fourteen services run `Services`. A counter `tenant_header_resolution_total{caller}` counts every agency taken from a header;
  - **the evidence rule:** a full, green run on `refs/heads/main` (manual without inputs, or nightly) is evidence of record; the run of record today is **48211888199**, on `4f4bf961`;
  - **the fixtures:** `scripts/acceptance-apply-fixture.ps1` applies an indexed, hashed fixture as the role that migrates that database on the stack — today the caller passes the stack's administrator; the acceptance scripts hold no SQL write;
  - **the server checks:** every check that writes carries `[VpsWrites]` with its tables and scope; `scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>` takes the picture before a deploy, and `-Compare` says what moved, declared or not;
  - **a defect it found and assigned here:** the file-reference outbox (`HttpFileReferenceClient`, base address from `HrGatewayConfigurationExtensions.RequireInternalBaseUrl`) calls File.Storage through the gateway with a service token the gateway's audience check refuses; the call becomes anonymous, and the outbox row stays `Pending`.
- **Dated, and not this plan's:** CI turns red on 2027-01-21 (118 items due on 2027-01-28) and stays red from 2027-01-24 (STR-002's group). The owner has both files. You renew nothing and move no date.
- **The sixteen cards** wait for the owner's signature, each pointing to run 48211888199. Never touch their lines.
- **The GHCR path is in force:** the 17 release images are built in GitHub Actions and pulled by tag; **nothing is built on the server** (`docs/OPS_VPS_SINGLE_HOST.md`, «صور الإصدارات على GHCR»).
- **The demo server runs PLAN-68's tag `83e986664713`** (previous `59015cd07ac0`): your rollback target, on GHCR.
  - **Its deploy:** 653 s (pull 263, up 221, bootstrap 95, reconcile 38, healthy 32); 21 containers; the smoke 51 of 51.
  - **Its last backup** is `/opt/hrm/backups/pre-plan68-20261208T195536Z`.
  - **Its database posture:** `hrm-bootstrap` already creates every role and migrates every database as `<svc>_migrator` there (PLAN-38), so every table is owned by its migrator. The applications connect as the administrator through the connection strings of `docker-compose.vps-demo.yml`; `docker-compose.production.yml` under it holds the `*_app` ones. The broker is already least-privilege (`mq_*` users).
  - **Its server checks: 116.** Six of them compare the picture with the state before the deploy and hold only right after it. In PLAN-68's second pass: 106 passed, three were blocked for data (no vacant funded position is left: checks that keep their requisitions use them up), and `AC-OPS-39e` passes alone (Keycloak at 1019 MiB of its 1 GiB). `AC_OPS_38…` is blocked from about 2026-12-21 with LVA-B's reason (PLAN-71).
  - **An outage to learn from:** AC-OPS-39f's recreate failed on a slow RabbitMQ and left the gateway created but not started, for 11 minutes. After any recreate, check that every container is running.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
  - **Keycloak admin work on the demo** runs in a one-off sibling container of Keycloak's image, on its network; nothing runs inside the Keycloak container.
- **PLAN-68 took about 21 h 30 min** (started 2026-12-08T07:52:55Z), about 3 h 20 min of it one stop the owner ended with «اكمل»:
  - PR runs took 62–71 min; `main`'s full run 117 min with two reruns the same day; the GHCR build 14 min; each pass of the server checks 2–3 h;
  - service images 27 min after an 18-minute download of the base images, 22 min when rebuilt; the migrator 20 min (its first try was lost to a 25-minute limit: run it detached); the stack ready in 909 s; the least-privilege stage about 9.5 min; Testcontainers 17 min 14 s; the local CI steps in a fresh clone 63 min;
  - results: unit 8007, architecture 447, integration 718, Testcontainers 370;
  - one known test race, unchanged since PLAN-63: `Sep063RehireRulesTests.A_rehire_enables_only_the_login_a_separation_disabled_with_the_default_role_only` reads a row before its consumer saved it. If it fails in a run of yours, fix its wait (on the row's state) and record it.
- **The owner's machine** (PLAN-53..68 progress files):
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
  - **the triggers** (`.github/workflows/ci.yml`): a pull request to `main`, a push to `main`, every night at 02:00 UTC, and `workflow_dispatch`;
  - a PR run has 19 checks. The required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`;
  - **the stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`. Each has two limits since PLAN-68 — the job's, and `stage_timeout` for the step «Run the stage» (QA-066's rule, about 1.5 times the longest stage; the job 25 minutes more for the shared images): `lab-main` 63/38, `lab-rest` 50/25, `prodlike` 105/80, `prodlike-identity` 64/39, `prodlike-cycle` 52/27, `prodlike-settlement` 45/20, `prodlike-v1` 55/30, `prodlike-final` 102/77, `prodlike-policy` 43/18, `leastpriv` 37/12, `meta` 95/70. Each job starts its own stack, and the acceptance project runs one class at a time, in an order that changes from run to run;
  - **the `leastpriv` stage** (`scripts/ci/acceptance-job.ps1`): writes `.env.leastpriv` from `.env.ci`, fills every role and broker password with `scripts/vps/init-secrets.ps1 -EnvFile .env.leastpriv -Example "" -ComposeFile …`, and starts the project `hrm-leastpriv` with the image `hr-migrate:local` as `hrm-bootstrap`. Its classes are `AcOps38FirstBootTests` and `AcTen48LeastPrivilegeTests`;
  - **the `meta` stage** runs on a pull request only when it changes what the stage reads (`metaRule.triggerPaths`), every night on `main`, and on every manual run;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it. The Testcontainers step's filter is `Category=Testcontainers&Category!=ObjectStorage`.
- **The code today** (read on `4668ae29`):
  - **The agency in the database session:**
    - `src/Shared/HRManagement.ServiceDefaults/NpgsqlTenantSessionInterceptor.cs`: a `DbConnectionInterceptor`; `SessionVariable` = `app.current_tenant`; on `ConnectionOpened` it sets the agency at session scope, and returns without doing anything when `ITenantContext.TenantId` is empty;
    - `TenantContext`: the claim, or the platform session, or `TenantIdFlow` (an async-local that jobs and consumers set);
    - `TenantRlsMigrationHelper`: the policy `tenant_isolation` with the same predicate in `USING` and `WITH CHECK` (`"TenantId"::text = NULLIF(current_setting('app.current_tenant', true), '')`), `ENABLE` and `FORCE`; an unset session matches nothing. Excluded from RLS by name: `Tenants`, `TenantAssignmentRules`, `TenantQuarantineEntries`, `SodRules`, `ConflictingRolePairs`, `AuditLogs`, `EntityAuditLogs`, and MassTransit's outbox tables. PLAN-48's permissive `SELECT` policy admits the rows of `NationalTenant.TableNames`.
  - **The bypasses** (`TenantFilterBypass.cs`): `IgnoreTenantFilterForSystem(SystemTenantBypassPurpose)`; `IgnoreTenantFilter` (a platform admin inside an entered agency); `IgnoreTenantFilterForPlatformReconciliation` (the quarantine's reconciliation, one call site). Each only calls `IgnoreQueryFilters()`. No other code calls `IgnoreQueryFilters()` directly.
    - `BackgroundQueueProcessing`: `CandidateNotificationDispatcher`, `CandidateRetentionService`, `CompetitionLifecycleService`, `CompetitionReserveService`, `FilePlatformService`, `FileReferenceOutboxDispatcher`, `HireCommencementWatcher`, `RecruitmentIntakeCloser`, `RecruitmentOfferExpirer`, `ReserveListService`;
    - `SeedInitialization`: `AcceptanceAuthSeeder`, `AcceptanceDataSeeder`, `AcceptanceFileStorageSeeder`, the acceptance patches (`AcceptanceCandidateExperiencePatch`, `AcceptanceCompetitionPatch`, `AcceptancePlanningPatch`, `AcceptanceRecruitmentReportsPatch`, `AcceptanceRecruitmentStatesPatch`, `AcceptanceTemporalPatch`), `BenefitPlanSeeder`, `CodePolicyUpgrades`, `HRCoreDataSeeder`, `NationalSeedOrchestrator`;
    - `PublicCareersPortal`: `CandidateOtpService`, `CandidatePortalService`, `CandidatePortalSession`, `CandidatePublicStatusService`, `CompetitionIntakeService`, `CompetitionResultsService`, `ExamAdmissionCardDocumentService`, `PublicCareersController`, `RecruitmentApplicationIntakeService`, `UnifiedIntakeService`;
    - `OrganizationMaintenance`: `OrgUnitPathService`, `OrgUnitIntegrationService`; `TenantProvisioning`: `AgencyProvisioningService`.
  - **Hosted services** (some use no bypass at all): `AssetApprovalStartRetryJob`, `CandidateNotificationJob`, `CandidateRetentionJob`, `FileGarbageCollectorJob`, `FileScanProcessorJob`, `GatewayAuditQueue`, `GatewayAuditRetentionService`, `GatewayUserNameRegistry`, `HireCommencementWatcher`, `IdentityLeaverReconciliationJob`, `LeaveScheduleReconcilerJob`, `PayProfileChangeActivationJob`, `RecruitmentIntakeCloseJob`, `RecruitmentOfferExpiryJob`, `RecruitmentReserveExpiryJob`, `WorkflowOutcomeReconciliationJob`, the SIEM detector, and `FileReferenceOutboxDispatcher` in the shared library.
  - **Database access outside the interceptor** (36 lines today): raw `NpgsqlConnection`s and `GetDbConnection()` in `CodeGeneratorService`, `CodeCounterReseeder`, `EmployeePiiKeyRingCanary`, `AdvisoryLeaderElection`, `AcceptanceSeedReceiptStore`, `DatabaseMigrationExtensions`, and the raw SQL calls.
  - **Messages:** `TenantIdConsumeFilter` sets `TenantIdFlow` from the header `X-Tenant-ID` when it parses, and says nothing when it is missing; `DbContextIntegrationMessageInbox` as described above; `IAgencyOnboarded` (`TenantId`, `AgencyId`, …) is published by `AgencyProvisioningService` and consumed by no service.
  - **The roles** (`deploy/bootstrap/`): `ensure-roles.sql` makes each `<svc>_app` and `<svc>_migrator` `NOSUPERUSER … NOBYPASSRLS`, grants the application DML on its own database only, and keeps it the owner of nothing; `ensure-backup-role.sql` makes `hrm_backup` (`pg_read_all_data`, `BYPASSRLS`); `bootstrap.sh` runs them, then the migrations as the migrators, then the `mq_*` users.
  - **The guard** (`ProductionConfigurationGuard`): `Deployment:DbPosture=least-privilege` refuses any database user but a `*_app` role; `demo` exists only with `Deployment:Mode=demo`; the same for `Deployment:MqPosture`. It is enforced where `Deployment__EnforceConfigGuard` is `true`.
  - **The stacks:**
    - `docker-compose.acceptance.yml` (`Seed__Profile: Acceptance`, the lab) and `docker-compose.acceptance-prodlike.yml` on top of it: administrator connections, migrations at start-up, no bootstrap;
    - `docker-compose.acceptance-leastpriv.yml`: the bootstrap, every `*_app` connection string and `mq_*` user, `Database__RunMigrationsAtStartup: "false"`, the guard enforced with both postures;
    - `docker-compose.vps-demo.yml`: demo mode, the banner, `Seed__Profile: Demo`, `Deployment__DbPosture: demo`, and an administrator connection string for each service; `deploy/vps/remote-deploy.sh` reads `HRM_DEPLOYMENT_MODE`, `HRM_DB_POSTURE` and `HRM_MQ_POSTURE` from the server's `.env`, and `docker-compose.posture-mq-admin.yml` is the broker's way back.
  - **The tests' own database access:** `AcceptanceMessagingHelper` runs `docker exec <postgres> psql -U hrm_ci` (the administrator, by name); fourteen `scripts/acceptance-*.ps1` files read with the administrator too.
  - **The personas** (`testdata/acceptance/personas.json`): `acc-central-a`, `acc-br1-mgr`, `acc-outsider-b`, `acc-negative-no-tenant`, `acc-platform-admin`.
- **Lessons for every plan:**
  - **A superuser, and a table's owner without `FORCE`, skip every policy.** Testcontainers connects as a superuser, so it cannot show a row-security defect: every integration test of this plan connects as a real `*_app` role that owns nothing, on a database the migrator migrated.
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43): lift `FORCE` per statement, and prove it as the migrator.
  - **A session setting made inside a transaction that rolls back is undone by PostgreSQL.** Whatever remembers «the agency last applied to this connection» forgets it on a rollback, on a savepoint's rollback and when the connection goes back to the pool.
  - **A pooled connection must never carry the last request's agency.** Npgsql resets a connection when it returns to the pool, but the proof is a test with a pool of one: a second request with another agency, and a third with none.
  - **A migration test that seeds through today's model breaks when a later plan adds a column** (PLAN-63): seed an older schema with SQL of that schema.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in the acceptance overlays.
  - **Personas:** a persona change needs `scripts/acceptance-reset.ps1` before the first start. This plan needs no new persona.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57);
    - **read a state only after the event that makes it,** and **read a counter again within a window**;
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`);
    - **every value in `db-checks` comes from a query,** no tautology, no SQL write in a scenario script, a write only through an indexed fixture (PLAN-65's and PLAN-68's guards).
  - **CI builds Release, where a nullable warning is an error:** run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** the bootstrap adds its time to every stack this plan moves; measure, set both limits, and look again after the PR's first runs.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation`;
    - a value whose name reads as sensitive that flows into a log, an audit text or a stored field fails `cs/cleartext-storage-of-sensitive-information`: name things by what they are, and never log a connection string;
    - a log line that writes a value built from the request or a message is `cs/log-forging`;
    - SQL built from text fails the injection rules: an agency id reaches `set_config` as a parameter, never inside the command text;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch,** in git mode: a literal that looks like a key fails the check even if a later commit removes it. Role passwords are generated at run time and never written to a tracked file; never rewrite history after a push.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline:** unroll the items before counting.
  - **A read-only subagent cannot write files:** it returns its findings, and you write them.
  - **The machine** (P-2): the disk; its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag.
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`).
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD.
  - **The commit scope carries the plan's number** (`ops069`): `scripts/plan-timing.ps1` finds a plan by it, and PLAN-65 and PLAN-68 are missing from its table because theirs did not.
  - **The server:**
    - **the GHCR path:** images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop;
    - **run the server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`,** with `VPS_TARGET_IP` set as the server-check runs do;
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated:** run the same deploy again at once;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan69/vps/`;
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token;
    - **when a plan changes what an older server check counts or who may act, that check is adapted, its meaning kept;**
    - **a new server check that writes declares it with `[VpsWrites]`;** this plan's own checks are read-only;
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce`.
  - **Before the push, and before any fix pushed to the release branch:** run the unit suite (its tests scan every source file) and the format check; compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack; run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. Keep each document's encoding, line endings and tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year: between 21:00 and 24:00 UTC its date is already tomorrow's.
  - «Agency» in this prompt is the code's tenant (`TenantId`); the national tenant is `NationalTenant.Id`.
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-69-ops-production-db-roles-enforced-rls.md` — the plan, **if it is there** (P-1). Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report. If it is absent, this prompt is the specification.
   - G-OPS-05, G-OPS-12 and G-OPS-02 in `docs/PRG_002_OPERATIONS_GAP_STUDY.md`.
2. **These reports:**
   - `reports/plan68-final-report.md` and its merge note;
   - `reports/plan38-final-report.md` (the roles, `hrm-bootstrap`, the postures, the `hrm-leastpriv` stack, D-38-1 and D-38-2) and `reports/plan48-final-report.md` (the national read under RLS, tenant least privilege, AC-13);
   - `reports/plan43-final-report.md` (forced row security and the migrator), `reports/plan42-final-report.md` (service callers and internal routes), `reports/plan40-final-report.md` (messaging and the consume side), `reports/plan41-final-report.md` and `reports/plan66-final-report.md` (the Acceptance job and its stages).
3. **These documents:**
   - `docs/OPS_VPS_SINGLE_HOST.md` (the postures, the bootstrap, the GHCR path, the disk, what the server checks leave);
   - `scripts/sql/ten002c-harden-tenant-rls.sql`, `scripts/sql/ten048-national-shared-read.sql`, `deploy/bootstrap/` (every file);
   - `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`, `tests/acceptance/fixtures/README.md`;
   - the rows D-OPS-3, D-OPS-4, D-38-1, D-38-2, D-QA-20, D-68-2 and D-69-1..4 (if present) of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, FIX-WF46J's or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-68-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-68: the merges of PR #71 and PR #72 are in `git log origin/main --merges --oneline -6`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, `.env.leastpriv`, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included;
   - **the wave-2A package, if the owner unpacked it without committing:** the plan files `docs/acceptance-plans/PLAN-68-…` to `PLAN-83-…`, `docs/gap-study-verification/WAVE2A_REVIEW.md`, and edits to `docs/PROGRAM_COMPLETION_ROADMAP.md` and `docs/OWNER_DECISIONS_REGISTER.md` (P-1).

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only readings at the start of P8, and go on with the local phases.
5. **`gh auth status`** shows an account with push rights to `omardefdev/HRManagement` and the `repo` and `workflow` scopes (P8 starts `deploy.yml`).

## Decisions — already taken (no owner questions)

The plan's defaults stand (its table «قرارات مطلوبة قبل التنفيذ»): the owner runs this prompt with them. If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-OPS-4, RLS in the pilot:** enforced on every stack and on the demo server once this plan succeeds. Switching it off for an agency takes a signed decision of the owner; you never take it.
- **D-69-1, the path of system work:** no application role and no new role holds `BYPASSRLS` (TEN-002C's rule stays). Each service keeps the agencies it knows in a global table, and its jobs loop over them. **The alternative** — a narrow `SECURITY DEFINER` function owned by a `NOLOGIN` role, returning only `(Id, TenantId)` of due queue items — is used only for a case that cannot loop, and only with the owner's recorded approval: a Stop condition.
- **D-69-2, the public read of `/careers`:** an explicit permissive `SELECT` policy for published rows only (the published posting and competition, and what is shown of them), as PLAN-48 did for the national rows. Everything about a candidate's application is read and written inside the portal session's agency.
- **D-69-3, a message without an agency header for a consumer bound to an agency:** it goes to `_error` with a named reason. The consumers whose messages have no agency are an explicit list in the code.
- **D-69-4, the demo server's move to `least-privilege`:** after the acceptance is green with the `*_app` roles in CI, after a verified backup, and after the read-only readiness check. A row with an unknown or empty agency: stop and report, with no data fix without a decision.
- **TEN-002C:** every tenant table is `ENABLE` + `FORCE` with `USING` and `WITH CHECK`; no `*_app` role holds `BYPASSRLS`.
- **D-38-1 and D-38-2:** the postures. The broker is least-privilege already; the database posture is what this plan moves.
- **D-68-2:** the agency never comes from a client's header at the gateway.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`. This plan commits none (P-16).

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-69-ops-db-roles-rls` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits, in this order:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-68-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #71, PR #72, their runs, their merge commits), and say so;<br>&nbsp;&nbsp;– **the plan file, wherever it is:** on `origin/main` → nothing to do; on a branch (local or remote, or an open PR's head) → merge that branch into yours (documents only; never merge or close the owner's PR itself); uncommitted in the tree → commit exactly the package's files (Preconditions 3) as `docs(wave2a): the wave-2A plans, their review, the roadmap and the decisions register`; **nowhere → go on: this prompt is the specification,** as in PLAN-68, and the final report says so in its first lines. Do not write `BLOCKED:` for it;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first;<br>&nbsp;&nbsp;– then delete `docs/plan-68-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Every commit's scope is `ops069`** (Lessons).<br>• **Never commit another task's prompt or progress file.**<br>• **One plan at a time:** no locks and no second clone (the fresh clone of the local CI steps is a tool, removed after use). |
| P-2 | **The machine (Linux): awake, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan69 --why="PLAN-69" sleep infinity`, detached. Record its PID in `artifacts/plan69/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache (by id). Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build and every stack start. Build an image only with at least 12 GB free; below that, prune this repository's build cache and remove this plan's unused images first. If 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it; read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; no unit or solution build while a stack is up.<br>• **The images:** one service at a time from the local base images (check that they are there before the first build: PLAN-68 lost 18 minutes downloading them), and **the migrator image** through `docker compose build`, detached. This plan changes `HRManagement.ServiceDefaults`, which every service carries, more than once. **Plan for three full builds, and no more:** after P1 (for the trial run), after P5 (every conversion in), and after the review's fixes. Between them, prove each change with the unit tests and with the integration tests on PostgreSQL as a real `*_app` role, and rebuild only the image a fix reaches. Never commit a helper.<br>• **After an image build,** check that every service image and the migrator were rebuilt from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The role passwords of a local stack** are generated into a git-ignored env file by `scripts/vps/init-secrets.ps1`, names printed, values never.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why. |
| P-3 | **The baseline (plan 0.2–0.5, and what this prompt adds),** into `reports/plan69-baseline.md` and `reports/plan69-bypass-inventory.md`.<br>• **0.2:** the build, and the plan's filters (`CrossTenantRls\|Ten048\|TenantFilterBypass\|NpgsqlTenantSession\|IntegrationMessageInbox`).<br>• **0.3, the bypass inventory:** every call of `IgnoreTenantFilterForSystem`, `IgnoreTenantFilter` and `IgnoreTenantFilterForPlatformReconciliation` outside the tests: the place, its purpose, the tables it reads or writes, and its target (a loop over agencies, the seeding scope, the portal session's agency, the public scope, or the national extension).<br>• **Every piece of system work, bypass or not:** each hosted service, each MassTransit consumer and saga (its state table, and whether that table is under RLS), each start-up task and seeder, each database access outside EF's interceptor — with the agency it runs in today. One read-only subagent may take the jobs and another the consumers.<br>• **The tables:** for each database, the tables with a `TenantId` column, those under `FORCE`, those excluded by name and why, and each table's owner.<br>• **Where a service learns which agencies exist** today (HR.Core's `Tenants`, and what each other service has).<br>• **How the other service-to-service clients reach their targets** (`AddServiceAuthenticatedClient`: through the gateway with which audience, or directly), for P-8's delivery fix.<br>• **0.4, the trial run under RLS** — after P1's change and its image build, so the counter names the tables: the production-like stack with the bootstrap, the `*_app` connections and `mq_*` users of the least-privilege file, and `Seed__Profile=Acceptance`; then the groups `journey`, `main`, `isolated`, `identity`, `compensation` and `v1`, and the lab stack's `main` group the same way. Record every failure with its cause, every table the counter names, and every seeder that stops. **That list is the work list of P2–P5**; each line ends with the phase that closes it.<br>• **0.5, the demo's readiness, read-only** (`scripts/ops069-rls-readiness.ps1`, P-14): its numbers in the baseline. Also from the server, names only: the keys of `/opt/hrm/shared/.env` that end in `_APP_PASSWORD` and the value of `HRM_DB_POSTURE` (a word, not a secret), and the roles of `pg_roles` with their attributes.<br>• **The last nightly run on `main`** (`gh run list --workflow ci.yml --event schedule --limit 3`): its state is what your PR starts from. |
| P-4 | **The agency on every command, and the fail-closed counter (§1).**<br>• **`NpgsqlTenantSessionInterceptor` becomes a connection and a command interceptor.** Before each command it compares the ambient agency with the one last applied to that connection, and applies it again only when they differ — no extra round trip otherwise. With no agency it **clears** the setting (`set_config('app.current_tenant', '', false)`), so an earlier agency never stays. The agency id is a command parameter, never part of the SQL text.<br>• **What it remembers per connection is forgotten** when the connection opens or closes, when a transaction or a savepoint rolls back, and when the connection is reset (Lessons).<br>• **Access outside the interceptor** (the raw connections and `GetDbConnection()` uses of P-3) applies the same rule through one shared helper, or is shown to touch no tenant table.<br>• **Two kinds of «no agency»:**<br>&nbsp;&nbsp;– **on purpose:** a declared public scope (a small disposable set through the same async-local that carries the agency), used only by `/careers`' public reads (P-7) and by reads of the national shared tables that have no caller agency. It sets no agency and is not counted;<br>&nbsp;&nbsp;– **by accident:** a command on a tenant table with neither an agency nor the public scope. It returns nothing (the policy), and the counter `db_command_without_tenant_total{service,table}` counts it; the table comes from the model's tenant tables found in the command text, checked only on this path.<br>• **`Database:Rls:ThrowOnMissingTenant`:** `true` on both acceptance stacks and the E2E stack, so an accident fails its request or its job there and names the table; `false` in Production and on the demo, where it is counted and logged once per table and minute.<br>• **Integration tests on PostgreSQL as a real `*_app` role** (`Ops069TenantPerCommandPostgresTests`): one context writes for two agencies in turn inside `TenantIdFlow` → each row under its agency, no refusal; a context without an agency → zero rows; a pool of one: agency A, then agency B, then none → nothing of the earlier one; a rolled-back transaction, then a command → the right agency; the public scope → only what a permissive policy admits. |
| P-5 | **System work, agency by agency (§2, D-69-1).**<br>• **`KnownTenant`** (`HRManagement.ServiceDefaults/Tenancy/`): a global table without RLS in each service that has system work, holding the agency's id and its state — migration `OPS069_KnownTenants`, classified with the global entities (`TenantEntityClassification`). HR.Core needs no copy if its `Tenants` table already serves; say which.<br>• **How it is filled:** the national tenant at start-up; a shared consumer of `IAgencyOnboarded`; a reconciliation with HR.Core at start-up and once a day, through a service-only route that lists the agencies' ids and states (named policy, internal route, PLAN-42's rules); and a seeder that creates an agency registers it at once. A service that cannot reach HR.Core at start-up works on what it knows and retries.<br>• **`TenantScope.RunForEachAsync`** (`Tenancy/TenantScope.cs`): loops over the known active agencies; for each, sets `TenantIdFlow`, opens a new dependency-injection scope, runs the work, and records what was processed and what failed, by agency. One agency's failure does not stop the others, and is logged with its agency. A leader lock, where a job has one, is taken once around the loop.<br>• **Every job converted:** each `BackgroundQueueProcessing` site, and each hosted service of P-3 that touches a tenant table, runs inside the loop, and its bypass call is removed. A job whose work is global (the gateway's audit queue and retention, a key ring) is listed as global with its tables, and is shown to touch no tenant table without an agency.<br>• **`OrganizationMaintenance`:** the maintenance loops over the agencies. **`TenantProvisioning`:** `AgencyProvisioningService` works inside the new agency as soon as its id exists; what it reads before that is global.<br>• **The platform paths:** `IgnoreTenantFilter` (an admin inside an entered agency) sees that agency's rows under RLS — check it; `IgnoreTenantFilterForPlatformReconciliation` reads quarantine entries, which are excluded from RLS, and must find AC-08's orphan as before. If the orphan itself is in a table under RLS, the reconciliation works inside the quarantine agency the entry names; record what you found.<br>• **The gateway's audit rows** of requests without an agency (anonymous, a platform admin outside a session): find what the policy does to them as `gateway_audit_app` today, and make sure none is lost — with a test that counts them.<br>• **A case that cannot loop** (a queue whose items cannot be found without reading across agencies, and whose agencies cannot be known): `BLOCKED:` with the case and D-69-1's alternative. Never a `SECURITY DEFINER` function, a `BYPASSRLS` role or an owner connection on your own decision. |
| P-6 | **The seeds under RLS (§2).**<br>• **Every `SeedInitialization` site** writes each agency inside its own scope, and the national seeds inside the national tenant; the bypass calls are removed. `NationalSeedOrchestrator`, `HRCoreDataSeeder`, `BenefitPlanSeeder`, `CodePolicyUpgrades`, the three acceptance seeders and the six acceptance patches among them; the demo profile's seeds too (the demo re-runs them at every start).<br>• **`AcceptanceSeedReceiptStore`** and any seed bookkeeping: under an agency, or in a table that is global by classification — never with the empty agency.<br>• **A seed is idempotent under RLS:** a second start writes nothing and fails nothing. The existence checks read inside the same scope they write in.<br>• **From empty volumes, as `*_app`:** the acceptance seed for three agencies gives the counts `scripts/acceptance-verify.ps1` expects, agency by agency (AC-OPS-69g). |
| P-7 | **`/careers` under RLS (§3, D-69-2).**<br>• **The public policy** (migration `OPS069_PublicCareersRead` in HR.Core, through `TenantRlsMigrationHelper`, and the same SQL where the bootstrap applies policies): `PERMISSIVE FOR SELECT` on the posting's and the competition's tables — and on each table a public page shows of them (the competition's lines, the published results) — admitting only rows that are published to the public by their status and dates. No write passes through it: `tenant_isolation` stays the only policy for `INSERT`, `UPDATE` and `DELETE`.<br>&nbsp;&nbsp;– The predicate is the product's own definition of «published to the public», read from the code that lists postings today; where the two could drift, one test compares them.<br>&nbsp;&nbsp;– A child table's policy admits a row only when its parent is admitted.<br>• **The portal:** the public listing and details run in the public scope (P-4). Everything about a candidate — the one-time code, the application, the status page, the admission card, the results he may see — runs inside the agency of the portal's session (`CandidatePortalSession`), set through `TenantIdFlow` from the posting he applies to. The 38 `PublicCareersPortal` calls go, and the purpose leaves the enum.<br>• **Integration tests as `hr_core_app`** (`Ops069PublicCareersPolicyTests`): no agency, public scope → the published posting of agency A and of agency B, and nothing else; an unpublished or closed one → not seen; an application, a candidate, an exam record → never seen in the public scope; a write in the public scope → refused. |
| P-8 | **Messages and receipts (§4, D-69-3), and the file-reference delivery.**<br>• **`TenantIdConsumeFilter`:** a consumer bound to an agency that receives a message without the header throws with the reason `missing-tenant-header`; the message goes to `_error`, and a counter counts it. Consumers of national or platform messages are an explicit list in the code, and run inside the national tenant on purpose. A unit test for each side, and an architecture test: every consumer is in exactly one of the two lists.<br>• **The inbox** (`DbContextIntegrationMessageInbox`): a receipt is written with the message's agency, never with the empty one; the `catch` that treats any `DbUpdateException` as a duplicate tells a unique violation from a refused row, and a refused row is an error. `HasProcessedAsync` reads inside the agency. Integration test as a real `*_app` role (`Ops069InboxReceiptTests`): a message with an agency → one receipt under it, the second delivery skipped; without one → the consumer fails by name, no receipt.<br>• **The publisher's guard:** an architecture test that every publication of an agency-bound event goes through a path that sets the header (the outbox carries it from the context); a job inside `RunForEachAsync` publishes with its agency.<br>• **`FileReferenceOutboxDispatcher`:** it loops over the agencies (P-5) and **delivers**. PLAN-68 found its client refused at the gateway. Make it reach File.Storage the way the service clients that work today do (P-3) — the same route and the same audience, with the agency in the header as a service account. Do not widen the gateway's audience check, and do not open File.Storage's route to anyone but a service account. Proof: the outbox row leaves `Pending` on the stack, for two agencies (AC-OPS-69e). |
| P-9 | **The stacks and CI on the production roles (§5).**<br>• **Both acceptance stacks** (`docker-compose.acceptance.yml` for the lab, `docker-compose.acceptance-prodlike.yml`): `hrm-bootstrap` before every application; each application on its `*_app` role and its `mq_*` user; `Database__RunMigrationsAtStartup: "false"`; `Deployment__DbPosture` and `Deployment__MqPosture` `least-privilege`; `Seed__Profile: Acceptance` kept. The overlays (`s2s42`, `wf46`, `pol49`, `sep062-*`) keep working on top. The connection strings and passwords live in one place the three files share, not in three copies.<br>• **The start-up guard** is enforced on the production-like stack if that needs only keys the lab can generate; otherwise the guard's refusal is proved on the least-privilege stack, as today, and the report says so.<br>• **The `hrm-leastpriv` stack stays** as the proof of a first boot from empty volumes with `Seed__Profile: None` (AC-OPS-38, AC-TEN-48); its file shrinks to what differs.<br>• **The E2E stack** (`docker-compose.ci-e2e.yml`) moves the same way if it is built from the same base files; if that would change the E2E suite's design, it is recorded for QA-H and the reason given.<br>• **CI:** the role and broker passwords are generated in each stage job, as the `leastpriv` stage does (`init-secrets.ps1`), never committed; `.env.ci` keeps the administrator for `hrm-bootstrap` only. `scripts/acceptance-up.ps1` does the same locally. Both limits of every stage that gained the bootstrap are measured again (QA-066's rule).<br>• **The tests' and scripts' own database access:**<br>&nbsp;&nbsp;– reads go through a role that cannot write: `AcceptanceMessagingHelper` and the reading `scripts/acceptance-*.ps1` connect as `hrm_backup` (read-only on every database, and it reads across agencies), its password from the stack's env file. If P0 finds a reason that role is wrong for it, a reader role made only by the acceptance overlay, with the same rights and no more;<br>&nbsp;&nbsp;– `scripts/acceptance-verify.ps1` keeps its temporary tables if that role may create them; otherwise it counts without them;<br>&nbsp;&nbsp;– `scripts/acceptance-apply-fixture.ps1` applies a fixture as that database's `<svc>_migrator`, lifting `FORCE` per statement where the fixture's row needs it (Lessons);<br>&nbsp;&nbsp;– nothing in a test or a script connects as the administrator; an architecture test reads for the administrator's name and for `POSTGRES_USER` in the acceptance project and the acceptance scripts.<br>• **`ac-ownership.json`:** AC-20 `provesClaim: true` on the production-like stack, its reason rewritten to what it now proves; the AC-OPS-69 rows.<br>• **The developer stack** (`docker-compose.services.yml` alone) is not moved here: record it. |
| P-10 | **The guards.**<br>• **`Ops069SystemBypassArchitectureTests`** (unit project): `IgnoreTenantFilterForSystem` is called only inside `NationalScopeQueryExtensions`; `SystemTenantBypassPurpose` keeps `NationalSharedRead` and loses every purpose this plan emptied (an unused purpose is removed, not kept for later); `IgnoreQueryFilters()` is called only inside `TenantFilterBypass`; the two platform helpers are called only at their named sites. A planted call fails by file and line.<br>• **Every hosted service that touches a tenant table** runs inside `TenantScope.RunForEachAsync` or is in the named list of global jobs: an architecture test over the hosted services.<br>• **The roles** (`ten002c-harden-tenant-rls.sql`, run in CI on the new stacks): no `*_app` role with `BYPASSRLS`; and a new check that no role but `hrm_backup` holds it, that no application role owns a table, and that no function in an application database is `SECURITY DEFINER` unless it is in a named list — empty today.<br>• **Every tenant table is under `FORCE` with both clauses,** and every permissive policy is one of the named ones (the national read, the public careers read): a test that reads `pg_policies` on the migrated databases.<br>• **Each guard has its own negative test.** |
| P-11 | **AC-OPS-69a..h** (the plan's scenarios), and where each is proved. The class is `AcOps69ProductionRolesRlsTests` (`[RequiredAcceptance]`, `[Trait("Plan","69")]`), in `prodLike[]` as `required: true`, in the group whose stack it needs, its time added to that stage job's limits; its evidence folder is `AC-OPS-69`.<br>• **a:** the required acceptance job — AC-01..05 in it — passes with the applications on their roles: `pg_stat_activity` on the stack shows application connections of `*_app` roles only (and the named others: Keycloak's, the reader's). **Negative:** a service restarted with the administrator's connection string under `least-privilege` → it does not start, and names the key (on the stack where the guard is enforced, P-9).<br>• **b:** a document uploaded in agency A and one in agency B → the scan job scans both, each inside its agency, and both download.<br>• **c:** `/careers` shows agency A's published posting, and an application is saved under agency A. **Negative:** an unpublished posting, and agency B's candidate application, are seen by no visitor.<br>• **d:** a query as `hr_core_app` with agency A → agency A's rows and the national ones only. **Negative:** the same role with no `app.current_tenant` → zero rows; and, in an integration test as `hr_core_app`, the list query `acc-central-a`'s page runs, with EF's filter removed and agency A set → no row of agency B. No switch that turns EF's filter off is added to the product.<br>• **e:** the offer-expiry job and the file-reference dispatcher process two agencies; the job's record names each agency, and the outbox rows leave `Pending`. **Negative:** a job that runs outside the loop, in a test → the counter rises and the test fails.<br>• **f:** an event with an agency → a receipt under that agency. **Negative:** an agency-bound event without the header → `_error` with `missing-tenant-header`.<br>• **g:** the acceptance seed for three agencies from empty volumes, as `*_app` → the counts of `acceptance-verify.ps1`, agency by agency. (Proved by every stage's stack start, and asserted once in the class by queries.)<br>• **h:** the demo in `least-privilege`: every server check, and the picture identical. **Negative:** the readiness script against a lab database with one planted row of an unknown agency (planted by an indexed fixture) → it stops, naming the table and the count. |
| P-12 | **Local testing** (the owner's rule of 2026-11-06: what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `Ops069\|TenantScope\|TenantIdConsumeFilter\|NpgsqlTenantSession\|TenantFilterBypass\|ProductionConfigurationGuard\|CiStepsParity\|AcceptanceCiScope` on the unit project; `Ops069\|CrossTenantRls\|Ten048\|IntegrationMessageInbox` on the integration project with `RUN_TESTCONTAINERS=true`; the architecture project.<br>• **The trial run** (P-3's 0.4), after the first image build.<br>• **After the second image build, fresh stacks, `RUN_ACCEPTANCE=true` and `ACCEPTANCE_REQUIRE_ALL=true`:**<br>&nbsp;&nbsp;– **production-like:** `journey` first, then `main`, each class of `isolated` alone, `identity`, `compensation`, `v1` (twice on its stack, as its stage does), the `s2s42` group with its overlays, and `AcOps69ProductionRolesRlsTests`;<br>&nbsp;&nbsp;– **the cycle, settlement and policy stacks,** each fresh: `AcPay59FullCycleTests`, `AcSep64FinalSettlementTests`, `AcPol49EnforceOverlayTests` — payroll runs for an agency inside that agency, and nothing in the months registry moves;<br>&nbsp;&nbsp;– **the lab stack:** its `main` group and the rest;<br>&nbsp;&nbsp;– **the least-privilege stack:** its two classes.<br>&nbsp;&nbsp;A class that fails is fixed and rerun alone; a group is rerun whole only when a shared change reached it.<br>• **On every stack, at its end:** the counter `db_command_without_tenant_total` has no sample in any service; `pg_stat_activity`'s application users are roles only; the seeded counts of `scripts/acceptance-verify.ps1` (`DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86, and the others it prints) are as before.<br>• **E2E:** in CI only. Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-13 | **What this plan changes for older tests and checks** (each adapted with its meaning kept).<br>• **Tests that reached the database as the administrator** read through the reader role; a test that wrote by SQL already goes through a fixture.<br>• **Tests that seeded or acted with a bypass** (unit and integration tests that call `IgnoreTenantFilterForSystem` to arrange data) arrange inside an agency scope instead.<br>• **Integration tests that passed only because Testcontainers is a superuser:** every test whose name claims tenant isolation (`CrossTenantRls`, `Ten048`, the RLS ones) runs as a real `*_app` role. A test that now fails has found a defect: fix the product, never the assertion.<br>• **AC-OPS-38 and AC-TEN-48** keep their stack and their meaning; **AC-20** gains the claim on the production-like stack; **AC-13**'s national scope and **AC-08**'s quarantine are checked under RLS on the main stack for the first time.<br>• **`AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests, `Pay059PayrollMonthsRegistryTests`:** follow the stacks' new shape and limits.<br>• **The server checks** that read the database through SSH as the administrator keep doing so (they are the operator's reads); a check that asserts «the applications connect as the administrator», if one exists, turns into its opposite. |
| P-14 | **The demo server's readiness, and its facts.**<br>• **`scripts/ops069-rls-readiness.ps1`** (`-Target hrm-vps` over SSH, or a local stack; read-only; ASCII; no value of the server's `.env` printed):<br>&nbsp;&nbsp;– for every table with a `TenantId` column, in every application database: rows per agency, rows with an empty agency, rows whose agency is not in the registry of agencies;<br>&nbsp;&nbsp;– tables with `TenantId` and no policy, without `FORCE`, or without `WITH CHECK`, apart from the named excluded ones;<br>&nbsp;&nbsp;– roles with `BYPASSRLS` or `SUPERUSER` apart from the administrator and `hrm_backup`; application roles that own a table; `SECURITY DEFINER` functions;<br>&nbsp;&nbsp;– each `*_app` role exists and can connect to its own database only (from `pg_roles`, `pg_database` and the grants; no password is read).<br>• **Its verdict:** any row with an empty or unknown agency in a business table, any unprotected table, any wrong role → **not ready**, with the table and the count. **The named technical exception:** receipts the inbox wrote with the empty agency before this plan (P-8) — counted and reported, never a stop, never changed. Another technical table joins that list only with its reason in the script and in the report, and only if no feature reads its rows back by agency.<br>• **The demo runs Production in demo mode** (`Deployment__Mode=demo`). Its data sit under the pilot's agency id of D-OPS-3; P0 reads which agencies it holds, and whether that id is also the national tenant's (D-TEN-1) — if it is, the loops there run once, and the two-agency proofs are the acceptance stacks'. **This release changes there:** a migration per service (`OPS069_KnownTenants`), HR.Core's policy migration, the jobs' loops, and — in the second step — the connections.<br>• **The picture** (`scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>`) is taken before the first step, read again after each step, and compared (`-Compare`): nothing moves outside the declared scopes of the checks that write.<br>• **This plan's server checks** (`AcOps69VpsChecks.cs`, read-only, no `[VpsWrites]` needed): the applications' connections are `*_app` roles (`pg_stat_activity`); `HRM_DB_POSTURE` is `least-privilege` and each service's guard accepted it; the readiness script says ready; `/careers` lists the published postings; a signed-in demo user's key lists show his agency's rows (the counts of the picture); the missing-agency counter has no sample since the switch; the scan queue holds no file older than a cycle in `PendingScan`. |
| P-15 | **The demo server: two steps, and the way back** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** the release branch is pushed (P7), and the running tag is on `origin/main` (`git branch -r --contains 83e986664713`).<br>• **Backup first:** `pg_dumpall` under `/opt/hrm/backups/pre-plan69-<utc>/` (700/600), verified as before (every `CREATE DATABASE` statement, `SHA256SUMS`). **The disk:** at least 15 GB free before the pull; below that, remove unused images of release tags older than the running one — never the running tag's, never Seq's volume.<br>• **The files:** `deploy/vps/remote-deploy.sh` accepts `HRM_DB_POSTURE=least-privilege` in demo mode. `docker-compose.vps-demo.yml` keeps the demo mode, the banner and the seed profile, and loses its connection strings; the administrator connections move to a posture file (`docker-compose.posture-db-demo.yml`, added only when `HRM_DB_POSTURE=demo`), as the broker's way back is built. `scripts/vps/lint-compose.ps1` covers both postures.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-69 -f action=build`, find its run, and wait in short polls (about 14 minutes). 17 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed.<br>• **Step 1 — the release, posture unchanged** (`HRM_DB_POSTURE` stays `demo`): `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile`. Then every container running, the readiness of the services, the smoke, the picture. This step may run beside the PR's checks.<br>• **Step 2 — the switch, only after** the PR's `Acceptance` check is green on the head you deployed, the readiness script says ready, and step 1 is healthy: set `HRM_DB_POSTURE=least-privilege` in `/opt/hrm/shared/.env` (one word; record the line before and after, never another line), and deploy the same tag again. Then: every container running, `pg_stat_activity`, the smoke, the picture.<br>• **Step 3 — the way back, tried once:** set the word back to `demo`, deploy the same tag, smoke. Then forward again (step 2). Record each step's downtime.<br>• **Then** every server check (P8).<br>• **If the readiness script says not ready** for a business row: do step 1 only. The switch waits for the owner's decision, AC-OPS-69h is recorded as blocked by D-69-4 with the tables and counts, and the plan goes on to its merge; the final reply puts it first.<br>• **The rollback of the release:** the word back to `demo` first (the earlier release refuses the new value), then `scripts/vps/deploy.ps1 -Rollback` brings back `83e986664713` from GHCR. The new tables and the policy stay, unused by the older images. Record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: go back one step (the posture, then the release), prove the demo works, and record the downtime. |
| P-16 | **The evidence.**<br>• **Nothing under `acceptance-evidence/` is committed by this plan,** and the sixteen cards' lines are not touched.<br>• **AC-OPS-69's evidence of record** is the folder `AC-OPS-69` in the artifact of the PR's last green run, and then of `main`'s first full green run after the merge (the nightly one, or a manual one if you start it): name both runs in the final report.<br>• **After the merge** `scripts/acceptance-baseline-validate.ps1 -Committed` says the committed summary is older than the code. That is expected until the next refresh; record it, and record for PLAN-83 that replacing the committed evidence changes the run a signed card cites.<br>• **The cards of this plan's area** (TEN-002, TEN-002C, SEC-004, FILE-001 and the others the plan names) keep their status; the report lists, for each, the run that now holds its live evidence.<br>• **The «الحالة» lines** of G-OPS-05, the RLS part of G-OPS-12 and G-OPS-02 in `docs/PRG_002_OPERATIONS_GAP_STUDY.md` say what is done and name the run. |
| P-17 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>2. Only when every check is green: `gh pr merge <n> --merge`. The demo's switch (P-15's step 2) does not hold the merge back, and the merge does not wait for it once the checks are green; both are finished in this session.<br>3. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it. If the fix changes an image the demo runs, build and deploy that head before the switch.<br>4. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>**Never** push to `main` directly, force-push, or commit evidence. |
| P-18 | **No regression of PLAN-25, PLAN-36..68, FIX-CAREERS-REF and DEMO-PAY.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs — now on the production roles;<br>• **the payroll:** every existing payroll result, unit for unit (AC-21's determinism among them);<br>• **PLAN-68's rules:** the header's source (`TenantIdMiddlewareResolutionTests`), the redaction, the evidence rule, the SQL guard and the fixtures' index, `VpsCheckWriteDeclarationArchitectureTests`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `ScriptInvocationArchitectureTests`, `AcceptanceSkipPatternArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`, `V1DocTruthValidatorTests`;<br>• **the scripts:** the validate scripts of PLAN-50..64 and `ux067`, `syr001`, `syr003`, `pol049`; `scripts/vps/lint-compose.ps1` (both chains, both postures); `scripts/int037-wiring-check.ps1`; `scripts/v1-doc-truth-validate.ps1`; the dated-obligations check as PLAN-68 left it. |

## Scope boundaries

**Out of scope** (from the plan):
- **Backups by a role that fits RLS, and the restore drill:** PLAN-70. `hrm_backup` is not changed here.
- **Real multi-agency data on the server, and seeds per agency there:** after G2 (D-OPS-3).
- **The other meanings of a bypass in IAM** (separation of duties, personal data), and the tables excluded from RLS by name (`AuditLogs`, `EntityAuditLogs` and the others): IAM-F, wave 2B. List what you saw for it.
- **Query performance under RLS on the target server:** OPS-I, wave 3. Record each loop's time per agency.
- **The developer stack's posture.**
- **The dated obligations, the signatures, the cards' closure.**

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- `.env.leastpriv` or any other generated env file; a role's or a broker user's password, in any file;
- another task's prompt or progress file, or a helper of the local image builds;
- test-rewritten `testdata/*/out/*.json`, or **anything under `acceptance-evidence/`**;
- a screenshot or any other image;
- any secret, token or connection string with a password (templates keep their placeholders), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, FIX-WF46J's PR, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- **give any role `BYPASSRLS` or `SUPERUSER`, make an application role own a table, add a `SECURITY DEFINER` function, or connect an application as an owner or the administrator — to make anything work;**
- **weaken a policy:** drop `FORCE`, drop `WITH CHECK`, add a permissive policy beyond P-7's named one, widen its predicate past «published to the public», or add a table to the excluded list;
- **switch RLS off** for a table, a database, an agency or a stack; set `row_security` off for an application;
- keep a bypass call «for now», or replace one with another way around the policy (a raw connection, a view owned by the migrator, a second connection string);
- let the public scope read anything about a candidate, or write anything;
- record a receipt with the empty agency, or swallow a refused row as a duplicate;
- take an agency from a client's header, or widen the gateway's audience check;
- fix, move or delete a row on the demo to make the readiness check pass; change any line of the server's `.env` but the one posture word; print a value of it;
- write a signature, mark a card «Done», touch the sixteen cards' lines, or commit evidence;
- renew an exception or move a date;
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it; turn `ThrowOnMissingTenant` off on a test stack;
- hide a product defect: a failing claim stays `Fail` with its owner;
- write SQL in a scenario script, or a fixture the index does not list;
- add a CodeQL baseline entry, a gitleaks entry, a row to any ceiling list or allowlist, or shrink a ratchet;
- on the demo: add a realm user, write a Keycloak user, run anything inside the Keycloak container, or write outside a check's declared scope;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers or volumes;
- print a password or a token, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, or delete a CI step;
- leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4). The plan file's absence is not one.
- **A piece of system work cannot run agency by agency** (P-5): name the case, what it reads, and D-69-1's alternative for the owner's decision.
- **Closing a failure of the trial run would need a weaker policy, a bypass or an owner connection:** name the feature and the options.
- **An existing payroll result would change.**
- **A required class of an earlier plan turns red** under the production roles for a reason this plan cannot fix without changing that plan's design (its owner named). A class that was green only because the administrator skipped the policy is this plan's to fix.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-15).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server step fails,** and neither the way back nor the rollback nor the restore brings the demo back.

Not a stop: the demo's readiness check finding business rows with an empty or unknown agency. The switch then waits for the owner, and the plan finishes without it (P-15).

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process (P-2). Check the Preconditions.
2. `git switch -c feature/plan-69-ops-db-roles-rls origin/main`. Bring in PLAN-68's merge note, the plan file if it is anywhere, and this prompt file (P-1).
3. **The baseline by reading** (P-3): the two inventories, the tables, the agencies' registry, the service clients' routes, the nightly run. Two read-only subagents may take the jobs and the consumers.
4. **`scripts/ops069-rls-readiness.ps1`** (P-14), with a unit test of its verdict on recorded inputs, and its read-only run on the demo.
5. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(ops069): baseline — every tenant-filter bypass and every piece of system work with the agency it runs in, the tables under row-level security, the demo's readiness read-only`.

## P1 — The agency on every command, then the trial run (§1; P-4, P-3)

1. **The interceptor, the public scope, the counter, `ThrowOnMissingTenant`, the shared helper for access outside EF.**
2. **Tests:** the unit filter; `Ops069TenantPerCommandPostgresTests` as a real `*_app` role.
3. **The first image build** (P-2), then **the trial run** (P-3's 0.4) with `ThrowOnMissingTenant` off, so it runs to its end and the counter lists everything. Its failures and tables into the baseline as the work list, each with its phase.

Commit: `feat(ops069): the agency is applied on every database command and cleared when there is none — a command on a tenant table without an agency returns nothing and is counted by table; the trial run under row-level security and its work list`.

## P2 — System work, agency by agency (§2; P-5)

- **`KnownTenant` and how it is filled, `TenantScope.RunForEachAsync`, every job of the work list, the maintenance and provisioning paths, the platform paths, the gateway's audit rows.**
- **Tests:** `Ops069TenantScopeTests` (two agencies, one failing, a leader lock); each converted job with two agencies on PostgreSQL as its `*_app` role; the migration from an older schema.

Commit: `feat(ops069): background work runs inside each known agency — a global registry of agencies per service, one scope per agency, a job's record by agency; no system bypass left in a job, in maintenance or in provisioning`.

## P3 — The seeds under RLS (§2; P-6)

- **Every seeder and patch inside its agency's scope; the national seeds inside the national tenant; the bookkeeping; idempotence.**
- **Tests:** each seeder twice on PostgreSQL as its `*_app` role, for three agencies: the counts by agency, and nothing written the second time.

Commit: `feat(ops069): seeds write each agency inside that agency — the national, demo and acceptance seeds run as the application role under row-level security, twice with the same result`.

## P4 — `/careers`, messages and receipts (§3, §4; P-7, P-8)

1. **The public policy and its migration, the portal inside its session's agency, the purpose removed.** Tests: `Ops069PublicCareersPolicyTests`.

   Commit: `feat(ops069): the careers portal under row-level security — published postings and competitions through one explicit read-only policy, everything about a candidate inside the portal session's agency`.
2. **The consume filter and its two lists, the inbox, the publisher's guard, the file-reference delivery.** Tests: `Ops069ConsumeFilterTests`, `Ops069InboxReceiptTests`, the dispatcher with two agencies.

   Commit: `fix(ops069): a message without an agency for an agency-bound consumer fails by name, a receipt is recorded under its message's agency and a refused row is no longer taken for a duplicate; the file-reference outbox delivers`.

## P5 — The stacks, CI, the guards, AC-OPS-69 (§5; P-9, P-10, P-11)

1. **Both acceptance stacks and the E2E stack on the bootstrap and the roles; the least-privilege file reduced; the passwords generated; the stage limits.**
2. **The tests' and scripts' reader role, the fixture runner as the migrator, AC-20's ownership row.**
3. **`Ops069SystemBypassArchitectureTests` and the other guards of P-10,** each with its negative.
4. **`AcOps69ProductionRolesRlsTests`, its place in `ci-scope.json`, `AcOps69VpsChecks.cs`,** the demo files of P-15. Before its first stack, **the reference check** (one read-only subagent) of its paths, fields, texts and personas against the source.
5. **Tests:** `AcceptanceCiScope`, `CiStepsParity`, QA-066's; `actionlint`; `scripts/vps/lint-compose.ps1`.

Commit: `ci(ops069): every acceptance stack runs the applications on their database roles after the bootstrap — tests read through a role that cannot write, fixtures apply as the migrator, AC-20 proves its claim on the production-like stack; the guards against a bypass, a privileged role and an unnamed policy; AC-OPS-69a..h`.

## P6 — The local stacks, then the independent review (P-12)

1. **The second image build** (P-2). Check the disk and the memory. Record each stack's time to ready, and the bootstrap's share of it.
2. **P-12's stacks,** in its order, each ending with the counter, the connections and the seeded counts.
3. The validate scripts of P-18, `down -v`, and the committed evidence restored.
4. **The full Testcontainers step on the host,** with CI's filter.
5. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan if present, and the diff, and hunts for:
   - **a way around the policy that survives:** a bypass call, a raw connection, an owner or administrator connection, a `BYPASSRLS` or `SECURITY DEFINER`, a second connection string, a table quietly excluded;
   - **a policy weaker than it reads:** the public predicate admitting more than published rows, a child table admitted without its parent, a write passing a permissive policy, `WITH CHECK` or `FORCE` missing after a migration;
   - **an agency that leaks or sticks:** a pooled connection, a rollback, a context reused across agencies in a loop, an async flow that outlives its scope, a job publishing without its agency;
   - **work silently not done:** a job outside the loop that returns nothing, a seeder that skips an agency, a receipt not recorded, an audit row refused, an agency missing from the registry;
   - **a test that cannot see the defect:** a superuser connection, an owner connection, a test stack with the throw off, an assertion on EF's filter only;
   - **the guards' holes,** and a negative test that would pass anyway;
   - **the demo:** a step that cannot be undone, a value of the server's `.env` printed, a row changed;
   - **a weakened test,** a product defect hidden as a test change;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests; then **the third image build** if a fix reaches an image, and rerun only the classes the fixes touch.

Commit: `test(ops069): the production-like, lab, cycle, settlement, policy and least-privilege stacks on the database roles; review fixes`.

## P7 — `main`, the local gates, the release branch, the PR (P-17)

1. **`main`:** if `origin/main` moved, merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, `steps.json`). Rerun the guards and the classes the merge touched. Commit only if the merge needed fixes: `fix(ops069): main merged, conflicts resolved`.
2. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P6's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror`;
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
3. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-69` from `main` (`--no-ff`).
   2. Write `reports/plan69-pr.md` (short), and commit it before the pre-push check compares HEAD.
   3. `git push -u origin release/plan-69`
   4. `gh pr create --base main --head release/plan-69 --title "PLAN-69: every service on its production database role, under enforced row-level security" --body-file reports/plan69-pr.md`
4. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read and fixed at once (P-17). Both limits of each stage are looked at again after the first runs.

## P8 — The demo server (P-14, P-15), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-15's condition.
2. Take the backup, then **verify** it. Take the picture's baseline (P-14) — Payroll's checksums among its values — and run the readiness script again.
3. **The disk, the GHCR build of `release/plan-69`, then step 1** (the release under the `demo` posture). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **When the PR's `Acceptance` check is green on the deployed head: step 2** (the switch), then **step 3** (the way back, once), then forward again (P-15). If the readiness check said not ready for a business row, stop after step 1 as P-15 says.
5. **Then check**, with evidence in `artifacts/plan69/vps/` (summarised in the final report, never in `acceptance-evidence/`), with nothing heavy beside the suites:
   1. **The release and the posture:** the running tag, every container running and healthy, no migration pending, the connections' roles, the counter.
   2. **Every server check, class by class** — the 116 older ones and this plan's — the browser tours one at a time; the checks that flicker from this machine rerun alone. The known items (the three blocked for data, `AC_OPS_38…` after 2026-12-21, the six picture checks outside their moment) are recorded as PLAN-68 recorded them.
   3. **The picture again** (`-Compare`): identical outside the declared scopes.
   4. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green.
   5. Their table — class, result, time — goes into the final report.
6. **If anything fails and cannot be fixed in the turn:** go back as P-15 says, prove the demo works, and record it. A fix to a server check found here goes onto the release branch (P-17), and the check is rerun.

No commit of server evidence: its summary goes into the final report (P9).

## P9 — The merge and the final report

1. **The merge (P-17), when every check of PR `release/plan-69` is green:** `gh pr merge <n> --merge`. Then `git switch main; git pull --ff-only`.
2. **`main` after the merge:** the push's run (cut short when the PR tested the same tree), and the next full run — the nightly one if it starts while you work, or a manual one (`gh workflow run ci.yml --ref main`) if the session would otherwise end without it. Wait for it in the turn; name it in the report with AC-OPS-69's result in it.
3. **`reports/plan69-final-report.md`** (English), with these sections:
   1. **For the owner, first:** whether the demo is in `least-privilege`; if not, the tables and counts that wait for his decision (D-69-4); any case raised under D-69-1; anything else only he can decide.
   2. Summary per phase.
   3. Commits.
   4. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   5. **The inventory:** every bypass and every piece of system work, before and after; the trial run's work list, each line with what closed it.
   6. **The agency on every command:** the interceptor's rule, the public scope and who uses it, the counter's readings on every stack.
   7. **System work:** the registry of agencies and how it is filled, each job's conversion, the global jobs and why, the seeds, the provisioning and maintenance paths.
   8. **`/careers`:** the policy's text, the tables it covers, what the public scope may read.
   9. **Messages:** the two lists of consumers, the inbox's fix, the file-reference delivery and its route.
   10. **The stacks and CI:** what each stack runs as, the reader role, the fixture runner, the stage limits before and after, the bootstrap's time.
   11. **The guards,** each with its negative; the roles' attributes; the policies by name.
   12. **AC-OPS-69a..h:** each with its evidence; AC-20's new claim.
   13. Unit, architecture, integration and acceptance results; the PR's run and `main`'s full run as AC-OPS-69's evidence.
   14. **The server:** before and after, the backup location, the readiness numbers, each step's downtime, the way back as tried, the table of every server check, the picture's comparison, the rollback note.
   15. **Product defects found,** each with its owner plan; what was seen for IAM-F, PLAN-70 and OPS-I; the note for PLAN-83 on the committed evidence.
   16. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the three image builds, each stack, each acceptance run, the GHCR build, each server step and the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 69`.
   17. **A readiness note for PLAN-70:** what backup and restore can rely on (the roles, the policies, `hrm_backup` as it is, the posture and its way back).
4. **The documents:** `docs/OPS_VPS_SINGLE_HOST.md` (the posture, the switch, the way back, the rollback), `KEYCLOAK_AND_SECRETS.md` if a key's meaning changed, the «الحالة» lines (P-16). The report and these documents reach `main` in the PR; what is known only after the merge (the merge commit, `main`'s run) goes into the merge note.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR's link, each check's result, the merge commit and `main`'s runs in `reports/plan69-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-69-merge-note`, as the plans before did. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **No application connects as the administrator** on any acceptance stack, in CI or on the demo server; CI proves it in every run, and the start-up guard refuses it.
- **No `IgnoreTenantFilterForSystem` outside the national extension;** no role but `hrm_backup` with `BYPASSRLS`; no `SECURITY DEFINER` function; no policy but the named ones.
- **The agency is applied on every command;** the missing-agency counter has no sample on any stack, and the test stacks would fail if it had.
- **Every job, seed and consumer does its work under RLS:** files are scanned, offers expire, the file references are delivered, `/careers` lists what is published and nothing else, every receipt carries its agency.
- **Every required acceptance class passes on the production roles,** AC-01..05 among them, and AC-20 is `provesClaim: true` on the production-like stack.
- **AC-OPS-69a..h = Pass** in the PR's run and in `main`'s full run.
- **The demo server** runs this release in `least-privilege`, the way back tried, every server check passed or one of the known items, the picture identical — or, by D-69-4, it runs the release under the `demo` posture and the owner has the tables and counts.
- **Every existing payroll result is unchanged,** and the older classes keep their meaning (P-18).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- **what the owner must do, first** — nothing, or: the demo's rows that wait for his decision, or a case raised under D-69-1;
- is every service on its database role under enforced RLS: the stacks, CI, the demo;
- what the trial run found, in plain words: which features would have stopped working, and what closed each;
- the bypass: how many call sites there were, and what is left;
- `/careers` and what a visitor can and cannot read;
- the messages: the receipts' fix and the file-reference delivery;
- the demo: the two steps, the way back, the downtime, the server checks, the picture;
- AC-OPS-69's result and AC-20's new claim;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR's link;
- the path of the final report.
