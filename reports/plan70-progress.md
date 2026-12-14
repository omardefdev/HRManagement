Started (UTC): 2026-12-11T08:47:42Z

# PLAN-70 progress

## P0 — preconditions (2026-12-11)

- Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Power: on mains (`ACAD/online` = 1).
- Keep-awake: `systemd-inhibit --what=sleep:idle --who=plan70` PID 562269 (`artifacts/plan70/keepawake.pid`).
- Precondition 1: the checkout was on `fix/ac06-transfer-pick` (not `main` / `docs/plan-69-merge-note`): that branch is PR #74,
  merged into `origin/main` at 2026-12-11T04:41:57Z as `eaed2cae`; tree clean. The only other Claude session in this folder
  (PID 902807, 10 h old) is idle (0 CPU ticks over 8 s, no child process). Recorded as a deviation, not a stop.
- Precondition 2: `origin/main` = `eaed2cae` (PR #74 on top of PLAN-69's merge `d64ae015`, PR #73). The prompt said `d64ae015`.
- Precondition 3: clean (only this progress file untracked).
- Precondition 4: `ssh hrm-vps whoami` = `hrm`; the ED25519 host key's fingerprint matches the prompt's. Server clock UTC (`Etc/UTC`).
- Precondition 5: `omardefdev` (owner) has `repo` and `workflow`; the active `gh` account is `omar2def` (no push): push with the
  owner's token per command, as PLAN-69 did.
- Branch `feature/plan-70-ops-backup-restore` from `origin/main` (upstream unset). Merge note cherry-picked (`cb49b3e5`, same
  patch-id as `540510ac`); `docs/plan-69-merge-note` deleted after the check.
- **The plan file `docs/acceptance-plans/PLAN-70-…` is nowhere** (origin/main, every local and remote branch, the tree, open PRs):
  the prompt is the specification. The prompt was pasted: written to `docs/acceptance-plans/execution/PLAN-70-AGENT-PROMPT.md`
  and committed (`520d6dcf`).
- Open PRs untouched: #68 (FIX-WF46J), #40, #42, Dependabot's.

## P0 — finding: the demo runs on the *_app roles although `.env` says `HRM_DB_POSTURE=demo`

- `.env`: `HRM_DB_POSTURE=demo`, `HRM_DEPLOYMENT_MODE` demo. The deploy of 86c218698944 (09:33:14Z, 2026-12-10) ran with
  `docker-compose.posture-db-demo.yml` (remote-deploy.sh `compose_files`).
- Every container was re-created at 2026-12-10T11:43:22-34Z (inside PLAN-69's server checks, pass 1 09:35-11:49Z) with the
  file list `docker-compose.yml … vps.yml, vps-demo.yml` and **no posture file**: `hr-core-web` and `payroll-web` now carry
  `Deployment__DbPosture=least-privilege` and `Username=<svc>_app` (read 2026-12-11T09:05Z, values hidden).
- Cause: the server checks' `Compose()` helper (`AcOps36VpsBootTests.cs:164`, shared by `AcOps39VpsChecks` — `vps-39f` runs
  `up -d --force-recreate` of every service) hard-codes the chain without remote-deploy.sh's posture files. PLAN-69's report
  says the demo is in the `demo` posture; in effect it has been in least-privilege since 11:43Z (D-69-4's empty-agency audit
  rows are then invisible to the gateway). Not this plan's switch (D-69-4): recorded for the owner; the helper is made to
  follow remote-deploy.sh's chain in this plan (P-13, a server check this plan runs), so the next deploy (which honours `.env`,
  i.e. `demo`) and the checks agree.
- Image build (helper, not committed) started 2026-12-11T09:01:05Z from 520d6dcf; log artifacts/plan70/images/build.log
## P0 — what `hrm_backup` can dump (throwaway PostgreSQL 16.x, the bootstrap's own SQL; 09:10Z)

- `pg_dump -Fc` as `hrm_backup` of a table with ENABLE + FORCE RLS: both agencies' rows, the policy, `FORCE`, ownership
  (`hr_core_migrator`), grants, default ACLs, sequences (`setval`) — all in the dump. `keycloak_db`, `postgres`, the admin's
  own database: dumped. `pg_export_snapshot()` works for it.
- **Large objects: refused** (`permission denied for large object`; `pg_read_all_data` does not cover them). The demo has
  0 large objects in all 18 databases (read 09:12Z). The backup counts them per database first and fails by name if any.
- **`pg_dumpall --globals-only` WITHOUT `--no-role-passwords` succeeds as `hrm_backup`:** `pg_read_all_data` reads
  `pg_authid`, so it CAN read the password hashes (the prompt assumed it cannot). The backup still uses
  `--no-role-passwords` (decision: no hash in the set; the `.env` in the set carries the passwords; the bootstrap sets them).
- Restore into a fresh cluster as its administrator: globals then `pg_restore --exit-on-error` without `--no-owner/--no-acl`
  → ownership, ENABLE+FORCE, the policy, every grant back. The one error: `GRANT pg_read_all_data TO hrm_backup ... GRANTED BY
  <source admin>` (PG16: the grantor needs ADMIN OPTION) and the source superuser itself → the restore filters the globals:
  existing roles are not re-created, the source's superusers are not created, `GRANTED BY` is dropped.
- The 17th `CREATE DATABASE` of the demo's `pg_dumpall` is `hrm_admin` (the administrator's default database, empty).
## Design notes (P0, 09:20Z) — kept here so a resume does not re-derive them

- **Owners on the demo:** key-ring files `600 1654:1654`; file storage dirs `755 1654`; `.env` `600 1001:1001` (hrm);
  `caddy_data` root `700`; `keycloak_import` 644 1001; `bootstrap_results` 600 1654; `/opt/hrm/backups` 700 hrm;
  `/opt/hrm/secrets` absent (no key-ring certificate, D-39-3). → **deviation D1:** `hrm-backup` runs as root inside its
  container with `cap_drop: ALL` + `cap_add: DAC_READ_SEARCH` only (reads any file, writes only what root owns: its
  repository and staging), `read_only` root fs, `no-new-privileges`. No single non-root uid can read 1654/600 and 1001/600
  without loosening a mode (remote-deploy refuses a `.env` that is not 600) or copying a secret.
- **Network:** data network only by default; an overlay `docker-compose.backup-offsite.yml` (egress) is added by
  remote-deploy.sh only when `BACKUP_OFFSITE_REPOSITORY` is set (the data network is `internal: true`).
- **Repository:** bind `${HRM_BACKUP_REPOSITORY_DIR:-/opt/hrm/backups/restic}` (root, 700) and a fixed staging path on the
  same disk (`<dir>/../restic-staging` → `/staging/set`) so every snapshot has one path (one retention group).
- **Off-site:** optional keys documented as comments in `.env.vps.example` (`BACKUP_OFFSITE_REPOSITORY`, `AWS_ACCESS_KEY_ID`,
  `AWS_SECRET_ACCESS_KEY`, optional `BACKUP_OFFSITE_RESTIC_PASSWORD`, default = `RESTIC_PASSWORD`) — not required by check-env,
  never generated by init-secrets (an AWS key cannot be generated).
