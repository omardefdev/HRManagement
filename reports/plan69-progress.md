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

## P2 — system work, agency by agency (done)
- Registry: `KnownTenants` (ServiceDefaults/Tenancy/KnownTenants.cs; global table, no TenantId column) in the 13 service databases
  and gateway_audit_db (migrations OPS069_KnownTenants x13, OPS069_GatewayAuditAgencies); HR.Core uses its `Tenants` table
  (AddTenantsTableAsKnownTenants). Filled by: the national tenant at start; the agencies the service's global AuditLogs name, at
  start; the first save of an agency's rows (TenantIdStampInterceptor -> KnownTenantWrites, so a seeder that creates an agency
  registers it at once); the shared consumer of IAgencyOnboarded (every service with consumers); and HR.Core's
  `GET api/internal/agencies` (policy Service.HrCoreAgencyDirectory, scope hr-core.lookup) at start and daily, called by the six
  services whose service account already holds hr-core.lookup (HR.Contracts, HR.Movements, Payroll, Admin.Logistics, Compliance,
  Auth.Directory). Decision D-P2-1: no new scope or client in the realm for the other services (that would change the production
  realm and wiring); they learn agencies by the four other paths. The gateway: national + its writers register (no bus, no S2S).
- TenantScope.RunForEachAsync / RunForTenantsAsync (ServiceDefaults/Tenancy/TenantScope.cs): one agency per pass inside
  TenantIdFlow.Enter and its own DI scope, failures isolated and logged by agency, a log line with the time per agency, and the
  counter tenant_scope_runs_total{job,tenant,outcome}.
- Jobs converted (bypass removed, leader lock once around the loop): file-reference outbox, inbox retention, outbox metrics, offer
  expiry, intake close (+ competition lifecycle sites), reserve expiry, candidate notifications (17 sites), candidate retention
  (agencies no longer read across), leave-schedule reconciler, workflow outcome reconciliation, hire commencement watch, file scan,
  file GC (AllTenants gate kept: off = nothing tenant-owned is touched, as before). The four jobs that already found their agencies
  in the global AuditLogs (approval sweep x3, pay-profile activation, asset retry, leaver reconciliation) keep that source and now
  run through TenantScope.RunForTenantsAsync (D-P2-2: their tests prove that source under RLS).
