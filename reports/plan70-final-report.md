# PLAN-70 (OPS-E) — final report: a nightly backup that cannot fail silently, a restore in one command, AC-34 as a live drill

The prompt `docs/acceptance-plans/execution/PLAN-70-AGENT-PROMPT.md` is the specification (no plan file exists in the
repository). The checkpoint with every time, decision and server change is `reports/plan70-progress.md`; the server readings
before the work are `reports/plan70-baseline.md`.

## 1. For the owner, first

- **The repository's key (`RESTIC_PASSWORD`).** `RESTIC_PASSWORD` encrypts every snapshot in the repository, including the copy of the server's `.env` (every password).
  It was generated on the server by `init-secrets.sh` (2026-12-11T23:15Z) and never printed or copied. **Your own copy does not
  exist until you take it**: run this from your machine and keep its output in a password manager or on paper — never in a chat
  or a file: `ssh hrm-vps "awk -F= '\$1==\"RESTIC_PASSWORD\" {print substr(\$0, length(\$1)+2)}' /opt/hrm/shared/.env"`.
  Losing the server without that copy loses every backup (the off-site copy uses the same key unless
  `BACKUP_OFFSITE_RESTIC_PASSWORD` is set). Never change it by editing `.env`: the repository keeps its key.
- **The off-site copy.** **off** (D-OPS-5): every catalog line says `offsite=not-configured`, the smoke warns `backup-offsite`, AC-OPS-70a's off-site
  check is blocked by name. To turn it on, give an S3-compatible address and bucket and a key pair; put in `/opt/hrm/shared/.env`:
  `BACKUP_OFFSITE_REPOSITORY=s3:https://<endpoint>/<bucket>/hrm`, `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY` (optionally
  `BACKUP_OFFSITE_RESTIC_PASSWORD`), then deploy again (remote-deploy.sh adds the egress overlay) and run
  `scripts/vps/smoke.ps1 -RequireOffsite`.
- **The old manual backups.** 35 folders `/opt/hrm/backups/pre-*` (1,918 MB, `pre-plan70-20261211T211337Z` included), each verified by its
  `SHA256SUMS` and added as its own snapshot tagged `manual` (§12); the repository with them is 376 MB. Nothing was moved or
  deleted. **Question:** delete the 35 folders now that they are in the repository (frees 1.9 GB)?
