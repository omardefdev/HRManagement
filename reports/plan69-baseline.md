# PLAN-69 — the baseline (P-3: plan 0.2–0.5)

Read on `4668ae29`, 2026-12-09 (P0). The inventory of every bypass and every piece of system work is
`reports/plan69-bypass-inventory.md`.

## 0.2 Build and the plan's filters

- `dotnet build HRManagement.slnx -warnaserror`: green (P0).
- The plan's filters (`CrossTenantRls|Ten048|TenantFilterBypass|NpgsqlTenantSession|IntegrationMessageInbox`): unit 52/52, integration
  (Testcontainers) 28/28 — run after P1's interceptor change was in the tree (the same filters pass on both).

## The tables under row-level security (the demo, read-only, 2026-12-09)

Every table with a `TenantId` column is ENABLE + FORCE with `tenant_isolation` (USING and WITH CHECK), owned by its database's
`*_migrator`; the only tables with `TenantId` excluded by name are the 14 `AuditLogs` (the other names of TEN-002C's list carry no
`TenantId` column). PLAN-48's `national_shared_read` is the only other policy.

| Database | Tables with TenantId | ENABLE+FORCE+tenant_isolation | Excluded by name | Owner |
|---|---|---|---|---|
| admin_db | 14 | 13 | AuditLogs | admin_migrator |
| analytics_db | 11 | 10 | AuditLogs | analytics_migrator |
| archive_db | 12 | 11 | AuditLogs | archive_migrator |
| auth_directory_db | 10 | 9 | AuditLogs | auth_directory_migrator |
| compliance_db | 14 | 13 | AuditLogs | compliance_migrator |
| file_storage_db | 12 | 11 | AuditLogs | file_storage_migrator |
| gateway_audit_db | 3 | 3 | — | gateway_audit_migrator |
| hr_contracts_db | 27 | 26 | AuditLogs | hr_contracts_migrator |
| hr_core_db | 105 | 104 | AuditLogs | hr_core_migrator |
| hr_health_db | 15 | 14 | AuditLogs | hr_health_migrator |
| hr_movements_db | 18 | 17 | AuditLogs | hr_movements_migrator |
| hr_training_db | 18 | 17 | AuditLogs | hr_training_migrator |
| idcard_db | 10 | 9 | AuditLogs | idcard_migrator |
| it_infra_db | 12 | 11 | AuditLogs | it_infra_migrator |
| payroll_db | 55 | 54 | AuditLogs | payroll_migrator |

On the acceptance stacks before PLAN-69 the applications migrate at start-up as the administrator (a superuser): the same hardening
runs, but the superuser skips every policy.

## Where a service learns which agencies exist

HR.Core: `Tenants` (global, excluded by name). No other service has a registry; six jobs read DISTINCT `TenantId` of their `AuditLogs`
(global); the gateway knows signed-in users' agencies (`gateway_user_names.AgencyId`). `IAgencyOnboarded` has no consumer.
Details: the inventory, §E.

## How the service clients reach their targets (for P-8)

Every service-to-service client but one calls its target directly (`http://<svc>-web:8080`) with a client-credentials token whose
audience is the target's API audience (`api-hr-core`, `api-payroll`, `api-file-storage`, `api-auth-directory`), and sends the agency
in `X-Tenant-ID` (explicitly or by `ForwardTenantHandler`). The exception is the file-reference client ("FileStorage",
`AddHrFileReferenceClient`): it calls `{HrGateway:InternalBaseUrl}/api/files/{id}/references` through the gateway with an
`api-file-storage` token; the gateway validates only `hr-gateway-client` (401), and would then refuse a token without a `tenant_id`
claim (403). File.Storage's working direct callers: `CandidateDocumentUpload` (`Integration:FileStorageBaseUrl`) and
`DsarFileStorage`. File.Storage reads `X-Tenant-ID` from service callers (`AcceptHeaderFrom=Services`).

## 0.4 The trial run under RLS (2026-12-09, 16:42–16:49Z)

