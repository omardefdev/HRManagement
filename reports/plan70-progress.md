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
