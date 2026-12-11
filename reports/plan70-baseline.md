# PLAN-70 baseline (P0, 2026-12-11)

Read-only readings and lab trials taken before any change. The plan file `docs/acceptance-plans/PLAN-70-…` exists nowhere
(the repository, every branch, the open PRs): the prompt `docs/acceptance-plans/execution/PLAN-70-AGENT-PROMPT.md` is the
specification. Every value below was read; nothing secret is shown (key names and lengths only).

## 1. The build and the plan's filters (plan 0.2)

- `dotnet build HRManagement.slnx -warnaserror` on `origin/main` + this plan's first files: 0 errors (09:31Z, 3 min 50 s; the
  first attempt failed on this plan's own new tests only, `System.IO.File` shadowed by the `File.Storage` namespace, fixed).
- The plan's filters on the unit project (`Ops070|BackupCatalog|ProductionConfigurationGuard|CiStepsParity|AcceptanceCiScope|
  ProductionWiringMatrix|Ops036|Ops038|Sec004|Ac34|Qa066`): 374 tests, all passed after the changes of P1 (one adapted test:
  `.env.example` lacked `RESTIC_PASSWORD`). `EmployeePiiKeyRingCanary` and `Ops039` stay green in the full unit run (P6).

## 2. The demo server (plan 0.3), read 2026-12-11T08:54–09:12Z

| Reading | Value |
|---|---|
| Clock, zone | UTC (`Etc/UTC`), NTP synchronized. The schedule `02:30` is 02:30 UTC (05:30 Damascus). |
| Disk `/` | 145 GB, 122 GB used, **24 GB free** (84 %) |
| Memory | 24 026 MB total, 17 496 MB available; swap 8 191 MB, 583 MB used; 8 CPUs; load 2.4 |
| Running tag | `86c218698944` (previous `83e986664713`); 21 containers, all healthy (seq has no health check) |
| A backup container running? | **No.** No `postgres-backup`, no `minio-backup`, no other backup container. |
| `/opt/hrm/backups` | 1 782 MB in 36 folders (`pre-plan38` … `pre-plan69`, `pre-demo-pay`, `pre-fix-careers-ref`, `pre-ghcr`); `700 hrm` |
| `/opt/hrm/shared` | `.env` (600, hrm, 9 294 bytes) and five `.env.bak-plan37..42-*` copies |
| `/opt/hrm/secrets` | **absent**: the key rings' certificate is not in use (D-39-3) |
| `/opt/hrm/releases` | 48 release folders (≈1 MB each) |
| Docker | 147 images, 54.2 GB (44.1 GB reclaimable: eight release tags × 17 images); 26 local volumes, 60.4 GB |
| `HRM_DB_POSTURE` | `demo` — but see §2.2 |
| File.Storage provider | `Local` (`HRM_FILE_PROVIDER=Local`; the container has `FileStorage__Provider=Local`, root `/var/hrm/files`) |
| Keys this plan adds | `RESTIC_PASSWORD`, `BACKUP_SCHEDULE`, `BACKUP_OFFSITE_REPOSITORY`, `BACKUP_OFFSITE_RESTIC_PASSWORD`, `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY`, `BACKUP_CHECK_WEEKDAY`: **all absent**. `POSTGRES_BACKUP_PASSWORD` present. No off-site provider is configured. |

### 2.1 Databases (PostgreSQL 16.16, administrator `hrm_admin`)

| Database | MB | Database | MB |
|---|---:|---|---:|
| admin_db | 9.9 | hr_training_db | 9.6 |
| analytics_db | 8.7 | **hrm_admin** (the 17th) | 7.4 |
| archive_db | 9.6 | idcard_db | 10.4 |
| auth_directory_db | 9.2 | it_infra_db | 9.0 |
| compliance_db | 9.3 | keycloak_db | 19.3 |
| file_storage_db | 8.7 | payroll_db | 66.9 |
| gateway_audit_db | 86.0 | postgres | 7.4 |
| hr_contracts_db | 12.2 | template0 / template1 | 7.2 / 7.4 |
| hr_core_db | 41.0 | | |
| hr_health_db | 9.7 | | |
| hr_movements_db | 9.9 | | |

The 17th `CREATE DATABASE` of the demo's `pg_dumpall` is **`hrm_admin`**, the administrator's default database (empty).
Roles: 30 `<svc>_app`/`<svc>_migrator`, `keycloak`, `hrm_backup` (`BYPASSRLS`, member of `pg_read_all_data` only),
`hrm_admin` (superuser). Large objects: **0** in all 18 databases.

### 2.2 The demo's posture in effect is not the `.env`'s

`.env` says `HRM_DB_POSTURE=demo`; the deploy of `86c218698944` (2026-12-10T09:33:14Z) ran with
`docker-compose.posture-db-demo.yml`. At 2026-12-10T11:43:22-34Z every container was re-created **without** that file
(inside PLAN-69's server checks): `hr-core-web` and `payroll-web` now run `Deployment__DbPosture=least-privilege` with
`Username=<svc>_app`. The cause is the server checks' `Compose()` helper (`AcOps36VpsBootTests.cs:164`, used by the
`vps-39f` check's `up -d --force-recreate` of every service), which hard-codes the chain without remote-deploy.sh's posture
files. The switch itself is D-69-4's and not this plan's; this plan makes the helper follow remote-deploy.sh's chain, and its
deploy honours the `.env` (`demo`).

### 2.3 Volumes of the project `hrm`

| Volume | Size | Volume | Size |
|---|---:|---|---:|
| hrm_postgres_data | 461.2 MB | hrm_file_storage_data | 73.3 kB |
| hrm_seq_data | **59.82 GB** | hrm_keycloak_import | 51.2 kB |
| hrm_clamav_data | 112.8 MB | hrm_caddy_data | 23.9 kB |
| hrm_rabbitmq_data | 6.8 MB | hrm_caddy_config | 3.5 kB |
| hrm_bootstrap_results | 284.6 kB | hrm_hr_core_integration_outbox | 0 B |
| 15 key rings (`dp_*`, gateway) | 1.0 kB each | hrm_payroll_integration_outbox | 0 B |

Owners: key-ring files `600 1654:1654`; file-storage folders `755 1654`; `bootstrap_results` files `600 1654`;
`caddy_data` root `700`; `keycloak_import` `644 1001`; `.env` `600 1001:1001` (hrm).

## 3. The backup set, classified

Every named volume of the production/demo chain (29 declared, 26 created on the server) and every host path. The table is
also in `docs/OPS_BACKUP_TOPOLOGY.md`, which a unit test compares with the compose files.

| Volume / path | Holds | Class | Why |
|---|---|---|---|
| `postgres_data` | the cluster: 15 application databases, `keycloak_db` (realm, users), `hrm_admin`, `postgres`, the roles | **in the set** — as a `pg_dump -Fc` per database + the roles' globals, not a file copy | the data exists nowhere else |
| `file_storage_data` | File.Storage's documents (Local provider; one folder per bucket) | **in the set** | nowhere else; `file_storage_db` points at it |
| `dp_hr_core` | HR.Core's key ring: encrypts `Employees.NationalId` | **in the set** (required) | without it national numbers are unreadable and `EmployeePiiKeyRingCanary` stops HR.Core |
| 13 other `dp_*`, `gateway_dataprotection_keys` | antiforgery, cookie and OIDC state keys | **in the set** | tiny; a restore identical to the source (sessions and forms in flight keep working) |
| key-ring certificate `/opt/hrm/secrets/dp-cert.pfx` | protects the rings (optional) | **in the set when present** (absent on the demo, D-39-3) | its password is in `.env` |
| `/opt/hrm/shared/.env` | every password and key | **in the set** (encrypted in the repository) | the restored roles' passwords come from it through `hrm-bootstrap` |
| `/opt/hrm/secrets/` (folder) | the certificate | **in the set when present** | — |
| `rabbitmq_data` | broker users, topology, unconsumed and delayed messages | **rebuilt** (D-70-2): users from `rabbitmq-users.json` by `hrm-bootstrap` step 6, topology by MassTransit; outbox rows are sent again | a broker snapshot cannot match a database dump; delayed saga timeouts in flight are lost (said in the RPO) |
| `keycloak_import` | the rendered realm (placeholders only) | **rebuilt by the deploy** (`fill_keycloak_import`) | — |
| `bootstrap_results` | one result file per deploy (names, counts) | **rebuilt by the deploy** | history only |
| `clamav_data` | ClamAV signatures | **rebuilt** (freshclam at start) | — |
| `caddy_data` | ACME account, certificates and keys | **rebuilt by Caddy** (re-issued at start) | holds TLS private keys; repeated restores may meet Let's Encrypt's duplicate-certificate limit (5 a week) — said in the procedure |
| `caddy_config` | Caddy's autosaved config | **rebuilt** from the Caddyfile | — |
| `hr_core_integration_outbox` | `ExternalIntegrations` file root of HR.Core: no production code path writes it | **left out** | empty on the demo (0 B); any file would be a derived PII export |
| `payroll_integration_outbox` | social-insurance CSV exports (on a user's request) | **left out** | derived, regenerated from `payroll_db`; empty on the demo |
| `seq_data` | logs (59.8 GB, ~1.7 GB/day) | **left out** | operational logs, not needed for a restore; too large for a nightly set |
| `minio_data`, `minio_backups`, `postgres_backups` | inactive profiles (`minio`, `backup`) | **left out** (`postgres_backups`, `minio_backups` removed with the old services) | not created on the server |
| `/opt/hrm/releases/<tag>` | the release bundle (bind-mount source) | **rebuilt from code** (the git tag; `deploy.ps1 -Tag`) | the manifest records the tag |
| `/opt/hrm/current`, `current-tag`, `previous-tag`, `deployments.log` | deploy pointers and history | **rebuilt by the deploy** | — |
| `/opt/hrm/shared/.env.bak-*` | old copies of `.env` | **left out** | superseded |
| `/opt/hrm/backups/pre-plan*` | the manual dumps of earlier plans | **left out of the nightly set**; added once as their own `manual` snapshots (D-70-4, P-11) | backups themselves |
| host configuration (ufw, sshd, swap, daemon.json) | | **rebuilt** by `deploy/vps/host-setup.sh` | — |

## 4. What `hrm_backup` can dump (throwaway PostgreSQL 16, the bootstrap's own SQL)

| Item | Result |
|---|---|
| `pg_dump -Fc` of a table with ENABLE + FORCE RLS | **works**: both agencies' rows, the policy, `FORCE`, the owner, the grants, default ACLs |
| sequences | **works** (`setval` with the current value) |
| `keycloak_db`, `postgres`, the administrator's database | **works** |
| large objects | **refused**: `permission denied for large object` (`pg_read_all_data` does not cover them). The demo has none; the backup counts them and fails by name if one appears |
| `pg_dumpall --globals-only --no-role-passwords` | **works**: roles, attributes (`BYPASSRLS`), memberships |
| `pg_dumpall --globals-only` (with passwords) | **also works**: `pg_read_all_data` can read `pg_authid`, so `hrm_backup` can read password hashes (the prompt assumed it cannot). Not used: no hash goes into the set; the `.env` carries the passwords |
| `pg_export_snapshot()` + `pg_dump --snapshot` | **works**: the counts and the dump share one snapshot |
| restore into a fresh cluster (globals, then `pg_restore` as its administrator) | ownership, ENABLE+FORCE, the policy, every grant come back. One error: `GRANT … GRANTED BY <source superuser>` (PG16 needs the grantor's ADMIN OPTION) → the restore filters the globals |

## 5. Every outward effect of a started system (for P-8)

Only `edge` (Caddy), `hr-gateway`, `keycloak` and `seq` sit on networks with egress on the demo; every module, PostgreSQL,
RabbitMQ and ClamAV are on `internal: true` networks.

| Effect | Service | Switch that turns it off or keeps it inside the project |
|---|---|---|
| Candidate mail (SMTP) and SMS | hr-core-web | `Notifications__Candidate__Provider=None` (the demo's value) |
| Keycloak admin API (directory sync, leaver reconciliation) | auth-directory-web | in-project `http://keycloak:8080`; the drill's own Keycloak; `Keycloak__DirectorySync__Reconcile__Enabled=false` holds the daily job |
| Realm reconcile (client secrets, redirect URIs) | keycloak-reconcile | in-project; writes the drill's restored realm only |
| OIDC sign-in, issuer, host names | hr-gateway, keycloak | the drill's own `APP_DOMAIN` / `SSO_DOMAIN` (`*.hrm-drill.test`), its own edge on loopback with `tls internal` |
| SIEM alert webhook | hr-gateway | `SecurityAudit__DetectorEnabled=false` |
| Seq log shipping | every service | `Serilog__SeqUrl=""` in a drill (no Seq started) |
| OTLP | every service | `OpenTelemetry__Enabled=false`, empty endpoint (already the demo's values) |
| RabbitMQ (bus outbox, consumers, sagas) | 14 modules | the drill's own broker (in-project DNS `rabbitmq`, its own network) |
| ClamAV scans, freshclam | file-storage-web, clamav | in-project; freshclam has no route on the internal networks |
| ACME (Let's Encrypt) | edge | `CADDY_SITE_TLS=tls internal`, loopback-only port, non-public names |
| Integration file outboxes, bank file, government connectors | hr-core, payroll | files only (no delivery code exists); connectors in `File` mode |
| Host ports and names that collide on one host | every service | fixed `container_name` reset, edge's fixed subnet/IP reset, Seq and Keycloak ports not published |

Time-driven jobs (they would catch up on the restored data at start): with a switch — recruitment intake close, offer and
reserve expiry, candidate notifications and retention, workflow outcome reconciliation, salary-change activation,
commencement watch, leave-schedule reconciler, file-reference outbox, inbox retention, directory leaver reconciliation, SIEM
detector, audit retention (already off). **Without a switch** — `WorkflowApprovalSweepJob` (idcard, compliance,
hr-contracts), `AssetApprovalStartRetryJob` (admin-logistics), `FileGarbageCollectorJob` (file-storage): P-8's shared switch.

## 6. Today's scripts in the lab (plan 0.4)

The manual trial of `scripts/backup-postgres.sh` and `scripts/restore-postgres.sh` runs on the first production-like stack
of this plan (P6), whose images are built once from the code that adds the drill's job hold (P-8). Read from the code before
it (each a defect this plan removes):

| Today's path | What it does | What breaks a restore |
|---|---|---|
| `postgres-backup` (profile `backup`) | `while true; backup-postgres.sh; sleep 86400` | never started by any deploy; the script's exit code is never read |
| `minio-backup` (profile `minio`) | `backup-minio.sh \|\| true` | never started; a failure is swallowed |
| `backup-postgres.sh` | 16 named databases (`hrm_admin`, `postgres` missed), one catalog line per dump | no roles, no documents, no key rings, no `.env`; counts not recorded; no verification before a "set" exists; retention deletes by age with `\|\| true` |
| `restore-postgres.sh` | one dump into one database, default user `hrmanagement` | needs the roles first (ownership, grants and policies name them); nothing restores volumes, the key rings or the secrets; nothing starts the applications |
| `verify-backup-catalog.sh` | component freshness (36 h) for `postgres,minio` | `minio` lines never exist; no health check or smoke reads it |
| `acceptance-backup-restore.ps1` (AC-34) | dumps 16 databases, restores five into a throwaway PostgreSQL, `--no-owner --no-privileges` | no volume lost, no application started, ownership and policies not restored |

## 7. How the server checks sign in on the demo

`AcOps36VpsBootTests.SignInAsync` (code flow through the edge): GET `https://APP_DOMAIN/ui/hr-core/` → Keycloak's form →
POST `username`, `password`, `credentialId` → the `form_post` page (upper-case tags) → POST its hidden fields to
`signin-oidc`; the socket goes to `VPS_TARGET_IP`, the certificate is verified; the demo users' password is read over ssh
into memory. The password grant is closed on the demo. The drill's proof uses the same flow against the drill's own edge.

## 8. CI on `main`

- Nightly (`schedule`) runs: 48594902597 (2026-12-10, failure in 10 min: CI, CodeQL, E2E, Acceptance), 48324837920 and
  48065098535 (failures). `main` after PLAN-69's merge: push run 48665457507 green; full run 48665817885 red (AC-06's
  repeated pick, PLAN-69's merge note); PR #74 merged (`eaed2cae`); its push run 48715179258 green and the full run
  48715595793 (2026-12-11T04:45Z, workflow_dispatch) **green**.
