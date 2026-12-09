# PLAN-68 — Wave 1's tail (V1-T): final report

Branches: `feature/plan-68-wave1-tail` → `release/plan-68` (PR #71, merged `4f4bf961`) → `release/plan-68-evidence` (the evidence PR).
The plan file named by the prompt was absent from the machine; the prompt, committed as
`docs/acceptance-plans/execution/PLAN-68-AGENT-PROMPT.md`, served as the specification (the owner's «افعل المناسب»).

## 1. For the owner, first

### 1.1 The sixteen cards (D-V1-3)

Each card's «الدليل الحي» line names its evidence folders, and its «تشغيل CI» line names `main`'s full run
**48211888199** (`workflow_dispatch` on `refs/heads/main`, empty inputs, commit `4f4bf961`). Every card stays
`Blocked — بانتظار توقيع مالك المنتج (D-V1-3)`; no signature was written.

To sign a card, change its «الحالة» line to `Done` and add one line under it:

```
- **التوقيع:** <الاسم والدور> <yyyy-MM-dd>
```

`scripts/v1-doc-truth-validate.ps1` then checks the folders (every scenario Pass, the commit in `main`'s history), the run (it
exists and succeeded) and the signature (a name, a role and a date). The dry run of that (§5) passed for all sixteen.

| Card | File | Evidence folders |
|---|---|---|
| QA-003 | `docs/completion-backlog/04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | AC-INT-37, AC-MSG-40 |
| QA-004 | same | AC-15, AC-SEP-60 |
| FUN-001 | same | AC-15 |
| FUN-002 | same | AC-SEP-60, AC-SEP-61, AC-SEP-62, AC-SEP-63, AC-SEP-64 |
| WF-001 | `docs/completion-backlog/09-NATIONAL-FUNCTIONAL-CAPABILITIES.md` | AC-WF-43, AC-WF-44 |
| WF-002 | same | AC-WF-23 |
| IAM-001 | `docs/completion-backlog/01-P0-RELEASE-BLOCKERS.md` | AC-OPS-39 |
| IAM-002 | same | AC-01 … AC-06 |
| IAM-003 | `docs/completion-backlog/02-P1-PLATFORM-INTEGRITY.md` | AC-WF-43, AC-WF-44, AC-WF-45, AC-WF-46 |
| IAM-004 | same | AC-S2S-42, AC-30 |
| PROD-001 | `docs/completion-backlog/07-NATIONAL-PRODUCT-MIGRATION-INTEGRATION.md` | AC-POL-47, AC-POL-49, AC-10 |
| PAY-001 | `docs/completion-backlog/01-P0-RELEASE-BLOCKERS.md` | AC-PAY-56, AC-PAY-58, AC-PAY-59 |
| SYR-005 | `docs/completion-backlog/13-SYRIA-PRODUCTION-CARDS.md` | AC-PAY-54 |
| DOM-001 | `docs/completion-backlog/01-P0-RELEASE-BLOCKERS.md` | AC-SEP-60, AC-SEP-63 |
| INT-001 | same | AC-MSG-40, AC-16 |
| INT-003 | `docs/completion-backlog/02-P1-PLATFORM-INTEGRITY.md` | AC-06, AC-SEP-63 |

### 1.2 STR-002 (owner file: `docs/str-legal/STR002-EXPIRY-2027-01-31.md`)

Seven STR-002 exceptions (all `Active`) and the legislative watch expire on **2027-01-31**. As the registry and the code stand:
- **2027-01-01:** a warning in CI's "Dated obligations horizon" step (30 days before);
- **2027-01-24:** **CI red** on every PR, every run on `main` and the Monday check (7 days before);
- **2027-02-01, Damascus time** (2027-01-31 21:00 UTC): **no payroll with the interim pack** (`PayrollLegalControlGuard`,
  `PayrollInterimGate`);
- **2027-02-01 UTC:** the legislative watch is stale, and **HR.Core and Payroll do not start in Production**
  (`EnforceOnStartup`, `EnforceLegislativeWatch`).

**The demo** runs Production in demo mode with the same settings: after 2027-01-31 any restart or deploy of HR.Core or Payroll
fails at start (running containers keep running until restarted), and it computes no new month with the interim pack. The two
paths are the owner's (the owner file sets them out without recommending either); this plan renews nothing and moves no date.

### 1.3 The January horizon (owner file: `docs/qa/DATED-OBLIGATIONS-HORIZON-2027.md`)

`scripts/qa/dated-obligations-check.ps1 -AsOfDate` on this plan's final state:

| As of | Result |
|---|---|
| 2026-12-22 | PASS, no warning (the coverage floor was closed by work: measured 90.6%, floor 75) |
| 2027-01-22 | **FAIL, 118 obligations** inside the 7-day horizon (CI red from **2027-01-21**): the 2027-01-28 group — 103 CodeQL baseline entries (owner: security), the acceptance classes left out of CI, 5 governance exceptions (the 4 SQL-write allowances are closed) |
| 2027-01-24 | **FAIL, 128**: plus the 2027-01-31 group — the 7 STR-002 exceptions, the legislative watch, the `ObjectStorage` test category, `DemoPayrollPreparation` |
| 2027-06-30 | `EX-MIG001-UNSUPPORTED-ACCESS` and one `SUP004-VENDOR-EOL` item (warned from 2027-05-31) |

What closes each group and who owns it is in the owner file; nothing was renewed and no date moved.

### 1.4 Users without a tenant attribute on the demo

None but service accounts: the realm `hrmanagement` holds 15 service accounts without `tenant_id` (by design) and no human
without it (read in `keycloak_db`, before and after the deploy). The demo realm's user profile does not declare `tenant_id`, so the
admin API hides it: the identity drift report now says so instead of listing everyone (§6).

### 1.5 Product findings for the owner (none hidden, none fixed here)

See §13: the file-reference outbox through the gateway; two HR.Core audit writers without a tenant; a possible cancel/withdrawal race
(nightly 47807852623); an anonymous API call is redirected to sign-in instead of refused; the demo's Keycloak at its 1 GiB limit;
the demo's vacant funded positions used up by checks that keep their requisitions.

## 2. Summary per phase

| Phase | Finished (UTC) | What |
|---|---|---|
| P0 | 2026-12-08 08:26 | Baseline: header senders, link-token sinks, the horizon to mid-2027, the two red validators, the six failing server checks, the stage durations |
| P1 | 08:33 | Coverage floor restored (75; 90.6 measured); the 4 SQL allowances closed (fixtures AC-08/AC-19 through an indexed, hashed runner; the SQL guard understands temporary tables); the two owner files |
| P2 | 08:52 | `TenantResolution`: the gateway takes the header from service accounts only; Production guard; audit reason; counter; no identity without a tenant; realm drift report |
| P3 | 09:03 | Link token redacted in every sink; the scrub migration with re-seal; the route-table test; `AuditHashChain`'s 100 ns defect |
| P4 | 09:27 | The evidence rule (D-68-1) in the summary and the validator; stage limits from measurement; one gitleaks rule; `pol049-validate` green and in CI; the nightly causes |
| P5 | 10:23 | `[VpsWrites]` on every writing server check and its guard; the picture tool; kcadm in a sibling container; the six failing checks; AC-V1T-68a..h |
| P6 | 2026-12-08 ~16:50 | Images and migrator; the prod-like stack on `Services` then `ServiceAccountsOnly`; AC-08/19 twice; least-privilege stack both ways; Testcontainers; the independent review (12 findings) and its fixes |
| P7 | 19:54 | Local gates; release branch; PR #71 |
| P8 | 2026-12-09 ~02:15 | Backup; GHCR build; deploy; two passes of 116 server checks; three readings; smoke |
| P9 | 2026-12-09 (the evidence PR's merge; the stamp in the merge note) | Merge; `main`'s full run; the evidence PR; this report |

## 3. Commits

**PR #71** (`release/plan-68`, merged `4f4bf961` 2026-12-09T02:17:11Z, `gh pr merge 71 --merge`, 19/19 checks green on `1001e312`):
`862e31de` PLAN-65's merge note (cherry-picked) · `3c446867` the prompt · `808aaf4d` baseline · `23fa2ab9` obligations closed by work ·
`8a877eec` the tenant header · `cb0795b5` the link token · `e1012083` the evidence rule and CI upkeep · `a5fd3f6f` AC-V1T-68 and the
server checks · `32a5b766` the review's findings · `3f89e7d6` the stack runs · `35b629d3` P7's gates · `f328ff76` release merge ·
`83e98666` PR description · `34fd0d04` the picture tool's address · `1001e312` the server checks found on the demo.

**The evidence PR** (`release/plan-68-evidence`): this PR, from `main` `4f4bf961`: `4c2a65ce` the evidence of run 48211888199, `cbb3f452` the sixteen cards' lines, then this report and the progress file; merged with `gh pr merge <n> --merge` after green checks — its number, run and merge commit in the merge note (local branch `docs/plan-68-merge-note`).

## 4. Decisions applied and deviations

- **The plan file was absent** (BLOCKED, then the owner's «افعل المناسب»): the prompt is the specification; its §4 table could not
  be corrected in the plan; the corrected counts are in the two owner files and here.
- **D-68-1..6 applied as written.** The gateway's setting is `ServiceAccountsOnly` (appsettings); the 14 services `Services`.
- **`Services` is not main's old behaviour for a platform admin.** On main, a platform admin's tenant never came from the header
  (session only). `Services` takes it — a service must, since the gateway forwards the session tenant that way. So on the
  inventory run (gateway on `Services`) AC-05's forged-header probe got 200; on `ServiceAccountsOnly` it passes. The gateway never
  runs `Services` in Production (the guard refuses it).
- **AC-V1T-68g's negative uses gitleaks in git mode**, not `--no-git`: in `--no-git` mode a path allowlist skips a file wholesale,
  even with `condition = "AND"`; every repository gate runs git mode.
- **The picture is a baseline taken before the deploy** (`refresh-picture.ps1 -Baseline -DeployTag`); the reading the prompt places
  after the deploy is taken too, for comparison only. Six picture checks compare with the state before the deploy and hold only
  right after it; their claim is proven by the before/after readings being identical (40 of 40 values), and they are not run in
  pass 2 (§12).
- **AC-OPS-36j** (redeploy and rollback) is not run: it needs a deploy followed by a rollback, which this plan does not do.
- **The evidence guard against raw link tokens** proposed by the review is not added: the evidence PR may not change the code
  tree. Instead, main's run evidence was searched (§7); the guard is proposed for PLAN-69.
- **The local CI steps ran twice**: first on `3f89e7d6`, then on the release HEAD `83e98666` (the pre-push check compares HEAD,
  and two report commits came after the first run).
- **Timing script:** `plan-timing.ps1` recognises a plan by a number in the commit scope; PLAN-65's `v1` and this plan's `v1t` carry
  none, so PLAN-68's times come from its progress file (§14).
No deviation defers part of the plan.

## 5. The evidence rule

- **The summary's fields:** `ciRunId`, `ciEvent` (`GITHUB_EVENT_NAME`), `ciRef` (`GITHUB_REF`), `ciInputs` (`classes`,
  `simulate_missing`); every evidence folder's `metadata.json` carries `ciRef` and `ciInputs` too.
- **The validator** (`acceptance-baseline-validate.ps1 -Committed`) accepts a `pull_request` or `push` run as before, and a
  `workflow_dispatch` or `schedule` run only when it is a full run on `main`. Refused by name: a narrowed run (`classes` or
  `simulate_missing` set, or the Acceptance job's "Narrowed run" annotation), a manual run on another branch, a red run, a stage job
  that did not succeed in the run's last attempt, a run whose commit is not in `main`'s history, a summary that contradicts its run,
  unreadable annotations, a run with no Acceptance job, and a committed summary that names no event. Online and offline
  (`-RunRecord` for tests). Tests: `AcceptanceEvidenceSummaryTests` (44 with AC-V1T-68's offline scenarios).
- **The run of record:** 48211888199 — https://github.com/omardefdev/HRManagement/actions/runs/48211888199; event `workflow_dispatch`, ref `refs/heads/main`, inputs empty, commit
  `4f4bf961`; artifact `acceptance-evidence` (40.7 MB, 4,742 files; committed without its 129 screenshots and 2 logs, as before).
- **The dry run of the signature:** in a throwaway worktree (`artifacts/plan68/sig-dryrun`, from `cbb3f452`, removed after; `git status` clean, `git worktree list`
  without it), the sixteen cards set `Done` with a line `- **التوقيع:** تجربة جافة لا توقيع (DRY-RUN TEST, PLAN-68 P9) 2026-12-09`:
  `v1-doc-truth-validate.ps1` with the history check and the run lookup → **PASS** (0 failures). Then IAM-001's folder
  (`AC-OPS-39`) put back to PR #70's evidence → **refused**: "commit 7a43823c… is not in the history of origin/main" and "the
  evidence was recorded by run 47919454105". Nothing of it was committed.

## 6. The tenant header

- **Inventory before the switch** (prod-like stack, gateway on `Services`, after the journey, AC-01..05, AC-13, AC-30,
  AcTen48NationalScope and the s2s42 group): `tenant_header_resolution_total` at the gateway — `anonymous` 15 → 24 (rising with
  retries), `platform-admin` 1, `user` 0, `service-account` 0. The anonymous caller is the file-reference outbox (its service
  token is refused by the gateway's audience check: §13); the platform admin is AC-05's negative probe. **No human depends on the
  header at the gateway.** In the services: `service-account` 124 (HR.Core), 26 (File.Storage), 3 (Payroll); `platform-admin` 2
  (HR.Core, the forwarded session tenant).
- **After the switch** (`ServiceAccountsOnly`): every class green again (Ac42i aside: no `kubectl` on this machine); the counter has
  no sample at all — no tenant came from a header at the gateway. Least-privilege stack: 9/9 on both settings.
- **The table** (`TenantResolution.Resolve`): a claim wins; a platform admin's tenant comes from his session; a service account's
  from the header; nobody else's from the header at the gateway — the header is ignored and the audit row says
  `client-tenant-header-ignored`. A service account is a token whose `azp`/`client_id` names a known service client — never a
  user's name (a cookie session carries no `azp`). Tests: `TenantIdMiddlewareResolutionTests`, `TenantIdMiddlewareSettingsTests`,
  `GatewayAuditMiddlewareTests`.
- **The guard:** `ProductionConfigurationGuard` refuses to start the gateway in Production with anything but `ServiceAccountsOnly`;
  a missing or misspelled setting means `ServiceAccountsOnly`, an unknown value stops the host.
- **Identities:** `IdentityProvisioningService` refuses a login without a tenant; the drift report lists the realm's users
  without `tenant_id` — service accounts by Keycloak's `serviceAccountClientLink`, platform admins apart — and lists no one when the
  realm's user profile hides `tenant_id` from the admin API, or when it cannot tell.
- **AC-V1T-68b on the stack:** central-a naming agency B sees 50 of 50 items of agency A, an agency-B employee by id → 404, the audit
  reason `client-tenant-header-ignored`; a user without a tenant claim → 403; anonymous → 302 to sign-in, no item; svc-payroll by
  header → 200, agency B → 404. On the demo: AC_V1T_68_vps_* (3) Pass in both passes.
- **Older tests changed:** AC-V1T-68b's anonymous probe reads the first answer (a redirect to sign-in or 401).

## 7. The link token

- **Sinks and fixes:** the gateway's audit row (`Path`), its log lines ("Gateway routed", the audit's own lines) and its metrics'
  recent errors through `PathSegmentRedactor`; every host's Serilog events (`RedactedPathLogEnricher`: string and `Uri` properties,
  so the hosting log, YARP's `targetUrl` and HttpClient's URI); trace tags (`PiiScrubActivityProcessor`: `url.path`, `url.full`,
  `url.original`, `http.target`, `http.url`); the edge (Caddy's access log and, after the review, its own error log through a
  global `log default` filter — a throwaway Caddy showed the error log carried the token without it); the prefix matched in any
  letter case and with any character percent-encoded. Evidence: `EvidenceRecorder` redacts every file it writes (`WriteText` for
  the ones it did not name).
- **The scrub** (`20261208130000_PLAN68_RedactLinkTokensInAuditPaths`): rewrites old rows by the same rule (`%2F` at every slash),
  re-seals each changed chain from its first changed row, lifts and restores `FORCE` row security, one way. Rows changed: the
  integration test's planted rows (all), the local stacks 0 (fresh), the demo 0 (80,159 rows, none with a link: it serves files from
  object storage). The WORM exports, where enabled, keep the pre-scrub paths and hashes (tokens there expired five minutes after
  issue).
- **`AuditHashChain`** hashed `OccurredAtUtc` at 100 ns while PostgreSQL keeps microseconds; fixed (a defect found here).
- **The route table** (`GatewayAuditPathRedactionRouteTests`): every route with a token-like segment is under a redacted prefix or a
  named exception with its reason.
- **On the stack:** AC-V1T-68c — the link downloads its file, the audit path is `/api/files/links/[redacted]`, the token's two parts
  are in no audit row, security event, File.Storage access row, log line or metric (compared by SHA-256 inside PostgreSQL).
  After every run: 613 audit rows, 4 link rows, 0 unredacted. Main's run evidence: 16 link paths in the committed evidence, all `/api/files/links/[redacted]`, 0 raw.

## 8. The obligations

- **The coverage floor:** `Payroll.Application` measured 90.6% (2131/2353) in two full runs; the floor back to 75; the temporary
  entry `Restored` with its measurement; no test added.
- **The SQL guard and the fixtures:** the acceptance scripts hold no SQL write; AC-08 and AC-19 apply indexed, hashed fixtures
  through `scripts/acceptance-apply-fixture.ps1` (twice each on the stack, every pass recording the fixture's name and hash); the
  four allowances `Closed` on 2026-12-08 with their reason. The guard understands temporary tables, and (review) strips SQL comments
  and literals and refuses a dropped table or a changed `search_path`.
- **The registry's state** on 2026-12-22, 2027-01-22 and 2027-01-24: §1.3.

## 9. CI upkeep

- **Stage limits from measurement** (QA-066's rule, about 1.5 × the longest stage, the job 25 minutes more for the shared images):
  the step "Run the stage" has its own limit (`stage_timeout`). The settlement job: stage 13.0 min max, download 15.7 min max →
  20/45. PR #71's runs stayed well inside every limit (prod-like 40 of 80, final 42 of 77, meta 41 of 70).
- **One gitleaks rule** (`^acceptance-evidence/`) for the evidence's lab field names replaced PLAN-65's three entries; a secret under
  another field is still reported (AC-V1T-68g, git mode).
- **`pol049-validate.ps1`:** its 28 causes were one — PLAN-67's `NameAr` broke its patterns; green, and a CI step.
- **The nightly run's state:** the red causes of 12-04, 12-06 (FIX-WF46J's flake, PR #68, not touched) and 12-07
  (`Int037PublishOutputTests` hanging on a build server; AC-SEP-61c's clean-up) fixed. The last nightly before the merge (2026-12-08, 48065098535, on `04e6a4c3`) was red on AC-SEP-61c's clean-up again (the retry is
  this plan's, P4); the first nightly on the merged code runs on 2026-12-09.
- actionlint: no findings.

## 10. AC-V1T-68a..h

| Scenario | What | Evidence |
|---|---|---|
| a | A full run on main is evidence of record; a narrowed run, another branch and a test-merge card are refused | offline, PASS |
| b | The tenant header (§6) | the prod-like stack, PASS |
| c | The link token (§7) | the prod-like stack, PASS |
| d | No SQL write in the scripts; the fixtures indexed and hashed | offline, PASS |
| e | The dated horizon; a planted item fails by its id | offline, PASS |
| f | `pol049-validate` green; a planted domain fails by name | offline, PASS |
| g | One gitleaks rule; a secret under another field reported | offline (git mode), PASS |
| h | Every server check that writes declares it; a planted undeclared write named; on the demo, nothing moved outside a declared scope | offline + demo, PASS |

In main's run: **Pass**, 8 of 8 scenarios, proves its claim, fresh, on `4f4bf961` (folder `acceptance-evidence/AC-V1T-68`).

## 11. Results

- Unit 8007/8007, architecture 447/447, integration 718 (+4 skipped), Testcontainers 370 (+1 skipped, Ops038's image test) — the local
  CI steps on the release HEAD (93 passed; "Verify Docker builds" not run here, CI runs it), and in CI on PR #71.
- Acceptance: PR #71's every stage green (lab-main, lab-rest, prodlike, identity, cycle, settlement, v1, final, policy,
  leastpriv, meta); main's full run **green** (run 48211888199, 19/19 jobs in its last attempt; 104 rows: 90 Pass, 8 NotRun, 6 Stale, no Fail or Blocked). Attempt 1
  lost the CI job to the unit test's race (§13) and, through it, `meta` and the merge; the CI job rerun green (attempt 2), then
  `meta` rerun alone after it (attempt 3), the same day (P-16).

## 12. The server

- **Before:** `59015cd07ac0`, 37 GB free. **Backup:** `/opt/hrm/backups/pre-plan68-20261208T195536Z` (pg_dumpall 124.9 MB, 17
  `CREATE DATABASE`, env, `SHA256SUMS` verified).
- **Build:** GHCR run 48148000215, 17 jobs green, 14 min. **Deploy** of `83e986664713`: 653 s (pull 263, up 221, bootstrap 95,
  reconcile 38, healthy 32); smoke 51/51.
- **After:** `83e986664713`, 21 containers (20 with a health check, all healthy), the scrub applied (0 rows), the gateway on
  `ServiceAccountsOnly`, the edge's access log JSON and filtered.
- **Two passes of 116 server checks** (`artifacts/plan68/vps/table.md`): pass 1 — 107 Pass, 3 failures that pass alone (SEP-60
  release: a container "starting" at that moment; UX-67 destructive form; WF-45 job, check fixed), 6 picture checks failing on order
  (see §4); pass 2 (110) — 106 Pass, AC-OPS-39e Pass alone (Keycloak at 1019 MiB of 1 GiB in the chain), 3 Blocked for data (no
  vacant funded position: §13).
- **What moved (AC-V1T-68h):** three readings; after-deploy → pass 1: 89 tables, 0 outside every declared scope (after the
  declarations were completed with the side effects pass 1 showed); pass 2: 94 tables, 0 outside.
- **The six former failures:** the realm check (kcadm now in a sibling container) Pass ×2; AC-OPS-38 Pass ×2 (from about 2026-12-21
  its leave reaches 2027 and it is Blocked with LVA-B's reason, PLAN-71); AC-POL-47 (file-free proof) Pass ×2; AC-POL-49 Pass ×2;
  AC-IAM-53 screens Pass ×2; AC-UX-67 key pages Pass ×2 (its own four leftover drafts discarded by id).
- **Downtime:** 21:54Z–22:05:41Z on 2026-12-08 — AC-OPS-39f's recreate failed on a slow RabbitMQ and left the gateway created but
  not started; started by hand; the check now completes such a start itself. Each full recreate's own minutes otherwise.
- **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `59015cd07ac0`; the scrub stays (harmless: older images write new
  rows unredacted); recorded in `docs/OPS_VPS_SINGLE_HOST.md`. Not needed.

## 13. Product defects found

| Defect | Evidence | Owner |
|---|---|---|
| The file-reference outbox (`HttpFileReferenceClient`) calls File.Storage through the gateway with a service token the gateway's audience check refuses → anonymous → an OIDC challenge on an API path → PAR error → 500; the outbox row stays Pending | the stack's gateway log (IDX10214), `hr_core_db.FileReferenceOutbox` | INT / IAM (PLAN-69's choice: accept service audiences at the gateway, or call File.Storage directly) |
| An anonymous API call is sent to sign in (302) instead of refused (401) | AC-V1T-68b's first answer | IAM |
| `DeclareCoi` and `CreateCriteriaVersion` write `EntityAuditLog` rows with an empty tenant (the entity is global and never stamped) | `hr_core_db.AuditLogs`, 4 rows after the journey | HCM |
| A possible race: a cancel during the engine's withdrawal ends in Draft with a concurrency conflict (unconfirmed) | nightly 47807852623; the clean-up's retries show as `cleanup-cancel-N` | SEP / WF |
| The demo's Keycloak at its 1 GiB limit (one abrupt restart; kcadm sign-ins time out under load) | 2026-12-08 20:56Z; pass 2 | OPS |
| Checks that keep their requisitions by design use up the demo's vacant funded positions | pass 2's three Blocked | QA (cancel what they make, or a position kept free) |
| The owner's dev Keycloak container on this machine restarts in a loop (2000+ restarts: no JDBC host) and makes this machine's network flicker | `docker inspect hrm-keycloak` here | the owner (local) |
| A test defect: `Sep063RehireRulesTests.A_rehire_enables_only_the_login_a_separation_disabled_with_the_default_role_only` waits until the fake Keycloak user is enabled, then reads the login row, which the consumer saves after that call — a race (unchanged since PLAN-63). It failed once in `main`'s full run 48211888199 (attempt 1); green in every other run of this plan (8007/8007 four times) | the CI job's log, attempt 1 | SEP (the wait should be on the row's state) |

## 14. Timing

- **Total wall-clock:** from 2026-12-08T07:52:55Z (Started) to the evidence PR's merge (stamped in the merge note).
- **Stops and their causes:** the owner stopped a build call at about 11:2xZ, resumed on «اكمل» at about 14:45Z (about 3 h 20 min);
  a second stop at about 22:3xZ, resumed within minutes (pass 1 kept running); the demo without its gateway 21:54Z–22:05:41Z
  (AC-OPS-39f's failed recreate, 11 min); the migrator's first try lost to a 25-minute limit; the first image build stopped on the
  SDK tag (bootstrap 18 min, then minutes to fix).
- **Waiting for CI** (always beside other work): PR #71 — 83e98666 19:54→20:48Z (cancelled by the next push), 34fd0d04 20:47→21:49Z
  (62 min), 1001e312 00:13→01:25Z (71 min); `main`'s full run 02:17→04:14Z (117 min with its two same-day reruns); the evidence
  PR's run: in the merge note.
- **Builds:** service images 27 min (10:25–10:52Z, after an 18-minute bootstrap from MCR), rebuilt from the review's fixes in
  21.9 min; the migrator 20 min; the Release build 7 min; solution builds about 3 min; the local CI steps in a fresh clone 62.9 min
  (3f89e7d6) and 63.0 min (83e98666).
- **The stack:** ready in 909 s; on `Services`: journey 41 s, the header classes 40 s, s2s42 224 s; on `ServiceAccountsOnly`: s2s42
  211 s, journey 38 s, the classes with AC-29 and AC-V1T-68 213 s, AC-V1T-68 again 105 s, AC-08/AC-19 4 × 6–50 s; the
  least-privilege stage 587 s and 553 s; Testcontainers 17 min 14 s.
- **The demo:** GHCR build 14 min; deploy 653 s; five readings of about 4 min each; pass 1 20:52→23:50Z (2 h 58 min with the outage
  and its resumption), pass 2 00:14→02:09Z (1 h 55 min); the smoke 99 s.
- **Actions minutes:** 2,039 job-minutes over PR #71's three runs (323 cancelled, 356, 376), the GHCR build (51), the push run (1)
  and `main`'s full run (932, three attempts); the evidence PR's run: in the merge note.
- **`pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 68`** (it finds a plan by the number in its commit scopes; PLAN-65's
  `v1` and PLAN-68's `v1t` carry none, so neither is listed — the figures above are PLAN-68's):

```

[32;1mPlan   [0m[32;1m Commits[0m[32;1m Started         [0m[32;1m FirstCommit     [0m[32;1m End             [0m[32;1m Merged[0m[32;1m Span[0m
[32;1m----   [0m [32;1m-------[0m [32;1m-------         [0m [32;1m-----------     [0m [32;1m---             [0m [32;1m------[0m [32;1m---- [0m
PLAN-25      11                  2026-10-29 20:31 2026-10-29 23:21   True 2:50 
PLAN-26      12                  2026-10-21 13:38 2026-10-21 22:49  False 9:10 
PLAN-27      11                  2026-10-21 22:57 2026-10-22 09:43  False 10:45
PLAN-28      13                  2026-10-22 10:03 2026-10-22 15:03  False 5:00 
PLAN-29      13                  2026-10-22 15:21 2026-10-22 20:36  False 5:15 
PLAN-30      21                  2026-10-23 00:45 2026-10-29 07:45  False 150:…
PLAN-31      14                  2026-10-29 10:24 2026-10-29 15:03  False 4:38 
PLAN-32       9                  2026-10-29 14:12 2026-10-29 16:31   True 2:19 
PLAN-33      11                  2026-10-29 17:49 2026-10-29 20:18   True 2:28 
PLAN-34      17 2026-10-30 02:13 2026-10-30 02:24 2026-10-30 16:11   True 13:47
PLAN-35      49 2026-10-30 16:38 2026-10-30 17:07 2026-10-31 04:21   True 11:13
PLAN-36      26 2026-10-31 16:32 2026-10-31 16:41 2026-11-01 00:13   True 7:31 
PLAN-37      23 2026-11-01 01:24 2026-11-01 01:30 2026-11-01 12:27   True 10:57
PLAN-38      18 2026-11-01 13:24 2026-11-01 13:25 2026-11-02 02:13  False 12:47
PLAN-39      13 2026-11-02 02:11 2026-11-02 02:13 2026-11-02 11:05  False 8:52 
PLAN-40      20 2026-11-02 11:01 2026-11-02 11:05 2026-11-04 11:56  False 48:51
PLAN-41      17 2026-11-04 11:48 2026-11-04 11:56 2026-11-05 15:04  False 27:08
PLAN-43      14 2026-11-06 10:12 2026-11-06 10:21 2026-11-06 19:03  False 8:42 
PLAN-44      14 2026-11-06 21:11 2026-11-06 21:20 2026-11-07 16:25  False 19:05
PLAN-45      13 2026-11-07 16:55 2026-11-07 16:56 2026-11-07 23:11  False 6:15 
PLAN-46      16 2026-11-07 23:33 2026-11-07 23:34 2026-12-07 00:37  False 697:…
PLAN-47      15 2026-11-08 15:06 2026-11-08 15:06 2026-11-09 15:30  False 24:23
PLAN-48      12 2026-11-09 18:27 2026-11-09 18:28 2026-11-10 02:18   True 7:50 
PLAN-49      11 2026-11-10 11:35 2026-11-10 11:37 2026-11-11 04:35   True 16:58
PLAN-50      14 2026-11-11 13:00 2026-11-11 13:02 2026-11-11 23:10   True 10:08
PLAN-51      15 2026-11-12 02:26 2026-11-12 02:30 2026-11-12 20:04   True 17:34
PLAN-52      12 2026-11-12 23:25 2026-11-12 23:26 2026-11-13 12:40   True 13:13
PLAN-53      17 2026-11-21 03:15 2026-11-22 15:34 2026-11-23 07:39  False 16:05
PLAN-54      17 2026-11-23 10:26 2026-11-23 10:27 2026-11-24 06:20  False 19:53
PLAN-55      15 2026-11-24 08:14 2026-11-24 08:14 2026-11-25 05:51  False 21:36
PLAN-56      19 2026-11-25 07:53 2026-11-25 07:58 2026-11-25 22:50  False 14:52
PLAN-57      29 2026-11-25 23:19 2026-11-25 23:21 2026-11-26 12:36  False 13:14
PLAN-58      18 2026-11-26 14:50 2026-11-26 14:55 2026-11-26 23:12   True 8:17 
PLAN-59      14 2026-11-27 08:19 2026-11-27 08:25 2026-11-27 14:52   True 6:27 
PLAN-60      15 2026-11-28 02:18 2026-11-28 02:25 2026-11-28 18:18  False 15:53
PLAN-61      12 2026-12-03 14:55 2026-12-03 15:02 2026-12-04 02:12  False 11:10
PLAN-62      16 2026-12-04 11:12 2026-12-04 11:13 2026-12-05 01:45  False 14:32
PLAN-63      15 2026-12-05 02:23 2026-12-05 02:29 2026-12-05 15:04  False 12:35
PLAN-64      18 2026-12-05 15:45 2026-12-05 15:51 2026-12-06 00:31   True 8:39 
PLAN-66      12 2026-11-06 20:46 2026-11-06 21:03 2026-11-07 00:36  False 3:33 
PLAN-67      15 2026-11-13 11:06 2026-11-13 18:39 2026-11-22 15:34  False 212:…

Span = first commit -> merge (or last commit if not merged). WallClock = "Started (UTC)" in the progress file -> merge.
Note: without a merge commit, a later commit with the same plan scope (for example a live-run fix) extends that plan's End.
```

## 15. Readiness note for PLAN-69

- **It can rely on:** the header rule (the gateway takes `X-Tenant-ID` from known service clients only; the Production guard; the
  audit reason and the counter); the evidence rule (a full green manual or nightly run on `main` is evidence of record, refused by
  name otherwise); the picture tool (`-Baseline -DeployTag` before a deploy, readings and `-Compare` after; `[VpsWrites]` complete
  for today's checks); the link-token redaction everywhere a path is kept.
- **Dated:** CI turns red on 2027-01-21 (the 2027-01-28 group) and again from 2027-01-24 (STR-002's group); payroll with the interim
  pack stops on 2027-02-01 — §1.2, §1.3.
- **Proposed:** a guard against raw link tokens in committed evidence; the outbox's path through the gateway; Keycloak's memory on
  the demo.