- **Counts in one snapshot:** one psql session per database: `BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;
  SELECT pg_export_snapshot() \gset`, `\! pg_dump --snapshot=…`, then the per-table counts (query_to_xml) and the last
  migration in the same transaction.
- **Roles:** `pg_dumpall --globals-only --no-role-passwords`; restore filters: no CREATE for an existing role, no source
  superuser, no `GRANTED BY`; the bootstrap then sets every password from the restored `.env`.
- **Migrations on restore:** the manifest carries each database's migration ids; same release tag → after the bootstrap
  every bundle must report 0 applied; another tag → refused unless `--allow-migrations`; a snapshot with a migration id the
  release does not know (newer) → refused by name (the migrator image gains a list of its bundles' migration ids).
- **CI drill:** the acceptance prod-like chain (`hrm-acceptance`; one shared key ring `acceptance_data_protection`, files
  `acceptance_file_storage`) + an overlay `docker-compose.acceptance-restore.yml` that adds `hrm-backup`; the restore
  script takes the chain (files + env file + project) as arguments, so the same script restores the production chain.
- 09:23Z: image build stopped by PID (738728, 741034) after 6 min: the P-8 job hold changes ServiceDefaults (every service image) and the migrator gains its migration lists; images are built once after those changes.
- 2026-12-11T10:05Z: this machine's disk reached 0 MB free (another project's build, /home/omar/projects/AiBro/target, grew to 40 GB); a doc write was truncated and restored from git; the other project then freed its space (40 GB free at 10:07Z). Not touched.
- 2026-12-11T10:16:00Z: image build started from 3893de23 (services one at a time, hr-migrate, hr-backup); load 14 (another project's tests), 26 GB free
- 10:16-10:21Z: the build's first service failed three times: BuildKit could not open my lab's root-owned restic folders under
  artifacts/ while sending the context (the walk fails before .dockerignore applies). Lab torn down (both projects `down -v`,
  folders removed); root-owned drill folders now live outside the repository. Build restarted 10:21Z.
## P-12 scripts alone (lab, 09:50-10:04Z) — results
- Backup as hrm_backup (root + DAC_READ_SEARCH only, read-only fs): 4 databases, 2 volumes, verified snapshot, off-site copy,
  retention, in 10 s. Two script defects found and fixed on the way (pg_dumpall has no -X; the manifest check counted the run's
  own .work folder), each recorded as a named `failed` line — the failure path itself proven.
- AC-OPS-70c logic: --stage-only, one byte flipped, --verify-and-commit → `failed` at `verify` naming databases/app1_db.dump; no
  new snapshot (1 in the repository, the first good one); staging emptied.
- AC-OPS-70b logic: a wrong hrm_backup password → `failed` at `stage`, reason "password authentication failed for user
  hrm_backup"; the password in no line; verify-backup-catalog.sh exits 1 naming backup-nightly.
- Restore (--until databases) from the off-site copy into a new project in 11-16 s: roles, membership, database and object
  owners, ENABLE+FORCE, the policy, grants, the sequence value: identical to the source (diff of a catalog query, both sides);
  the app role sees 0 rows without an agency. First attempt showed database owners lost (a per-database dump restores them only
  with --create) → the restore now drops the empty init-created database and runs pg_restore --create.
- Refusals: existing volumes (no --into-empty-project), non-empty volumes (with it), the live project name `hrm`.
## P4/P5 work in progress (10:20-10:55Z)
- CI drill: `prodLike:restore` stage (ci-scope order/stageJobs/prodLike, AC-34 out of excluded[]), ci.yml matrix entry
  (prodlike-restore, first limits 105/75 min), acceptance-job.ps1 `Invoke-RestoreDrillStage` (Before tests, the drill, After
  tests, AC-01 on the restored system under restored/), scripts/ci/acceptance-restore-drill.ps1, overlays
  docker-compose.acceptance-restore.yml (hrm-backup on the acceptance chain) and docker-compose.acceptance-restore-drill.yml
  (a second project beside the stack), AcOps70BackupRestoreTests (Before: data, b, c; After: national, documents, readiness,
  e, f), Ac34BackupRestoreLiveTests rewritten, ac-ownership AC-34/AC-OPS-70.
- Server: AcOps70VpsChecks (a, a-offsite, manual snapshots, the same-host drill with [VpsWrites]), scripts/ops070-drill-proof.sh,
  ops070-restore.sh --remove; the server checks' Compose() follows remote-deploy.sh's file list (P0 finding).
- P5: old scripts removed (backup-postgres.sh, lib/backup-catalog.sh, backup-minio.sh, backup-offsite-sync.sh,
  backup-all-databases.ps1, verify-restore-relationships.sh, acceptance-backup-restore.ps1, docker-compose.dr-drill.yml); kept
  with callers: restore-pitr-drill.sh and restore-minio-drill.sh (the k8s path, dr-failover-drill.sh), restore-postgres.sh (one
  dump, no default user). Docs: topology (classified set), verification (items + key custody), BIA (single host's targets),
  DR verification (drills table), OPS_VPS_SINGLE_HOST (operator section), and the docs that named the removed scripts.
- Next: when the image build ends — build + unit/architecture filters, commit P4 and P5, then the local stack (P6).
- 10:40-10:56Z, a reference check of the drill's routes, columns and personas against the code (no test run yet) and its fixes:
  agency B's document goes in through svc-hr-core's service upload with agency B's X-Tenant-ID and back through the service
  content route (no agency B persona holds file-storage; AC-OPS-69b's way; no persona added, so the image build in progress
  stays valid); the proof script's `Files` filter is `ScanStatus` (there is no `Status`); a sent notification is HR.Core's own
  line `Candidate notifications: sent [1-9]` (drill test f and the proof script); the sign-in probe reads
  `/api/hr-core/api/lookup/employees` with no redirect followed; the restore's refusal line skips stack frames, prefers the
  canary's own line and no longer ends the script when a container has none (grep under pipefail); the readiness verdict is
  read as `hrm_backup`.
- The catalog fingerprint (P-7) is wired: scripts/sql/ops070-catalog-fingerprint.sql read as hrm_backup on every database
  before the backup and after the sign-in, compared line for line (drill step `catalog`; AC-34 asserts equal, roles > 10,
  policies > 0, FORCE > 0).
- 10:56-11:05Z, more fixes from reading the server checks: restic inside hrm-backup reads `/backup/repository` (the host path
  was used inside the container); a manual folder's snapshot time comes from its name's stamp, else the folder's mtime (all 36
  names carry a stamp); drill test f counts only the broker peers that are addresses (`--silent`, the header is no peer) and
  requires the drill's own broker to have one.
- 10:59Z: the independent review (one subagent, read-only, P6) started early on the whole diff while the images build.
- 11:08Z: this machine's disk at 4.4 GB free during the image build: the build's own per-image cache (BuildKit kept each image's 731 MB source context; the script's prune skipped entries with children) pruned leaves first, only entries of this build since 10:19Z → 15 GB free. Nothing of another project touched.
- 11:10Z: the build stopped itself at hr-movements-web (its low-disk guard, before the prune); resumed from there (SKIP of the nine built images, PID 1518488), its cache prune now leaves-first.
- 11:05-11:25Z, the independent review's findings (all read against the code, all fixed): the restore's result was not JSON once
  a fact came from verify-restore.sh's pretty output (fact() now joins lines; a unit test parses a result with a multi-line
  fact); the drill proof could stop without printing (an exit inside a loop, curl under set -e) — it now always prints one JSON
  naming its step; the set's secrets folder was extracted and dropped — it is now written to /opt/hrm/secrets (drill: its own
  home; `--secrets-dir`), refused when not empty; the live project is refused for every chain and for --remove; a drill never
  writes over an existing .env; an unreadable volume is never "empty"; a failed removal on the server keeps the drill's .env
  (and fails the check) instead of stranding its containers; pwsh 7's DateTime from ConvertFrom-Json and Windows PowerShell's
  native stderr handled; a long lower-case file name is no longer masked (generated keys still are, unit test); a real restore
  with an off-site provider keeps hrm-backup's way out; the restored posture is the one its compose files give. Suspicions also
  closed: retention's grep|head (SIGPIPE) reads a file, a stale lock of a dead pid is removed by name, `dc config | grep -q`
  captured first, a volume that changed while tar read it is read again (3 attempts, then a named failure).
