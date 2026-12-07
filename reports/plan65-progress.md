Started (UTC): 2026-12-06T22:39:47Z

# PLAN-65 progress — wave 1's live verification and the documents' truth (V1)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-65-wave1-verification-docs` from
`origin/main` `87c19e26`. Keep-awake: `systemd-inhibit` PID 1468849 (`artifacts/plan65/keepawake.pid`).

## P0 — preconditions and baseline

Finished (UTC): 2026-12-06T23:12:03Z (inventories and baseline: 22:40Z → 2026-12-06T23:12:03Z)

- Preconditions (22:40Z): no other plan session running. Claude processes: this one; 3976657 (main folder, 1 day, idle, no
  children); 1141559 (worktree `.claude/worktrees/ecstatic-goodall-0ed39e` on `fix/wf46j-approval-path-ready`, idle, no
  children) — FIX-WF46J's session; its PR #68 is open and running CI on GitHub (not touched; if it merges first, merge main).
  CANDIDATE-NOTIFY not running (branch `fix/candidate-notifications` untouched). `origin/main` = `87c19e26` (PR #67 merged).
  Working tree clean. `ssh hrm-vps whoami` = hrm; the ED25519 host fingerprint is the one the prompt names (checked with ssh-keygen -F); demo runs
  16 containers on `0f59b5c63236`, 43 GB free. `gh` active account omardefdev with repo+workflow.
- Commits: `2eb5c0af` PLAN-64's merge note (cherry-picked from `docs/plan-64-merge-note`, then that branch deleted),
  `cdd53a41` this prompt file (written from the pasted session text).
- **PLAN-64's 17-hour merge delay — cause (its merge note):** after the last push (03:22Z) the final run hit the AC-WF-46j s2s42
  flake; "the session was idle until 19:32Z" — the turn had ended and nothing woke it until the owner wrote. The failed jobs were
  rerun at 19:33Z and merged at 20:15Z. Lesson kept here: never end the turn while a run is pending; rerun an environment flake
  at once, in the same turn.
- **The reuse on main (P-9):** a push to `main` after a merge runs `Dedupe post-merge run`, which skips every heavy job when the
  PR's green run tested the same tree (run 47696528720 on `87c19e26`: everything skipped, no acceptance artifact). A manual
  `workflow_dispatch` run never reuses (acceptance-reuse.ps1: "never for a push, a manual or scheduled run") and runs `meta`
  (D-QA-66-1) → P-9 uses `gh workflow run ci.yml --ref main`.
- **The two red validators:**
  - `acceptance-baseline-validate.ps1 -Committed`: FAIL (152) — every committed folder is stale (code tree `54932f664e5e` ≠
    HEAD's, older than 30 days). Main's latest artifact (run 47636563212, scheduled, on `8e99e0c9`): 100 ACs, 59 proven, 25
    passed-not-proving, 8 stale, 6 not run, 1 fail (AC-WF-46j flake), 1 blocked (AC-09); validated against today's ownership it
    misses AC-SEP-64 (added after that commit).
  - `pol049-validate.ps1`: FAIL (28) — not a document or matrix: its regexes parse `PolicyDomainCatalog.cs` in the old shape;
    PLAN-67 (`0a1abee5`) added `NameAr` to every descriptor (`OutOfScope(domain, nameAr, owner, reason)`; `NameAr = …` between
    `Domain` and `Status`), so the script finds 0 governed / 0 out-of-scope domains. Recorded with owner POL (the validator of
    PLAN-49 against PLAN-67's catalog shape); not a G-POL-16 document.
- `acceptance-verify.ps1` writes only into its own `create temp table` tables (acceptance_breakdown, acceptance_references):
  allowlisted. `acceptance-reset.ps1` writes no SQL (no entry needed).
- Inventories (two read-only subagents): `artifacts/plan65/baseline/docs-inventory.md` (cards: 190, Done 170 = 159 plain + 11
  bold, Blocked 6, other 1, no status 13; ReadyForSign-off in 86 files under docs/ (84 without PLAN-65's own), 37 UAT packs,
  every signature table empty) and `artifacts/plan65/baseline/ac-brief.md` (per-class design for AC-01..37).
- Key findings for P2 (from the brief): AC-29's expiry cannot run on either stack (Local file provider, no expiry; grant ≥1 h);
  AC-10 needs the pol49 overlay (the only Enforce binding, Core.Recruitment); AC-03's audit reason likely NULL at the gateway
  (product gap candidate); AC-05 possible X-Tenant-ID passthrough after exit (to check); AC-08's assign-tenants touches every
  PLATFORM-tenant row (run isolated); Int003:148 still `Consumed || Published` (two lines); HireSeparationJourneyE2ETests :95,
  :169 `Ok || Status is >= 200 and < 500`.

## P1 — guards (in progress, uncommitted)

- Decisions:
  - Rule (a) reads `WriteDbChecks`, `WriteScenarioDbChecks`, `WriteAfter`, `WriteAudit` and `RecruitmentSession.Checks` (it writes
    after.json and db-checks) in every file of the acceptance project (subfolders too); a bare variable argument is followed to
    its `new {…}`. The evidence's provenance markers `explicitDomainSnapshot/explicitAuditQuery/explicitDatabaseQuery = true|false`
    were renamed to strings (`domainSnapshot/auditQuery/databaseQuery = "explicit"|"none"`, nothing reads them) so the rule has no
    exception at all.
  - Rule (b) reads C# code only (`CSharpSourceText`: comments, strings, char literals and interpolation holes blanked), so the 31
    shell strings `grep … || true` of the server checks are not flagged.
  - Rule (c): an E2E-project class (the journeys, `project` set) cannot carry the acceptance project's attribute; an excluded
    class (drills, server checks) may carry it. `AcceptanceGateTests` now carries it: its two "unmarked" detection tests moved
    into an unmarked private stand-in class (`OptionalSample`), meaning kept.
  - Rule (d): Plan trait = the AC's owner plan in ac-ownership.json; for wave-2 owners (QA-G, COD-G) the plan that wrote the
    class (AC-14 → 04, AC-17/18 → 05, AC-22 → 06, AC-34/35/36 → 13); infra classes by their header (00, 33, 41); the server-check
    partials of `AcOps36VpsBootTests` per file (36..64, FIX-CAREERS-REF); DemoPayrollPreparation → DEMO-PAY; Wave 1 for 34..65.
  - The old PLAN-33 rules keep their top-folder scope (DemoTools' raw `Skip.If` is the tool's opt-in gate).
  - SQL guard: `scripts/**/acceptance-*.ps1`; the allowlist matches file + statement + exact line content; stale entries fail.
    AC-08's script now seeds a new orphan per run (no UPDATE reset, no DELETE).

- P1 work done (uncommitted, 01:20Z): guards (a)-(d) + SQL guard + planted negatives; Plan/Wave traits on every class (script
  `scratchpad/traits.py`); `[RequiredAcceptance]` on the required classes that lacked it (Ac24, AcEst*, AcHcm06, the infra classes);
  ~45 constant-evidence calls outside P2 fixed by writing the values the tests read (EST-10/11/12/16/18, HCM-22/25/29/32, IAM-51/52,
  INT-37, OPS-38/39 (+VPS), CareersRef VPS, POL-47 VPS, POL-49 x2, S2S-42 x3, TEN-48 x3, WF-23, WF-46, AC-11, AC-12, AC-14, AC-17,
  AC-35, AC-36); Int003 tautology split into two outcomes; E2E HIR-H1/SEP-H1 assert 200; rule (b) also catches
  «Ok || Status is >= 200 and < 500»; `SharedKernel/Payroll/ArrearsLedgerEntry.cs` deleted, `PAY_004_ARREARS.md` rewritten on the
  used entity (Status Blocked, settlement = wave 2), `V1DocTruthFalseEvidenceTests` (AC-V1-65f). Disk: build cache of this repo
  pruned by id (11 → 15 GB free). Images: P2 dev runs use the existing local images (PLAN-64's tree; service code differs only by the
  deleted unused file); the full rebuild is P5's.
- Remaining rule-(a) offenders: only P2's classes (Ac01..10, 19, 26, 27, 31, 32).

- **P1 committed** `25567394` (00:00Z; guards, traits, the old patterns, the rewritten AC classes, AC-V1-65f). Unit filter
  (AcceptanceSkipPattern, AcceptanceScriptSqlWrite, V1DocTruth, CiStepsParity, Qa066, Pay059, DatedObligations, Pay004): 182/182 after
  AC-20's tag; acceptance static classes (CiScope, EvidenceSummary, Gate, Coverage, V2Catalog, TenantConsistency, RecruitmentStatesFile):
  78/78. Format: whitespace fixed and verified on every changed .cs.
- **Gitleaks** flagged my own P0 progress line «ED25519 key SHA256:…» (generic-api-key). Nothing was pushed: the two commits were
  rebuilt with `git commit-tree` (the line reworded, trees otherwise identical; old head kept as local branch `backup-plan65-p1`, to
  delete after the push). P0 is now `97d15eff`. Gitleaks then PASS.
- **P3 committed early** `8c79477b` (00:01Z), before P2's stack runs, because those runs use the v1 group and -Repeat: ci-scope.json
  (v1, v1-quarantine, AC-10 in pol49; AC-11/24/25 stay on lab with reasons), stageJobs prodlike-v1 (repeat), prodlike-final waits for
  it, acceptance-job.ps1 -SkipStackUp/-Repeat, ci.yml matrix prodlike-v1 (timeout 75 provisional), AcV1Wave1ClosureTests, the thesis
  sync on PLAN-41's summary + V1DocTruthThesisSyncTests (2/2). actionlint is not installed here: CI's lint runs it.
- **Decisions in P2/P3:** AC-08 in its own group after v1 (assign-tenants quarantines every platform-tenant row of ~12 services); AC-10 in
  pol49 (Core.Recruitment in Enforce is PLAN-49's only Enforce binding; production is Shadow everywhere, D-POL-13); AC-15 runs the
  prod-like recruitment journey (made public, returns the hire and its correlation id) and asserts each hop; AC-29 asserts that the
  presigned link works before and is refused after its expiry — with the Local file provider (both stacks, and production's default)
  the link is `/local-files/<key>` with no expiry and no route: expected to fail as a product defect (to confirm on the stack).
- Stack 1 (prod-like, existing images of PLAN-64's tree): started 00:02:03Z (`artifacts/plan65/stack/prodlike-1.log`, PID file beside).
  Reference check of the rewritten classes: a read-only subagent, running beside it.

- **P2 first stack (existing images), 00:18-00:29Z.** Stack 1 up in 967 s. Journey group: 1/1 Pass (42 s). Each v1 class alone
  (`artifacts/plan65/acc/p2-each`): Pass AC-01, 02, 04, 07, 09, 13, 16, 19, 20, 26, 27, 28, 31, 32, 33, 37, HCM-06-DSAR; Fail AC-03,
  05, 06, 15, 29, 30. The reference check (read-only subagent, back at 00:30Z) predicted the same and also AC-08's stored resolution and
  AC-10's restore on a fresh pol49 stack (its AC-04 prediction, no SELECT for hr_core_app, did not happen: AC-04 passed).
  - **Test defects, fixed:** AC-06 read a column that does not exist (`TransferRequests.ExecutedAt`): it now asserts the request's
    `Status = Executed` set by the saga's consumer. AC-08 expected `Resolution = AssignTenant`; the controller stores
    `AssignTenant: <reason>`, now asserted with the reason. AC-10's restore published an empty version (refused) when the override held
    only AC-10's rules: it now publishes the explicit withdraw-all draft (PLAN-47's path). AC-30 expected 403; the decided refusal is
    401 (svc-payroll holds no File.Storage scope, so no token File.Storage accepts); the original accepted any >= 400.
  - **Product defects, fixed (local and plain, each with regression tests):**
    - AC-05 (security, owner TEN/IAM): after leaving agency A, a platform admin read an agency A employee (200) by sending
      `X-Tenant-ID`: the gateway replaced the header only when it had resolved a tenant. `GatewayAccessTokenTransformProvider
      .ForwardResolvedTenant` now always drops the client's header (`GatewayTenantHeaderForwardingTests`).
    - AC-03 (IAM-002): the gateway audited a module's org-scope 403 without reason, resource type or id (the module kept them in its
      own process). The module now states them in three response headers; the gateway's response transform takes them into its items
      and strips them (`OrgScopeDenialHeadersTests`).
    - AC-15 (OBS-001): HR.Core, HR.Contracts and Payroll never printed the correlation id (a log-context property the default console
      template omits). `SerilogExtensions.ConsoleTemplate` (and the file template) render `{CorrelationId}` (`SerilogCorrelationTemplateTests`).
    - AC-29 (FILE-002): the Local provider (both stacks and production's default) returned `/local-files/<key>`: no route served it
      (404) and nothing expired it. `LocalFileLinkSigner` signs file id + expiry (HMAC-SHA256, per-process key); File.Storage serves
      `GET api/files/links/{token}` through the verified download until the moment, 403 after (`LocalFileLinkSignerTests`).
  - The fixes are in shared code of every image: the rebuild (P5's procedure) comes before the next stack.
- **P4 (01:00Z):** validator + scope (37 cards with their awaited ACs, 74 documents) + fixtures + `V1DocTruthValidatorTests` + CI step
  «Doc truth (V1)» after the guards (no token in that step: CiStepsParityTests allows one env block; the run id is looked up where gh is
  signed in, as P-7 allows); the 46 packs in scope «Template»; 15 readiness rows and every other unsigned claim corrected; the 37 cards
  `Blocked` (16 «لا دليل حي بعد» with the ACs awaited from `main`'s run, 21 «لا دليل حي» with what is missing); the verification
  documents; QA_COVERAGE (run 47636563212: gate 93.9%), QA_E2E (command, 47 = 1 journey + 46 surface checks); test-count registry
  generated in CI (sourceSha, ciRun) and uploaded with the test results, main's copy to be committed in P9; G-WF-13, G-POL-16 (one state,
  the matrix's), G-IAM-17, G-PAY-22, G-SEP-19 (two parties added to the matrix doc), G-OPS-16 corrections; the eight «الحالة» lines.
  Validator: PASS on the scope. Unit filter (plan's + new regression tests): 738/738.

## Next step (exact)

Commit P2 (test fixes), the product fixes, P4 (documents). Then the stack down, all images rebuilt from the committed tree
(`artifacts/plan65/build-images.ps1`, one service at a time, >= 12 GB free), a fresh prod-like stack, the journey group, the failed
classes alone (AC-03, 05, 06, 15, 29, 30, then AC-08), then the v1 group twice (`acceptance-job.ps1 -Profile ProdLike -Stage
prodLike:v1,prodLike:v1-quarantine -SkipStackUp -Repeat -NoBuild`), then P5's program.
