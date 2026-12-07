Started (UTC): 2026-12-06T22:39:47Z

# PLAN-65 progress — wave 1's live verification and the documents' truth (V1)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-65-wave1-verification-docs` from
`origin/main` `87c19e26`. Keep-awake: `systemd-inhibit` PID 1468849 (until the 06:21Z shutdown; 37978 after it) (`artifacts/plan65/keepawake.pid`).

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

- **Commits:** `3117bf57` (P2 test fixes), `b35c747a` (the four product fixes), `3650a4d8` (P4), `6d5f9d52` (Int003's resume test:
  the P1 split kept an auto-completing party, so its "nothing completes" half was false; now Payroll faults into an intervention and the
  resume re-sends its command; Int003|Fun002 with Testcontainers 14/14). Architecture tests 444/444 (Debug, 01:02Z). Prepush gitleaks,
  forbidden, signatures: PASS on the 8 commits then in the range.
- **Images (00:45-01:17Z):** the stack down; all 16 rebuilt from `3650a4d8` (`artifacts/plan65/images/build-1.log`, `-2.log`). The run
  stopped once at payroll-web on the 12 GB guard (11.9): 16 dangling images labelled `hrm-acceptance` (PLAN-64's replaced builds) and my
  own Debug outputs of the architecture and integration projects were removed; nothing of another project.
- Stack 2 (prod-like, the new images): started 01:17Z (`artifacts/plan65/stack/prodlike-2.log`).

- **Stack 2 up 01:33Z (999 s).** Journey 1/1; AC-03, 05, 06, 15, 29, 30 alone: all Pass on the new images
  (`artifacts/plan65/acc/p2b-each`): AC-15 finds 7/7 hops (HR.Core, HR.Contracts and Payroll now print the id); AC-03's audit row
  carries `org-scope-denied`, `Employee` and the sibling's id; AC-05's header after exit answers 404; AC-29's link serves the same
  bytes within its 60 s and 403 after. v1 twice (`acceptance-job.ps1 -Stage prodLike:v1,prodLike:v1-quarantine -SkipStackUp -Repeat
  -NoBuild`) started 01:38Z (`artifacts/plan65/p2/v1-twice.log`).

- **v1 twice on stack 2 (01:38-01:49Z, 688 s with the 86 s test build):** prodLike-v1 24/24 (271 s), repeat 24/24 (220 s);
  v1-quarantine AC-08 1/1 (54 s), repeat 1/1 (53 s); acceptance-guard PASS (24 classes in 4 trx). The CI limit of `prodlike-v1`
  (75 min, provisional) stays until the PR's run measures the job with its stack start.
- P5 prodlike job (journey, main, isolated, s2s42) on a fresh stack with -Repeat: started 01:50Z (`artifacts/plan65/p5/prodlike.log`).

- **P5 prodlike job (journey, main, isolated, s2s42) with -Repeat on a fresh stack, 01:50-03:22Z (5485 s):** the job's Chromium step
  needs sudo here, so it ran with `-Classes` = every class of those stages but the browser class AcUx67 (run by hand later). First
  pass: journey 1/1, main 95/95 (962 s), the 8 isolated classes all Pass, s2s42: AcWf46PolicyOrphan 1/1, AcS2s42 8/9 — Ac42i needs
  `kubectl`, absent here (the prompt's known local-only failure). Second pass on the same stack: journey 1/1; isolated all Pass;
  main 75/95 — the 20 are AC-IAM-53a, AC-PAY-54 (6), 55 (2), 56 (5), 58 (6), which take payroll months or a framework code of their
  stack once and stop themselves with "start a fresh stack" (by design since PLAN-53..58; their repeat is not possible on one
  stack); s2s42: Ac42i again (kubectl) and Ac46j «تعذّر الوصول إلى محرك الاعتماد» — the 46j flake that PR #68 (FIX-WF46J, another
  session) fixes; it passed in the first pass. Old plans' stage folders moved to `artifacts/plan65/old-stages/`.
- identity + compensation with -Repeat on a fresh stack: started 03:23Z (`artifacts/plan65/p5/identity.log`).

- **identity + compensation with -Repeat, 03:23-04:17Z (3293 s, stack 935 s):** identity 8/8 (700 s) and 8/8 (642 s); compensation
  8/8 (459 s) and 8/8 (526 s); guard PASS. Then a fresh stack for the cycle (`artifacts/plan65/p5/cycle.log`), kept up for AcUx67 by
  hand and AC-V1-65a's negative.

- **cycle (04:17-04:40Z):** fresh stack 932 s; AcPay59FullCycle 1/1 (407 s), guard PASS. Same stack: **AcUx67 by hand** (Chromium
  already installed; the job's install needs sudo) 7/7 (182 s). AC-V1-65a's negative is lab-only by PLAN-41's design
  (`ACCEPTANCE_SIMULATE_MISSING` forces the lab profile), so it runs on the lab stack, on AC-25 (AC-02 never calls RequireData).
- **settlement (04:44-05:04Z, 1200 s):** AcSep64FinalSettlement 9/9, guard PASS.
- **leastpriv decision:** the local run reuses `hr-migrate:local` of `40903344` (5.1 GB; 10.4 GB free): no migration, model snapshot,
  bootstrap file or the Migrator Dockerfile changed since; CI builds its own from the PR's commit.
- lab:main on a fresh lab stack, kept up for the negative: started 05:04Z (`artifacts/plan65/p5/lab-main.log`).

- **lab:main (05:04-05:30Z, 1579 s, stack ~900 s):** 134/134 (651 s), guard PASS (29 classes). The negative on that used stack did not
  reach its planted point: AC-25's own gate («agency A already has a payroll run of August 2027: start a fresh stack») came first, and
  the job said so («did not reach its scenario»). Rerun first thing on the fresh lab stack that lab-rest needs
  (`artifacts/plan65/p5/lab-rest.log`, started 05:31Z).

- **AC-V1-65a negative (05:46Z, fresh lab stack):** `ACCEPTANCE_SIMULATE_MISSING=Ac25FraudHoldTests.Fraud_hold_blocks_pay_until_four_eyes_release`:
  the job FAIL (rc 1), the guard names the required scenario «Blocked — Simulated by ACCEPTANCE_SIMULATE_MISSING», and the run's
  evidence summary lists AC-25 with its owner PLAN-58 (`artifacts/plan65/p5/negative-65a-summary.md`).
- **lab-rest on that stack (05:47-05:55Z):** lab journey 1/1, lab isolated (AcHcm26 5/5, AcHcm27 4/4, …) Pass, guard PASS.
- leastpriv started 05:56Z (`artifacts/plan65/p5/leastpriv.log`).

- **leastpriv try 1 (05:56-06:00Z):** `up -d --wait` exited 1 right after Keycloak's 4-minute reconcile; the same `up` on that stack
  then answered 0 (transient). Rerun from scratch at 06:02Z: stack up in 403 s, tests started.
- **STOP: the machine shut down at 06:21:49Z** (journal: an orderly systemd shutdown; it booted again at 11:52Z on kernel 7.0.0-44,
  from 6.14.0-37) — 5 h 31 min. The leastpriv run was killed (137). After the boot: keep-awake again (`systemd-inhibit` PID 37978);
  the half-restored `hrm-leastpriv` stack taken down with its volumes; four `reports/tenant-assignment-*.json` that AC-08's script wrote
  moved to `artifacts/plan65/p5/tenant-assignment/` (not to commit).

- **leastpriv (11:58-12:09Z, 663 s):** stack 209 s; AcOps38FirstBoot + AcTen48LeastPrivilege 9/9 (421 s); guard PASS. `main` unchanged
  (`87c19e26`); PR #68 still open.
- pol49 then final on one fresh prod-like stack: started 12:10Z (`artifacts/plan65/p5/pol49-final.log`).

- **pol49 + final on one fresh stack (12:10-12:29Z, stack ~990 s):** AcPol49EnforceOverlay 2/2, AC-10 1/1 (its withdraw-all restore),
  guard PASS. **final** found two bugs of `AcV1Wave1ClosureTests` that CI would have hit, fixed: (1) V1_65c read the second pass's
  evidence only under the final stage's own folder; in a stage job it is in the repeated stage's folder: it now searches every stage
  folder it sees, limited to the stages marked repeat (as for the test results); (2) V1_65a counted its own group's folders (AC-V1-65,
  AC-QA-41), still being written, as Incomplete: they are left to the guard, which judges them after the run. Local layout: the final
  stage seeds stage folders by CI's stage-job names, so the local folders were renamed to them (`prodlike`, `prodlike-v1`, …).
  Rerun: V1_65c Pass (24 classes, 25 tests passed in both passes, 25 evidence folders compared, no difference); V1_65g Pass; V1_65a
  and AC-QA-41e fail for the local reasons only: 82 folders Stale (the images were built from `3650a4d8`, the evidence is of
  `6d5f9d52`), AcUx67 not in a stage folder (run by hand), Ac42i (no kubectl); no Fail, no Blocked.

- **P-16 scripts (12:35Z):** sep064..060, pay059, pay058, lva057, pay056, pay055, pay054, iam053..050, ux067, syr001, syr003,
  str002-control-catalog, int037-wiring-check, lint-compose (production 22 services, single-host 24): PASS. Three were red because of
  P1, fixed in the tests (no validator changed): sep061 and pay059 read `[RequiredAcceptance]` directly above `public class`, and P1's
  traits sat between: in the 85 acceptance/E2E classes the `Plan`/`Wave` traits now come first; pay058 refuses any file that names the
  deleted audit fixture, and my SQL guard asserted its absence by name: that line is gone (pay058-validate itself holds the fixture
  out). `acceptance-baseline-validate -Committed`: red as in P0 (the stale committed evidence; P9). `pol049-validate`: FAIL (28) as in
  P0 (owner POL). Unit guard filter 168/168.

- **Independent review (one read-only subagent, 12:45-13:00Z).** No weakened test, no signature, no committed evidence, the four
  product fixes sound. Findings and what was done:
  - (medium) AC-06 classified its new employee by SQL (`AcceptancePayrollRegime.ClassifyEmployeeRecordAsync`: an INSERT and two
    UPDATEs), outside P-4's allowances: **fixed** — central-a resolves the UnclassifiedRegime exception the creation opened on HR.Core's
    screen … — on the stack (13:37Z) that failed: an employee made on HR.Core's form gets **no** UnclassifiedRegime exception (one opens
    only on a recruitment hire or the seed's backfill) and no screen sets his regime — a product gap, recorded for a later plan (HCM/SYR:
    classify a hand-created employee). AC-06 now takes, each run, a random seeded law50 employee of BR1's subtree (not a fixed seed id,
    no open transfer, no separation) and transfers him; no SQL write. Run twice on one stack (13:39Z): two different employees, each
    saga Completed with its four parties, the request Executed, br1-mgr 200 → 403, br2-mgr 403 → 200, records 1 → 2. AC-02 1/1 beside.
    (The SQL helper stays for PLAN-6x's leaver fixture, unchanged.)
  - **Seeded counts by psql** (rows created before the stack was ready, 13:36:41Z): DATA-AUTH 73, DATA-DIRECTORY 64, DATA-SEPARATION 86.
  - (medium) the eight «الحالة» lines said «عولجت» before `main`'s run exists, and G-QA-09's claimed unique data for every AC:
    **fixed** — «قيد الإغلاق», closed with the run id in P9; the unique-data claim limited to the repeated v1 group (AC-24/25 keep fixed
    months on lab).
  - (medium) the CI step looks up no run id (no token there): **fixed offline** — a Done card's run line must be the run that recorded
    its evidence (`metadata.json` `ciRunId`), and its folders must be among its scope `acs`; the gh lookup stays where a token is.
    Negative fixtures added (a failed folder, a signature without a name, a foreign AC, a wrong run, claims in a list item and a table
    row, a commit outside `main`'s history); the claim scan reads list items and table rows.
  - (low-medium) guard holes: rule (b) now catches `true || x` (not `== true || x`) and `x | true`; rule (a) reads the nearest
    declaration of a bare variable and a seed id's `ToString("D")`; the SQL guard reads `UPDATE "T" e SET`. Planted samples now 7 + 7
    constants/tautologies and the aliased UPDATE. `PAY_004_ARREARS.md`'s overview and `WF_002_WORK_INBOX.md`'s validation corrected.
  - (low) AC-20 required on prod-like with provesClaim false: kept false (the services there connect as the stack's administrator; the
    roles' isolation is proved, the running confinement only on leastpriv), its reason rewritten.
  - Recorded, not changed: AC-30's 401 proves the audience boundary, the scope policy (403) is not reached; a non-platform user without a
    tenant claim still gets the client's `X-Tenant-ID` through the gateway (pre-existing; for TEN/IAM in wave 2 — the fix commit's
    message overstates its reach, the PR and the report say it exactly); the link token is in the gateway audit's `Path` (5 minutes at
    most); V1_65a sees no policy/leastpriv/meta stage (the guard of the merge judges them); prodlike-v1's limit set from the PR's runs;
    AC-24/25 stay on lab (their payroll months are lab-main's in the registry; they cannot repeat on one stack).
- The fresh-clone CI run on `dd93d4e1` stopped at «Check pending EF model changes» (13:10Z; 75 steps passed by then, among them every
  guard, «Doc truth (V1)», the formatting and the Release build `-warnaserror`) so the review's fixes build in its place; it runs again on
  the final commit.

- Review fixes committed `9e3953d3` (format verified; the validator PASS on the scope). P7: the fresh-clone CI run on the final commit
  (`artifacts/plan65/ci-clone.log`, summary `artifacts/plan65/ci-local/`), then the prepush, the release branch and the PR.

## Phase stamps (added 2026-12-07T13:50Z; the phases above were logged as they ran)

- P1 Finished (UTC): 2026-12-06T23:57:45Z — `25567394`.
- P3 Finished (UTC): 2026-12-07T00:01:19Z — `8c79477b`.
- P4 Finished (UTC): 2026-12-07T00:45:24Z — `3650a4d8` (the review's document corrections: `9e3953d3`, 13:40:42Z).
- P2 Finished (UTC): 2026-12-07T01:49:18Z — `3117bf57`, `b35c747a`, `6d5f9d52`; v1 twice green on one stack.
- P5 Finished (UTC): 2026-12-07T13:40:42Z — `2950ad9b`, `dd93d4e1`, `9e3953d3`; every local stack run, the review and its fixes.
- Stop: 2026-12-07T06:21:49Z → 11:52Z, the machine shut down (5 h 31 min).

## P6 — `main`

Finished (UTC): 2026-12-07T14:45Z — `origin/main` still `87c19e26` (PR #68 open, not merged): nothing to merge.

## P7 — local gates, the release branch, the first PR

Finished (UTC): 2026-12-07T14:46:43Z
- The fresh-clone CI run on `0563e494` (13:44Z → 14:43:50Z, 59 min; `artifacts/plan65/ci-local/`): 91 passed, `Generate coverage
  report` failed for the environment (the global ReportGenerator found only the system .NET 9) and was re-run alone in the clone with
  `DOTNET_ROOT=$HOME/.dotnet` (single-step mode keeps the other results) → passed; final **92 passed, 1 not run** (`Verify Docker
  builds`: the images were built here one at a time; CI builds them). Unit 7917, architecture 444, integration in-memory 718 (+4
  skipped), **Testcontainers 369 (+1 skipped)**, the Release build `-warnaserror` and «Doc truth (V1)» green.
- Two text edits made after that run (AC-06's ownership reason; the phase stamps of this file) were held out of the release
  (`artifacts/plan65/report/held-for-evidence-pr.patch`) and go with the evidence PR, so the pushed tree is the tested one.
- `release/plan-65` from `origin/main`, `git merge --no-ff` of the feature branch → `59015cd0` (its tree = `0563e494`'s, `git diff`
  empty). `plan035-prepush.ps1 -Head 0563e494 -AllowNotRun "Verify Docker builds" -Branch release/plan-65`: gitleaks (743 commits; the
  13 of the range), actionlint, cilocal, forbidden, nonprod, signatures — PASS.
- **One push** 14:46Z; **PR #69** https://github.com/omardefdev/HRManagement/pull/69, bound in the app, Auto-fix on.

## P8 — the demo server (started 2026-12-07T14:47Z)

- SSH fine (one session per step); the running tag `0f59b5c63236` is on `origin/main`; 43 GB free.
- 14:47:13Z backup `/opt/hrm/backups/pre-plan65-20261207T144713Z` (700, files 600): `pg_dumpall.sql` 118,645,417 bytes,
  17 `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified. Undo: delete the folder when no longer needed.
- Picture before (14:47Z, `artifacts/plan65/vps/p8-picture-before.txt`): identical to P0's (Payroll's checksums and every count) but
  the disk line (+1 GB, the backup).
- GHCR build: `gh workflow run deploy.yml --ref release/plan-65 -f action=build` → run 47846211351 (head `59015cd07ac0`), queued
  14:48:04Z.

- GHCR build 47846211351: 14:48:04Z → 15:02:47Z (14 min 43 s), 17 build-and-push jobs green (with the migrator), rollback and deploy
  skipped. Images tagged `59015cd07ac0`.
- **Deploy** `scripts/vps/deploy.ps1 -Tag 59015cd07ac0` (previous `0f59b5c63236`), 15:04:17Z → 15:14:42Z (10 min 25 s): up 237 s,
  bootstrap 103 s, Keycloak reconcile 45 s (0 changes), healthy 7 s after; smoke **50 pass, 0 fail, 1 warn** (the client-side port
  check, as before). Undo: `scripts/vps/deploy.ps1 -Rollback` (back to `0f59b5c63236`; harmless: no schema, no message change).
- **Picture after** (15:4xZ, `artifacts/plan65/vps/p8-picture-after.txt`): every checksum and count as before; only the running tag
  (`59015cd07ac0`) and the disk (+5 GB, the new images; 37 GB free).
- **PR #69's first run** 47845946819 (on `59015cd0`, 14:46Z → 15:51Z): CI (unit, architecture, integration, Testcontainers), CodeQL,
  Gitleaks and **every acceptance stage green** — prodlike (45 min 38 s), prodlike-v1 (**19 min 56 s**, both passes), prodlike-final
  (the closure test), identity, cycle, settlement, policy, lab-main, lab-rest, leastpriv, meta; **E2E red** on SEP-H1: 404 where it now
  asserts 200 — P1 removed its «below 500» tautology, which had hidden that the test opened `SeparationWizard` (no Index action)
  instead of `SeparationWizard/Step1` (the product's menu link). Fixed in `a169a8b3`; `prodlike-v1`'s limit from that run (QA-066: 1.5
  × 19m56s) = 30 in `a4901572`; pushed 15:56:50Z.
- **PLAN-64's five server checks** (15:49–15:55Z): 4/5; AC-SEP-64's migration-data check found `LAW_50_2004_CHK54` v15 (schema 3,
  6 rules) — imported on 2026-12-06 00:38Z by an older server check that imports a CHK54 version on each run (v12–v14 before it),
  after PLAN-64's own checks had passed; since PLAN-64 an import carries its pack's rules. The check now holds the migration's data
  step to the versions that existed then and an imported (schema 3) version to its pack's rules exactly; rerun alone: **Pass** (101 s)
  → **5/5**. Committed `b4d189f6`, gitleaks and forbidden PASS, pushed 16:03:04Z (the PR's checks restart).
- The 100 older server checks started 16:03:08Z (`artifacts/plan65/vps/older-chain.log`).

- PR #69's second run 47861569936 (on `b4d189f6`, 16:03Z → 17:20Z): **19/19 checks green** (E2E green with SEP-H1's path), MERGEABLE/CLEAN.

Merged by agent on owner instruction (UTC): 2026-12-07T17:20:26Z — PR #69 (`gh pr merge 69 --merge`), merge commit `add3eba1`.

## P9 — the merges, `main`'s run, the evidence PR

- `main` = `origin/main` = `add3eba1`. The push run 47877545420 dedupes (the PR tested the same tree); `main`'s full run dispatched by
  hand: **47877645784** (`gh workflow run ci.yml --ref main`, 17:20:58Z).
- AC-06's ownership reason (still «an employee made for the run») is left for the next plan: `tests/` is in the evidence's code tree,
  so the evidence PR may not change it (`artifacts/plan65/report/ac06-reason-for-next-plan.patch`).

- **`main`'s run 47877645784** (workflow_dispatch on `add3eba1`): attempt 1 — every job green but `prodlike-settlement`, cancelled at
  its 25-minute limit after a 15 min 44 s image download (GitHub transfers slow that evening), so `prodlike-final` lacked its results
  and the merge job failed; the failed jobs rerun at once (18:31Z) → **attempt 2: completed success** (18:54Z). Its evidence: 103 rows,
  84 proven, 5 passed not proving, 6 stale (server-check folders CI does not run), 8 not run (wave-2 ACs, HCM-01), no Fail, no Blocked;
  AC-V1-65 Pass, fresh; images «15 × add3eba18a94». Finding for QA (CI): `prodlike-settlement`'s 25-minute limit leaves no room for a
  slow image download.
- **BLOCKED (owner's decision): which run's evidence to commit.** PLAN-41's `acceptance-baseline-validate.ps1 -Committed` (and CI's
  «Committed acceptance evidence» step) refuses a `workflow_dispatch` run: «the evidence of record comes from a pull request or a push»
  (its P-3). The push run on `main` (47877545420) deduplicated against the PR's run and left no artifact; changing the validator in the
  evidence PR would change the code tree and make any evidence stale. PR #69's last green run **47861569936** (pull_request, code tree
  `38270ffa` = `main`'s; identical totals) passes the validator (checked in the worktree `/home/omar/plan65-evidence-wt`, branch
  `release/plan-65-evidence`, evidence staged, nothing committed) — the way PLAN-66 committed PR #39's run — but departs from P-9's
  «main's run», and its folders name GitHub's test-merge commit `eb112b6c`, which is not in `main`'s history (a card signed Done later
  would fail the doc-truth history check). Committing it was refused by this session's permission check; the owner decides.
- Server checks (older 100) still running: 90 done at 19:5xZ, 7 failed so far (realm kcadm, AC-IAM-53 screens tour timeout, AC-OPS-38
  leave balance used up on the demo, AC-POL-47 and AC-POL-49 known environment items, AC-UX-67 tour timeout, …) — reruns alone pending.
  Their rewrites of committed `acceptance-evidence/*/vps` and stray files are to be restored/moved, never committed.

- **The owner chose PR #69's run** (2026-12-07, after the BLOCKED above). In the worktree `/home/omar/plan65-evidence-wt` on
  `release/plan-65-evidence`: `2a70860c` the evidence of run 47861569936 (screenshots left out; `acceptance-baseline-validate.ps1
  -Committed` PASS); `d31c8ad2` the 16 cards' evidence and run lines (no signature), the verification documents and the eight «الحالة»
  lines with the run («عولجت»), the thesis register's sync (15 capabilities); `v1-doc-truth-validate.ps1` PASS.
- **Server checks, final:** PLAN-64's five 5/5; the 100 older 16:03 → 20:08Z, failures rerun alone 20:22 → 20:49Z → **99/105** in all.
  Not passing: the realm check (`kcadm` inside the demo's Keycloak container, 1 GiB limit: no output twice; its reconcile half passes;
  not run a third time — it can restart Keycloak), AC-IAM-53's screens and AC-UX-67's key pages (browser tours: this machine's network
  — a Chrome error page at sign-in, a 20-minute hang), AC-OPS-38's leave check (no 2027 balance left on the demo), AC-POL-47 and
  AC-POL-49 (known since PLAN-61). The checks' rewrites of committed `acceptance-evidence/*/vps` and `testdata/*/out` restored; their
  stray `summary.md` files and `reports/msg040-replay-server-*.json` moved to `artifacts/plan65/vps/stray/`.
- **Picture at the end (20:5xZ):** the older checks themselves wrote on the demo (2 runs and their 425 lines, 3 adjustments, 4 test
  bank accounts, 1 imported framework version, 1 dual-control request, 4 policy versions, 2 transfers, 2 separations cancelled, leave
  balances, 15 ledger rows); no batch, order, pay profile, settlement or deduction changed — no money moved. The release moved nothing
  (before/after the deploy identical). Recorded for OPS/QA.
- `docs/qa/test-count-registry.json` from `main`'s run's test results (generated by CI on `add3eba1`, run 47877645784).

- **BLOCKED (2026-12-07 ~20:5xZ; 2026-12-08 in Damascus): Gitleaks on the evidence branch.** The pre-push gitleaks over `release/plan-65-evidence` (run from the
  main checkout with `-Head`, since inside a worktree it scans no commit) finds 17 `generic-api-key` hits, all in commit `2a70860c`
  (the evidence of run 47861569936), in 14 raw files of four ACs that never had committed evidence (`main`'s last is QA-066's run):
  AC-IAM-52 (`KeyPosition`, `KeyPositionId=` — succession key-position GUIDs; 5), AC-SEP-62 (7) and AC-SEP-63 (3) (`keycloakUserId`
  GUIDs in the copy-account records), AC-TEN-48 (`key` / `leaveKey` — the lab leave-type codes `ACC-T48-…`; 2). None is a secret.
  CI's Gitleaks job reads the whole history, so the PR would be red. Every way through is the owner's: a `.gitleaks.toml` entry is an
  allowlist row beyond P-4's (never-list), and the file is in the acceptance code tree, so it would also need a new full run whose
  artifact becomes the evidence; leaving the 14 files out (the committed validator passes without them) or masking their values
  commits evidence that is not the run's artifact. Nothing pushed; the branch is local (3 commits).

- **The owner chose «Allowlist + new run»** (2026-12-07 ~21:0xZ; the entries' descriptions carry the owner's local date, 2026-12-08). Pushed 21:08Z, [PR #70](https://github.com/omardefdev/HRManagement/pull/70), run 47919454105 (pull_request). Three `.gitleaks.toml` entries, path AND line, one shape per AC
  (AC-IAM-52 `KeyPosition`/`KeyPositionId=` GUIDs; AC-SEP-62/63 `keycloakUserId` GUIDs; AC-TEN-48 `key`/`leaveKey` `ACC-T48-…`).
  Checked with the pinned gitleaks over both runs' evidence in a scratch repository: 17 hits each with the old config, none with
  the new. The unpushed branch rebuilt on `origin/main` `add3eba1` (old commits kept on local `backup-plan65-evidence-v1`):
  `6644419d` the entries, `fa224c3c` the test-count registry of `main`'s run (the only other non-prose input, so the evidence
  commits that follow can reuse this PR's full run). That run is the evidence of record (a `pull_request` run, same code tree).

- **PR #70's run 47919454105** (pull_request on `fa224c3c`, 21:08 → 22:12Z, 64 min, 356 job-minutes): 19/19 checks green, every
  stage run in full (new code tree `56083b67`). Its `acceptance-evidence` (21.7 MB) downloaded on the second try (the helper's
  first version hung 30 min in `gh api -i`, which follows the redirect; stopped by PID; it now asks curl for the signed URL).
  Summary: 103 rows, 84 proven, 5 passed not proving, 6 stale, 8 not run, no Fail or Blocked — every AC equal to PR #69's run.
- On the branch: `e59c2efa` the evidence (4574 files, no image, no log; `acceptance-baseline-validate.ps1 -Committed` PASS);
  `ff722803` `d31c8ad2` cherry-picked and retargeted to run 47919454105 / PR #70 (77 citations; the thesis sync finds no further
  row); `v1-doc-truth-validate.ps1` PASS; the final report updated (the owner's two choices, the new run, the timing).
- Finished (UTC): 2026-12-07T22:48:09Z — the evidence PR's content; push, reuse run, merge next.

## Merge note (P9's end)

Merged by agent on owner instruction (UTC): 2026-12-07T23:08:57Z — PR #70 (`gh pr merge 70 --merge`), merge commit `04e6a4c3`.

- **PR #69** https://github.com/omardefdev/HRManagement/pull/69 (`release/plan-65`): 19/19 checks green on `b4d189f6` (run
  47861569936); merged 2026-12-07T17:20:26Z, `add3eba1`. `main`'s run 47877645784 (workflow_dispatch, green on its second attempt);
  the push run deduplicated.
- **PR #70** https://github.com/omardefdev/HRManagement/pull/70 (`release/plan-65-evidence`): its full run 47919454105 on
  `fa224c3c` (19/19, the evidence of record); 19/19 again on `7acfff96` (run 47938482791, 22:51 → 23:08Z, reusing the full run's
  stages); merged 2026-12-07T23:08:57Z, `04e6a4c3`. The post-merge push run 47941442289 green (deduplicated; its whole-history
  Gitleaks job green on `main` with the three entries).
- On `main` = `origin/main` = `04e6a4c3`: `acceptance-baseline-validate.ps1 -Committed` PASS, `v1-doc-truth-validate.ps1` PASS.
- The pre-push gitleaks reads `.gitleaks.toml` from the checkout it runs in: run from `main` with `-Head` on the evidence branch it
  used `main`'s config and reported the 17 hits again; the same two scans with the branch's config (pinned image, the same flags,
  as CI reads the PR's own file): 751 commits and the 5-commit range, no leaks. Recorded for QA.
- Cleanup: keep-awake (PID 37978) stopped; the worktree `/home/omar/plan65-evidence-wt` removed; local branches
  `backup-plan65-p1`, `backup-plan65-evidence-v1` and the merged `release/plan-65-evidence` deleted. The demo server answers (HR
  site 302 to sign-in, 2026-12-07 ~20:5xZ); nothing on it changed after P8.
- Finished (UTC): 2026-12-07T23:11:13Z — PLAN-65.

## Next step (exact)

None: PLAN-65 is finished. This note stays on the local branch `docs/plan-65-merge-note` (no third PR).
