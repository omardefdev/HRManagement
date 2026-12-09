Started (UTC): 2026-12-09T13:18:10Z

# PLAN-69 progress (OPS-D: every service on its production database role, under enforced RLS)

Main folder: /home/omar/HRManagement (owner's Linux notebook). Branch: feature/plan-69-ops-db-roles-rls from origin/main 4668ae29.
Keep-awake: systemd-inhibit PID in artifacts/plan69/keepawake.pid (439742), started 2026-12-09T13:18Z.

## P0 — preconditions (2026-12-09)
- Sessions: two older Claude Code processes (PIDs 30428, 3190874) are idle (no child process); this session alone works.
- origin/main holds PLAN-68: merges of PR #71 (4f4bf961) and PR #72 (4668ae29) present.
- Tree clean (only this progress file untracked). gh: omardefdev active, scopes repo+workflow. ssh hrm-vps -> hrm; the host
  fingerprint matches the recorded one (ssh-keyscan compared; checking never bypassed).
- Plan file docs/acceptance-plans/PLAN-69-*.md: absent on origin/main, on every local/remote branch and in the tree ->
  this prompt is the specification (as PLAN-68). Prompt written from the session's text and committed (1cd799ab).
- PLAN-68 merge note cherry-picked (759e0d68); docs/plan-68-merge-note deleted after checking its content is on this branch.
- Open PRs not touched: #68 (FIX-WF46J), #40, #42, Dependabot's.
- Last nightly on main: 48065098535 (2026-12-08, on 04e6a4c3, before PLAN-68) failure; main's latest full run 48211888199
  (workflow_dispatch, 4f4bf961) success; push run on 4668ae29 48235629157 success. The PR starts from a green main.
- Disk: 6.1 GB free at start. Removing earlier plans' leftover CI clones (~/plan62/64/65/68-ci-clone, ~17 GB, this repo's
  tool clones) was refused by the session's permission classifier: space for the image builds will come from this repo's
  own images and build cache (old hrm-acceptance-*/hr-migrate images replaced, build cache pruned by id).

## P0 — demo facts (read-only, 2026-12-09 ~13:35Z)
- Running tag 83e986664713; HRM_DEPLOYMENT_MODE=demo, HRM_DB_POSTURE=demo, HRM_MQ_POSTURE=least-privilege.
- .env has the 15 *_APP_PASSWORD keys (names only read). / 145G, 30 GB free. 21 containers.
- pg_roles: 15 *_app + 15 *_migrator (all NOSUPERUSER NOBYPASSRLS), keycloak, hrm_backup (BYPASSRLS), hrm_admin (superuser).
- Readiness (scripts/ops069-rls-readiness.ps1, read-only): 1 agency in the registry (00000000-0000-4000-8000-000000000001,
  the national/pilot tenant: D-OPS-3 = D-TEN-1, so loops there run once); 322 tenant tables under RLS (225,292 rows);
  14 excluded by name; NOT READY on two tables:
    gateway_audit_db.gateway_audit_entries 10,095 rows with an empty agency;
    gateway_audit_db.security_audit_events 428 rows with an empty agency.
  Every other check passed (every tenant table ENABLE+FORCE+tenant_isolation with WITH CHECK, no app role owns anything,
  no SECURITY DEFINER, no privileged role but the administrator and hrm_backup, each *_app connects to its own db only).
- Finding (P-5, the gateway's audit rows): the gateway's GatewayAuditDbContext has no tenant session interceptor; its
  tables carry TenantId (nullable) and are hardened by the bootstrap, so as gateway_audit_app every audit insert is refused
  (WITH CHECK, no app.current_tenant) -- on hrm-leastpriv today the audit goes to the DLQ. The audit is one hash chain
  across agencies (ChainKey "default"; sealing reads the last entry of any agency). Design to follow in P2.

## P0 — baseline (done)
- Inventories by two read-only subagents (jobs ~15 min, consumers/raw/clients ~18 min, in parallel, 13:22–13:41Z); written to
  reports/plan69-bypass-inventory.md (jobs, bypass sites, seeds, portal, consumers, raw access) and reports/plan69-baseline.md;
  the consumers agent's full text is artifacts/plan69/inventory-consumers-raw-clients.md.
- scripts/ops069-rls-readiness.ps1 (read-only, ASCII; -Target ssh / -ComposeProject / -Container / -RecordedInput) with its unit
  test Ops069RlsReadinessScriptTests on testdata/ops069/readiness/*.txt (6 recorded inputs): 9/9.
- Baseline filters: unit 52/52, integration 28/28.
- Decisions so far:
  * D-P0-1: the demo is NOT READY by the script (gateway audit rows with an empty agency, 10,095 + 428). The gateway's audit is read by
    agency, so the table cannot be a technical exception. Unless P2 finds a way that changes no row, P-15's step 2 waits for the
    owner (D-69-4) and the plan goes on.
  * D-P0-2: HR.Core keeps `Tenants` as its registry of agencies (no KnownTenants copy).
Finished (UTC): 2026-12-09T13:46:34Z (P0)

## P1 — the agency on every command (in progress)
- Written before P0's commit (in the tree): TenantIdFlow frames (Enter, EnterPublicScope, IsPublicScope), Tenancy/TenantSession.cs
  (per-connection memory, ApplyAmbientAsync helper, counter db_command_without_tenant_total{service,table}, the setting
  Database:Rls:ThrowOnMissingTenant), Tenancy/TenantRlsExclusions.cs, NpgsqlTenantSessionInterceptor as connection + command +
  transaction interceptor. Tests: Ops069TenantSessionTests (unit, 16 cases) and Ops069TenantPerCommandPostgresTests (5/5 as the
  fixture's NOSUPERUSER NOBYPASSRLS role owning nothing; the tables owned by the fixture's administrator, hardened by TEN-002C).
- Next: the helper at the raw access sites, the trial-run stack, the first image build, the trial run.
- P1 commit 5aa3626b (interceptor, helper, stack shape). P2 work in progress is in `git stash` "plan69-p2-wip" while the trial's
  images build (an image build copies the working tree): pop it after the service images are built.
- Image build 1 (trial): migrator started 14:02Z (artifacts/plan69/build1-migrator.log, compose BuildKit), then the 16 services one at
  a time (artifacts/plan69/build-images.ps1). Disk before: 12 GB free after removing this repo's old images and unshared cache.
- 2026-12-09 14:23Z: disk at 1.6 GB free after the migrator image; this run's migrator cache pruned by id (5.2 GB). Owner approved
  (in this session, answer at ~16:38Z) deleting the four old CI clones of PLAN-62/64/65/68 (~17 GB): done, 22 GB free.
- Image build 1: migrator 1224 s (14:02–14:23Z); services started 14:36Z (artifacts/plan69/build1-services.log).
- STAND-STILL: 14:24Z -> ~16:38Z (about 2 h 14 min) waiting for the owner's answer to the disk question (the service images finished
  at 14:45Z meanwhile). Cause: the permission classifier refused deleting the old CI clones; the owner approved it.
- Trial run (P-3 0.4), 16:42Z -> 16:49Z: prod-like stack from images 5aa3626b, hrm-bootstrap + *_app roles + mq_* users, Seed=Acceptance,
  ThrowOnMissingTenant=false (working-tree edit for the trial only, reverted). Result in reports/plan69-baseline.md «Trial run».
Finished (UTC): 2026-12-09T16:49:52Z (P1, with the trial run)
