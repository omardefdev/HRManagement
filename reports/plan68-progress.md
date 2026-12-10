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

## P4 - the evidence rule and CI upkeep

- Summary/metadata fields: summarize writes ciRef (GITHUB_REF) and ciInputs {classes, simulate_missing} (empty locally and on
  other events; the stage step and the Acceptance job's assemble step already receive both inputs as env); EvidenceRecorder
  writes ciRef and ciInputs (AcceptanceRunContext.CiRef/CiInputs). No ci.yml change needed for the inputs.
- Validator -Committed: pull_request/push as before; workflow_dispatch/schedule only as a full green run on main. Offline:
  summary ciRef refs/heads/main and empty ciInputs, and every folder of the run that states ciRef/ciInputs agrees. Online
  (token): repository, conclusion success, summary event == run event, head_branch main, commit in main's history (GitHub
  compare), every stageJobs[] job "Acceptance stage (<name>)" success in the last attempt, and no "Narrowed run" annotation on
  the Acceptance job (a narrowed run on main can be green with every job green - the annotation is how the merge says it).
  -RunRecord (tests only) stands for GitHub's answers. Refusals named: "a narrowed manual run", "a manual run on <ref>, not on
  main", "stage job <name> did not succeed (<conclusion>)", "concluded '<x>'", "is not in main's history".
  committed-evidence-check.sh: comment only (the rule is the validator's).
- Tests: AcceptanceEvidenceSummaryTests +10 (36/36): dispatch and schedule on main offline+online (rerun attempt 2), classes,
  simulate_missing, other branch, red run, summary says main for a run that was not / off main / other event, skipped stage
  job, narrowed annotation, contradicting folder, pull_request unchanged. Fixture Summarize now pins GITHUB_EVENT_NAME,
  GITHUB_REF and the inputs (the runner's own never leak: needed so nightly/manual meta runs stay green).
- Stage limits (ci.yml): step "Run the stage" timeout-minutes = matrix.stage_timeout = ceil(1.5 x max measured stage);
  job = max(old, stage + 25). settlement 20/45 (was 25), lab-main 38/63, lab-rest 25/50, prodlike 74/99, identity 39/64,
  cycle 27/52, v1 30/55, final 77/102, policy 18/43, leastpriv 12/37, meta 70/95. Qa066WorkflowTests reads the new layout
  and holds job - stage >= 25.
- Gitleaks: PLAN-65's three entries replaced by one (path ^acceptance-evidence/, whole line, fields keycloakUserId|KeyPosition|
  KeyPositionId|leaveKey|key, value GUID or ACC- code; plus the "KeyPositionId=<GUID>" string element). Committed evidence: 0.
  Finding: gitleaks 8.28 --no-git skips a path-allowlisted file wholesale even with condition AND (measured with an impossible
  pattern); git mode honours AND (planted value and non-GUID fire, GUID allowed). No gate uses --no-git (gitleaks.sh and
  plan035-prepush scan git history). Deviation: AC-V1T-68g's negative scans a scratch git repo, not --no-git.
- pol049-validate: both patterns follow NameAr (governed: NameAr between Domain and Status; OutOfScope: name as 2nd arg) ->
  PASS (5/15). -CatalogPath/-DomainsPath/-RegistryPath/-RepoRoot for the planted negative. New CI step "POL-049 policy domain
  registry validate" (-SkipTests) after Doc truth, in steps.json and ci.yml. Pol049ValidateScriptTests (green + planted domain
  fails naming Planted.Domain).
- AC-06 ownership text: a seeded law-50 employee of BR1.
- Nightly causes: Int037PublishOutputTests - publish with --disable-build-servers -nodeReuse:false, no shared compilation or
  Razor server, MSBUILDDISABLENODEREUSE=1, DOTNET_CLI_USE_MSBUILD_SERVER=0, waits bounded under the blame limit (local 84 s +
  36 s, no server left). AC-SEP-61c leftover: cause by reading (artifact has no service logs): the engine's withdrawal event
  can reach the record while the cancel withdraws it -> Draft + concurrency conflict answered "retry"; the clean-up
  (AcSep60Journey.CancelLeftoversAsync, shared) now retries up to 3 times on the status it reads. Not proven by a repro.
  AC-WF-46j flake: FIX-WF46J's PR #68 (not touched).
- actionlint: no findings. Unit 401/401, acceptance (scope+summary) 54/54. Build 0/0. Format clean.

