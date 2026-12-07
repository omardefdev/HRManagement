# PLAN-65 final report — wave 1's live verification and the documents' truth (V1)

Started 2026-12-06T22:39:47Z. Branch `feature/plan-65-wave1-verification-docs` from `origin/main` `87c19e26`. PR #69 merged 2026-12-07T17:20:26Z
(`add3eba1`); the evidence PR [PR #70](https://github.com/omardefdev/HRManagement/pull/70) from `release/plan-65-evidence` (its merge, checks and post-merge run: the merge note in
`reports/plan65-progress.md`).

## 1. Summary per phase

- **P0 (22:40–23:12Z):** preconditions green (no other plan session working; FIX-WF46J's PR #68 open, untouched; CANDIDATE-NOTIFY
  untouched; the demo on `0f59b5c63236`, 43 GB free). Baseline `reports/plan65-baseline.md`: the wave-1 classes and their CI results,
  the stale committed evidence (`acceptance-baseline-validate -Committed` FAIL 152), the cards (190: Done 170, Blocked 6, other 1, no
  status 13) and 84 documents claiming «ReadyForSign-off» (37 UAT packs), what PLAN-41..64 already did (verified, not redone).
  `pol049-validate` FAIL (28) read: PLAN-67's `NameAr` changed the catalog's shape under PLAN-49's regexes — owner POL.
- **P1:** the guards against false evidence (constant db-checks, tautologies, SQL writes in acceptance scripts, the required
  attribute and the Plan/Wave traits), each red on its planted file; ~45 constant evidence values in older classes replaced by what
  the tests read; `SharedKernel/Payroll/ArrearsLedgerEntry.cs` deleted and `PAY_004_ARREARS.md` rewritten on the used entity.
- **P3:** `ci-scope.json` (the hardened AC-01..37 in `prodLike:v1` + `v1-quarantine`, AC-10 in `pol49`), the stage job
  `prodlike-v1` with `repeat: true`, `acceptance-job.ps1 -SkipStackUp/-Repeat`, `AcV1Wave1ClosureTests`, the thesis sync on PLAN-41's
  summary.
- **P2:** AC-01..37 rewritten to prove their names; on the first prod-like stack 17 v1 classes passed and 6 failed: 2 test defects
  (AC-06, AC-30) and 4 product defects (AC-03, AC-05, AC-15, AC-29), all fixed; the reference check (a read-only subagent) found AC-08's
  and AC-10's test defects before their stack. On the rebuilt images every class passed; the v1 group passed twice on one stack.
- **P4:** the doc-truth validator and its CI step; the 37 cards Blocked with their reasons; 46 UAT packs Template; every other unsigned
  claim corrected; the corrections of the plan's §4 table; the eight «الحالة» lines.
- **P5:** all images rebuilt; every stage run locally on its own fresh stack (prod-like with -Repeat; identity and compensation with
  -Repeat; cycle; settlement; policy; lab main; lab rest; leastpriv; final); AC-V1-65a's negative; the P-16 scripts; the seeded counts;
  the independent review and its fixes.
- **Stop:** the machine shut down at 06:21:49Z (an orderly systemd shutdown; booted 11:52Z on kernel 7.0.0-44): 5 h 31 min, the
  leastpriv run killed and rerun.
