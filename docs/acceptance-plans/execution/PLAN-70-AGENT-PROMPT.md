# Task: PLAN-70 — A nightly backup that cannot fail silently, a restore in one command, and AC-34 as a live drill (OPS-E)

The deliverables:
- **A complete, encrypted backup every night on the demo server,** that shows its failure within one cycle: every database, the roles, the documents, the Data Protection key rings, the server's secrets, and a manifest — in a `restic` repository on the server, and copied off the server when the owner has named a provider.
- **A restore in one documented command** that brings back a working system on an empty host or project: sign-in, a national number read in full, a document downloaded, the row counts of the manifest.
- **AC-34 as a required live drill in CI:** backup, every volume deleted, restore, then the checks — with `measured_restore_seconds`. It leaves the list of classes kept out of CI.
- **A drill on the demo server** that measures the real recovery time and data loss against D-OPS-5, and ticks the items of `docs/OPS_BACKUP_VERIFICATION.md` with evidence.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks (P-17).

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions inside this plan**: every decision is taken (see «Decisions»). Three things stay the owner's, and you prepare them without deciding them: **the off-site provider** (D-OPS-5), **his own copy of the repository's key** (D-70-1), and **the deletion of the old manual backups** (D-70-4).

**Why this plan exists** (G-OPS-06, and what is left of G-OPS-03 and G-OPS-04, in `docs/PRG_002_OPERATIONS_GAP_STUDY.md`; AC-34 in `tests/acceptance/ac-ownership.json`; the cards OPS-003 and OPS-004; G2's condition «النسخ والاستعادة مثبتة»):
- **The demo server has no scheduled backup.** `postgres-backup` and `minio-backup` (`docker-compose.production.yml`) sit behind the profiles `backup` and `minio`, which no deploy turns on. What the server holds are the manual dumps each plan took before its deploy, under `/opt/hrm/backups/pre-plan*`, on the same disk as the data.
- **The backup loop cannot say it failed.** It is `while true; do backup-postgres.sh; sleep 86400; done`: the script's exit code is never read. The MinIO one ends with `|| true`. Nothing warns about the age of the last good backup.
- **The backup set is the databases alone.** A dump restored without its Data Protection key rings gives national numbers nobody can read, and `EmployeePiiKeyRingCanary` then stops HR.Core. The documents live on the volume `file_storage_data` (the Local provider), which no script backs up. The server's `.env` — every role's password — is in no backup either.
- **Nothing leaves the server:** `scripts/backup-offsite-sync.sh` is a manual tool.
- **The restore is one database at a time,** by a default user `hrmanagement` (`scripts/restore-postgres.sh`); nothing restores the documents, the key rings, the roles or the secrets, and nothing starts the applications on what was restored.
- **AC-34 proves little.** Its row says `provesClaim: false`, `legacyContractOnly: true`; its class is in `excluded[]` of `tests/acceptance/ci-scope.json` (one of the items due on 2027-01-28); and its script dumps the databases and restores five of them into a throwaway PostgreSQL — no volume is lost, no application starts on the restored data.
- **PLAN-69 put every stack on the production roles under enforced row-level security (RLS).** A restore must bring back the roles, the ownership, every policy and `FORCE` exactly, or the applications read nothing. PLAN-83 (the G2 gate) rehearses on what this plan builds.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..69 ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-69 is merged** (Preconditions).
- **Other tasks' work is theirs:** FIX-WF46J's PR #68, if still open; the owner's local branch `fix/candidate-notifications` (CANDIDATE-NOTIFY, postponed) and its files. Never touch them. If a session of either is running, `BLOCKED:`.
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one.

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the baseline** (P-3): the server's state, every volume and host path classified, the sizes, a manual backup and restore in the lab with what breaks;
  - **the backup service and its health** (§1, P-4);
  - **the backup set, its verification and its encryption** (§2, P-5);
  - **the off-site copy, the retention and the weekly check** (§3, P-6);
  - **the restore in one command and its verification** (§4, P-7), and the restored project's isolation (P-8);
  - **the CI drill and AC-34** (§5, P-9, P-10);
  - **the server: the first backups, the old manual backups, the drill** (§5, P-14, P-15);
  - **the documents** (P-16);
  - **what this plan changes for older tests and checks** (P-13), each with its meaning kept.
- **From its first commit:** every new or changed action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token. (This plan is expected to add no HTTP action.)

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **The plan file may be absent, and that does not stop you.** The wave-2A plans were given to the owner as a package and were not in the repository when PLAN-68 and PLAN-69 ran; the prompt served as the specification. The same holds here (P-1).
- **The backup never connects as the administrator** (P-5). `hrm_backup` cannot read the roles' password hashes, so the roles are dumped without them, and `hrm-bootstrap` sets every password from the restored `.env`, as it does on a first boot. Whatever else of the cluster's globals `hrm_backup` cannot read is rebuilt from the bootstrap's own files, and said.
- **The backup set is wider than the plan's list** (P-5): every named volume and host path of the server is classified in P0 — in the set, rebuilt from code, or left out with its reason. The key rings' certificate (if one is in use), the edge's certificates and the two integration-outbox volumes are candidates the plan does not name.
- **The counts of the manifest and the dump share one snapshot** per database (P-5). Counts read beside a running dump on a live system would not match.
- **AC-34's script already writes a `drill-result.json`** (the plan says nothing produces it): a dump and a restore of five databases into a throwaway PostgreSQL, changed by PLAN-69 to read as `hrm_backup`. This plan replaces it with the real drill (P-9).
- **Object storage is not backed up here** (P-5): the pinned MinIO image can no longer be pulled, and File.Storage runs on the Local provider everywhere. `hrm-backup` replaces `minio-backup`, and **refuses to run, by name,** when File.Storage's provider is not Local. The `ObjectStorage` test category stays as it is (the owner has it in his January file).
- **An off-site copy that is not configured is loud, but does not break a deploy** (P-6): the catalog says `offsite=not-configured`, the dedicated check and AC-OPS-70a's off-site part are blocked by D-OPS-5 by name — never `Pass` — and the smoke shows a named warning. `smoke.ps1 -RequireOffsite` turns the warning into a failure, for a pilot.
- **The owner's copy of the key cannot be used by an unattended drill** (P-5, P-15): the key is generated on the server and never printed; the drill reads it there. The final reply's first line tells the owner to take his copy, and how.
- **The server's drill may be a reduced project on the same host** (P-15): every database, the documents and the key rings are restored and counted; the services started are the ones the proof needs. If the server cannot hold even that beside the demo, AC-OPS-70d is recorded as blocked by D-70-3 with the measurements, and the plan finishes without it.
- **The backup image is an eighteenth release image** (P-4): one image with the PostgreSQL client and the pinned `restic` binary, built, scanned and signed with the others.
- **No evidence is committed** (P-16), as in PLAN-69: the sixteen cards that wait for the owner's signature cite run 48211888199.
- **Local runs cover what this plan touches;** the full suite runs in CI (owner, 2026-11-06).
- **The work is pushed and merged by you** (P-17).

**Standing owner instruction on merges** (PLAN-38 to PLAN-69): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-17).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.
- **Merge in the same turn as the green checks.**

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan70-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan70-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan70-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the baseline's readings and its manual backup and restore;
  - the image builds (the migrator's and the backup image's apart) and the stack starts;
  - each local drill, step by step (backup, loss, restore, checks), the negatives, the reruns;
  - the GHCR build, the deploy, the first backup, the server's drill step by step, the server checks, and every GitHub Actions run — the PR's and `main`'s.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files, the validators' reports) under `artifacts/plan70/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan70/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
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

You are a senior platform and reliability engineer for regulated, multi-tenant HR and payroll systems, where a backup counts only once it has been restored and a failed backup must be impossible to miss:
- **PostgreSQL backup and restore:** `pg_dump -Fc` with an exported snapshot, `pg_restore --list`, roles and their attributes, ownership, grants, row-level security policies and `FORCE` through a dump and back, what a read-only role can and cannot dump;
- **encrypted, deduplicated repositories:** `restic` — repositories on a path and on S3, `backup`, `copy`, `forget --prune`, `check --read-data-subset`, tags, key custody, what a lost key means;
- **what makes a restore work:** Data Protection key rings and their certificate, a secrets file, a documents volume, a realm's database, a bootstrap that verifies roles without reseeding;
- **failure made visible:** a catalog with a status and a reason per run, a container health check built on it, a smoke test that names the check, schedules that report a missed run;
- **isolation of a restored system:** its own broker and network, no public exposure, no outward message, jobs that wait until it is declared ready;
- **operating a small single host** through SSH: disk and memory budgets, a second Compose project beside a live one, removal without leftovers;
- **acceptance and CI:** a drill that deletes volumes in its own stage, stage limits from measurement, evidence a test reads rather than writes;
- **scripting:** bash (strict mode, no secret in argv or logs), PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here), SQL.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), and you operate the demo server through `ssh hrm-vps`, as PLAN-36..69 did.

**Where things stand** when this prompt was written (2026-12-11):
- **`main` is `d64ae015`:** PLAN-69 merged through PR #73 at 2026-12-10T22:44:36Z.
  - **PLAN-69's merge note is the local branch `docs/plan-69-merge-note`** on the owner's machine (if it was made).
  - Read it and `reports/plan69-final-report.md` (§1, §4, §10, §13–§17).
- **What PLAN-69 left that this plan builds on:**
  - **the roles:** each database has `<svc>_app` (the application; owns nothing) and `<svc>_migrator` (owns the tables), from `deploy/bootstrap/postgres-roles.conf`; `hrm-bootstrap` (the `hr-migrate` image) creates databases and roles, migrates as each migrator, and applies and verifies TEN-002C, the national read and the careers read at every start;
  - **the policies:** every tenant table `ENABLE` + `FORCE` with `tenant_isolation`; two named permissive reads, `national_shared_read` and `careers_public_read`. TEN-002C refuses `BYPASSRLS` on any role but `hrm_backup`, an application role that owns an object, and an unnamed `SECURITY DEFINER` function;
  - **`hrm_backup`:** `pg_read_all_data` and `BYPASSRLS`, so `pg_dump` reads every agency's rows; it cannot write; it has no `pg_read_all_stats`;
  - **every acceptance stack runs the applications on their roles** after the bootstrap, with `Database:Rls:ThrowOnMissingTenant=true`; tests and scripts read as `hrm_backup`, and write as a database's migrator (indexed fixtures, and the classes' own SQL arrangements with `FORCE` lifted inside one transaction);
  - **`scripts/ops069-rls-readiness.ps1`** (read-only): rows with an empty or unknown agency, unprotected tables, wrong roles — the check before and after a restore;
  - **AC-34 and AC-OPS-39g** use a throwaway PostgreSQL container of the test, filled from `hrm_backup`'s dump.
- **The demo server runs PLAN-69's tag `86c218698944`** (previous `83e986664713`): your rollback target, on GHCR.
  - **Its database posture is still `demo`** (the administrator's connections). The switch to `least-privilege` waits for the owner's decision on 10,095 + 428 audit rows with an empty agency (D-69-4). **That decision and that switch are not this plan's:** read `HRM_DB_POSTURE` in P0, and work in whatever posture you find.
  - **Its deploy:** 352 s (pull 9, up 272, bootstrap 130, reconcile 51); 21 containers; the smoke 51 of 51; about 30 GB free before it.
  - **Its last backup** is `/opt/hrm/backups/pre-plan69-20261210T084216Z` (`pg_dumpall.sql` 137 MB, 17 `CREATE DATABASE`, `env.backup`, `SHA256SUMS`). The folders of earlier plans are beside it.
  - **Its server checks: 120.** Six compare the picture with the state before the deploy and hold only right after it. In PLAN-69's pass: 114 passed (five of them on a rerun alone), four were blocked for data (no vacant funded position), two by D-69-4. `AC_OPS_38…` is blocked from about 2026-12-21 with LVA-B's reason (PLAN-71).
  - **Its RabbitMQ health flag flips under load** (the check starts an Erlang VM every 10 s): RabbitMQ is fine; a check that fails on it is rerun alone. It is OPS-H's.
  - **Keycloak there runs at its 1 GiB limit.** Nothing runs inside the Keycloak container.
  - **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
- **Dated, and not this plan's:** CI turns red on 2027-01-21 (the items due on 2027-01-28) and stays red from 2027-01-24. The owner has both files. You renew nothing and move no date. **This plan closes one of those items by work:** `Ac34BackupRestoreLiveTests` leaves `excluded[]` (P-9).
- **The sixteen cards** wait for the owner's signature, each pointing to run 48211888199. Never touch their lines.
- **PLAN-69 took about 33 h 26 min** from its start (2026-12-09T13:18:10Z) to its merge; its last green run had ended at 12:48Z on 2026-12-10 (the merge note says what the hours after it were):
  - PR runs about 64 min; four runs before the green one, each for a defect of the plan the local runs had missed; the GHCR build 14 min 42 s (one earlier build failed at its Trivy gate on an upstream CVE: the runtime stages now apply the base OS's updates); the server checks 2 h 15 min;
  - the migrator image 20–29 min, the service images 9–24 min; stacks ready in 885–1303 s, the bootstrap 10–16 % of that; Testcontainers 29 min on the host; the local CI steps in a fresh clone 68 min;
  - results: unit 8074, architecture 447, integration 718 (+4 skipped), Testcontainers 399 (+1 skipped); the PR's stages 442 passed;
  - **two stops:** the notebook ran on battery and powered off (33 min, and a killed image build); this machine's disk filled during the deploy (the CI clone and old images).
- **The owner's machine** (PLAN-53..69 progress files):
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
  - **`gh` here has two accounts.** The active one may be `omar2def`, which cannot push; PLAN-69 pushed with the owner account's token per command, and left the active account as it was. Do the same; never print a token, never commit the helper.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - a PR run has 19 checks. The required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`;
  - **the stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `ci.yml`, each with two limits (the job's, and `stage_timeout` for the step «Run the stage»; QA-066's rule). Measured in PLAN-69's last full run (stage step / its limit, minutes): `lab-main` 15.7/38, `lab-rest` 12.4/25, `prodlike` 38.6/80, `prodlike-identity` 22.6/39, `prodlike-cycle` 12.5/27, `prodlike-settlement` 8.3/20, `prodlike-v1` 20.0/30, `prodlike-policy` 7.1/18, `leastpriv` 5.2/12, `prodlike-final` 41.3/77, `meta` 37.3/70. Each job starts its own stack, and the acceptance project runs one class at a time, in an order that changes from run to run;
  - **the acceptance images** (`scripts/ci/acceptance-images.ps1`): the service images of the lab stack and `hr-migrate`, built once per run and shared by the stages as an artifact;
  - **the release images** (`.github/workflows/deploy.yml`): `docker/service-build-matrix.json` (15 services) plus `hr-migrate` and `hr-rabbitmq` — 17 images, Trivy-gated and signed; `docker-compose.images.yml` names them;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it;
  - **the E2E stack is the developer stack** (administrator connections, migrations at start).