- **The drill.** done on the demo server itself (a reduced project `hrm-restore-drill`, 2026-12-12T01:21-01:41Z): **RTO 1,000 s**
  (16 min 40 s, restore start → first sign-in) and **RPO 6,792 s** (1 h 53 min, the snapshot's age), against the single host's
  targets of 4 h and 24 h; removed without a trace. A drill on a **second server** (the real disaster case) is your item (D-70-3).
- **Tomorrow's scheduled run.** proved in the session: `20261212T023000Z` (trigger `schedule`) ok, snapshot `54d580e1`, 61 s. Each morning,
  `ssh hrm-vps docker exec hrm-backup /opt/hrm-backup/verify-backup-catalog.sh` should say `backup-nightly: OK`. The first
  weekly `restic check --read-data-subset=10%` runs Sunday 2026-12-13 at 02:30 UTC (run by hand once: no errors).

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
| P7 | `main` (not moved), the local CI steps on the release head, the pre-push check, `release/plan-70`, the PR | local CI steps on the release head 92c4b58e: 93 passed, 1 not run (Verify Docker builds); pre-push PASS; PR #75; five fix
  commits on the branch (§4, §14); the last run 48914770213 on 2dc9495e: 21 checks green |
| P8 | the demo: last manual backup, GHCR build, keys, deploy, first backup, manual backups in the repository, the same-host drill, every server check | last manual backup, three GHCR builds (13-15 min each), the keys, deploys of dfb9b6be3400, 5cc904bb29d0 and 0367e4ba8ada,
  the first backup (34 s), 35 manual snapshots, the drill (passed on the fourth attempt, each failure fixed), the scheduled run,
  the server checks |
| P9 | the merge, `main`'s runs, this report, the merge note | merged by the agent after green checks; main's runs and the server checks' full table in the merge note |

## 3. Commits

- `520d6dcf` docs(ops070): PLAN-70's prompt
- `1e9e93b5` chore(ops070): baseline
- `73c3c65b` feat(ops070): a backup service every deploy runs
- `227068ba` feat(ops070): a complete, verified, encrypted backup set
- `3893de23` feat(ops070): a restore in one command
- `9431b8a2` ci(ops070): AC-34 is a live drill (and the independent review's findings)
- `e8b7bfe4` docs(ops070): the operator's documents; the old backup scripts removed
- `9409d03f` test(ops070): the drill on fresh production-like stacks, the negatives, the second project; fixes the runs found
- `4827b6df` chore(ops070): progress
- `5306629c` the feature merged into release/plan-70 (--no-ff)
- `92c4b58e` docs(ops070): the PR's description
- `dfb9b6be` fix(ops070): the release bundle's secret scan (a false positive, no allowlist)
- `5cc904bb` fix(ops070): the restore names the registry it needs; the proof's document download
- `0367e4ba` fix(ops070): the proof follows File.Storage's rule; the saga test's harness wait (QA-034)
- `2dc9495e` fix(ops070): AC-OPS-70e and f restore beside the stack with the stack's tested images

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
- **The server's drill is a reduced project on the same host:** done on the demo server (§12): every database, the documents and the 16 volumes restored and counted; the gateway,
  HR.Core, File.Storage, the edge and what they need started (8 containers); the rest of the chain not started.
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

The stage job `prodlike-restore` (ci.yml: timeout 105 min, step limit 75 min; the stage took 20 min 50 s in the last run).
Steps of the last PR run (48914770213, on the PR's merge commit of 2dc9495e): Before 3/3; the drill: backup 35 s (with the
outbox wait and the verification), loss 5 s, restore 156 s (read 2, env 0, volumes 0, databases 20, bootstrap 41, start 88,
verify 4), ready 3 s, sign-in 1 s → **`measured_restore_seconds` 160**, snapshot age 13 s; catalog 2 s (1,027 lines equal);
counts 23 s (51 `DATA-*` equal); After 6/6; AC-01 on the restored system 1/1. The earlier run 48908277493 (0367e4ba) measured
229 s and found AC-OPS-70e/f's second projects building images (fixed). AC-34 before: a contract-only "Pass" of 2026-08-24, kept
out of CI (`excluded[]`); now a required live drill, `provesClaim: true`, owner PLAN-70. The limits stay as first set (the
stage used 28 % of its step limit).

## 10. AC-OPS-70a..f and AC-34

| AC | What | Evidence | Result |
|---|---|---|---|
| AC-34 | backup, every volume lost, restore from the off-site copy, the system answers | PR run 48914770213 (`AC-34/`); local runs 6, 7, 9 | **Pass** |
| AC-OPS-70a | the nightly backup ok, verified, checked, healthy on the server | the deploy, the first and the scheduled run's lines, `restic check`; the server check in the merge note | Pass (lines, check); server check: merge note |
| AC-OPS-70a off-site | the snapshot copied off the server | — | **Blocked: D-OPS-5** (no provider named) |
| AC-OPS-70b | a wrong backup password → a failed line, unhealthy, `backup-nightly` FAIL | PR run 48914770213 (`AC-OPS-70`, 70b) | **Pass** |
| AC-OPS-70c | a flipped byte fails the run at `verify`, no snapshot | PR run 48914770213 (70c) | **Pass** |
| AC-OPS-70d | a same-host drill measured, proved and removed | `artifacts/plan70/vps/drill-final/` (§12) | **Pass** |
| AC-OPS-70e | an emptied key ring stops HR.Core and is named | PR run 48914770213 (70e) | **Pass** |
| AC-OPS-70f | a restored project beside a running one reaches nothing of it | PR run 48914770213 (70f); the server drill's proof | **Pass** |

## 11. Tests

- Unit 8,123/8,123 (local, after the last test change; green in the PR run). Architecture 447/447. Integration (in-memory)
  718 + 4 skipped (local CI steps). Testcontainers with CI's filter: 400 + 1 skipped (the migrator's end-to-end test, run alone
  with `HRM_MIGRATE_IMAGE`: 1/1).
- Acceptance, local: the `prodlike-restore` stage green three times on fresh stacks (runs 6, 7, 9); journey 1/1; the
  least-privilege classes 9/9; P-18's scripts PASS.
- **The PR's last run 48914770213** (2dc9495e): 21 checks green — CI, CodeQL, Gitleaks, E2E, HARD-001, Reuse check, Acceptance
  images and the twelve acceptance stages, `prodlike-restore` among them.
- `main`'s push run and full run after the merge: in the merge note.

## 12. The server

- **Before:** running `86c218698944`, 21 containers, 24 GB free; no backup container; 34 manual folders.
- **The last manual backup:** `/opt/hrm/backups/pre-plan70-20261211T211337Z` (pg_dumpall 143,588,481 bytes, 17 databases, the
  completion line, `.env`; SHA256SUMS verified).
- **GHCR builds:** 48894176705 (dfb9b6be3400, 13 min 17 s), 48902601424 (5cc904bb29d0, 15 min 21 s), 48908273203 (0367e4ba8ada,
  12 min 50 s): 18 images each, Trivy-clean, signed. 48892406778 (92c4b58e) cancelled: its bundle had failed its own secret scan.
- **The keys** (names only): `RESTIC_PASSWORD` generated; `BACKUP_SCHEDULE=02:30` and `BACKUP_CHECK_WEEKDAY=7` from the example.
- **Deploys:** dfb9b6be3400 713 s (pull 309, up 280, bootstrap 73, reconcile 92; healthy 17 s after up); 5cc904bb29d0 698 s;
  0367e4ba8ada 756 s (healthy 133 s after up). The services are recreated inside `up` (each deploy's downtime).
- **After:** running `0367e4ba8ada` (previous `5cc904bb29d0`), 22 containers (`hrm-backup` healthy), 45 GB free (seven older
  release tags' images removed under P-15's rule; `86c218698944` kept). The PR's head `2dc9495e` differs from the running tag by
  one acceptance test file only.
- **The first backup** (by hand, 2026-12-11T23:28:09Z, 34 s): ok, snapshot `80aeccd9` verified, 18 databases, 16 volumes, 36
  files, repository 31 MB, off-site not configured; `restic check`: no errors. **The scheduled run** 2026-12-12T02:30:00Z: ok,
  `54d580e1`, 61 s, repository 376 MB, 37 snapshots kept. `--check-now` (10 % of the data): no errors.
- **The manual backups in the repository** (P-11), each its own `manual` snapshot, nothing moved or deleted:

| Folder | Size | Snapshot |
|---|---|---|
| `pre-demo-pay-20261202T220053Z` | 69 MB | `9143f237` |
| `pre-fix-careers-ref-20261128T183149Z` | 68 MB | `1175ac05` |
| `pre-ghcr-20261126T100045Z` | 46 MB | `e8fa576d` |
| `pre-plan38-20261101T175541Z` | 105 MB | `9df338d7` |
| `pre-plan39-20261102T014546Z` | 24 MB | `bdfabc76` |
| `pre-plan40-20261104T014945Z` | 24 MB | `fc6804c7` |
| `pre-plan42-20261105T090239Z` | 25 MB | `c8a25589` |
| `pre-plan43-20261106T140127Z` | 25 MB | `deb0f011` |
| `pre-plan44-20261106T221735Z` | 26 MB | `9fdae616` |
| `pre-plan44-20261107T083208Z` | 26 MB | `0494ce7e` |
| `pre-plan45-20261107T155048Z` | 26 MB | `088078a6` |
| `pre-plan46-20261107T224439Z` | 26 MB | `11fd4c04` |
| `pre-plan47-20261108T144522Z` | 27 MB | `84f8e85b` |
| `pre-plan48-20261109T194711Z` | 27 MB | `e4656480` |
| `pre-plan49-20261111T004110Z` | 28 MB | `abc39f7f` |
| `pre-plan50-20261111T161806Z` | 28 MB | `b0679302` |
| `pre-plan51-20261112T065411Z` | 29 MB | `4bf8b4a2` |
| `pre-plan52-20261113T064822Z` | 30 MB | `03d62387` |
| `pre-plan53-20261122T224310Z` | 32 MB | `e3419fbf` |
| `pre-plan54-20261123T170449Z` | 34 MB | `295134bb` |
| `pre-plan55-20261124T215254Z` | 37 MB | `f9a5e772` |
| `pre-plan56-20261125T112742Z` | 39 MB | `cc5594ac` |
| `pre-plan57-20261126T025930Z` | 43 MB | `602751c3` |
| `pre-plan58-20261126T201439Z` | 47 MB | `af9c8f17` |
| `pre-plan59-20261127T115333Z` | 54 MB | `564e66a3` |
| `pre-plan60-20261128T081832Z` | 61 MB | `04c4fcee` |
| `pre-plan61-20261203T183548Z` | 90 MB | `dd95d15e` |
| `pre-plan62-20261204T175749Z` | 96 MB | `39ffa603` |
| `pre-plan63-20261205T085545Z` | 102 MB | `f298e57e` |
| `pre-plan64-20261205T224206Z` | 108 MB | `c60a9790` |
| `pre-plan65-20261207T144713Z` | 114 MB | `952fffef` |
| `pre-plan67-20261115T063540Z` | 31 MB | `8737721a` |
| `pre-plan68-20261208T195536Z` | 120 MB | `e4f35cb4` |
| `pre-plan69-20261210T084216Z` | 131 MB | `ff4b909f` |
| `pre-plan70-20261211T211337Z` | 137 MB | `0d9d006f` |

- **The drill** (AC-OPS-70d/f, the fourth attempt; the first three each found a defect fixed in the branch, §14):
  `hrm-restore-drill` from `80aeccd9` — read 6 s, env 0, volumes 39 (16), databases 168 (18), bootstrap 259, start 424 (8
  containers), verify 13 → **RTO 1,000 s, RPO 6,792 s**. Proof: a sign-in through the drill's own edge (127.0.0.1, `tls
  internal`); 3/3 national numbers in full, equal to the live system's; 5/5 documents' stored SHA-256; the API download not
  applicable, by name (no clean document on the demo was uploaded by a person holding the file-storage role: File.Storage serves
  them to no one); the catalog equal to the live one (1,027 lines); the drill's broker no foreign peer, the live broker none from
  the drill, no sent notification. Removal: containers 0, volumes 0, networks 0, its `.env` and folder gone. Memory ≥ 14.8 GB
  available throughout.
- **The server checks:** the six picture checks first after the deploy: 6/6; then 117 checks, each alone, from 01:41Z — at this
  report's commit 39 done (38 passed, 1 known: AC-IAM-50 step two, blocked for data as in PLAN-69). The full table, the picture's
  comparison (`before-deploy` → after the checks) and the final smoke are in the merge note.
- **Writes to the demo outside the declared scopes (recorded):** one probe at 23:59Z as hradmin (one sign-in's gateway audit
  rows, two File.Storage denied-access log rows).
- **Rollback:** `deploy.ps1 -Rollback` returns `5cc904bb29d0`; `deploy.ps1 -Tag 86c218698944` returns the release before
  PLAN-70 (its container `hrm-backup` goes; the repository, the catalog and the keys stay).

## 13. The documents

- `OPS_BACKUP_VERIFICATION.md`: 11 single-host items ticked, each with its evidence (the PR run, the server's lines, the
  drill); the off-site item open (D-OPS-5, the owner); a section on the repository's key (what it protects, the owner's command,
  what losing it means).
- `OPS_DR_BIA_RTO_RPO.md`: RPO ≤ 24 h, RTO ≤ 4 h for the single host; measured: server RTO 1,000 s and RPO 6,792 s, CI 160 s,
  local 296-322 s; CNPG/WAL stays a later option.
- `OPS_DR_VERIFICATION.md`: the drills table (lab, local ×3, CI, server).
- `OPS_VPS_SINGLE_HOST.md`: the service, the schedule, the repository, the restore step by step on a new host
  (`HRM_LIVE_PROJECT=none`, `HRM_IMAGE_REPO`, `--release-tag`, `--secrets-dir`), the drill and its removal, the rollback, the
  table of what is left on the server.
- `OPS_BACKUP_TOPOLOGY.md`: the classified set. The cards OPS-003 and OPS-004: PLAN-70's evidence lines; their status by the
  closure rule (the owner's signature). PRG_002: the status lines of G-OPS-06 (new), G-OPS-03 and G-OPS-04.

## 14. Product defects found

Of this plan, found by its own runs and fixed in the branch, each with a test: the restore's row-security check ignored
TEN-002C's exclusions; the restore trusted "running" where a service has no health check (a key-ring refusal was missed); the
drill wrote no result on failure; the fingerprint compared ACL items in their order; seconds written as doubles; the
after-counts compared with the wrong "before"; the restore chose its reader before knowing the registry; the bundle's
secret-scan false positive; the proof's document download; AC-OPS-70e/f's second projects building images.

Not this plan's (recorded, not chased): `Sep062SagaCompensationTests` and `GatewayAuditPathRedactionTests` are load-sensitive
(MassTransit's harness window; a 250 ms regex timeout) — the first fixed as QA-034 did for Hcm029, the second seen only
locally; on the demo every clean document (33) is a pending private upload never attached (File.Storage serves none through the
API); the owner's dev container `hrm-keycloak` restarts in a loop (1,490+ restarts: it cannot reach its database) — untouched.
**OPS-H:** RabbitMQ's health check (`rabbitmq-diagnostics ping`, 5 s timeout) and its quorum-queue declarations fail under host
load (five local stack starts lost); the only alarm on a failed backup is still the container's health and the smoke. **OPS-F**
and **PLAN-83:** the restore is ready for a second host (§16).

## 15. Timing

- Started 2026-12-11T08:47:42Z (UTC). P0-P5 by 12:40Z; P6 12:40-21:01Z (image builds 10:21-12:06Z: 15 services, the
  migrator 34 min, the backup image 2 min; stack starts 1,036-1,635 s; nine local stage runs, three green; Testcontainers
  31 min); P7 21:16-22:47Z (local CI steps 5,405 s); P8 from 21:13Z, beside the PR's checks.
- Stops and their causes: this machine's disk at 0 MB three times and its load at 25-50 (another project's builds; the owner's
  looping dev Keycloak) cost five local stack starts and two runs; three GHCR builds (~14 min each) and three deploys (~12 min
  each) for the server's fixes; the PR's CI ran four times (~45 min each).
- Actions minutes: three deploy builds (18 jobs each) and four CI runs on the PR, as named above.
- `scripts/plan-timing.ps1 -From 25 -To 70`, PLAN-70's line before the merge: `PLAN-70 14 2026-12-11 11:47 … 2026-12-12 00:12
  True 12:18` (commit times; the wall clock from `Started (UTC)` to the merge is in the merge note).

## 16. A readiness note for PLAN-83's rehearsal

The command, on the new host with the release extracted, the repository reachable (a copy of
`/opt/hrm/backups/restic/repository`, or the off-site S3 repository once configured) and `RESTIC_PASSWORD` in the environment:
`HRM_LIVE_PROJECT=none HRM_IMAGE_REPO=ghcr.io/<owner>/hrmanagement bash scripts/ops070-restore.sh --repository <path|s3:…>
--project hrm --target-env /opt/hrm/shared/.env --release-tag <tag>`. Measured: the restore's steps 285-424 s on this hardware
(local, CI, the demo); RTO 160-1,000 s. Open: an off-site provider (D-OPS-5), a second server (D-70-3), the owner's key copy.