- **P6:** `main` had not moved (PR #68 still open): nothing to merge.
- **P7:** the fresh-clone CI run on the tested commit (92 passed, 1 not run by name); the release branch `release/plan-65` (`--no-ff`,
  tree identical to the tested commit); the prepush PASS; one push; PR #69.
- **P8 (beside the PR's checks):** the demo's backup and picture, the GHCR build (14 min 43 s), the deploy of `59015cd07ac0` (10 min
  25 s, smoke 50/0/1), the picture unchanged, PLAN-64's five checks 5/5 (one stale expectation corrected), the 100 older checks
  (table in §12).
- **P9:** PR #69 merged after 19/19 green checks; `main`'s run 47877645784 green (second attempt); the evidence committed from PR #69's
  last green run 47861569936 (the owner's first choice, §3), then — gitleaks read 17 lab ids in it — from PR #70's own full run
  47919454105 (the owner's second choice: three narrow gitleaks entries and a new run); the cards' lines, the gaps' status, the thesis register; this report; the
  evidence PR.

## 2. Commits

**PR #69** https://github.com/omardefdev/HRManagement/pull/69 (`release/plan-65`, merged as `add3eba1`):

- `b4d189f6` test(v1): AC-SEP-64's migration-data server check judges the versions the migration found, and an imported version by its pack's rules
- `a4901572` ci(v1): prodlike-v1's limit from PR #69's first run — 19m56s for the stack and both passes, so 30 (QA-066: about 1.5 times)
- `a169a8b3` test(v1): SEP-H1 opens the separation wizard where its menu does, at Step1
- `0563e494` docs(v1): the PR description and the progress of P5 and the review
- `9e3953d3` test(v1): review fixes — AC-06 transfers a seeded employee instead of classifying one by SQL, the doc validator checks a card's run and ACs offline, the guards close their holes, the gap studies say «in c
- `dd93d4e1` test(v1): the moved classes on the prod-like stack twice, the other groups after them; the older plans' validators green again
- `2950ad9b` test(v1): the closure test reads a repeated stage's evidence where its stage job put it, and leaves the final group's own folders to the guard
- `6d5f9d52` test(v1): Int003's resume runs the scenario its name states — Payroll faults into an intervention, the resume re-sends the party's command and completes nothing
- `3650a4d8` docs(v1): the documents say what the evidence says — the cards in scope with their live evidence and CI run or Blocked with the reason, the UAT packs as templates until signed, the eight gaps' status; the 
- `b35c747a` fix(v1): the product defects the hardened ACs found — a client's X-Tenant-ID no longer reaches a module, a module's org-scope denial reaches the gateway audit, services print the correlation id, the Local 
- `3117bf57` test(v1): AC-01..37 prove their names — queries instead of constants, one expected refusal, a real transfer and a real hire journey, the policy modes through the domain, data unique to each run
- `8c79477b` ci(v1): the required AC-01..37 on the prod-like profile in a stage job of their own, run twice on one stack; the wave-1 closure test
- `25567394` test(v1): guards against false evidence — no constant db-check, no tautology, no SQL write in a scenario script but the named ones, every required class tagged; the unused arrears model deleted
- `97d15eff` chore(v1): baseline — the wave-1 classes and their CI results, the committed summary's state, the cards and documents counted, what the earlier plans owed this one
- `cdd53a41` docs(v1): PLAN-65's agent prompt, as the owner pasted it into the session
- `2eb5c0af` docs(sep064): merge note — PR #67 merged after green checks, its runs, the merge commit, the post-merge run

**The evidence PR** [PR #70](https://github.com/omardefdev/HRManagement/pull/70) (`release/plan-65-evidence`):

- `6644419d` ci(qa): narrow gitleaks entries for the lab ids in PLAN-65's acceptance evidence (owner's decision)
- `fa224c3c` docs(qa): the test-count registry generated by main's run 47877645784 on add3eba1 (PLAN-65)
- `e59c2efa` docs(qa): acceptance evidence of record from run 47919454105, the green full run of PR #70 (PLAN-65)
- `ff722803` docs(v1): the cards in scope with their live evidence and CI run, the gaps' status and the thesis register from the evidence of record
- the last commit: this report and the progress file

  (The branch's first local version — the evidence of PR #69's run, `2a70860c`, `d31c8ad2`, `43f3a4d9` — was never pushed; it was
  rebuilt on `origin/main` after the gitleaks decision.)

## 3. Decisions applied and deviations
- **What PLAN-41..64 already did was verified, not redone:** the three tautologies of §2 — `Int003ProcessSagaTests`' resume test was
  still «consumed or published»; P1 split it and P5 made it run the scenario its name states (a Payroll fault opens the intervention,
  the resume re-sends the command, nothing completes); `HireSeparationJourneyE2ETests` asserts 200 alone; `Fun002SeparationRecord…`'s
  start is a real execution. The payroll scripts carry no SQL (now guarded). AC-12/21/23 required on prod-like; AC-11/13/24/25/33
  required (AC-13/33 moved to v1, AC-11/24/25 stay on lab).
- **Counts of 2026-10-30 recounted in P0** (above).
- **`prodLike[]` = every Wave=1 class** but AC-QA-34/35 (meta, D-QA-66-1): unchanged.
- **The required AC-01..37 in a stage job of their own** (`prodlike-v1`, measured locally at 688 s for both passes with the test
  build; its CI limit, 30 minutes, set from PR #69's first run by QA-066's rule). AC-11, AC-24, AC-25 stay required on lab: AC-24 and AC-25 take
  lab-main's payroll months of the months' registry (2027-04, 2027-08) and cannot repeat on one stack; AC-11 runs PLAN-45's handover
  chain the lab seed carries. Recorded as a deviation from P-6's wording ("a service or a set-up the stack lacks").
- **The repeat:** in CI for `prodlike-v1`; locally for the whole prod-like run (`-Repeat` on the prodlike, identity and compensation
  stages). Locally the second pass of `main` failed 20 tests by design: AC-IAM-53a and AC-PAY-54/55/56/58 take payroll months or a
  framework code of their stack once and stop with "start a fresh stack" (PLAN-53..58); every other test matched its first pass.
- **You never sign:** no signature written; 16 cards await their ACs from `main`'s run and the owner's signature; 21 have no live
  evidence and say what is missing.
- **The evidence from `main` through a second PR** (P-9): `main`'s run 47877645784 (workflow_dispatch on `add3eba1`, green on its second
  attempt — the first lost `prodlike-settlement` to its 25-minute limit after a 16-minute image download) is the run of record by the
  prompt, but PLAN-41's validator (`acceptance-baseline-validate.ps1 -Committed`, its P-3) takes committed evidence only from a
  pull_request or push run, the push run on `main` deduplicated (no artifact), and changing the validator in the evidence PR would make
  any evidence stale. **The owner chose PR #69's last green run, 47861569936**: the same code tree (`38270ffa`) and the same totals;
  committed as PLAN-66 committed PR #39's run. Its folders name GitHub's test-merge commit `eb112b6c`, which is not in `main`'s history:
  a card signed Done on this evidence would fail `v1-doc-truth-validate.ps1`'s history check — the validator's event rule (a full
  dispatch on `main`) is left for QA.
- **Gitleaks on the evidence, and a new run (owner's decision).** Before the evidence PR's push, the pre-push gitleaks read 17
  `generic-api-key` hits in PR #69's run's evidence, in 14 raw files of four ACs never committed before (`main`'s committed evidence
  was still QA-066's run): AC-IAM-52 `KeyPosition`/`KeyPositionId=` (key-position GUIDs), AC-SEP-62/63 `keycloakUserId` (the CI
  realm's throwaway users), AC-TEN-48 `key`/`leaveKey` (lab leave-type codes `ACC-T48-…`) — lab ids, no secret; CI's Gitleaks reads
  the whole history. Stopped (BLOCKED): an allowlist row beyond P-4's is on the never-list, `.gitleaks.toml` is in the acceptance code
  tree, and leaving the files out or masking them would commit evidence that is not the run's artifact. **The owner chose
  «Allowlist + new run»:** three entries, path AND line, one shape per AC (as PLAN-41's); checked with the pinned gitleaks over both
  earlier runs' evidence (17 hits each before, none after). PR #70's full run **47919454105** (pull_request, code tree `56083b67`) is the
  evidence of record: every AC's status, proof and freshness equal PR #69's and `main`'s runs. Its folders name GitHub's
  test-merge commit `7a43823c` (the same history caveat as above). The entries' descriptions carry the owner's local date
  (2026-12-08, Damascus; 2026-12-07 UTC).
- **The SQL guard reads PowerShell code**; `acceptance-verify.ps1`'s writes go to its own temporary tables (allowlisted with
  SQLW-VERIFY-*); rule (b) reads C# only.
- **`pol049-validate.ps1`:** still FAIL (28), owner POL (not a G-POL-16 document).
- **Departures found while running (not in the prompt's list):**
  - P-13 assumed the release changes nothing that runs; the four product fixes change the gateway, every service's log template and
    File.Storage (no schema, no message change).
  - The CI step «Doc truth (V1)» gets no token (CiStepsParityTests allows one step's env block; no allowlist row was added): a Done
    card's CI run is checked offline against the run that recorded its evidence (`ciRunId`), and looked up with gh where a token is.
  - The local leastpriv run reused `hr-migrate:local` of `40903344` (no migration, model, bootstrap or Dockerfile change since; 10 GB
    free): CI builds its own.
  - AC-UX-67 ran by hand locally (the job's Chromium install needs sudo here); Ac42i needs `kubectl`, absent here.

## 4. The wave-1 classes

From `main`'s run 47877645784 (attempt 2), every stage's test results (`Tests`: passed/total of the first pass; `Repeat`: the second
pass of the stages marked repeat; `Seconds`: the class's test time, not its stack):

| Class | Plan | Stage | Result | Tests | Repeat | Seconds |
|---|---|---|---|---|---|---:|
| Ac01CentralTenantIsolationTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 2 |
| Ac02BranchManagerScopeTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 1 |
| Ac03SiblingAccessDeniedTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 1 |
| Ac04CrossTenantGuessTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 1 |
| Ac05PlatformEnterTenantTests | 65 | prodLike:v1 | Pass | 2/2 | 2/2 | 2 |
| Ac06TransferAccessTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 7 |
| Ac07AgencyOnboardingTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 2 |
| Ac08QuarantineReconciliationTests | 65 | prodLike:v1-quarantine | Pass | 1/1 | 1/1 | 41 |
| Ac09ShadowPolicyTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 2 |
| Ac10EnforcePolicyTests | 65 | prodLike:pol49 | Pass | 1/1 | — | 6 |
| Ac11PolicyWorkflowTests | 45 | lab:main | Pass | 1/1 | — | 4 |
| Ac12PayrollSodTests | 59 | prodLike:main | Pass | 1/1 | — | 4 |
| Ac13ParallelCodeGenerationTests | 48 | prodLike:v1 | Pass | 1/1 | 1/1 | 3 |
| Ac15CorrelationIdHireJourneyTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 26 |
| Ac16DuplicateMessageTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 21 |
| Ac19AnalyticsReconciliationTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 2 |
| Ac20DatabaseIsolationTests | 38 | prodLike:v1 | Pass | 1/1 | 1/1 | 17 |
| Ac21PayrollDeterminismTests | 59 | prodLike:main | Pass | 1/1 | — | 4 |
| Ac23PayrollFreezeTests | 59 | prodLike:main | Pass | 1/1 | — | 4 |
| Ac24PartialDisbursementTests | 58 | lab:main | Pass | 1/1 | — | 6 |
| Ac25FraudHoldTests | 58 | lab:main | Pass | 1/1 | — | 5 |
| Ac26NationalIdPrivacyTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 3 |
| Ac27DsarExportTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 1 |
| Ac28FileScanTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 57 |
| Ac29FileAccessExpiryTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 95 |
| Ac30S2sFileReferenceRejectionTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 2 |
| Ac31MassAssignmentTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 2 |
| Ac32LogisticsScopeLiveTests | 52 | prodLike:v1 | Pass | 1/1 | 1/1 | 2 |
| Ac33AssetLossLiveTests | 45 | prodLike:v1 | Pass | 1/1 | 1/1 | 3 |
| Ac37JourneyRebuildLiveTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 1 |
| AcEst14JobCatalogCodPreviewTests | 48 | lab:main | Pass | 1/1 | — | 1 |
| AcHcm06CandidateDsarTests | 65 | prodLike:v1 | Pass | 1/1 | 1/1 | 1 |
| AcIam50ApproverReachDelegationTests | 50 | prodLike:main | Pass | 5/5 | — | 132 |
| AcIam51ExplicitPolicyTests | 51 | prodLike:main | Pass | 7/7 | — | 12 |
| AcIam52BranchScopeTests | 52 | prodLike:main | Pass | 5/5 | — | 14 |
| AcIam53SalaryChangeTests | 53 | prodLike:main | Pass | 5/5 | — | 11 |
| AcInt37ProductionWiringTests | 37 | prodLike:isolated | Pass | 8/8 | — | 127 |
| AcLva57AttendancePeriodTests | 57 | prodLike:main | Pass | 8/8 | — | 63 |
| AcMsg40AtomicPublishingTests | 40 | prodLike:isolated | Pass | 8/8 | — | 71 |
| AcOps38FirstBootTests | 38 | prodLike:leastpriv | Pass | 8/8 | — | 222 |
| AcOps39KeycloakDataProtectionTests | 39 | prodLike:isolated | Pass | 8/8 | — | 128 |
| AcPay54LegalFrameworkTests | 54 | prodLike:main | Pass | 6/6 | — | 20 |
| AcPay55BankAccountTests | 55 | prodLike:main | Pass | 5/5 | — | 14 |
| AcPay56RunStateMachineTests | 56 | prodLike:main | Pass | 6/6 | — | 31 |
| AcPay58DisbursementGovernanceTests | 58 | prodLike:main | Pass | 8/8 | — | 31 |
| AcPay59FullCycleTests | 59 | prodLike:cycle | Pass | 1/1 | — | 380 |
| AcPol47RuleLifecycleTests | 47 | prodLike:isolated | Pass | 1/1 | — | 22 |
| AcPol49EnforceOverlayTests | 49 | prodLike:pol49 | Pass | 2/2 | — | 34 |
| AcPol49EngineScopeTests | 49 | prodLike:main | Pass | 6/6 | — | 11 |
| AcQa34PushableBaselineTests | 34 | lab:meta | Pass | 8/8 | — | 955 |
| AcQa35RemoteCiTests | 35 | lab:meta | Pass | 7/7 | — | 65 |
| AcQa41AcceptanceBaselineTests | 41 | prodLike:final | Pass | 4/4 | — | 36 |
| AcS2s42TrustBoundaryTests | 42 | prodLike:s2s42 | Pass | 9/9 | — | 88 |
| AcSep60OutcomeSweepTests | 60 | prodLike:isolated | Pass | 1/1 | — | 325 |
| AcSep60SeparationGovernanceTests | 60 | prodLike:main | Pass | 8/8 | — | 37 |
| AcSep61LegalTypesSingleEntryTests | 61 | prodLike:main | Pass | 8/8 | — | 75 |
| AcSep62AccessClearanceTests | 62 | prodLike:identity | Pass | 8/8 | — | 530 |
| AcSep63SagaCompensationTests | 63 | prodLike:compensation | Pass | 8/8 | — | 292 |
| AcSep64FinalSettlementTests | 64 | prodLike:settlement | Pass | 9/9 | — | 158 |
| AcTen48LeastPrivilegeTests | 48 | prodLike:leastpriv | Pass | 1/1 | — | 4 |
| AcTen48NationalScopeTests | 48 | prodLike:main | Pass | 1/1 | — | 4 |
| AcV1Wave1ClosureTests | 65 | prodLike:final | Pass | 3/3 | — | 3 |
| AcWf43DefinitionGovernanceTests | 43 | prodLike:main | Pass | 6/6 | — | 6 |
| AcWf44InstanceIntegrityTests | 44 | prodLike:isolated | Pass | 5/5 | — | 11 |
| AcWf45AssetApprovalLoopTests | 45 | prodLike:isolated | Pass | 8/8 | — | 38 |
| AcWf46CrossServiceApprovalTests | 46 | prodLike:isolated | Pass | 9/9 | — | 31 |
| AcWf46PolicyOrphanTests | 46 | prodLike:s2s42 | Pass | 1/1 | — | 4 |
| AcceptanceCiScopeTests | 41 | lab:main | Pass | 18/18 | — | 5 |
| AcceptanceEvidenceSummaryTests | 41 | lab:main | Pass | 27/27 | — | 8 |
| AcceptanceIdentityPopulationTests | 41 | lab:main | Pass | 1/1 | — | 12 |
| AcceptanceV2CatalogTests | 41 | lab:main | Pass | 9/9 | — | 0 |

## 5. AC-01..37

What each now asserts is its row in `tests/acceptance/ac-ownership.json` (P2 rewrote AC-01..10, 15, 16, 19, 26..31, 37 and HCM-06-DSAR;
P1 replaced constant evidence in AC-11, 12, 14, 17, 35, 36 and the older classes; AC-17/18 marked legacy-contract only). AC-06's row
still says «an employee made for the run»: since the review it transfers a seeded law50 employee; the text is left for the next plan
(`tests/` is in the evidence's code tree). Status from the committed evidence (run 47919454105; PR #69's run 47861569936 and `main`'s run the same):

| AC | Owner | Proves claim | Status in main's run | What it asserts (ownership reason) |
|---|---|---|---|---|
| AC-01 | PLAN-65 | yes | Pass | PLAN-65: central-a sees both branches of agency A in the lookup, the list (searched by name), the details and the export (its ids equal agency A in hr_core_db), and agency B nowhere: 404 on lookup and details (the tenant wall; hr_core_db shows the row is agenc |
| AC-02 | PLAN-65 | yes | Pass | PLAN-65: br1-mgr sees BR1 and its department in the lookup, the details, the list and the export, whose ids equal the BR1 subtree read from hr_core_db (MaterializedPath, as the scope resolver); the BR2 employee is 403 (PLAN-52) and has no row in the export. |
| AC-03 | PLAN-65 | yes | Pass | PLAN-65: br1-mgr asking for a BR2 employee gets 403 on the lookup, the details and the Excel export of BR2, nothing listed or exported, no field leaked, and the gateway audit row of the refusal read from gateway_audit_db carries the tenant, the scope, the reas |
| AC-04 | PLAN-65 | yes | Pass | PLAN-65: another agency's employee id, guessed: 404 for central-a on lookup and details (tenant filter), 403 for br1-mgr (scope filter), absent from list and export, and zero rows under row security as hr_core_app with agency A's tenant (one with agency B's). |
| AC-05 | PLAN-65 | yes | Pass | PLAN-65: two scenarios, two keys. 05a: the platform administrator enters agency A only with a reason, reads it inside the session (200), and after the exit the access ends (404), also with a forged X-Tenant-ID and no session; the entry and the exit are in gate |
| AC-06 | PLAN-65 | yes | Pass | PLAN-65: a real transfer BR1 -> BR2 of an employee made for the run (HR.Movements: recorded and executed by a-movements, approved by another person); the saga Completed, HR.Core moved him (unit, employment records) and br1-mgr loses him (403) while br2-mgr gai |
| AC-07 | PLAN-65 | yes | Pass | PLAN-65: a pack and an agency unique to each run; the first apply makes the tenant, one recorded application and its org units (counted in hr_core_db), the second changes nothing; the dry run makes no tenant. |
| AC-08 | PLAN-65 | yes | Pass | PLAN-65: a new pre-migration orphan each run (the named SQL allowance), quarantined; its operation refused (409) until the resolution; hr_core_db before (platform tenant, entry open) and after (agency A, resolved AssignTenant) asserted, the API list before and |
| AC-09 | PLAN-65 | yes | Pass | PLAN-65 (D-V1-4): Shadow on Core.Recruitment (the production value) through the domain's call point, the requisition's submission: one ledger row read from hr_core_db (Core.Recruitment, SubmitForApproval, Shadow, agency A, no instance) and the request allowed  |
| AC-10 | PLAN-65 | yes | Pass | PLAN-65 (D-V1-4): Enforce on Core.Recruitment in the pol49 stage (PLAN-49's binding): agency A's override gets a Deny for one requisition, the author and an editor holding the approver's role are refused (403, four eyes), another approver publishes; the submis |
| AC-11 | PLAN-45 | yes | Pass | A real handover through the D-WF-2 chain on the pages a person uses, ending Active, with signatures and stage-skip blocked. |
| AC-12 | PLAN-59 | yes | Pass | Asserts on the prod-like stack, through the gateway, on a calculated and validated run of D-PAY-22's month (the first ended month with no live regular run and no closed attendance): the creator's approval is 403 (no approval role), a token holding conflicting  |
| AC-13 | PLAN-48 | yes | Pass | Asserts 120 parallel generations through the owning services in two tenants and three kinds (AssetTag; ServiceTransaction and ArchiveReference with two scopes each): every number unique within its tenant and prefixed, one issuance per number in its tenant in t |
| AC-14 | COD-G | no | NotRun | Not reproducible: it changes a fixed org unit on a fixed date (wave 2, as PLAN-48 says). |
| AC-15 | PLAN-65 | yes | Pass | PLAN-65: a real hire on the prod-like stack (the prod-like journey's path) and its correlation id traced through the gateway, HR.Core, HR.Contracts, Payroll and Auth.Directory, each hop asserted in C#. |
| AC-16 | PLAN-65 | yes | Pass | PLAN-65: one MessageId delivered twice: one inbox receipt and one Auth.Directory user, counted in auth_directory_db here, polled and read again after a window; new ids each run. |
| AC-17 | QA-G | no | NotRun | A drill of wave 2 (ops-drill, QA-G): not part of the Acceptance job. Its folder is a drill run of 2026-11-04, before the evidence model (no code tree, no source commit): it stays for history and the AC counts as NotRun (PLAN-65, rule 2). |
| AC-18 | QA-G | no | NotRun | A drill of wave 2 (ops-drill, QA-G): not part of the Acceptance job. Its folder is a drill run of 2026-11-04, before the evidence model (no code tree, no source commit): it stays for history and the AC counts as NotRun (PLAN-65, rule 2). |
| AC-19 | PLAN-65 | yes | Pass | PLAN-65: the read model's fingerprint read from analytics_db after the injected drift (the named SQL allowance), after the live reconciliation and after the second run, asserted beside the API's answers. |
| AC-20 | PLAN-38 | no | Pass | Required on the prod-like stack since PLAN-65 (group v1): it proves that the per-service PostgreSQL roles cannot CONNECT across databases, with a refused planted connect. The services of that stack still connect as its administrator, so the claim (each running |
| AC-21 | PLAN-59 | yes | Pass | Asserts on the prod-like stack, by its script and with no SQL write: a run of AC-21's own month (2024-01..06, from the months' registry) is calculated, cancelled through the API (which frees the period and every input), calculated again, and both runs' lines a |
| AC-22 | QA-G | no | NotRun | A drill of wave 2 (ops-drill): not part of the Acceptance job, because it kills Payroll on a shared stack. Proved on the prod-like stack by PLAN-59, outside CI: its script writes no SQL, takes its own month (2024-07..12) and cancels its run through the API. |
| AC-23 | PLAN-59 | yes | Pass | Asserts on the prod-like stack: a frozen run of two months the registry's current+2 rule gives refuses a salary change's approval (409 naming the month), keeps its line, and refuses recalculation; the next month's run computes while the request stays pending.  |
| AC-24 | PLAN-58 | no | Pass | Rewritten by PLAN-58 on the one payment path: a partial disbursement is a funding decision on the posted batch (60%), sent by the poster with one bank file whose control total is the sent orders, the rest arrears; a decision before the posting is 400, partial- |
| AC-25 | PLAN-58 | no | Pass | Rewritten by PLAN-58: a fraud hold holds its employee's order and the others are sent. Two employees paid into one account raise FR-04 and are held, a third is sent; each release is a request by one approver decided by another from his own session (the request |
| AC-26 | PLAN-65 | yes | Pass | PLAN-65: the number protected at rest and its hash (hr_core_db), full for HR and masked for the branch manager on the search and the real details page, and each check of the PII scan asserted. |
| AC-27 | PLAN-65 | yes | Pass | PLAN-65: a new DSAR access request each run, gates before any parsing, every source collected, no number in the clear, and the stored request read from compliance_db (Fulfilled, completed, holding the package hash). |
| AC-28 | PLAN-65 | yes | Pass | PLAN-65: a clean file and the EICAR file uploaded through the gateway: Clean and downloadable, Infected and refused (409); the verdicts read from file_storage_db. |
| AC-29 | PLAN-65 | yes | Pass | PLAN-65: the presigned link is the owner's only (another user 404), lives at most five minutes, and is used: it serves the file within its lifetime and answers 403 after its expiry; the access log read from file_storage_db. |
| AC-30 | PLAN-65 | yes | Pass | PLAN-65: a reference with the scope is added (200, +1 in file_storage_db); svc-payroll, holding no File.Storage scope and so no token File.Storage accepts, is refused (401) and the count is unchanged. |
| AC-31 | PLAN-65 | yes | Pass | PLAN-65: a forged post (Id, TenantId, CreatedAt, ApprovedBy) answers 302 and admin_db holds a server id, agency A, a creation time of now, the maker as creator, and no approver column; agency B cannot see the row. |
| AC-32 | PLAN-52 | yes | Pass | Checks the logistics scope on live data. |
| AC-33 | PLAN-45 | yes | Pass | A privileged loss through both steps: the asset ends Lost, with its settlement and both snapshots. |
| AC-34 | QA-G | no | NotRun | Contract text only, no drill result and no samples; the drill is wave 2. |
| AC-35 | QA-G | no | NotRun | A drill of wave 2 (ops-drill): not part of the Acceptance job. |
| AC-36 | QA-G | no | NotRun | Contract text only, no drill result and no samples; the drill is wave 2. |
| AC-37 | PLAN-65 | yes | Pass | PLAN-65: br1-mgr's lookup answers 200, its gateway audit row is read by the correlation id, and the rebuilt journey holds that row by its id, path and status, with br1-mgr's tenant and scope. |

Summary totals: {"total": 103, "proven": 84, "passedNotProving": 5, "stale": 6, "incomplete": 0, "notRun": 8, "fail": 0, "blocked": 0}; source ci, run 47877645784.

## 6. The guards and their negative tests
- `AcceptanceSkipPatternArchitectureTests`:
  - (a) `Evidence_values_come_from_what_the_test_read` — no literal true/false and no fixed seed id (also through `ToString(…)`) in
    `WriteDbChecks`, `WriteScenarioDbChecks`, `WriteAfter`, `WriteAudit`, `Checks`; a bare variable is read at its nearest
    declaration. Planted: `testdata/qa/false-evidence/ConstantDbCheckSample.cs.txt` (7 hits, the honest lines none).
  - (b) `No_test_project_asserts_a_tautology` — `|| true`, `true || x` (not `== true || x`), `x | true`, `|| …Status == 200`,
    `|| Status is >= 200 and < 500`, `Consumed || Published` both ways, over every test project, C# code only. Planted:
    `TautologySample.cs.txt` (7 hits; a shell string and a comment none).
  - (c) the required attribute matches `ci-scope.json` (E2E journeys exempt; excluded classes may carry it).
  - (d) every acceptance class carries `Plan` and, for plans 34..65, `Wave 1`.
- `AcceptanceScriptSqlWriteTests` — no INSERT/UPDATE (aliased too)/DELETE/TRUNCATE in `scripts/**/acceptance-*.ps1` beyond
  `tests/acceptance/sql-write-allowlist.json`: SQLW-AC08-ORPHAN-INSERT (AC-08's orphan, a row the product refuses by design),
  SQLW-AC19-DRIFT-UPDATE (AC-19's injected drift), SQLW-VERIFY-BREAKDOWN-TEMP and SQLW-VERIFY-REFERENCES-TEMP (temporary tables);
  owner PLAN-65, review by 2027-01-28, dated obligation QA-ACCEPTANCE-SQL-WRITES. Stale entries fail. Planted:
  `acceptance-planted-sql-write.ps1.txt` (UPDATE, DELETE, aliased UPDATE; its comments none).
- `V1DocTruthValidatorTests` and `V1DocTruthFalseEvidenceTests`, `V1DocTruthThesisSyncTests` (below).

## 7. The CI
- `tests/acceptance/ci-scope.json`: groups `v1` (Ac01–07, 09, 13, 15, 16, 19, 20, 26–33, 37, AcHcm06) and `v1-quarantine` (Ac08,
  last: its assign-tenants touches every platform-tenant row), AC-10 in `pol49`, the closure in `final`; stage job `prodlike-v1`
  (`repeat: true`), which `prodlike-final` waits for.
- `scripts/ci/acceptance-job.ps1`: `-SkipStackUp` (the running stack, kept up), `-Repeat` (second pass beside the first:
  `<stage>-repeat.trx`, `repeat/<part>-<group>/`).
- `AcV1Wave1ClosureTests` (AC-V1-65a, c, g); two bugs found by the local final run and fixed (the repeat's evidence read in the
  repeated stage's folder; its own group's folders left to the guard).
- «Doc truth (V1)» after the guards; the test-count registry generated by CI (sourceSha, ciRun) and uploaded with the test results.
- `prodlike-v1`'s limit: 30 minutes, from PR #69's first run (19 min 56 s for the stack and both passes; QA-066: about 1.5 times).
- Finding for QA: `prodlike-settlement`'s 25-minute limit (PLAN-64's) leaves no room for a slow image download (main's first attempt:
  16 minutes downloading, cancelled at 25).

## 8. The documents

- **Scope:** `docs/qa/v1-card-scope.json` — 37 cards and 74 documents (46 UAT packs); `scripts/v1-doc-truth-validate.ps1` PASS on it,
  in CI as «Doc truth (V1)»; `-ReportOnly -All` reports the rest of the backlog.
- **The cards in scope, before and after** (no signature written; the evidence and run lines of the 16 cards whose ACs pass were added
  from run 47919454105):

| Card | File | Before (origin/main) | After (PLAN-65) | Awaited ACs |
|---|---|---|---|---|
| QA-002 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | Done | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC يقيس استراتيجية التغطية المبنية على المخاطر؛ بوابة التغطية (Coverage gate) قياس في CI لا اختبار قبول | — |
| QA-003 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-INT-37` و`AC-MSG-40` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-INT-37, AC-MSG-40 |
| QA-004 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-15` و`AC-SEP-60` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-15, AC-SEP-60 |
| FUN-001 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-15` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-15 |
| FUN-002 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-SEP-60`، `AC-SEP-61`، `AC-SEP-62`، `AC-SEP-63` و`AC-SEP-64` من تشغيل Acceptance على `ma | AC-SEP-60, AC-SEP-61, AC-SEP-62, AC-SEP-63, AC-SEP-64 |
| FUN-003 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | **Done** | Blocked — لا دليل حي (PLAN-65، D-V1-1): AC-06 وAC-IAM-50 يثبتان النقل وحده؛ الانتداب والإعارة والترفيع بلا AC حي | — |
| FUN-004 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | **Done** | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي للصحة والتدريب والالتزام | — |
| FUN-005 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | **Done** | Blocked — لا دليل حي (PLAN-65، D-V1-1): AC-WF-45 وAC-33 (العهدة والفقد) وAC-SEP-62 (قطع الوصول) تثبت أجزاء؛ دورة الهوية وتقنية المعلومات كاملة بلا AC  | — |
| FUN-006 | `04-P3-QUALITY-GOVERNANCE-FUNCTIONS.md` | **Done** | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي للأرشيف والتحليلات والتقارير (AC-13 يثبت الترقيم وحده) | — |
| WF-001 | `09-NATIONAL-FUNCTIONAL-CAPABILITIES.md` | Done (configurable workflow engine with version pinning) | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-WF-43` و`AC-WF-44` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-WF-43, AC-WF-44 |
| WF-002 | `09-NATIONAL-FUNCTIONAL-CAPABILITIES.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-WF-23` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-WF-23 |
| IAM-001 | `01-P0-RELEASE-BLOCKERS.md` | Done (JWT validation hardened, realm rebuild checklist, prod | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-OPS-39` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-OPS-39 |
| IAM-002 | `01-P0-RELEASE-BLOCKERS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-01`، `AC-02`، `AC-03`، `AC-04`، `AC-05` و`AC-06` من تشغيل Acceptance على `main`، ثم توق | AC-01, AC-02, AC-03, AC-04, AC-05, AC-06 |
| IAM-003 | `02-P1-PLATFORM-INTEGRITY.md` | Done (إغلاق متقاطع مع QA-004) | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-WF-43`، `AC-WF-44`، `AC-WF-45` و`AC-WF-46` من تشغيل Acceptance على `main`، ثم توقيع مال | AC-WF-43, AC-WF-44, AC-WF-45, AC-WF-46 |
| IAM-004 | `02-P1-PLATFORM-INTEGRITY.md` | Done (قصص A–F) | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-S2S-42` و`AC-30` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-S2S-42, AC-30 |
| PROD-001 | `07-NATIONAL-PRODUCT-MIGRATION-INTEGRATION.md` | Done (production policy-platform binding) | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-POL-47`، `AC-POL-49` و`AC-10` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V | AC-POL-47, AC-POL-49, AC-10 |
| PAY-001 | `01-P0-RELEASE-BLOCKERS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-PAY-56`، `AC-PAY-58` و`AC-PAY-59` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج  | AC-PAY-56, AC-PAY-58, AC-PAY-59 |
| PAY-003 | `02-P1-PLATFORM-INTEGRITY.md` | Done (قصص A–D) | Blocked — لا دليل حي (PLAN-65، D-V1-1): الاستئناف بعد إيقاف Payroll تمرين من الموجة 2 (AC-22، ops-drill) خارج مهمة Acceptance | — |
| PAY-004 | `15-SUPPLEMENTAL-GAP-CARDS.md` | (no status line) | Blocked — لا دليل حي (PLAN-65، D-V1-1): AC-24 على مختبر lab ولا يثبت الادعاء (provesClaim=false)؛ تسوية المتأخرات ودفعها = الموجة 2 (PAY-I). (لم يكن ل | — |
| FRD-001 | `15-SUPPLEMENTAL-GAP-CARDS.md` | (no status line) | Blocked — لا دليل حي (PLAN-65، D-V1-1): AC-25 على مختبر lab ولا يثبت الادعاء (provesClaim=false). (لم يكن للبطاقة سطر حالة.) | — |
| SYR-005 | `13-SYRIA-PRODUCTION-CARDS.md` | Done (Decree 67/68 wage/compensation/tax rule pack structure | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-PAY-54` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-PAY-54 |
| SYR-006 | `13-SYRIA-PRODUCTION-CARDS.md` | Done (GOSI/GOIP jurisdiction map; contribution rates; benefi | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي للتأمينات الاجتماعية والمعاشات | — |
| DOM-001 | `01-P0-RELEASE-BLOCKERS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-SEP-60` و`AC-SEP-63` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-SEP-60, AC-SEP-63 |
| INT-001 | `01-P0-RELEASE-BLOCKERS.md` | Done | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-MSG-40` و`AC-16` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-MSG-40, AC-16 |
| INT-003 | `02-P1-PLATFORM-INTEGRITY.md` | Done (قصص A–E) | Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-06` و`AC-SEP-63` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3) | AC-06, AC-SEP-63 |
| DEP-001 | `01-P0-RELEASE-BLOCKERS.md` | Done (بوابة OPS-001-A) | Blocked — لا دليل حي (PLAN-65، D-V1-1): النشر من الصورة المبنية يُثبت بفحوص الخادم (AC-OPS-36، عبر SSH) لا في تشغيل Acceptance على main | — |
| SEC-001 | `01-P0-RELEASE-BLOCKERS.md` | Done | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي؛ Sec001PortScanTests تعابير على نص YAML لا فحص منافذ | — |
| SEC-004 | `01-P0-RELEASE-BLOCKERS.md` | Done | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي لتدوير الأسرار وتأمين MinIO | — |
| OPS-001 | `03-P2-SCALE-AND-RELIABILITY.md` | Done (قصص A–E) | Blocked — لا دليل حي (PLAN-65، D-V1-1): تمارين التوافر = الموجة 2 (AC-34/35/36 لا تثبت الادعاء) | — |
| OPS-002 | `03-P2-SCALE-AND-RELIABILITY.md` | Done (قصص A–E) | Blocked — لا دليل حي (PLAN-65، D-V1-1): تمارين التوافر = الموجة 2 (AC-34/35/36 لا تثبت الادعاء) | — |
| OPS-003 | `03-P2-SCALE-AND-RELIABILITY.md` | Done (قصص A–E) | Blocked — لا دليل حي (PLAN-65، D-V1-1): اختبار الاستعادة تمرين من الموجة 2 (AC-35 لا يثبت الادعاء) | — |
| OPS-004 | `03-P2-SCALE-AND-RELIABILITY.md` | Done (قصص A–E) | Blocked — لا دليل حي (PLAN-65، D-V1-1): تمارين DR وRTO/RPO = الموجة 2 (AC-34/36 نص عقد لا تمرين) | — |
| OPS-005 | `03-P2-SCALE-AND-RELIABILITY.md` | Done (قصص A–E) | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي لـ IaC وإدارة الإعداد | — |
| OBS-001 | `03-P2-SCALE-AND-RELIABILITY.md` | Done (قصص A–E) | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي للقياس عن بعد | — |
| OBS-002 | `03-P2-SCALE-AND-RELIABILITY.md` | Done (قصص A–E) | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي لـ SLI/SLO والتنبيهات | — |
| NFR-001 | `03-P2-SCALE-AND-RELIABILITY.md` | Done | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي للحمل والإجهاد (الموجة 2) | — |
| NFR-002 | `03-P2-SCALE-AND-RELIABILITY.md` | Done | Blocked — لا دليل حي (PLAN-65، D-V1-1): لا AC حي للفشل والفوضى (الموجة 2) | — |

  After P9 the 16 cards with ACs read «Blocked — بانتظار توقيع مالك المنتج (D-V1-3)» with «الدليل الحي» and «تشغيل CI 47919454105»;
  the 21 others «Blocked — لا دليل حي» with what is missing.
- **UAT packs:** the 46 in scope are «Template — قالب لم يوقَّع بعد (D-V1-2، PLAN-65)» with how the owner signs; 15 readiness rows
  («UAT ReadyForSign-off | Yes») now say «UAT pack signed | No — Template until the product owner signs it»; every other unsigned
  «ReadyForSign-off» in the backlog, ADRs and verification documents corrected; the gap studies' quotations (in guillemets) kept.
- **Per gap:** G-QA-13 (QA_COVERAGE with run 47636563212's gate 93.9%, QA_E2E's command with `--profile full-stack` and «47 cases: one
  real journey and 46 surface checks», 05-TRACEABILITY's rows, the test-count registry generated by CI); G-WF-13 (WF-001's scope as the
  engine is, `CreateViaEngineOrLegacy` out, WF_002's `[x]` on what the inbox does); G-POL-16 (one state for the live engine, the matrix's;
  the text-only guards not cited); G-IAM-17 (the org-scope filter of PLAN-52, no phantom E2E class, the trust inventory); G-PAY-22
  (PAY-001's `[x]` tied to AC-PAY-56/58/59, PAY_004 on the used entity, FRD-001's hold rules marked, PLAN-10's line updated); G-SEP-19
  (HR.Health and the pending requests in the separation matrix); G-OPS-16 (the port-scan test and the staging page for what they are).
  The eight «الحالة» lines say «عولجت» with the run.
- **The thesis register:** 15 capabilities «منفذ ومتحقق» from fresh Passes that prove their claims (CAP-TEN-01, ONB-01, TEN-03, POL-01,
  POL-02, WF-01, WF-02, COD-01, INT-01, TEN-02, PAY-01, PRV-01, FILE-01, FILE-02, LOG-02); not written: CAP-TEN-05 and DB-01 (AC-20 does
  not prove its claim), PAY-04/05/06 (AC-24/25 likewise), ORG-02, PAY-02, OPS-01, PDF-01 (wave-2 ACs not run).

## 9. Product defects found by the hardened tests
| AC | Defect | Owner | State |
|---|---|---|---|
| AC-05 | a platform admin outside a session read an agency's employee by sending `X-Tenant-ID` | TEN/IAM | fixed (`ForwardResolvedTenant`, `GatewayTenantHeaderForwardingTests`) |
| AC-03 | a module's org-scope denial audited at the gateway without reason, resource type, id | IAM-002 | fixed (response headers taken and stripped by the gateway, `OrgScopeDenialHeadersTests`) |
| AC-15 | HR.Core, HR.Contracts and Payroll never printed the correlation id | OBS-001 | fixed (console/file template, `SerilogCorrelationTemplateTests`) |
| AC-29 | the Local file provider's links neither served nor expired | FILE-002 | fixed (`LocalFileLinkSigner`, `GET api/files/links/{token}`, `LocalFileLinkSignerTests`) |
| AC-06 | no screen classifies the regime of an employee created on HR.Core's form (no exception opens for him) | HCM/SYR, wave 2 | recorded; AC-06 transfers a seeded law50 employee |
| (review) | a caller with no tenant claim who is not a platform admin still gets the client's `X-Tenant-ID` resolved by the gateway | TEN/IAM, wave 2 | recorded |
| (review) | the File.Storage link token appears in the gateway audit's `Path` (valid 5 minutes at most) | FILE, wave 2 | recorded |

## 10. AC-V1-65a..h

| Scenario | What proves it | Result |
|---|---|---|
| a — every required class Pass on `main`'s run, the evidence of this run | `AcV1Wave1ClosureTests.V1_65a` in `prodlike-final` of `main`'s run, and the merge's guard | **Pass** (47877645784 attempt 2; also PR #69's runs and PR #70's run 47919454105, the evidence of record) |
| a (negative) — a planted failed required scenario turns the job red and the summary names it with its owner | local lab stack, `ACCEPTANCE_SIMULATE_MISSING=Ac25FraudHoldTests.Fraud_hold_blocks_pay_until_four_eyes_release`: job FAIL, guard names it, the summary's AC-25 row with owner PLAN-58 (`artifacts/plan65/p5/negative-65a-summary.md`) | Pass (local, 05:46Z) |
| b — AC-01..37 required Pass; AC-06's transfer moves visibility; AC-02's refusal for a BR2 employee and no row in the export | `prodlike-v1` of `main`'s run (AC-02 asserts BR2 details 403 and the export = BR1's subtree) | **Pass** |
| c — two passes on one stack, the same results | `prodlike-v1` (`repeat: true`) in CI, read by `V1_65c`; locally the whole prod-like run with `-Repeat` (differences: the payroll classes that take their stack's months once) | **Pass** (V1_65c in CI: 24 classes, both passes, the evidence compared); local Pass |
| d — the guards green on the repository, red on the planted files | `AcceptanceSkipPatternArchitectureTests`, `AcceptanceScriptSqlWriteTests` (unit suite) | Pass |
| e — `v1-doc-truth-validate.ps1` PASS on the scope, exit 1 on the planted Done card and ReadyForSign-off pack | «Doc truth (V1)» in CI; `V1DocTruthValidatorTests` | Pass |
| f — no reference to `SharedKernel/Payroll/ArrearsLedgerEntry`; `PAY_004_ARREARS.md` names the used entity | `V1DocTruthFalseEvidenceTests` | Pass |
| g — the register written only from a fresh Pass; a Stale folder writes nothing | `V1DocTruthThesisSyncTests`; `V1_65g` on `main`'s run; the sync's `-Apply` in the evidence PR | **Pass** (15 rows written) |
| h — AC-09 Shadow, AC-10 Enforce through the domain | AC-09 in `prodlike-v1`, AC-10 in `prodlike-policy` of `main`'s run | **Pass** |

## 11. Results

- **Unit 7917, architecture 444, integration in-memory 718 (+4 skipped), Testcontainers 369 (+1 skipped)** — the fresh-clone run of the
  tested commit; the same suites green in PR #69's and `main`'s runs.
- **Acceptance:** every stage green in PR #69's two runs, in `main`'s run and in PR #70's run; the evidence of record: run **47919454105**
  (https://github.com/omardefdev/HRManagement/actions/runs/47919454105, artifact `acceptance-evidence`), committed in the evidence PR;
  PR #69's run 47861569936 the same;
  `main`'s run **47877645784** (https://github.com/omardefdev/HRManagement/actions/runs/47877645784) the same: 103 rows, 84 proven, 5
  passed not proving, 6 stale (server-check folders CI does not run), 8 not run (AC-14, 17, 18, 22, 34, 35, 36 — wave 2; HCM-01 — no
  writer), no Fail, no Blocked; AC-V1-65 Pass.
- **Local:** every stage on its own fresh stack (P5), the v1 group twice on one stack, AC-V1-65a's negative.

## 12. The server

- **Before:** `0f59b5c63236`, 16 service containers healthy, 43 GB free; backup `/opt/hrm/backups/pre-plan65-20261207T144713Z` (700,
  files 600; `pg_dumpall.sql` 118,645,417 bytes, 17 `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified).
- **After:** `59015cd07ac0` deployed 15:04:17Z → 15:14:42Z (up 237 s, bootstrap 103 s, Keycloak reconcile 45 s with 0 changes, healthy 7 s
  after); smoke 50 pass, 0 fail, 1 warn (the client-side port check, as before); the picture: every Payroll and other checksum and count
  unchanged, only the tag and the disk (+5 GB images, 37 GB free).
- **Rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `0f59b5c63236` from GHCR; harmless (no schema, no message change); not used.
- **After the server checks (20:5xZ), the picture moved — by the older checks themselves, not the release.** Against the picture taken
  right after the deploy: PayrollRuns 34 → 36 and SalaryLines 6375 → 6800 (the checks' own test months), PayrollAdjustments 136 → 139,
  EmployeeBankAccounts 469 → 473 (the checks' CHK55 accounts), PayrollConfigurations 18 → 19 (the CHK54 import), dual-control requests
  9 → 10, PolicyTemplateVersions 93 → 97, TransferRequests 76 → 78, SeparationRecords 35 → 37 (both cancelled), leave balances changed,
  policy ledger 309 → 324. PaymentBatches, PaymentOrders, the pay profiles, the settlements and the deductions did not change: no money
  moved. P-13 says the checks never request, import or change anything; the older checks (PLAN-53..64) do, by design — recorded for
  OPS/QA (make them read-only or confine their writes). Their stored picture values (`PAY059_VPS_*`, `SEP060_VPS_*`) must be refreshed
  before the next deploy's picture checks.
- **Every server check** (PLAN-64's 5, then the 100 older, each alone; the failures rerun alone; 99/105 pass; the 6 not passing are environment or demo-data items, none from this release (no schema, message or data change; the picture unchanged)):

| # | Check | Result | Seconds | Note |
|---:|---|---|---:|---|
| 1 | AC_SEP_64_vps_the_release_runs_with_the_two_SEP064_migrations | Pass | 49 |  |
| 2 | AC_SEP_64_vps_the_migrations_data_steps_changed_what_P0_predicted_and_FORCE_is_back | Pass | 97 | rerun alone: Passed (101 s); first run: a CHK54 version an older check imported after PLAN-64 held its pack's 6 rules; the expectation corrected (`b4d189f6`) |
| 3 | AC_SEP_64_vps_each_regime_and_type_finds_its_rule_in_the_version_governing_today | Pass | 110 |  |
| 4 | AC_SEP_64_vps_the_legacy_settlements_are_read_only_and_no_settlement_is_typed_or_marked_paid | Pass | 35 |  |
| 5 | AC_SEP_64_vps_the_legacy_report_lists_the_older_settlements_for_the_owner | Pass | 34 |  |
| 6 | Server_realm_has_every_matrix_client_and_the_sync_is_idempotent | Fail | 133 | rerun alone: Failed (111 s); environment: kcadm inside the demo Keycloak container (1 GiB limit) fails with no output; the reconcile half (0 changes) passes; not run a third time (it can restart Keycloak) — owner OPS/INT: kcadm in a sibling container |
| 7 | Server_services_log_the_repository_legal_pack_fingerprint | Pass | 23 |  |
| 8 | Server_smoke_with_mandatory_wiring_is_green | Pass | 58 |  |
| 9 | AC_CAREERS_REF_vps_a_portal_refusal_reaches_the_visitor_through_the_gateway_and_nothing_is_written | Pass | 87 |  |
| 10 | AC_IAM_50_vps_a_delegate_approves_a_transfer_on_behalf_and_is_refused_after_the_revocation | Pass | 129 |  |
| 11 | AC_IAM_50_vps_a_delegate_approves_step_two_of_a_requisition_on_behalf | Pass | 119 |  |
| 12 | AC_IAM_50_vps_the_approver_reaches_the_movements_and_the_creator_role_does_not_approve | Pass | 75 |  |
| 13 | AC_IAM_50_vps_the_migrations_ran_and_the_old_rows_are_revoked | Pass | 49 |  |
| 14 | AC_IAM_51_vps_demo_mode_keeps_hr_admin_on_the_payroll_and_clinical_policies | Pass | 54 |  |
| 15 | AC_IAM_51_vps_onboarding_is_the_platforms_and_apply_file_is_gone | Pass | 17 |  |
| 16 | AC_IAM_51_vps_self_service_is_closed_to_everything_but_its_own_controllers | Pass | 118 |  |
| 17 | AC_IAM_51_vps_the_audit_is_for_its_owners_with_their_own_agencys_rows | Pass | 80 |  |
| 18 | AC_IAM_52_vps_the_branch_manager_carries_his_scope_and_the_migration_ran | Pass | 65 |  |
| 19 | AC_IAM_52_vps_the_branch_manager_stays_in_his_branch_on_the_hr_core_and_logistics_screens | Pass | 258 |  |
| 20 | AC_IAM_52_vps_transfers_reach_hr_health_and_the_directory_sync_is_as_recorded | Pass | 41 |  |
| 21 | AC_IAM_52_vps_workflow_instances_and_the_hire_wizard_stay_in_his_branch | Pass | 82 |  |
| 22 | AC_IAM_53_vps_a_grade_change_is_requested_and_rejected_and_a_grade_in_use_is_not_deleted | Pass | 163 |  |
| 23 | AC_IAM_53_vps_a_salary_change_is_requested_scheduled_and_cancelled_and_no_pay_profile_changes | Pass | 209 |  |
| 24 | AC_IAM_53_vps_the_migration_ran_and_each_payroll_role_writes_only_what_the_mapping_gives | Pass | 194 |  |
| 25 | AC_IAM_53_vps_the_salary_and_reference_change_screens_open_in_arabic_under_one_policy_with_no_violation | Fail | 395 | rerun alone: Failed (95 s); environment: this machine's network (navigation timeout; then a Chrome error page at sign-in) |
| 26 | AC_LVA_57_vps_a_small_unit_closes_a_past_month_and_payroll_receives_each_summary | Pass | 306 |  |
| 27 | AC_LVA_57_vps_the_attendance_screens_open_in_arabic_under_the_enforced_policy_with_names | Pass | 467 |  |
| 28 | AC_LVA_57_vps_the_gate_reads_a_demo_run_and_the_receipts_without_changing_anything | Pass | 110 |  |
| 29 | AC_LVA_57_vps_two_corrections_cancel_each_other_and_the_requester_does_not_approve_his_own | Pass | 410 |  |
| 30 | AC_MSG_40_vps_no_unsaved_outbox_message_and_no_new_error_message | Pass | 122 |  |
| 31 | AC_MSG_40_vps_outbox_tables_migrated_by_the_bootstrap_and_only_mq_users_connected | Pass | 58 |  |
| 32 | AC_MSG_40_vps_replay_dry_run_changes_nothing_and_reports_counts | Pass | 36 |  |
| 33 | AC_OPS_36a_Boots_from_the_registry_with_every_container_healthy | Pass | 42 |  |
| 34 | AC_OPS_36b_Sign_in_over_tls_shows_the_modules | Pass | 47 |  |
| 35 | AC_OPS_36c_Only_443_is_open_with_a_valid_certificate | Pass | 21 |  |
| 36 | AC_OPS_36d_Gateway_audit_records_the_address_caddy_saw | Pass | 36 |  |
| 37 | AC_OPS_36e_A_demo_room_behind_one_address_is_not_throttled | Pass | 90 |  |
| 38 | AC_OPS_36f_Placeholder_or_short_secret_stops_the_service | Pass | 61 |  |
| 39 | AC_OPS_36g_File_upload_through_the_gateway_and_no_proof_403 | Pass | 24 |  |
| 40 | AC_OPS_36h_Memory_stays_within_the_budget | Pass | 40 |  |
| 41 | AC_OPS_36i_Seq_receives_every_service_and_telemetry_is_off | Pass | 216 |  |
| 42 | AC_OPS_36k_Header_shows_the_organization_and_the_demo_banner_and_license_spares_health | Pass | 63 |  |
| 43 | AC_OPS_38_vps_leave_approval_and_id_card_creation_work_on_the_demo_server | Fail | 24 | rerun alone: Failed (32 s); demo data: no employee left with an Annual 2027 balance of 10 days and no leave on 2027-01-03..05 — owner OPS |
| 44 | AC_OPS_39_vps_e_Keycloak_on_its_own_role_with_the_production_security_settings | Pass | 78 |  |
| 45 | AC_OPS_39_vps_f_A_protected_national_id_shows_after_recreating_every_service | Pass | 337 |  |
| 46 | AC_PAY_54_vps_a_manual_allowance_waits_its_author_cannot_approve_it_and_the_approver_rejects_it | Pass | 109 |  |
| 47 | AC_PAY_54_vps_the_framework_and_manual_input_screens_open_in_arabic_under_one_policy_with_no_violation | Pass | 169 |  |
| 48 | AC_PAY_54_vps_three_people_take_a_version_to_attested_and_it_is_not_published_into_a_posted_month | Pass | 162 |  |
| 49 | AC_PAY_55_vps_an_account_is_registered_by_one_person_verified_by_another_and_then_retired | Pass | 160 |  |
| 50 | AC_PAY_55_vps_a_second_account_is_not_verified_by_its_registrar_and_the_approver_rejects_it | Pass | 131 |  |
| 51 | AC_PAY_55_vps_the_bank_account_screens_open_in_arabic_under_one_policy_with_the_number_masked | Pass | 731 |  |
| 52 | AC_PAY_55_vps_the_readiness_report_of_an_existing_run_lists_every_line_as_without_an_account | Pass | 62 |  |
| 53 | AC_PAY_56_vps_a_reversal_request_on_a_posted_run_is_not_decided_by_its_requester_and_the_approver_rejects_it | Pass | 214 |  |
| 54 | AC_PAY_56_vps_a_run_of_the_checks_is_rejected_and_reopened_then_cancelled_and_its_inputs_are_free_again | Pass | 309 |  |
| 55 | AC_PAY_56_vps_a_validation_does_not_bring_the_demos_approved_run_back | Pass | 101 |  |
| 56 | AC_PAY_56_vps_the_runs_screens_open_in_arabic_under_the_enforced_policy_with_names_and_the_payslip_shows_the_adjustments | Pass | 572 |  |
| 57 | AC_PAY_58_vps_an_arrears_adjustment_is_a_request_the_approver_rejects_and_the_entry_is_as_it_was | Pass | 99 |  |
| 58 | AC_PAY_58_vps_hradmin_is_refused_every_financial_act_with_the_conflict_named_and_audited_and_nothing_changes | Pass | 211 |  |
| 59 | AC_PAY_58_vps_the_new_screens_open_in_arabic_under_the_csp_and_the_holds_pages_ask_for_no_approver | Pass | 358 |  |
| 60 | AC_PAY_58_vps_the_partial_disbursement_and_the_treasury_exports_are_gone | Pass | 135 |  |
| 61 | AC_PAY_59_vps_a_demo_batch_answers_its_orders_without_an_account_number | Pass | 56 |  |
| 62 | AC_PAY_59_vps_a_demo_run_answers_its_revision_approvals_and_batch | Pass | 60 |  |
| 63 | AC_PAY_59_vps_the_release_runs_every_container_is_healthy_and_no_payroll_migration_is_pending | Pass | 23 |  |
| 64 | AC_POL_47_vps_a_four_eyes_publication_and_a_rollback_that_leave_the_rules_as_they_were | Pass | 328 |  |
| 65 | AC_POL_47_vps_the_migration_the_trigger_the_change_sets_and_unchanged_published_versions | Fail | 82 | known since PLAN-61: its stored fingerprint file went with the Windows machine |
| 66 | AC_POL_49_vps_a_leave_and_an_establishment_change_each_leave_a_Shadow_ledger_row | Pass | 450 |  |
| 67 | AC_POL_49_vps_every_governed_domain_has_Shadow_rows_since_the_deploy_and_the_page_shows_the_scope | Pass | 88 |  |
| 68 | AC_POL_49_vps_the_migration_the_sets_the_retired_templates_and_the_modes | Fail | 46 | known since PLAN-61: drafts left by PLAN-59's checks |
| 69 | AC_SEP_60_vps_a_resignation_reaches_Approved_through_HR_Cores_inbox_and_is_cancelled_with_its_reason | Pass | 345 |  |
| 70 | AC_SEP_60_vps_the_release_runs_every_container_is_healthy_and_SEP060_is_the_last_contracts_migration | Pass | 49 |  |
| 71 | AC_SEP_60_vps_the_two_chains_are_published_with_their_steps_and_distinct_approvers | Pass | 16 |  |
| 72 | AC_SEP_61_vps_a_resignation_is_drafted_with_its_notice_and_letter_then_cancelled_with_its_reason | Pass | 201 |  |
| 73 | AC_SEP_61_vps_the_catalog_answers_and_a_wrong_type_a_short_notice_and_a_terminal_edit_are_refused_with_nothing_created | Pass | 230 |  |
| 74 | AC_SEP_61_vps_the_migrations_cancelled_what_the_picture_predicts_and_left_the_columns_the_index_and_FORCE | Pass | 110 |  |
| 75 | AC_SEP_61_vps_the_profiles_a_dismissal_closed_are_listed_read_only_for_the_owner | Pass | 15 |  |
| 76 | AC_SEP_61_vps_the_release_runs_both_SEP061_migrations_are_applied_and_the_v2_pack_is_loaded | Pass | 72 |  |
| 77 | AC_TEN_48_vps_national_read_upgrade_counters_and_code_policies | Pass | 209 |  |
| 78 | AC_UX_67_vps_a_destructive_form_asks_first_and_the_reviewers_comments_reach_the_record | Pass | 169 | rerun alone: Passed (152 s); first run: navigation timeout (network) |
| 79 | AC_UX_67_vps_after_the_suites_the_registry_names_the_users_and_no_public_residue_is_left | Pass | 45 |  |
| 80 | AC_UX_67_vps_close_the_public_postings_of_the_server_checks | Pass | 48 |  |
| 81 | AC_UX_67_vps_every_key_page_carries_one_policy_and_raises_no_violation | Fail | 1203 | rerun alone: Failed (1203 s); environment: the browser tour hung for the 20-minute limit twice from this machine (as noted since PLAN-64) |
| 82 | AC_UX_67_vps_the_policy_page_reads_in_arabic_with_sentences_and_damascus_times | Pass | 227 |  |
| 83 | AC_UX_67_vps_the_portal_is_styled_at_careers_and_the_module_root_opens_the_dashboard | Pass | 76 |  |
| 84 | AC_WF_43_vps_a_user_cannot_start_and_a_recruitment_approval_still_works | Pass | 100 |  |
| 85 | AC_WF_43_vps_definitions_are_backfilled_reported_and_the_realm_has_the_role | Pass | 55 |  |
| 86 | AC_WF_44_vps_the_job_runs_the_metric_is_there_and_the_dry_run_lists_nothing_to_apply | Pass | 39 |  |
| 87 | AC_WF_44_vps_the_migration_applied_and_row_security_is_still_forced | Pass | 44 |  |
| 88 | AC_WF_44_vps_two_approvals_at_once_end_with_one_decision_and_one_conflict_message | Pass | 256 |  |
| 89 | AC_WF_45_vps_custody_loss_and_withdrawal_through_the_chain | Pass | 284 |  |
| 90 | AC_WF_45_vps_the_job_runs_and_its_metrics_exist | Pass | 33 |  |
| 91 | AC_WF_45_vps_the_migration_the_definitions_and_the_exemption | Pass | 74 |  |
| 92 | AC_WF_46_vps_a_card_through_the_card_office_and_a_withdrawal | Pass | 167 |  |
| 93 | AC_WF_46_vps_a_warning_through_compliance_and_the_authority_reaches_payroll_once | Pass | 135 |  |
| 94 | AC_WF_46_vps_the_migrations_the_old_actions_and_the_definitions | Pass | 261 |  |
| 95 | AC_WF_46_vps_the_sweeps_run_and_the_metrics_exist | Pass | 26 |  |
| 96 | AC_SEP_62_vps_a_records_page_shows_its_clearance_with_no_action | Pass | 31 |  |
| 97 | AC_SEP_62_vps_the_directory_sync_is_required_by_the_release_and_auth_directory_is_ready | Pass | 27 |  |
| 98 | AC_SEP_62_vps_the_live_realm_gives_directory_sync_its_three_roles_and_the_profile_its_attributes | Pass | 36 |  |
| 99 | AC_SEP_62_vps_the_reconciliation_runs_once_disables_nothing_and_the_drift_is_read | Pass | 35 |  |
| 100 | AC_SEP_62_vps_the_release_runs_with_the_four_SEP062_migrations_applied | Pass | 82 |  |
| 101 | AC_SEP_63_vps_the_release_runs_with_the_six_SEP063_migrations_and_the_nine_parties | Pass | 168 |  |
| 102 | AC_SEP_63_vps_the_migrations_changed_nothing_on_the_demo_and_FORCE_is_back | Pass | 124 |  |
| 103 | AC_SEP_63_vps_the_positions_repair_lists_for_the_owner_and_vacates_nothing | Pass | 39 |  |
| 104 | AC_SEP_63_vps_a_cancel_of_a_seed_record_executing_with_no_saga_is_refused_and_changes_nothing | Pass | 38 |  |
| 105 | AC_SEP_63_vps_a_records_page_shows_its_status_parties_and_items | Pass | 43 |  |

## 13. For the owner

- **The cards ready for your signature** (each carries «الدليل الحي» and «تشغيل CI 47919454105»): QA-003, QA-004, FUN-001, FUN-002,
  WF-001, WF-002, IAM-001, IAM-002, IAM-003, IAM-004, PROD-001, PAY-001, SYR-005, DOM-001, INT-001, INT-003.
- **How to sign one (D-V1-3, SYD-017):** add under its two lines `- **التوقيع:** <your name> — <your role> <yyyy-MM-dd>` and change its
  status to `Done`. `v1-doc-truth-validate.ps1` then checks the three lines. Note: this evidence names GitHub's test-merge commit
  `7a43823c`, not in `main`'s history, so the history check would refuse it until a run on `main` is committed (the validator's
  dispatch rule, §3).
- **The UAT packs** (46 in scope) wait as Templates: fill the signature column (name, role, date) and link each row to its folder under
  `acceptance-evidence/`, then set the status.
- **Decisions only you can take:** whether to let PLAN-41's validator accept a full `workflow_dispatch` run on `main` as the evidence of
  record; the cards with no live evidence (21) and their wave-2 plans.

## 14. Items other plans own, and defects for later plans

- TEN/IAM: a caller with no tenant claim who is not a platform admin still gets the client's `X-Tenant-ID` resolved by the gateway.
- HCM/SYR: no screen classifies the regime of an employee created on HR.Core's form.
- FILE: the link token in the gateway audit's `Path` (5 minutes at most).
- QA (CI): `prodlike-settlement`'s 25-minute limit; the committed-evidence validator's event rule; AC-06's ownership reason text;
  evidence field names with «key» in them (`keycloakUserId`, `KeyPosition`, `leaveKey`) trip gitleaks' generic rule — PLAN-65's three
  entries cover four ACs only; another AC's first committed evidence may need the same decision.
- POL: `pol049-validate.ps1` FAIL (28) — its regexes against PLAN-67's catalog shape.
- OPS/INT: the realm server check's in-container `kcadm`; AC-OPS-38's leave data on the demo.
- Wave 2: AC-14 (COD-G), AC-17/18/22/34/35/36 (QA-G), the drills (OPS-001..005, NFR-001/002), PAY-003's resume, PAY-004's settlement.

## 15. Timing

- **Total wall clock:** 2026-12-06T22:39:47Z → 2026-12-07T22:47:48Z, this report's commit (24 h 08 min; the merge and its note follow); **stop:** the machine shut down 06:21:49Z → 11:52Z (5 h 31 min).
- **Waiting for CI:** PR #69 run 1 14:46 → 15:51Z (65 min), run 2 16:03 → 17:20Z (77 min, after a 6-minute queue); `main`'s run 17:20 →
  18:54Z (94 min with the rerun); the evidence PR's run 21:08 → 22:12Z (64 min; the artifact's download 1 min on the second try, the first
  helper hung 30 min in `gh api` following the redirect); the GHCR build 14 min 43 s.
- **Builds:** the 16 service images locally 00:45 → 01:17Z (32 min, one at a time); the fresh-clone CI run 59 min.
- **Stacks (to ready):** ~15–17 min each (prod-like 999 s, 935 s, 932 s; lab ~900 s; leastpriv 209–403 s).
- **Acceptance runs:** v1 twice 688 s; prodlike job with -Repeat 5485 s; identity + compensation with -Repeat 3293 s; cycle 1360 s;
  settlement 1200 s; lab-main 1579 s; lab-rest 1438 s; leastpriv 663 s; pol49 + final 1131 s.
- **Deploy and server checks:** deploy 10 min 25 s; PLAN-64's five 6 min; the 100 older 4 h 05 min (16:03 → 20:08Z); reruns ~25 min.
- **Actions minutes (sum of job durations):** PR #69 run 1 347, the cancelled run 31, run 2 376, `main`'s run 426 (+~45 rerun), the
  push run 1, the GHCR build 51 — PR #70's run 356 — about 1,640.
- **`scripts/plan-timing.ps1 -From 25 -To 67`:** it finds plans by commit scope; this plan's commits use `v1`, so PLAN-65 has no row
  (the table: `artifacts/plan65/report/plan-timing.txt`, PLAN-25..67 without 65).

## 16. Readiness note for wave 2

- **Closed in wave 1:** every required class green on `main`'s run with fresh evidence (AC-V1-65 Pass), the hardened AC-01..37 twice on
  one stack, the guards against false evidence, the documents' truth in CI, the four product defects fixed.
- **Still Blocked, and why:** 16 cards wait only for the owner's signature; 21 have no live evidence (drills, wave-2 ACs, no AC).
- **Dated obligations:** QA-ACCEPTANCE-SQL-WRITES (the four SQL allowances, review by 2027-01-28).
- **Excluded ACs' owners:** AC-14 COD-G; AC-17, 18, 22, 34, 35, 36 QA-G.