- **Stack:** the production-like stack (`acceptance-up.ps1 -Profile ProdLike -NoBuild`) from images built on `5aa3626b` (P1: the agency
  on every command), with PLAN-69's stack shape: `hrm-bootstrap` (databases, roles, migrations as each `*_migrator`, TEN-002C and
  TEN-048 as the owner, `mq_*` users), every application on its `*_app` role and `mq_*` user, the guard enforced,
  `Seed__Profile=Acceptance`, and `Database:Rls:ThrowOnMissingTenant=false` for the trial only (a working-tree edit, reverted).
- **Bootstrap:** green (16 databases, 30 roles, every migration as the migrator, hardening verified, broker users).
- **Result: no application with an acceptance seed starts.** Thirteen services (HR.Core, HR.Contracts, Payroll, HR.Health, HR.Movements,
  HR.Training, IDCard, Records.Archive, Admin.Logistics, IT.Infra, Dev.Analytics, Compliance, Auth.Directory, File.Storage) stop at
  start-up with `42501: permission denied for schema public`: `AcceptanceSeedReceiptStore.EnsureTableAsync` runs
  `CREATE TABLE IF NOT EXISTS "SeedPackReceipts"` at run time, which an application role (no CREATE on `public`) is refused — and
  PostgreSQL refuses it even when the table exists (the schema's right is checked first). A diagnostic step of the trial created the
  table as each `*_migrator` and hardened it (recorded in `artifacts/plan69/trial/notes.txt`): the same refusal, so the seeds never
  reached a row-level-security check. Only the gateway started (connections seen: `gateway_audit_app`, `hr_core_app`, `keycloak`).
- **The groups** (`journey`, `main`, `isolated`, `identity`, `compensation`, `v1`, the lab's `main`) **could not run**: no application
  but the gateway was up. The counter had no service to read.
- **The work list** is therefore the reading inventory (`reports/plan69-bypass-inventory.md`, every line ending with its phase) plus:
  1. the seed receipt table created at run time by the application → P3 (a table created by each service's migration; the store
     never runs DDL);
  2. the gateway's audit refused under RLS (no agency in its session) → P2 (seen in the inventory; the trial stack's gateway ran as
     `gateway_audit_app`).
  Every later stack of this plan (P6) is the first run past the seeds, and its failures are fixed there.

## 0.5 The demo's readiness (read-only, `scripts/ops069-rls-readiness.ps1 -Target hrm-vps`)

- Registry: 1 agency (`00000000-0000-4000-8000-000000000001`, the national tenant = the pilot agency, D-OPS-3/D-TEN-1).
- 322 tenant tables under row-level security, 225,292 rows; 14 excluded by name (`AuditLogs`).
- **Not ready, two tables:** `gateway_audit_db.gateway_audit_entries` 10,095 rows with an empty agency (78,804 under the national
  tenant) and `gateway_audit_db.security_audit_events` 428 rows with an empty agency (15 national) — the gateway's audit of requests
  without an agency (anonymous, a platform admin outside a session). The gateway's audit query reads these tables by agency
  (`GatewayAuditQueryService`), so they cannot join the technical exceptions (P-14); D-69-4 applies unless P2 finds otherwise.
- Every other check passed: no table without FORCE/WITH CHECK, no unnamed policy, no SECURITY DEFINER function, no application role
  owns anything, no privileged role but the administrator (`hrm_admin`) and `hrm_backup`, each of the 15 `*_app` roles connects to
  its own database only.
- Server facts (names only): `.env` has the 15 `*_APP_PASSWORD` keys; `HRM_DB_POSTURE=demo`, `HRM_MQ_POSTURE=least-privilege`,
  `HRM_DEPLOYMENT_MODE=demo`; running tag `83e986664713`.

## The last nightly run on `main`

`gh run list --workflow ci.yml --event schedule --limit 3`: 48065098535 (2026-12-08, on `04e6a4c3`, before PLAN-68) failure,
47807852623 failure, 47636563212 failure. `main`'s run of record 48211888199 (manual, `4f4bf961`) is green, and the push run on
`4668ae29` (48235629157) is green: the PR starts from a green `main`.
