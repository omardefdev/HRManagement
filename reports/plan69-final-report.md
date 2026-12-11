# PLAN-69 — final report: every service on its production database role, under enforced row-level security (OPS-D)

The plan file `docs/acceptance-plans/PLAN-69-ops-production-db-roles-enforced-rls.md` is not in the repository; the execution prompt
(`docs/acceptance-plans/execution/PLAN-69-AGENT-PROMPT.md`, committed first) is the specification, as in PLAN-68.

## 1. For the owner, first

- **The demo is NOT in `least-privilege`.** The release (86c218698944) runs there in the `demo` posture. The switch waits for your
  decision (D-69-4): `scripts/ops069-rls-readiness.ps1 -Target hrm-vps` reports **10,095 rows in
  `gateway_audit_db.gateway_audit_entries` and 428 in `gateway_audit_db.security_audit_events` with an empty agency** (requests
  recorded before the gateway wrote every row in its agency; 78,804 audit rows are under the demo's agency). The gateway's audit
  search reads them back by agency, so they are not a technical exception, and no row was changed. Your options: assign them to the
  demo's agency (one fixture, by the migrator, then the readiness again), archive and remove them, or accept them as a named
  exception for the audit tables. Then the switch is one word in `/opt/hrm/shared/.env` and one deploy of the same tag
  (`docs/OPS_VPS_SINGLE_HOST.md`).
- **An agency sees an inherited national policy template without its publication line** (maker, publisher, date):
  `PolicyPublications` is outside your national read list (D-TEN-2). Extend that list, or show «منشور وطنياً» with the version's dates.
- **The demo's RabbitMQ health check** (`rabbitmq-diagnostics ping`, 5 s) starts an Erlang VM every 10 s and times out under load:
  RabbitMQ is fine, its flag flips to unhealthy. A lighter check or a longer timeout is a one-line change for OPS-H.
- **Four server checks stay blocked for data:** no vacant funded position without a requisition is left on the demo (the checks
  that make requisitions keep them, as PLAN-68 found). A position to free, or the checks to cancel what they make.
- **`main`'s full run (48665817885) is red on one class not of this plan:** AC-06's repeat pass picked an employee the product's
  conflict gate refuses (§15); AC-OPS-69 passed there (8/8). Its fix is a small change to the test's pick, on a branch of its own.
- **This machine:** the session's CI clone (`/home/omar/plan69-ci-clone`, my own, 4.6 GB) and this plan's first-build images were
  removed when the disk filled during the deploy; nothing else was touched. gh's active account here is `omar2def` (no push right):
  I pushed with the owner account's token per command and left the active account as it was.

## 2. Summary per phase

- **P0 (baseline, read-only):** every tenant-filter bypass and every piece of system work inventoried with the agency it runs in
  (`reports/plan69-bypass-inventory.md`); the tables under row-level security per database; the demo's readiness read through the new
  read-only script `scripts/ops069-rls-readiness.ps1` (NOT READY: the gateway's audit rows of requests without an agency).
- **P1 (the agency on every command):** `NpgsqlTenantSessionInterceptor` is a connection, command and transaction interceptor: it applies
  the ambient agency before each command (a parameter, never SQL text), clears it when there is none, forgets what it applied when the
  connection opens or closes, a transaction or savepoint rolls back, or the connection is reset; a command on a tenant table with
  neither an agency nor the declared public scope is counted (`db_command_without_tenant_total{service,table}`) and, with
  `Database:Rls:ThrowOnMissingTenant=true` (both acceptance stacks, the E2E stack), refused by name. Raw connections use one helper
  (`TenantSession.ApplyAsync`). The trial run on the first images (all applications on their roles) produced the work list.
- **P2 (system work per agency):** a global registry of agencies per service (`KnownTenants`, HR.Core's `Tenants`), filled at start-up,
  by `IAgencyOnboarded`, by HR.Core's service-only directory and by the first write of an agency; `TenantScope.RunForEachAsync` runs a
  job once per agency in its own scope, records time and failures by agency, one agency's failure never stops the others. Every job,
  maintenance and provisioning path converted; four purposes of the bypass removed; the gateway's audit written and read per agency.
- **P3 (seeds):** national seeds inside the national tenant, every acceptance and demo seed inside each agency, checks reading the
  scope they write; `SeedPackReceipts` created by migrations (no DDL by an application role); a second start writes nothing.
- **P4 (/careers, messages, file references):** `careers_public_read`, the portal in the public scope or inside its session's agency;
  the consume filter's two lists, the inbox under the message's agency, the publisher's guard; the file-reference client calls
  File.Storage directly (it was never delivered through the gateway).
- **P5 (stacks, tests, guards, AC-OPS-69):** the tests read as `hrm_backup` and write as the migrator; the guards; AC-OPS-69a..h; the
  demo's posture file.
- **P6 (stacks and the review):** an independent review (9 findings: 7 fixed with tests, 2 recorded); image builds 2 and 3; every
  P-12 stack fresh on the roles, each ending with the counter, the connections and the seeded counts; the stacks found three product
  defects of this plan (an agency-bound message without its header looped; a platform admin outside an entered agency ran queries
  with no agency; the gateway's registry counted as audit rows) and one finding for the owner (an agency sees no publication line of
  an inherited national template), all handled; the classes the fixes touch rerun green on build 3.
- **P7 (gates, PR):** the full Testcontainers step, the Release build `-warnaserror`, the local CI steps in a fresh clone (run 1:
  formatting, a new High advisory on `Microsoft.Bcl.Cryptography` and a known timing flake; fixed; run 2: 93 passed, 1 not run by
  plan), the pre-push check; PR #73.
- **P8 (the demo):** backup, readiness (NOT READY, unchanged), a picture tool that had been reporting an old reading fixed, the
  GHCR build (an upstream libc CVE at its Trivy gate, fixed by applying the base OS's updates), step 1 deployed and healthy; the
  switch not done (D-69-4); the PR's first full run found two CI-only defects of this plan (E2E start-up migrations, the images
  script's env file), fixed with a test.
- **P9:** the merge with `gh pr merge 73 --merge` once every check was green; the merge commit and `main`'s runs are in the merge note
  (local branch `docs/plan-69-merge-note`), as P9 asks for what is known only after the merge.

## 3. Commits

`git log origin/main..release/plan-69` (subjects shortened to 200 characters; the documents commit that carries this report follows them):

- `759e0d68` docs(v1t): PLAN-68's merge note — both PRs merged after green checks, main's full run of record, the post-merge runs
- `1cd799ab` docs(ops069): PLAN-69's execution prompt — every service on its production database role, under enforced row-level security
- `9102f7b8` chore(ops069): baseline — every tenant-filter bypass and every piece of system work with the agency it runs in, the tables under row-level security, the demo's readiness read-only
- `5aa3626b` feat(ops069): the agency is applied on every database command and cleared when there is none — a command on a tenant table without an agency returns nothing and is counted by table; the
- `2917ecf8` docs(ops069): the trial run under row-level security and its work list — no application with an acceptance seed starts on its role (the seed receipt table is created at run time); the g
- `3c460901` feat(ops069): background work runs inside each known agency — a global registry of agencies per service, one scope per agency, a job's record by agency; no system bypass left in a job, 
- `21ca53c7` feat(ops069): seeds write each agency inside that agency — the national, demo and acceptance seeds run as the application role under row-level security, twice with the same result
- `ad1c2cae` feat(ops069): the careers portal under row-level security — published postings and competitions through one explicit read-only policy, everything about a candidate inside the portal ses
- `eacae87c` fix(ops069): a message without an agency for an agency-bound consumer fails by name, a receipt is recorded under its message's agency and a refused row is no longer taken for a duplicate;
- `8e586470` ci(ops069): every acceptance stack runs the applications on their database roles after the bootstrap — tests read through a role that cannot write, fixtures apply as the migrator, AC-20
- `0531eefa` fix(ops069): review fixes — the careers read only in the public scope and only for what the careers pages show; the data-lifecycle jobs reach inactive agencies; the reference lookup rea
- `1a2511d8` test(ops069): the production-like, lab, cycle, settlement, policy and least-privilege stacks on the database roles; review fixes
- `11e6cbd6` docs(ops069): P6 results — the stacks on image builds 2 and 3, the corrected Testcontainers record
- `46d6cfef` fix(ops069): Microsoft.Bcl.Cryptography 10.0.16 (GHSA-jhxf-6qff-p2jg, published 2026-12-10) through a direct reference in ServiceDefaults; one test file formatted
- `e4fddd62` Merge branch 'feature/plan-69-ops-db-roles-rls' into release/plan-69
- `c9e1370a` docs(ops069): the pull request's description
- `86c21869` fix(ops069): the server phase — the picture tool runs its own step and refuses a reading it did not write; the runtime images take the base OS's security updates (CVE-2026-136270 at the
- `a8ec66ce` fix(ops069): the PR's CI — a migration's own commands are not checked for an agency (the E2E stack migrates at start-up through the interceptor), and the acceptance images read the prod
- `1b214f45` fix(ops069): the acceptance images script does not pull the migrator image it builds (hrm-bootstrap is in the acceptance chain)
- `f96d59b4` test(ops069): AC-INT-37h's negative names the line that now follows hr-contracts-web's HR.Core URL (the file-reference client calls File.Storage directly)

## 4. Decisions applied and deviations

- **The plan file is absent:** the prompt is the specification (P-1).
- **The counts of 2026-12-08:** recounted on `4668ae29` (inventory §A): `PublicCareersPortal` 38, `BackgroundQueueProcessing` 32,
  `SeedInitialization` 31, `OrganizationMaintenance` 2, `TenantProvisioning` 1, `NationalSharedRead` 3. After the plan: only
  `NationalSharedRead`, inside `NationalScopeQueryExtensions` (Ops069SystemBypassArchitectureTests).
- **The inventory wider than the bypass:** every hosted service (72 classes today) is classified in
  `tests/architecture/ops069-hosted-services.json` (20 agency loops, 52 global with reasons), every consumer (115) in one of two lists.
- **«No role holds BYPASSRLS»:** TEN-002C now refuses it on every role but `hrm_backup`, and refuses an application role owning an
  object and an unnamed SECURITY DEFINER function. `hrm_backup` unchanged (PLAN-70).
- **Two meanings of «no agency»:** the declared public scope (`TenantIdFlow.EnterPublicScope`) is used only by /careers' public reads
  (`TenantFilterBypass.ForPublicCareers`) and the national shared reads without a caller agency; anything else is counted and, on the
  test stacks, refused.
- **The trial run after the first change:** done on P1's images (`reports/plan69-baseline.md` §0.4).
- **The demo in two steps:** step 1 done (86c218698944 in the `demo` posture, healthy, the server checks as §14); step 2 not done:
  the readiness is NOT READY for business rows (P-15, D-69-4) — the plan goes on to its merge and the switch waits for the owner.
- **The readiness check stops on business rows:** the demo is NOT READY for the gateway's audit rows of requests without an agency
  (10,095 in `gateway_audit_entries`, 428 in `security_audit_events`, read 2026-12-09): the gateway's audit search reads them back by
  agency, so they cannot be a technical exception; no row is changed (D-69-4).
- **No evidence committed:** nothing under `acceptance-evidence/` is part of this PR.
- **D-P0-2:** HR.Core keeps `Tenants` as its registry (no `KnownTenants` copy there).
- **D-P2-1:** the reconciliation route `GET api/internal/agencies` is called only by the six services whose service account already holds
  `hr-core.lookup`; no new scope or client in the realm. The other services learn agencies by the four other paths.
- **D-P2-2:** the four jobs that already found their agencies in the global `AuditLogs` keep that source, now through
  `TenantScope.RunForTenantsAsync`.
- **D-P5-1:** the C# acceptance classes arrange states by SQL (about 100 statements in 27 classes — the prompt assumed they already went
  through fixtures). They write as the database's migrator, FORCE lifted for the written tables inside the statement's single
  transaction (the fixture runner's rule); their reads, and every reading script, go through `hrm_backup`. Converting them into indexed
  fixtures is listed for QA-H.
- **D-P5-2:** the E2E stack stays the developer stack (`docker-compose.services.yml`: administrator connections, migrations at start, the
  demo seed) with `ThrowOnMissingTenant=true` on every application; moving it to the bootstrap and the roles changes the suite's design
  (QA-H).
- **AC-OPS-39g and AC-34** need a second database (a clone, a restore drill): both now use a throwaway PostgreSQL container of the test,
  filled from `hrm_backup`'s dump, so the stack's administrator is never used.
- **P6, the browser class:** the job's Chromium step installs with `--with-deps` (sudo) on Linux; Chromium was installed already, so
  `AcUx67ReadableInterfaceTests` ran by hand on the same stack between main and isolated, as PLAN-57..68 did on this machine.
- **P6, AC-UX-67b's reader:** the national template page is read by `platform-central` (the national tenant's policy reader), because an
  agency's session does not see the national `PolicyPublications` row (§15); AC-UX-67c still reads the page as agency A.
- **P6, AC-68d:** its exact list of indexed fixtures names AC-OPS-69h's two as well.
- **P6, the harness consumer tests:** they publish with the agency they publish in (`TestAgencyHeader`); the test-only filter that filled
  the default agency after the refusal is removed.
- **P6, image builds:** build 2 was started, cancelled for the review's fixes, started again, cut by the machine's power-off, and
  completed (counted once); build 3 (services only) after the stack fixes. The migrator stays build 2's (nothing it runs changed).
- **P6, P-2 broken and recorded:** two heavy runs beside a stack (§13), one stack start above the load limit, stopped and restarted.
- **AC-OPS-69b:** no agency-B persona has the file module; agency B's document is uploaded by `svc-hr-core` through File.Storage's
  service upload with `X-Tenant-ID` B and downloaded through the service content route.

## 5. The inventory

`reports/plan69-bypass-inventory.md` lists every bypass site and every piece of system work before the plan (sections A–G), and
`reports/plan69-baseline.md` §0.4 the trial run's work list. Closed by:

| Work list item (trial run) | Closed by |
|---|---|
| Acceptance seeds could not start on their role (`SeedPackReceipts` DDL refused, 42501) | P3: the table is created by migrations and hardened by them and by TEN-002C |
| The gateway's audit refused under RLS (no agency in its session) | P2: written per agency; requests without an agency under the platform tenant, `WithoutAgency` |
| Jobs and maintenance reading with no agency | P2: `TenantScope` in every job; the hosted-services guard |
| `/careers` and the candidate portal through `PublicCareersPortal` | P4: the public policy and the session's agency |
| The file-reference outbox never delivered | P4: File.Storage directly |

## 6. The agency on every command

- **Rule:** before every command, the agency of `TenantIdFlow` (or the request's tenant context) is compared with the one last applied to
  the connection and applied again only if it differs (`set_config('app.current_tenant', @t, false)`); with none, it is cleared. Rolled
  back transactions, savepoint rollbacks, opens, closes and resets forget it.
- **The public scope** (no agency, not counted): /careers' public reads; the national shared reads without a caller agency.
- **A platform operator outside an entered agency** (found by AC-05a in P6): his request has no agency by D-68-2; a command it reaches on a
  tenant table is refused by name (`AgencyNotEnteredException`, 404 by `TenantIdMiddleware`) on every stack and not counted.
- **The counter's readings on every stack** (`/metrics` of each service, all answering 200, and the warning line in its log, read at
  the stack's end): no sample and no line on prodlike (journey, main, isolated, s2s42), identity + compensation, cycle, settlement,
  policy, lab main, lab rest, least-privilege and the build-3 rerun; on the v1 stack (build 2) `hr-core-web` counted
  `Employees` 4 — AC-05a's two lookups after the platform admin's exit, on both passes — the defect fixed in build 3, after which the
  rerun stack shows none.

## 7. System work

- **Registry:** `KnownTenants` (global table, no `TenantId`, no row-level security) in the 13 service databases and the gateway's; HR.Core
  uses `Tenants`. Filled by: the national tenant at start-up; the agencies the service's `AuditLogs` name; the first write of an agency
  (`TenantIdStampInterceptor`); `IAgencyOnboarded` (shared consumer); HR.Core's `GET api/internal/agencies` (scope `hr-core.lookup`,
  six services) at start-up and daily.
- **Jobs converted** (bypass removed, leader lock once around the loop): file-reference outbox, inbox retention, outbox metrics, offer
  expiry, intake close and competition lifecycle, reserve expiry, candidate notifications, candidate retention, leave-schedule
  reconciler, workflow outcome reconciliation, hire commencement watch, file scan, file GC, the approval sweeps, pay-profile
  activation, asset approval retry, identity leaver reconciliation. The data-lifecycle jobs (candidate retention, workflow outcome
  reconciliation, file scan and GC, the outboxes, outbox metrics, inbox retention, the gateway's audit readers) also reach inactive
  agencies (`IKnownTenantSource.AllTenantIdsAsync`, `includeInactive`; the review's finding 3); business jobs only active ones.
- **Global jobs** (no tenant table without an agency): the gateway's audit writer (each row in its agency), the registry, the bus
  registration, the leader lock, the object store's bucket, and 47 start-up checks — each with its reason in
  `tests/architecture/ops069-hosted-services.json`.
- **Seeds:** see P3; Ops069SeedsPostgresTests runs 12 services' acceptance seeders and HR.Core's real start-up twice each as an
  application role under TEN-002C with the throw on.
- **Provisioning and maintenance:** HR.Core's provisioning works inside the new agency; org-unit maintenance loops over the agencies;
  the quarantine resolution moves an orphan by delete (in its agency) and insert (in the assigned one), refused when other rows depend
  on it.

## 8. /careers

`careers_public_read`, PERMISSIVE FOR SELECT (no WITH CHECK; INSERT/UPDATE/DELETE keep `tenant_isolation` alone). **Every clause
applies only in the public scope** — `NULLIF(current_setting('app.current_tenant', true), '') IS NULL AND (…)` — so a session inside an
agency never reads another agency's published rows (the review's finding 1); the public scope is entered only by
`PublicCareersController` (a named-site guard):

| Table | Admits |
|---|---|
| RecruitmentCompetitions | `AnnouncedAt IS NOT NULL AND Status <> 'Cancelled' AND PublishingChannel IN ('PublicOnly','Both')` |
| CompetitionLines | the lines of an admitted competition |
| CompetitionResultVersions | `Status = 'Published'` and the competition's current version |
| CompetitionResults | the rows of an admitted version |
| OrgUnits | the units of an admitted line (their name on the competition page) |
| RecruitmentRequisitions | `Status = 'Published'` with a public channel or an admitted line |
| PublicJobPostings | the product's page rule (`PublicCareersController.ShownOnItsPage`): without a requisition, only while published (or when its competition is announced: the page redirects there); with one, published, past its closing date (UTC) or its intake closed, with the requisition admitted (the review's finding 2) |

No cycle (postings → requisitions → lines → competitions; results → versions → competitions; units → lines). The public scope reads
nothing of a candidate: citizen applications, applications, exam candidates, one-time codes, employees and funded positions return
no row (Ops069PublicCareersPolicyTests, AC-OPS-69c). Apply, competition apply, the candidate's session, the one-time code and Track work
inside the agency of the posting, of the session or of the row found agency by agency (`CitizenReferenceLookup`, every agency read
every time); the citizen reference (one national sequence) is numbered inside the national tenant. The public competition page is
built inside the competition's agency after the public lookup (`TenantIdFlow.EnterAgencyOf`); the portal restores a whole frame
(`TenantIdFlow.Capture`). The results of a cancelled competition are no longer public (decided: a cancelled competition is not
published). Residual, recorded: a public-scope query could select a result row's score columns; the one public-scope controller
projects exam number and outcome only; a projection table is a possible hardening.

## 9. Messages

- **Consumers:** 112 bound to an agency (`tests/architecture/ops069-agency-bound-consumers.json`), 3 national/platform
  (`ConsumerTenantBinding.PlatformConsumers`: `AgencyOnboardedKnownTenantConsumer`, `PolicyPublishedCacheInvalidationConsumer`,
  `ReferenceDataChangedConsumer`). An agency-bound message without `X-Tenant-ID` goes to `_error` with `missing-tenant-header`
  (counted, never retried); a platform message without it runs inside the national tenant.
- **Inbox:** receipts read and written under the message's agency, never the empty one; only a unique violation (23505) is a duplicate.
- **Publisher:** one shared bus stamps the agency on publications and sends (saga timeouts included); a job inside the loop publishes
  with each agency (Ops069PublisherGuardTests).
- **File references:** `FileReferenceClient` → `Integration:FileStorageBaseUrl` (File.Storage directly), the service's token
  (audience `api-file-storage`), `X-Tenant-ID` of the outbox row.

## 10. The stacks and CI

- **What each stack runs as:** every application on its `<svc>_app` role after the bootstrap (`hrm-bootstrap`, the `hr-migrate` image:
  databases, roles, migrations as each `<svc>_migrator`, TEN-002C, TEN-048, the careers read, `hrm_backup`). Read at each stack's end
  from `pg_stat_activity`: the fifteen databases' only application users are their `*_app` roles on prod-like, lab and least-privilege;
  Keycloak uses its own `keycloak` role on prod-like and least-privilege, and the lab profile's Keycloak the lab administrator (not an
  application of this plan; recorded). `Database:Rls:ThrowOnMissingTenant=true` on every application of both acceptance stacks.
- **The reader role:** tests and reading scripts read as `hrm_backup` (read-only, BYPASSRLS). As it has no `pg_read_all_stats`,
  `pg_stat_activity` shows it `backend_type` NULL for other roles' sessions: the stack reads filter on `usename` instead (found by
  AC-OPS-39e/69a). No grant added.
- **Writes:** indexed, hashed fixtures through `scripts/acceptance-apply-fixture.ps1` as the database's migrator; the C# classes' SQL
  arrangements (D-P5-1) as the migrator with FORCE lifted for the written tables inside one transaction; a grant or revoke lifts none.
- **The seeded counts** (`acceptance-verify.ps1` on the clean stack): Pass on every prod-like and lab stack — DATA-AUTH 73,
  DATA-DIRECTORY 64, DATA-SEPARATION 86, DATA-EMP 1617, all 51 DATA checks; BASELINE-01/02 at 0 (the gateway's `KnownTenants` registry
  is now kept out of the audit totals).
- **Time to ready and the bootstrap's share** (local, 8 CPUs, 15 GB):

| Stack | Time to ready | Bootstrap | Share |
|---|---|---|---|
| prod-like (journey..s2s42) | 885 s | 111 s | 13 % |
| prod-like identity (integration tests beside it) | 1303 s | 211 s | 16 % |
| prod-like v1 | 1139 s | 152 s | 13 % |
| prod-like cycle | 1115 s | 154 s | 14 % |
| prod-like settlement | 1216 s | 181 s | 15 % |
| prod-like policy | 1139 s | 147 s | 13 % |
| prod-like rerun (build 3) | 892 s | 89 s | 10 % |
| lab main | 1129 s | 157 s | 14 % |
| lab rest | 907 s | 118 s | 13 % |
| least-privilege | 181 s / 210 s | 38 s / 56 s | 21 % / 27 % |

- **The stage limits** (QA-066, looked at again after the PR's first full run, 48526217935 on 1b214f45, every stage run): no change
  needed — each stage well inside both limits (stage step / job, minutes, measured against limit): lab-main 15.7/38, 17.9/63;
  lab-rest 12.4/25, 18.0/50; prodlike 38.6/80, 42.1/105; prodlike-identity 22.6/39, 27.6/64; prodlike-cycle 12.5/27, 15.6/52;
  prodlike-settlement 8.3/20, 10.7/45; prodlike-v1 20.0/30, 22.3/55 (the tightest: 1.5 x 20 = 30); prodlike-policy 7.1/18, 9.5/43;
  leastpriv 5.2/12, 7.5/37; prodlike-final 41.3/77 (mostly waiting for the others), 43.6/102; meta 37.3/70, 42.5/95. The bootstrap
  adds about 1.5-3.5 minutes to each stack start (its share locally: the table above).

## 11. The guards

| Guard | Its negative |
|---|---|
| Ops069SystemBypassArchitectureTests: named sites of `IgnoreTenantFilterForSystem`, `IgnoreQueryFilters`, `IgnoreTenantFilter`, `ForPublicCareers`; the purposes = `NationalSharedRead` | four planted calls reported by file and line |
| Hosted services in exactly one list, the agency loops really looping | a planted job in no list, and one without the loop |
| Every consumer in exactly one list | a planted consumer |
| One shared bus stamps publications and sends | a planted bus of its own |
| No `hrm_ci`/`POSTGRES_USER` in the acceptance project and scripts | two planted uses |
| TEN-002C: no BYPASSRLS but `hrm_backup`, no application role owning an object, no unnamed SECURITY DEFINER | the script refuses with the offenders' names |
| Ops069PolicyInventoryPostgresTests: every tenant table FORCE with both clauses, only named policies, on 15 databases | a planted permissive policy reported by table and name |

## 12. AC-OPS-69a..h

Local, prod-like stack, isolated group: 6/8 on build 2 (69a: the reader role's blind `backend_type`; 69f: the refused message looped —
both fixed), 8/8 on build 3. The PR's last run (48538384317, f96d59b4): 8/8 in the prodlike stage. Evidence of record: the folder `AC-OPS-69` of the PR's last green run and of `main`'s full run (§13).

| AC | Claim | Local (build 3) |
|---|---|---|
| 69a | the applications connect as their `*_app` roles; a non-`*_app` user is refused at start by the posture guard | Pass |
| 69b | a document of each agency is scanned inside its agency and both download | Pass |
| 69c | /careers shows agency A's published posting and saves an application under agency A | Pass |
| 69d | `hr_core_app` with agency A sees A's rows and the national ones; with no agency, none | Pass |
| 69e | the jobs ran over the agencies; the file-reference outbox left nothing pending | Pass |
| 69f | an event with an agency leaves its receipt under it; one without the header goes to `_error` once, `missing-tenant-header` | Pass |
| 69g | the acceptance seed of the three agencies was written as the application roles | Pass |
| 69h | the readiness script refuses a planted row of an unknown agency, naming the table, and is ready again after its removal | Pass |

AC-20's claim (database isolation) is proved on the production-like stack: the applications run as their roles there.

## 13. Results

| Suite | Where | Result |
|---|---|---|
| Unit (whole project) | local, idle, `--blame-crash` | 8074 passed, 0 failed (two earlier runs aborted by a test-host crash under load, not reproduced) |
| Unit | local CI run 2 (fresh clone, c9e1370a) | 8074/8074 |
| Architecture | local CI run 2 | 447/447 |
| Integration, non-container | local, then local CI run 2 | 718 (+4 skipped); 719 (+3 skipped) |
| Integration, Testcontainers | local on 1a2511d8; local CI run 2 | 399 passed, 1 skipped (Ops038's image test), "All tests finished running" |
| Acceptance, local stacks | P6 (§10) | every P-12 stack; build 3 rerun: AC-OPS-69 8/8, AC-OPS-39 8/8, AC-MSG-40 8/8, AC-05 2/2, AC-08 1/1 |
| Local CI steps | fresh clone, run 2 | 93 passed, 1 not run ("Verify Docker builds", by plan) |
| The PR's run | 48538384317 on f96d59b4 (11:44-12:48Z) | 19 jobs green; every stage's classes 442 passed, 0 failed; acceptance-guard PASS (100 classes, 30 trx files); AC-OPS-69 8/8 (prodlike stage, 19 s) |
| `main`'s push run | 48665457507 (d64ae015, 22:44:41-22:45:58Z) | success, cut short (the PR tested the same tree): 2 jobs, 7 skipped |
| `main`'s full run (manual, `gh workflow run ci.yml --ref main`) | 48665817885 (d64ae015, 22:46:40-23:43:58Z) | **failure**: 16 of 19 jobs green, AC-OPS-69 8/8 (prodlike stage, 25 s); prodlike-v1 failed on AC-06's repeat pass, and prodlike-final (AC-V1-65c: the repeated stage must pass twice) and Acceptance with it — see §15 |

Earlier "390 passed" records of the Testcontainers step were wrong: both runs had been aborted by a hang (the looping refused
message, §15); vstest printed a summary above "Test Run Aborted". Corrected in the progress file.

## 14. The server

- **Before:** 83e986664713 (on `origin/main`), 21 containers, disk 30 GB free, `HRM_DB_POSTURE=demo`.
- **The backup:** `/opt/hrm/backups/pre-plan69-20261210T084216Z` (700, files 600): `pg_dumpall.sql` 137,202,396 bytes, 17
  `CREATE DATABASE`, the completion line, `env.backup`, `SHA256SUMS` verified.
- **The readiness numbers** (`scripts/ops069-rls-readiness.ps1 -Target hrm-vps`, 08:45Z, as at P0): NOT READY, 2 problems —
  `gateway_audit_db.gateway_audit_entries` 10,095 rows with an empty agency (78,804 under the national tenant),
  `security_audit_events` 428; 336 tenant tables, 332 policies, every table forced with `tenant_isolation`, no SECURITY DEFINER
  function, no role but the administrator and `hrm_backup` with BYPASSRLS, no technical exception; the demo's one agency is the
  national tenant's id (D-TEN-1). The gateway's audit search reads those rows back by agency, so they are business rows, not a
  technical exception: **step 1 only; the switch waits for the owner (D-69-4).**
- **The GHCR builds:** run 48507074308 on c9e1370a15fb failed at the Trivy gate in all 15 service images (libc6 CVE-2026-136270 in
  Microsoft's `aspnet:10.0` as pulled that morning; fixed by applying the base OS's security updates in both runtime stages); run
  48509515409 on 86c218698944: 17 images Trivy-clean and signed, 14 min 42 s.
- **Step 1** (86c218698944, posture `demo`): the first attempt was cut locally (this machine's disk filled during the pull; the
  server recorded and changed nothing); the second, 09:27:51Z-09:33:15Z, 352 s: pull 9 s, up 272 s, bootstrap 130 s (16 migrations,
  one per database and two in `hr_core_db`, each by its `*_migrator`; TEN-002C verified in every database; TEN-048's national read
  and the careers read applied and verified), keycloak-reconcile 0 changes (51 s), all healthy 39 s after up; smoke 51/0. Downtime:
  the services were recreated within the 272 s of `up` and were all healthy 39 s after it (not measured from outside).
- **Step 2 (the switch) and step 3 (the way back):** not done — readiness NOT READY (P-15). The way back and the rollback are
  documented in `docs/OPS_VPS_SINGLE_HOST.md`: the word back to `demo` first, then `scripts/vps/deploy.ps1 -Rollback`
  (83e986664713 from GHCR; the new tables and `careers_public_read` stay, unused by the older images).
- **The picture:** baseline before the deploy (`refresh-picture.ps1 -Baseline -DeployTag 86c218698944`): running 83e986664713, 40
  values, 481 tables. The tool had been reporting an earlier reading when its step was skipped (no `RUN_ACCEPTANCE`): fixed, it now
  runs its own step and refuses a file this run did not write. The six picture checks, run first after the deploy: 6/6.
- **The server checks** (120, each alone, 09:35Z-11:50Z, then reruns alone; table in `artifacts/plan69/vps/pass1-chain.log`):

| Result | Count | Checks |
|---|---|---|
| Passed | 109 + 5 on rerun | the six picture checks first (right after the deploy, 6/6); every older class; AC_OPS_69 careers and counter; AC-OPS-39f last (423 s) |
| Rerun alone, passed | 5 | AC-PAY-58 screens (Chromium error page from this machine's network); AC-PAY-59, AC-SEP-60, AC-SEP-61 release (RabbitMQ's health flag); AC-SEP-62 (one sync line during the deploy's reconcile) |
| Blocked for data | 4 | AC-IAM-50 step two, AC-UX-67 destructive form, AC-WF-43, AC-WF-44 (no vacant funded position) |
| Blocked by D-69-4 | 2 | AC_OPS_69 roles (posture demo), readiness (NOT READY) |

- **The picture after the checks** (`-Compare before-deploy pass1`): 143 tables moved, 44 outside every declared scope — all the
  deploy's own: the migration history (+1 per database, +2 in `hr_core_db`), the new `KnownTenants` (the national tenant) and
  `SeedPackReceipts` (empty), and `OrgUnitSnapshots` (0 -> 30 in admin, health and training; 30 rewritten in contracts, movements
  and payroll): the start-up org-unit re-sync, whose consumers now run inside the message's agency (all rows under the demo's agency).
- **The smoke** `-RequireIntegrationWiring`: 51 pass, 0 fail. The checks' evidence went to `artifacts/plan69/vps/evidence-pass1/`;
  the committed `acceptance-evidence/` restored.
- **After:** 86c218698944, posture `demo`, 21 containers, every one with a health check healthy.

## 15. Product defects found

- The file-reference outbox was never delivered (gateway refused its token): fixed (P4).
- `AcceptanceAuthSeeder` read roles across tenants (its first start under RLS failed); two HR.Core patches re-inserted fixed ids on a
  second start; `BenefitPlanSeeder` and the planning patch rewrote rows at every start: fixed (P3).
- Track read a candidate's status with no agency; the HR results document let staff read another agency's competition by id: fixed (P4).
- **An agency-bound message without `X-Tenant-ID` looped instead of reaching `_error`** (found by AC-OPS-69f on the prod-like stack;
  P4's own defect): the refusal, raised before any consumer, became a receive fault whose `MassTransit:ReceiveFault` publication the
  broker refuses to every service user (`rabbitmq-users.json` allows `MassTransit:Fault.*`), so the channel closed and the message came
  back every ~30 s. Fixed by notifying the refusal as a consumer fault (`Fault<T>`, allowed; the message reaches `_error` once). No
  broker permission widened. Note for OPS-H: any other receive fault (an undeserializable message) still loops the same way under
  these users — the matrix has no `MassTransit:ReceiveFault`; deciding whether to allow it (a write-only exchange nobody reads) or to
  disable receive-fault publication is the owner's.
- **For the owner — an inherited national policy template shows no publication line to an agency** (AC-UX-67b on the prod-like
  stack): under RLS an agency's session reads a national template, its versions and rules (PLAN-48's national read, D-TEN-2's ten
  tables) but not its `PolicyPublications` row, so the maker, the publisher and the publication date are missing on
  `/ui/hr-core/PolicyTemplates/Details/{id}` for agency users. Not widened here (no permissive policy beyond the named ones). Choices:
  add `PolicyPublications` to D-TEN-2's national read, or show «منشور وطنياً» with the version's dates. AC-UX-67b reads the page as
  the national tenant's own policy reader (`platform-central`); AC-UX-67c still reads it as agency A.
- **Found by the PR's runs (this plan's, fixed):** the E2E stack migrates at start-up through each service's context, which carries
  the interceptor with the throw on; a migration's data step was refused and the whole batch rolled back — migration commands are now
  not checked (a Testcontainers test migrates all 15 contexts that way); the acceptance images script read the prod-like chain without
  its env file and tried to pull the migrator image it builds; AC-INT-37h's negative still named the gateway URL line P4 removed
  (also red on my local stack, missed there: I read that log's tail only).
- **Found by `main`'s full run (not this plan's; PLAN-68's AC-06, 2026-12-07):** AC-06 picks a random seeded law50 employee of BR1
  and excludes only those with a pending or approved transfer; the product's execute gate also refuses an employee with an executed
  transfer or an approved or active secondment or loan, which the acceptance seed (`DemoMovementsSeeder`, unchanged by this plan)
  gives some employees. In the repeat pass the pick fell on such an employee: the transfer was approved, the execute redirected
  with the conflict message, the request stayed Approved (1) and no saga started (`TransferSagaStates` empty for 3 minutes). The
  first pass, and both passes of the PR's green run, passed. The fix belongs to the test: exclude what the gate excludes.
- **Found on the server (not this plan's):** the picture tool reported an earlier reading when its step was skipped (fixed); the GHCR
  build's Trivy gate met an upstream libc CVE in Microsoft's base image (the runtime stages now take the base OS's updates); the
  demo's RabbitMQ health check (above); `Microsoft.Bcl.Cryptography` 10.0.2 (GHSA-jhxf-6qff-p2jg, published during the plan),
  lifted to 10.0.16.
- **IAM-F:** a platform admin outside an entered agency now gets 404 from any agency endpoint (D-68-2 made his agency come only from
  the session); the entering, reading and leaving are as AC-05 proves.
- **PLAN-70 (backup):** see §17.
- **OPS-I / OPS-H:** receive faults other than this plan's still cannot publish `MassTransit:ReceiveFault` under the services' broker
  users (they loop); the RabbitMQ health check.
- **PLAN-83 (the committed evidence):** nothing under `acceptance-evidence/` changed in this PR; after the merge
  `acceptance-baseline-validate.ps1 -Committed` will say the committed summary is older than the code until the next refresh, and
  replacing the committed evidence changes the run a signed card cites.

## 16. Timing

- **Total wall-clock:** 2026-12-09T13:18:10Z (P0) -> 2026-12-10T22:44:37Z (the merge): 33 h 26 min; about 23 h active (the CI
  waits included), the rest the stops below.
- **Phases (UTC):** P0 13:18-13:46; P1 13:46-16:50 (with image build 1 and the trial run); P2 -17:26; P3 -18:28; P4 18:33-19:24;
  P5 -19:40; P6 19:41 (12-09) - 06:02 (12-10); P7 06:03-08:40; P8 08:41-12:00; P9 12:00-12:48 (the PR's last run), 20:31-20:41 (the documents commit), 22:44-23:50 (the merge and `main`'s runs).
- **Stops, each with its cause:** 2026-12-09T21:01:28Z-21:34Z (33 min): the notebook ran on battery and powered off at critical
  charge, killing image build 2, a Testcontainers run and the keep-awake process; the session resumed at the owner's «اكمل». About
  10 min on 2026-12-10 ~09:14Z: this machine's disk filled during the deploy (the CI clone and old images), cutting the first
  deploy attempt. 12:48Z-20:31Z (7 h 43 min): the PR was green and the session waited for the owner's «اكمل»; about 20:41Z-22:44Z
  (2 h 3 min): the session had ended while the documents run was going, and resumed on the owner's «اكمل». No usage limit.
- **Image builds:** 1 (P1): migrator 20 min, services 9 min; 2: started 19:39Z and cancelled for the review's fixes, restarted
  20:41Z and cut by the power-off, completed 21:36-22:29Z (migrator 29 min, services 24 min, one Docker Hub IPv6 retry); 3 (services
  only): 05:02-05:31Z.
- **Stacks (to ready):** see §10 (885-1303 s prod-like and lab, 181-210 s least-privilege). **Acceptance runs (local):** prodlike job
  journey+main 16 min, isolated+s2s42 32 min; identity+compensation 22 min; v1 x2 + AC-08 x2 17 min; cycle 7 min; settlement 5 min;
  policy 2 min; lab main 15 min; lab rest 7 min; least-privilege 6 min; the build-3 rerun 11 min.
- **Host suites:** Testcontainers 29 min (19 min in the clone); unit 10-11 min; the local CI steps in a fresh clone 68 min (twice).
- **The GHCR builds:** 48507074308 (failed at Trivy, ~2 min to fail); 48509515409 14 min 42 s.
- **Server steps:** backup ~2 min; readiness 2 min; picture baseline 3-4 min (three readings); step 1: 352 s (attempt 2); server
  checks pass 1 2 h 15 min + reruns 3 min; picture after 5 min; smoke 2 min. Downtime: the services' recreate inside step 1's `up`.
- **Waiting for CI:** the PR had four ci runs (48507007024 cancelled by a new head; 48509526722, 48519700375 and 48526217935 each
  found a defect of this plan, fixed; 48538384317 green); the first three ran beside the server checks, the last was pure waiting,
  about 50 minutes (12:00-12:48Z). **Actions minutes** on `release/plan-69` (every workflow, 108 jobs): 1,079 job-minutes.
- **`scripts/plan-timing.ps1 -From 25 -To 69`** after the merge: `PLAN-69  19  2026-12-09 16:18  2026-12-09 16:23  2026-12-10 10:29
  True  18:06` (local time, +03:00). The script takes only "Merge branch '…plan-NN'" subjects as a plan's merge, so its End is the
  feature -> release merge (`e4fddd62`, 07:29Z), not PR #73's merge (`d64ae015`, 22:44:37Z, "Merge pull request #73 from
  …/release/plan-69"); the true span is the 33 h 26 min above.

## 17. A readiness note for PLAN-70

- **The roles:** each database has `<svc>_app` (the application; no BYPASSRLS, owns nothing) and `<svc>_migrator` (owns the tables;
  migrations, fixtures, the bootstrap's hardening), from `deploy/bootstrap/postgres-roles.conf`. TEN-002C refuses BYPASSRLS on any
  role but `hrm_backup`, an application role owning an object, and an unnamed SECURITY DEFINER function.
- **The policies:** every tenant table ENABLE + FORCE with `tenant_isolation` (USING and WITH CHECK on `app.current_tenant`); the two
  named permissive reads: `national_shared_read` (D-TEN-2's ten tables of `hr_core_db`) and `careers_public_read` (seven tables of
  `hr_core_db`, public scope only). A restore must bring them back exactly: the bootstrap re-applies and verifies them at every deploy.
- **`hrm_backup` as it is:** `pg_read_all_data` and BYPASSRLS, so `pg_dump` reads every agency's rows; it cannot write. It has no
  `pg_read_all_stats`: `pg_stat_activity` hides other roles' `backend_type` from it (the tests filter on `usename`).
- **The posture and its way back:** `HRM_DB_POSTURE=demo` (the administrator's connections, the demo today) or `least-privilege`
  (the `*_app` roles); a restore drill should run in `least-privilege` to prove the application reads the restored rows through the
  policies, and the readiness script is the check before and after a restore (empty or unknown agencies, unforced tables, roles).