Finished (UTC) P4: 2026-12-08T09:27:50Z

## P5 - the server checks and AC-V1T-68

- Every writing server check declares its writes: `[VpsWrites(kind, scope, tables)]` on 53 checks; the architecture test
  `VpsCheckWriteDeclarationArchitectureTests` names an undeclared write (planted sample under testdata/qa/false-evidence).
- One picture tool: `scripts/vps/refresh-picture.ps1` (read, or `-Compare a,b`) and `VpsPicture.Value`; no hand-filled value left.
- The realm check runs kcadm in a sibling container on the Keycloak container's network (never inside it).
- The six failing checks fixed (OPS-38 start date and LVA-B gate, POL-47 file-free proof, POL-49 draft scope, UX-67 own drafts
  first and bounded browser, IAM-53 bounded probes, SEP-61 cancel retried).
- AC-V1T-68a..h written (a, d-h offline, b and c on the stack); a, d, e, f, g, h green offline 6/6 (84 s). b reads the gateway's
  counter by caller and the audit reason; c compares the token's parts by SHA-256 inside PostgreSQL, so the token never leaves
  the test and the evidence keeps counts only.
- AC-V1T-68f's planting moved out of the test method: the architecture scan counts braces and a `'}'` literal hid its asserts.
- Unit filters (VpsCheckWriteDeclaration, AcceptanceScriptSqlWrite, AcceptanceSkipPattern, ScriptInvocation, CiStepsParity,
  Qa066, AcceptanceCiScope, AcceptanceEvidence, Pol049): green after the two fixes above.
- Stand-still (P6 started early): the bootstrap built hr-gateway from MCR in 1084 s (slow download, ~0.25 MB/s), but
  `docker tag mcr.microsoft.com/dotnet/sdk:10.0.400` failed (BuildKit keeps the SDK out of the image store), so the first
  service build failed at 10:15Z for want of hrm-local-dotnet-sdk. Fix: `docker pull` of the SDK into the store, then tag,
  then resume the helper (it skips the bootstrap when both local tags exist).
- The SDK pull took 6 s (its layers were on disk); tagged hrm-local-dotnet-sdk:10.0.400 at 10:21Z.
- Solution build with -warnaserror: 0 errors, 0 warnings (2 min 37 s).
- The owner's dev container hrm-keycloak restarts in a loop (2017 restarts, no JDBC connection); not touched, for the report.

Finished (UTC) P5: 2026-12-08T10:23:02Z

## P6 - the local stack and the independent review

- Service images: 16 built from a5fd3f6f in 27 min (10:25-10:52Z; first 217 s, then 68-108 s each with the restore cached).
- Independent review (one fresh subagent, read-only, ran beside the builds; 18 min): 12 findings. Each was checked against the
  code before any change; the high one by reading (the `docker exec -i {kc}` lines are plain). Triage and fixes:
  1. High, confirmed: AC-OPS-39's kcadm and its `printenv KC_DB_PASSWORD`, the realm check's two `printenv`, and the demo tool ran
     inside the demo's Keycloak container. Fixed: `VpsKeycloakAdmin` (kcadm in a sibling container, environment by docker inspect);
     a new architecture test names any `docker exec` into Keycloak in a server check or demo tool.
  2. Medium, confirmed in the docs and the script header: the picture was to be taken after the deploy (a self-comparison). Fixed:
     `refresh-picture.ps1 -Baseline -DeployTag` before the deploy writes the values (the *_VPS_TAG ones are the tag about to be
     deployed); later readings are for -Compare only. The checks' code was already right.
  3. Medium, confirmed: UX-67's leftover clean-up matched hradmin's unedited drafts. Fixed: only ids, from a ledger on this machine
     and the four known leftovers (read on the demo, their templates in the check's own order).
  4. Medium: the SEP-60 clean-up retry. Kept (a clean-up, its retries visible as cleanup-cancel-N steps in the evidence); the race
     is recorded for the owner as an unconfirmed product finding (nightly 47807852623, "Draft after the cancellation").
  5. Medium, confirmed: the temp-table rule read comments and literals. Fixed: comments and complete literals stripped before the
     create is looked for; a dropped table or any search_path change refuses; six new cases.
  6. Low-medium, confirmed on a throwaway Caddy 2.8.4: without a global filter the error log carried the token once. Fixed: `log
     default` with the same filter; the prefix matched with any character percent-encoded (C# redactor too, and a Uri-typed log
     property); proof: 4 downloads (plain, upper case + link%73, %2F, %61pi) -> 8 redactions, 0 tokens, in both logs.
  7. Low, confirmed: a cookie session has no azp, so a name could make a service account. Fixed: the resolver's caller kind needs
     azp/client_id of a known service client. The drift report now counts service accounts by serviceAccountClientLink, reads the
     realm's user profile, and lists no one when tenant_id is hidden from the admin API (the demo realm's case) or unprovable.
  8. Low, confirmed: keycloak_db wholly "system" in the comparison; a write split across lines; kcadm write verbs. Fixed all three.
  9. Low: the scrub's pattern took %2F at the last slash only (fixed, every slash); the re-seal and the WORM exports documented
     (the exports keep the pre-scrub hashes; tokens there expired five minutes after issue).
  10. Low, confirmed: unreadable annotations and a committed summary with no event passed. Both refused now, with tests.
  11. Low: AC-OPS-38 blocked from about 2026-12-21 (the period reaches 2027, no balances: LVA-B, PLAN-71) - as P-9 says; reported.
  12. Low: three tests wrote evidence files without the recorder's redaction; now every such write goes through
      `EvidenceRecorder.WriteText` (seven call sites). The committed AC-29 evidence still holds expired tokens; it is replaced by
      main's run in the evidence PR, which adds a guard against an unredacted link in committed evidence (P9).
