# PLAN-75 progress

Started (UTC): 2026-12-20T07:22:49Z

## Phases

| Phase | Status |
|---|---|
| P0 | done |
| P1 | done (roles: commit A; inquiry: commit B) |
| P2 | done (commit B) |
| P3 | done (commit B) |
| P4 | done (commit B) |
| P5 | done (commit C) |
| P6 | pending |
| P7 | pending |

## P0 notes

- Preconditions: one session (this one), main folder, `origin/main` = b009a111 with PR #80 and PR #81 merged, tree clean, ssh as `hrm`
  works and the host matches the fingerprint the prompt names, `gh` holds the owner account (omardefdev) with repo+workflow scopes
  (the active account is omar2def: push with the owner's token per command).
- Machine at start: on battery (95 %), 15 GB free on /, load 7 (just booted), 10 GB RAM available. Keep-awake PID in
  `artifacts/plan75/keepawake.pid`.
- The plan file `docs/acceptance-plans/PLAN-75-er-governed-disciplinary-decision.md` is nowhere (not on origin/main, not in the tree):
  the prompt is the specification. The local branch `docs/plan-74-merge-note` held two merge-note commits: both cherry-picked, branch deleted.
- main's last runs: `ci` scheduled 2026-12-19 green (50460724383); nothing red to fix first.

## Readings (P-3) the design rests on

- **Second code for one entity type (PLAN-60):** `WorkflowPackSeeder.Workflows` seeds version 1 of a code with its steps;
  `DistinctApproverCodes` sets `RequireDistinctApprovers`; `EnsureCrossServiceChainsAsync` raises a later version that lost a role back
  to the chain. `ExternalApprovalTypes` lists the allowed codes and the `AudienceRoles`; `WorkInboxAudience` reads them for the inbox.
  A step role from outside HR.Core also needs `Workflow.StepAction` and `HrCore.WorkInbox` (both list compliance, idcard,
  admin-logistics by name) — `er-decision-authority` joins both and the disciplinary type's audience.
- **Named pages for a role without the module (PLAN-50/58):** the gateway maps named paths of a module to their own policy
  (`GatewayPayrollReviewPaths` is the closest model); in the service a class-level `[ModulePolicyOverride]` swaps `Module.X` for the
  page policy and every write keeps its own `[Authorize(Policy)]` (`ModuleOverridesAreDeclaredTests` allows an override on a write
  action only for approval policies, so the overrides go on the class).
- **Roles and personas:** the manifest is the only source of roles (rendered realms are generated); `HrManagementRoles.All`,
  `AcceptanceRoleCatalog.All`, `AcceptancePersonaCatalog.ApprovedRegularPersonas` (AGENCY-A 52) and `personas.json` follow a persona.
  A persona's employee is `employeeSiteCode` + `employeeOrdinal` (HQ ordinals in use up to 50, then 62).
- **The caller's employee:** `ServerAssignedIdentity.ResolveActorEmployeeId` returns the user id (`sub`), not an employee. The
  employee behind an account is the `employee_id` claim (`HrOrgScopeVisibility.GetEmployeeId`); the inquiry's close uses that.
- **Jobs:** `LeaveYearOpeningJob` (BackgroundService, options interval, `AdvisoryLeaderElection` + `TenantScope.RunForEachAsync`,
  `RunOnceAsync` for tests); a new hosted service is listed in `tests/architecture/ops069-hosted-services.json` (agencyLoop) and gets
  an `AdvisoryLockKeys` constant. No service registers `TimeProvider` but Payroll/governance (`TryAddSingleton(TimeProvider.System)`).
- **Files:** `IFileReferenceClient.RegisterReferenceAsync(fileId, holderKey)` throws when File.Storage refuses; the module shows
  «مرفق مرفوض (FILE-002)». Upload stays File.Storage's (hr-admin, file-storage).
- **Fixtures:** each indexed fixture is applied by a scenario script through `scripts/acceptance-apply-fixture.ps1` (as the
  database's migrator), which reports name/file/sha256/role; `AcceptanceFixtureEvidence.Expect` checks it against the index.
- **Publishing:** `Publish<IDisciplinaryActionTaken>` stays in `DisciplinaryApprovalOutcomeConsumer.StageActionTakenAsync` (a guard
  pins the one site); the job and the appeal reach it through a service, publish then save (R1/R2 of the outbox guard).
- **Org scope:** Compliance's controllers are rows of the latent list; a new controller needs a stance (central only here).

## Decisions

- D1 The investigator's identity is the `employee_id` claim, not `ResolveActorEmployeeId` (which is the user id); the user id of
  whoever closed the inquiry is what joins the excluded approvers.
- D2 The overrides sit on the two new controllers (class level); each write names its own policy.
- D3 P1.2 to P4 are one commit (B): the decision's entity, service, controller and page carry the inquiry, the chain, the cycle and the
  appeal together, and splitting them would mean committing intermediate states that never ran. The decision's form moved to its input
  model in B too (the employee field went away with the inquiry), so B already removes DisciplinaryActions.Create/Edit from the
  entity-binding list (ceiling 11 -> 9); commit C (P5) moves Complaints.Create (ceiling 8).
- D4 A per-code last-step role in PLAN-43's guardrail table (`LastStepRoleByCode`, beside PLAN-60's `RequiredRolesByCode`): the
  disciplinary type kept «last step hr-management-approver»; MAJOR and DISMISSAL now require er-decision-authority last, 3 and 4 steps,
  the administrative approver, and for a dismissal hr-admin's legal review. A workflow administrator cannot publish a chain that drops them.
- D5 The appeals' pages are keyed by the decision's id; an appeal pending under PLAN-46's flag is recorded and decided in one act.
- D6 The approvers of a request are stored with the approval (`ApprovalDeciders`, up to 10 user ids); with the creator, issuer, submitter,
  last decider and the inquiry's closer they are the participants none of whom decides the appeal.
- D7 Two extra migrations beside the three named: ER075_ChainByPenalty (the stored chain code). Order: Inquiry, ChainByPenalty,
  DecisionCycle, Appeal.
- D8 `IDisciplinaryAppealDecided` added to docs/rel-compat/event-schema-inventory.json (consumers: none until PLAN-76).
- D9 The inquiry Index/Details for an investigator show no complaint link and no reporter; the investigator never reaches Complaints.

## P6 notes

- Older classes adapted: AC-WF-46d..g (closed inquiry first; 46d ends at awaiting notification, no payroll after 60 s), AC-SEP-61e
  (DISMISSAL chain, four approvers, expedited with its reason), AcWf46VpsChecks (refusal without inquiry, AuditOnly), AcWf43VpsChecks pins.
- New: AcEr75DisciplinaryDecisionTests (a..f), AcceptanceDisciplineJourney (shared), AcEr75VpsChecks (4 read-only), fixture
  AC-ER-75-notification-aged + scripts/acceptance-er075-age-notification.ps1 + index entry, ci-scope (prodLike main, required),
  ac-ownership row, overlay Discipline__Finality__IntervalMinutes=1, prodlike limits 85/110 -> 100/125 (QA-066).
- Reference check (read-only subagent): no field, route, enum, SQL, text or fixture mismatch. Two vacuous assertions found and fixed by
  rewording static page texts (the Create page's hint and the participant's notice no longer repeat the refusal messages).
- D10 `CheckAppealWindow`: after the deadline the answer is «انقضت مهلة الاستئناف» also when the job already made the decision final
  (removes a race in 75d's late appeal).
- Images: helper `artifacts/plan75/build-images.ps1` (one service at a time on the local bases, held by `plan75-hold-*` labelled
  project plan75-hold, own cache records pruned by id). Every service rebuilt: personas.json (embedded, hashed into the seed
  fingerprint) changed. compliance-web is rebuilt at the end for the view changes made during the run.
- Unit suite whole: the test host crashed under the image builds' load (3031 passed before the crash); rerun when the load falls.
- Integration (RUN_TESTCONTAINERS): Er075|Wf046|Wf043|Sep061 38/38 passed, Er075FinalityPostgresTests 5/5.

## Stops

- 2026-12-20T09:56:33Z — the stack run stopped and the stack brought down (`acceptance-reset.ps1`): on battery, 51 % → 30 % in about 12 minutes
  under the stack's start; the rule is no stack below 30 %. Waiting for mains power (the session waits in the turn).

- 10:06Z mains power back (20 %, charging). Stop: about 11 minutes waiting for power.

## P6 stack result

- First start (10:06Z): the stack came up in 1722 s, its verification failed on DATA-AUTH 73→75 and DATA-DIRECTORY 64→66 (the two
  personas, as PLAN-61's two did): `scripts/acceptance-verify.ps1` moved; the rest of the verification passed (the baseline was clean).
- On the running stack (`-SkipStackUp`): prodLike main 14/14 (AC-ER-75a..f, AC-SEP-61a..h, 14 m 41 s), prodLike isolated AC-WF-46a..i
  9/9 (4 m 28 s), acceptance-guard PASS. Stack down (`acceptance-reset.ps1`), committed evidence restored.
- The helper's scan wait raised 90 → 240 s (ClamAV is slow under load; no failure seen, a margin).

## Next step

On mains power (battery >= 30 % or charging): load below 8, then the one prod-like stack, this plan's classes only:
`pwsh -NoProfile -File scripts/ci/acceptance-job.ps1 -Profile ProdLike -Stage "prodLike:main,prodLike:isolated" -StageName plan75
-Classes "AcEr75DisciplinaryDecisionTests,AcWf46CrossServiceApprovalTests,AcSep61LegalTypesSingleEntryTests" -NoBuild -KeepStack`
(log under artifacts/plan75/). The images are built and held (`plan75-hold-*`, compliance-web 857c2526803d with the review fixes,
hr-migrate 96265c1e09af). Then `acceptance-reset.ps1`, restore committed evidence, then P7 (release branch, Release build, unit suite
whole — its last run crashed under load —, architecture tests, format, realm render/parity, prepush gitleaks/actionlint/forbidden/nonprod,
push, PR, demo server, merge). The demo's list for the owner is in artifacts/plan75/demo-list-before.txt (50 approved, 9 old appeals
pending, 6 decided, no draft).