- **The code today** (read on `d64ae015`):
  - **The backup services** (`docker-compose.production.yml`):
    - `postgres-backup` (`postgres:16-alpine`, profile `backup`): `BACKUP_PGUSER: hrm_backup`, its password from `POSTGRES_BACKUP_PASSWORD`, the catalog at `/backups/postgres/backup-catalog.jsonl`, the volume `postgres_backups`, and the endless loop;
    - `minio-backup` (profile `minio`), ending in `|| true`;
    - `volume-init` mounts every application volume once to hand it to user 1654 — the list of volumes an application writes.
  - **The volumes:** `file_storage_data` (the documents, the Local provider); `gateway_dataprotection_keys` and fourteen `dp_*` (the key rings); `hr_core_integration_outbox` and `payroll_integration_outbox`; `postgres_backups`, `minio_backups`, `minio_data`; `bootstrap_results`, `keycloak_import`; and in `docker-compose.vps.yml` `caddy_data`, `caddy_config`, `seq_data`.
  - **The scripts:** `scripts/backup-postgres.sh` (a dump per database of `deploy/bootstrap/ensure-databases.sql`, checksums, a catalog line), `scripts/lib/backup-catalog.sh` (`backup_catalog_append`), `scripts/verify-backup-catalog.sh` (missing, stale or not-ok; `BACKUP_MAX_AGE_HOURS`), `scripts/restore-postgres.sh`, `scripts/verify-restore.sh`, `scripts/verify-restore-relationships.sql`, `scripts/backup-minio.sh`, `scripts/backup-offsite-sync.sh`, `scripts/acceptance-backup-restore.ps1` (AC-34's drill today).
  - **The key rings' tools** (`deploy/vps/`): `export-dp-keys.sh` (the rings, and the protection certificate when there is one, into one archive encrypted under a passphrase from the environment) and `make-dp-cert.sh` (the optional certificate at `/opt/hrm/secrets/dp-cert.pfx`; not enabled on the demo, D-39-3).
  - **The databases:** fifteen application databases and `keycloak_db` in `ensure-databases.sql`; the server's `pg_dumpall` shows 17 `CREATE DATABASE` — P0 names the seventeenth.
  - **The deploy** (`scripts/vps/deploy.ps1`, `deploy/vps/remote-deploy.sh`): the chain `docker-compose.yml`, `docker-compose.services.yml`, `docker-compose.images.yml`, `docker-compose.production.yml`, `docker-compose.vps.yml`, then `docker-compose.vps-demo.yml` in demo mode and the posture files; `check-env` compares the server's `.env` keys with `deploy/vps/.env.vps.example` (names and lengths only); `deploy/vps/init-secrets.sh` adds new keys from a release (`deploy.ps1 -PrepareOnly` first). `scripts/vps/smoke.ps1` has `-RequireIntegrationWiring`; `scripts/vps/compose-chains.ps1` and `scripts/vps/lint-compose.ps1` hold and check the chains.
  - **AC-34:** `Ac34BackupRestoreLiveTests` (`[Trait("Plan","13")]`) runs `acceptance-backup-restore.ps1` and asserts `drill-result.json` (`ok`, `databaseCount` 16, `restoredCriticalCount` 5, the relationship checks). Its `excluded[]` entry: owner «QA-G», review by 2027-01-28, «The backup drill of wave 2».
  - **The documents:** `docs/OPS_BACKUP_VERIFICATION.md` (every item unticked), `docs/OPS_DR_VERIFICATION.md`, `docs/OPS_DR_BIA_RTO_RPO.md` (targets written for CNPG and WAL, which the single host does not have), `docs/OPS_BACKUP_TOPOLOGY.md`, `docs/OPS_VPS_SINGLE_HOST.md`; the cards OPS-003 and OPS-004 in `docs/completion-backlog/03-P2-SCALE-AND-RELIABILITY.md`.
- **Lessons for every plan:**
  - **A backup that was never restored is not a backup.** Every claim of this plan is proved by restoring, not by a file's presence or a checksum alone.
  - **A superuser, and a table's owner without `FORCE`, skip every policy.** After a restore the proof is an application on its `*_app` role reading its rows, and TEN-002C's verification — not a count read by the administrator.
  - **`pg_restore` into a fresh cluster needs the roles first** (ownership and grants name them), and restores a policy only if its table's owner exists. Restore as the new cluster's administrator; then the bootstrap verifies.
  - **A secret never reaches argv, a log line, a catalog line or an evidence file:** the repository's key and every password travel in the environment or on stdin; `set -x` is never on where one is in scope.
  - **vstest can print a summary above «Test Run Aborted».** A run counts only with its end line; PLAN-69 recorded an aborted run as green twice. Read a failing log whole, not its tail.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in the acceptance overlays.
  - **`ThrowOnMissingTenant` is on, on the acceptance stacks:** anything that queries a tenant table as an application there needs an agency. The restore's own verification reads as `hrm_backup`.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did. **The drill deletes volumes: it has its own stage and its own stack, and no other class shares them.**
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check. An EF migration file must not carry a byte order mark (this plan is expected to add no migration).
  - **Acceptance tests:**
    - **run a read-only reference check of a class's paths, fields and texts against the source before the first stack** (PLAN-57);
    - **read a state only after the event that makes it;**
    - **a test that starts a script runs `pwsh -NoProfile -ExecutionPolicy Bypass -File …`** (`ScriptInvocationArchitectureTests`); a bash script is started through a `pwsh` wrapper or the mechanism the acceptance project already has for one;
    - **every value in `db-checks` comes from a query,** no tautology, no SQL write in a scenario script, a write only through an indexed fixture or the classes' migrator path.
  - **CI builds Release, where a nullable warning is an error:** run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** the new stage gets both limits from its measured time; look again after the PR's first runs.
  - **CodeQL runs in CI only;** never answer it with a baseline entry or an ignore attribute. **Shell scripts are read by the repository's linters** (`actionlint` for workflows; keep bash under `set -euo pipefail`).
  - **Gitleaks reads every commit of the branch,** in git mode: a literal that looks like a key fails the check even if a later commit removes it. Keys and passwords are generated at run time into git-ignored files; never rewrite history after a push.
  - **Trivy gates every release image:** a new image starts from a pinned, current base and takes the base OS's security updates, as PLAN-69's runtime stages do.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline:** unroll the items before counting.
  - **A read-only subagent cannot write files:** it returns its findings, and you write them.
  - **The machine** (P-2): the disk (PLAN-69's deploy was cut when it filled: remove the fresh clone of the local CI steps as soon as they end); its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag.
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`).
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD.
  - **The commit scope carries the plan's number** (`ops070`): `scripts/plan-timing.ps1` finds a plan by it.
  - **The server:**
    - **the GHCR path:** images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop;
    - **run the server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`,** with `VPS_TARGET_IP` set as the server-check runs do;
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated:** run the same deploy again at once. After any recreate, check that every container is running;
    - **take the picture's baseline before the deploy** (`scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>`), and compare after (`-Compare`);
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan70/vps/`;
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token, as the server checks do;
    - **a new server check that writes declares it with `[VpsWrites]`;**
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce`.
  - **Before the push, and before any fix pushed to the release branch:** run the unit suite (its tests scan every source file) and the format check; compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack; run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark. Keep each document's encoding, line endings and tables.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year. The server's clock and time zone are read in P0: the schedule is in the server's time.
  - «Agency» in this prompt is the code's tenant (`TenantId`).
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-70-ops-backup-restore-live-drill.md` — the plan, **if it is there** (P-1). Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report. If it is absent, this prompt is the specification.
   - G-OPS-06, G-OPS-03 and G-OPS-04 in `docs/PRG_002_OPERATIONS_GAP_STUDY.md`; AC-34 in `docs/PRG_001_QUALITY_GAP_STUDY.md`.
2. **These reports:**
   - `reports/plan69-final-report.md` and its merge note;
   - `reports/plan38-final-report.md` (the roles, `hrm_backup`, the bootstrap, a rebuild from empty volumes) and `reports/plan39-final-report.md` (the key rings, their guard and canary, the realm as code, AC-OPS-39g);
   - `reports/plan36-final-report.md` (the single host, the deploy, the smoke), `reports/plan66-final-report.md` (the stage jobs), `reports/plan68-final-report.md` (§9 CI upkeep, §12 the server checks and the picture tool).
3. **These documents:**
   - `docs/OPS_VPS_SINGLE_HOST.md` (the layout of `/opt/hrm`, the table of what each plan left on the server and how to undo it, section 13 on restoring key rings);
   - `docs/OPS_BACKUP_VERIFICATION.md`, `docs/OPS_DR_VERIFICATION.md`, `docs/OPS_DR_BIA_RTO_RPO.md`, `docs/OPS_BACKUP_TOPOLOGY.md`, `docs/ADR-OPS-003-backup-pitr.md`;
   - `deploy/bootstrap/` (every file), `deploy/vps/` (every file), `docker/base-image-pins.json`, `docs/GHCR_RETENTION.md`;
   - `tests/acceptance/ci-scope.json`, `tests/acceptance/ac-ownership.json`;
   - the rows D-OPS-5, D-39-3, D-38-1, D-QA-20, D-69-4 and D-70-1..5 (if present) of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, FIX-WF46J's or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-69-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-69: the merge of PR #73 is in `git log origin/main --merges --oneline -6`.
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

- **D-OPS-5, the targets and the off-site copy:** data loss at most 24 hours with a nightly backup (RPO), recovery within 4 hours (RTO). The off-site copy goes to another provider **the owner names** (an S3 address and an account). With none named, the off-site step is off and loudly so. You never invent, create or pay for a provider, and never use a personal or free account of your own choosing.
- **D-70-1, the tool and the encryption:** `restic` from a digest-pinned image; a repository on the server and an S3 repository off it; encrypted under a key the owner keeps outside the server. The key is never printed and never committed.
- **D-70-2, the backup set:** every database (`pg_dump -Fc`) and the roles; the documents' volume; the fifteen key rings; the server's `.env`; a manifest with the release and each database's last migration. RabbitMQ is not backed up: its definitions come from code (PLAN-38), and messages in flight are sent again from the outbox.
- **D-70-3, the server drill's target:** a second server the owner provides. Without one: an isolated Compose project on the same host (`hrm-restore-drill`) with new volumes, internal ports and no public exposure, recorded as «a drill on the same host»; a drill on a second server stays an item for the owner.
- **D-70-4, the manual backups under `/opt/hrm/backups/pre-plan*`:** you do not delete them. You add them to the repository and list their sizes; deleting them locally takes the owner's word.
- **D-70-5, the retention:** 14 daily, 8 weekly and 12 monthly snapshots; `restic check` weekly, reading a 10 % sample of the data.
- **D-39-3:** the key rings' certificate is optional and not enabled on the demo.
- **D-69-4:** the demo's move to `least-privilege` waits for the owner. Not this plan's.
- **D-QA-20:** the committed evidence comes only from a CI run on `main`. This plan commits none (P-16).

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-70-ops-backup-restore` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits, in this order:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-69-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #73, its runs, its merge commit, `main`'s runs after it), and say so;<br>&nbsp;&nbsp;– **the plan file, wherever it is:** on `origin/main` → nothing to do; on a branch (local or remote, or an open PR's head) → merge that branch into yours (documents only; never merge or close the owner's PR itself); uncommitted in the tree → commit exactly the package's files (Preconditions 3) as `docs(wave2a): the wave-2A plans, their review, the roadmap and the decisions register`; **nowhere → go on: this prompt is the specification,** and the final report says so in its first lines. Do not write `BLOCKED:` for it;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first;<br>&nbsp;&nbsp;– then delete `docs/plan-69-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Every commit's scope is `ops070`** (Lessons).<br>• **Never commit another task's prompt or progress file.**<br>• **One plan at a time:** no locks and no second clone (the fresh clone of the local CI steps is a tool, removed as soon as its run ends). |
| P-2 | **The machine (Linux): awake, the power, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan70 --why="PLAN-70" sleep infinity`, detached. Record its PID in `artifacts/plan70/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• **The power:** as the machine's notes say.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images, its restic repositories under `artifacts/`, and this repository's build cache (by id). Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build, every stack start, every drill and the deploy. Build an image only with at least 12 GB free; a local drill needs room for the stack, a repository and a second copy of the volumes. Below that, prune this repository's build cache and remove this plan's unused images first. If 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line.<br>• **The memory, before a stack start:** nothing heavy beside it; read `uptime` and `free -m` first, and start only when the load is below the number of CPUs; a start that fails from the load is retried after the load falls, three times at most, each failure recorded; no unit or solution build while a stack is up. PLAN-69 broke this twice and recorded it: do not.<br>• **The images:** this plan changes almost no application code. Build the service images and the migrator once from this tree (one service at a time from the local base images; the migrator through `docker compose build`, detached), and the new backup image; after that rebuild only what a fix reaches. Never commit a helper.<br>• **After an image build,** check that every image the stack runs was built from this tree.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first, naming each step not run and why; the clone removed at once. |
| P-3 | **The baseline (plan 0.2–0.4, and what this prompt adds),** into `reports/plan70-baseline.md`.<br>• **0.2:** the build, and the plan's filters (`Ac34\|BackupCatalog\|EmployeePiiKeyRingCanary\|Ops039`).<br>• **0.3, the server, read-only:**<br>&nbsp;&nbsp;– is any backup container running; the size of each folder under `/opt/hrm/backups/` and of the whole; the free disk, the memory and swap in use, the clock and time zone;<br>&nbsp;&nbsp;– each database's size and name (the seventeenth among them), the size of every named volume of the project, and of `/opt/hrm/shared` and `/opt/hrm/secrets` (sizes and file names, no content);<br>&nbsp;&nbsp;– `HRM_DB_POSTURE` (a word); File.Storage's provider; whether the key rings' certificate is in use;<br>&nbsp;&nbsp;– the key names of the server's `.env` that this plan will add, checked absent (names only).<br>• **The backup set, classified:** every named volume and every host path of the chain — **in the set**, **rebuilt from code or by the deploy** (with what rebuilds it), or **left out** (with why its loss costs nothing a restore needs). Decide each from what it holds: the documents, the fifteen key rings and their certificate, the two integration-outbox volumes, `caddy_data` (the edge's account and certificates), `keycloak_import`, `bootstrap_results`, `seq_data`, the ClamAV database, `/opt/hrm/shared` and `/opt/hrm/secrets`, the releases under `/opt/hrm/releases`. The table goes into `docs/OPS_BACKUP_TOPOLOGY.md`, and a test compares it with the compose files: a new named volume fails until it is classified.<br>• **What a read-only role can dump:** as `hrm_backup` on a lab stack — `pg_dump -Fc` of each database, `pg_dumpall --globals-only` with and without `--no-role-passwords`, large objects, sequences; what fails and why.<br>• **Every outward effect of a started system,** for P-8: each thing that reaches outside its own project (the broker, mail and notifications, Keycloak sync, bank and integration files, webhooks, the scanner's updates, the wiring matrix's entries), with the setting that turns it off.<br>• **0.4, a manual backup and restore in the lab** with today's scripts (`scripts/backup-postgres.sh`, `scripts/restore-postgres.sh`) on a production-like stack: what works, what breaks, each with its cause.<br>• **How the server checks sign in on the demo,** for the drill's sign-in (P-15).<br>• **The last nightly run on `main`** (`gh run list --workflow ci.yml --event schedule --limit 3`), and `main`'s runs after PLAN-69's merge. |
| P-4 | **The backup service, its schedule and its health (§1).**<br>• **One image, `hr-backup`:** the PostgreSQL 16 client from the pinned PostgreSQL image, the `restic` binary copied from the official `restic` image pinned by digest, bash and what the scripts need — nothing else; it runs as a non-root user that can read the mounted volumes (they belong to user 1654). The pins go into `docker/base-image-pins.json`. It joins the release images (`docker/service-build-matrix.json` or beside `hr-migrate` in `deploy.yml`, `docker-compose.images.yml`, `scripts/vps/build-push-images.ps1`, the bundle) — Trivy-gated and signed, 18 images — and the acceptance images (`scripts/ci/acceptance-images.ps1`).<br>• **The service `hrm-backup`** in `docker-compose.production.yml`, with no profile: it replaces `postgres-backup` and `minio-backup`. It is on the data network only, mounts every volume of the set read-only, the server's `.env` and secrets read-only, and the repository's folder read-write; memory-limited; `no-new-privileges`, capabilities dropped.<br>• **The schedule:** `BACKUP_SCHEDULE` (default `02:30`, the server's time) read by the container's own loop: it sleeps until the next run, runs, and writes the result. A run that was due and did not happen (the container was down) is run at start-up if the last good one is older than a day. No host cron.<br>• **The catalog** (`backup-catalog.jsonl` beside the repository, one line per run): the start and end, `status` (`ok` or `failed`), the failed step and its reason (no secret), the snapshot's id, the sizes, the duration, `offsite` (`ok`, `failed` with a reason, or `not-configured`), the weekly check's result when it ran. **A failed step ends the run with a non-zero code, writes a `failed` line, and is never swallowed.**<br>• **Health:** the container is unhealthy when the last `ok` line is older than 26 hours, or the last run `failed`, or no run ever succeeded once the first day has passed. `scripts/verify-backup-catalog.sh` holds that rule in one place (the health check, the smoke and the tests call it) and names what is wrong.<br>• **The smoke** (`scripts/vps/smoke.ps1`, `deploy/vps/smoke.sh`): a check `backup-nightly` that fails by that name on a stale or failed backup; a warning `backup-offsite` when it is `not-configured`, a failure under `-RequireOffsite`. Right after the first deploy, before any run, the check says «no backup yet» and P8 runs one at once.<br>• **The chains** (`scripts/vps/compose-chains.ps1`, `lint-compose.ps1`, `remote-deploy.sh`, `deploy/vps/.env.vps.example`, `init-secrets`): the production and demo chains always run the service; the new keys are generated on the server by `init-secrets`, names printed, values never.<br>• **The log:** each run's lines go to stdout, so Seq has them; no line holds a secret or a full connection string. |
| P-5 | **The backup set, its verification and its encryption (§2, D-70-1, D-70-2).**<br>• **`scripts/ops070-backup.sh`** (inside `hrm-backup`; bash, strict mode), into a staging folder on the repository's disk, removed at the end:<br>&nbsp;&nbsp;– **each database** on the cluster but the templates, as `hrm_backup`: `pg_dump -Fc`, and the row count of every table read in the same exported snapshot (`pg_export_snapshot`, `pg_dump --snapshot`), so the manifest's counts are the dump's;<br>&nbsp;&nbsp;– **the roles:** `pg_dumpall --globals-only --no-role-passwords` as `hrm_backup` (P-3 found what it can read); the passwords come back from the restored `.env` through the bootstrap;<br>&nbsp;&nbsp;– **the documents' volume, the fifteen key rings** (and their certificate when one is in use), **and the other volumes P-3 put in the set** — read through read-only mounts;<br>&nbsp;&nbsp;– **the server's `.env` and secrets folder;**<br>&nbsp;&nbsp;– **`manifest.json`:** the release tag, the time, each database with its size, its last applied migration and its tables' counts, each file of the set with its SHA-256 and size, the versions of PostgreSQL and `restic`, the posture word, the classification's version.<br>• **Verification before a snapshot counts:** every file's SHA-256 is read back against the manifest; `pg_restore --list` succeeds for every dump; the manifest lists every database of the cluster and every volume of the set. Any miss → the run is `failed` at the step `verify`, and no snapshot is tagged as verified.<br>• **Then `restic backup`** of the staging folder, tagged with the date, the release tag and `verified`; the snapshot's id into the catalog. Only snapshots tagged `verified` are offered to a restore by default.<br>• **The key:** `RESTIC_PASSWORD`, generated by `init-secrets` on the server, in the server's `.env`. It reaches `restic` through the environment only. The repository is initialised once, by the first run.<br>• **The `.env` inside the set is protected by that same key.** So a server lost together with the owner's copy of the key means every backup is lost: the final reply's first line, and `docs/OPS_BACKUP_VERIFICATION.md`, say how the owner takes his copy himself — one command he runs over SSH, whose output he stores in a password manager or on paper — and you never run it for him or show its output.<br>• **The Local provider only:** when File.Storage's provider is not Local, the run fails at its first step with «object storage backup is not built», and the document names it as an open item.<br>• **Consistency across databases:** the dumps are taken one after another, so a reference from one service to another may point at a row the other dump does not have yet. The manifest records each dump's start; the relationship check (P-7) reports references newer than the earliest start as «in flight», and fails on older ones.<br>• **Unit tests** (`Ops070ManifestTests`, `Ops070BackupCatalogTests`): the manifest's shape and its comparison with a cluster's list; the catalog's lines; the 26-hour rule, a failed last run, no run yet, an off-site that is not configured. |
| P-6 | **The off-site copy, the retention and the weekly check (§3, D-OPS-5, D-70-5).**<br>• **After each verified snapshot:** `restic copy` to `BACKUP_OFFSITE_REPOSITORY` (with its own credentials and key from the `.env`), when it is set. The data leave the server already encrypted. Its failure makes the run's `offsite` `failed` with the reason, and the run's line says so; the local snapshot stays good.<br>• **Not set → `offsite=not-configured`** in every line; the dedicated check `verify-backup-catalog.sh --require-offsite` fails by name; the smoke warns (P-4). The agent sets nothing here on the server.<br>• **If the owner has already put the off-site keys in the server's `.env`** (P0 reads the key names): use them, initialise the off-site repository, and prove a restore from it in the drill.<br>• **In the lab and in CI,** the off-site repository is a second `restic` repository on another path of the stack, so `copy`, a restore from the copy and the failure case (a path that cannot be written) are proved without a provider.<br>• **Retention:** `restic forget --prune --keep-daily 14 --keep-weekly 8 --keep-monthly 12` after a good run, in both repositories; the removed and kept counts into the catalog. A snapshot holding the manual backups of D-70-4 carries a tag the retention keeps.<br>• **The weekly check:** `restic check --read-data-subset=10%` on a day of the week from the settings; its result in the catalog; a failed check makes the container unhealthy like a failed run. |
| P-7 | **The restore in one command (§4).**<br>• **`scripts/ops070-restore.sh`** (bash, strict mode), on a host with Docker and the release's files: `--repository <path or URL>`, `--snapshot <id>` (default: the newest `verified` one), `--project <name>`, `--target-env <file to write>`, and `--until <step>` / `--from <step>` so an operator can stop and resume; the key from the environment. It refuses a project that already has volumes, unless told `--into-empty-project` and they are empty. Its steps, each timed into `restore-result.json`:<br>&nbsp;&nbsp;1. read the snapshot; check the manifest and every file's SHA-256;<br>&nbsp;&nbsp;2. write the `.env` and the secrets for the target (mode 600), with the isolation values of P-8 when the target is a drill;<br>&nbsp;&nbsp;3. create the volumes; fill the documents, the key rings (and certificate) and the others of the set, owned by user 1654;<br>&nbsp;&nbsp;4. start PostgreSQL empty; restore the roles, then every database with `pg_restore` as the new cluster's administrator, in an order that needs no retry; no `--no-owner`, no `--no-acl`: ownership, grants, policies and `FORCE` come back as they were;<br>&nbsp;&nbsp;5. run `hrm-bootstrap`: it sets the roles' passwords from the `.env`, finds every migration applied, verifies TEN-002C and the two named reads, and seeds nothing over the data. A migration it wants to apply means the release and the snapshot differ: the script says which, and goes on only with `--allow-migrations`;<br>&nbsp;&nbsp;6. start the rest of the chain, and wait for readiness;<br>&nbsp;&nbsp;7. verify (below), and print the result's path.<br>• **`scripts/verify-restore.sh`** grows into the verification after a restore (its single-dump mode stays for its callers):<br>&nbsp;&nbsp;– every table's row count against the manifest, read as `hrm_backup`;<br>&nbsp;&nbsp;– `scripts/verify-restore-relationships.sql` across services, with P-5's «in flight» rule;<br>&nbsp;&nbsp;– `scripts/ops069-rls-readiness.ps1` gives the same verdict as before the backup;<br>&nbsp;&nbsp;– the applications' connections are their roles' (in the posture the snapshot had);<br>&nbsp;&nbsp;– a sample of national numbers read through HR.Core as a user allowed to see them in full, equal to what the same user read before the backup;<br>&nbsp;&nbsp;– a sample of documents downloaded, each with the SHA-256 File.Storage recorded;<br>&nbsp;&nbsp;– a sign-in.<br>• **A restore to the same release is the supported case.** A snapshot older than the release is restored with `--allow-migrations` and recorded; a snapshot newer than the release is refused by name.<br>• **`scripts/restore-postgres.sh`** loses its default user, and says it restores one dump into one database; the document points to the new script for a system. |
| P-8 | **The restored project's isolation (§4, AC-OPS-70f).**<br>• **A drill never touches the system it came from:** its own Compose project name, network, volumes and broker (a fresh RabbitMQ with the definitions from code); no published port but what the drill itself reads, bound to loopback; no edge on a public address; its own Keycloak on the restored `keycloak_db`.<br>• **No outward effect:** every item of P-3's list is off in a drill's `.env` — notifications and mail, the bank and integration files' delivery, webhooks, the Keycloak sync towards anything but the drill's own Keycloak — and a test compares the drill's settings with that list, so a new outward integration fails until it is listed.<br>• **Jobs wait:** background jobs that act on the outside or on time (expiry, retention, notification dispatch, reconciliation) do not run in a drill until it is declared ready — through the switches they already have; where a job has none, one shared switch in `HRManagement.ServiceDefaults` that the job host reads, off by default nowhere but in a drill, guarded in Production so it cannot stay on by mistake (the start-up guard names it, and the demo's and Production's files do not set it).<br>• **The proof:** the drill's broker shows no connection from the source project and the source's shows none from the drill; the drill's logs hold no line of a sent notification; its outbox rows that would have gone out are counted and left. |
| P-9 | **The CI drill, and AC-34 (§5).**<br>• **A new stage job `prodlike-restore`** in `stageJobs[]` of `ci-scope.json` and the `acceptance-stage` matrix of `ci.yml`, with its own stack and both limits from its measured time (QA-066's rule). `prodlike-final` waits for it like the others, and the `Acceptance` check covers it.<br>• **Its script** (`scripts/ci/acceptance-restore-drill.ps1`, started by `scripts/ci/acceptance-job.ps1`), on the production-like stack on the roles, with the acceptance seeds:<br>&nbsp;&nbsp;1. **before:** the class `AcOps70BackupRestoreTests` makes its own data through the product (an employee with a national number in agency A, a document uploaded and scanned, a second agency's document), and records what it will look for; the readiness verdict; the seeded counts;<br>&nbsp;&nbsp;2. **backup:** `hrm-backup` runs once, the real script and image, into a repository on the runner's disk, with a second repository as the off-site;<br>&nbsp;&nbsp;3. **loss:** the whole project down with every volume deleted (`down -v`), and the proof that none is left;<br>&nbsp;&nbsp;4. **restore:** `scripts/ops070-restore.sh` from the off-site copy into the same project name;<br>&nbsp;&nbsp;5. **after:** the checks of P-7, the class's second half, and AC-01 (`Ac01CentralTenantIsolationTests`) on the restored system;<br>&nbsp;&nbsp;6. **`drill-result.json`:** each step's seconds, `measured_restore_seconds` (from the restore command's start to the first successful sign-in), the snapshot's id and age, the databases and volumes restored, every check's result.<br>• **No test class deletes volumes:** the script does the loss and the restore between the two test steps.<br>• **`Ac34BackupRestoreLiveTests` is rewritten** (`[Trait("Plan","70")]`, `[RequiredAcceptance]`): it reads the drill's real result and asserts each item — every database of the cluster restored, the counts equal to the manifest's, the national number read in full by an HR user, the document downloaded with its hash, the sign-in, the readiness verdict, `measured_restore_seconds` present and under the stage's bound. It fails when the result is missing, older than the run, or written by anything but the drill.<br>• **`ci-scope.json`:** `Ac34BackupRestoreLiveTests` and `AcOps70BackupRestoreTests` in `prodLike[]`, `required: true`, in the new stage's group; **`Ac34BackupRestoreLiveTests` leaves `excluded[]`** — the entry is removed because the class now runs, which is how that list closes an item (read `AcceptanceCiScopeTests` and the obligations registry for the form). **`ac-ownership.json`:** AC-34 owner `PLAN-70`, `provesClaim: true`, `legacyContractOnly: false`, its reason rewritten; the AC-OPS-70 rows.<br>• **`scripts/acceptance-backup-restore.ps1`** goes, with whatever only it used; a caller that still needs a single-database restore (AC-OPS-39g) keeps its own. |
| P-10 | **AC-OPS-70a..f and AC-34** (the plan's scenarios), and where each is proved. The lab class is `AcOps70BackupRestoreTests` (`[RequiredAcceptance]`, `[Trait("Plan","70")]`), in the new stage; the server's checks are `AcOps70VpsChecks.cs`; the evidence folders are `AC-OPS-70` and `AC-34`.<br>• **a (the server):** after the deploy and a run, the catalog's last line is `ok` with a `verified` snapshot; `restic check` passes; the container is healthy; the smoke's `backup-nightly` passes. The off-site part: `ok` when the owner configured it, otherwise **blocked by D-OPS-5 by name**, never `Pass`.<br>• **b (the lab):** `hrm_backup`'s password wrong → a `failed` line with the reason (authentication, no password in it), the container unhealthy, `verify-backup-catalog.sh` fails naming `backup-nightly`; the smoke's mapping of that failure to a failed check is proved on the local VPS chain if it starts on this machine, otherwise by a test of the smoke's own code, and the report says which.<br>• **c (the lab):** the script's two halves run apart (`--stage-only`, then `--verify-and-commit`, which a normal run does in sequence); between them the test flips one byte of a dump in the staging folder → the run is `failed` at `verify` naming the file, and no `verified` snapshot is added. No corruption hook lives in the script.<br>• **AC-34 (CI):** P-9.<br>• **d (the server):** the drill of P-15: the target shows an employee with his national number and downloads a document after the restore; the measured recovery time is at most 4 hours and the snapshot's age at most 24 hours.<br>• **e (the lab):** the restore stopped after its volumes step (`--until volumes`, the operator's resume point), HR.Core's key ring emptied by the test, then resumed (`--from databases`) → HR.Core does not become ready, its log names `EmployeePiiKeyRingCanary`'s reason, and the restore's verification fails by that name. So the rings are a required part of the set; the restore has no option that leaves them out.<br>• **f (the lab and the server's drill):** P-8's proof. |
| P-11 | **The old manual backups (D-70-4).**<br>• After the first good run on the server: each folder under `/opt/hrm/backups/pre-plan*` is added to the repository as its own snapshot, tagged `manual` and with its plan, the date from its name — read in place, nothing moved.<br>• Their `SHA256SUMS` are verified first; a folder that fails is listed, not added.<br>• The final report lists each folder with its size, its snapshot's id, and the disk it would free. **Nothing is deleted.** The final reply asks the owner once whether to delete them. |
| P-12 | **Local testing** (the owner's rule of 2026-11-06: what this plan touches; the full suite runs once in CI).<br>• **The plan's filters:** `Ops070\|BackupCatalog\|ProductionConfigurationGuard\|CiStepsParity\|AcceptanceCiScope\|ProductionWiringMatrix` on the unit project; the architecture project; the Testcontainers tests this plan adds or touches.<br>• **The scripts alone, before any stack:** the backup and the restore against a throwaway PostgreSQL with two small databases, two roles, a policy with `FORCE` and a small volume — as `hrm_backup` and back — so their logic is proved in minutes.<br>• **The drill, on a fresh production-like stack** (`RUN_ACCEPTANCE=true`, `ACCEPTANCE_REQUIRE_ALL=true`): the whole of P-9's script, twice — the second run from scratch proves it does not depend on a leftover. Record each step's time.<br>• **The negatives** (b, c, e, f) on the same kind of stack.<br>• **A restore into a second project beside a running first one** (P-8), once, as the server's drill will do it: the two do not touch.<br>• **On the stack, before and after the drill:** the seeded counts of `scripts/acceptance-verify.ps1` (`DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86, and the others it prints); the readiness verdict; the applications' connections.<br>• **The stages this plan's compose changes reach:** the least-privilege stack's two classes, and the `journey` group on the production-like stack — the base files changed under them.<br>• **The local VPS chain** (`deploy/vps/.env.vps-local`), if it starts on this machine: the chain with `hrm-backup`, one run, the smoke.<br>• **E2E:** in CI only. Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-13 | **What this plan changes for older tests and checks** (each adapted with its meaning kept).<br>• **AC-34:** from a dump of five databases to the drill (P-9). **AC-OPS-39g** keeps its own clone.<br>• **Tests that name `postgres-backup`, `minio-backup`, the profiles `backup` and `minio`, or the 17 release images** (`ProductionWiringMatrixTests`, the compose lints, `Ops038` and `Ops036` tests, the bundle's tests, the server checks that count containers or images): follow the new service and the eighteenth image. A server check that counts 21 containers counts what the release now runs.<br>• **`AcceptanceCiScopeTests`, `CiStepsParityTests`, QA-066's tests:** the new stage and its limits.<br>• **The dated-obligations registry:** the `excluded[]` item for AC-34 is gone by work; nothing else in it changes. Run `scripts/qa/dated-obligations-check.ps1 -AsOfDate 2027-01-22` and record what it prints.<br>• **The scripts that the old backup path used** (`backup-postgres.sh`, `backup-minio.sh`, `backup-offsite-sync.sh`, `restore-minio-drill.sh`, `restore-pitr-drill.sh`, `backup-all-databases.ps1`): each is kept with a caller, or removed with its references; none stays as a second way to back up that nobody tests. |
| P-14 | **The demo server's facts, and its first backups.**<br>• **This release changes there:** one new container (`hrm-backup`), one new image, new `.env` keys (generated on the server), a repository folder `/opt/hrm/backups/restic` (700) and its catalog; the old profile services were never running. No application code path changes; no migration is expected.<br>• **The disk budget** from P0's sizes: the repository after the first run and after the manual backups are added, a drill's second copy of every volume, the pull of the new image. If the drill's copy does not fit with 15 GB to spare, see P-15.<br>• **The first run** is started by hand right after the deploy (the container's own «run now» command), then verified: the catalog's line, the snapshot, `restic check`, the health, the smoke.<br>• **The schedule's proof:** if the session is still running at the server's 02:30, read that run's line. If it is not, the schedule is proved in the lab with a time a few minutes ahead, and the final reply tells the owner which line to look for the next morning.<br>• **The picture** (`scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <tag>`) before the deploy, and `-Compare` after the checks and after the drill: nothing moves outside the declared scopes of the checks that write. The backup and the drill write nothing into the demo's data.<br>• **This plan's server checks** (`AcOps70VpsChecks.cs`): read-only (the catalog, the health, the repository's check, the smoke's lines), and the drill's check, which declares what it creates on the host with `[VpsWrites]` — a second project and its volumes, removed at its end. |
| P-15 | **The demo server: the deploy, and the drill** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** the release branch is pushed (P7), and the running tag is on `origin/main` (`git branch -r --contains 86c218698944`).<br>• **The last manual backup:** `pg_dumpall` under `/opt/hrm/backups/pre-plan70-<utc>/` (700/600), verified as before. **The disk:** at least 15 GB free before the pull; below that, remove unused images of release tags older than the running one — never the running tag's, never Seq's volume, never a backup.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-70 -f action=build`, find its run, and wait in short polls (about 15 minutes). 18 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed.<br>• **The new keys first:** `scripts/vps/deploy.ps1 -Tag <sha12> -PrepareOnly`, then `deploy/vps/init-secrets.sh` from the release on the server (names printed, values never); then the deploy, and again at once if it stops at `keycloak-reconcile`. Then every container running, the readiness, the first backup (P-14), the smoke.<br>• **The manual backups into the repository** (P-11).<br>• **The drill (D-70-3), in a quiet hour of the demo** (not while the owner's demo session is on; the server's night if the session allows):<br>&nbsp;&nbsp;1. **measure first:** the memory and disk free, what the drill needs (from the local runs), and the margin left for the demo. The drill's services run with memory limits;<br>&nbsp;&nbsp;2. **the project `hrm-restore-drill`** on the same host: every database, the documents and the key rings restored from the newest `verified` snapshot (from the off-site copy when it is configured), counted against the manifest; the services started are PostgreSQL, the drill's own RabbitMQ and Keycloak, the gateway, HR.Core, File.Storage, and what those three need to answer — the rest of the chain is not started, and the report says so;<br>&nbsp;&nbsp;3. **the proof,** reached only from the server itself or through an SSH tunnel: a sign-in the way the server checks sign in, an employee shown with his national number in full, a document downloaded with its hash; P-8's isolation proof against the demo's broker;<br>&nbsp;&nbsp;4. **the numbers:** the recovery time from the restore command's start to the first successful sign-in (RTO), the snapshot's age at that start (RPO), each step's seconds; into `docs/OPS_DR_VERIFICATION.md`'s table of drills, as «a drill on the same host, reduced set»;<br>&nbsp;&nbsp;5. **removal:** the drill's project, volumes, network and its restored `.env` gone; the proof that nothing is left (`docker compose -p hrm-restore-drill ps -a`, the volumes' list, the disk); the demo healthy, its picture unchanged.<br>• **If the server cannot hold the drill beside the demo** (the measurement of step 1 says the demo's margin would be lost): do not start it. AC-OPS-70d is recorded as blocked by D-70-3 with the measurements, the restore to another host stays proved by CI's drill and the local one, and the final reply puts the second server first for the owner. Never stop or shrink the demo to make room.<br>• **Then** every server check (P8).<br>• **The rollback of the release:** `scripts/vps/deploy.ps1 -Rollback` brings back `86c218698944` from GHCR; the older release does not know `hrm-backup`, so its container is removed by the deploy, and the repository, the catalog and the new `.env` keys stay, unused. Record it in `OPS_VPS_SINGLE_HOST.md`.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn: remove the drill, or roll the release back, prove the demo works, and record the downtime. |
| P-16 | **The evidence and the documents.**<br>• **Nothing under `acceptance-evidence/` is committed by this plan,** and the sixteen cards' lines are not touched.<br>• **AC-34's and AC-OPS-70's evidence of record** are the folders in the artifact of the PR's last green run, and then of `main`'s first full green run after the merge: name both runs in the final report. The server's part (a, d, f) is under `artifacts/plan70/vps/`, summarised in the report.<br>• **After the merge** `scripts/acceptance-baseline-validate.ps1 -Committed` says the committed summary is older than the code: expected until the next refresh (PLAN-83).<br>• **`docs/OPS_BACKUP_VERIFICATION.md`:** each item ticked only with a reference to its evidence (a run, a catalog line, a drill's row); an item this plan could not prove stays unticked with its reason and owner. A section «مفتاح المستودع»: what the key protects, how the owner takes his copy, what losing it means.<br>• **`docs/OPS_DR_BIA_RTO_RPO.md`:** the targets rewritten for the single host (nightly backup: RPO at most 24 hours; RTO at most 4 hours), with the measured values beside them; what CNPG and WAL would add stays as a later option (after G2).<br>• **`docs/OPS_DR_VERIFICATION.md`:** the table of drills, with this plan's rows (CI's, the local one, the server's or its blocked reason).<br>• **`docs/OPS_VPS_SINGLE_HOST.md`:** the backup service, the schedule, where the repository is, the restore procedure step by step as an operator would run it on a new host, the drill and its removal, the rollback note, the table of what this plan left on the server.<br>• **`docs/OPS_BACKUP_TOPOLOGY.md`:** the classified set (P-3).<br>• **The cards OPS-003 and OPS-004** (`docs/completion-backlog/03-P2-SCALE-AND-RELIABILITY.md`): their evidence lines name what is now live; their status follows the closure rule — live evidence, a CI run, and the owner's signature, which only he writes.<br>• **The «الحالة» lines** of G-OPS-06, G-OPS-03 and G-OPS-04 say what is done and name the run. |
| P-17 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>2. Only when every check is green: `gh pr merge <n> --merge`, in the same turn. The server's drill does not hold the merge back, and the merge does not wait for it once the checks are green; both are finished in this session.<br>3. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it. If the fix changes an image the demo runs, build and deploy that head before the drill.<br>4. `main` is strict: if another PR merges first, merge `origin/main` into the branch and wait for the rerun.<br>**Never** push to `main` directly, force-push, or commit evidence. |
| P-18 | **No regression of PLAN-25, PLAN-36..69, FIX-CAREERS-REF and DEMO-PAY.** These stay green:<br>• **every acceptance class** that `ci-scope.json` lists as required, wherever it runs;<br>• **the payroll:** every existing payroll result, unit for unit;<br>• **PLAN-69's rules:** the roles and the guards (`Ops069SystemBypassArchitectureTests`, the hosted-services and consumers lists, TEN-002C's checks), `ThrowOnMissingTenant` on the test stacks, the readiness script's verdict;<br>• **PLAN-68's rules:** the header's source, the redaction, the evidence rule, the SQL guard and the fixtures' index, `VpsCheckWriteDeclarationArchitectureTests`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `ScriptInvocationArchitectureTests`, `AcceptanceSkipPatternArchitectureTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`, `V1DocTruthValidatorTests`;<br>• **the scripts:** the validate scripts of PLAN-50..64 and `ux067`, `syr001`, `syr003`, `pol049`; `scripts/vps/lint-compose.ps1` (both chains, both postures); `scripts/int037-wiring-check.ps1`; `scripts/v1-doc-truth-validate.ps1`. |

## Scope boundaries

**Out of scope** (from the plan):
- **WAL archiving and point-in-time recovery** (data loss under an hour): after G2, if the owner asks (D-OPS-5).
- **High availability and a second region** (OPS-001, OPS-002): G3.
- **A mail or message alert, and full monitoring:** OPS-H, wave 2B. Until then the failure shows in the container's health, in the smoke, in Seq and in the server check.
- **The drills** AC-17, 18, 22, 35, 36: OPS-F and OPS-H (wave 2B), OPS-I (wave 3).
- **Object storage:** its backup, and the `ObjectStorage` test category.
- **The demo's move to `least-privilege`,** and the decision on its audit rows (D-69-4).
- **A drill on a second server:** the owner provides it (D-70-3).
- **The dated obligations, the signatures, the cards' closure.**

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- a generated env file; a repository's key, a role's password, an S3 credential, in any file; a restic repository or any part of one; a dump; a restored `.env`;
- another task's prompt or progress file, or a helper of the local image builds or of the push;
- test-rewritten `testdata/*/out/*.json`, or **anything under `acceptance-evidence/`**;
- a screenshot or any other image;
- any secret, token or connection string with a password (templates keep their placeholders), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, FIX-WF46J's PR, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- **print, log, echo, copy off the server or commit the repository's key or any value of the server's `.env`;** pass one in argv; show the owner's retrieval command's output;
- **invent, create, sign up for or pay for an off-site provider,** or send any backup to a place the owner did not name;
- **delete a backup on the server** — a `pre-plan*` folder, a snapshot outside the retention's own rule, the repository;
- **connect the backup as the administrator,** give `hrm_backup` a new right, or give any role `BYPASSRLS` or `SUPERUSER`;
- restore **over** a running system, into the demo's project, or into volumes that hold data; run a drill that can reach the demo's broker, its Keycloak, its volumes or a public address;
- stop, restart or shrink the demo's services to make room for a drill; run a drill while the measurements say the demo's margin would be lost;
- let a restored project send a notification, a mail, a file or a message to the outside;
- swallow a failure: `|| true`, an unread exit code, a `failed` step recorded as `ok`, a snapshot tagged `verified` without its verification;
- tick an item of `OPS_BACKUP_VERIFICATION.md` without its evidence; write a signature, mark a card «Done», touch the sixteen cards' lines, or commit evidence;
- do the demo's posture switch, or change, move or delete its audit rows;
- renew an exception or move a date;
- make a test pass by weakening its assertion, allowlisting it, marking it not required, moving it out of CI, or excluding it; let AC-34 read a result the drill did not write;
- hide a product defect: a failing claim stays `Fail` with its owner;
- add a CodeQL baseline entry, a gitleaks entry, a row to any ceiling list or allowlist, or shrink a ratchet;
- on the demo: add a realm user, write a Keycloak user, run anything inside the Keycloak container, or write outside a check's declared scope;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers or volumes;
- rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, or delete a CI step;
- leave the demo server down, or a drill's project standing, at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4). The plan file's absence is not one.
- **A complete backup cannot be taken as `hrm_backup`** — something a restore needs can be read only by the administrator, and the bootstrap's files cannot rebuild it: name it and the options.
- **A restore cannot bring back the roles, the ownership or a policy exactly** without a manual step: name the object.
- **An existing payroll result would change.**
- **A required class of an earlier plan turns red** on this branch for a reason this plan cannot fix without changing that plan's design (its owner named).
- **12 GB free for an image build or a local drill cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-15).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server step fails,** and neither the drill's removal nor the rollback brings the demo back.

Not a stop: no off-site provider (the step is off and loud); the server too small for the drill (AC-OPS-70d blocked by D-70-3, the plan finishes without it).

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process and read the power (P-2). Check the Preconditions.
2. `git switch -c feature/plan-70-ops-backup-restore origin/main`. Bring in PLAN-69's merge note, the plan file if it is anywhere, and this prompt file (P-1).
3. **The baseline** (P-3): the server's readings, the classified set, what a read-only role can dump, the outward effects, the manual backup and restore in the lab (on the stack you start for it, brought down after), how the server checks sign in. One read-only subagent may take the outward effects and another the volumes' classification.
4. If port 22 is blocked, record it, and take the server's readings at the start of P8.

Commit: `chore(ops070): baseline — the server's backups and sizes, every volume and host path classified, what the backup role can dump, every outward effect of a started system, today's scripts tried in the lab`.

## P1 — The backup image, the service and its health (§1; P-4)

- **The `hr-backup` image and its pins; the service `hrm-backup` in place of the two profile services; the schedule; the catalog; the health rule in `verify-backup-catalog.sh`; the smoke's two checks; the chains, the example env file and `init-secrets`.**
- **Tests:** `Ops070BackupCatalogTests`; the compose lints for both chains and postures; `ProductionWiringMatrix`; the tests of P-13 that name the old services or count the images.

Commit: `feat(ops070): a backup service every deploy runs — one pinned image with the PostgreSQL client and restic, a schedule, a catalog line with a status and a reason per run, a health check and a smoke check that fail on a stale or failed backup`.

## P2 — The backup set, its verification, the off-site copy and the retention (§2, §3; P-5, P-6)

- **`scripts/ops070-backup.sh`: the dumps with their snapshot counts, the roles, the volumes, the secrets, the manifest; the verification; `restic backup`, `copy`, `forget`, the weekly `check`; the refusal on a provider that is not Local.**
- **Tests:** `Ops070ManifestTests`; the script against a throwaway PostgreSQL (P-12), run as `hrm_backup`; the volume-classification test.

Commit: `feat(ops070): a complete, verified, encrypted backup set — every database with its counts in one snapshot, the roles, the documents, the key rings, the secrets and a manifest; a snapshot counts only after its hashes and pg_restore --list pass; an off-site copy when configured, loud when not; retention and a weekly check`.

## P3 — The restore in one command, and its isolation (§4; P-7, P-8)

- **`scripts/ops070-restore.sh`, the verification after a restore, the drill's isolation values and the test that compares them with the outward effects, the jobs' switch where one was missing and its Production guard, `restore-postgres.sh` corrected.**
- **Tests:** the restore against the throwaway PostgreSQL (roles, ownership, a policy and `FORCE` back exactly); the isolation list's test; the guard's.

Commit: `feat(ops070): a restore in one command — roles, databases, documents, key rings and secrets into an empty project, the bootstrap verifying without reseeding, then counts, relationships, row-security readiness, a national number, a document and a sign-in; a restored project reaches nothing outside itself`.

## P4 — The CI drill, AC-34 and AC-OPS-70 (§5; P-9, P-10)

1. **The stage `prodlike-restore`, its script, `AcOps70BackupRestoreTests`, `Ac34BackupRestoreLiveTests` rewritten, `ci-scope.json` (AC-34 out of `excluded[]`), `ac-ownership.json`, the acceptance images with `hr-backup`, the old AC-34 script removed.** Before the first stack, **the reference check** (one read-only subagent) of the classes' paths, fields, texts and personas against the source.
2. **`AcOps70VpsChecks.cs`** (P-14).
3. **Tests:** `AcceptanceCiScope`, `CiStepsParity`, QA-066's; `actionlint`; the obligations check on 2027-01-22.

Commit: `ci(ops070): AC-34 is a live drill — its own stage backs the stack up, deletes every volume, restores from the off-site copy and proves sign-in, a national number, a document and the manifest's counts, with measured_restore_seconds; AC-34 leaves the list of classes kept out of CI; AC-OPS-70a..f`.

## P5 — The old paths and the documents (P-13, P-16)

- **The old backup scripts kept with a caller or removed; the tests that named the old services; the documents of P-16 as far as they can be written before the server phase** (the measured values come in P8 and P9).

Commit: `docs(ops070): the backup set, the key's custody, the restore procedure and the single host's recovery targets; the old backup scripts kept with a caller or removed`.

## P6 — The local stacks, then the independent review (P-12)

1. **The image builds** (P-2). Check the power, the disk and the memory. Record the stack's time to ready.
2. **P-12's order:** the scripts alone; the drill twice; the negatives; the second project beside the first; the counts, the readiness and the connections before and after; the two stages the compose changes reach; the local VPS chain if it starts.
3. The validate scripts of P-18, `down -v`, the local repositories removed, and the committed evidence restored.
4. **The full Testcontainers step on the host,** with CI's filter, read to its end line.
5. **Independent review** (one fresh subagent), before the push. It reads this prompt, the plan if present, and the diff, and hunts for:
   - **a failure that stays silent:** an unread exit code, a `|| true`, a step whose failure still writes `ok`, a missed run nobody reports, a health rule with a hole, a check that passes when the catalog is missing;
   - **a backup that cannot be restored:** something a restore needs and the set lacks, a count that cannot match, a snapshot tagged `verified` too early, a dump the role could not fully read;
   - **a restore that brings back less than it shows:** ownership, a grant, a policy or `FORCE` lost, a role's password not set, a seed written over data, a verification that reads as a role that skips policies;
   - **a secret that leaks:** the key or a password in argv, in a log, in the catalog, in the manifest, in an evidence file, in a process list, in a committed file;
   - **a drill that touches the source:** a shared network, volume, broker or port, an outward message, a job that ran, a leftover after removal;
   - **a destructive command that could run in the wrong place:** a `down -v`, an `rm`, a restore, without a check of the project's name;
   - **AC-34 able to pass without a drill;** a weakened test; a product defect hidden as a test change;
   - **the documents:** an item ticked without evidence, a target that the measurements do not support;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests; rebuild the image a fix reaches, and rerun only what the fixes touch.

Commit: `test(ops070): the drill twice on a fresh production-like stack, the negatives, a restored project beside a running one; review fixes`.

## P7 — `main`, the local gates, the release branch, the PR (P-17)

1. **`main`:** if `origin/main` moved, merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, `ac-ownership.json`, `steps.json`). Rerun the guards and the classes the merge touched. Commit only if the merge needed fixes: `fix(ops070): main merged, conflicts resolved`.
2. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P6's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror`;
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
3. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-70` from `main` (`--no-ff`).
   2. Write `reports/plan70-pr.md` (short), and commit it before the pre-push check compares HEAD.
   3. `git push -u origin release/plan-70`
   4. `gh pr create --base main --head release/plan-70 --title "PLAN-70: a nightly backup that cannot fail silently, a restore in one command, AC-34 as a live drill" --body-file reports/plan70-pr.md`
4. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read whole and fixed at once (P-17). The new stage's limits are looked at again after the first runs.

## P8 — The demo server (P-14, P-15), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-15's condition; read the disk on this machine too.
2. Take the last manual backup, then **verify** it. Take the picture's baseline (P-14).
3. **The disk, the GHCR build of `release/plan-70`, the new keys, then the deploy** (P-15). Record the build's run id and duration, the deploy's stretches, the downtime, and the time to all healthy.
4. **The first backup** by hand, verified (P-14); then **the manual backups into the repository** (P-11).
5. **The drill** (P-15), with its measurements first, its proof, its numbers and its removal — or its blocked reason.
6. **Then check**, with evidence in `artifacts/plan70/vps/` (summarised in the final report, never in `acceptance-evidence/`), with nothing heavy beside the suites:
   1. **The release:** the running tag, every container running and healthy (`hrm-backup` among them), no migration pending.
   2. **Every server check, class by class** — the 120 older ones and this plan's — the browser tours one at a time; the checks that flicker from this machine or from RabbitMQ's health flag rerun alone. The known items (the four blocked for data, the two blocked by D-69-4, `AC_OPS_38…` after 2026-12-21, the six picture checks outside their moment) are recorded as PLAN-69 recorded them.
   3. **The picture again** (`-Compare`): identical outside the declared scopes.
   4. `scripts/vps/smoke.ps1 -RequireIntegrationWiring` green, with `backup-nightly` passing and `backup-offsite` as it is.
   5. **The scheduled run,** if the server's 02:30 falls inside the session (P-14).
   6. Their table — class, result, time — goes into the final report.
7. **If anything fails and cannot be fixed in the turn:** remove the drill or roll back as P-15 says, prove the demo works, and record it. A fix to a server check found here goes onto the release branch (P-17), and the check is rerun.

No commit of server evidence: its summary goes into the final report (P9).

## P9 — The merge and the final report

1. **The merge (P-17), when every check of PR `release/plan-70` is green:** `gh pr merge <n> --merge`, in the same turn. Then `git switch main; git pull --ff-only`.
2. **`main` after the merge:** the push's run, and the next full run — the nightly one if it starts while you work, or a manual one (`gh workflow run ci.yml --ref main`) if the session would otherwise end without it. Wait for it in the turn; name it in the report with AC-34's and AC-OPS-70's results in it.
3. **`reports/plan70-final-report.md`** (English), with these sections:
   1. **For the owner, first:**
      - **the repository's key:** that his own copy does not exist until he takes it, the one command that shows it to him, and what losing it means;
      - **the off-site copy:** configured and proved, or off — and what he must give for it (an S3 address, a bucket, a key pair), with the key names to put in the server's `.env`;
      - **the old manual backups:** their sizes, that they are in the repository now, and the question whether to delete them;
      - **the drill:** done on the same host with its numbers, or blocked with the measurements — and the second server as his item;
      - the line of tomorrow's scheduled run to look for, if the session ended before it.
   2. Summary per phase.
   3. Commits.
   4. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome. No deviation defers part of the plan.
   5. **The baseline:** the server's sizes, the classified set, what the backup role can and cannot dump, the outward effects, what today's scripts did in the lab.
   6. **The backup:** the image, the service, the schedule, the catalog's lines, the health rule, the smoke's checks; the set and its verification; the off-site, the retention and the weekly check.
   7. **The restore:** the steps and their times, what the verification reads, the cases refused.
   8. **The isolation:** the list of outward effects and how each is off, the jobs' switch, the proof.
   9. **The CI drill:** the stage, its steps' times in the PR's runs, both limits, `measured_restore_seconds`; AC-34 before and after.
   10. **AC-OPS-70a..f and AC-34:** each with its evidence.
   11. Unit, architecture, integration and acceptance results; the PR's run and `main`'s full run.
   12. **The server:** before and after, the last manual backup, the new keys by name, the first backup's line, the repository's size, the manual backups' snapshots, the drill's table (or its blocked reason), the table of every server check, the picture's comparison, the rollback note.
   13. **The documents:** each item of `OPS_BACKUP_VERIFICATION.md` with its evidence or its reason; the targets and the measured values.
   14. **Product defects found,** each with its owner plan; what was seen for OPS-H (the alert, RabbitMQ's health check), OPS-F and PLAN-83.
   15. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the image builds, each stack, each local drill, the GHCR build, the deploy, the first backup, the server's drill and the server checks;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 70`.
   16. **A readiness note for PLAN-83's rehearsal:** the command, the target it needs, what was measured, what stays open.
4. **The documents** of P-16, with the measured values. The report and these documents reach `main` in the PR; what is known only after the merge (the merge commit, `main`'s run, a scheduled run's line) goes into the merge note.
5. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR's link, each check's result, the merge commit and `main`'s runs in `reports/plan70-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-70-merge-note`, as the plans before did. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **The demo server backs itself up every night:** a complete, verified, encrypted snapshot in the repository on the server — and off it when the owner has named a provider, otherwise loudly not.
- **A failed or missed backup shows within one cycle:** in the container's health, in the smoke by the check's name, in the server check.
- **One command restores a working system** into an empty project: roles, ownership and policies exactly, the documents, the key rings, the secrets; sign-in, a national number, a document, the manifest's counts.
- **AC-34 is a required live drill in CI** with `provesClaim: true` and `measured_restore_seconds`, and is no longer in `excluded[]`.
- **AC-OPS-70a..f and AC-34 = Pass** in the PR's run and in `main`'s full run, and on the server — or, for the off-site part and the server's drill, blocked by D-OPS-5 and D-70-3 by name with the measurements.
- **The server's drill** is recorded with its measured recovery time and data loss, and removed without a trace; the old manual backups are in the repository, none deleted.
- **A restored project reached nothing outside itself.**
- **The repository's key was never printed,** and the owner knows how to take his copy.
- **`OPS_BACKUP_VERIFICATION.md`'s items** are ticked with evidence or carry their reason; the recovery targets are the single host's.
- **Every existing payroll result is unchanged,** and the older classes keep their meaning (P-18).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- **what the owner must do, first:** take his copy of the repository's key (the command, never its output); name an off-site provider if there is none; say whether to delete the old manual backups; a second server for the drill, if the same-host drill was reduced or blocked;
- the nightly backup: what it holds, when it runs, how a failure shows;
- the restore: the one command, and what it proved;
- AC-34: what it was and what it is now, and the measured restore time in CI;
- the server: the first backup, the repository's size, the drill and its two numbers against the targets, or why it did not run;
- what a restored project cannot do, and how that was proved;
- AC-OPS-70's results;
- the deviations in plain words;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR's link;
- the path of the final report.