- The catalog fingerprint now also covers role connlimit/validuntil, membership inherit/set, database settings, column ACLs and
  default privileges; tried on a throwaway PostgreSQL 16 as hrm_backup: it failed on `text || "char"` (relkind) — a defect the CI
  drill would have met — now cast; 11 + 6 lines, exit 0.
- 12:06Z: images built — 15 services + rabbitmq (from 10:21Z, resumed 11:10Z), hr-migrate 2028 s, hr-backup 113 s; own build cache pruned (15 GB free). 12:07Z: solution build (Release, -warnaserror) started.
- 12:17Z: solution build (Release, -warnaserror) 0 warnings 0 errors after one fix (a missing using).
- 12:28-12:40Z, the full unit run (13 min, machine load 17-23 from another project's Java/Rust builds): 8116 passed, 4 failed —
  two of mine fixed (the job-order test found a comment before the call; the hold test did not know the acceptance drill
  overlay, which sets the hold from the same required variable), one architecture rule met: an acceptance script reads no .sql
  file (AcceptanceScriptSqlWriteTests). Decision: the catalog fingerprint is an ops tool of its own,
  scripts/ops070-catalog-fingerprint.sh (read-only, hrm_backup), which the CI drill calls and the server proof now also uses
  (the drill's restored catalog against the live one) — the rule is kept, not allowlisted. The fourth,
  GatewayAuditPathRedactionTests.The_prefixes_come_from_the_setting…, is a timing flake outside this change: its regex has a
  250 ms limit and answers "[redacted]" on a timeout by design; it timed out under the load and passes alone (24/24); not
  weakened. The affected classes again: 332 passed + that flake; ArchitectureTests 447 passed; whitespace format clean
  (17 changed C# files); solution build 0 warnings.
- The test run rewrote 136 tracked testdata/*/out/*.json files: restored from git, never committed.

## P4 — CI drill stage, AC-34 live, AC-OPS-70 tests, server checks (status: done locally, not yet run on a stack)
- Decisions: agency B's document via svc-hr-core's service upload (no persona added); the catalog fingerprint as an ops tool;
  the independent review's findings fixed in P1-P3 files too (they belong to this phase's commit).
- Tests: unit (affected classes) and architecture green as above; the acceptance classes compile; their runs are P6.
- Server changes: none. Open: P6 runs the stage locally (twice), its negatives, the second project; P8 the server drill.
- Finished (UTC): 2026-12-11T12:37:49Z
- Next: commit P4, then P5 (the old scripts and the docs), then P6 (local stack).

## P5 — old paths removed, docs (status: done)
- Removed: scripts/backup-postgres.sh, scripts/lib/backup-catalog.sh, scripts/backup-minio.sh, scripts/backup-offsite-sync.sh,
  scripts/backup-all-databases.ps1, scripts/verify-restore-relationships.sh (acceptance-backup-restore.ps1 and
  docker-compose.dr-drill.yml went with P4, whose test asserts them gone). Kept with their callers: restore-pitr-drill.sh,
  restore-minio-drill.sh (the k8s path), restore-postgres.sh (one dump into one database, no default user).
- Left as written: dated studies and reports that name the old scripts (PRG_002's gap study, plan33/plan38 reports) and the
  committed acceptance-evidence (never touched) — they record the past state.
- Docs: topology, verification (items unticked until evidence; key custody and the owner's command), BIA (single host RPO
  ≤ 24 h, RTO ≤ 4 h), DR verification (drills table), OPS_VPS_SINGLE_HOST (operator: backup, restore with --secrets-dir,
  drill, removal), NETWORK_MATRIX, PRODUCTION_RUNBOOK/CUTOVER, DATABASE_MIGRATION_POLICY, ADR-OPS-003, BACKUP_POSTGRES,
  SECURITY_REVIEW_CHECKLIST, TENANT_MIGRATION_RUNBOOK, USER_GUIDE_AR, BUSINESS_PLAN_REPORT, 05-TRACEABILITY. Measured values
  come in P9.
- Tests: the full unit run above ran with these deletions and docs in the tree.
- Finished (UTC): 2026-12-11T12:38:30Z
- Next: P6 — the acceptance prod-like stack locally, the prodlike-restore stage twice.
- 12:40Z: P6 run 1 of the prodlike-restore stage started (acceptance-job.ps1 -Profile ProdLike -Stage prodLike:restore -NoBuild, HEAD e8b7bfe4; images of 12:06Z, their files equal to HEAD's).
- 12:48Z: run 1 stopped before any test: auth-directory-web ended at start (KnownTenantRegistrationService's token request to
  Keycloak hit its 10 s timeout; a failed BackgroundService stops the host) while this machine's load average was 32 (another
  project's Java/Rust/C builds, memory 0 GB free). Environmental, not this change; the partial stack taken down
  (acceptance-reset.ps1: 0 containers, 0 volumes left). Retried when the load fell.
- 12:49Z, P-18's scripts: lint-compose (production 23, single-host 25, single-host-least-privilege 25 services: PASS),
  ux067, syr001, syr003, pol049 (-SkipTests, as CI), int037-wiring-check, v1-doc-truth-validate: all PASS.
- 12:51Z: run 1 started again (load 8.8).
- Seen at 12:51Z (read only, not touched): the owner's dev container hrm-keycloak restarts in a loop (1490 restarts, policy unless-stopped: "Failed to obtain JDBC connection ... postgresql"), a Keycloak start every few seconds; reported to the owner, never stopped.
- 12:52-13:13Z, run 1 (second start): the stack ready in 1113 s (load 9-51: this machine is shared with another project's
  builds and the owner's looping dev Keycloak); Before 3/3 passed (the data, b, c); the drill: backup ok (snapshot 2f3464ca,
  18 databases, 2 volumes, off-site copy 0048a5ad), loss ok (0 volumes, 0 containers left), restore FAILED at its own check
  after the databases step: "14 table(s) without ENABLE+FORCE+policy" — the 14 AuditLogs tables. The catalog read before the
  backup shows them rls=false there too: TEN-002C excludes them by design (TenantRlsExclusions.cs). The restore was faithful;
  verify-restore.sh's rule had ignored the product's exclusions. Run stopped by PID (the After half could only fail), stack
  reset (0 left), drill folder removed (root's files through the hr-backup image).
- Fix: verify-restore.sh excludes exactly TenantRlsExclusions' tables and prefixes (a unit test compares the two lists); its
  row-security read and the employees' read now fail by name instead of piping or "|| :"; the scratch database's drop
  warns instead of "|| true". hr-backup rebuilt (147 s, its scripts equal to the tree's); 65 affected unit tests pass.
- 13:22Z: run 2 started.
- 13:29Z: run 2 stopped before any test: hrm-acceptance-rabbitmq-1 unhealthy at start (load 38: another project's Rust build). Stack reset (0 left). origin/main has not moved (in HEAD).
- 13:35Z: run 2 started again (load 8.9, the other project's build over).
- 13:40Z: run 2 (again) stopped at the stack: rabbitmq unhealthy at 272 s (load 53: the other project started a Tauri/Rust build again). Reset (0 left). Waiting for that project's builds to end before the next start.
- 13:51Z: quiet (load 4.9, no rustc/cargo for 2 min): run 2 started.
- 13:51-14:19Z, run 2: stack ready in 1036 s; Before 3/3; the drill: backup ok (583c4a5b, 18 databases, 2 volumes; off-site
  bd227dfe), loss ok, restore ok in 468 s (from the off-site copy; the row-security check with TEN-002C's exclusions passed),
  ready ok, sign-in ok; the catalog step failed: 666 of 1027 lines "differ". Read: every difference is the order of an ACL's
  items (the same grants, e.g. {archive_migrator=…,archive_app=…} against {archive_app=…,archive_migrator=…}); with each ACL's
  items sorted, before and after are equal (0 of 1027). PostgreSQL keeps no order among an ACL's items; a restore re-grants
  them in its own order. Fix: the fingerprint sorts each ACL's items (still compared item for item), tried on PostgreSQL 16.
  Run 2's After half goes on on the restored stack.
- 14:19-14:28Z, run 2's After half: AC-34 read "Blocked — no drill-result.json": the drill script called
  Write-AcceptanceJsonFile without loading scripts/ci/acceptance-stage-lib.ps1, so its result (even a failed one) was never
  written — a failed drill must read as Fail, never Blocked. Fixed (the library loaded; a unit test checks that every library
  function the drill calls is defined in what it dot-sources). Then this machine's disk reached 0 MB at ~14:20Z (the other
  project's build folder, /home/omar/projects/AiBro/target, was 40 KB right after, emptied by that project): my run stopped
  by name (pkill on the job's and the test host's command lines), this repository's bin/obj deleted (rebuildable) → 35 GB
  free; the orphaned restore of test e (PID 2811447) stopped, its project removed (down -v, 0 containers/volumes/networks),
  the stack reset, the drill's and e/f's folders removed. AC-OPS-70e had started and was aborted by the stop (no outcome).
- 14:35Z: solution rebuilt (0 warnings), 62 affected unit tests pass. 14:45Z: run 3 started (load 5.7).
- 15:16Z: run 3 died in the stack's Keycloak sync: 'No space left on device' — the disk filled again (the other project's target back to 17 GB, growing ~270 MB/min). Reset (0 left). 15:18Z: run 4 started (15 GB free), with a watchdog (artifacts/plan70/p6/disk-watch.sh) logging free space and stopping this run by name under 2 GB.
- 15:20-15:46Z, run 4: the stack started in 1635 s (load 30-44), then acceptance-verify failed BASELINE-01: hr_core_db's
  outbox held 103 messages (7 pending) and did not drain — RabbitMQ had refused HR.Core's quorum-queue declarations at 15:31Z
  ("Cannot declare quorum queue … internal_error", load 40), the same family as runs 2a/2b. HR.Core restarted (my stack's own
  container): the outbox drained to 0 in 10 s. acceptance-verify again: only BASELINE-02 fails (21 gateway audit entries made
  by the first verification's own calls on this 30-minute-old stack — "starts empty" holds right after a fresh start only).
- 15:53Z: run 5 = the stage on that stack (-SkipStackUp: no reset, no start), recorded as such; CI's run is on a
  fresh stack. The disk watchdog stays on.
- 15:54-16:29Z, run 5 (-SkipStackUp on run 4's stack): Before 3/3; THE DRILL OK — backup 28 s (e4c444fa, 18 databases, 2
  volumes, off-site 44cf9d18), loss 6 s, restore 349 s from the off-site copy (read 3, env 0, volumes 1, databases 47,
  bootstrap 114, start 131, verify 52), ready 27 s, sign-in 8 s → measured_restore_seconds 384; snapshot age 17 s; catalog
  equal line for line (1027 lines: 33 roles, 353 policies, 336 FORCE relations); counts on 525 tables equal. After: national
  number, documents, readiness passed; AC-01 on the restored system passed. Failed: AC-34 (FormatException: the drill wrote
  its seconds as 384.0 — PowerShell's rounded double; fixed with [int], unit-asserted), AC-OPS-70e (the restore with the key
  ring emptied started HR.Core healthy — under investigation), AC-OPS-70f (the drill's own broker listed no connection —
  under investigation; the stack's broker had none from the drill, no sent line, FileDrop 338 = 338).
- 16:29-16:32Z: the disk reached 0.3 GB again (the other project's target at 30 GB); the watchdog stopped nothing of mine
  (nothing ran); my stack reset, my lab folder and bin/obj removed; at 16:32Z that project emptied its target (34 GB free) —
  its cycle is ~2 h (14:20Z, 16:32Z).
- Diagnosis of AC-OPS-70e (read from the code): the acceptance chain's applications have no health check, so the restore's
  `up --wait` returned at "running" — before HR.Core's key-ring canary ran and refused; the restore said start ok. A gap in
  the restore, not in the test: fixed — after --wait, an application (*-web, hr-gateway) without a health check counts only
  once its host logged "Application started"; one that exits or restarts three times, or never starts within the wait, is a
  named refusal (the canary's own line). The production chain's applications have health checks (unchanged path).
- AC-OPS-70f: the drill's broker listed no connection at the one moment read (load 30-40; HR.Core's quorum-queue
  declarations are refused under that load, as seen in run 4): the test now waits up to 3 min for the drill's broker to show
  its own connection, then reads the stack's broker.
- 16:41Z: rebuilt (0 warnings), affected unit tests pass; run 6 started (fresh stack, the whole stage).
- 16:42-17:18Z, run 6 (fresh stack, the whole stage): GREEN (exit 0). Stack ready 1142 s, its verification passed (clean
  baseline); Before 3/3; the drill: backup 27 s (513931dd; off-site ecebe5a0), loss 7 s, restore 285 s (read 3, env 0, volumes
  1, databases 34, bootstrap 83, start 150 — every application "Application started" —, verify 14), ready 8 s, sign-in 2 s →
  measured_restore_seconds 296 (an integer), snapshot age 16 s, catalog equal (1027 lines); After 6/6 (national number,
  documents, readiness, e: the restore refuses at start naming HR.Core's canary "حلقة مفاتيح … فارغة", f: the drill's broker
  only its own peers, the stack's none from the drill, no sent line, FileDrop unchanged, notifications unchanged; AC-34);
  AC-01 on the restored system 1/1.
- 17:18Z: run 7 started (fresh stack, the whole stage; the second full pass).
- 17:20Z: P-12's unit filters (Ops070|BackupCatalog|ProductionConfigurationGuard|CiStepsParity|AcceptanceCiScope|ProductionWiringMatrix) 185 passed; ArchitectureTests 447 passed.
- 17:24Z: run 7 stopped at the stack: rabbitmq unhealthy at 321 s (load 46, the other project's Rust build). Reset (0 left).
- 17:35Z: run 7 started again (load 5.8).
- 17:41Z: run 7 again stopped at the stack: rabbitmq unhealthy at 113 s (the other project's Tauri build compiling again, load 25+). Reset (0 left).
- 17:52Z: run 7 started a third time (60 s without the other compiler, load 8.8).
- 17:52-18:31Z, run 7 (fresh stack, the whole stage): GREEN (exit 0) — the second full pass. Stack 1113 s; Before 3/3; drill:
  backup 33 s (bf0bb6b2; off-site e6e0d4bc), loss 9 s, restore 312 s (databases 44, bootstrap 75, start 165, verify 24), ready
  7 s, sign-in 2 s → measured_restore_seconds 322, age 20 s, catalog equal; After 6/6; AC-01 restored 1/1.
- The "after" seeded counts were not read: the job takes its stack down at its end, and my after-run of acceptance-verify met
  no stack (its JSON was the start's own — a comparison of a file with itself, discarded). Fix in the drill itself: it keeps
  the start verification's DATA-* counts and, after the catalog step, runs acceptance-verify -OperationalRun on the restored
  system and requires every DATA-* count equal and no failed check (step "counts"; AC-34 asserts it). Run 8 proves it.
- 18:34Z: run 8 started (fresh stack, the whole stage, with the counts step).
- 18:34-19:01Z, run 8: stack, Before 3/3, drill backup/loss/restore/ready/sign-in/catalog ok; the new counts step failed —
  DATA-EMP 1618 on the restored system against 1617 at the stack's start: the Before half's own employee (and what follows
  from it) — the start is the wrong "before". Corrected: the drill waits until every outbox is empty (nothing in flight), runs
  acceptance-verify -OperationalRun just before the backup and again after the restore (once the outboxes drained again), and
  requires every DATA-* count equal and no check failing that passed before. Run 8 stopped by name, reset, folders removed.
- 19:04Z: run 9 started (fresh stack, the whole stage, counts compared just before the backup).
- 19:04-19:46Z, run 9 (fresh stack, the whole stage): GREEN (exit 0). Before 3/3; drill: backup 71 s (with the outbox wait and
  the verification before it; d376d189, off-site 90ef8a20), loss 6 s, restore 305 s, ready 8 s, sign-in 3 s →
  measured_restore_seconds 315, age 14 s; catalog equal (1027); counts 69 s: 51 DATA-* counts equal just before the backup and
  after the restore (DATA-AUTH 74, DATA-DIRECTORY 65, DATA-SEPARATION 86 — the Before half's employee is provisioned, hence 74/65
  against the seed's 73/64 at the stack's start), the same 9 checks failing before and after (the seed's expectations the
  Before half's rows exceed), none new; After 6/6; AC-01 restored 1/1. Green full passes from scratch: runs 6, 7, 9.
- 19:48Z: the stages the plan's changes reach started: prodLike:journey, prodLike:leastpriv (one job).
- 19:48-20:19Z, the stages the plan's changes reach (one job, fresh stacks): prodLike:journey 1/1 (stack 1051 s), the least-
  privilege stack's classes 9/9 (stack 233 s). Exit 0.
- The local VPS chain (deploy/vps/.env.vps-local) not started on this machine: it needs the 18 release images under
  localhost:5001 names and writes root-owned folders under artifacts/ (BuildKit's context walk failed on such folders at
  10:16Z), on a disk another project fills every ~2 h. The same chain, with hrm-backup, runs on the server in P8 (deploy, one
  backup by hand, the smoke); lint-compose validated its files (single-host 25 services, both postures).
- 20:20Z: the full Testcontainers step started (CI's command and filter).
- 20:29Z: that first Testcontainers run lacked CI's RUN_TESTCONTAINERS=true (372 skipped; one test without the guard failed 'Container not started'): not counted; rerun with CI's environment.
- 20:30-21:01Z, the full Testcontainers step with CI's command, filter and RUN_TESTCONTAINERS=true: 400 passed, 1 skipped
  (Ops038's end-to-end migrator test needs HRM_MIGRATE_IMAGE, which CI does not set either) — run alone with
  HRM_MIGRATE_IMAGE=hr-migrate:local (the image now carries its migration lists): 1/1 passed (3 min).

## P6 — local stacks, drills, negatives, review (status: done)
- The image builds: 15 services + rabbitmq (from 10:21Z, resumed after the low-disk guard), hr-migrate 34 min, hr-backup;
  stack ready 1036-1635 s (load 5-50 from another project's builds on this machine).
- The drill: three full green passes of the whole prodlike-restore stage on fresh stacks (runs 6, 7, 9): measured restore 296 /
  322 / 315 s, snapshot age 16 / 20 / 14 s; catalog equal line for line; 51 DATA-* counts equal before/after (run 9); the
  negatives b, c (Before) and e, f (After) and the national number, documents, readiness, AC-34, AC-01 on the restored system.
- Defects found by the runs and fixed (each with a test): TEN-002C's excluded tables in the restore's row-security check; the
  drill's result never written on failure (a library not loaded); ACL item order in the fingerprint; seconds written as
  doubles; the restore's start trusting "running" where no health check exists (e); the after-counts compared with the
  wrong "before" (now just before the backup, outboxes drained). The drill gained the "counts" step.
- The stages the plan's changes reach: journey 1/1, least-privilege 9/9. P-18's scripts: all PASS. Testcontainers: 400 + 1.
- Not done here: the local VPS chain (reason above; P8 runs the chain on the server).
- Environment events (not this change): five stack starts lost to RabbitMQ health/quorum-queue refusals under another
  project's builds, two to this machine's disk at 0 MB (that project's target, ~40 GB, emptied every ~2 h); the owner's dev
  hrm-keycloak restart loop (1490+ restarts) left untouched.
- Finished (UTC): 2026-12-11T21:06:30Z
- Next: P7 — main (not moved at 13:29Z; check again), local gates (Testcontainers done above; build; the local CI steps in a
  fresh clone; prepush), release/plan-70, the PR.
- 21:10Z: P7 — origin/main not moved (in HEAD). Local CI steps started in a fresh clone of 9409d03f (/home/omar/plan70-ci-clone; run-steps.sh --all --continue-on-error --skip "Verify Docker builds"; compiler servers and node reuse off; summary artifacts/plan70/ci-local-run1).
- 21:12Z: that run stopped by PID tree (the pre-push check needs the summary of the pushed head: the CI steps run on release/plan-70's head, as PLAN-69's did).
- 21:12Z: release/plan-70 = 92c4b58e (origin/main + the feature --no-ff + reports/plan70-pr.md). Local CI steps started in a fresh clone of it (/home/omar/plan70-ci-clone; --all --continue-on-error --skip "Verify Docker builds"; compiler servers and node reuse off).

## P8 — the demo server (started beside P7's local CI run)
Server changes, each with its undo, as made:
- 21:13:37Z backup /opt/hrm/backups/pre-plan70-20261211T211337Z (700; files 600): pg_dumpall.sql 143,588,481 bytes, 17 CREATE
  DATABASE, the completion line, env.backup (from /opt/hrm/shared/.env), SHA256SUMS verified. Undo: delete the folder.
Read-only (21:11Z): running 86c218698944 (on origin/main), 21 containers (seq without a health check), disk 24 GB free, 17.4 GB
memory available, load 4.5.
- 21:16-21:19Z, today's (removed) scripts in the lab, from git (1e9e93b5), against two throwaway PostgreSQL 16 servers (16
  databases owned by a migrator role, hr_core_db's table under ENABLE+FORCE, a policy and an app grant): backup-postgres.sh as
  hrm_backup → 16 dumps, 16 catalog lines, exit 0 — no roles, no hrm_admin/postgres databases, no documents, key rings or
  .env, no counts; restore-postgres.sh --create-db into an empty server → "Restore complete", but the table is owned by the
  administrator (source: hr_core_migrator), its ACL is empty (hr_core_app's grant gone), and no application role exists:
  the applications could not read their own data. ENABLE+FORCE and the policy came back. Lab removed.
- 21:38Z: disk at 4.9 GB during the CI run (the clone's build + the other project's target at 20.8 GB): this plan's hr-migrate:local image removed (5.15 GB; rebuildable, not used by any CI step here).
  Then this plan's build cache pruned (leaves first, entries since 10:19Z only): 13 GB free.
- 21:16-22:46Z, the local CI steps on release/plan-70's head 92c4b58e (fresh clone, compiler servers and node reuse off):
  5405 s; 92 passed, 1 failed for this machine ("Generate coverage report": the global reportgenerator started under the
  system's .NET 9 — no DOTNET_ROOT; rerun alone in the clone with DOTNET_ROOT=$HOME/.dotnet → passed, as PLAN-64/68), 1 not
  run ("Verify Docker builds", --skip: every image was built from this tree in P6, CI builds them, and P-2's 12 GB for an
  image build was not free here). Final: 93 passed, 1 not run. Unit 8122/8122, architecture 447, integration 718 (+4
  skipped), Testcontainers 400 (+1), the Release build with -warnaserror among them.
- Pre-push (plan035-prepush.ps1 -AllowNotRun "Verify Docker builds" -Branch release/plan-70): gitleaks, actionlint, cilocal,
  forbidden, nonprod, signatures — PASS.
- 22:47Z release/plan-70 pushed (92c4b58e; the owner's token for that command, the active gh account unchanged); PR #75
  https://github.com/omardefdev/HRManagement/pull/75 opened; its CI run 48892370132. 22:48:50Z GHCR build of release/plan-70:
  deploy.yml run 48892406778 (action=build, tag 92c4b58ee5a6).
- 22:50-22:58Z picture baseline (refresh-picture.ps1 -Baseline -DeployTag 92c4b58ee5a6): running 86c218698944, 40 values, 507
  tables (artifacts/vps/picture.env).
- 22:59Z deploy.ps1 -Tag 92c4b58ee5a6 -PrepareOnly stopped before any server change: the bundle's own gitleaks (default rules)
  read scripts/ops070-restore.sh:47 `SECRETS_DIR=""` with the next line's `WAIT_SECONDS=` as a generic key — a false
  positive; no allowlist entry: the variable now leads the declarations line (dfb9b6be, release/plan-70); the bundle of
  dfb9b6be3400 scans clean locally. Pushed; GHCR build of 92c4b58e (48892406778) cancelled, new build 48894176705 for
  dfb9b6be3400; the PR's CI restarted (48894175099).
- 23:01:02-23:14:19Z GHCR build 48894176705 (dfb9b6be3400): 18 images, success (13 min 17 s).
- 23:15Z deploy.ps1 -Tag dfb9b6be3400 -PrepareOnly (30 s): /opt/hrm/releases/dfb9b6be3400 extracted. Undo: delete the folder.
- 23:15Z /opt/hrm/shared/.env copied to .env.bak-plan70-<utc> (600); init-secrets.sh: generated RESTIC_PASSWORD; example
  defaults BACKUP_CHECK_WEEKDAY, BACKUP_SCHEDULE; 86 keys unchanged (names only printed). Undo: restore the .bak copy — but
  the repository made with this key would then be unreadable: keep the key once a backup exists.
- 23:15:48-23:27:41Z deploy.ps1 -Tag dfb9b6be3400: exit 0, 713 s (pull 309 s, up 280 s, bootstrap 73 s, keycloak-reconcile 92 s,
  all healthy 17 s after up); deployed dfb9b6be3400 (previous 86c218698944); 22 containers (hrm-backup new, healthy); the
  deploy's smoke: no Fail, backup-nightly Warn (no backup yet), backup-offsite Warn (no ok run yet). Disk 17 GB free. Undo:
  scripts/vps/deploy.ps1 -Rollback (86c218698944 from GHCR; hrm-backup removed, the repository and keys stay).
- 23:28:09-23:28:39Z the first backup by hand (docker exec hrm-backup backup-now, 34 s): ok, snapshot 80aeccd9 verified, 18
  databases, 16 volumes, 36 files, repository 31,211,884 bytes, off-site not-configured, retention 1 kept; restic check: no
  errors; verify-backup-catalog: backup-nightly OK, backup-offsite NOT-CONFIGURED; health healthy. /opt/hrm/backups/restic is
  700 root (the container's). Undo: none needed (a backup).
- 23:29-23:31Z P-11: every /opt/hrm/backups/pre-* folder (35, pre-plan70 included; 1,918 MB) verified by its SHA256SUMS and
  added as its own snapshot tagged manual (95 s; 35 snapshots; none refused); read in place, nothing moved or deleted;
  repository 364,488,901 bytes after. The per-folder table: artifacts/plan70/vps/manual-table.txt (name, size, snapshot).
  Undo: `restic forget <id>` per snapshot (never needed; the folders are untouched).
- 23:35Z (P-15's disk rule, for the drill): the images of seven release tags older than the running dfb9b6be3400 and the
  previous 86c218698944 removed (0f59b5c63236, 4eccb1f269a0, 59015cd07ac0, 61d2711d4d20, 6c2989498f62, 83e986664713,
  e64a0f7e65be; 17 references each; never the running or the previous tag's, nothing else): 16.9 GB → 58.7 GB free. Undo:
  `docker pull ghcr.io/<owner>/hrmanagement/<image>:<tag>` (in GHCR).
- 23:36Z the same-host drill (AC-OPS-70d/f) started — server 02:36 Damascus, a quiet hour.
- 23:35-23:37Z drill attempt 1: refused at its read step — "pull access denied for hr-backup": the restore chose its reader
  image before the target .env existed and fell back to hr-backup:local on the single host. Nothing was created (its folder
  removed by the check's finally; 0 containers, 0 volumes). Fix (release branch): the restore takes the registry from the
  environment, refuses by name when it cannot know it ("HRM_IMAGE_REPO … or --backup-image and --migrate-image"), and
  recomputes the images once the restored .env exists (unit test); the drill check passes the running release's images
  explicitly (the registry read from the live .env, not a secret), so the deployed release's script runs unchanged.
- 23:41:54-23:58:18Z drill attempt 2 (AC-OPS-70d/f): restored the newest verified snapshot 80aeccd9 into hrm-restore-drill —
  read 13 s, env 1 s, volumes 49 s (16), databases 185 s (18), bootstrap 143 s, start 348 s (8 containers: the gateway,
  file-storage, the edge and what they need), verify 21 s (posture demo) → RTO 803 s (restore start → first sign-in), RPO
  817 s (the snapshot's age at the start). Proof: sign-in through the drill's edge (1 attempt), 3/3 national numbers equal to
  the live system's, 5/5 documents' storage hashes, the catalog equal to the live one (1027 lines, 0 different), isolation (no
  foreign broker peer either way, no sent line, notifications unchanged) — but the API download of one document by its
  uploader (hradmin) answered 404, so the check failed. Removal: containers 0, volumes 0, networks 0, folder gone.
- 23:59Z probe (a write to the demo, recorded): the same request on the live demo as hradmin (the proof's sign-in function,
  password on stdin) also answered 404 (presigned-url and metadata) — not a restore defect: on the demo only e2e-file-ops holds
  the file-storage role. It left on the live system one sign-in's gateway audit rows and File.Storage's two denied-access log
  rows. Undo: none (audit rows are kept by design).
- 00:00Z 5cc904bb29d0 on release/plan-70 (the two drill fixes, the operator's restore command); pushed; GHCR build 48902601424.
  The PR's CI restarts on it (the run on dfb9b6be had one unit failure: Sep062SagaCompensationTests.A_cancel_after_another_party_
  faulted… — a MassTransit harness wait on the runner, untouched by this plan, green in every local run; superseded by the push).
- 00:03-00:11Z picture baseline again (refresh-picture.ps1 -Baseline -DeployTag 5cc904bb29d0 -Label before-redeploy): running dfb9b6be3400, 40 values, 507 tables — the checks' expected tag is the one deployed next; the first reading (before-deploy, before any PLAN-70 deploy) is kept for the final comparison.
- 00:01:36-00:16:57Z GHCR build 48902601424 (5cc904bb29d0): 18 images, success.
- 00:17:17-00:28:55Z deploy.ps1 -Tag 5cc904bb29d0: exit 0, 698 s (pull 277 s, up 245 s, bootstrap 95 s, keycloak-reconcile
  47 s, all healthy 23 s after up); previous is now dfb9b6be3400 (86c218698944's images kept: `deploy.ps1 -Tag 86c218698944`
  returns to the release before PLAN-70). Smoke: no Fail; backup-offsite Warn (not configured); backup-nightly passes.
- 00:29:25-00:42:24Z drill attempt 3 (5cc904bb29d0): read/env/volumes/databases/bootstrap ok, start 293 s, verify 16 s; proof:
  sign-in, 3/3 national numbers equal to live, 5/5 storage hashes, catalog equal to live (1027, 0 different), isolation all
  zero, notifications unchanged (Expired:1 → Expired:1) — but the API download answered 404 again, now as e2e-file-ops. Read
  (read-only): every clean document on the demo (33) is Pending, Private, unreferenced, uploaded by hradmin (32, no
  file-storage role) or svc-hr-core's account (1): File.Storage serves a private document only to its uploader holding the
  role, so the API serves none of the demo's documents to anyone. The proof now takes a document uploaded by a role holder,
  and says by name when the system has none (the storage hashes stand; CI's drill proves the API path). Removed again: 0 left.
- PR CI on 5cc904bb: the same unit failure (Sep062SagaCompensationTests…): QA-034's known cause (MassTransit's harness gives up
  after its inactivity window under the full run's load; Hcm029CandidateAcceptedV4Tests fixed it the same way): the harness
  waits 30 s/90 s; the assertions unchanged. Sep062 67/67; the full unit suite 8123/8123 locally.
- 00:47Z 0367e4ba8ada pushed (the proof's API rule, the saga test's wait); GHCR build 48908273203. 00:47-00:54Z picture baseline again (-DeployTag 0367e4ba8ada -Label before-redeploy2): running 5cc904bb29d0, 40 values, 507 tables.
- 00:47:03-00:59:53Z GHCR build 48908273203 (0367e4ba8ada): 18 images, success.
- 01:00:19-01:12:55Z deploy.ps1 -Tag 0367e4ba8ada: exit 0, 756 s (pull 229 s, up 256 s, bootstrap 99 s, reconcile 54 s, all
  healthy 133 s after up); previous 5cc904bb29d0. Smoke: no Fail; backup-offsite Warn.
- 01:14-01:21Z the six picture checks first, right after the deploy: 6/6 passed.
- 01:21:24-01:40:56Z drill attempt 4 (0367e4ba8ada): PASSED. hrm-restore-drill on the same host from the newest verified
  snapshot 80aeccd9: read 6 s, env 0 s, volumes 39 s (16), databases 168 s (18), bootstrap 259 s, start 424 s, verify 13 s
  (counts none lower, relationships, row security, connections in posture demo) → RTO 1000 s (restore start → first sign-in),
  RPO 6792 s (the snapshot's age at the start; it was the first backup of 23:28Z). Proof: sign-in through the drill's edge
  (1 attempt); national numbers 3/3 equal to the live system's, in full; documents 5/5 storage SHA-256 equal; the API download
  not applicable by name (no clean document uploaded by a file-storage role holder on the demo); catalog equal to the live
  one (1027 lines, 0 different); isolation: the drill's broker 0 foreign peers, the live broker 0 peers from the drill, 0
  sent lines, notifications Expired:1 → Expired:1. Removal: containers 0, volumes 0, networks 0, its .env and folder gone;
  disk 45 GB free. Memory during it ≥ 14.8 GB available.
- 01:41Z the PR's run on 0367e4ba (48908277493): every check green but the new stage: prodlike-restore's drill itself ok
  (measured_restore_seconds 229, catalog and 51 counts equal, AC-34 and AC-01 on the restored system passed), AC-OPS-70e and f
  failed: their second projects' `up` tried to BUILD images ("/docker/build-manifest: not found") — Compose names a built
  service's image after its project; locally the build quietly succeeded (the manifest exists here). Fix: before a second
  project's restore the tested hrm-acceptance-* images are tagged under its names (as acceptance-job.ps1's Copy-TestedImages
  does for the least-privilege project), and those tags only are removed with the project.
- 01:44Z 2dc9495ebbe9 pushed (test-only: no image changes, the demo keeps 0367e4ba8ada); the PR's CI restarts.
- 02:30:00Z the scheduled run (BACKUP_SCHEDULE 02:30 UTC) inside the session: run 20261212T023000Z trigger=schedule ok, snapshot 54d580e1, 18 databases, 16 volumes, 61 s, repository 376,005,828 bytes, retention 37 kept 0 removed, off-site not-configured, check not-run (Saturday; the weekly check is Sunday); backup-nightly OK; health healthy.

## P7 — main, local gates, release branch, PR (status: done)
- origin/main not moved; local CI steps on 92c4b58e 93 passed + 1 not run; pre-push PASS; release/plan-70 pushed; PR #75.
- The PR's runs: 48892370132 (92c4b58e, superseded), 48894175099 (dfb9b6be: one unit failure, Sep062), 48902608241 (5cc904bb:
  Sep062 again), 48908277493 (0367e4ba: AC-OPS-70e/f building images), 48914770213 (2dc9495e): 21 checks GREEN.
- Finished (UTC): 2026-12-12T02:57:41Z

## P8 — server (status: drill, backups and schedule done; the server checks running from 01:41Z)
- 02:54Z `ops070-backup.sh --check-now` on the server: restic check --read-data-subset=10%: no errors.
- 03:00Z the documents with their measured values and the final report committed (5 single-host DR rows, 11 verification
  items ticked with evidence, the cards' evidence lines, G-OPS-03/04/06 status lines).
- Next: the PR's checks on this commit → merge (gh pr merge 75 --merge) → main's runs; the server checks finish → the picture
  compare and the smoke → the merge note on docs/plan-70-merge-note.
- 02:57Z 1f51fe001d08 pushed (the report and the documents). The server checks rewrite committed acceptance-evidence/ files (as recorded in earlier plans): never staged, restored from git when they end.
- 03:13:26Z PR #75 merged by the agent (gh pr merge 75 --merge) as aea4a4cb339e after its 21 checks were green on 1f51fe001d08 (run 48922296352). main = origin/main. main's push run 48923834188 started.
- 03:18:53Z main's full run started by hand (gh workflow run ci.yml --ref main): 48924365014 (the next nightly is tomorrow). The CI clone /home/omar/plan70-ci-clone removed. A server check's MSG040 replay file (reports/msg040-replay-server-*.json) moved to artifacts/plan70/vps/ (never committed).
- 03:18:53-04:32:32Z main's full run 48924365014 (workflow_dispatch on aea4a4cb): GREEN, 20/20 jobs. prodlike-restore: measured_restore_seconds 125, snapshot age 11 s (backup 29, loss 3, restore 122, ready 2, sign-in 1, catalog 2, counts 19); AC-34 Pass; AC-OPS-70 70-before, 70b, 70c, 70-after-national, -documents, -readiness, 70e, 70f: Pass. main's push run 48923834188: green (post-merge dedupe).
- 01:41:25-05:12:59Z the server checks (117, each alone, after the six picture checks 6/6): 110 passed; 7 known — blocked for
  data (no vacant funded position): AC-IAM-50 step two, AC-UX-67 destructive form, AC-WF-43, AC-WF-44; D-69-4 (the demo's
  posture is demo, as its .env says — the deploy honoured it): AC-OPS-69 roles, readiness NOT READY (gateway_audit_entries
  10,095 rows with an empty agency, as in PLAN-69); D-OPS-5: AC-OPS-70 off-site. AC-OPS-70a (nightly ok, verified, checked,
  healthy) and the manual snapshots passed; AC-OPS-39f passed (591 s). Table: artifacts/plan70/vps/pass1-chain.log.
- 05:13-05:22Z the picture after the checks (refresh-picture.ps1 -Label pass1): running 0367e4ba8ada, 40 values, 507 tables;
  -Compare before-deploy (the reading before any PLAN-70 deploy) → pass1: 97 tables moved, 0 outside every declared scope.
- 05:23Z scripts/vps/smoke.ps1 -RequireIntegrationWiring: exit 0 — backup-nightly Pass (last ok 20261212T023000Z, 54d580e1),
  backup-offsite Warn (D-OPS-5), every service and service client Pass.
- The committed acceptance-evidence/ files the checks rewrote (36) restored from git; their four new summary.md files moved to
  artifacts/plan70/vps/evidence-extra/. Nothing of evidence committed.
- Finished (UTC): 2026-12-12T05:23:25Z

## P9 — the merge (the merge note)
Merged by agent on owner instruction (UTC): 2026-12-12T03:13:26Z
- PR #75 https://github.com/omardefdev/HRManagement/pull/75 (release/plan-70 → main), merged with `gh pr merge 75 --merge` as
  **aea4a4cb339e** after every check of its last run was green: run 48922296352 on 1f51fe001d08 (the report and documents;
  acceptance stages reused from 48914770213): Acceptance, Acceptance images, Acceptance stage lab-main, lab-rest, leastpriv,
  meta, prodlike, prodlike-cycle, prodlike-final, prodlike-identity, prodlike-policy, prodlike-restore, prodlike-settlement,
  prodlike-v1, CI, CodeQL, Dedupe post-merge run, E2E, Gitleaks, HARD-001 compliance scan, Reuse check — 21/21 pass.
  48914770213 (2dc9495e) ran every stage in full: prodlike-restore 20 min 50 s, measured_restore_seconds 160.
- main = origin/main = aea4a4cb339e. main's push run 48923834188: green (post-merge dedupe). main's full run 48924365014
  (workflow_dispatch, 03:18:53-04:32:32Z): GREEN, 20/20 jobs; prodlike-restore measured_restore_seconds **125**; AC-34 Pass;
  AC-OPS-70 70-before, 70b, 70c, 70-after-national, -documents, -readiness, 70e, 70f all Pass.
- The server checks (the report's §12 says "in the merge note"): six picture checks 6/6 right after the deploy; 117 more each
  alone 01:41-05:13Z: 110 passed, 7 known (4 blocked for data, 2 D-69-4, 1 D-OPS-5) — see above; the picture: 0 tables moved
  outside the declared scopes; the smoke green.
- Wall clock: Started 2026-12-11T08:47:42Z → merged 2026-12-12T03:13:26Z = 18 h 25 min 44 s.
- `scripts/acceptance-baseline-validate.ps1 -Committed` will say the committed summary is older than the code until the next
  refresh (PLAN-83), as expected.
- The keep-awake process (PID 562269) and this session's disk watchdog (PID 3198129) stopped by PID at the end.