- Because the fixes touch ServiceDefaults, every service image is rebuilt before the stack.
- Stand-still: the owner stopped the solution build of the review fixes (about 11:2xZ); resumed on «اكمل» about 14:45Z.
  The rebuilt build: 0 errors, 0 warnings (2 min 53 s); the unit filters 621/621; the validator tests and AC-V1T-68 offline 44/44;
  lint-compose green. Review fixes committed as 32a5b766; images rebuilt from it from 14:57Z.
- Images rebuilt from 32a5b766: 16 in 21.9 min (14:57-15:18:50Z; hr-core-web 168 s, the others 53-106 s). The disk fell to
  12 GB during it: this session's superseded images (label hrm-acceptance, made before 14:57Z) were removed by id as they were
  replaced, and this morning's own build-cache entries (09:57-10:55Z) pruned by id: back to 15-17 GB.
- Stand-still: the migrator build hit my 1500 s limit in its EF-bundle step (exit 124; PLAN-64's took 1225 s for that step alone);
  restarted at about 15:45Z with a one-hour limit.
- Migrator: built in 1203 s (the bundle step was cached from the first try). Disk then 5.6 GB free (the migrator image is 5.1 GB,
  the build cache 13.75 GB): this session's own build-cache entries since 14:57Z pruned by id -> 10 GB.
- The prod-like stack on Services (HRM_GATEWAY_TENANT_HEADER_FROM=Services): ready in 909 s (16:04-16:19Z); the scrub migration
  applied; 21 audit rows, 0 with a raw link.
- The inventory on Services: journey 1/1 (41 s); AC-01..05, AC-13, AC-30, AcTen48NationalScope 8/9 (AC-05 red, below); s2s42 with
  its overlay 9/10 (Ac42i: no kubectl on this machine, local-only, recorded). The gateway's counter by caller: anonymous 15 -> 24
  (rising with retries), platform-admin 1, user 0, service-account 0. Who:
  - anonymous: the file-reference outbox (HttpFileReferenceClient) posting /api/files/{id}/references through the gateway with a
    service token the gateway refuses (IDX10214 audience) -> anonymous -> an OIDC challenge on an API path -> PAR redirect_uri
    error -> 500; hr_core_db.FileReferenceOutbox keeps a Pending row (LastError 500). Pre-existing (the gateway's audience and
    the client are unchanged); the same under both settings. A product finding for the owner.
  - platform-admin: AC-05's negative probe (a forged header with no session). Services takes a platform admin's header (a service
    must: the gateway forwards the session tenant that way); main's middleware never did, at the gateway or in a service. So on
    Services AC-05 is red (200), on ServiceAccountsOnly green. The gateway never runs Services (the Production guard refuses it).
  - user: none. No human depends on the header at the gateway: the switch breaks nothing.
- The switch: the gateway recreated on ServiceAccountsOnly. s2s42 9/10 (Ac42i, as above); overlay removed; journey 1/1; AC-01..05,
  AC-13, AC-30, AcTen48NationalScope, AC-V1T-68, AC-29: 17/18 - AC-V1T-68b's anonymous probe followed the gateway's redirect to the
  sign-in page (200); fixed to read the first answer (302 to the identity provider's sign-in, or 401; no item) -> AC-V1T-68 8/8.
  The counter after: no sample at all (no tenant taken from a header at the gateway).
- AC-08 and AC-19 through their fixtures, twice, each in its own process: 4/4 Pass, each with its fixture record (name, sha256).
- Scrub counts after the runs: 613 audit rows, 4 link rows, 0 unredacted; security events with a raw link: 0. (Before: the fresh
  stack, 0 of 21. Old rows with tokens: the integration test, as P-11 allows.)
- P-17's validators: all green but pay059-validate, red because P4 put stage_timeout between stages and timeout in ci.yml's matrix;
  the keys reordered (timeout after stages again; Qa066's pattern follows) -> pay059 green; actionlint no findings; Qa066,
  CiStepsParity and AcceptanceCiScope 139/139; lint-compose green.
- acceptance-verify: Pass on the fresh stack (acceptance-up, operational). After the runs, the seeded counts differ (expected) and
  three integrity checks fail; TENANT-01/02 are 4 hr_core_db.AuditLogs rows with an empty tenant, written by the journey's
  DeclareCoi and CreateCriteriaVersion (EntityAuditLog is global, never stamped, and those two writers set no tenant; unchanged since
  October): pre-existing, both settings, for the owner. REF-01: workflow and card rows of employees the runs made and the checks
  do not seed.
- The prod-like stack down -v (16:47Z); the committed acceptance-evidence/ untouched (git status clean).
- AcTen48LeastPrivilegeTests and AcOps38FirstBootTests on their own least-privilege stack, through scripts/ci/acceptance-job.ps1:
  on Services 9/9 (587 s), on ServiceAccountsOnly 9/9 (553 s).
- The Testcontainers step on the host, CI's filter: 370 passed, 1 skipped (Ops038's image test needs HRM_MIGRATE_IMAGE, as in CI),
  17 min 14 s; the scrub migration's test among them.
- Product findings for the owner (none hidden, none fixed here; each pre-existing and the same under both settings): the
  file-reference outbox through the gateway (500, a Pending row); two hr-core audit writers with no tenant; the SEP-60 cancel race
  (unconfirmed, nightly 47807852623); and an anonymous API call is sent to the sign-in page (302) rather than refused (401).

Finished (UTC) P6: 2026-12-08T17:34:54Z

## P7 - main, the local gates, the release branch, the PR

- origin/main has not moved (04e6a4c3): nothing to merge.
- The Testcontainers step: P6's run stands (nothing it builds or tests changed since: only acceptance-test code, ci.yml's key order
  and the progress file).
- Release build -warnaserror: 0 errors, 0 warnings (434 s).
- The local CI steps in a fresh clone of 3f89e7d6 (/home/omar/plan68-ci-clone, run-steps.sh --all --continue-on-error, compiler
  servers and node reuse off, build-server shutdown first): 92 passed, 1 failed, 1 not run, 62.9 min. Unit 8007/8007, architecture
  447/447, integration 718 (+4 skipped), Testcontainers 371 (370 + Ops038's image test skipped, as in CI).
  - Failed, local-only: "Generate coverage report" (exit 150): the reportgenerator tool started under /usr/lib/dotnet, which has the
    .NET 9 runtime only. Rerun alone with DOTNET_ROOT=/home/omar/.dotnet: green (12 s).
  - Not run: "Verify Docker builds" (--skip): every image was built from this tree in P6 and the migrator too; CI runs it.
- 2026-12-08T18:47:10Z: release/plan-68 from main, the feature branch merged --no-ff, reports/plan68-pr.md, then plan035-prepush.

- 19:54:39Z: pushed once (83e98666, after the local CI steps on that very commit: 93 passed, Verify Docker builds not run, 63 min;
  the pre-push check: gitleaks, actionlint, cilocal, forbidden, nonprod, signatures PASS). PR #71, bound in the app, Auto-fix on.
  (The first local run was on 3f89e7d6; the pre-push asks for HEAD, and two report commits came after it, so it ran again on HEAD.)

## P8 - the demo server (started 2026-12-08T19:55Z)

Server changes, each with its undo, as made:
- 19:55:36Z backup /opt/hrm/backups/pre-plan68-20261208T195536Z (700; files 600): pg_dumpall.sql 124,917,727 bytes, 17 CREATE
  DATABASE, the dump's completion line, env.backup (from /opt/hrm/shared/.env), SHA256SUMS verified. Undo: delete the folder.
- 19:56:45Z GHCR build of release/plan-68, run 48148000215: 17 jobs green (images Trivy-clean and signed), 14 min 12 s.
Read-only, before the deploy: running 59015cd07ac0 (on origin/main); server disk 36 GB free; the realm's users without tenant_id:
the 15 service accounts only (no human); gateway_audit_db 80,159 rows, 0 with a link path, 0 security events with one.
- The baseline picture (refresh-picture.ps1 -Baseline -DeployTag 83e986664713): 40 values, 481 tables, in 415 s. Two tries failed
  first: the picture step's sign-in was refused because the script did not pass VPS_TARGET_IP (the client then dials 127.0.0.1);
  fixed (34fd0d04, on the release branch, pushed with the server phase's other fixes).
- 20:21:19Z-20:32:12Z deploy of 83e986664713 (scripts/vps/deploy.ps1 -Tag): 653 s; pull 263 s, up 221 s, bootstrap 95 s (gateway:
  1 migration applied, TEN-002C verified), keycloak-reconcile 38 s, all healthy 32 s after up; smoke 51 pass, 0 fail. Undo:
  scripts/vps/deploy.ps1 -Rollback (59015cd07ac0 from GHCR; the scrub stays, harmless).
- The release: tag 83e986664713; 21 containers, 20 with a health check all healthy; the gateway runs Production with no override, so
  ServiceAccountsOnly from its appsettings (the guard let it start); the scrub migration last in gateway_audit_db, 0 rows to scrub
  (0 link rows before); the edge's access log JSON with remote_ip (the new filter loaded).
- The after-deploy reading (refresh-picture.ps1 -Label after-deploy, 271 s) against the baseline: the deploy itself moved
  file_storage_db audit rows (the deploy's smoke upload), hr_core_db.LegalRegimes and BenefitPlans and two AuditLogs rows (start-up
  seeding re-asserts them at every boot: UpdatedAt 20:29:35Z), the gateway's migration history, Keycloak sessions.
- 34fd0d04 pushed 20:47:19Z after the unit suite (5583/5585: two Hcm025PanelServerParityTests cases red under the full-suite load,
  117/117 alone, green in both CI-local runs: a flake, recorded) and the format check (clean).
- Pass 1 of the server checks from 20:52:23Z: 116 checks (PLAN-65's 100, 13 newer, this plan's 3), each alone; AC_OPS_36j left out
  (it needs a deploy followed by a rollback, which this plan does not do).
- 20:56:29Z the demo's Keycloak restarted once (no shutdown line in its log: an abrupt end at about 850 MiB of its 1 GiB), back in
  44 s; the check then running (AC_IAM_50 delegate, passed) was not disturbed. Recorded for the owner (Keycloak's memory limit).
- Pass 1, checks 1-39: all passed (the realm check through the sibling kcadm in 58 s, AC-OPS-39e's kcadm the same way, IAM-53's
  screens 222 s).
- **Downtime, 21:54Z-22:05:41Z:** check 40, AC_OPS_39_vps_f, recreates every service; RabbitMQ took a minute to be healthy, Compose
  gave up on the dependency and left hrm-hr-gateway and hrm-admin-logistics-web created but not started: the edge answered 502.
  Checks 41-54 then failed in seconds. Pass 1 stopped by its PID; the two containers started (docker start, in order) - 21
  containers, 20 healthy, the edge back at 22:05:41Z. About 11 minutes without the gateway.
  Fix in the check (not a looser assertion): after a failed up --force-recreate, one plain up -d completes the start; every service
  must then be up; the first failure is kept in the evidence (recreateCompletedBySecondUp, firstUpFailure).
- Pass 1 resumed from check 41 at 22:07:15Z (pass1b: 41-116, then 39f last).
- Pass 1 ended 23:49:57Z: of 116, 107 passed (39f too, 421 s, this time with a clean recreate), 9 failed:
  - 3 from this machine or a check: AC_SEP_60 release (a container "starting" at that moment; passes alone, 19 s - it ran beside
    pass 1's current check for those seconds, read-only); AC_UX_67 destructive form (a 10 s browser wait; it flickered in PLAN-65
    too; passes alone); AC_WF_45 job (the cycle line not in the last 2000 lines under load; check fixed to --since 5m; passes alone).
  - 6 picture checks (LVA-57, PAY-54, PAY-58, PAY-59, SEP-60 backfill, SEP-60 nothing else moved): they compare with the state before
    the deploy, and pass 1's own writing checks had moved those tables in their declared scopes before them (e.g. PAY-54's decisions
    138 -> 143, LVA-57's attendance checksum). Their claim - the deploy moved nothing they compare - is proven another way: the
    baseline reading and the after-deploy reading (taken before any check, by the checks' own expressions) are identical, 40 of 40.
    Run once after a deploy, as PLAN-60/61 did; left out of pass 2 by name.
- The comparisons (AC-V1T-68h): pass 1 moved 89 tables; 34 at first outside every declaration - side effects of declared writes the
  declarations did not list, found by the rows' timestamps against each check's window (state histories, checklists, recruitment
  criteria, payroll partitions and snapshots, an upload's files, the start-up seeding of the full recreate) and each service's audit
  rows and inbox receipts (now the trail of a declared write); AC-OPS-36g named a non-existent table. After the declarations:
  after-deploy -> pass2-start 89 moved, 0 undeclared; pass1 -> pass2-start 4 moved, 0 undeclared.
- The server checks had written their evidence into the committed acceptance-evidence/ (PLAN-65's runner sets no evidence folder):
  40 files moved to artifacts/plan68/vps/evidence-pass1/, the committed files restored, the runner now writes under artifacts/.
- 1001e312 (the three check fixes, the declarations, the trail classes) pushed 00:13:52Z after the unit suite (8007/8007) and the
  format check. Pass 2 from 00:13:59Z: 110 checks, 39f last.
- Pass 2 ended 02:09:20Z (1 h 55 min): 106 passed; 39f passed (355 s; its recreate clean); 4 failed:
  - AC_OPS_39_vps_e: kcadm's sign-in came back empty while the demo's Keycloak sat at 1019 MiB of its 1 GiB; alone after the recreate
    (866 MiB) it passed in 62 s. For the owner: Keycloak's memory limit.
  - AC_UX_67 destructive form, AC_WF_43 and AC_WF_44: Blocked by their gate, "No vacant funded position without a requisition": the
    checks that make a requisition keep it by design (WF-43, WF-44, IAM-50 step two), so each pass uses up the demo's vacant funded
    positions. Not run again (they would stay blocked); for the owner (a position to free, or the checks to cancel what they make).
- The third reading (pass2, 222 s) against pass2-start: 94 tables moved, 0 outside every declared scope.
- scripts/vps/smoke.ps1 -RequireIntegrationWiring: 51 pass, 0 fail (99 s).
- The older checks write their evidence into acceptance-evidence/<AC>/vps by a fixed path whatever the environment says: pass 2's 40
  files moved to artifacts/plan68/vps/evidence-pass2/, the committed files restored, as after pass 1.
- The table (class, each pass, time): artifacts/plan68/vps/table.md, summarised in the final report.
- The demo at the end: 83e986664713, 21 containers, 20 healthy, the edge answering; downtime 21:54Z-22:05:41Z (AC-OPS-39f's failed
  recreate), and each full recreate's own minutes.

Finished (UTC) P8: 2026-12-09T02:16:42Z


## P9 - the merge, main's full run, the evidence PR

- PR #71: 19/19 green on 1001e312 (main unmoved, 04e6a4c3); merged by `gh pr merge 71 --merge` 2026-12-09T02:17:11Z, merge commit
  4f4bf961. The push run 48211831074 reused the PR's run (7 jobs skipped).
- main's full run 48211888199 (workflow_dispatch on refs/heads/main, no inputs, 4f4bf961) from 02:17:41Z. Attempt 1 (to 03:20Z):
  every stage green but meta; the CI job red on one unit test, Sep063RehireRulesTests.A_rehire_enables_only_the_login_a_separation_
  disabled_with_the_default_role_only (a race in the test: it waits for the fake Keycloak user, then reads the login row the consumer
  saves after that call; unchanged since PLAN-63, green in every other run); meta red because AC-QA-34a/d/e/f and 35a read the CI
  job's results; the Acceptance merge red because of meta. Rerun the same day (P-16): the CI job (attempt 2, 03:21-04:0xZ) green;
  meta and the merge, rerun with it in attempt 2, read the CI job while it ran and failed again; meta rerun alone after the green CI
  job (attempt 3, from 04:04Z). The race is recorded as a test defect for SEP.
- CodeQL: the gate on PR #71 lists 36 baseline entries that match no finding (CQ-log-forging-001 and -002 among them) - the same 36 as
  on PR #70's run, so none was made stale by this plan; the baseline is left as it is (marking them Fixed is the security owner's).
- main's full run 48211888199: green, 19/19 in its last attempt (attempt 3 ended 04:14:08Z); 104 rows: 90 Pass, 8 NotRun, 6 Stale,
  no Fail or Blocked; AC-V1T-68 Pass 8/8 (fresh, 4f4bf961); every folder of the sixteen cards Pass. Artifact acceptance-evidence
  (40.7 MB, 4742 files) downloaded in 92 s.
- release/plan-68-evidence from main 4f4bf961: 4c2a65ce the evidence (screenshots and logs left out, the older vps/ folders kept;
  395 old per-run files gone, 400 new; acceptance-baseline-validate.ps1 -Committed PASS online; 16 link paths, all [redacted], 0 raw);
  cbb3f452 the sixteen cards' «الحالة» clause and «تشغيل CI» line point to 48211888199, still Blocked (no signature); the thesis
  sync with -Apply updates no row; v1-doc-truth-validate.ps1 PASS.
- The signature's dry run: a throwaway worktree artifacts/plan68/sig-dryrun from cbb3f452; the sixteen cards Done with a test line;
  v1-doc-truth-validate with history and run lookup PASS; IAM-001's folder back to PR #70's evidence -> refused (commit 7a43823c not
  in origin/main's history; the evidence of run 47919454105). Worktree removed; git status and git worktree list clean of it.
- reports/plan68-final-report.md written (Actions: 2,039 job-minutes before the evidence PR).
- 2026-12-09T04:21:00Z: the report and this file committed on the evidence branch; gitleaks; push; the evidence PR.

## Merge note (P9's end)

Merged by agent on owner instruction (UTC): 2026-12-09T05:23:17Z — PR #72 (`gh pr merge 72 --merge`), merge commit `4668ae29`.

- **PR #71** https://github.com/omardefdev/HRManagement/pull/71 (`release/plan-68`): 19/19 checks green on `1001e312` (run
  48194125059, 00:13 -> 01:25Z); merged 2026-12-09T02:17:11Z, `4f4bf961`. Earlier runs of the PR: 83e98666 (48147606977, cancelled
  by the next push), 34fd0d04 (48157759899, green). The push run 48211831074 reused the PR's run.
- **main's full run** 48211888199 (workflow_dispatch on refs/heads/main, empty inputs, `4f4bf961`): green, 19/19 in its last attempt;
  attempt 1 lost the CI job to Sep063RehireRulesTests' race and, through it, meta and the merge; the CI job rerun green (attempt 2),
  meta rerun after it (attempt 3), the same day. The evidence of record.
- **PR #72** https://github.com/omardefdev/HRManagement/pull/72 (`release/plan-68-evidence`): 19/19 checks green on `9b070676` (run
  48227993557, 04:22 -> 05:22Z, 60 min, 317 job-minutes, every stage run in full); merged 2026-12-09T05:23:17Z, `4668ae29`. The
  post-merge push run 48235629157 green (deduplicated).
- On `main` = `origin/main` = `4668ae29`: `acceptance-baseline-validate.ps1 -Committed` PASS, `v1-doc-truth-validate.ps1` PASS.
- Actions in all: 2,039 + 317 = 2,356 job-minutes (plus the 1-minute post-merge runs).
- Cleanup: the keep-awake process (PID 3193126, 21 h 31 min) stopped by its PID; the signature dry run's worktree removed before;
  the demo runs 83e986664713 (21 containers, 20 healthy, the edge answering); nothing on it changed after P8. Kept, for the owner:
  the fresh CI clone /home/omar/plan68-ci-clone (and the older ~/plan62/64/65-ci-clone, whose removal this session was refused);
  the local branches feature/plan-68-wave1-tail, release/plan-68, release/plan-68-evidence (merged).
- Finished (UTC): 2026-12-09T05:24:54Z — PLAN-68.

## Status

PLAN-68 is finished: both PRs merged, main's full run of record green, the demo on 83e986664713.

## Next step (exact)

None: PLAN-68 is finished. This note stays on the local branch `docs/plan-68-merge-note` (no third PR).
