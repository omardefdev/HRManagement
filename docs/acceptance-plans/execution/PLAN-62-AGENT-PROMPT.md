# Task: PLAN-62 — Access cut off at separation, identity provisioned at hire, and a real clearance (SEP-C)

The deliverables:
- **A leaver loses his access in Keycloak itself** when his separation is executed:
  - his user disabled, his realm roles removed (kept in a snapshot), his sessions and offline sessions ended, the evidence kept;
  - the Auth.Directory party acknowledges only after Keycloak confirms it. A failure stops the journey in an intervention, never a silent success;
  - a cancelled execution gives back only what this separation took; an account disabled for another reason stays disabled;
  - a daily reconciliation disables again any leaver found enabled.
- **A new hire gets a Keycloak user** linked by `KeycloakUserId`, with `hr-employee` only. A failure is visible and can really be retried, and the hire party waits for the account.
- **Production requires the directory sync** (D-IDA-5): enabled, the default role `hr-employee`, readiness red when it cannot work. The realm gives the sync client its three admin roles, on a new realm and on a live one.
- **A real clearance:**
  - no consumer returns an asset or detaches a device by itself;
  - Admin.Logistics and IT.Infra report the leaver's open items, and their owners close them by their own paths, with evidence;
  - the separation record shows its clearance item by item (`Open`/`Closed`), and the separation still completes on its date (D-SEP-5).
