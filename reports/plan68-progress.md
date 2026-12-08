Started (UTC): 2026-12-08T07:52:55Z

# PLAN-68 progress

Main folder: /home/omar/HRManagement (branch main, 04e6a4c3, clean).
Keep-awake: systemd-inhibit PID 3193126 (artifacts/plan68/keepawake.pid); stop it by that PID.

## P0 - preconditions (2026-12-08T07:54:17Z)

1. Other sessions: PID 30428 is an idle Claude Code session in this folder (CPU time unchanged, no children); FIX-WF46J worktree (.claude/worktrees/ecstatic-goodall-0ed39e) and /home/omar/HRManagement-ghcr have no running session. PASS.
2. origin/main = 04e6a4c3 holds the merges of PR #69 (add3eba1) and PR #70 (04e6a4c3). PASS.
3. The plan file docs/acceptance-plans/PLAN-68-wave1-tail-main-evidence-obligations.md: NOT FOUND - not on origin/main, not on any local or remote branch (all refs searched), not in any open PR (#68, #40, #42, Dependabot only), not uncommitted, not anywhere on disk; WAVE2A_REVIEW.md is absent too; the roadmap on main only says wave 2A starts at PLAN-68, and the register has no D-68 rows. FAIL.
4. Working tree clean (only this progress file). PASS.
5. ssh -o BatchMode=yes hrm-vps whoami -> hrm; the ED25519 host fingerprint matches the expected one. PASS.
6. gh: omardefdev, scopes repo, workflow (plus gist, read:org). PASS.

## Resume / owner decision

Resumed (UTC): 2026-12-08T07:56:21Z - the owner answered the block with «افعل المناسب».
Decision P0-1 (agent, under that answer): the wave-2A package is absent; this prompt carries the plan's defaults (D-68-1..6),
scenarios (AC-V1T-68a..h), phases and rules, so it serves as the specification. Recorded as a deviation: the plan file is not
committed by this plan (it does not exist here), and "the plan's 4 corrected" has no file to correct - the corrected counts go
into the two owner files and the final report instead. P-1 case: "absent" (neither on a branch nor uncommitted).

## P0 progress

- Branch feature/plan-68-wave1-tail from origin/main 04e6a4c3 (upstream unset). Merge note cherry-picked (862e31de);
  docs/plan-65-merge-note deleted after checking equal content. Prompt committed (3c446867), taken verbatim from the
  session transcript. Gitleaks over 775 commits: clean.
- Horizon (scripts/qa/dated-obligations-check.ps1 -AsOfDate): 2026-12-08/12-21 pass (WARN coverage floor); 2026-12-22 FAIL
  (coverage floor only); 2027-01-20 FAIL coverage only (+WARN 123 due 01-28, 10 due 01-31); 2027-01-21 FAIL +122 items of
  01-28 (10 CI exclusions, 4 SQL writes, 103 CodeQL, 5 governance); 2027-01-24 FAIL +10 items of 01-31 (7 STR-002
  exceptions, the watch, ObjectStorage category, DemoPayrollPreparation). Before 2027-07-01 also: MIG001 (2027-06-30) and
  SUP004-VENDOR-EOL one item (2027-06-30) - the prompt named only MIG001.
- Coverage: Payroll.Application 90.6% (2131/2353) in main's full run 47877645784 (CI job 146883061661) and PR #70's run
  47919454105 (job 146978585029): restore to 75 from measurement.
- Run 47877645784 is event workflow_dispatch on main (add3eba1), attempt 2, every stage + meta: a manual run without inputs
  runs everything (dedupe only skips push; reuse never for dispatch/schedule).
- Nightly reds: 47807852623 (12-07) = Int037PublishOutputTests hang (dotnet publish > 5m blame) -> meta's AC-QA-34/35 follow;
  prodlike Ac61c leftover "fa9174e8 is Draft after the cancellation" (boundary record, submitted 2 s before cleanup).
  47636563212 (12-06) and 47255624971 (12-04) = AC-WF-46j flake (FIX-WF46J's PR #68, not touched).
- Stage durations (runs since 2026-11-29): artifacts/plan68/baseline/stage-durations.txt; settlement stage max 13.0 m,
  download max 15.7 m (the 47877645784/1 cancel: download 15.7 + load 1.9 + stage cut at 25).
- pol049-validate: 28 failures, one cause: PLAN-67's NameAr between Domain and Status (governed regex) and as 2nd argument
  of OutOfScope(...) (out-of-scope regex).
- Gitleaks without PLAN-65's 3 entries on committed evidence (scratch git repo): 17 findings, five field names (the key-position id as a JSON field and inside a
  string element, the Keycloak user id, the leave code fields); values GUID or ACC-T48-*. With today's config: 0.
- Demo (read-only, 08:1x UTC): tag 59015cd07ac0; gateway_audit_entries 80157 rows, 0 with /api/files/links/; table
  relrowsecurity=t relforcerowsecurity=t (also security_audit_events); 37 GB free. Realm hrmanagement: 24 human users all
  with tenant_id 00000000-0000-4000-8000-000000000001, 15 service accounts without (by design), no platform admin user.
  Note: the admin API hides tenant_id (not in the user profile) - read from keycloak_db.

- Inventories (two read-only subagents, 07:59-08:13 UTC, about 13 min each, in parallel; a third, server checks, 08:16-08:28):
  header senders, path sinks, server checks that write. Summaries in reports/plan68-baseline.md.
- Key findings that shape P2/P3: services learn a platform admin's tenant from the gateway's header (TenantContext);
  HttpFileReferenceClient calls File.Storage THROUGH the gateway with a service token the gateway's bearer does not accept
  (audience) - the live counter decides; Serilog minimum is Information everywhere (Logging:LogLevel ignored), so hosting
  "Request starting" and YARP "Proxying to" lines carry the token; OTel spans carry url.path; gateway_audit_entries.Path is in
  the audit hash chain (a scrub must re-seal); security_audit_events.Resource holds 403 paths of /files.
- Baseline durations: horizon runs 13 s; CI-log reads and stage measurements about 10 min.

Finished (UTC) P0: 2026-12-08T08:26:22Z

## P1 - dated obligations closed by work

- Coverage floor: Payroll.Application 73 -> 75, temporaryFloors entry Restored with measured 90.6 (run 47877645784,
  2026-12-07); ADR-QA-002 note; reviewBy unchanged. No test added (the measurement is above 75).
- SQL guard (AcceptanceScriptSqlWriteTests): a write into a temp table the same SQL text created earlier (same here-string, or
  same line outside one; unqualified or pg_temp; PostgreSQL identifier folding) is not a system write; Open entries only
  match; Closed entries need closedOn/closedReason. Planted file testdata/qa/false-evidence/acceptance-planted-sql-insert.ps1.txt
  (INSERT outside fixtures, temp table of another script, schema-qualified permanent table, write before create) -> 4 named.
- Fixtures: tests/acceptance/fixtures/AC-08-pre-migration-orphan.sql, AC-19-read-model-drift.sql (psql variables, RLS-proof:
  set_config app.current_tenant in the transaction), index.json (sha256 of LF text, variables, appliedBy), README.md.
  Runner scripts/acceptance-apply-fixture.ps1 (refuses unlisted fixture, other hash, other variables; role passed by the
  caller = POSTGRES_USER on prod-like, which is the migrating role there; writes fixture-<name>.json in the AC's folder).
  AC-08/AC-19 scripts call it; their tests assert name + sha against the index (AcceptanceFixtureEvidence).
  Allowlist: the 4 entries Closed 2026-12-08 with reasons (reviewBy unchanged).
- Owner files: docs/str-legal/STR002-EXPIRY-2027-01-31.md, docs/qa/DATED-OBLIGATIONS-HORIZON-2027.md (Arabic).
  Deviation: the plan's 4 cannot be corrected (no plan file); the counts are in these files and the final report.
- Horizon after P1: 2026-12-22 PASS, 2026-12-30 PASS (118 warnings), 2027-01-20 PASS (128 warnings), 2027-01-22 FAIL 118
  (none SQL/coverage), 2027-01-24 FAIL 128.
- Tests: unit filter AcceptanceScriptSqlWrite|DatedObligations 22/22 (after one fix: the runner prints a refusal as one
  plain line and exits 1; callers check $LASTEXITCODE). Build -warnaserror 0/0 (2 min 18 s). Format clean.

Finished (UTC) P1: 2026-12-08T08:33:02Z

## P2 - the tenant header

- One resolver: TenantResolution.Resolve (ServiceDefaults) under TenantResolution:AcceptHeaderFrom (ServiceAccountsOnly |
  Services; missing = ServiceAccountsOnly, an unknown value stops the host naming the key). TenantIdMiddleware uses it,
  counts tenant_header_resolution_total{caller} (meter HRManagement.Tenancy, added to the OTel meter list), and marks an
  ignored client header (OrgScopeDenialContext.MarkClientTenantHeaderIgnored; AuditReason = org-scope denial first, then
  client-tenant-header-ignored; no value kept). TenantContext.ResolveImpersonatedTenantId reads TenantIdFlow, never the header.
  Caller kinds: platform-admin, service-account (ServiceCallerPrincipal: azp decides), user, anonymous.
- Settings: gateway appsettings.json ServiceAccountsOnly; all 14 service appsettings.json Services; docker-compose.acceptance.yml
  gateway env TenantResolution__AcceptHeaderFrom: ${HRM_GATEWAY_TENANT_HEADER_FROM:-ServiceAccountsOnly} and
  OpenTelemetry__Enabled "true" (the gateway's /metrics for the counter; private addresses only, as in Production).
- Guard: ProductionConfigurationGuard refuses, in Production and for the host that signs the gateway proof, any value but
  ServiceAccountsOnly (naming the key, never echoing the value).
- Provisioning: no Keycloak user for a login with an empty tenant (WithoutTenantMessage). Identity drift report gains
  RealmUsersWithoutTenant (service accounts counted, platform admins listed apart, others listed), read page by page via two
  new admin calls (users?briefRepresentation=false, roles/<role>/users); sep062-identity-drift-report.ps1 prints it (self-test).
- Tests: TenantIdMiddlewareResolutionTests (16 rows + setting + middleware counter + TenantContext), ProductionConfiguration
  GuardTenantHeaderTests, TenantIdMiddlewareSettingsTests, Plan68IdentityTenantTests, GatewayAuditMiddlewareTests (+1).
  Unit filter (tenant, guard, audit, Sep062, S2s042, Ops036/038, OrgScope, ForwardTenant): 496/496. Integration (Fs030,
  Hcm027, FileReferenceTenantPipeline, CrossTenantApiPenetration, Ux067PortalRouting): 21/21. Build 0/0. Format clean.
- Open question for the live inventory: HttpFileReferenceClient (service token through the gateway) - counted as anonymous or
  service-account? Look at the counter and the outbox delivery on the first stack.

Finished (UTC) P2: 2026-12-08T08:52:36Z

## P3 - the link token

- PathSegmentRedactor (ServiceDefaults; GatewayAudit:RedactedPathSegments, default ["/api/files/links/"]; any case, %2F as a
  slash, anywhere in a text; ForLog also drops CR/LF). GatewayAuditPathRedactor (gateway Middleware) wraps it; registered
  in the gateway; gateway appsettings.json carries the default list.
- Sinks fixed: the audit row Path, its security events' Resource, the "GatewayAudit" and "queue full" log lines, the
  "Gateway routed" line, GatewayRequestMetricsStore (recent errors, redacted itself too); every host's Serilog events
  (RedactedPathLogEnricher, last enricher: Path, RequestPath, targetUrl... and so the console, file and Seq); OTel
  PiiScrubActivityProcessor (url.path, url.full, url.original, http.target, http.url); Caddy access log (format filter,
  wrap json, request>uri regexp) - adapted and proved with caddy:2.8.4 (5 URIs: 3 redacted, 2 kept).
- Defect found and fixed: AuditHashChain hashed OccurredAtUtc at 100 ns while timestamptz keeps microseconds, so no row read
  back could verify; Seal now truncates to microseconds (ToMicroseconds) and ComputeEventHash uses it. Old rows keep their
  hashes (unchanged status).
- Migration 20261208130000_PLAN68_RedactLinkTokensInAuditPaths (gateway_audit_db, Npgsql only): scrubs Path and
  security_audit_events.Resource, re-seals each chain from its first changed sealed row (SQL payload = C# payload), lifts
  FORCE per statement and puts it back, NOTICE with counts, one-way. Integration test as a NOSUPERUSER owner under FORCE
  (GatewayAuditPathScrubMigrationPostgreSqlTests): pass; second run changes nothing.
- Route table (ArchitectureTests GatewayAuditPathRedactionRouteTests): only file-storage api/files/links/{token} is under
  the prefix; 4 named exceptions (lookup {code}, DSAR by-hash, pay-grade {gradeCode}, gateway ErrorStatus {code:int}).
- CodeQL: GatewayAuditMiddleware's and Program.cs's logged values now pass ForLog (no CR/LF); if CQ-log-forging-001/002
  then match no finding, mark them Fixed after the PR's CodeQL run (stale = warning only).
- Tests: unit 71/71, architecture 3/3, integration (Testcontainers) 3/3; lint-compose PASS; build 0/0; format clean.

Finished (UTC) P3: 2026-12-08T09:03:47Z

## Status

P3 committed. P4 in progress. No server change.

## Next step

P4: summary fields ciRef/ciInputs (summarize script, EvidenceRecorder, ci.yml env), acceptance-baseline-validate -Committed rule
(dispatch/schedule on main, fullness online by jobs / offline by fields), committed-evidence-check.sh, tests; settlement and
stage limits (step timeout + job), one gitleaks rule, pol049 patterns + -CatalogPath + CI step, AC-06 ownership text,
Int037 publish hang fix, Ac61c leftover cause; actionlint.
