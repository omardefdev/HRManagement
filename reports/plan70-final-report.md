# PLAN-70 (OPS-E) — final report: a nightly backup that cannot fail silently, a restore in one command, AC-34 as a live drill

The prompt `docs/acceptance-plans/execution/PLAN-70-AGENT-PROMPT.md` is the specification (no plan file exists in the
repository). The checkpoint with every time, decision and server change is `reports/plan70-progress.md`; the server readings
before the work are `reports/plan70-baseline.md`.

## 1. For the owner, first

- **The repository's key (`RESTIC_PASSWORD`).** «KEY»
- **The off-site copy.** «OFFSITE»
- **The old manual backups.** «MANUAL»
- **The drill.** «DRILL»
- **Tomorrow's scheduled run.** «SCHEDULE»

## 2. Summary per phase

| Phase | What | Result |
|---|---|---|
| P0 | preconditions, keep-awake, the server read, the backup set classified, what `hrm_backup` can dump, every outward effect | `reports/plan70-baseline.md`; a finding: the demo ran on its `*_app` roles though `.env` says `demo` (the server checks' `Compose()` helper), fixed in P4 |
| P1 | `hr-backup` image (PostgreSQL 16 client + restic 0.20.0, both pinned by digest), the service `hrm-backup` in every deploy, its loop and schedule, the catalog, the health rule shared with the smoke | committed 73c3c65b |
| P2 | the set: every database as `hrm_backup` with its counts in one snapshot, the roles, the documents, the 15 key rings, `.env`, the secrets folder, a manifest; verification before `verified`; restic repository; off-site copy; retention 14/8/12 + manual; weekly check | committed 227068ba |
| P3 | `scripts/ops070-restore.sh` (read → env → volumes → databases → bootstrap → start → verify), refusals, `--until`/`--from`, `--remove`; the drill overlay and the shared job hold | committed 3893de23 |
| P4 | the CI stage `prodlike-restore`, `AcOps70BackupRestoreTests`, AC-34 rewritten, the server checks, the catalog fingerprint; the independent review's findings fixed | committed 9431b8a2 |
| P5 | the old scripts removed, the documents | committed e8b7bfe4 |
| P6 | the drill three times on fresh stacks, the negatives, the stages the changes reach, Testcontainers, P-18's scripts | committed 9409d03f |
| P7 | `main` (not moved), the local CI steps on the release head, the pre-push check, `release/plan-70`, the PR | «P7» |
| P8 | the demo: last manual backup, GHCR build, keys, deploy, first backup, manual backups in the repository, the same-host drill, every server check | «P8» |
| P9 | the merge, `main`'s runs, this report, the merge note | «P9» |

## 3. Commits

«COMMITS»

## 4. Decisions applied and deviations

Each item of the prompt's «Where this prompt departs», with its outcome:

- **No plan file:** the prompt was the specification (committed first, 520d6dcf).
- **The backup never connects as the administrator:** it runs as `hrm_backup` (`pg_read_all_data` + `BYPASSRLS`). The roles are
  dumped with `--no-role-passwords`; `hrm-bootstrap` sets every password from the restored `.env`. Found in P0: `hrm_backup`
  *can* read `pg_authid`'s hashes (the prompt assumed it could not) — not used, no hash goes into the set. It cannot read large
  objects: the demo has none, and the backup counts them and fails by name if one appears.
- **The set is wider than the plan's list:** every named volume and host path classified (§5); the 15 key rings, `.env` and the
  secrets folder are in it; the edge's certificates, the broker's data, ClamAV's signatures and the realm import are rebuilt;
  Seq's 59.8 GB of logs and the two empty integration outboxes are left out, each with its reason.
- **Counts and dumps share one snapshot per database** (`pg_export_snapshot()` + `pg_dump --snapshot`, counts through
  `query_to_xml` in the same session).
- **AC-34's old script is replaced by the real drill** (`acceptance-backup-restore.ps1` removed).
- **Object storage is not backed up:** `hrm-backup` refuses by name when File.Storage's provider is not `Local`.
- **An off-site copy that is not configured is loud, not fatal:** `offsite=not-configured` in every catalog line, a named
  warning in the smoke, failure under `-RequireOffsite`; AC-OPS-70a's off-site part blocked by D-OPS-5 by name.
- **The owner's key copy cannot serve an unattended drill:** the key is generated on the server, never printed; the drill reads
  it there.
- **The server's drill is a reduced project on the same host:** «D703»
- **An eighteenth release image** `hr-backup`, built, scanned and signed with the others.
- **No evidence committed:** the sixteen cards' lines (run 48211888199) untouched.
- **Local runs cover what this plan touches;** the full suite runs in CI.
- **Pushed and merged by the agent** after green checks.

Other deviations, each with its reason:

- **The non-root container (D1):** `hrm-backup` runs as root with every capability dropped but `DAC_READ_SEARCH`, a read-only
  root filesystem, `no-new-privileges` and a tmpfs `/tmp`: the set's sources have three owners (`1654` 600 key rings, `1001`
  600 `.env`, root caddy), which one unprivileged user cannot read without changing the demo's files.