- HR.Core start-up org-unit maintenance loops over the agencies; provisioning runs inside the new agency; the quarantine
  reconciliation moves an orphan by delete (inside the orphan's agency) + insert (inside the assigned one) in one transaction,
  refused when other rows depend on it (a single UPDATE cannot cross agencies under WITH CHECK); its resolve now validates an
  antiforgery token (GET api/tenant-quarantine/antiforgery; AC-08 fetches it).
- The gateway's audit: each row inside its agency; a request without an agency -> the platform (national) tenant with
  WithoutAgency=true (hashed only when set; an agency's auditor never sees it, the platform does); the chain's head kept in
  gateway_audit_chain_state.LastEventHash; every cross-agency reader (platform search, chain verify, SIEM, WORM, retention,
  journey) loops over KnownTenants with an explicit agency predicate (correct also under a superuser session); the context's agency
  comes from TenantIdFlow only (FlowTenantContext).
- Purposes removed from SystemTenantBypassPurpose: BackgroundQueueProcessing, TenantProvisioning, OrganizationMaintenance,
  PolicyResolution, NationalReferenceLookup; IgnoreTenantFilterForPlatformReconciliation removed (no call site).
- Messaging prerequisites done here: TenantIdConsumeFilter refuses an agency-bound message without the header
  (missing-tenant-header, counted) and runs the platform messages (IAgencyOnboarded, IPolicyPublished, IReferenceDataChanged)
  inside the national tenant (ConsumerTenantBinding); sends carry X-Tenant-ID like publications (saga timeouts).
- Tests: unit Ops069TenantScopeTests (5); integration Ops069SystemWorkPostgresTests (4: file references for two agencies + a pass
  outside the loop refused by name; org-unit paths for two agencies; the gateway's audit keeps every row incl. no-agency ones and
  verifies; the gateway migration as a NOSUPERUSER owner moves the chain head and registers agencies, FORCE restored). Adapted
  (meaning kept): GatewayAuditQueryServiceTests, Iam051 scope tests (rows as the writer stores them), FileGarbageCollection,
  FileReferenceOutboxTenantDelivery, Hcm030 retention (one run per agency), FileReferenceTenantPipeline, Fs030 upload,
  GatewayAuditPathScrub migration test (reads only the planted schema's columns), Hcm030 notification concurrency.
- Results: unit filter 1255/1255; integration filter 101 + 15 green; architecture 447/447; wiring matrix 77/77 and
  int037-wiring-check PASS (docs/SERVICE_WIRING_MATRIX.md re-rendered).
Finished (UTC): 2026-12-09T17:25:33Z (P2)

## P3 — the seeds under RLS (in progress)
Started (UTC): 2026-12-09T17:26Z (inventory by a read-only subagent, 17:24Z -> 17:37Z; careers inventory for P4 in parallel)
- Receipts: `SeedPackReceipts` is created by each service's migration (13 OPS069_KnownTenants + HR.Core's OPS069_SeedPackReceipts),
  so the bootstrap's TEN-002C puts it under RLS and no application role runs DDL; `EnsureTableAsync` creates it only where missing
  (development databases). Every raw receipt command applies the receipt's agency (TenantSession.ApplyAsync); the runner checks
  an agency's receipt inside that agency (it was checked with no agency before Push).
- SeedInitialization removed from the enum: HRCoreDataSeeder, NationalSeedOrchestrator, BenefitPlanSeeder, CodePolicyUpgrades
  (national frame, checks read the national rows they write); AcceptanceDataSeeder (pack guard reads each agency inside it, the
  "already applied" check inside the agency frame); AcceptanceAuthSeeder (personas and roles read per tenant inside the tenant —
  the national read made the first Acceptance start fail at `roles.Single`); AcceptanceFileStorageSeeder; the six HR.Core patches
  (Reports and States checked their fixed ids outside agency A — a second start re-inserted them; MDM check moved inside the
  agency). Demo profile: IT.Infra, Records.Archive, HR.Training, Admin.Logistics enter the national tenant around their demo
  seeds (their Program.cs set no agency); Admin's development reclassification loops over the agencies (TenantScope).
- Idempotence fixed (pre-existing, found by the test): BenefitPlanSeeder rewrote UpdatedAt at every start; the planning patch moved
  its sample cost centres onto the positions a later patch adds (a second start rewrote 3 rows). Both now write only once.
- File-reference client (P4 work in the tree): `Integration:FileStorageBaseUrl` added to the 7 services' appsettings.Development.json
  and to 15 integration test hosts that set HrGateway:InternalBaseUrl (the client now calls File.Storage directly).
- Test: integration Ops069SeedsPostgresTests (13): 12 services' acceptance seeders and HR.Core's real start-up (test host, national +
  acceptance packs + patches + reports + maintenance), each twice as a NOSUPERUSER NOBYPASSRLS role under TEN-002C with
  ThrowOnMissingTenant=true: three agencies written, no empty agency, second run writes nothing (counts of every tenant table by
  agency). File.Storage's seed (object store) is proved by the stacks' start (AC-OPS-69g). 13/13 green.
- Follow-ups of P2 found by the full unit run (8037/8043 before the fixes): Obs003 and AC-37's gateway tests now name the agencies the
  gateway knows (rows stored as the writer stores them); the quarantine resolve integration test fetches the antiforgery token with a
  fixed test user (P2 made the resolution validate one). The 3 Payroll consumer tests are P4's (the inbox refuses the empty agency).
- Results: unit 8037 + the 6 fixed (12/12 rerun); integration Ops069Seeds 13/13, touched hosts 122 + quarantine 2/2.
Finished (UTC): 2026-12-09T18:28:24Z (P3)

## P4 — /careers, messages, file references (in progress)
Started (UTC): 2026-12-09T18:33Z (careers inventory by a read-only subagent, 17:24Z -> 17:32Z)
- careers_public_read (TenantRlsMigrationHelper.PublicCareersReadPolicies; HR.Core migration OPS069_PublicCareersRead; the same SQL
  in scripts/sql/ops069-public-careers-read.sql, applied and verified by the bootstrap and run-migrations.sh after TEN-048, and on the
  self-migration path): PERMISSIVE FOR SELECT on RecruitmentCompetitions (announced, not cancelled, public channel),
  CompetitionLines and OrgUnits (of a visible competition's line), CompetitionResultVersions (published and current) and their
  CompetitionResults, RecruitmentRequisitions (published, public channel or a visible line), PublicJobPostings (the product's own
  page rule: published, or intake closed / past its closing date, with its requisition visible). No cycle (postings -> requisitions
  -> lines -> competitions; results -> versions -> competitions). Today = UTC date, as the code.
- Portal: PublicCareersPortal leaves the enum. The listing, a posting's and a competition's lookup and the published results run in
  TenantIdFlow.EnterPublicScope() through TenantFilterBypass.ForPublicCareers (lifts EF's filter only inside the public scope); the
  page's own data, apply and competition apply run inside the posting's / competition's agency; the citizen reference (one
  national sequence) is numbered inside the national tenant; the candidate session's work (28 sites) runs inside the session's
  agency with no bypass; the one-time code and Track find a reference agency by agency (CitizenReferenceLookup over Tenants) and
  then work inside the row's agency (Track's status read had no agency before). HR staff's results document reads its own agency
  only (the bypass let any id through). PublicCareersController.ShownOnItsPage is the product's page rule (Details uses it).
- Known edge (recorded, not changed): a competition posting whose intake was closed early (before its closing date) is no longer
  reachable by its old posting link (the competition page itself stays public).
- Messages: Ops069ConsumeFilterTests (unit, 6), Ops069ConsumerTenantBindingTests (every consumer of src/ in exactly one list:
  tests/architecture/ops069-agency-bound-consumers.json = 112, PlatformConsumers = 3; planted consumer caught; the careers SQL file
  equals the migration's), Ops069PublisherGuardTests (one shared bus that stamps publications and sends; a planted own bus caught;
  a job inside the agency loop publishes with each agency), Ops069InboxReceiptTests (integration as the app role: receipt under the
  message's agency, second delivery skipped, other agency separate, no agency -> fails by name and no receipt, unique violation vs
  a row refused by WITH CHECK). The 3 Payroll consumer unit tests consume inside the message's agency.
- File references: FileReferenceClient calls File.Storage directly (Integration:FileStorageBaseUrl, as the service's other File
  callers) with the service token and X-Tenant-ID; wiring matrix, compose files and 7 k8s patches carry the key; 7 services'
  appsettings.Development.json and 15 integration test hosts set it.
- Tests: integration Ops069PublicCareersPolicyTests 2/2 (A and B published only; candidates, applications, exam records never;
  insert refused 42501, update/delete reach nothing; policy = ShownOnItsPage; EF's public read with ThrowOnMissingTenant=true),
  Ops069InboxReceiptTests 2/2; unit Ops069 42/42.
Finished (UTC): 2026-12-09T19:24:04Z (P4)

## P5 — stacks, tests' database access, guards, AC-OPS-69 (in progress)
Started (UTC): 2026-12-09T19:58Z
- Stacks: both acceptance stacks already run hrm-bootstrap + *_app roles + mq_* users, migrations off, both postures
  least-privilege, ThrowOnMissingTenant=true (P1); passwords generated per stack by Write-AcceptanceStackEnvFile/init-secrets.
  E2E (docker-compose.ci-e2e.yml): ThrowOnMissingTenant=true on every application; the stack itself stays the developer stack
  (administrator connections, migrations at start, demo seed) — moving it to the bootstrap changes the suite's design:
  recorded for QA-H (D-P5-2). Stage limits: measured again after the stack runs (P6).
- Tests' and scripts' database access (D-P5-1): reads as hrm_backup over the container's socket (AcceptanceMessagingHelper,
  AcV1Evidence's role reads as the role itself, 12 acceptance scripts). FOUND (the prompt said they already went through
  fixtures): the C# acceptance classes arrange states by SQL — about 100 statements in 27 classes. They now write as the
  database's <svc>_migrator with FORCE lifted for the written tables inside the statement's one transaction, as the fixture
  runner's lesson says (AcceptanceSqlWrites + RunAcceptancePsqlAsync); converting them to indexed fixtures is listed for QA-H.
  Fixtures apply as the migrator (AC-08 hr_core_migrator, AC-19 analytics_migrator). AC-08's operator tools
  (assign-tenants.ps1, reconcile-tenants.ps1) gained a -PostgresContainer mode: reads hrm_backup, writes the database's migrator
  with FORCE lifted per statement. AC-OPS-38/AC-TEN-48 read/write through the same helper on their stack. AC-OPS-39g's clone and
  AC-34's restore drill run on a throwaway PostgreSQL container of the test (dumped by hrm_backup), never the stack's
  administrator. Ops069AdministratorAccessArchitectureTests: no hrm_ci / POSTGRES_USER in the acceptance project (server checks
  *Vps* excepted, P-13) nor in scripts/acceptance-*.ps1.
- Guards (P-10): Ops069SystemBypassArchitectureTests (named sites of IgnoreTenantFilterForSystem, IgnoreQueryFilters,
  IgnoreTenantFilter, ForPublicCareers; the enum = NationalSharedRead; every hosted service in
  tests/architecture/ops069-hosted-services.json: 20 agency loops, 52 global with reasons; planted negatives);
  ten002c-harden-tenant-rls.sql now also refuses BYPASSRLS on any role but hrm_backup, an application role owning objects, and an
  unnamed SECURITY DEFINER function; Ops069PolicyInventoryPostgresTests (15 databases: FORCE + both clauses, only named policies,
  planted extra policy found).
- AC-OPS-69: AcOps69ProductionRolesRlsTests (a..h, prodLike isolated, required) with scripts/acceptance-ops069-readiness-probe.ps1
  and the indexed fixtures AC-OPS-69-unknown-agency-row(-remove) (it_infra_migrator); readiness script -User hrm_backup.
  69b agency B uploads through svc-hr-core's service upload (no agency-B persona has the file module). AcOps69VpsChecks (4,
  read-only). ac-ownership: AC-20 provesClaim true, AC-OPS-69 row.
- Demo files (P-15): docker-compose.posture-db-demo.yml holds the administrator connections (added by remote-deploy.sh only in
  demo mode with HRM_DB_POSTURE=demo/empty); vps-demo lost its connection strings and DbPosture; remote-deploy.sh accepts
  least-privilege in demo mode; lint-compose covers both postures (3 chains PASS); bundle and init-secrets list the file;
  OPS_VPS_SINGLE_HOST.md section.
- Results: unit filters 477/477; integration Ops069PolicyInventory 1/1.
Finished (UTC): 2026-12-09T19:40Z (P5 code; AC-OPS-69's first run is P6's)

## P6 — the local stacks and the independent review (in progress)
Started (UTC): 2026-12-09T19:41Z
- Image build 2 started 19:41Z on 8e586470 and was CANCELLED at 20:05Z (migrator still compiling): the independent review's findings
  reach the images (careers policy, jobs, HR.Core). It counts as no build; the next one is build 2 of 3.
- Reference check of AC-OPS-69 (read-only subagent, 19:42Z -> 19:58Z): every name, route, persona, client and log format exists;
  six gaps fixed (69c's posting selection: closed requisition, vacant position, public channel, closing-date fallback, and the
  success redirect asserted; 69c's unpublished pick excludes intake-closed requisitions; 69f reads Auth.Directory's own _error
  queue, 500 deep; 69h's exact count; the VPS careers query's channel; the readiness script names the administrator as the
  cluster's bootstrap role (oid 10), so a read as hrm_backup can be READY).
- Independent review (subagent, prompt + plan + diff, 19:46Z -> 20:05Z), 9 findings, dispositions:
  1. major, careers_public_read reached every session and whole rows: ACCEPTED — every clause now applies only in the public scope
     (no agency in the session), so an agency's session never reads another agency's published rows; the public scope is entered
     only by PublicCareersController (new guard) and its results query projects exam number and outcome. Residual, recorded: a
     public-scope query could select a result row's score columns; a projection table is a possible hardening (no plan part
     deferred: the plan asks for the policy on the published results).
  2. major, a posting never published was admitted after its closing date: ACCEPTED — the policy and ShownOnItsPage admit a posting
     without a requisition only while published (or when its competition is announced: the page redirects there), and one with a
     requisition only when published, past its closing date or its intake closed with the requisition published.
  3. inactive agencies skipped by the loops: ACCEPTED — IKnownTenantSource.AllTenantIdsAsync and includeInactive for the
     data-lifecycle jobs (candidate retention, workflow outcome reconciliation, file scan, file GC, file-reference outbox, outbox
     metrics, inbox retention, the gateway's audit readers).
  4. the reference lookup stopped at the first agency: ACCEPTED — every agency is read every time.
  5. the readiness verdict could fail open: ACCEPTED — psql's errors are read (stderr) and each is a problem; a live read must reach
     the end of every database; tenant_isolation's predicate is checked against TEN-002C's; the two reads only on their named
     tables of hr_core_db and SELECT-only. Three new recorded negatives.
  6. guard holes and Get/Set restores: ACCEPTED — named sites for EnterPublicScope and TenantSession.ApplyAsync; a controller enters
     an agency only in PublicCareersController and TenantQuarantineController; TenantIdFlow.Capture restores a whole frame (the
     portal's three save/restore pairs use it); the guard ignores text inside string literals.
  7. Enter vs the claim (no call site): RECORDED — the controllers' guard keeps a request from entering another agency.
  8. the public competition page counted only still-published requisitions: ACCEPTED — built inside the competition's agency after
     the public lookup (TenantIdFlow.EnterAgencyOf). The results of a cancelled competition are no longer public: DECIDED (a
     cancelled competition is not published to the public).
  9. tests writing the loop by hand: RECORDED — AC-OPS-69e reads the real jobs' records on the stack; Ops069TenantScopeTests gains
     the inactive-agency case; D-P5-2 stays an open gap for QA-H.
- Results after the fixes: solution build -warnaserror green; unit Ops069 60/60 and the careers/portal groups 1190 + the redaction
  test's known timing flake under load; integration careers/jobs 25/25.