- **HR.Health is a mandatory party** (its insurance cancelled with the separation's marker), and `ISeparationCompleted` reaches its consumers as the saga publishes it (`SchemaVersion` 3, accepted by all four).
- **AC-SEP-62a..h pass** on the production-like profile with the acceptance Keycloak, required in CI.
- **The demo server** runs it, with the sync required.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks.

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions in this plan**: every decision is taken (see «Decisions»).

**Why this plan exists:**
- **A leaver keeps his access** (G-SEP-03 in `docs/FUN_002_SEPARATION_GAP_STUDY.md`; G-IDA-01 in `docs/FUN_005_IDENTITY_ASSETS_IT_GAP_STUDY.md`; the leaver's part of G-IAM-11 in `docs/IAM_001_SCOPE_GAP_STUDY.md`):
  - the Auth.Directory party sets a local flag only. The two safety nets test that flag, which the party already cleared, so they leave before Keycloak;
  - the sync is off by default and in Production, and «sync disabled» counts as a success;
  - roles are never removed. A compensation re-enables every disabled account of the employee, one disabled for security included.
- **A hire's account is not really provisioned** (G-IDA-01; G-IDA-07's Auth part; G-IDA-09's default role):
  - the consumer leaves when a local account exists, so it never retries; a Keycloak failure is a log line;
  - a 409 counts as a success with no id, so `KeycloakUserId` stays empty;
  - «تمت مزامنة المستخدم» shows while the sync is off;
  - the hire party checks the local account only, and the default role is `hr-core`.
- **The clearance is silent** (G-SEP-06): Admin.Logistics «returns» every open custody at once with no evidence and puts the asset in storage, though a person's return of a privileged asset needs evidence; IT detaches the devices.
- **Parties are missing** (G-SEP-13 in part):
  - HR.Health's party exists but is not mandatory, so the insurance is never cancelled;
  - the saga does not set `SchemaVersion`, the contract says 3, and four consumers accept up to 2.
- **PLAN-60 made every acknowledgement complete its item, and PLAN-61 made the journey the only way to end a service.** This plan makes the acknowledgements true. PLAN-63 (compensation, rehire) and PLAN-64 (the settlement held until the clearance closes) build on it.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..61, FIX-CAREERS-REF and DEMO-PAY ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-61 and DEMO-PAY are merged** (Preconditions).
- **CANDIDATE-NOTIFY was started and postponed by the owner** at its N0 step 2 (PLAN-61's P0). Its local branch `fix/candidate-notifications` and its files are the owner's: never touch them.
  - If it is running, `BLOCKED:`.
  - If it merged before this plan, keep what it set up (its final report: its overlay, its relay, its settings), and its server check joins the older ones (P8).

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the leaver** (§1, P-4, P-5):
    - the account's fields and their migration;
    - the client's new calls, with an explicit outcome;
    - `IdentityLeaverService`;
    - the party, its compensation and the two safety nets;
    - the daily reconciliation, its endpoint, its policy, its counter and its list;
  - **the provisioning** (§2, P-6):
    - `IdentityProvisioningService`;
    - the hire consumer that really retries;
    - `RetryProvision` and a true `SyncFromKeycloak`;
    - the hire party on the account;
    - the default role and its start-up check;
    - the settings of Production and of the prod-like stack;
    - the readiness check;
  - **the realm** (P-7): the sync client's three roles in the rendered realm, in the Local template and through reconcile; the live user profile's declared attributes;
  - **the clearance** (§3, P-8, P-9):
    - the three contracts and their inventory rows;
    - Admin.Logistics' and IT's parties, safety nets, closures and compensations, and their two migrations;
    - `ReturnFromLeaver`;
    - HR.Contracts' items, consumer and status, the changed rule of two items, and the table on the record's page;
  - **HR.Health and the version** (§4, P-10): the eighth party and `InsuranceClosed`; `SchemaVersion` 3 published and accepted; the contract test on the real saga;
  - **the tests:** the plan's four unit classes and its two PostgreSQL classes, and what P-4..P-10 add;
  - **AC-SEP-62a..h** (P-12), required, with the fixture's account, custody, device and insurance (P-11);
  - **the scripts** `sep062-validate.ps1` (with `-SelfTest`) and `sep062-identity-drift-report.ps1` (P-15);
  - **the documents** of the plan's Deliverables (P-16), and the «الحالة» lines of:
    - G-SEP-03 and G-SEP-06;
    - G-SEP-13, G-IDA-07, G-IDA-09 and G-IAM-11 (their implemented parts);
    - G-IDA-01;
  - **what this plan changes for older tests and server checks** (P-13), each with its meaning kept;
  - **from its first commit:** every new action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **`a-leaver-sec` is not a static persona** (P-11). A persona's account belongs to one seeded employee, while each scenario separates a new copy, so it could never be an account of the employee being separated.
  - AC-SEP-62g's negative uses a second copy, whose own account is disabled for security on the directory's screen (`AuthUsers/Edit`, under `AuthDirectoryApprove`) before its separation.
  - No persona is added.
- **The sync's strictness follows `Keycloak:DirectorySync:Required`** (P-4, P-6). The plan says what `Required=true` does: Production and the prod-like stack are strict.
  - With `Required=false` (Development, the lab stack, the E2E job), the parties fall back to the local account with an evidence that says so.
  - A failed provisioning there is visible, but blocks no hire.
- **A failed provisioning commits its status before the bus gives up** (P-6). The plan saves `Failed` and then throws, but the consumer runs in its inbox's transaction, so the throw would roll the status back.
  - It ends as a party does (PLAN-40): a transient failure with retries left rethrows;
  - the last attempt, or a failure that is not transient, saves `Failed` and returns.
- **The role snapshot is committed before Keycloak is touched** (P-4): a retry, or the party's rollback to its savepoint, must never lose the roles it took away.
- **The realm gives the sync client its roles, and the live realm its declared attributes** (P-7):
  - no realm today grants the `directory-sync` service account `manage-users`, `view-users` or `query-users`, and `reconcile.sh` never touches role mappings, so a live realm (the demo's) would never get them. `reconcile.sh` learns this one grant;
  - it also learns to add the manifest's declared user attributes the live profile lacks: the demo's declares no `tenant_id` (DEMO-PAY's finding), and Keycloak drops an undeclared attribute silently;
  - the service reads a new user back, and refuses a provisioning that lost an attribute.
- **The readiness check also proves the admin permission** (P-6): a token alone does not show the roles, so a users query refused is red too.
- **An account with no Keycloak user is no drift** (P-5): the reconciliation lists it and leaves it, and the counter counts only a leaver's Keycloak user found enabled.
- **The status-change safety net never re-enables an account a separation disabled** (P-5). The plan keeps that re-enabling for PLAN-63's rehire. An account a suspension disabled comes back when the suspension ends, as today.
- **`ReturnFromLeaver` uses `ItInfraWrite`** (D-51-2), as the controller's other writes, not the module's read policy the plan names.
  - Its evidence is a reference, required: «مرجع أو ملف» is met by the reference;
  - IT.Infra has no file client, and wiring one is a new service-to-service path.
- **A compensated clearance party withdraws its items** (P-8, P-9). Its marks are cleared and its items closed as `Withdrawn`, so no asset or device stays «pending separation» for an employee who is not leaving. The rest of the parties' compensation is PLAN-63's.
- **A loss's closure carries the asset's `Value`** as its book value (the model has no depreciation). It is `WrittenOff` for a loss of reason `DamagedBeyondRepair`, `Lost` otherwise.
- **AC-SEP-62g's intervention comes from the saga's own timeout** (P-12):
  - `hr-contracts-web` is recreated with a one-minute party timeout and `hr-health-web` is stopped, so the Auth party completes and the saga waits;
  - both are restored after;
  - what the held-back party does on its restart is recorded, for PLAN-63.
- **AC-SEP-62a's «old session» is checked twice** (P-12): a refresh token from before the cut-off, and a cookie session through the gateway.
- **AcSep62 runs alone** (P-14): it stops Keycloak and recreates services. It goes in the `isolated` group, or in a stage job of its own if its time would push `prodlike` past its limit.
- **The evidence of record is the PR run's artifact** (D-QA-20): nothing is committed under `acceptance-evidence/AC-SEP-62/`.
- **The demo** gets the sync required, read-only checks and one run of the reconciliation (P-17). Nothing is executed, hired, returned or written to a Keycloak user there.
- **The work is pushed and merged by you.** The plan's DoD says «local commits only; PLAN-35 is the owner's». The owner's standing instruction since PLAN-38 replaces that (P-19).

**Standing owner instruction on merges** (PLAN-38 to PLAN-61, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-19).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan62-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan62-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan62-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the inventories, the realm's rendering, the image builds (the migrator's apart), the stack starts and the migrations' first run;
  - each acceptance run (each AC-SEP-62 run apart, the second one included), and each Keycloak stop and start inside it;
  - the GHCR build and the deploy, and every GitHub Actions run.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files) under `artifacts/plan62/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan62/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
- **Keep every wait short: poll a background job with calls of about five minutes at most, never one call near the tool's limit.** PLAN-55 and PLAN-56 stopped three times during one long wait on a job, each stop ended only by the owner's «Try again». PLAN-57..61 polled in short calls.
- **A wait that returns is not the end of anything: the very next action is another wait or check, in the same turn.** A turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:`. PLAN-61's one stop (about four minutes) was a turn that ended on a wait's output.
- Run **one heavy job at a time**: never an image build beside a host test run or a browser check (P-2).
- Stop a process **by its id**, never by a pattern: PLAN-53's watch loop killed its own shell with a pattern that matched itself, and PLAN-59's `pgrep -f` matched its own shell once.
- **Keep the progress file's next step exact before every long wait.** FIX-CAREERS-REF's process ended in the middle of a wait on its server chain, and the machine then rebooted: it stood still about four days, and resumed from its record.

**Waiting — for CI and for your own work.**
- **Never end the turn to wait** for CI or for work you started (a review, a build, a stack, a long check). Wait for it in the turn, as PLAN-49, PLAN-50 and PLAN-57..61 did.
- **For CI:** run `gh pr checks <n> --watch --interval 60` in the foreground with a time limit of about five minutes. When it returns because of the limit, run it again, until every check has finished. A call that returns at the limit is not a refusal: run it again.
  - **For the GHCR build** (P8): `gh run watch <id> --exit-status` blocks until the run ends; give it the same limit of about five minutes and run it again, or poll `gh run view <id> --json status,conclusion`.
  - Do not lean on a background watch whose end may never wake you: PLAN-52 stood still 4 h 51 min after its run had finished.
- **Then act at once:**
  - every check green → merge (P-19), with no question to the owner;
  - a red check → read its log as soon as it fails, without waiting for the other checks; fix it on the release branch, push that branch only, and wait again the same way.
- **A stage that failed from the environment** is rerun with `gh run rerun <id> --job <id>` **the same day**. The images artifact the stages share expires: FIX-CAREERS-REF's rerun four days later could not start. Then push a commit, or close and reopen the PR, for a new full run, and record it.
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

You are a senior .NET engineer for HR systems in which access to the systems and custody of the state's property must follow a person's employment, enforced at the identity provider and proved:
- **Keycloak 24's admin REST API:**
  - users, realm role mappings, sessions and offline sessions, consents;
  - the declarative user profile and its unmanaged attributes;
  - a service account's `realm-management` roles;
  - realm import and an idempotent reconcile of a live realm;
- **identity lifecycles:** provisioning that links or creates and reads its write back; a cut-off with a durable snapshot, confirmed before it is acknowledged; a compensation limited to what one process did; a reconciliation that corrects drift and counts it;
- **sagas with parties** (MassTransit) under an inbox and an outbox: transient failures retried, business failures faulted once, compensation by marker;
- **custody across services:** items reported by the services that own them, closed by their owners with evidence, and a status computed whatever the order of events;
- **EF Core 10 with PostgreSQL:** tenant tables under forced row security, unique indexes that make a duplicate a no-op, migrations proved as a non-superuser migrator;
- **ASP.NET Core MVC behind the YARP gateway:** named policies, org-scope stances, antiforgery on every write;
- **acceptance tests on Docker Compose and in CI stage jobs**, including tests that stop Keycloak and recreate services and leave the stack as they found it;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here) and bash;
- **the GHCR release path.**

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), signed in to GitHub with push rights, and you operate the demo server through `ssh hrm-vps`, as PLAN-36..61 did.

**Where things stand** when this prompt was written (2026-12-04):
- **`main` is `e75e1ed5`:** PLAN-61 merged through PR #64 at 2026-12-03T23:10:48Z; DEMO-PAY through PR #63 at 2026-12-03T03:30:45Z; FIX-CAREERS-REF through PR #62 at 2026-12-02T21:36:16Z.
  - **PLAN-61's merge note is the local branch `docs/plan-61-merge-note`** on the owner's machine. PLAN-61 cherry-picked the three before it (PLAN-60's, FIX-CAREERS-REF's and DEMO-PAY's) and deleted their branches.
  - Read the note, `reports/plan61-final-report.md` (§13, §15, §17) and `reports/demo-pay-final-report.md` (§1, §5).
- **The GHCR path is in force** (PR #58): the 17 release images are built in GitHub Actions and pulled by tag; **nothing is built on the server** (`docs/OPS_VPS_SINGLE_HOST.md`, «صور الإصدارات على GHCR»). The branch `ops/ghcr-release-images` and the worktree `/home/omar/HRManagement-ghcr`, if still there, are the owner's: never touch them.
- **The demo server runs PLAN-61's tag `efcac7c22d4f`** (deployed 2026-12-03T19:03:51Z, previous `b48068776b84`): your rollback target, on GHCR.
  - **The deploy:** every container healthy after it (16); 27 GB were free before its pull; its smoke 50 passed, 0 failed, 1 warning (the client-side port probe); its last backup is `/opt/hrm/backups/pre-plan61-20261203T183548Z`.
  - **What the earlier checks leave on every run** is listed in `docs/OPS_VPS_SINGLE_HOST.md`: never touch it. Among it are PLAN-60's and PLAN-61's cancelled Resignations («PLAN-60 server check», «PLAN-61 server check») and PLAN-59's two policy drafts.
  - **DEMO-PAY's demo — the demo moves money now:**
    - realm users 24, with `e2e-payroll-approver-2`, `e2e-payroll-poster`, `e2e-auditor` and `e2e-auditor-2` added;
    - 500 of 500 employment records `law50`; 424 `DPAY` accounts in force;
    - M1 = 2026-10, posted and settled; M2 = 2026-11, closed with no run. Take Payroll's picture just before the deploy.
  - **Its separations:** 28 records:
    - Draft 10 — among them the seed's one law50 `EndOfContract` Draft, which the catalog refuses, left for the owner;
    - Executing 16, from the seed, with no saga row;
    - Cancelled 2 (PLAN-60's and PLAN-61's checks).
  - **Its directory:** `DemoAuthSeeder` gave every demo employee an account `emp000`..`emp499`, about 15% inactive, with no Keycloak user. The realm's 24 users are the people who sign in. P0 reads both.
  - **Its Keycloak runs in 1 GiB, at about 950 MiB:** `kcadm` inside it restarted it once (DEMO-PAY) and cut `AC_OPS_39_vps_e` once (PLAN-61). Admin work runs in a one-off container of its image, on its network (the header of `scripts/vps/add-demo-user.sh`).
  - **Its live realm's user profile declares no `tenant_id`** (the same header): an admin write of an undeclared attribute is dropped silently.
  - **`KEYCLOAK_DIRECTORY_SYNC_SECRET`** was generated by `init-secrets.sh` (PLAN-38 fills every empty secret of the example), and reconcile sets it on the `directory-sync` client at every deploy. P0 checks it by name; its value is never printed.
- **PLAN-61 took about 11 h to its merge** (started 2026-12-03T11:55:41Z):
  - P0–P4 2 h 27 min;
  - P5 3 h 08 min: two stacks, and the review (ten findings, nine applied);
  - P6 7 min; P7 57 min, of which 48 min the local CI steps in a fresh clone;
  - P8 4 h 16 min, of which 3 h 15 min the older server checks (82 of 84, and 5 of 5 new);
  - one CI run of 1 h 03 min, beside P8; 286 Actions job-minutes, and 52.5 for the GHCR build;
  - one stop: its turn ended once on a wait's output (about 4 min, until the owner's «Try again»).
- **DEMO-PAY** took 5 h 40 min (2026-12-02T21:51Z → its merge), 3 h 51 min of it on the demo server.
- **The owner's machine** (PLAN-53..61 progress files):
  - Linux 6.14, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last nine plans. Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images; **the migrator image through `docker compose build`** (no buildx here, so the job's `docker build` cannot read `COPY --exclude`);
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale** (Razor parse errors on unchanged files): run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, and `dotnet build-server shutdown` after such a failure;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`, and stalls over HTTP/3. The browser checks launch Chromium without QUIC, probe page by page (`Ux067PageProbe.ProbeEachAsync`), and never run beside a build. **Never confuse it with the acceptance stack's Keycloak** (its compose project's container), the only Keycloak AC-SEP-62 stops;
  - **its memory:** with a prod-like stack up, about 3 GB are left (PLAN-60's unit builds were killed then). PLAN-55's and PLAN-59's starts failed under load with the swap full;
  - a full unit run was once aborted by a test host crash; it passed when rerun with `--blame`;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); the job's Chromium step uses `--with-deps` (sudo): use the Chromium in `~/.cache/ms-playwright`.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - a PR run has 16 checks (about an hour). One acceptance stage can be rerun alone (`gh run rerun <id> --job <id>`), while its images artifact lives;
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`. The last step of `Acceptance` («Every stage job succeeded») fails when the image build or any stage failed;
  - a commit that leaves the code tree unchanged reuses the PR's green run;
  - **the acceptance stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `.github/workflows/ci.yml`, each with a time limit by QA-066's rule (about 1.5 times the measured duration):
    - `lab-main` 35 and `lab-rest` 30;
    - `prodlike` 65: the groups `journey`, `main`, `isolated` and `s2s42` on one stack. It took 35 min 34 s on PR #64 (`main` 10 min 24 s of it);
    - `prodlike-cycle` 27; `prodlike-final` (it waits for `lab-main`, `lab-rest`, `prodlike` and `prodlike-cycle`); `prodlike-policy`; `leastpriv`; `meta`.

    Each job starts its own stack. **The acceptance project runs one class at a time,** in an order that changes from run to run;
  - **the prod-like groups:**
    - `journey`: the recruitment journey, which hires people into agency A before the other groups run;
    - `main`, 19 classes: PLAN-60's 18 and `AcSep61LegalTypesSingleEntryTests`;
    - `isolated`, 8 classes, **each alone in its own test process** (`scripts/ci/acceptance-job.ps1`): `AcInt37`, `AcMsg40`, `AcWf44`, `AcWf45`, `AcWf46CrossService`, `AcPol47`, `AcOps39` and `AcSep60OutcomeSweep`;
    - `s2s42` (`AcS2s42`, `AcWf46PolicyOrphan`, with its overlays and recreated services), `cycle`, `final`, `pol49` and `leastpriv` (`AcOps38FirstBoot`, `AcTen48LeastPrivilege`);
  - **D-QA-20:** the evidence of record is the PR run's artifact `acceptance-evidence`. Nothing of a local run is committed;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it. The Testcontainers step's filter is `Category=Testcontainers&Category!=ObjectStorage`;
  - **red on `main` and not this plan's:** `scripts/pol049-validate.ps1` and `scripts/acceptance-baseline-validate.ps1`. Record their state before and after; do not chase them.
- **From PLAN-37..61 and DEMO-PAY** (their final reports and readiness notes):
  - **PLAN-39, the realm:**
    - `docker/keycloak/realm-manifest.json` with `deploy/wiring/service-wiring.json` is rendered by `scripts/keycloak/render-realm.ps1`, through `scripts/prepare-keycloak-import.ps1 -Profile Local|Acceptance|Demo|Production` (Local from `docker/keycloak/realm-hrmanagement-dev.template.json`);
    - `deploy/keycloak/reconcile.sh` keeps a live realm in step at every deploy, as the one-shot service `keycloak-reconcile` before the applications. **It never reads, creates or changes users, role mappings or groups**, and never prints a secret;
    - the `directory-sync` client exists, with its secret from `KEYCLOAK_DIRECTORY_SYNC_SECRET`;
    - `ProductionConfigurationGuard` requires that secret only when the sync is enabled;
    - `Ops039KeycloakRealmImportTests` import a realm into a Keycloak container and run reconcile on it.
  - **PLAN-40 (D-40-6), `PartyAckFlow`:** a transient failure with retries left rethrows and publishes nothing; a business failure, or the last attempt, rolls the party's work back to a savepoint and publishes `*PartyFaulted` once.
  - **PLAN-42:** every service caches its client-credentials token for its lifetime; `AcceptanceHarness.ResolveServiceClientSecret(clientId)` gives a test a client's secret on the acceptance stack (never printed).
  - **PLAN-45:** the asset approval loop; a privileged asset's return needs evidence (`AssetHandoverRules.HasProof`); a loss report is approved in HR.Core's engine.
  - **PLAN-50 (D-50-2):** `employee_id` is the user attribute the realm's profile declares and its mapper reads.
  - **PLAN-52 (D-52-4):** `TryClearScopeAttributeAsync` reads the whole user and writes it back (a partial write would lose attributes).
  - **PLAN-57:** the outbox guard matches a marked method by its name; every published type is in `docs/EVENT_PUBLISHER_INVENTORY.md` (R4 of `OutboxPublishOrderingArchitectureTests`).
  - **PLAN-60, the parties and the items:**
    - each clearance item has a completion mode (`Manual`, `System`, `PartyAck`). `SeparationPartyAckChecklistConsumer` completes a party's item on its acknowledgement;
    - `SeparationSagaFinalizedConsumer` completes every acknowledged party's open item and moves the record to `Completed`: «Completed always means every mandatory party acknowledged»;
    - the interventions' API is `POST api/process-interventions/{id}/resume` and `…/cancel` (HR.Contracts, `HrContractsWrite`, antiforgery);
    - `AcSep60Journey.cs` gives `SeparationJourney` and `ScreenSession`; `AcceptanceLeaverFixture` makes copies of a template.
  - **PLAN-61, the catalog:**
    - `Termination` has no notice, so a same-day execution uses it; a `resignation` needs 30 days and its letter's reference;
    - only `SeparationCompletedConsumer` sets a terminal status in HR.Core;
    - the fixture has two templates, `a-leaver` (law50) and `a-leaver-53` (law53, no contract);
    - `AcSep61VpsChecks.cs` holds the server checks of the catalog.
  - **DEMO-PAY:** the demo's users and months above; Keycloak admin work from a sibling container.
- **The code today** (read on `e75e1ed5`; the plan was written on 2026-10-30, so find code by its content where a line moved):
  - **Auth.Directory's parties** (`Auth.Directory.Infrastructure/Consumers/PartyAckConsumers.cs`):
    - `SeparationPartyAckConsumer` sets `IsActive=false` on the employee's active accounts (evidence `auth:disabled` or `auth:ack-noop`);
    - its compensation sets `IsActive=true` on every inactive account of the employee;
    - `HirePartyAckConsumer` requires an active local account, and its compensation deactivates it.
  - **Its safety nets:**
    - `SeparationCompletedConsumer` (`supportedMax: 2`) returns when the local account is already inactive — the party made it so — before `TryDisableUserAsync`;
    - `EmployeeStatusChangedConsumer` disables on a status whose name contains «Term», «Inactive», «Suspended», «Resign», «Retir», «Deceas», «Anonym» or «Merg», re-enables otherwise, and returns when the local flag already matches.
  - **`EmployeeCreatedConsumer`:**
    - it returns when any account of the employee exists;
    - it creates `u_{employeeId:N}` with `{employeeId:N}@directory.local`, then `TryEnsureUserAsync`;
    - a 409 is `Succeeded(null)`, so no id is linked; a failure is a warning only;
    - the roles come from `Keycloak:DirectorySync:DefaultRealmRoles`.
  - **The client** (`Auth.Directory.Infrastructure/Keycloak/`, `KeycloakUserProvisioningService`, 425 lines):
    - `TryEnsureUserAsync` sends `employee_id`, `scope_org_unit_id` and `tenant_id`;
    - `TryDisableUserAsync` and `TryEnableUserAsync` send a partial `PUT {enabled}`;
    - `TryAssignRealmRolesAsync` and `TrySyncUserInfoAsync`; `TryClearScopeAttributeAsync` (PLAN-52);
    - a private `TryRevokeUserSessionsAsync` (`POST …/logout`);
    - the base URL comes from `Keycloak:Authority` (on the server `http://keycloak:8080/realms/hrmanagement`, inside the network);
    - `KeycloakProvisionResult(Attempted, Success, Detail)`, where `Disabled()` is a success.
  - **`AuthUser`:** `Username`, `Email`, `EmployeeId?`, `ScopeOrgUnitId?`, `IsActive`, `LastLoginAt`, `KeycloakUserId?`. The last migration is `MSG040_AddMassTransitOutbox`.
  - **`AuthUsersController`:**
    - `Edit` POST (`AuthDirectoryApprove` = `hr-admin` or `auth-directory`): `isActive`, the roles and a second approver; with the sync on, it enables or disables in Keycloak;
    - `SyncFromKeycloak` POST (`AuthDirectoryWrite`), which says «تمت مزامنة المستخدم» even with the sync off;
    - no `RetryProvision`.
  - **The settings:**
    - `appsettings.json`: `Keycloak:DirectorySync` `Enabled=false`, `AdminClientId=directory-sync`, `DefaultRealmRoles=["hr-core"]`;
    - `appsettings.Development.json`: `Enabled=true`;
    - `appsettings.Production.json` names no sync;
    - `docker-compose.production.yml` passes `Keycloak__DirectorySync__AdminClientSecret: ${KEYCLOAK_DIRECTORY_SYNC_SECRET:-}`.
  - **The seeds:**
    - `AcceptanceAuthSeeder` gives each persona an account whose `KeycloakUserId` is a deterministic id, the twin of the one the rendered realm gives its user (`scripts/keycloak/acceptance-personas.ps1`); P0 checks a few;
    - `negative-disabled` and `negative-quarantined` are disabled and have no employee;
    - `DemoAuthSeeder` gives every seeded employee an `emp###` account with no Keycloak user, on the demo and on the acceptance stacks.
  - **Admin.Logistics:**
    - its party (`Admin.Logistics.Infrastructure/Consumers/PartyAckConsumers.cs`) sets `ReturnedAt` on every open assignment of the leaver and puts its asset `InStorage` (evidence `admin-logistics:returned:{n}`); its compensation clears `ReturnedAt` on rows still `Active` or pending;
    - its `SeparationCompletedConsumer` (`supportedMax: 2`) does the same, and sets the assignment `Returned`;
    - `AssetsController.ReturnAssignment` (about `:641`; `AdminLogisticsWrite`) refuses a privileged asset's return without proof (about `:673`);
    - `MarkLost` (`AdminLogisticsApprove`) opens a loss report; `AssetLossApprovedConsumer` applies it;
    - `Asset` has `Value`, `IsPrivileged` and `Status`; `AssetLossReason` is `Theft`, `Misplacement`, `DamagedBeyondRepair` or `InventoryShortage`;
    - the last migration is `WF045_AssetApprovalLoop`.
  - **IT.Infra:**
    - its party revokes the permissions (`SystemPermissionRecords.RevokedAt`) and detaches the devices (`UserDevice.AssignedTo = null`), evidence `it-infra:detach:perm={p}:dev={d}`; its compensation restores the permissions only;
    - its `SeparationCompletedConsumer` (`supportedMax: 2`) does the same and writes a ticket with a marker;
    - `UserDevicesController` has no class-level policy, and its writes use `ItInfraWrite`; `UserDevice` has `AssetTag`, `AssignedTo`, `DeviceType`, `SerialNumber` and `Status`;
    - **IT.Infra has no file-reference client;** the last migration is `MSG040_AddMassTransitOutbox`.
  - **HR.Health:**
    - its `SeparationPartyAckConsumer` cancels the employee's active or suspended insurance cards with the marker `separation-saga:{id:N}` (evidence `health:insurance-cancelled:{n}`), and its compensation restores only the cards with that marker;
    - its hire party adds a `Draft` card;
    - `InsuranceCardsController.Create` makes a `Draft`, and `Activate` makes it active (both `HrHealthWrite`).
  - **HR.Contracts' saga** (`HR.Contracts.Infrastructure/Sagas/SeparationStateMachine.cs`):
    - `SeparationSagaOptions.MandatoryParties` has seven parties: Payroll, HR.Core, IDCard, Auth.Directory, Admin.Logistics, IT.Infra, Records.Archive. No settings file has a `Sagas` section;
    - all parties are dispatched together. `PartyTimeoutMinutes` is 30 by default (at least 1), and the timeout opens an intervention;
    - `Cancel` is accepted while waiting and in an intervention, and compensates the completed parties in reverse order;
    - `PublishFinalCompleted` sets no `SchemaVersion`.
  - **The steps:** `SeparationStep` (text, ten values; PLAN-60 added four at the end) and `SeparationChecklistDefaults` (`GovernanceFor`, `ModeFor`, `PartyFor`, `StepForParty`); `docs/fun-separation/journey-matrix.json` mirrors them. The last migrations are PLAN-61's two `SEP061_*`.
  - **The event:** `ISeparationCompleted` declares `int SchemaVersion => 3`. `EventSchemaVersion.Supports` skips a newer version with a warning. The four consumers that check it (Admin.Logistics, IDCard, IT.Infra, Auth.Directory) accept 2. `PeripheralConsumerIntegrationTests` sends 1.
  - **The party bases** (`HRManagement.ServiceDefaults/PartyAckConsumerBase.cs`): a separation party may return its evidence; a hire party may not (its evidence is `{party}:ack`).
  - **The realm:**
    - no profile's realm, and no template, gives the `directory-sync` service account any `realm-management` role;
    - the PLAN-39 acceptance export shows it with `default-roles-hrmanagement` only;
    - the manifest's user profile declares `tenant_id`, `scope_org_unit_id`, `acceptance_fixture` and `employee_id`.
  - **The acceptance stacks:**
    - they run `ASPNETCORE_ENVIRONMENT=Acceptance`, so the sync is off;
    - the prod-like overlay's `keycloak-reconcile` gives the `directory-sync` client `${ACCEPTANCE_SVC_CLIENT_SECRET}`;
    - the personas sign in with the password grant (`AcceptanceHarness.FetchPasswordGrantTokenAsync`). The demo's password grant is closed;
    - a class that changes the stack keeps its own compose list and `ComposeAsync` (`AcInt37ProductionWiringTests`, `AcOps38FirstBootTests`, `AcOps39KeycloakDataProtectionTests`);
    - `AcceptanceMessagingHelper` publishes to a stack's bus and reaches a container (`ResolveAcceptanceContainerAsync`, `RunProcessAsync`).
  - **The policies:** `HrManagementRoles.cs` names them, and `HrManagementAuthorizationExtensions.cs` registers them (`options.RolesPolicy(...)`), their roles configurable under `Authorization:Policies:{name}:Roles` (PLAN-51).
  - **The jobs:** a `BackgroundService` takes its key in `AdvisoryLockKeys` and works tenant by tenant (`PayProfileChangeActivationJob`).
  - **The tables:** a new tenant table gets its row security with `TenantRlsMigrationHelper.EnableRls` (PAY058).
  - **The metrics:** a counter reaches `/metrics` only on a meter that `OpenTelemetryExtensions` lists in its `AddMeter` call.
  - **The gateway** forwards `/api/auth-directory/{**catch-all}` and `/ui/auth-directory/{**catch-all}` unchanged.
  - **The documents:**
    - `docs/IAM_005_IDENTITY_LIFECYCLE.md`, `docs/KEYCLOAK_AND_SECRETS.md`, `docs/FUN_005_RECONCILIATION_CHECKLIST.md`, `docs/FUN_002_RECONCILIATION_CHECKLIST.md`, `docs/PROCESS_SAGAS.md`;
    - `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/MESSAGE_EVENT_MATRIX.md`;
    - the three gap studies above.
  - **STR-002:** the interim legal pack's exceptions expire on 2027-01-31, and the dashboard has warned since 2026-12-02. This plan calculates no payroll; record the date.
- **Lessons for every plan:**
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43). This plan's migrations add columns and one table, with no data change; if one ever needs one, lift `FORCE` inside it as SEP060 does, and prove it as the migrator.
  - **Testcontainers connects as a superuser,** so it cannot show a row-security defect. Prove such things as a non-superuser role.
  - **A new PostgreSQL test uses the connection strings of `PostgreSqlFixture`,** whose idle connections close after seconds. Make sure CI's Testcontainers filter picks up your new classes.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in `docker-compose.acceptance-prodlike.yml`.
  - **Personas:**
    - a persona change needs `scripts/acceptance-reset.ps1` before the first start (the personas' hash is in the seed pack's fingerprint);
    - **never write `personas.json` while an image is building** (PLAN-53 built one image again for it);
    - this plan adds no persona (P-11).
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did or did not do, and leaves nothing that changes another class's work: here, Keycloak running, every service as its compose files define it, and no asset or device left assigned to a separated copy.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - a test posts the URL and the token the page renders (PLAN-44); an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - an approval title holds no long number (PLAN-60): test names use letters;
    - **run a read-only reference check of the class's paths, fields and texts against the source before the first stack** (PLAN-57): PLAN-61's found two product defects and five test defects before any run.
  - **CI builds Release, where a nullable warning is an error** (PLAN-58's `bc4703ce`): run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure and set the limit.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation` (PLAN-53). So does an existing one that starts to write something new (PLAN-56): give it the token check, and update its clients;
    - a value whose name reads as sensitive (account, password, secret, token, national number) that flows into a log, an audit text or a stored field fails `cs/cleartext-storage-of-sensitive-information` (PLAN-55). Name things by what they are: the role snapshot is `IdpRemovedRolesJson`, never a «credential» anything, and no password or secret reaches a log;
    - a log line that writes a value built from the request or a message is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch:** a literal that looks like a key fails the check even if a later commit removes it (PLAN-56). A test's password for a copy is generated in memory, never a literal; never rewrite history after a push.
  - **The outbox guard matches a marked method by its name** (PLAN-57): two methods with one name confuse it.
  - **A consumer runs in its inbox's transaction** (MSG-040): an exception rolls back everything it saved. A status meant to survive a failure commits on the last attempt, as `PartyAckFlow` does (PLAN-40); a record meant to survive a rollback is committed on its own first.
  - **Keycloak in a test:**
    - stopping it ends every Keycloak session (they live in memory), so a refresh after the start fails;
    - take the tokens a step needs before a stop, and sign in again after the start;
    - a stopped Keycloak also stops the services' new service tokens: a step that needs one fails closed (D-S2S-4). Record which ones did.
  - **Keycloak drops an admin write of an attribute the live profile does not declare, silently** (DEMO-PAY): read a user back after writing it.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline** (PLAN-61's script defect): unroll the items before counting, and test with 0, 1 and 2.
  - **A read-only subagent cannot write files** (PLAN-61's inventories): it returns its findings, and you write them.
  - **AC-INT-37b needs the prod-like journey to have run** (PLAN-61): locally, run `journey` before the isolated classes.
  - **The machine** (P-2): the disk (PLAN-53 filled it once); its memory under a stack start (PLAN-55, PLAN-59) and with a stack up (PLAN-60); stale compiler servers; never delete build outputs while a step uses them; helpers outside the tree; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag (PLAN-50).
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`): PLAN-60 missed a stack's end for 19 minutes.
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD (PLAN-60).
  - **The server:**
    - **the GHCR path** (PLAN-58): images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop (PLAN-56's 8-minute refusal);
    - **run the older server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`** (PLAN-59: a tour that hung silently cost 39 minutes and a rerun of 27 checks);
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated** (PLAN-40, PLAN-54, PLAN-56), leaving the application containers created and not started: run the same deploy again at once. **This plan changes reconcile**: a failure there is first read in that service's log;
    - **Keycloak admin work on the demo runs in a one-off container of Keycloak's image on its network,** never inside the Keycloak container (DEMO-PAY, PLAN-61);
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan62/vps/` (PLAN-48);
    - a server check cleans up what it leaves open, and decodes a page before it compares Arabic text (PLAN-49);
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token (PLAN-55);
    - **when a plan changes what an older server check counts or who may act, that check is adapted, its meaning kept** (PLAN-58's `64dfffff`, PLAN-60's `AcWf43VpsChecks.cs`);
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce` (PLAN-58);
    - **the older server checks are 89:** PLAN-61's 84 and its 5. These fail or flicker from this machine only (PLAN-55..61, FIX-CAREERS-REF, DEMO-PAY). Record them, rerun them alone, and do not chase them:
      - `AC_POL_47_vps_the_migration…` (it reads a file lost with the formatted Windows machine);
      - `AC_POL_49`'s migration check (two policy drafts PLAN-59's checks left);
      - `AC_WF_46` (it reads a 5,000-line tail of a log that grows fast under the checks): it passes alone just after a sweep cycle;
      - `AC_OPS_39_vps_e_Keycloak…` (its `kcadm` inside the demo's Keycloak), and `AC_OPS_36e` on this machine's TLS flickers;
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
   - `docs/acceptance-plans/PLAN-62-sep-access-cutoff-clearance.md` — **the plan; it is the specification.** Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report.
   - **The gap items:**
     - `docs/FUN_002_SEPARATION_GAP_STUDY.md`: G-SEP-03, G-SEP-06 and G-SEP-13;
     - `docs/FUN_005_IDENTITY_ASSETS_IT_GAP_STUDY.md`: G-IDA-01, G-IDA-07 and G-IDA-09;
     - `docs/IAM_001_SCOPE_GAP_STUDY.md`: G-IAM-11.
2. **These reports:**
   - `reports/plan61-final-report.md` (§13, §15, §17) and its merge note; `reports/demo-pay-final-report.md` (§1, §5);
   - `reports/plan60-final-report.md` (the parties and the items);
   - `reports/plan39-final-report.md` (the realm and reconcile), `reports/plan40-final-report.md` (`PartyAckFlow`), `reports/plan42-final-report.md` (service tokens);
   - `reports/plan45-final-report.md` (the assets' loop and evidence), `reports/plan50-final-report.md` and `reports/plan52-final-report.md` (the user attributes), `reports/plan57-final-report.md` (the outbox guard).
3. **These documents:**
   - `docs/IAM_005_IDENTITY_LIFECYCLE.md`, `docs/KEYCLOAK_AND_SECRETS.md`, `docs/FUN_005_RECONCILIATION_CHECKLIST.md`, `docs/FUN_002_RECONCILIATION_CHECKLIST.md`, `docs/PROCESS_SAGAS.md`;
   - `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/MESSAGE_EVENT_MATRIX.md`;
   - the rows D-IDA-5, D-SEP-5, D-IDA-1, D-WF-1, D-51-2, D-S2S-4 and D-QA-20 of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today», and the header of `scripts/vps/add-demo-user.sh`.
5. `docs/CI_AND_TESTING.md` (the local policy) and `docs/OPS_VPS_SINGLE_HOST.md` (the GHCR path).

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, or CANDIDATE-NOTIFY's), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-61-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-61 and DEMO-PAY: the merges of `release/plan-61` and `ops/demo-payroll-cycle` are in `git log origin/main --merges --oneline -6`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included.

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only picture at the start of P8, and go on with the local phases.
5. **`gh auth status`** shows an account with push rights to `omardefdev/HRManagement` and the `repo` and `workflow` scopes (P8 starts `deploy.yml`).
6. **Today is before 2027-01-31** (STR-002), or the owner renewed the interim exceptions. This plan calculates no payroll, but the older server checks do.

## Decisions — already taken (no owner questions)

The owner accepted the plan's defaults on 2026-10-31 (the wave 1 survey; the rows of `OWNER_DECISIONS_REGISTER.md`). If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-IDA-5:** the Keycloak sync is enabled and required in `Production`, and the default role is `hr-employee` only. Readiness is red when the sync cannot work.
- **D-SEP-5 / D-IDA-1:** unreturned custody does not hold the separation:
  - its status, its access and its pay end on its date;
  - the open items keep the clearance open, and (PLAN-64) hold the settlement's payment until they are returned, or a loss or charge is decided.
- **The sessions' end:** at once, when the party runs; a daily reconciliation disables again any drift.
- **D-WF-1:** every decision that ends a person's service passes an approval on the server (PLAN-60's chains, unchanged here).
- **D-51-2:** the module's two policies and their configurable roles; a new named policy only where the plan names one (`AuthDirectory.LeaverReconcile`).
- **D-S2S-4:** a check that cannot answer refuses.
- **D-QA-20:** the evidence of record is the PR run's artifact.

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-62-sep-access-cutoff-clearance` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-61-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #64, its run, its merge commit), and say so;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first, as PLAN-54..61 did;<br>&nbsp;&nbsp;– then delete `docs/plan-61-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Never commit another task's prompt or progress file,** and never touch `fix/candidate-notifications` or its files.<br>• **One plan at a time:** no locks and no second clone. |
| P-2 | **The machine (Linux): awake, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan62 --why="PLAN-62" sleep infinity`, detached. Record its PID in `artifacts/plan62/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache. Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers (`hrm-keycloak` among them).<br>• **The disk:** read `df -h /` and `docker system df` before every image build and every stack start.<br>&nbsp;&nbsp;– Build an image only with at least 12 GB free. Below that, prune this repository's build cache and remove this plan's unused images first;<br>&nbsp;&nbsp;– a watch that stops a build near 2 GB free stops it **by its PID**;<br>&nbsp;&nbsp;– if 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line — the owner frees space.<br>• **The memory, before a stack start:**<br>&nbsp;&nbsp;– nothing heavy beside it: no build, no test host, no browser, no idle stack of this repository;<br>&nbsp;&nbsp;– read `uptime` and `free -m` first, and start only when the load is below the number of CPUs;<br>&nbsp;&nbsp;– a start that fails from the load (a health check timing out, a 401 during the identity sync, a segfault) is retried after the load falls, three times at most, each failure and its cause recorded;<br>&nbsp;&nbsp;– no unit or solution build while a stack is up.<br>• **The images:** one service at a time from the local base images (`acceptance-up.ps1 -UseLocalBaseImages`, and the helpers PLAN-53..61 kept outside the tree).<br>&nbsp;&nbsp;– This plan changes ServiceDefaults (the party bases), MessageContracts (three events), Auth.Directory, Admin.Logistics, IT.Infra, HR.Contracts and HR.Health (four migrations), the realm's files, `reconcile.sh` and the tests;<br>&nbsp;&nbsp;– build every service image once from this tree, and **the migrator image** through `docker compose build`;<br>&nbsp;&nbsp;– Keycloak's image is the stock one: its realm is rendered (`scripts/prepare-keycloak-import.ps1 -Profile Acceptance`) after P2 and after any change to the realm's files, before the next stack start;<br>&nbsp;&nbsp;– then rebuild only the images a fix reaches. Never commit a helper.<br>• **One heavy job at a time:** never an image build beside a host test run or a browser check.<br>• **After an image build,** check that every service image and the migrator were rebuilt from this tree. A failed build leaves stale images, and a `-NoBuild` run on them proves nothing.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers off (see «Where things stand»), naming each step not run and why. |
| P-3 | **The baseline (plan 0.2–0.4),** into `reports/plan62-baseline.md`.<br>• **0.2:** the build, and the plan's filter `PartyAck\|SeparationCompleted\|Keycloak\|Iam005\|Fun005\|Sep060` on the unit and integration projects, green or each failure recorded.<br>• **0.3, the sync client:**<br>&nbsp;&nbsp;– in the realm rendered for each profile, and on a fresh prod-like stack: the `directory-sync` client, and its service account's `realm-management` roles (expected: none; this plan adds them, P-7);<br>&nbsp;&nbsp;– the user profile's declared attributes on that stack.<br>• **0.3 on the demo, read-only** (a one-off container of Keycloak's image on its network, the admin's credentials taken by name, never printed):<br>&nbsp;&nbsp;– the same two readings;<br>&nbsp;&nbsp;– `KEYCLOAK_DIRECTORY_SYNC_SECRET` present and non-empty in `/opt/hrm/shared/.env`, checked by name with a count, its value never read into the session;<br>&nbsp;&nbsp;– a client-credentials token for `directory-sync` from inside that container, the secret passed through a private file (600) and the token itself never printed: proof that the secret and the client match.<br>• **0.4, the data, on the fresh prod-like stack and on the demo (read-only):**<br>&nbsp;&nbsp;– accounts with no `KeycloakUserId`, by `IsActive` and by whether they have an employee;<br>&nbsp;&nbsp;– inactive local accounts whose Keycloak user is enabled;<br>&nbsp;&nbsp;– assignments with `ReturnedAt` but not `Returned` (the old party's), and devices detached by a separation (IT's marker tickets);<br>&nbsp;&nbsp;– active insurance cards of employees in a terminal status;<br>&nbsp;&nbsp;– the separation records by status.<br>• **The paths:** every test, helper and server check that executes a separation or hires through the hire saga, and every assertion on a party's evidence, on the parties' list or on the items' count (P-13 adapts them).<br>• **The reconciliation's prediction:**<br>&nbsp;&nbsp;– on the stack and on the demo, which accounts the reconciliation (P-5) would look at, and which Keycloak users it would disable — expected none on the demo;<br>&nbsp;&nbsp;– an administrator, `hradmin` or an `e2e-*` user among them: Stop. |
| P-4 | **The leaver's cut-off in Keycloak (plan §1).**<br>• **`AuthUser`'s fields** and `<ts>_SEP062_IdentityLifecycle` (no byte order mark):<br>&nbsp;&nbsp;– `IdpProvisioningStatus` (`Pending`, `Succeeded`, `Failed`; empty for an account from before this plan) and `IdpProvisioningError`, `IdpProvisionedAt`;<br>&nbsp;&nbsp;– `IdpDisabledAt`, `IdpDisabledBySeparationId`, `IdpRemovedRolesJson`;<br>&nbsp;&nbsp;– all nullable: no data change, and the previous tag runs beside them.<br>• **The client** (`IKeycloakUserProvisioningService`, `KeycloakUserProvisioningService`):<br>&nbsp;&nbsp;– new calls: `FindUserIdByUsernameAsync` (exact); `GetUserAsync` (enabled, attributes); `GetRealmRolesAsync`; `RemoveRealmRolesAsync`;<br>&nbsp;&nbsp;– `LogoutAsync` (public; today's `TryRevokeUserSessionsAsync` is private); `RevokeOfflineSessionsAsync` (each client's consent removed); `CountSessionsAsync` (online and offline);<br>&nbsp;&nbsp;– the result names its outcome (`Succeeded`, `Disabled`, `NotFound`, `Failed`) instead of two flags;<br>&nbsp;&nbsp;– today's callers (`TransferExecutedConsumer`, `SecondmentExecutedConsumer`, `AuthUsersController`) keep their meaning.<br>• **`IdentityLeaverService.CutOffAsync(employeeId, separationRecordId?)`** (`Auth.Directory.Infrastructure/Services/`), for every account of the employee:<br>&nbsp;&nbsp;– **the link:** an account with no `KeycloakUserId` is linked by its own username (exact; `u_{employeeId:N}` for a provisioned one), only when that Keycloak user's `employee_id` is the employee's. A user without that attribute, or with another, is left and listed;<br>&nbsp;&nbsp;– **an account already disabled in Keycloak** is left as it is: no role taken, no id of this separation. The evidence counts it;<br>&nbsp;&nbsp;– **an enabled one:** the realm roles read, and their snapshot **committed on its own before the first change in Keycloak**, with `IdpDisabledBySeparationId`. A retry, or the party's rollback to its savepoint, must never lose it; a retry for the same separation reuses the snapshot, never overwrites it;<br>&nbsp;&nbsp;– then every realm role removed but `default-roles-*`, `enabled=false` (the user's attributes kept), the logout, the offline sessions revoked;<br>&nbsp;&nbsp;– then **confirmed** (rule 1): the user reads `enabled=false` and has no session, online or offline. Only then are `IdpDisabledAt` and `IsActive=false` saved;<br>&nbsp;&nbsp;– **no account at all**, locally or in Keycloak under `u_{employeeId:N}` with the employee's `employee_id`: evidence `auth:no-account` (rule 2);<br>&nbsp;&nbsp;– **a local account with no Keycloak user:** deactivated locally, evidence `auth:no-idp-user:{n}`, listed by the drift report;<br>&nbsp;&nbsp;– **idempotent:** `IdpDisabledAt` set and the user disabled in Keycloak → nothing.<br>• **Failures** (rule 3), each with an Arabic message naming its cause (as «تعذّر تعطيل حساب الدخول في Keycloak: …»):<br>&nbsp;&nbsp;– an HTTP error or a timeout is transient: the party's retries come first;<br>&nbsp;&nbsp;– a 401 or a 403 from the admin client, a user that stays enabled, or the sync disabled while `Required=true` are not transient.<br>• **`Keycloak:DirectorySync:Required`** (false by default; true in Production and on the prod-like stack, P-6). With `Required=false` and the sync disabled, the cut-off deactivates the local accounts with the evidence `auth:local-only:{n}`, so Development, the lab stack and the E2E job keep their journeys.<br>• **Rule 4:** nothing reads `AuthUser.IsActive` to let anyone in; Keycloak is the source. Ending the sessions closes the access at the first token refresh; the session and token lifetimes are IAM's (wave 2). |
| P-5 | **The party, its compensation, the safety nets and the daily reconciliation (plan §1).**<br>• **`SeparationPartyAckConsumer` (Auth)** runs `CutOffAsync`, with the evidence `auth:idp-disabled:{n}` (and the counts of `no-account`, `already-disabled` and `no-idp-user` when there are any).<br>&nbsp;&nbsp;– A failure faults through `PartyAckFlow`, transient ones retried first;<br>&nbsp;&nbsp;– the record then waits in `AwaitingIntervention`, and no `ISeparationCompleted` goes out.<br>• **Its compensation** re-enables **only** the accounts whose `IdpDisabledBySeparationId` is this separation:<br>&nbsp;&nbsp;– `enabled=true`, the snapshot's roles given back exactly, `IsActive=true`, the fields cleared;<br>&nbsp;&nbsp;– any other disabled account stays disabled.<br>• **The two safety nets** (Auth.Directory's `SeparationCompletedConsumer` and `EmployeeStatusChangedConsumer`):<br>&nbsp;&nbsp;– their condition is `IdpDisabledAt == null`, not the local flag, then `CutOffAsync` (with the event's `SeparationRecordId`; none for a status change);<br>&nbsp;&nbsp;– a failure is retried by the bus and, at its last attempt, left to the reconciliation (counted), never taken as done;<br>&nbsp;&nbsp;– a status change never re-enables an account a separation disabled (PLAN-63's rehire); one a suspension disabled comes back when the suspension ends, as today.<br>• **`IdentityLeaverReconciliationJob`** (`Auth.Directory.Infrastructure/Services/`, registered in `Program.cs`):<br>&nbsp;&nbsp;– **when:** daily, one run at a time (a new key in `AdvisoryLockKeys`), each tenant in its own context, as `PayProfileChangeActivationJob` runs;<br>&nbsp;&nbsp;– **and on demand:** `POST api/auth-directory/admin/leaver-reconcile` (antiforgery, with its antiforgery GET), for the caller's agency, under a new policy `AuthDirectory.LeaverReconcile` (roles from `Authorization:Policies:AuthDirectory.LeaverReconcile:Roles`, by default `hr-admin` and `auth-directory`), registered as the others are;<br>&nbsp;&nbsp;– **what it looks at:** the accounts of an employee that are `IsActive=false` with `IdpDisabledAt` empty, and those with `IdpDisabledAt` set whose Keycloak user is enabled. It disables them again (`CutOffAsync`, no separation id);<br>&nbsp;&nbsp;– **never** an account with no employee, or a username in `Keycloak:DirectorySync:ReconcileExcludedUsernames` (the acceptance stack's intentionally disabled personas);<br>&nbsp;&nbsp;– **an account with no Keycloak user is no drift:** it is listed, not counted, and never created;<br>&nbsp;&nbsp;– **the counter** `identity_leaver_drift_total` (on a meter `OpenTelemetryExtensions` exports) counts each leaver found enabled;<br>&nbsp;&nbsp;– **the list:** the users' screen shows «حسابات منفصلين تحتاج معالجة» — what the run could not fix, and the accounts with no Keycloak user.<br>• **`GET api/auth-directory/admin/identity-drift`** (the same policy, read-only): the accounts with no `KeycloakUserId`, by state; the local leavers enabled in Keycloak; the failed provisionings. It is what `sep062-identity-drift-report.ps1` prints (P-15). |
| P-6 | **Provisioning at hire, the default role, and readiness (plan §2).**<br>• **`IdentityProvisioningService.EnsureAsync(authUser)`** (`Auth.Directory.Infrastructure/Services/`):<br>&nbsp;&nbsp;– it creates the Keycloak user, or links an existing one: a 409 → the user found by its username, with the employee's `employee_id`;<br>&nbsp;&nbsp;– it gives it `Keycloak:DirectorySync:DefaultRealmRoles`;<br>&nbsp;&nbsp;– it **reads the user back** and confirms `employee_id` and `tenant_id` (and `scope_org_unit_id` when given). A lost attribute is a failed provisioning with its message, never a success (P-7);<br>&nbsp;&nbsp;– then it sets `IdpProvisioningStatus`, `IdpProvisioningError`, `IdpProvisionedAt` and `KeycloakUserId`. The attributes keep the token mapper's names (PLAN-50).<br>• **`EmployeeCreatedConsumer`:**<br>&nbsp;&nbsp;– it creates the account `Pending` and calls `EnsureAsync`. A later delivery continues until `Succeeded`: no early exit;<br>&nbsp;&nbsp;– it ends as `PartyAckFlow` ends a party: a transient failure with retries left rethrows; the last attempt, or a failure that is not transient, saves `Failed` with its message and returns, so the status commits with the inbox receipt;<br>&nbsp;&nbsp;– with `Required=false` and the sync disabled: `Pending` stays, and nothing is thrown.<br>• **`AuthUsersController`:**<br>&nbsp;&nbsp;– `RetryProvision` (new; `AuthDirectoryWrite`, antiforgery) and `SyncFromKeycloak` call `EnsureAsync`;<br>&nbsp;&nbsp;– a disabled sync answers «المزامنة مع Keycloak معطّلة», never «تمت مزامنة المستخدم»;<br>&nbsp;&nbsp;– the list shows «فشل التزويد»: the failed accounts, their error and the retry.<br>• **The hire party (Auth):**<br>&nbsp;&nbsp;– `IdpProvisioningStatus=Succeeded` and a `KeycloakUserId` → the evidence `auth:kc:{KeycloakUserId}`;<br>&nbsp;&nbsp;– `Pending`, or no account yet, is transient, so the party's retries wait for `IEmployeeCreated`; `Failed` faults;<br>&nbsp;&nbsp;– with `Required=false` and the sync disabled: the local account, the evidence `auth:sync-off`;<br>&nbsp;&nbsp;– `HirePartyAckConsumerBase` gains an evidence override; the other parties' overrides do not change.<br>• **The default role:** `DefaultRealmRoles: ["hr-employee"]`. A start-up check refuses a role outside `Keycloak:DirectorySync:AllowedDefaultRoles` (by default `["hr-employee"]`).<br>• **Production** (`Auth.Directory.Web/appsettings.Production.json`): `Keycloak:DirectorySync:Enabled=true`, `Required=true`, `AdminClientId=directory-sync`. The secret comes from the environment, as today (`docker-compose.production.yml`), and `ProductionConfigurationGuard` still requires a real one.<br>• **The prod-like stack** (`docker-compose.acceptance-prodlike.yml`, `auth-directory-web`): the same three, and the secret `${ACCEPTANCE_SVC_CLIENT_SECRET}` — the value `keycloak-reconcile` gives the client there. A comment says it mirrors Production.<br>• **`KeycloakDirectorySyncHealthCheck`** (`Auth.Directory.Infrastructure/Health/`, in `/health/ready`):<br>&nbsp;&nbsp;– with `Required=true`, the sync disabled, no client token, or a users query refused (`query-users`) → `Unhealthy`, with its reason;<br>&nbsp;&nbsp;– its answer is kept for 60 seconds, so the probes do not load Keycloak. |
| P-7 | **The realm: the sync client's admin roles, and the live realm's declared attributes.**<br>• **`docker/keycloak/realm-manifest.json`:** the `directory-sync` client's service account gets exactly `realm-management`'s `manage-users`, `view-users` and `query-users`.<br>• **`scripts/keycloak/render-realm.ps1`** renders them into every profile's realm (the service account's user entry, with its client roles). The Local template (`docker/keycloak/realm-hrmanagement-dev.template.json`) gets the same, so Development's enabled sync works.<br>• **`deploy/keycloak/reconcile.sh`** learns two narrow changes, both written into its header:<br>&nbsp;&nbsp;– it grants the `directory-sync` service account those three roles when it lacks them. This is the one role mapping it touches: it removes none, and touches no other user;<br>&nbsp;&nbsp;– it adds to the live realm's user profile the manifest's declared attributes it lacks (`tenant_id`, `scope_org_unit_id`, `employee_id`), with the manifest's permissions. It changes or removes none;<br>&nbsp;&nbsp;– `--check` reports both; a second run prints «reconcile: 0 changes»; no secret is ever printed.<br>• **`Ops039KeycloakRealmImportTests`** (Keycloak in a container):<br>&nbsp;&nbsp;– the import has the three roles;<br>&nbsp;&nbsp;– reconcile on a realm without them, and with a profile lacking `tenant_id`, adds them, then changes nothing;<br>&nbsp;&nbsp;– a user provisioned by the service keeps its three attributes. |
| P-8 | **The clearance in Admin.Logistics and IT.Infra (plan §3).**<br>• **The contracts** (`HRManagement.MessageContracts/Events/`):<br>&nbsp;&nbsp;– `ISeparationClearanceItemsReported`: `SeparationRecordId`, `EmployeeId`, `Service`, the tenant, and `Items[]` (`ItemType`, `ItemRef`, `Description`, `IsPrivileged`);<br>&nbsp;&nbsp;– `ISeparationClearanceItemClosed`: `SeparationRecordId`, `Service`, `ItemRef`, `Resolution` (`Returned`, `Lost`, `WrittenOff`, `Withdrawn`), `EvidenceRef`, `ClosedByUserId`, `LiabilityAmount?`;<br>&nbsp;&nbsp;– `ISeparationClearanceStatusChanged` (P-9);<br>&nbsp;&nbsp;– their rows in `docs/EVENT_PUBLISHER_INVENTORY.md` (R4) and `docs/MESSAGE_EVENT_MATRIX.md`; each published through its service's outbox, a controller's before its save (PLAN-57's guard).<br>• **Admin.Logistics' party:**<br>&nbsp;&nbsp;– no `ReturnedAt` and no asset status change;<br>&nbsp;&nbsp;– each open assignment of the leaver gets `PendingSeparationRecordId`;<br>&nbsp;&nbsp;– the report goes out, empty or not, then the acknowledgement `admin-logistics:open={n}` or `admin-logistics:clear`;<br>&nbsp;&nbsp;– its compensation clears only this separation's marks, and closes its items as `Withdrawn`.<br>• **Its safety net** (`SeparationCompletedConsumer`): no more return. An open assignment of the employee without a mark is marked and reported.<br>• **The closures:**<br>&nbsp;&nbsp;– `AssetsController.ReturnAssignment` (about `:641`; its evidence rule for a privileged asset about `:673`, unchanged) publishes `Returned`, with the evidence, for a marked assignment;<br>&nbsp;&nbsp;– `AssetLossApprovedConsumer` publishes `Lost` (`WrittenOff` for `DamagedBeyondRepair`), with the loss report's reference and the asset's `Value`.<br>• **IT.Infra's party:**<br>&nbsp;&nbsp;– the permissions' revocation stays;<br>&nbsp;&nbsp;– a device is no longer detached: `UserDevice.PendingSeparationRecordId` and the report, then `it-infra:perm={p}:open={n}` (or `:clear`);<br>&nbsp;&nbsp;– its safety net marks and reports in the same way (its ticket marker stays);<br>&nbsp;&nbsp;– its compensation clears its marks and withdraws its items; the permissions are restored as today.<br>• **`UserDevicesController.ReturnFromLeaver`** (`IT.Infra.Web`):<br>&nbsp;&nbsp;– a POST, `ItInfraWrite` (D-51-2), antiforgery, within the device's tenant;<br>&nbsp;&nbsp;– an evidence reference is required (a new `ReturnEvidenceRef`);<br>&nbsp;&nbsp;– it sets `AssignedTo=null`, clears the mark and publishes `Returned`;<br>&nbsp;&nbsp;– the device's page shows the action while the device is marked.<br>• **The two migrations** `<ts>_SEP062_AssetPendingSeparation` and `<ts>_SEP062_DevicePendingSeparation`: nullable columns, and the device's evidence reference; no data change.<br>• **Rule 1:** no consumer changes an asset's or a device's status or return date. Only its owner's path closes an item, with its evidence. |
| P-9 | **The clearance in HR.Contracts (plan §3).**<br>• **`SeparationClearanceItem`** (`HR.Contracts.Domain/Entities/`) and `<ts>_SEP062_ClearanceItems`:<br>&nbsp;&nbsp;– the record, the service, the item's type, reference and description, `IsPrivileged`;<br>&nbsp;&nbsp;– its status (`Open`, `Closed`, `Withdrawn`), its resolution, evidence, closer and amount, the times;<br>&nbsp;&nbsp;– a unique index on `(SeparationRecordId, Service, ItemRef)`; the tenant column and row security (`TenantRlsMigrationHelper.EnableRls`);<br>&nbsp;&nbsp;– and `SeparationRecord.ClearanceStatus` (`NotStarted`, `Open`, `Closed`; default `NotStarted`).<br>• **`SeparationClearanceConsumer`** (`HR.Contracts.Infrastructure/Consumers/`):<br>&nbsp;&nbsp;– it takes the report and the closure in any order, any number of times: the first event of either makes the row, the other completes it;<br>&nbsp;&nbsp;– a closure never reopens; a concurrent duplicate meets the index and is a no-op;<br>&nbsp;&nbsp;– it records which clearance services reported (Admin.Logistics, IT.Infra).<br>• **The status:**<br>&nbsp;&nbsp;– `NotStarted` until a report;<br>&nbsp;&nbsp;– `Closed` when both services reported and every item is `Closed` or `Withdrawn` — no item at all included;<br>&nbsp;&nbsp;– `Open` otherwise;<br>&nbsp;&nbsp;– a change publishes `ISeparationClearanceStatusChanged` (the record, the employee, the status, the open count) through the outbox; PLAN-64 consumes it.<br>• **PLAN-60's rule changes for two items:**<br>&nbsp;&nbsp;– `AssetsReturned` and `ItAccessRevoked` complete when every item of their service is closed or withdrawn, not on the acknowledgement alone;<br>&nbsp;&nbsp;– an acknowledgement with `open={n>0}` leaves its item open, with «بنود مفتوحة: n»;<br>&nbsp;&nbsp;– `SeparationSagaFinalizedConsumer` completes every other acknowledged item, and **still completes the record** (D-SEP-5): `Completed` now means every mandatory party acknowledged, and the clearance is shown apart;<br>&nbsp;&nbsp;– the other items keep PLAN-60's rule.<br>• **The record's page** (`Views/SeparationRecords/Details.cshtml`):<br>&nbsp;&nbsp;– a «براءة الذمة» table: the item, its service, its status, its evidence, and a link to the owning service's page;<br>&nbsp;&nbsp;– the clearance's state;<br>&nbsp;&nbsp;– HR reads it: there is no action to close or exempt an item (rule 4).<br>• **Rules 2 and 3:** as above; the separation completes on its date, with the clearance open. |
| P-10 | **HR.Health as a party, and the event's version (plan §4).**<br>• **The parties:** `ProcessParties.Health` in `SeparationSagaOptions.MandatoryParties`, and the list written out in `HR.Contracts.Web/appsettings.json` (`Sagas:Separation:MandatoryParties`, all eight). A saga already running keeps the list it started with.<br>• **`SeparationStep.InsuranceClosed`** («إلغاء التأمين»), added at the end:<br>&nbsp;&nbsp;– `PartyAck`; the party `HR.Health`; owner role `hr-health`, with its SLA;<br>&nbsp;&nbsp;– `docs/fun-separation/journey-matrix.json` and the templates follow;<br>&nbsp;&nbsp;– a record from before this plan has no such item, and its Health acknowledgement completes nothing.<br>• **The version:** `PublishFinalCompleted` sets `SchemaVersion = 3`, and the four consumers (Admin.Logistics, IDCard, IT.Infra, Auth.Directory) accept `supportedMax: 3`.<br>• **`Sep062SeparationCompletedVersionTests`** (`IntegrationTests`):<br>&nbsp;&nbsp;– the real `SeparationStateMachine` in MassTransit's test harness, driven to `ISeparationCompleted`;<br>&nbsp;&nbsp;– a real consumer reads `SchemaVersion` 3 and does not skip it;<br>&nbsp;&nbsp;– it settles the study's «يحتاج تحقق» (what an interface's default does on the wire), and the report says what it found.<br>• **`PeripheralConsumerIntegrationTests`** sends `SchemaVersion = 3`, as the saga does. |
| P-11 | **The leaver fixture; no new persona.**<br>• **`AcceptanceLeaverFixture`** learns options per scenario, each made on the products' own screens, by the people who own them:<br>&nbsp;&nbsp;– **the account:** on the prod-like stack, the copy's Keycloak user comes from provisioning (`Employees/Create` → `IEmployeeCreated`). The fixture waits for `Succeeded`, then sets a password generated in memory through the admin API, with the `directory-sync` client and its secret from `AcceptanceHarness.ResolveServiceClientSecret`. Neither is printed or written;<br>&nbsp;&nbsp;– **the custody:** a privileged asset (`Assets/Create`, `a-logistics-maker`) assigned to the copy. Its approval, when the policy asks for one, is completed as `AcWf45AssetApprovalLoopTests` completes it;<br>&nbsp;&nbsp;– **the device:** `UserDevices/Create` (`a-it`), assigned to the copy;<br>&nbsp;&nbsp;– **the insurance:** a card created and activated (`InsuranceCards/Create`, `Activate`; `a-health`).<br>• **«`a-leaver-sec`» is a second copy, not a persona:** its own account is disabled for security on `AuthUsers/Edit` (`a-directory-checker`, `hr-admin`; with the sync on, the page disables the user in Keycloak) before its separation. `personas.json` stays at 73 (`DATA-AUTH` 73).<br>• **The templates are never changed** (AC-SEP-60's fingerprints). A copy's assets and devices end returned; a copy's Keycloak user ends disabled. |
| P-12 | **AC-SEP-62a..h** (`AcSep62AccessClearanceTests`; `[RequiredAcceptance]`; the eight evidence elements; a new copy per scenario; nothing left open; repeatable on one stack). **Keycloak, and every service it recreates or stops, are back as their compose files define them at the end, whatever happened.** A scenario may share one copy's execution with another when each keeps its own evidence.<br>• **a (the cut-off):**<br>&nbsp;&nbsp;– the copy, with its account, signs in twice: a password grant, and a cookie session through the gateway (the code flow that `AcOps36VpsBootTests.SignInAsync` drives);<br>&nbsp;&nbsp;– its separation (`Termination`, effective today) is approved, decided and executed on PLAN-60's path;<br>&nbsp;&nbsp;– within two minutes: the Keycloak user `enabled=false`, no realm role but `default-roles-*`, no session online or offline, `IdpDisabledAt` set, the party's evidence;<br>&nbsp;&nbsp;– a password grant is refused; the refresh token from before is refused at its first use; the cookie session is refused at its first token refresh, the time from the cut-off recorded.<br>• **b (Keycloak down):**<br>&nbsp;&nbsp;– Keycloak stopped right before the execution, after the decision, whose calls leave the services' tokens cached (a step that cannot get one is recorded, not hidden);<br>&nbsp;&nbsp;– the Auth party `Faulted` with its message, the record `AwaitingIntervention`, no `ISeparationCompleted` (HR.Core's status unchanged);<br>&nbsp;&nbsp;– Keycloak started and healthy, the intervention resumed (`POST api/process-interventions/{id}/resume`) → the party completes and the record is `Completed`.<br>• **c (the sync off while required):**<br>&nbsp;&nbsp;– `auth-directory-web` recreated with `Keycloak__DirectorySync__Enabled=false` (an overlay file; `Required=true` from the prod-like file) → `/health/ready` unhealthy, with the sync's reason;<br>&nbsp;&nbsp;– a copy's execution → the Auth party `Faulted`, its message naming the disabled sync;<br>&nbsp;&nbsp;– the service recreated as it was and healthy, the intervention resumed → `Completed`.<br>• **d (the hire):**<br>&nbsp;&nbsp;– a hire through the hire saga (as AC-HCM-29 hires) → the Keycloak user linked by `KeycloakUserId`, with `hr-employee` and `default-roles-*` only and its three attributes; the hire party's evidence `auth:kc:<id>`;<br>&nbsp;&nbsp;– **negative:** Keycloak stopped at the hire, after the steps before it, as in b → the account `Failed` in «فشل التزويد», the hire saga waiting in its intervention;<br>&nbsp;&nbsp;– then Keycloak back, `RetryProvision` (`a-directory-maker`) → `Succeeded`, the intervention resumed → the hire completes.<br>• **e (the clearance):**<br>&nbsp;&nbsp;– the copy, with a privileged asset and a device, executed → the record `Completed`; the clearance `Open` with two items; the asset still `InUse` and its assignment open; the device still assigned;<br>&nbsp;&nbsp;– `a-contracts-checker` finds no action to close an item: none on the page, and a POST to a guessed path refused;<br>&nbsp;&nbsp;– `a-logistics-maker`'s return without evidence → refused; with evidence → the item closed;<br>&nbsp;&nbsp;– `a-it`'s `ReturnFromLeaver` with its reference → closed;<br>&nbsp;&nbsp;– → the clearance `Closed`, `AssetsReturned` and `ItAccessRevoked` completed, `ISeparationClearanceStatusChanged` published.<br>• **f (the insurance):** the copy's active card, executed → cancelled with the marker `separation-saga:{id:N}`, and `InsuranceClosed` completed with the party's evidence.<br>• **g (the compensation):**<br>&nbsp;&nbsp;– `hr-contracts-web` recreated with `Sagas__Separation__PartyTimeoutMinutes=1` (an overlay file), and `hr-health-web` stopped;<br>&nbsp;&nbsp;– two copies executed: one with its account enabled, the other («a-leaver-sec») with its account disabled for security beforehand (P-11);<br>&nbsp;&nbsp;– the Auth party completes for both; the saga times out into its intervention; both are cancelled through it (`POST api/process-interventions/{id}/cancel`, with a reason);<br>&nbsp;&nbsp;– → the first account enabled again, with its roles exactly and its attributes (a new token carries `employee_id`); the second stays disabled;<br>&nbsp;&nbsp;– then `hr-health-web` started and `hr-contracts-web` recreated as it was; what Health's held command did is recorded (PLAN-63).<br>• **h (the reconciliation):**<br>&nbsp;&nbsp;– after a cut-off, the user enabled again by hand in Keycloak (the admin API);<br>&nbsp;&nbsp;– `POST api/auth-directory/admin/leaver-reconcile` (`a-directory-maker`) → disabled again; `identity_leaver_drift_total` rose by one (read inside `auth-directory-web` with `docker exec`, as `AcWf46VpsChecks.cs` reads a counter);<br>&nbsp;&nbsp;– **negative:** `a-contracts-maker`'s call → 403.<br>• **The class leaves** Keycloak running, no service recreated or stopped, no instance or intervention open, and no asset or device assigned to a copy. |
| P-13 | **What this plan changes for older tests and checks** (each adapted with its meaning kept; a test whose premise flipped changes, with its reason in the report).<br>• **The eighth party and its item:**<br>&nbsp;&nbsp;– the tests that count parties or items follow (`Sep060DecisionAndChecklistTests.cs`, `Fun002SeparationJourneyTests.cs`, `Sep060ExecutionTests`, and the integration saga tests that set their own parties);<br>&nbsp;&nbsp;– an executed separation now waits for HR.Health as well.<br>• **The evidence:** the expectations of `auth:disabled`, `admin-logistics:returned:*` and `it-infra:detach:*` move to the new evidence; their meaning (the party acknowledged) is kept.<br>• **The clearance:** a test that expected the custody returned, or the device detached, by the separation now expects the item reported and open. G-SEP-06's premise flipped; the report says so.<br>• **AC-SEP-60:** its executed copies have no custody or device, so their clearance is `Closed` with no item and every item completes, as before; its item counts include `InsuranceClosed`.<br>• **The hire journeys:** on the prod-like stack (`RecruitmentToHireJourneyProdLikeE2ETests`, AC-HCM-25, AC-HCM-29..31) they now wait for a real Keycloak account; on the lab stack they take the best-effort path.<br>• **Auth.Directory's tests:** `Iam005LifecycleTests`, `Fun005IdentityAssetsItTests.cs`, `SeparationCompletedConsumerTests`, `AdditionalConsumerIntegrationTests`, `MassTransitConsumerTests` and `PeripheralConsumerIntegrationTests` follow the version, the evidence and the default role.<br>• **The guards:** `OutboxPublishOrderingArchitectureTests` (the three events), `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `ModuleOverridesAreDeclaredTests` (the new policy), `InterfaceTextGuardTests`, `ProductionWiringMatrixTests`, `Ops039KeycloakRealmImportTests`, `CiStepsParityTests`, the TEN-002 tests (the new table).<br>• **The server checks:** a check that read the sync as disabled, the default role `hr-core`, or the parties' list reads the new state, its meaning kept. |
| P-14 | **CI placement and local testing.**<br>• **`tests/acceptance/ci-scope.json`:** `AcSep62AccessClearanceTests` in `prodLike[]`, `required: true`, in the `isolated` group (it stops Keycloak and recreates services). `ac-ownership.json`: `AC-SEP-62` (PLAN-62, `provesClaim: true`, its reason).<br>• **If its measured time would push the `prodlike` job past 60 minutes,** it runs in a stage job of its own instead, on its own stack (a group `identity`), as `pol49` and `leastpriv` do. Then `ci-scope.json`, the matrix of `ci.yml`, `CiStepsParityTests` and `prodlike-final`'s wait follow.<br>• **The job's limit** follows QA-066's rule: the local measurement first, then the PR's first run, about 1.5 times the measured duration.<br>• **The new PostgreSQL classes** carry `Category=Testcontainers`, so that CI's filter runs them.<br>• **Local testing** (the owner's rule of 2026-11-06): only what this plan touches; the full suite runs once in CI.<br>• **A fresh prod-like stack** (the realm rendered, `scripts/acceptance-reset.ps1`, then `scripts/acceptance-up.ps1 -Profile ProdLike -UseLocalBaseImages -NoBuild`), under `RUN_ACCEPTANCE=true` and `ACCEPTANCE_REQUIRE_ALL=true`:<br>&nbsp;&nbsp;– the migrations' counts and the readiness of `auth-directory-web` against P-3;<br>&nbsp;&nbsp;– the `journey` group first;<br>&nbsp;&nbsp;– `AcSep62AccessClearanceTests` alone, then **again alone on the same stack**;<br>&nbsp;&nbsp;– then the `main` group; then each class of `isolated` alone; then the `s2s42` group with its overlays and recreated services;<br>&nbsp;&nbsp;– `scripts/acceptance-evidence-summarize.ps1`, then `down -v`.<br>• **`leastpriv`** (four migrations): `AcOps38FirstBootTests` and `AcTen48LeastPrivilegeTests`.<br>• **The lab stack's `journey` and `main` groups:** the parties' best-effort path is theirs.<br>• **E2E:** in CI only.<br>• **Then** the seeded counts of `scripts/acceptance-verify.ps1` by psql (`DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-15 | **Scripts.**<br>• Every new or changed `.ps1` is ASCII-only, 5.1-compatible in syntax, and runs here with `pwsh -NoProfile -File …`.<br>• **`scripts/sep062-validate.ps1`** has a `-SelfTest` with planted defects, as `sep061-validate.ps1` does. It checks at least:<br>&nbsp;&nbsp;– the class required in its group, with `[RequiredAcceptance]`;<br>&nbsp;&nbsp;– no consumer of Admin.Logistics or IT.Infra sets `ReturnedAt`, an asset's status, or a device's `AssignedTo`;<br>&nbsp;&nbsp;– Auth's party calls `CutOffAsync`, and its compensation filters on `IdpDisabledBySeparationId`;<br>&nbsp;&nbsp;– Production's settings say `Enabled` and `Required` true and the default role `hr-employee`, and the prod-like file mirrors them;<br>&nbsp;&nbsp;– the saga sets `SchemaVersion = 3`, and the four consumers accept 3;<br>&nbsp;&nbsp;– HR.Health is in the parties, in the code and in the settings; `InsuranceClosed` is the enum's last value;<br>&nbsp;&nbsp;– `reconcile.sh` grants no role but the three, to no account but `directory-sync`'s;<br>&nbsp;&nbsp;– the four migrations exist, without a byte order mark;<br>&nbsp;&nbsp;– the three events are in the inventory;<br>&nbsp;&nbsp;– the tests take the sync secret only from `ResolveServiceClientSecret`.<br>• **`scripts/sep062-identity-drift-report.ps1`:**<br>&nbsp;&nbsp;– it prints `GET api/auth-directory/admin/identity-drift`, read-only;<br>&nbsp;&nbsp;– it signs in with a session's cookie or a bearer token (the demo's password grant is closed);<br>&nbsp;&nbsp;– it unrolls the lists (tested with 0, 1 and 2 items), and never prints a secret. |
| P-16 | **The documents** (the plan's Deliverables).<br>• `docs/IAM_005_IDENTITY_LIFECYCLE.md`: the real cut-off, the compensation, the reconciliation, the provisioning.<br>• `docs/KEYCLOAK_AND_SECRETS.md`: the sync required in Production, its secret, the service account's three roles, reconcile's two changes.<br>• `docs/FUN_005_RECONCILIATION_CHECKLIST.md`: the real retry.<br>• `docs/FUN_002_RECONCILIATION_CHECKLIST.md`: the clearance.<br>• `docs/PROCESS_SAGAS.md`: the separation's eight parties.<br>• `docs/EVENT_PUBLISHER_INVENTORY.md` and `docs/MESSAGE_EVENT_MATRIX.md`.<br>• `docs/OPS_VPS_SINGLE_HOST.md`: PLAN-62's section — the release, the sync enabled, reconcile's changes, the migrations, the demo's checks and what they leave, the rollback note, the drift listed for the owner.<br>• **The «الحالة» lines** of G-SEP-03, G-SEP-06, G-SEP-13 (its part), G-IDA-01, G-IDA-07 and G-IDA-09 (their parts) and G-IAM-11 (its part). Each names the plan and its evidence (the folder `AC-SEP-62` of the PR run). |
| P-17 | **The demo server facts this plan must respect.**<br>• **It runs Production in demo mode** (`Deployment__Mode=demo`): the deploy makes the sync required there, and `auth-directory-web`'s readiness then depends on it.<br>• **The deploy's `keycloak-reconcile`** grants the sync client its three roles and adds the profile's missing attributes, as P-3 predicted.<br>• **The checks add no user.** They:<br>&nbsp;&nbsp;– read `auth-directory-web`'s readiness: healthy, with the sync's check;<br>&nbsp;&nbsp;– read the service account's roles and the live profile, read-only, from a one-off container;<br>&nbsp;&nbsp;– run the reconciliation once (`POST`, `hradmin`) → nothing disabled; every realm user's `enabled` as in the picture;<br>&nbsp;&nbsp;– print the drift report, read-only, for the owner;<br>&nbsp;&nbsp;– open a separation record's page: the clearance «لم تبدأ», and no action on it.<br>• **They never** execute a separation, hire, assign, return or report a loss there, and never write a Keycloak user. The reconciliation's own run is the exception, and P-3 predicted it changes nothing.<br>• **Nothing else moves:** Payroll's checksums (the demo moves money), the contracts and employees by status, the realm users' state, the custody and the devices, all as in the picture. |
| P-18 | **The demo server** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** after the release branch is pushed (P7), with the running tag on `origin/main` (`git branch -r --contains efcac7c22d4f`).<br>• **Backup first:** `pg_dumpall` under `/opt/hrm/backups/pre-plan62-<utc>/` (700/600), verified as before (every `CREATE DATABASE` statement, `SHA256SUMS`).<br>• **Before the deploy, read-only:** P-17's picture, again if P0 took it.<br>• **The secret:** `KEYCLOAK_DIRECTORY_SYNC_SECRET` must be present.<br>&nbsp;&nbsp;– If it is missing or empty, `deploy/vps/init-secrets.sh` fills it: it fills only missing keys, never overwrites one, and prints names only;<br>&nbsp;&nbsp;– record that with its undo. It is a first value, not a rotation.<br>• **The disk:** at least 15 GB free before the pull. Never trim Seq's volume.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-62 -f action=build`, find its run (`gh run list --workflow deploy.yml --limit 1`), and wait in short polls (about 10–14 minutes; «Waiting»).<br>&nbsp;&nbsp;– It gives 17 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed;<br>&nbsp;&nbsp;– a job red at Trivy has pushed an unsigned image: fix it and build again.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile` after PostgreSQL. **Its bootstrap applies the four SEP062 migrations, and its reconcile the realm's two changes.** A red `auth-directory-web` stops it at «healthy»: then reconcile's log and the sync client's token are the first things to read.<br>• **Right after the deploy:** the readiness with the sync's check, reconcile's log («N changes», then a `--check` with none), and the smoke.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `efcac7c22d4f` from GHCR. It is possible, and not advised: fix forward. `OPS_VPS_SINGLE_HOST.md` says so.<br>&nbsp;&nbsp;– The previous tag ignores the new nullable columns and the new table; the realm's grant and attributes stay, harmless; its images turn the sync off again;<br>&nbsp;&nbsp;– a record created after this plan carries `InsuranceClosed`, which the previous tag does not know: that record's separation pages fail (EF refuses an unknown enum name);<br>&nbsp;&nbsp;– its consumers skip an `ISeparationCompleted` of version 3 still in a queue.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn:<br>&nbsp;&nbsp;– roll back to the previous tag, or fix forward;<br>&nbsp;&nbsp;– restore the backup only if data was damaged;<br>&nbsp;&nbsp;– prove the demo works, and record the downtime. |
| P-19 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check (Lessons).<br>2. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>3. Only when every check is green: `gh pr merge <n> --merge`.<br>4. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it.<br>5. `main` is strict: if another PR merges first, merge `origin/main` into the release branch and wait for the rerun.<br>**The evidence of record is the PR run's artifact:** link it in the merge note, and commit no evidence. Never push to `main` directly, never force-push. |
| P-20 | **No regression of PLAN-25, PLAN-36..61, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67.** These stay green:<br>• **the journeys:** the hire journey and its saga (`HireWizard`, AC-HCM-25a..h, `Hcm025PanelServerParityTests`, AC-HCM-29), the recruitment journeys and AC-HCM-30/31, the leave and advance requests, the contract lifecycle;<br>• **the separations:** AC-SEP-60a..i and AC-SEP-61a..h (adapted as P-13 says);<br>• **the approvals:** PLAN-46's two owners (`Wf046CardApprovalTests`, `Wf046DisciplinaryApprovalTests`, AC-WF-46 with the orphan class), `AcWf43`, `AcWf44`, `AcWf45`, `AcPol47`, both `AcPol49` classes, both `AcTen48` classes;<br>• **the other classes:** `AcIam50`..`AcIam53`, `AcPay54`..`AcPay56`, `AcPay58`, AC-PAY-59, AC-12, AC-21, AC-23, `AcLva57`, `AcUx67`, `AcS2s42`, `AcMsg40`, `AcInt37`, `AcOps38`, `AcOps39`, `AcQa41`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `PayrollWriteActionsTests`, `PayProfileWritersTests`, `HrContractsSeparationPostPoliciesTests`, `TerminalStatusSourceTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`;<br>• **the scripts:** the validate scripts `sep061`, `sep060`, `pay059`, `pay058`, `lva057`, `pay056`, `pay055`, `pay054`, `iam053`, `iam052`, `iam051`, `iam050`, `ux067`, `syr001` and `syr003`; `scripts/vps/lint-compose.ps1` (both chains); `scripts/int037-wiring-check.ps1`. `pol049-validate.ps1` and `acceptance-baseline-validate.ps1` are red on `main` already: record their state before and after. |

## Scope boundaries

**Out of scope** (from the plan):
- **PLAN-63:**
  - the compensation of IDCard, IT, Admin.Logistics, Payroll and HR.Core by marker, beyond this plan's withdrawal of its own items;
  - re-enabling an account at a rehire;
  - a party's command that runs after its saga was cancelled.
- **IAM (wave 2):** the gateway's session lifetimes, `offline_access`, and `employee_id` as a managed attribute (the rest of G-IAM-11).
- **IDA (wave 2):**
  - a real second approver for granting roles, and renaming the roles (the rest of G-IDA-09);
  - IDCard's and IT's acknowledgements at hire (the rest of G-IDA-07).
- **PLAN-64:** holding the settlement's payment until the clearance closes, and the deduction of a loss.
- **Wave 2 (G-SEP-16):** the clearance certificate as a PDF.
- **PLAN-39:** the production realm itself, and the clients' secrets.

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- another task's prompt or progress file, or a helper of the local image builds;
- the rendered realm under `docker/keycloak/import`, if git does not already track it;
- test-rewritten `testdata/*/out/*.json`, or evidence from a local run;
- a screenshot or any other image;
- any secret, token or password (templates keep their placeholders, `__SVC_SECRET__` or `${…}`), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, the owner's branch `ops/ghcr-release-images`, its worktree, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- widen a policy, a scope or a role to make a page or a test work; give the sync client any role but its three, or let `reconcile.sh` touch another role mapping or a user;
- let a party acknowledge a cut-off Keycloak did not confirm, or let a consumer return an asset or detach a device;
- re-enable an account a separation did not disable, or a leaver's account outside the compensation;
- print, log or commit the sync's secret, the Keycloak admin's password, a client's secret or a copy's password; rotate any secret that exists on the server;
- write SQL to an account's IdP fields, a separation's items or the clearance in a test — the migrations' tests plant their own data on their own database;
- add a row to any ceiling list: they only shrink;
- on the demo: add a realm user; write a Keycloak user (the reconciliation's own run excepted); execute a separation, hire, assign, return or report a loss;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers or volumes;
- weaken a guard, lower a coverage floor, delete a CI step, exclude a class, or mark a class not required to get green;
- leave Keycloak stopped, or a service recreated, on a stack at the end of a test; leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4).
- **The reconciliation's prediction** (P-3) shows it would disable an administrator, `hradmin` or an `e2e-*` user on the demo.
- **The `directory-sync` token cannot be had on the demo** with the server's secret, even after reconcile has set it.
- **The live realm's profile or roles cannot be brought in step** by reconcile, without touching a user or another role mapping.
- **AC-HCM-25's assertions, `Hcm025PanelServerParityTests`, AC-SEP-60's or AC-SEP-61's meaning** would need to change.
- **A cut-off cannot be confirmed** by Keycloak 24's admin API (sessions or offline sessions it cannot count), and no other read proves them gone.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull.
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and neither the rollback nor the restore brings the demo back.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process (P-2). Check the Preconditions.
2. `git switch -c feature/plan-62-sep-access-cutoff-clearance origin/main`. Bring in PLAN-61's merge note, and commit this prompt file (P-1).
3. **The plan's baseline** into `reports/plan62-baseline.md` (P-3), and the demo's picture (P-17).
4. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(sep062): baseline — the accounts and their Keycloak users, the custody the old parties returned, the realm's sync client and profile, the paths that execute separations and hires, the demo's picture`.

## P1 — The leaver (plan §1; P-4, P-5)

- **The account's fields and migration; the client's new calls; `IdentityLeaverService`; the party and its compensation; the two safety nets; the reconciliation, its endpoint, its policy, its counter and its lists; the drift endpoint.**
- **Tests:**
  - `Sep062IdentityLeaverServiceTests`, with Keycloak's HTTP mocked:
    - 401, 403, 409 and timeouts; `Disabled` with `Required` true and false;
    - the link by name and attribute; the already-disabled account; the account with no Keycloak user;
    - the snapshot committed before the first change, and reused by a retry;
    - the confirmation, and idempotence;
  - the party and its compensation (only this separation's accounts, the roles exactly); the safety nets; the reconciliation (its exclusions, no drift for a missing user, the counter);
  - `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `ModuleOverridesAreDeclaredTests`;
  - `dotnet ef migrations has-pending-model-changes` clean for Auth.Directory.

Commit: `feat(sep062): a leaver's access cut off in Keycloak itself — roles taken with their snapshot, user disabled, sessions ended, confirmed before the party acknowledges; the compensation gives back only what the separation took; a daily reconciliation`.

## P2 — Provisioning, readiness and the realm (plan §2; P-6, P-7)

- **`IdentityProvisioningService` and its read-back; the hire consumer; `RetryProvision` and `SyncFromKeycloak`; the hire party and its base's evidence; the default role and its start-up check; Production's and the prod-like stack's settings; the readiness check; the manifest, the renderer, the Local template and `reconcile.sh`.**
- Render the realm for every profile, and keep the acceptance one for P5.
- **Tests:**
  - `Sep062ProvisioningTests` (a 409 linked by name and attribute, a lost attribute refused, the last attempt's `Failed` committed, `Required=false`);
  - `Sep062DefaultRoleValidationTests`; the readiness check's tests;
  - with `RUN_TESTCONTAINERS=true`: `Ops039KeycloakRealmImportTests` with P-7's cases.

Commit: `feat(sep062): a hire's Keycloak user provisioned with hr-employee only, read back, retried for real and visible when it fails; the sync required in Production with a readiness check; the sync client's three roles and the profile's attributes in every realm`.

## P3 — The clearance and the parties (plan §3, §4; P-8, P-9, P-10)

- **The three contracts and their inventory rows; Admin.Logistics' and IT's parties, safety nets, closures and compensations; `ReturnFromLeaver`; the two migrations; HR.Contracts' items, consumer, status and migration; PLAN-60's changed rule; the record's page; HR.Health in the parties and `InsuranceClosed`; `SchemaVersion` 3.**
- **Tests:**
  - `Sep062ClearanceStatusTests` (every order of reports and closures, the two services, `Withdrawn`, the record `Completed` with the clearance open);
  - with `RUN_TESTCONTAINERS=true`: `Sep062ClearancePostgresTests` (two concurrent reports of one item → one row; a closure before its report → the right status) and `Sep062SeparationCompletedVersionTests`;
  - the parties' tests; `PeripheralConsumerIntegrationTests`; `OutboxPublishOrderingArchitectureTests` and the TEN-002 tests;
  - `dotnet ef migrations has-pending-model-changes` clean for HR.Contracts, Admin.Logistics and IT.Infra;
  - P-3's filters again, with and without `RUN_TESTCONTAINERS=true`.

Commit: `feat(sep062): a real clearance — the parties report the leaver's custody and devices, their owners close them with evidence, the record shows it; HR.Health a mandatory party; ISeparationCompleted published and read as version 3`.

## P4 — Acceptance, the older classes, CI, the scripts (P-11..P-15)

1. **The fixture's options** and **`AcSep62AccessClearanceTests`**, with its overlay files for c and g and its own compose list.
2. **The older classes** P-13 names.
3. **CI scope:** the class in its group, `ac-ownership.json`, the job's first limit from the local measurement (P5).
4. **`scripts/sep062-validate.ps1`** with its `-SelfTest`, and **`scripts/sep062-identity-drift-report.ps1`**.
5. **The reference check** (one read-only subagent): the class's paths, fields, texts and personas against the source, before the first stack (Lessons).

Commit: `test(sep062): AC-SEP-62a..h with the acceptance Keycloak; the leaver fixture's account, custody, device and insurance; the older classes on the eighth party and the clearance; CI placement; sep062-validate and the identity drift report`.

## P5 — Acceptance on the local stacks, then the independent review (P-14)

1. **Images and stacks.** Check the disk and the memory (P-2). Render the acceptance realm. Build the images, one service at a time, and the migrator. Record each stack's time to ready, and the migrations' run.
2. **The prod-like stack:** P-14's order. Record each scenario's people, ids and times; each Keycloak stop and start; the counter before and after h; what Health's held command did in g.
3. **leastpriv,** and the lab stack's `journey` and `main` groups.
4. `scripts/sep062-validate.ps1` (and `-SelfTest`), `scripts/sep061-validate.ps1` and `scripts/sep060-validate.ps1` (and theirs), `scripts/sep062-identity-drift-report.ps1` on the local stack, the seeded counts by psql, `down -v`, and the committed evidence restored.
5. **The full Testcontainers step on the host,** with CI's filter.
6. **Independent review** (one fresh subagent), before the push, so that the server's images carry its fixes. It reads this prompt, the plan and the diff, and hunts for:
   - **the cut-off:**
     - a path that acknowledges without Keycloak's confirmation;
     - a snapshot that a retry or a rollback can lose;
     - a compensation that enables an account this separation did not disable, or gives back a role it did not take;
     - a lost attribute;
     - a user linked by name alone;
     - a 401 or 403 retried as transient;
   - **the provisioning:** a `Failed` that a rollback hides; a 409 linked to another person; a default role outside the allowed list; a readiness check that is green while the sync cannot act;
   - **the realm:** reconcile touching another role mapping or a user; a secret printed;
   - **the clearance:**
     - a consumer that still returns or detaches;
     - an item that cannot close, or closes twice;
     - a status wrong in some order of events;
     - a record held from `Completed` by its clearance;
     - an HR action that closes or exempts an item;
   - **the parties:** HR.Health missing somewhere; a consumer still skipping version 3;
   - **who may act:** a new action without its explicit policy, stance or antiforgery check;
   - **the migrations:** something the previous tag cannot run beside (P-18);
   - **the tests:** one changed to pass rather than to keep its meaning; a SQL write to what this plan owns;
   - **isolation:** Keycloak left stopped, a service left recreated, an intervention left open, an asset or device left assigned;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests, and rerun only the classes the fixes touch.

Commit: `test(sep062): AC-SEP-62a..h pass on the prod-like stack, twice, with the other groups after them; review fixes`.

## P6 — The documents, `main` (P-16)

1. **The documents** P-16 lists, and the final report's draft up to the server's section, so that the local gates run on the documents too.
2. **`main`:** if `origin/main` moved (CANDIDATE-NOTIFY may have merged), merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, the compose chains, the bundle list, the inventory).
   - If another task changed `auth-directory-web`'s settings, the prod-like overlay or `remote-deploy.sh`, recheck P-6 and P-18 against it.
   - Rerun the unit, architecture and integration tests and the acceptance classes the merge touched. Record what the merged change means for P8.

Commit: `docs(sep062): the identity lifecycle with a real cut-off, provisioning and reconciliation; the sync required in Production; the clearance; the eight parties; G-SEP-03, G-SEP-06, G-SEP-13, G-IDA-01, G-IDA-07, G-IDA-09 and G-IAM-11's status` (and, only if the merge needed fixes, `fix(sep062): main merged, conflicts resolved`).

## P7 — Local gates, the release branch, the PR (P-19)

1. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P5's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror` (Lessons);
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
2. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-62` from `main` (`--no-ff`).
   2. Write `reports/plan62-pr.md` (short), and commit it before the pre-push check compares HEAD (Lessons).
   3. `git push -u origin release/plan-62`
   4. `gh pr create --base main --head release/plan-62 --title "PLAN-62: access cut off at separation, identity provisioned at hire, and a real clearance" --body-file reports/plan62-pr.md`
3. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read and fixed at once (P-19).

## P8 — The demo server (P-17, P-18), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-18's condition.
2. Take the backup, then **verify** it. Take the read-only picture (P-17) again — Payroll's checksums included — and compare it with P0's.
3. **The secret, then the GHCR build of `release/plan-62`, then the deploy** (P-18). Record the build's run id and duration, the deploy's stretches (the bootstrap's migrations and reconcile apart), the downtime, and the time to all healthy.
4. **Then check**, with evidence in `artifacts/plan62/vps/` (summarised in the final report, never in `acceptance-evidence/`). Run the server suites with nothing heavy beside them. The new checks go in a file `AcSep62VpsChecks.cs` (the partial class `AcOps36VpsBootTests`, tests `AC_SEP_62_vps_…`), and leave nothing open.
   1. **The release:** the running tag, everything healthy, the four SEP062 migrations in their databases' history, none pending.
   2. **The sync:** `auth-directory-web`'s readiness with its sync check; reconcile's log and a `--check` with no change due.
   3. **The realm:** the service account's three roles and the profile's attributes, read-only.
   4. **The reconciliation** once (P-17): nothing disabled, the realm users as in the picture. **The drift report** printed for the owner.
   5. **A record's page:** the clearance shown, no action.
   6. **Nothing else moved:** the pictures as in step 2.
   7. **Everyone else is unchanged:**
      - the 89 older server checks pass, class by class, with the browser tours one at a time (Lessons);
      - CANDIDATE-NOTIFY's checks too, if it merged;
      - `scripts/vps/smoke.ps1 -RequireIntegrationWiring` is green; `AcOps36VpsBootTests` (36j excepted) and `AcInt37VpsServerTests` pass;
      - the checks that flicker from this machine are rerun alone.
5. **If anything fails and cannot be fixed in the turn:** roll back or fix forward as P-18 says, prove the demo works, and record it.

Commit (pushed to the release branch): `test(sep062): the demo server on this release — the sync required and ready, the sync client's roles and the profile's attributes in the live realm, the reconciliation run once with nothing disabled, the drift listed; PLAN-36..61 server checks still green`.

## P9 — The final report, the merge (by you), the merge note

1. **`reports/plan62-final-report.md`** (English), with these sections:
   1. Summary per phase.
   2. Commits.
   3. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome, and anything else. No deviation defers part of the plan.
   4. **The cut-off:** its steps and their order; the confirmation; the snapshot; the evidence; the failures and their messages; the compensation; the safety nets.
   5. **The reconciliation:** what it looks at; its exclusions; its counter and lists; its result on the stack and on the demo.
   6. **The provisioning:** the hire's path, the read-back, the retries, the hire party; the default role; the readiness; Production's settings.
   7. **The realm:** the three roles, reconcile's two changes, the tests; the demo's live realm before and after.
   8. **The clearance:** each party's report, closure and compensation; the status and its rules; the record's page; PLAN-60's changed rule.
   9. **HR.Health and the version:** the eighth party; what the contract test found on the wire.
   10. **AC-SEP-62a..h:** each scenario with its people, its calls, the times of its cut-off and refusals, and what it proved; both runs on one stack; the other groups after it.
   11. The existing tests and checks that changed, each with the meaning it keeps.
   12. The guards and their own negative tests.
   13. Unit, architecture, integration and acceptance results; the PR run's artifact link as the evidence of record.
   14. **The server:** before and after, changes and their undo, the backup location, the migrations' result, reconcile's changes, the rollback note.
   15. **Changes for operators and API clients:**
       - a leaver's account disabled in Keycloak;
       - the lists «فشل التزويد» and «حسابات منفصلين تحتاج معالجة»;
       - `RetryProvision`, the reconciliation's endpoint and policy, the drift report;
       - the clearance table, `ReturnFromLeaver`, the parties' new evidence;
       - the sync required in Production.
   16. **For the owner:** the demo's drift (accounts with no Keycloak user, by state), and anything the reconciliation could not fix.
   17. Items that other plans own (Scope boundaries), and defects for later plans — among them a party's command that runs after its saga was cancelled (g's finding).
   18. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the build, migration, acceptance and deploy times; each run of AC-SEP-62, and each Keycloak stop and start;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 67`.
   19. **A readiness note:**
       - **PLAN-63:** the compensation by marker, the rehire's re-enabling with `IdpDisabledBySeparationId` and the snapshot, the stale command after a cancel;
       - **PLAN-64:** `ISeparationClearanceStatusChanged`, and the loss's amount;
       - **PLAN-65:** the rerun of wave 1;
       - the fixture's new options, and `AcSep62`'s place in CI.

   Commit it on the release branch with the documents' last changes. A commit that leaves the code tree unchanged reuses the PR's green run.
2. **The merge (P-19), when every check is green:** `gh pr merge <n> --merge`.
3. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR link, each check result, the merge commit and the post-merge run in `reports/plan62-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-62-merge-note`, as the plans before did, so the next plan brings it in. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **No path acknowledges the Auth.Directory party without Keycloak's confirmation;** a failure stops the journey in an intervention, and a compensation gives back only what its separation took.
- **No consumer returns custody or detaches a device.** Their owners close the items with evidence, the record shows its clearance, and the separation completes on its date.
- **HR.Health is a mandatory party,** and the four consumers process `ISeparationCompleted` as the saga publishes it (proved on the real saga).
- **Production with `Required=true` is not ready with the sync off;** the default role is `hr-employee`; every realm, new or live, gives the sync client its three roles.
- **AC-SEP-62a..h = Pass** under `ACCEPTANCE_REQUIRE_ALL=true`:
  - locally twice on one stack, each run alone, with the other groups passing after them;
  - on the PR run, required, its folder `AC-SEP-62` with the eight elements of each scenario.
- **The four migrations are proved as the migrator** (leastpriv).
- **The «الحالة» lines** of G-SEP-03, G-SEP-06, G-SEP-13, G-IDA-01, G-IDA-07, G-IDA-09 and G-IAM-11 name the plan and its evidence.
- **The older classes keep their meaning** (P-20).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The server** runs this code, with the sync required and ready. Its realm gives the sync client its roles, the reconciliation disabled nothing it should not, nothing else moved, and the drift is listed for the owner.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- what now happens to a leaver's account (the four steps, the confirmation, what stops the journey), and what a cancelled execution gives back;
- what a new hire gets, and what the owner sees when provisioning fails;
- the clearance: who closes what, what HR sees, and that the separation still completes on its date;
- HR.Health as a party, and the event's version;
- the demo: the sync required, reconcile's changes, the reconciliation's result, and the accounts the drift report lists;
- AC-SEP-62's result;
- the deviations in plain words (the second copy instead of a persona, the strictness switch, the realm's roles and attributes, the clearance withdrawn on compensation, the demo's limits);
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR link;
- the path of the final report.