- **The local stack starts were retried more than three times** (P-2 says three at most): seven starts were lost to this
  machine's load and disk — another project's builds (RabbitMQ's health check and quorum-queue declarations refused at load
  25-50; the disk at 0 MB twice when that project's `target` reached ~40 GB). Each failure is recorded with its cause; no
  start failed from this change.
- **The local VPS chain** (`deploy/vps/.env.vps-local`) was not started on this machine: it needs the 18 release images under
  `localhost:5001` names and writes root-owned folders under `artifacts/` (BuildKit's context walk failed on such folders at
  10:16Z), on a disk another project fills every ~2 h. The same chain with `hrm-backup` ran on the server (§12).
- **One local drill run used a running stack** (run 5, `-SkipStackUp`, after HR.Core's bus was restarted on that stack); the
  green passes counted are runs 6, 7 and 9, each on a fresh stack.

## 5. The baseline

`reports/plan70-baseline.md`: the demo's clock (UTC), disk (24 GB free of 145), memory (17.5 GB available), 21 containers,
the 18 databases (payroll 67 MB, gateway audit 86 MB, the rest ~10 MB; `hrm_admin` the 17th `CREATE DATABASE`), 30 service
roles, `keycloak`, `hrm_backup`, the volumes (Seq 59.8 GB; the cluster 461 MB; documents 73 kB; 15 key rings of 1 kB), the
classified set (in the set / rebuilt / left out, each with its reason; also in `docs/OPS_BACKUP_TOPOLOGY.md`, compared with
the compose files by `Ops070BackupSetTests`), what `hrm_backup` can dump (§4 of the baseline), every outward effect of a
started system and the switch that keeps it in (§5 there).

**Today's scripts in the lab** (run from git, 1e9e93b5, against two throwaway PostgreSQL 16 servers):
`backup-postgres.sh` as `hrm_backup` → 16 dumps, 16 catalog lines, exit 0 — no roles, no `hrm_admin`/`postgres`, no documents,
key rings or `.env`, no counts, no verification; `restore-postgres.sh --create-db` → "Restore complete", but the table came
back owned by the administrator (source: `hr_core_migrator`) with an empty ACL (the application role's grant gone) and no
application role on the server: the applications could not have read their own data. Row security and the policy came back.
Neither path was ever started by a deploy (`postgres-backup` and `minio-backup` were profile services; `backup-minio.sh || true`).

## 6. The backup

- **Image** `hr-backup` (`docker/backup/Dockerfile`): `postgres:16.16-alpine3.25` and `restic/restic:0.20.0`, both by digest
  (`docker/base-image-pins.json`); bash, jq, GNU tar; its own context (`Dockerfile.dockerignore`: the seven scripts only);
  `HEALTHCHECK` = `verify-backup-catalog.sh --health` every 5 min (first after 10 s).
- **Service** `hrm-backup` in `docker-compose.production.yml` (no profile: every deploy runs it): the sources read-only (16
  volumes, `/opt/hrm`), the repository `/opt/hrm/backups/restic` (700), 768 MB; its own loop (`ops070-backup-loop.sh`) runs at
  `BACKUP_SCHEDULE` (02:30 server time, UTC) and catches up a missed run at start; `backup-now` runs one by hand.
- **One catalog line per run** (`backup-catalog.jsonl`, schema `ops070-catalog-1`): `ok`/`failed`, the failed step and its
  reason (passwords, URL credentials and generated keys masked), the snapshot, the counts, `offsite`, retention, check. A run
  that dies without a line gets one from the loop (step `run`).
- **The health rule** (`verify-backup-catalog.sh`, the container's health check and the smoke's `backup-nightly` share it): a
  failed last run, no `ok` for 26 h, or no `ok` after the first day → unhealthy/FAIL; `NO-BACKUP-YET` on the first day.
  `backup-offsite`: OK / NOT-CONFIGURED (warning) / FAILED; `-RequireOffsite` makes NOT-CONFIGURED a failure.
- **The set:** per database `pg_dump -Fc` in an exported snapshot with every table's count read in it; the roles
  (`pg_dumpall --globals-only --no-role-passwords`); the documents and the 15 key rings as tar archives (owners kept); `.env`;
  the secrets folder when present; a manifest (files with SHA-256, databases with counts and migration ids, volumes with
  entries, the release tag, the posture).
- **Verification before `verified`:** every file's SHA-256 against the manifest and `pg_restore --list` of every dump; a byte
  flipped fails the run at `verify` (AC-OPS-70c) and no snapshot is made.
- **restic:** a local repository (encrypted with `RESTIC_PASSWORD`), `restic copy` to `BACKUP_OFFSITE_REPOSITORY` when set
  (S3-compatible keys `AWS_*`), retention `--keep-daily 14 --keep-weekly 8 --keep-monthly 12 --keep-tag manual`, and on
  `BACKUP_CHECK_WEEKDAY` (Sunday) `restic check --read-data-subset=10%`.

## 7. The restore

`scripts/ops070-restore.sh --repository <path|s3:…> --project <name> --target-env <file>` (the key in `RESTIC_PASSWORD`):

| Step | Does | Measured (local runs 6/7/9, seconds) |
|---|---|---|
| read | the snapshot (newest `verified`, or `--snapshot`), its manifest and every SHA-256 | 3 / 2 / — |
| env | the snapshot's `.env` to `--target-env` (600); in a drill, the isolation values; the secrets folder to `/opt/hrm/secrets` (`--secrets-dir`) | 0 |
| volumes | the set's volumes, owners kept; the realm import rendered for the target's names | 1 / 2 / — |
| databases | an empty PostgreSQL, the roles (existing and source superusers skipped, no `GRANTED BY`), every database with `pg_restore --create` as the new cluster's administrator: owners, grants, policies, `FORCE` as they were; counts equal to the manifest | 34 / 44 / — |
| bootstrap | the release's migration ids against the snapshot's (newer refused; older only with `--allow-migrations`); `hrm-bootstrap`: passwords from `.env`, TEN-002C, the broker users, 0 migrations | 83 / 75 / — |
| start | the chain (or `--services`), until healthy — and an application without a health check only once it logged "Application started"; a refusal is named (HR.Core's key-ring canary) | 150 / 165 / — |
| verify | counts (none lower), cross-service references with the in-flight rule, ENABLE+FORCE+policy on every tenant table but TEN-002C's exclusions, the applications' connections in the started posture | 14 / 24 / — |

Refused by name: the live project (every chain, `--remove` too), an existing `.env` that is not the snapshot's (a drill's
never over any), non-empty or unreadable volumes, a non-empty secrets folder, a snapshot newer than the release, an older one
without `--allow-migrations`. `--until`/`--from` stop and resume at a step; `--remove` takes a drill's project away and proves
nothing is left.

## 8. The isolation

`docker-compose.restore-drill.yml` (single host) and `docker-compose.acceptance-restore-drill.yml` (beside a running stack):
every outward effect of the baseline's §5 off or kept in the project (`deploy/vps/restore-drill-isolation.json` lists them;
`Ops070RestoreDrillIsolationTests` fails on a new background job or outward URL until it is listed): no published port but
the drill's edge on 127.0.0.1, its own subnet, names `*.hrm-drill.test` with `tls internal`, no Seq, no OTLP, notifications
`None`, the switchable jobs off, and the three jobs without a switch held by `Deployment:RestoreDrill:HoldJobsUntilUtc` (at most
24 h, guarded by `ProductionConfigurationGuard`). `hrm-backup` never starts in a drill. Proved by AC-OPS-70f (CI and local: the
drill's broker has only its own peers, the stack's has none from the drill, no sent notification, FileDrop unchanged) and on
the server by the drill's proof (§12).

## 9. The CI drill

«CIDRILL»

## 10. AC-OPS-70a..f and AC-34

«ACS»

## 11. Tests

«TESTS»

## 12. The server

«SERVER»

## 13. The documents

«DOCS»

## 14. Product defects found

«DEFECTS»

## 15. Timing

«TIMING»

## 16. A readiness note for PLAN-83's rehearsal

«PLAN83»
