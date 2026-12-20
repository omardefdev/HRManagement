# PLAN-75 progress

Started (UTC): 2026-12-20T07:22:49Z

## Phases

| Phase | Status |
|---|---|
| P0 | done |
| P1 | in progress |
| P2 | pending |
| P3 | pending |
| P4 | pending |
| P5 | pending |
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

## Next step

P1.1: the two roles (manifest, constants, policies, gateway paths, personas, demo users).
