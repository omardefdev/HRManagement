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
