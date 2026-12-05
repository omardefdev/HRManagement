Started (UTC): 2026-12-04T23:23:44Z

# PLAN-63 progress (checkpoint)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-63-sep-saga-compensation-core-effects` from
`origin/main` = `47991f7f` (PLAN-62 merged, PR #65).

## P0 — timing, keep-awake, preconditions, baseline

- Keep-awake: `systemd-inhibit --what=sleep:idle --who=plan63 ... sleep infinity`, PID 3533787 (`artifacts/plan63/keepawake.pid`).
- Preconditions (2026-12-04T23:24Z):
  1. No other session running: five idle Claude Code processes of earlier sessions (0.1–1.7 % CPU, no children); no dotnet/compose
     job. On `docs/plan-62-merge-note`, clean tree (only this progress file untracked).
  2. `git fetch origin`: `origin/main` = `47991f7f`, the merge of `release/plan-62` (PR #65) is in `--merges -4`.
  3. Working tree clean.
  4. `ssh -o BatchMode=yes hrm-vps whoami` → `hrm`; ED25519 host key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (known_hosts
     and the server's own key agree).
  5. `gh auth status`: `omardefdev` active, scopes `repo`, `workflow`.
  6. Today 2026-12-04 (UTC) < 2027-01-31.
- The prompt was pasted into the session, not saved: written to `docs/acceptance-plans/execution/PLAN-63-AGENT-PROMPT.md` from the
  session's text and committed (`d8527b8c`). PLAN-62's merge note cherry-picked (`1a444d0e`, same tree as `2869b2ca`); the local branch
  `docs/plan-62-merge-note` deleted after checking.
- CANDIDATE-NOTIFY: not running, not merged (`fix/candidate-notifications` untouched).
- Disk at start: 11 GB free of 233 GB (below the 12 GB build line: the build cache, 23.3 GB, is to be pruned by id before P5's images).
- 0.2 baseline: `dotnet build HRManagement.slnx -warnaserror` 0 errors, 0 warnings, 4 min 33 s. Unit filter
  `Int003|Fun002|G3Separation|SagaPartyCompensation|SeparationSagaCompensation|Sep06`: 406 passed, 0 failed (29 s). Integration, same
  filter, `RUN_TESTCONTAINERS=true`: 77 passed, 0 failed (68 s).

- 0.3 baseline stack (PLAN-62's images = main): reset + up 23:37:28Z → 23:53:31Z (16 min 3 s), verification Pass; read by psql
  (`artifacts/plan63/sep063-baseline.sh`); `acceptance-reset.ps1` (down --volumes) 10 s.
- Demo read-only (23:54Z): baseline + P-16 picture (`artifacts/plan63/sep063-picture.sh`); disk 15 GB free. All in
  `reports/plan63-baseline.md`. Repair prediction: 0 positions on both.
- Paths inventory: one read-only subagent, 8 min (summary in the baseline).
- Finished (UTC): 2026-12-05T00:02Z (P0).

## P1 — design notes (decisions with reasons)

- D1 `ISeparationPartyFaulted.Compensated` (`=> false`) too, besides the plan's `ISeparationPartyCompleted.Compensated`: the saga ignores
  an execution's fault while compensating (the party rolled back its work, nothing to undo) and treats a compensation's fault as the
  intervention. Without it a stale execution's fault would open an intervention during a compensation.
- D2 `SeparationRecord.CompensatesByMarker` (true when this release's `ExecuteSeparationCommand` executes it): the record's cancel refuses
  «فصل سابق» for a record executed before this release even when its saga row does not exist yet, and accepts a fresh execution whose
  saga has not consumed its start (the cancel is redelivered on the missing instance, P-5).
- D3 HR.Contracts is always compensated by a cancel (with Auth.Directory's PLAN-62 rule): the execution command ended the contract before
  any party ran, so its compensation is owed even when its party had not acknowledged.
- D4 A post-completion intervention (HR.Core's refusal after `Completed`) is neither resumed nor cancelled: both actions refuse it with
  their reason; a new `resolve` action (HrContractsApprove, antiforgery, the controller's stance) closes it with a note once a person
  fixed HR.Core, and clears `PostCompletionIssue`.
- D5 A second cancel while compensating (the record AwaitingIntervention after a compensation's fault) resumes the compensation (never
  restarts it from `CompletedParties`, which then holds the compensated parties).
- D6 IDCard keeps `RevokedAtBeforeSeparation` and `UrgentRevokeBeforeSeparation` beside the plan's `StatusBeforeSeparation`: a literal
  restore of the three fields the party changes.
- D7 Leaving a service-ending status (Terminated, Retired, Resigned, Deceased) to anything but `Anonymized` needs `StatusChangeSource.Rehire`
  (and only Terminated/Resigned/Retired → PendingActivation), even with the admin override; `Rehire` is a restricted source owned by
  `EmployeeLifecycleService`. A correction can no longer revive a terminal status (the plan: «Rehire is the one way out»).

## P1 — work log (2026-12-05)

- Code: message contracts (`DecisionNumber`, `Compensated` on completed and faulted, `ISeparationPostCompletionFaulted`); the party
  base publishes the flag (and Payroll's, HR.Core's, HR.Contracts' own); the saga rewritten (mode, late and stale acknowledgements,
  compensation timeout, `Cancelled` finalization, legacy sagas, cancel redelivered on a missing instance, HR.Contracts always
  compensated last); `SeparationStatus.Compensating` with the record's table, `CompensatesByMarker`, the actor of the cancel;
  `CancelSeparationCommand` after the execution (one cancel path; `ProcessInterventionsController.Cancel` through it; resume by mode;
  a post-completion intervention is not resumed); the finalized consumer's `Cancelled` (record, transaction, clearance withdrawn,
  interventions closed); the checklist consumer reads the flag and `IsCompensating`; the reconciler knows Compensating and cancels the
  transaction; HR.Contracts first of nine parties (code and settings), its step `PendingRequestsClosed` (matrix too).
- HR.Core: `SeparationEffect` + `RehireEligibility` columns, migration `20261205000929_SEP063_SeparationEffects` (no BOM, RLS);
  `SeparationHrCoreEffectsService` (check, vacate with the decision's number, effect, employee row lock; compensation by effect;
  repair); the party through `PartyAckFlow`; `SeparationCompletedConsumer` (last employment type, eligibility, published refusal);
  repair endpoint `EstablishmentSeparationRepairController` + `scripts/sep063-vacate-orphan-positions.ps1` (-SelfTest PASS).
- HR.Contracts migration `20261205001125_SEP063_SeparationSagaCompensation` (columns, index with Compensating, data with FORCE lifted).
- Machine: stale Razor compiler server once (171 errors on unchanged views) → `dotnet build-server shutdown`, builds with
  `UseSharedCompilation=false UseRazorBuildServer=false`; a migration generated from old binaries was removed and regenerated.
- Decision D8: the record's `Compensating → Cancelled` is the saga's end only; the command refuses a second cancel of a compensating
  record (`AlreadyCompensatingMessage`) — found by the first unit run.
- Unit tests: the harness's `InactivityTask` completes once (not re-armed): the saga tests wait on published commands or a short delay.

## P2/P3 — work log (2026-12-05)

- P2: IDCard (`RevokedBySeparationId`, `StatusBeforeSeparation`, `RevokedAtBeforeSeparation`, `UrgentRevokeBeforeSeparation`; D6),
  IT.Infra (`RevokedBySeparationId`), Payroll (`DeactivatedBySeparationId`; the deduction's `SourceReference`; `CompensateSeparationHandler`),
  HR.Contracts' party (pending leaves/advances, approved later leaves through `LeaveCancellation.CancelApprovedAsync` extracted from
  `CancelLeaveRequestHandler`, `ILeaveCancelled` from the party; compensation: contract back, pending requests back, approved leaves
  listed on the record's transaction history), contract marker set by `TerminateLinkedContractAsync`, `PostCompletionIssue` +
  `SeparationPostCompletionFaultedConsumer` + `ProcessInterventionsController.Resolve` (D4), record page (Compensating, parties, issue,
  the cancel form of an executing record), `ISeparationStepCompleted` retired. Migrations: IDCard 004916, IT.Infra 004923, Payroll
  004931, HR.Contracts 004939 (no BOM; summaries). All six model checks clean.
- Guards honoured, not widened: `PayProfileWritersTests` (≤ 6 writers) — the reactivation lives in the named
  `HandleSeparationCompletedHandler` (D9); `Pay054` (only ManualInputCommands.cs sets an input's approval) — the rejection is
  `ManualInputApproval.RejectForCancelledSeparation` in that file (D10); `Iam053` — `DeactivatedBySeparationId` is set by the change (a new
  version starts unmarked); publisher inventory rows added; `docs/policy-rules-inventory.csv` regenerated; gateway row for
  `Employees/RecordRehireReview` (PLAN-50's registry of approval actions, the action's own policy).
- P3: `EmployeeLifecycleService.Rehire` + the rule «only Rehire leaves a service-ending status» (D7), `RehireRules`,
  `RehireEligibilityRules` (`Separation:Rehire:EligibilityByType`), the hire's link (`RecruitmentHireClosureService.Rehire`, history,
  audit, `IEmployeeStatusChanged`), `EmployeesController.RecordRehireReview` (HrManagementApprove, antiforgery, the controller's OrgScoped
  stance) and the employee page's card, `IdentityLeaverService.ReactivateForRehireAsync` + `EmployeeStatusChangedConsumer`.
- Tests so far: unit full suite run once (7772/7777 then: the five guard findings above, fixed); P1 integration filter 103/103; P3 unit
  filter 1061/1069 (8 fixed: rules inventory, PLAN-61's Rehire column, the gateway row); `scripts/sep063-validate.ps1` written (all checks
  pass but the class registration, pending P4).
- Commits: P1 and P2 share files (the saga's mode and the record's end live in the same consumers): one commit for P1+P2 (D11).

- Finished (UTC): 2026-12-05T01:34Z (P1 + P2, commit d2326535; P3, commit 03ad3773). gitleaks: no leaks (5 commits).
  Durations: P1+P2 ≈ 1 h 10 min of work after P0 (00:02Z → ~01:10Z), P3 ≈ 24 min (→ 01:34Z); one context compaction at ~01:35Z.

## P4 — work log (2026-12-05, started 01:37Z)

- Uncommitted from P3's run: `AcSep62AccessClearanceTests` (62g: the record ends Cancelled with its transaction; after hr-health's
  start, four receipts, the saga Cancelled, InsuranceClosed "false|") and `AcSep60VpsChecks` (items exclude InsuranceClosed and
  PendingRequestsClosed).

- Code found missing while writing AC-SEP-63f (fixed with tests, recorded as decisions):
  - D12 (product): a rehire opens a new episode in HR.Core — `SeedEmployeeSideEffectsAsync` adds its own pending employment record from
    the new start (the hire's completion, `HireCaseCompletedDiwanConsumer`, activates only such a record), the previous episode's records
    untouched. Without it a rehired employee stays PendingActivation for ever. Test: `RecruitmentHireClosureRehireIntegrationTests`.
  - D13 (product): a rehire opens a new episode in HR.Contracts — `ProcessCandidateAcceptedHandler` creates a pending contract when every
    earlier contract ended (Terminated/Expired), opens a new appointment when the earlier one completed for another application, and a
    redelivery finds its own application's appointment first. Test: `Fun029CandidateAcceptedV4HandlerTests`.
  - D14 (product): `ReactivateForRehireAsync` also drops the login's old local role rows and keeps the default ones (AuthUsers/Edit would
    otherwise sync the old roles back at its next save). Test: `Sep063RehireRulesTests`.
- D15 (tests): the position allowance and the hire-made copy live in `AcSep63SagaCompensationTests`, not in the shared fixture: PLAN-60's
  and PLAN-61's validators forbid any SQL write in `AcceptanceLeaverFixture.cs` (the hire path reaches AC-HCM-29's test-only
  preconditions). The fixture keeps the screen-made options (cards, history, requests) and the reads. All four validators pass.
- D16 (tests): PLAN-62's one-minute overlay (`docker-compose.acceptance-sep062-timeout.yml`) and compose list (`Sep62Stack`) are reused —
  the same setting; a copy of the file would add a compose file to lint for nothing.
- D17 (CI): AC-SEP-63 estimated at ~45 min alone (two timeouts, two hire sagas, three service stops): after AC-SEP-62 the identity job
  would pass 60 min, so a stage job of its own, `prodlike-compensation` (group `compensation`, after identity in order[]; prodlike-final
  waits for it); timeout 98 provisional until the local measurement (P5).
- `sep062-validate.ps1`: «InsuranceClosed is the last step» now allows only the values later plans appended after it
  (PendingRequestsClosed) — its meaning (appended, never inserted) kept; self-test 26/26. `AcSep60VpsChecks`: Compensating open.

- P4 checks (2026-12-05 ~05:00–05:40Z): touched unit tests 67/67 (Fun029CandidateAccepted, Sep063*); integration
  RecruitmentHireClosure + HireCaseIntegration 17/17 (one ambiguous enum fixed); format check on the 12 changed C# files clean;
  architecture 444/444; the CI-scope/workflow unit tests (Qa066*, CiStepsParity, WorkflowYamlLint, Scm001) 159/159; sep063 (and -SelfTest
  25/25), sep062 (-SelfTest 26/26), sep061, sep060 validate PASS. `AcSep63VpsChecks.cs` drafted for P8 (reads, the repair's dry run as
  hradmin, one refused cancel of a seed record with no saga as e2e-maker-contracts, a record's page).

- Added in P4 (coverage found missing): `HRCoreConsumerTests.SeparationCompleted_That_Cannot_Set_The_Status_Publishes_The_Post_Completion_Fault`
  and `Sep063CompensationPostgresTests.HR_Cores_refusal_after_the_completion_opens_an_intervention_and_keeps_the_record_completed`
  (twice delivered: one intervention) — 8/8 with their classes. Scenario h reads HR.Health's marker as `separation-saga:{id:N}`.
- P6 documents drafted early (no image embeds them): PROCESS_SAGAS, FUN_002_RECONCILIATION_CHECKLIST (compensation table by marker),
  FUN_002_EXCEPTION_PATHS, EMPLOYEE_LIFECYCLE, MESSAGE_EVENT_MATRIX. Still to do in P6: OPS_VPS_SINGLE_HOST (after P8's facts), the gap
  study's status lines, the final report's draft.
- P5 disk prep (05:50Z): 12 GB free → removed this repository's 85 dangling images (compose projects hrm-acceptance/tools, ids in
  `artifacts/plan63/p5-removed-images.txt`) and pruned its 174 regular build-cache entries by id (the NuGet cache mount kept) → 24 GB free.
  Nothing of another project touched.

- Reference check (one read-only agent, ~22 min): 8 findings, all in the test code, all fixed (commit 65a7535f): b's hired copy must start
  today (a contract that starts later refuses the execution); `ServiceTransactionStateHistories.TransactionId`; HR.Health's marker `:N`;
  every party's command reaches every party's queue (h counts 9 held + exactly 1 after the resume; b/c/g prove the held execution and its
  compensation by the insurance card's change and return, c and g got a card); f's role filtered to agency A; c polls the saga after the
  resume; h waits for Completed only.
- Commits: e3fd1dd4 (P4), 65a7535f (findings). gitleaks + forbidden: PASS (6 commits, before the findings commit).
- Finished (UTC): 2026-12-05T02:33Z (P4). Duration ≈ 4 h 10 min (01:37Z → 02:33Z): the class, the fixture, three product gaps the rehire scenario
  found (D12–D14) and their tests, the post-completion tests, the CI placement, the early documents, the disk prep.

## P5 — work log (started 2026-12-05T02:33Z)

- Images: `artifacts/plan63/build-images.ps1` (PLAN-62's helper, one service at a time from the local base images, this run's cache
  entries pruned by id after each), started 05:29Z at 24 GB free, SOURCE_SHA e3fd1dd4 (the findings commit is test-only).

- Images: 16 service images 02:29:10Z → 02:52:26Z (23 min 16 s; free 23.6 → 23 GB, this run's cache pruned after each). Built from
  e3fd1dd4.
- Independent review (one fresh agent, launched during the image build, ~15 min): 7 findings (2 medium, 1 medium-low, 1 low-medium,
  3 low; no high, so no refuter). Fixed, with tests (commit 1f072132): (1) Auth.Directory compensated by every cancel in which it is a party,
  and its execution's fault after the cancel answered with its compensation; (2) a cancel refused once the saga completed, and a cancel
  staged while it completed leaves the record Completed with its transaction and an intervention; (3) HR.Core's post-completion
  intervention added beside any other and never closed by the end; (4) a compensation faulted after Cancelled resumable; (6) a cancel
  refused before the saga consumed its start (the four cancel tests get the saga's row); (7) AC-SEP-63g releases its position (fifth
  allowance). Not fixed, with reason: (5) a pre-release saga resumed by the new rules — no saga row predates this release on the seed or on
  the demo (P0: 0 rows), so the case cannot occur, and a resume guard would risk blocking PLAN-62 executions' own resumes.
  Tests: unit filter 341/341, integration filter 92/93 then the one fixed (the transaction ends Archived like every completion) 5/5,
  architecture 444/444, format clean. Then hr-contracts-web rebuilt from 1f072132 and the migrator built (old 5 GB image removed first).

- Migrator 03:20:07Z → 03:42:23Z (22 min 16 s), from 1f072132; this run's 11 cache entries and 16 stale images (PLAN-62's) removed by
  id: 18 GB free. Solution build `-warnaserror` 03:42:37Z → 03:50:40Z (8 min 3 s), 0 warnings, 0 errors (P4's end-of-phase build).
- Prod-like stack: load 18 after the build → build servers shut down, start at load 7.9; reset + up 03:51:54Z → 04:05:32Z (13 min 38 s),
  verification Pass. The six SEP063 migrations in their histories; the data identical to P0 (positions Occupied 1532 / Vacant 211 /
  Frozen 9; records Draft 30 / Executing 56, all with no saga row; no leftover; settlements Draft 7 / Approved 7 / Paid 10).
- The repair on the stack: dry run 0 listed (P0's prediction), `-Apply` 0 vacated (artifacts/plan63/repair/).
- journey group started 04:06Z.

- journey 04:05:59Z → 04:06:24Z: 1/1.
- AC-SEP-63 run 1 (04:06Z → 04:12:21Z): 5/8 — b and e: `LeaveBalances/Create` answered 500 for everyone (a pre-existing defect: the
  action passes `LeaveBalanceCreateViewModel`, the view still declared the entity with `Used`) → the view fixed (commit 3e72ba2d), the
  hr-contracts-web image rebuilt (67 s) and the service recreated; c: the saga's row read before the saga wrote it → six empty fields.
  The container that answered 500 had been recreated by c/h, so the cause came from reproducing the request as the maker.
- AC-SEP-63 run 2 (04:18:27Z → 04:25:15Z) **8/8**, 6 min 48 s (a 15 s, b 59 s, c 1 min 44 s, d 20 s, e 13 s, f 62 s, g 28 s, h 1 min 44 s);
  run 3 (04:25:24Z → 04:32:15Z) **8/8**, 6 min 48 s, on the same stack.
- D17 revised by the measurement (P-13's rule): AC-SEP-63 fits the `prodlike-identity` job after AC-SEP-62 (stack ~20 + AC-SEP-62 ~11 +
  AC-SEP-63 ~9 ≈ 40 min in CI): stages `prodLike:identity,prodLike:compensation`, timeout 60 (1.5 × ~40); the separate stage job removed,
  prodlike-final's wait back to five jobs. Qa066/CiStepsParity/WorkflowYamlLint 144/144.

- AC-SEP-62 alone 04:33:46Z → 04:43:40Z: 8/8 (9 min 54 s).
- main 04:43:53Z → 04:58:26Z: 102/102 (14 min 28 s).
- isolated, each alone 04:58:37Z → 05:16:53Z: AcInt37 8/8, AcMsg40 8/8, AcWf44 5/5, AcWf45 8/8, AcWf46 9/9, AcPol47 1/1, AcOps39 8/8,
  AcSep60OutcomeSweep 1/1.
- s2s42 (overlays -s2s42 + -wf46; hr-core-web, admin-logistics-web, idcard-web recreated) 05:17:26Z → 05:20:38Z: 8/10 — Ac42i the known
  local-only failure (no `kubectl`), Ac46j «تعذّر الوصول إلى محرك الاعتماد» right after the recreation (PLAN-62's known flake) → alone 1/1.
- Seeded counts (the stack's verification): DATA-AUTH 73, DATA-DIRECTORY 64, DATA-SEPARATION 86. Validators: sep063 (-SelfTest 25),
  sep062 (26), sep061 (25), sep060 (23) PASS. Evidence summary of runs 2 and 3: AC-SEP-63 8/0/0 complete, 0 fail ("stale" locally: most
  images built from e3fd1dd4, the later commits touched HR.Contracts — rebuilt — and tests only). Committed evidence untouched.
- Stack down -v 05:21:43Z → 05:21:48Z; nothing left. leastpriv started 05:22Z.

- leastpriv 05:22Z → 05:31:50Z: 9/9, guard PASS, nothing left. Lab stack 05:32:00Z → 05:45:32Z (13 min 32 s), journey 1/1, main 159 passed +
  1 skip (Ac09ShadowPolicyTests.Shadow_enforce…, not required, as in PLAN-62) 05:46:12Z → 05:59:52Z; reset (down --volumes), nothing left.
- Testcontainers step on the host (CI's filter) 06:00:13Z → 06:16Z: 360 passed, 1 skipped, 2 failed — Iam052OrgScopeMigrationPostgreSqlTests
  seeded employees through today's model on IAM-052's older schema (`LastSeparationRecordId`), fixed as LVA-057's (the helper shared) → 4/4.
- Commit b2efe255 (P5). Finished (UTC): 2026-12-05T06:25Z (P5). Duration ≈ 3 h 50 min from the P4 commit (images 23 min, review in parallel, migrator
  22 min, solution build 8 min, prod-like stack and groups ~1 h 30 min, leastpriv 10 min, lab ~28 min, Testcontainers 16 min).

## P6 — work log (started 2026-12-05T06:25Z)

- Documents drafted during P4/P5 (uncommitted): PROCESS_SAGAS, FUN_002_RECONCILIATION_CHECKLIST, FUN_002_EXCEPTION_PATHS, EMPLOYEE_LIFECYCLE,
  MESSAGE_EVENT_MATRIX, FUN_002_SEPARATION_GAP_STUDY (status lines), OPS_VPS_SINGLE_HOST (section, the server facts at P8), the final report.

- `main` unchanged since the base (`47991f7f`): no merge. Documents committed (e16f27ec). Two `reports/tenant-assignment-*.json` written by
  the lab run moved to artifacts/plan63 (never committed). Finished (UTC): 2026-12-05T06:24Z (P6).

## P7 — work log (started 2026-12-05T06:25Z)

- Release build `-warnaserror` 06:26:18Z → 06:34:25Z (8 min 5 s): 0 warnings, 0 errors.
- CI steps in a fresh clone of e16f27ec (`/home/omar/plan63-ci-clone`, `run-steps.sh --all --continue-on-error --skip "Verify Docker
  builds"`; the Testcontainers step included — the integration project changed after P5's native run), started 06:34:42Z.
- Early P8 read-only look: SSH host key = the pinned ED25519 fingerprint; the demo runs `6c2989498f62` (16 containers healthy), 15 GB free
  of 145 GB; `6c2989498f62` is on origin/main; older release images present (efcac7c22d4f, b48068776b84, 8e022f910a36, …).

- CI steps run 1 (clone of e16f27ec, 06:34:42Z → 07:24:29Z, 49 min 47 s): 89 passed, 2 failed, 1 not run — Unit tests 7803/7804
  (`Syr006ServiceRegimeBindingTests` called `SeedEmployeeSideEffectsAsync` by reflection with its old arguments: fixed, 387858c3);
  `Generate coverage report`: this machine's global ReportGenerator runs on the system .NET 9 (environment). Architecture 444,
  integration in-memory 709 (+4 skipped), **Testcontainers 362 (+1 skipped)** (Iam052 fixed), Coverage gate passed. Summary kept in
  artifacts/plan63/ci-local-run1.
- CI steps run 2 (clone of 387858c3), started 07:26Z: skipping, named, the Testcontainers step (run 1 green; only a unit test changed
  since), the coverage trio (the environment's ReportGenerator), Verify Docker builds (images built here one at a time).

- CI steps run 2 (clone of 387858c3, 07:26Z → 08:05:22Z): 85 passed, 2 failed, 5 not run — `Check pending EF model changes` (every
  per-project build "failed") and `Integration tests (MassTransit InMemory)` (hang in Int037PublishOutputTests' `dotnet publish`), both green
  in run 1. Cause: stale MSBuild nodes (`nodeReuse:true`) from my host-side unit test build at 07:22 — the clone's builds attached to them.
  `dotnet build-server shutdown`, the last node stopped by its PID (1308987); the EF step alone in the clone with node reuse off: 15/15 no
  changes. Unit 7804/7804, architecture 444 in run 2. Summary kept in artifacts/plan63/ci-local-run2.
- CI steps run 3 (fresh clone of 387858c3, `MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0`, the same five named not-run),
  started 08:10Z. No host .NET build while it runs.

- CI steps run 3 (fresh clone of 387858c3, 08:10Z → 08:52:48Z, 42 min): **87 passed, 0 failed, 5 not run and named**. Unit 7804, architecture
  444, integration (in-memory) 709 (+4 skipped).
- `plan035-prepush.ps1` on 387858c3 (with the five in `-AllowNotRun`): gitleaks, actionlint, cilocal, forbidden, nonprod, signatures —
  PASS. `testdata/syr006/out/validate-report.json` (rewritten by the host's Syr006 run) restored, never committed.
- `release/plan-63` = origin/main `47991f7f` + the feature merged `--no-ff` (61d2711d, tree 52eed48e identical to 387858c3's), upstream to
  main removed. **One push** 08:55:13Z. **PR #66** https://github.com/omardefdev/HRManagement/pull/66, bound in the app.
- Finished (UTC): 2026-12-05T08:55Z (P7).

## P8 — work log (started 2026-12-05T08:56Z)

- SSH `hrm-vps`: host key = the pinned ED25519 fingerprint. The demo runs `6c2989498f62` (on origin/main), 16 containers healthy.
- **Backup** 08:55:45Z: `/opt/hrm/backups/pre-plan63-20261205T085545Z` (700, files 600): `pg_dumpall.sql` 106,329,960 bytes, 17
  `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified. Undo: delete the folder when not needed.
- **GHCR build** triggered 08:56:08Z: `deploy.yml action=build` on `release/plan-63`, run 47501607471, tag `61d2711d4d20`.
- **The picture again** (read-only, sep063-picture.sh): identical to P0's (Payroll's checksums included).
- **The eight picture checks on the old tag** (no variables, each alone, 08:56:38Z → 09:04:35Z): AC-PAY-54, 55, 56, 58, AC-LVA-57 pass;
  AC-PAY-59 and both AC-SEP-60 fail only for want of their variables, as predicted. Today's values (the demo moved money since PLAN-62:
  runs 30, lines 5,525, linked 3) → `artifacts/plan63/vps/older.env`, tags `61d2711d4d20`; `sep062.env` (24 enabled realm users, read
  today); `sep063.env` (tag, repair 0). Recordings kept under artifacts/plan63/vps/pre-recordings.
- **Disk:** 15 GB free → removed 119 images of 7 release tags older than the running one (0dd3564560b6 25be64cf9fa8 8086ac8629af
  8e022f910a36 b48068776b84 d6b6880ead87 efcac7c22d4f; the running tag's 17 kept, no volume touched) → 55 GB free.

- **GHCR build** run 47501607471: 08:56:08Z → 09:09:20Z (13 min 12 s), 17 image jobs green (Trivy-clean, signed), deploy and rollback
  skipped.
- **Deploy** `61d2711d4d20` (previous `6c2989498f62`), first attempt, 09:09:46Z → 09:16:54Z (428 s): pull 132, up 195 (bootstrap 79: the six
  SEP063 migrations by their migrator roles, `migrationsAppliedTotal` 6; Keycloak reconcile 31 s, 0 changes), healthy 19; smoke 50 pass,
  0 fail, 1 warn (the client-side port check, as before). Downtime: the up stretch, about 3 min 15 s. Undo: `scripts/vps/deploy.ps1
  -Rollback` (possible, not advised: fix forward).
- **The eight pictures after the deploy** (older.env + sep062.env, each alone, 09:17:30Z → 09:25:12Z): **8/8** — nothing moved.
- **AcSep63VpsChecks** (sep063.env, each alone, 09:25Z → 09:29:22Z): **5/5 first run** — the release (16 containers on 61d2711d4d20,
  healthy; each SEP063 migration applied once, the last of its context; nine parties, HR.Contracts first, no override); the migrations'
  data (no compensating saga, no leftover closed, no effect, no marker; FORCE back on the four HR.Contracts tables and SeparationEffects);
  the repair's dry run as hradmin (0 listed, 0 vacated, versions 500 before and after); a seed record Executing with no saga — the cancel
  by e2e-maker-contracts refused «فصل سابق لـ PLAN-63 — تعويض يدوي», nothing changed; a record's page (Executing, its ten items).
- **The 95 older server checks** (90 of PLAN-62's list + AC-SEP-62's five), each alone, started 09:29:40Z.

- `AcSep63VpsChecks.cs` committed on release/plan-63 (fe2d28da; its owner-command text corrected to `-GatewayBaseUrl … -CookieHeader …`),
  gitleaks/forbidden PASS (13 commits), pushed 09:32:39Z.
- PR #66's run on fe2d28da: **17/17 green** at 10:39Z (CI 40m0s, Acceptance images 17m37s, lab-main 25m1s, lab-rest 19m17s, prodlike
  40m35s, prodlike-identity 25m26s with AC-SEP-62 and AC-SEP-63, prodlike-cycle 18m6s, prodlike-policy 9m22s, prodlike-final 41m47s,
  leastpriv 10m56s, meta 39m48s).
- The identity job's limit from that first run (QA-066's rule, ~1.5 × 25m26s): 40 (81be1631), gitleaks/actionlint/forbidden PASS, pushed
  10:40:39Z.

- **The 95 older server checks** (older.env + sep062.env, each alone, 09:29:40Z → 11:34:59Z, 2 h 5 min): **91/95** at first. Rerun alone
  11:35Z: `AC_UX_67_vps_the_portal_is_styled…` (`net::ERR_NETWORK_CHANGED` in the tour: this machine's flicker) and
  `AC_WF_46_vps_the_sweeps_run…` (as in PLAN-62) — both pass. The two left, as in PLAN-61 and PLAN-62: `AC_POL_47` the migration
  (`artifacts/plan47/vps/fingerprint-before.json` gone with the Windows machine) and `AC_POL_49` the migration (`Core.Recruitment`,
  `IDCard.Lifecycle` drafts from PLAN-59's checks).
- Smoke `-RequireIntegrationWiring` 11:36:43Z: 50 pass, 0 fail, 1 warn. The demo: 16 containers on 61d2711d4d20, healthy, 49 GB free.
- Finished (UTC): 2026-12-05T11:37Z (P8). The ops document's PLAN-63 section and the report's server sections filled.

## P9 — work log (started 2026-12-05T11:38Z)

- PR #66's run 47510595143 on 81be1631 (the identity job's limit 40): **17/17 green** at 11:40Z.
- The final report completed (`reports/plan63-final-report.md`); committed on release/plan-63 with the ops document's server section and
  this file (documents only: the PR's green run is reused).

- PR #66 https://github.com/omardefdev/HRManagement/pull/66 merged with `gh pr merge 66 --merge` at 2026-12-05T12:03:43Z, every check green
  on its head `274c2eed` (MERGEABLE, CLEAN, 17/17): Acceptance pass (29s); Acceptance images pass (12s); Acceptance stage (lab-main) pass (7s); Acceptance stage (lab-rest) pass (8s); Acceptance stage (leastpriv) pass (9s); Acceptance stage (meta) pass (14s); Acceptance stage (prodlike) pass (13s); Acceptance stage (prodlike-cycle) pass (7s); Acceptance stage (prodlike-final) pass (7s); Acceptance stage (prodlike-identity) pass (10s); Acceptance stage (prodlike-policy) pass (7s); CI pass (36s); CodeQL pass (21m35s); Dedupe post-merge run pass (8s); E2E pass (11s); Gitleaks pass (1m4s); Reuse check pass (28s);
- Its runs: 47501540250 (61d2711d, cancelled by the next push), 47504797470 (fe2d28da, 17/17 green), 47510595143 (81be1631, 17/17 green),
  47515738739 (274c2eed, documents only: reused, CodeQL green). The GHCR build 47501607471 (61d2711d4d20, deployed on the demo).
- **Merge commit** `8e99e0c93840` on main; `main` = `origin/main` = `8e99e0c93840` after `git pull --ff-only`.
- **Post-merge run** 47517639587 on main: success, 12:03:45Z → 12:04:35Z (the green run reused).
- The older server checks' rewrites of committed `acceptance-evidence/` restored with `git checkout`; their stray summaries and the MSG-040
  replay report moved to artifacts/plan63/vps/stray (never committed).
- Merged by agent on owner instruction (UTC): 2026-12-05T12:04:57Z

## Next step (exact)

PLAN-63 is merged. Nothing left but stopping the keep-awake (PID 3533787) — done at the end of this turn.
