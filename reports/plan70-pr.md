## PLAN-70 (OPS-E): a nightly backup that cannot fail silently, a restore in one command, AC-34 as a live drill

The prompt `docs/acceptance-plans/execution/PLAN-70-AGENT-PROMPT.md` is the specification (no plan file exists in the
repository). Final report: `reports/plan70-final-report.md`.

### What changes

- **`hrm-backup`, in every deploy** (the 18th release image `hr-backup`: the PostgreSQL 16 client and `restic` 0.20.0, both
  bases pinned by digest; replaces the `postgres-backup`/`minio-backup` profiles no deploy ran). Its own loop runs
  `scripts/ops070-backup.sh` at `BACKUP_SCHEDULE` (02:30 server time) and catches up a missed run at start.
- **A complete, verified, encrypted set:** every database as `hrm_backup` (`pg_dump -Fc` in an exported snapshot, with each
  table's count read in that same snapshot), the roles (`--no-role-passwords`), the documents, the fifteen key rings, the
  server's `.env`; a manifest; every SHA-256 and `pg_restore --list` checked before a snapshot is tagged `verified`;
  retention 14/8/12 + every `manual`; a weekly `restic check --read-data-subset=10%`; an off-site `restic copy` when the owner
  names a provider (D-OPS-5) — otherwise `offsite=not-configured`, loudly.
- **Failure is visible within one cycle:** one catalog line per run (`ok`/`failed` + step + reason, no secret); the
  container's health check and the smoke's `backup-nightly` share one rule (`scripts/verify-backup-catalog.sh`: a failed last
  run, an ok older than 26 h, or no ok after the first day); `backup-offsite` warns, and fails under `-RequireOffsite`.
- **A restore in one command:** `scripts/ops070-restore.sh` (read → env → volumes → databases → bootstrap → start → verify):
  the roles first, every database with `pg_restore --create` as the new cluster's administrator (owners, grants, policies and
  `FORCE` as they were), `hrm-bootstrap` setting the passwords from the restored `.env`, then counts, relationships,
  row-security and the connections' roles verified; the set's secrets folder back to `/opt/hrm/secrets` (`--secrets-dir`);
  `--until`/`--from`; refusals for the live project (every chain, `--remove` too), an existing `.env` that is not the
  snapshot's (a drill's never over any), non-empty or unreadable volumes, a non-empty secrets folder, a snapshot older
  (`--allow-migrations`) or newer than the release; `--remove` for a drill.
- **A restored project reaches nothing outside itself:** `docker-compose.restore-drill.yml` (single host) and
  `docker-compose.acceptance-restore-drill.yml`; every outward effect and background job listed in
  `deploy/vps/restore-drill-isolation.json` (a new job or outward URL fails `Ops070RestoreDrillIsolationTests` until listed);
  the jobs without a switch read one shared, guarded hold (`Deployment:RestoreDrill:HoldJobsUntilUtc`, at most 24 h).
- **AC-34 is a required live drill in CI:** the new stage job `prodlike-restore` runs the Before half of
  `AcOps70BackupRestoreTests`, `scripts/ci/acceptance-restore-drill.ps1` (backup, every volume deleted, restore from the
  off-site copy, the first sign-in → `measured_restore_seconds`, the catalog — roles, memberships, owners, ACLs, row security,
  `FORCE`, policies, functions — read as `hrm_backup` before and after, equal line for line), then the After half,
  `Ac34BackupRestoreLiveTests` and AC-01 on the restored system. AC-34 leaves `excluded[]`; `provesClaim: true`.
- **AC-OPS-70b, c, e, f** in that stage; **a, d** as server checks (`AcOps70VpsChecks`).
- Old paths removed: `backup-postgres.sh`, `lib/backup-catalog.sh`, `backup-minio.sh`, `backup-offsite-sync.sh`,
  `backup-all-databases.ps1`, `verify-restore-relationships.sh`, `acceptance-backup-restore.ps1`, `docker-compose.dr-drill.yml`.
- The server checks' `Compose()` follows remote-deploy.sh's file list (it had put the demo on its `*_app` roles on 2026-12-10).

### Evidence

- Local (this machine): the whole `prodlike-restore` stage green three times on fresh stacks (measured restore 296 / 322 /
  315 s; catalog equal line for line; 51 `DATA-*` counts equal before and after); the journey group and the least-privilege
  classes green; Testcontainers 400 + 1; P-18's scripts green. What those runs found is fixed in this branch, each with a test.
- The PR's run, `main`'s first full run after the merge, and the server (deploy, first backups, the same-host drill, every
  server check): see the final report.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
