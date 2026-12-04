Started (UTC): 2026-12-04T08:12:37Z

# PLAN-62 — progress (checkpoint)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-62-sep-access-cutoff-clearance` from
`origin/main` = `e75e1ed5`.

## P0 — timing, keep-awake, preconditions, baseline

- Keep-awake: `systemd-inhibit --what=sleep:idle --who=plan62` PID 473041 (`artifacts/plan62/keepawake.pid`), started 08:13Z.
- **Preconditions (08:13–08:15Z):**
  1. No other session working: two idle Claude Code sessions of the desktop app (PIDs 189595, 381779, started ~1.5 days ago, cwd this
     folder, no child process) — the DEMO-PAY/PLAN-61 sessions, idle. CANDIDATE-NOTIFY not running; `fix/candidate-notifications` untouched
     (its head `6c97e062`, postponed note). Main folder, on `docs/plan-61-merge-note` at start.
  2. `git fetch origin`: `origin/main` = `e75e1ed5` holds `e75e1ed5` (PLAN-61, PR #64) and `e569ce0a` (DEMO-PAY, PR #63).
  3. Working tree clean (no `global.json` / `tmp-vendors.html` edits present).
  4. `ssh hrm-vps whoami` → `hrm`; ED25519 host key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (known_hosts lines 14–15).
  5. `gh auth status`: `omardefdev` active, scopes `gist read:org repo workflow`.
  6. Today 2026-12-04 < 2027-01-31 (STR-002).
- P-1: branch created; PLAN-61's merge note cherry-picked (`d8360d16`, identical to `cff33c88`); the prompt (pasted into the session)
  written verbatim from the session's text to `docs/acceptance-plans/execution/PLAN-62-AGENT-PROMPT.md` and committed (`44d99ac4`);
  `docs/plan-61-merge-note` deleted after checking its content is on the branch. The branch's upstream unset (no push to main by mistake).
- Baseline build `dotnet build HRManagement.slnx -warnaserror`: 0 errors, 0 warnings, 8 min 06 s (08:14:45Z → 08:22:52Z).
- Baseline filter (P-3 0.2): unit 261/261; integration 48 passed, 22 skipped (Testcontainers off), 0 failed.
- Realm render (P-3 0.3, static): Production, Demo, Acceptance and the Local template — `directory-sync` present with
  `serviceAccountsEnabled`, **no service-account user entry, no `realm-management` role in any**; the profile declares `tenant_id`,
  `scope_org_unit_id`, `acceptance_fixture`, `employee_id`.
- Demo, read-only (08:26Z, one-off Keycloak container on `container:hrm-keycloak`, 640 MiB): `directory-sync` present; its service
  account holds `default-roles-hrmanagement` only, no `realm-management` role; **the live profile declares no custom attribute**
  (username, email, firstName, lastName only; `unmanagedAttributePolicy` unset); realm users 24, all enabled; `KEYCLOAK_DIRECTORY_SYNC_SECRET`
  present and non-empty in `/opt/hrm/shared/.env` (count 1, value never read into the session); client-credentials token for
  `directory-sync` → HTTP 200 with an access token; a users query with it → **403** (no admin role). Keycloak at 1019 MiB of 1 GiB.
- Demo data (read-only psql): 500 accounts, all with an employee, **none with a `KeycloakUserId`**; 425 active, 75 inactive (OnLeave 25,
  Seconded 25, Terminated 15, Retired 10); assignments with `ReturnedAt` and not `Returned`: 100 `Active`, 19 `Withdrawn`; open 220
  `Active`; IT separation tickets 0; devices 200 assigned, 100 not; active insurance cards of terminal employees 0; separation records
  Cancelled 3, Draft 10, Executing 16 (29; the prompt said 28 with Cancelled 2 — one more cancelled record than PLAN-61's report).
- **Reconciliation prediction on the demo:** 75 candidates (inactive with an employee, all `emp###`), none linked, no Keycloak user of
  their username → nothing disabled in Keycloak; no administrator, `hradmin` or `e2e-*` among them.

- Prod-like baseline stack (PLAN-61's local images = main's code; `acceptance-reset.ps1` then `acceptance-up.ps1 -Profile ProdLike
  -UseLocalBaseImages -NoBuild`): reset + up 08:28:53Z → 08:44:22Z (**15 min 29 s**), verification Pass; readings 08:44–08:46Z; `down -v`
  08:47Z (needs the acceptance env: `artifacts/plan62/stack-down.ps1`). Findings in `reports/plan62-baseline.md`.
- Known red, before: `pol049-validate.ps1` FAIL (28: the enforce client vs governed owners); `acceptance-baseline-validate.ps1` exit 1
  (summary totals vs evidence).
- Paths inventory (read-only subagent, 17 min): `artifacts/plan62/p0-paths-inventory.md`.
- Finished (UTC): 2026-12-04T08:50Z

## P1 — the leaver (P-4, P-5)

- `AuthUser`: `IdpProvisioningStatus` (`Pending|Succeeded|Failed`), `IdpProvisioningError`, `IdpProvisionedAt`, `IdpDisabledAt`,
  `IdpDisabledBySeparationId`, `IdpRemovedRolesJson`; migration `20261204084941_SEP062_IdentityLifecycle` (six nullable columns, no data
  change, no BOM; `has-pending-model-changes` clean).
- Client: `KeycloakProvisionResult` names its `Outcome` (`Succeeded|Disabled|NotFound|Failed`), `StatusCode`, `IsTransient`
  (`Attempted`/`Success` keep their old meaning for today's callers); new `FindUserIdByUsernameAsync` (exact), `GetUserAsync`,
  `GetRealmRolesAsync`, `RemoveRealmRolesAsync`, `LogoutAsync`, `RevokeOfflineSessionsAsync` (each grant removed), `CountSessionsAsync`
  (online + clients with an offline token), `ProbeAdminAccessAsync`; the client token kept per instance.
- `IdentityLeaverService.CutOffAsync` (link by own username + employee_id → snapshot committed on its own through
  `IIdentitySnapshotStore` → roles removed but `default-roles-*` → partial disable → logout → grants revoked → confirmed → only then
  `IdpDisabledAt`/`IsActive=false`); `RestoreAsync` (only `IdpDisabledBySeparationId == id`, roles exactly, verified);
  `ReturnAfterStatusAsync` (never a separation's login); `CutOffLoginsAsync` (the reconciliation's).
- Party (evidence `auth:idp-disabled:{n}` + counts), compensation (`auth:idp-restored:{n}`), the two safety nets on `IdpDisabledAt`
  (`IdentitySafetyNet`: retry, then the logins kept inactive and the failure counted), `supportedMax: 3` on the Auth consumer.
- `IdentityLeaverReconciler` + `IdentityLeaverReconciliationJob` (daily, `AdvisoryLockKeys.IdentityLeaverReconciliation` 4_001_015,
  tenants from the audit log), `IdentityDriftQuery`; `IdentityAdminController` (`api/auth-directory/admin`: antiforgery GET,
  `leaver-reconcile` POST, `identity-drift` GET) under the new policy `AuthDirectory.LeaverReconcile` (hr-admin, auth-directory;
  `OrgScopeCentralOnly`); meter `HRManagement.IdentityLifecycle` exported; the users screen lists «حسابات منفصلين تحتاج معالجة»;
  `AuthUsers/Edit` refuses to re-enable a login a separation took.
- Tests: `Sep062IdentityLeaverServiceTests` (14), `Sep062AuthPartyTests` (7), `SeparationCompletedConsumerTests` (adapted: the safety
  net through the cut-off) — 23/23; unit filter (P-3's + Iam05/Ops039/Ten002/Outbox/ProductionWiring/Sep062) 792/792; architecture
  guards (WriteActions, OrgScope, ModuleOverrides, InterfaceText, Gateway reach, GuardSelf) 250/250; integration subset 25 passed / 13
  skipped (`PeripheralConsumerIntegrationTests` given the lab's settings: sync off and not required). Solution build 0/0.
- Finished (UTC): 2026-12-04T09:10Z

## P2 — provisioning, readiness, the realm (P-6, P-7)

- `IdentityProvisioningService.EnsureAsync` (create or link on 409 by name + employee_id, default roles, **read-back** of employee_id,
  tenant_id, scope_org_unit_id and the roles; a provisioned-name user that lost its attributes gets them written once; `MarkFailed`);
  `EmployeeCreatedConsumer` (Pending → Ensure; ends as a party: transient with retries left rethrows, the last attempt or a business
  failure saves Failed with its message under a savepoint; sync off and not required → Pending, nothing thrown; no early exit);
  `RetryProvision` + a true `SyncFromKeycloak` (never «تمت مزامنة المستخدم» with the sync off); «فشل التزويد» on the users screen and the
  retry on the details page; the hire party (`auth:kc:{id}`; Pending/no login → `IdentityProvisioningPendingException` (TimeoutException,
  transient); Failed → faults; sync off not required → `auth:sync-off`); `HirePartyAckConsumerBase.ExecuteWithEvidenceAsync`.
- Default role `hr-employee`, `AllowedDefaultRoles` + start-up check; Production `Enabled/Required/AdminClientId`; the prod-like overlay
  mirrors them with `${ACCEPTANCE_SVC_CLIENT_SECRET}` and excludes the two negative personas from the reconciliation;
  `KeycloakDirectorySyncHealthCheck` (ready tag, 60 s cache, a users query as the proof, reason logged).
- The provisioning sends `firstName` and `lastName` (Keycloak 24's profile requires them for a user: without them the account is "not
  fully set up" and the password grant answers 400 — found by the container test).
- Realm: the manifest gives `directory-sync` exactly `realm-management` manage-users, view-users, query-users (rendered as the
  `service-account-directory-sync` user in every profile, and in the Local template) **and the built-in `roles` default scope** (found by
  the container test: Keycloak reads an admin's rights from the token's `resource_access`; the realm's default scopes are empty, so the
  client's token carried no roles → 403 even with the roles); `reconcile.sh` sections 4 (the grant, guarded to that account and those
  three roles) and 5 (the profile's missing declared attributes); its existing default-scope logic links `roles` on a live realm.
- Tests: `Sep062ProvisioningTests` (8), `Sep062DefaultRoleValidationTests` (4), realm render tests adapted (the service account is not a
  person) + 2 new, the wiring guard adapted (reconcile writes no user/group/role mapping except the one grant; `users/profile` allowed),
  `AcOps39` (one bootstrap admin beside the service account); unit 105/105. Keycloak in a container (`Ops039KeycloakRealmImportTests`, 10):
  the import grants the roles and a users query answers; reconcile repairs a live realm (roles, `roles` scope, `tenant_id`) then 0
  changes; a provisioned user keeps its three attributes, a 409 links by name + attribute, its cut-off is confirmed by real Keycloak
  (sessions 0, grants revoked, password grant refused) and its compensation gives back roles and attributes.

## P3 — the clearance, HR.Health, version 3 (P-8, P-9, P-10)

- Contracts `ISeparationClearanceItemsReported`, `ISeparationClearanceItemClosed` (+ `SeparationClearanceResolutions`,
  `SeparationClearanceItemTypes`), `ISeparationClearanceStatusChanged`; rows in the inventory and the matrix.
- Admin.Logistics: `AssetAssignment.PendingSeparationRecordId`; party/safety net mark + report (Active, ReturnedAt null); compensation
  clears its marks + Withdrawn; `ReturnAssignment` and `AssetLossApprovedConsumer` publish the closures; migration
  `20261204100347_SEP062_AssetPendingSeparation`.
- IT.Infra: `UserDevice.PendingSeparationRecordId`, `ReturnEvidenceRef`; party keeps the revocation, marks + reports devices; safety
  net the same (ticket says "reported n device(s)"); compensation restores permissions + withdraws; `ReturnFromLeaver` (ItInfraWrite,
  antiforgery, reference required); migration `20261204100358_SEP062_DevicePendingSeparation`.
- HR.Contracts: `SeparationClearanceItem` + `SeparationRecord.ClearanceStatus` / `ClearanceReportedServices`; migration
  `20261204100337_SEP062_ClearanceItems` (RLS via `TenantRlsMigrationHelper.EnableRls`; `ClearanceStatus` default `NotStarted`);
  `SeparationClearanceConsumer` (row lock per record, any order, never reopens); PLAN-60's rule changed for AssetsReturned/ItAccessRevoked
  in the ack and finalize consumers; the record's «براءة الذمة» table; HR.Health the eighth party (`Sagas:Separation:MandatoryParties`
  written out; the saga dedupes because the binder appends to the defaults); `InsuranceClosed`; `SchemaVersion = 3`; the four consumers
  accept 3.
- `SeparationWorkflowRules.AreAllPartiesAcknowledged`: an acknowledged clearance item counts (its party acknowledged; the clearance is
  shown apart); the PLAN-60 reconciler adds `InsuranceClosed` only to a record not executed yet (D14).
- Tests: `Sep062ClearanceStatusTests` (11), `Sep062ClearancePartiesTests` (6), Sep060/Wf045/Peripheral adapted; unit 1108/1108 on the
  widened filter (Sep062, Sep060, Fun002, Wf045, Outbox R1-R4, TEN-002, PartyAck, Ops039, ProductionWiring, Syr, Fun001/005, Iam05);
  architecture 444/444; integration with Testcontainers (Sep062 version + PostgreSQL, PeripheralConsumer, Int003, Fun002, Sep060*,
  G3, EndToEnd, ContractLifecycle, Msg040, CrossTenantRls, Ac33, Fun001, Ops039 Keycloak): green after two fixes (D14, and
  AreAllPartiesAcknowledged); `has-pending-model-changes` clean for HR.Contracts, Admin.Logistics, IT.Infra.
- Finished (UTC): 2026-12-04T10:47Z

## P4 — AC-SEP-62a..h, the fixture, the older classes, CI, the scripts (P-11, P-12, P-13, P-14, P-15)

- Started (UTC): 2026-12-04T10:48Z
- `AcSep62AccessClearanceTests` (`[RequiredAcceptance]`, a..h) + `AcSep62Journey.cs` (the databases, the acceptance Keycloak through
  `directory-sync`'s own credentials, the stack's overlays and readiness, the interventions' API); overlays
  `docker-compose.acceptance-sep062-sync-off.yml` (auth-directory-web's sync off) and `docker-compose.acceptance-sep062-timeout.yml`
  (hr-contracts-web's party timeout 1 minute), each applied and taken back inside its test.
- `AcceptanceLeaverFixture`: `AccountAsync` (the copy's Keycloak user once Succeeded, a generated password set through the admin API,
  never printed), `CustodyAsync` (a privileged asset through its approval), `DeviceAsync`, `InsuranceAsync`,
  `LinkedEmployeesSqlListAsync`; `AcHcm29HireContractTests.HireThroughTheSagaAsync` shared with 62d; `AcOps39…BrowserSignInAsync`
  takes a start path (62a signs in at `/ui/ess/EssPortal`: `/ui/ess/` alone answers 404 at the gateway).
- The older classes (P-13): `AcS2s42…FreeEmployeeAsync` and AcMsg40's Ac40e exclude the persona-linked employees (a separation of one
  would now cut off a persona in Keycloak); `AcSep60VpsChecks` counts the items without `InsuranceClosed`; `AcIam52VpsChecks` reads the
  sync as the release's own (no env override).
- CI: `ci-scope.json` `AcSep62AccessClearanceTests` required, group `isolated` (each class alone: it stops Keycloak, recreates two
  services); `ac-ownership.json` AC-SEP-62 (PLAN-62).
- `scripts/sep062-validate.ps1` (10 checks; `-SelfTest` 26 planted defects) and `scripts/sep062-identity-drift-report.ps1` (read-only,
  cookie/token by variable name; `-SelfTest` lists of 0/1/2) — both self-tests PASS.
- Product changes this phase needed: separation cancel through its intervention (D16), the hire party's evidence in the audit log (D17),
  a late acknowledgement replacing the finalize's placeholder (D19).
- Reference check (one read-only subagent, 20 min, 11:18Z): 1 blocker, 2 likely, 4 minor; fixed: the Prometheus sample read its
  timestamp (now the value after name and labels); 62d's later hire steps get fresh tokens after Keycloak's restart; 62h settles older
  drift with a first run before the hand-enable and asserts `drift >= 1`; the finalize/acknowledgement race (D19) + the evidence reads
  of b, c, e, f polled; the device cleanup falls back to `UserDevices/Edit` when no separation marked it. Kept: 62d writes its hire
  steps under AC-HCM-29's evidence keys `62d-hire`/`62d-down` (as AC-17's helper does; the committed evidence is restored after the
  runs); the insurance card's `Activate` is a POST with no form on the page (the action exists, `HrHealthWrite`).
- Tests: unit `Sep062Provisioning` 10/10 (with the audit evidence); integration `Sep060ExecutionTests|Sep062` 21 passed, 2 skipped
  (`Sep062ClearancePostgresTests` need `RUN_TESTCONTAINERS=true`; they run in P5's Testcontainers step); scripts' self-tests PASS;
  after the fixes: build `-warnaserror` 0/0 (2m36s), unit 512/512 (Sep062, Sep060, Fun002, Wf045, PartyAck, the policy/org-scope/
  interface-text/production-wiring/outbox guards), architecture 444/444; format clean.
- Finished (UTC): 2026-12-04T11:45Z

## Decisions (with reasons)

- **D1 (P-4) the snapshot store commits on its own scope/connection** (`IdentitySnapshotStore`), then the caller's tracked login is
  reloaded: a consumer runs in its inbox transaction and a party rolls back to a savepoint on a fault.
- **D2 (P-4) the disable is a partial update** (`{"enabled": false}`): Keycloak 24 keeps every attribute when the update carries no
  attribute map, even one the live profile does not declare (the demo's).
- **D3 (P-4) ownership**: a separation takes a login only if it was active when first touched; a login inactive locally but enabled in
  Keycloak is cut off without an owner (its compensation never re-enables it).
- **D4 (P-5) the reconciliation acts only on the drifted logins** (`CutOffLoginsAsync`), never on another active login of the same
  employee; a confirmed login whose snapshot belongs to a separation keeps that owner and snapshot.
- **D5 (P-5) a Keycloak user found without a local login** under `u_{employeeId:N}` with the employee's `employee_id` gets a local
  login (committed by the store) so its snapshot and compensation exist; without the attribute → `auth:no-account`.
- **D6 identifiers avoid the word "account"** (CodeQL's sensitive-name heuristic, PLAN-55): logins are `login`.
- **D7 `AuthUsers/Edit` refuses to re-enable a login a separation disabled** (only its compensation or PLAN-63's rehire gives it back).
- **D8 (P-7) `directory-sync` gets the built-in `roles` default client scope** beside its three roles: Keycloak evaluates admin rights
  from the token's `resource_access`; reconcile's existing default-scope logic links it on a live realm (not a role mapping).
- **D9 (P-6) the provisioning sends first and last names** (the display name split): Keycloak 24's profile requires them for a user.
- **D10 (P-8) open custody = an `Active` assignment with no return** (a pending-approval assignment is not custody yet).
- **D11 (P-9) the clearance's events of one record are serialized by a row lock** (`SELECT … FOR UPDATE` on the record) in the
  consumer's transaction; the unique index backs it; the two clearance checklist items complete when acknowledged and clear.
- **D12 (P-10) the saga dedupes `MandatoryParties`**: the configuration binder appends a configured array to the property's defaults.
- **D13 (P-10) finding: a publisher that omits `SchemaVersion` sends none; the consumer reads 0, not the interface default 3**
  (`Sep062SeparationCompletedVersionTests`); the saga now sets 3 and the four consumers accept 3.
- **D14 (P-10) the PLAN-60 reconciler adds `InsuranceClosed` only to a record not executed yet** (Draft, PendingApproval, Approved):
  an Executing/AwaitingIntervention record from before keeps its ten items (its saga started with seven parties); on the demo the 10
  Drafts get the item at the deploy's start, the 16 seeded Executing records keep 10 (AcSep60VpsChecks' «exactly 10» adapts).
- **D15 (P-9) `AreAllPartiesAcknowledged`** counts AssetsReturned/ItAccessRevoked as acknowledged when the item carries its party's
  acknowledgement: `Completed` still means every mandatory party acknowledged; the clearance is shown apart.
- **D16 (P-12 g) a separation's intervention can be cancelled, with a reason** (`ProcessInterventionsController.Cancel` publishes
  `ICancelSeparationSaga`): PLAN-60 refused it pending PLAN-63, but the deliverable (the compensation gives back only what this
  separation took) needs a product path to reach it; the record's own status after a compensation stays PLAN-63's (unchanged, visible).
- **D17 (P-11 d) the hire party's evidence is written to Auth.Directory's audit log** (`HirePartyAcknowledged`, `auth:kc:{id}` or
  `auth:sync-off` + the transaction): the hire saga keeps only the party's name, and the acceptance test must read the evidence.
- **D18 (P-13) classes that execute a separation on a seeded employee exclude the persona-linked employees**: a separation now cuts the
  login off in Keycloak, and a persona disabled there would break every later class.
- **D19 (P-12) a party's acknowledgement consumed after the saga's finalize replaces only the finalize's `saga:{Party}` placeholder**
  with the party's own evidence (and the open-items note of a clearance item still open); completion, time and source stay as the
  finalize wrote them; an item with any other evidence is untouched. Found by the reference check: the finalize can be consumed first,
  and the cut-off's evidence (`auth:idp-disabled:n`) was then lost.

## Server changes and their undo

none yet

## Open issues

none yet

## Next step

P5 — disk/memory read (23 GB free, 8 GB available at 11:20Z), `prepare-keycloak-import.ps1 -Profile Acceptance`, the images one
service at a time + the migrator, `acceptance-reset` + prod-like up (`-UseLocalBaseImages -NoBuild`), then P-14's order: journey,
AcSep62 alone twice, main, isolated classes alone, s2s42; leastpriv; lab journey/main; scripts; seeded counts; `down -v`; the
Testcontainers step with `RUN_TESTCONTAINERS=true`; the independent review.
