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

## P5 — acceptance on the local stacks, the independent review (P-14)

- Started (UTC): 2026-12-04T11:46Z. Disk 22 GB free (≥ 12), memory 9.2 GB available, load 5–8 (the build only).
- Acceptance realm rendered (`prepare-keycloak-import.ps1 -Profile Acceptance`: 15 clients, 15 client scopes, 74 users), 11:46:17Z.
- Images: `artifacts/plan62/build-images.ps1` (one service at a time, local base images, this run's regular build-cache entries
  removed by id after each), from 11:46:22Z.
- Independent review (one fresh subagent, read-only) started 11:50Z, beside the image build (it reads only); reported 12:04Z: no high
  finding (no refuter needed), 5 medium, 10 low. Applied, with tests:
  - M1: a cancel after the Auth.Directory party faulted compensates that party too (its snapshot may own taken roles and a disabled
    user) — `SeparationStateMachine.StartCompensation`; `Sep062SagaCompensationTests` (2).
  - M2: the separation cancel through the intervention takes PLAN-63's D-SEP-6 gate early (`HrContractsApprove`, reason ≥ 20
    characters); the record's own end after a compensation stays PLAN-63's (D16, deviation in the report); `Sep060ExecutionTests`'
    cancel test renamed and widened (L10).
  - M3: `UserDevices/Edit` keeps a held device assigned (only `ReturnFromLeaver`, with evidence, closes its item).
  - M4: the separation's already-disabled branch confirms the cut-off locally (inactive, `IdpDisabledAt`, no owner, no snapshot): the
    reconciliation watches it and the leavers' list no longer keeps it as unconfirmed; `AuthUsers/Edit` refuses to re-enable any confirmed
    cut-off (D7 widened, D21); `Sep062AuthUsersEditTests` (3).
  - M5: every scenario ends by cancelling its records' open interventions (waiting for the compensation) and leaving each copy's Keycloak
    user disabled; 62d cancels a hire intervention it opened.
  - L1: a leaver's custody returns with proof whatever the asset (`AssetHandoverRules.ReturnNeedsProof`); L2: provisioning refuses an
    inactive or cut-off login, and a replayed `IEmployeeCreated` for one provisions nothing; L4: the drift report lists inactive logins never
    cut off that are enabled in Keycloak; L6: the placeholder replacement keeps a `;clearance:closed` suffix.
  - Not changed, recorded: L3 (a 409 user of the provisioned name `u_{employeeId:N}` without `employee_id` is linked: the name carries the
    employee id; its attributes are then written and read back — D20); L5 (a status's return re-enables an owner-less inactive login, as
    before PLAN-62); L7 (a late safety-net report reopens the clearance while the item stays completed: the clearance tells the truth);
    L8 (D14 widens a rollback's reach to the Drafts: goes into the OPS rollback note, P6); L9 (readiness checks `query-users`, as the plan
    says; a cancelled hire's Keycloak user stays enabled until the daily run).
  - Found while testing: `PeripheralConsumerIntegrationTests`' auth scope lacked `IdentityProvisioningService` (2 tests red since P2);
    registered.
- After the fixes: build `-warnaserror` 0/0 (5m03s); unit 550/550; integration 27/27 on the touched classes (+79 of the wider filter);
  architecture 444/444; format clean. Images of the four touched services rebuilt (12:26:40Z → 12:32:16Z).
- Images: all 16 built one at a time 11:46:22Z → 12:08:51Z (22.5 min, ~60–180 s each, free 21.7 → 20 GB); the four touched rebuilt after
  the review 12:26:40Z → 12:32:16Z (5.6 min). The migrator waits for leastpriv (only that stage uses it).
- Load before the stack: 12.6 (the owner's `hrm-keycloak` restarting, untouched); started at 7.82 (< 8 CPUs), 12:33:15Z.
- **Stack 1 (prod-like):** `acceptance-reset` + `acceptance-up -Profile ProdLike -UseLocalBaseImages -NoBuild`: 12:33:18Z → 12:49:09Z
  (**15 min 51 s**), first attempt, verification Pass; `auth-directory-web` ready 200 with the sync required; the four SEP062 migrations in
  `__EFMigrationsHistory`; 73 seeded logins.
- **prod-like journey** (`RecruitmentToHireJourneyProdLikeE2ETests`, the E2E project): 1/1, 33 s (12:50:15Z → 12:50:52Z) — the hire with
  a real Keycloak account (the first attempt failed in 247 ms for want of `KEYCLOAK_HR_GATEWAY_CLIENT_SECRET`: the local runner now loads
  the job's `.env` values as `Import-StackEnvironment` does; not a product failure).
- **AC-SEP-62 run 1** (alone, 12:50:58Z → 13:02:28Z): **8/8 first attempt, 11 min 26 s.** f 12:51:32Z, d 12:53:13Z, b 12:54:21Z, g
  12:56:47Z, e 12:57:20Z, c 12:57:57Z, a 13:02:15Z, h 13:02:28Z. Readings: a — cut-off 2.6 s after the execution, sessions 2 → 0,
  offline 0, roles `[hr-employee]` taken (snapshot), password grant and old refresh token `400 invalid_grant`, the cookie session refused
  241 s after the cut-off (the gateway's refresh at the access token's expiry); b — Keycloak stopped in 0.56 s, started and ready in 15.8 s,
  the intervention «تعذّر تعطيل حساب الدخول في Keycloak: لم يُجب Keycloak …», HR.Core's status Active, resumed → Completed,
  `auth:idp-disabled:1`; c — readiness 503 with the reason logged, the intervention «… المزامنة مع Keycloak معطّلة والإعداد يشترطها», restored
  200, resumed → Completed; d — the hire's user linked with `default-roles-hrmanagement` + `hr-employee`, its three attributes, `auth:kc:<id>
  transaction=<id>`, Archived; negative: Keycloak stopped 0.56 s / back 19.0 s, `Failed` «… لم يُجب Keycloak عند إنشاء المستخدم …», the hire
  intervention, RetryProvision → Succeeded, resumed → Archived; e — Completed with the clearance Open (2 items), the asset InUse and
  assigned, the device assigned, `false|admin-logistics:open=1` and `false|it-infra:perm=0:open=1` («بنود مفتوحة: 1»), no form in the
  clearance table, a guessed close path 404, the return without evidence refused, both closed with evidence → Closed, the outbox sequence
  119 → 120; f — the card `true|4|separation-saga:<id>`, `InsuranceClosed` `health:insurance-cancelled:1`, the saga Completed with eight
  parties; g — the first copy's roles back exactly (`[default-roles-hrmanagement, hr-employee]`) and `employee_id` in a new token, the second
  (disabled for security) still disabled, both sagas Cancelled, the record AwaitingIntervention; **HR.Health's two held commands ran at
  12:56:10Z, on its restart, after both sagas were Cancelled** (acks ignored, `InsuranceClosed` left open — PLAN-63's stale command); h —
  counter 0 → 1, summary `examined 7, drift 1, disabled 1`, a-contracts-maker 403, identity-drift 200.
- **AC-SEP-62 run 2** (same stack, 13:02:40Z → 13:12:59Z): **8/8, 10 min 15 s**; h examined 14, drift 1 (the counter restarts with
  `auth-directory-web`, recreated by c).
- **CI placement (D22):** PR #64's prodlike job took 35m34s, the nightly run of 2026-12-04 on the same base ~52 min (it failed on
  AC-WF-46j's orphan check — «تعذّر الوصول إلى محرك الاعتماد» — a known s2s42 flake, not ours); with AC-SEP-62's ~11 min it could pass 60
  minutes, so per P-14 the class has a stage job of its own: group `identity` after `prodLike:isolated` in `order[]`, `prodlike-identity` in
  `stageJobs` and the matrix of `ci.yml` (timeout 47: ~31 min × 1.5), and `prodlike-final` waits for it; `docs/CI_AND_TESTING.md` says so.
- **prod-like main after AC-SEP-62** (19 classes, one process, 13:13:14Z → 13:32:27Z): **102/102**, 19 min 7 s.
- **isolated, each alone** (13:32:3xZ → 13:58:02Z): AC-INT-37 8/8 (2m34s), AC-MSG-40 8/8 (2m30s), AC-WF-44 5/5, AC-WF-45 8/8, AC-WF-46 9/9,
  AC-POL-47 1/1, AC-SEP-60i (the sweep) 1/1 (5m49s); **AC-OPS-39 6/8**: 39a's premise flipped — the realm's user count (113) is no longer
  the persona count (73): with the sync required every employee a class creates gets its provisioned user `u_…`; the test now counts the
  people the import brought (neither provisioned nor a service account) — rebuilt, rerun on stack 2. 39f: `admin-logistics-web` exited
  139 (segfault) when the test recreated all fifteen services at once (load 9–12; P-2's known failure) — restarted (`docker start`, ready
  at 13:53:35Z, during the sweep), rerun on stack 2.
- **s2s42** (overlays `-s2s42.yml` + `-wf46.yml`, hr-core-web, admin-logistics-web, idcard-web recreated, 13:58:39Z): AC-S2S-42 8/9 — 42i
  the known local-only failure (no `kubectl`); AC-WF-46 orphan 1/1 (last night's CI flake did not show).
- Scripts on the stack: `sep062-validate` PASS (+ `-SelfTest` 26), `sep061-validate` PASS (+ 25), `sep060-validate` PASS (+ 23);
  `sep062-identity-drift-report.ps1` as `a-directory-maker` (bearer by variable name): 0 logins without a Keycloak user, 0 leavers enabled,
  0 failed provisionings, 0 needing attention — after both AC-SEP-62 runs and every group. Seeded counts at the start (the stack's
  verification): DATA-AUTH 73, DATA-DIRECTORY 64, DATA-SEPARATION 86. `acceptance-evidence-summarize` on both runs: AC-SEP-62 proven, 0
  fail. (A first call with a wrong parameter name rewrote the committed `acceptance-evidence/summary.*`: restored with `git checkout`.)
- Stack 1 down with its volumes 14:04:10Z → 14:04:16Z; no `hrm-acceptance` container or volume left.
- Acceptance project rebuilt (39a, the class's comment) `-warnaserror` 0/0; the scope and workflow guards (Qa066, AcceptanceCiScope,
  CiStepsParity, Qa041, ownership) 138/138 with the new stage job.
- Migrator image (`hr-migrate:local`): compose build 14:06:42Z → 14:27:55Z (21 min), free 20 → 11 GB; this plan's four superseded
  service images (revision `c4018a9a`, dangling) and this run's eight regular cache entries removed by id → 15 GB (PLAN-61's dangling
  migrator and older images left as they are).
- **leastpriv** (`acceptance-job.ps1 -Profile ProdLike -Stage prodLike:leastpriv -NoBuild`, 14:28:33Z → 14:39:49Z): the test projects
  built in Release (80 s), the stack 221 s, `AcOps38FirstBootTests` + `AcTen48LeastPrivilegeTests` **9/9** (5 min 59 s): the SEP062
  migrations applied by the migrator under forced row security, a second migrator run applies nothing (`secondRunMigrationsApplied: 0`). No
  `hrm-leastpriv` container or volume left (`.env.leastpriv` is git-ignored).
- `origin/main` still `e75e1ed5` (14:17Z): no merge needed.
- **Stack 2 (prod-like):** 14:40:18Z → 14:55:54Z (15 min 36 s), verification Pass. **AC-SEP-62 first on the fresh stack** (as
  `prodlike-identity` runs it, 14:56Z → 15:07:47Z): **8/8, 11 min 39 s** (third run); the journey 1/1 (18 s); **AC-OPS-39 alone 8/8**
  (5 min 36 s: 39a counts the imported people beside the provisioned users; 39f passes with the load normal). Down with volumes
  15:14:06Z → 15:14:12Z.
- **Lab stack:** 15:14:17Z → 15:29:40Z (15 min 23 s), verification Pass (the sync off and not required: the parties' fallback). **journey**
  (`RecruitmentToHireJourneyE2ETests`) 1/1 (34 s); **main** (54 classes) **158 passed, 1 failed, 1 skipped** in 12 min 22 s — the failure is
  AC-HCM-31's 31e precondition (`RequireData`: «the objecting applicant was marked absent in this run (seating order) — rerun after
  reset»), a random draw of the competition's seating, nothing PLAN-62 touches (recorded, not chased; CI's lab-main runs it fresh); the
  skip is `Ac09ShadowPolicyTests.Shadow_enforce…` (not required, as before). Down with volumes 15:43:13Z → 15:43:18Z.
- `AcSep62VpsChecks.cs` written for P8 (five checks: the release and the four migrations, the sync's readiness and the release's settings,
  the live realm read-only from Keycloak's database, the reconciliation once with nothing disabled and the drift's counts, a record's
  clearance with no action); the acceptance project builds `-warnaserror`.
- **Testcontainers step** (CI's filter `Category=Testcontainers&Category!=ObjectStorage`, `RUN_TESTCONTAINERS=true`, 15:44:20Z →
  16:01:51Z): **354 passed, 1 skipped** (`Ops038BootstrapIdempotencyTests`, gated on its own image run; leastpriv proved the same), 17 min 24 s.
- Format clean on every changed C# file.
- Finished (UTC): 2026-12-04T16:03Z
- Documents drafted beside the stack (P6): IAM_005, KEYCLOAK_AND_SECRETS, FUN_005/FUN_002 checklists, PROCESS_SAGAS, the seven «الحالة»
  lines, the OPS section without its deploy table.

## P6 — the documents (P-16)

- Started 16:03Z. Committed `18962b64` (docs: IAM_005, KEYCLOAK_AND_SECRETS, FUN_005/FUN_002 checklists, PROCESS_SAGAS, CI_AND_TESTING,
  the OPS section without its deploy table, the seven «الحالة» lines, the final report's draft). `origin/main` = `e75e1ed5`: no merge.
- Finished (UTC): 2026-12-04T16:04Z

## P7 — local gates, the release branch, the PR (P-19)

- Started 16:03Z. The PR's description committed (`02380147`). Release build `-warnaserror` 16:03:23Z → 16:08:32Z: 0/0 (5 min 9 s).
- The Testcontainers step is P5's (354/1 at 16:01Z): nothing it builds or tests changed since.
- A first fresh-clone run of the CI steps started 16:09Z and was stopped by its PIDs after 30 s: the server checks named `e2e-hr-admin`
  where P-17 names `hradmin`, and a change after the push would rerun CI; fixed and committed (`f760ca55`) before the push.
- Local CI steps, run 1, in a fresh clone of `f760ca55` (`/home/omar/plan62-ci-clone`, compiler servers off; `run-steps.sh --all
  --continue-on-error`, skipping the Testcontainers step, the coverage trio and `Verify Docker builds`; 16:16Z → 17:00:00Z, 44 min):
  **85 passed, 2 failed, 5 not run and named.** The two failures were real: `Pol049RulesInventoryTests` (no row in
  `docs/policy-rules-inventory.csv` for the new `SeparationClearanceRules.cs`: `scripts/policy-inventory.ps1` wrote it, as
  SeparationWorkflowRules' row) and `Sep062SeparationCompletedVersionTests` (the test polled the shared in-memory SQLite connection while
  the IDCard consumer used it: it now waits for that consumer's consumption and the idle bus, then reads once; 5/5 after). Unit 7,723 of
  7,724, architecture 444, integration (in-memory) 696 of 697 (+4 skipped). Fixed in `0e8391da`; run 1's summary kept under
  `artifacts/plan62/ci-local-run1`.
- Local CI steps, run 2, in a fresh clone of `0e8391da` (17:08Z → 17:54:54Z, 46 min 50 s): **87 passed, 0 failed, 5 not run and named**
  (Integration tests (Testcontainers): P5's native run, 354/1; Coverage gate, Install ReportGenerator, Generate coverage report: they follow
  it; Verify Docker builds: the images were built here one at a time). Unit 7,724, architecture 444, integration (in-memory) 697 (+4 skipped).
- `plan035-prepush.ps1` (17:55:11Z → 17:56:22Z): gitleaks, actionlint, cilocal (the five named by `-AllowNotRun`), forbidden, nonprod,
  signatures — **PASS**.
- `release/plan-62` = `origin/main` `e75e1ed5` + the feature merged `--no-ff` (`6c298949`, tree `96e74133` identical to `0e8391da`'s); its
  upstream to main removed before the push. **One push** 17:56:43Z. **PR #65** opened 17:57:10Z
  (https://github.com/omardefdev/HRManagement/pull/65), bound in the app.
- Finished P7 (UTC): 2026-12-04T17:57Z

## P8 — the demo server (P-17, P-18), beside the PR's checks

- Started 17:58Z. SSH `hrm`; the demo runs `efcac7c22d4f` (on `origin/main`); 21 GB free (≥ 15).
- **Backup** 17:57:49Z: `/opt/hrm/backups/pre-plan62-20261204T175749Z` (700, files 600): `pg_dumpall.sql` 100,093,112 bytes, 17
  `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified.
- **The picture again (read-only)**: the data picture (logins, employees, custody, devices, IT separation tickets, insurance, separation
  records) **identical to P0's** (1,432 lines); the realm from a one-off sibling container (640 MiB): `directory-sync` present, its service
  account with no `realm-management` role, the profile username/email/firstName/lastName only, 24 users with the same roles as P0, the
  sync's token 200 and its users query 403 — identical. `KEYCLOAK_DIRECTORY_SYNC_SECRET` present (no `init-secrets` run).
- **The older checks' eight picture checks on the old tag**, no variables (to record today's values), each alone: a first chain stopped
  after one check (`dotnet test` read the list from stdin; the runner now gives it `/dev/null`); then 18:08Z → 18:24:58Z: AC-PAY-54, 55,
  56, 58, AC-LVA-57 pass; AC-PAY-59 and both AC-SEP-60 fail only for want of their variables, as predicted. Their recordings kept under
  `artifacts/plan62/vps/pre-recordings/`; `older.env` (20 values: the payroll pictures, AC-SEP-60's statuses `Draft|t|10;Executing|f|16`,
  linked 2, contracts and employees by status, the tags set to `6c2989498f62`, SEP061's) and `sep062.env` (tag, 24 enabled realm users).
- **GHCR build** of `release/plan-62` (`6c2989498f62`): `deploy.yml action=build`, run 47393427055, 18:02:23Z → 18:14:28Z (12 min 5 s):
  17 image jobs green (Trivy-clean, signed); deploy and rollback skipped.

| # | Time (UTC) | Change | Undo |
|---|-----------|--------|------|
| 1 | 17:57:49 | Backup `/opt/hrm/backups/pre-plan62-20261204T175749Z`, verified | delete the folder when not needed |
| 2 | 18:02–18:14 | GHCR images `6c2989498f62` (Actions) | none needed |
| 3 | 18:26:06–18:34:06 | Deploy `6c2989498f62` (previous `efcac7c22d4f`), first attempt, 480 s: pull 164, up 191 (the bootstrap's migrations 88 — the four SEP062 —, reconcile 37: `directory-sync`'s roles default scope linked, its service account granted `manage-users view-users query-users`, the profile's declared attributes added `tenant_id scope_org_unit_id acceptance_fixture employee_id`, 3 changes), all healthy after 15 s; smoke 50 pass, 0 fail, 1 warning (the client-side port check) | `scripts/vps/deploy.ps1 -Rollback` (possible, not advised: see the OPS rollback note) |
- P8 preliminaries (read-only): `ssh hrm-vps` → `hrm`; the demo runs `efcac7c22d4f` (16 containers), on `origin/main`; 21 GB free.
- **The eight pictures after the deploy, before anything wrote** (with `older.env`, each alone, 18:35Z → 18:48:48Z): **8/8**. Every value
  they record compared before/after: one difference, the predicted one — PartyAck checklist items 203 → 213 (D14: the reconciler gave the 10
  Drafts their `InsuranceClosed`).
- **`AcSep62VpsChecks`** (18:49Z → 18:52:50Z, each alone): **5/5 first run** — the release (16 containers on `6c2989498f62`, healthy; each
  SEP062 migration applied once and the last of its context); the sync (Production, no override, `appsettings.Production.json` Enabled and
  Required with `directory-sync`, `/health/ready` 200, no «not ready» line); the realm read from Keycloak's database (`manage-users`,
  `query-users`, `view-users`; `roles` default scope; the profile declares `employee_id`, `tenant_id`, `scope_org_unit_id`,
  `acceptance_fixture`); the reconciliation once as `hradmin` (examined 75, drift 0, **disabled 0**, without a Keycloak user 75, failed 0,
  attention 75; enabled realm users 24 before and after); a record's page (an Executing record: «براءة الذمة» shown, «لم تبدأ», no form).
- **The drift report for the owner** (`scripts/sep062-identity-drift-report.ps1` with `hradmin`'s session cookie through the browser
  sign-in, 18:55Z; local file `artifacts/plan62/vps/drift-report-demo.txt`, not committed): 500 logins without a Keycloak user (425 active,
  75 inactive; all with an employee), 0 leavers enabled in Keycloak, 0 failed provisionings, 75 needing attention («لا مستخدم مرتبط في
  Keycloak»).
- **The older server checks** (90, each alone, `older.env` + `sep062.env`, `--blame-hang-timeout 20m`; 18:56:43Z → 22:17:40Z, 3 h 21 min):
  **87 of 90 at first**; `AC_WF_46_vps_the_sweeps_run_and_the_metrics_exist` rerun alone (22:18:40Z) passed — it reads the last 5,000 lines
  of `idcard-web`'s log, which the checks before it had filled (the sweep runs every 10 minutes and had run: 22:08, 22:18) → **88 of 90**;
  the two: `AC_POL_47` the migration (its local file left with the Windows machine, since PLAN-53) and `AC_POL_49` the migration (the template
  drafts of PLAN-59's checks) — as in PLAN-61. The AC-LVA-57 Arabic attendance tour took ~16 min (12 in PLAN-61), inside the hang guard.
- `scripts/vps/smoke.ps1 -RequireIntegrationWiring` (22:18:45Z → 22:19:40Z): 50 pass, 0 fail, 1 warning (the client-side port check).
- Finished P8 (UTC): 2026-12-04T22:20Z
- **PR #65's first run:** `Acceptance stage (prodlike-identity)` red — AC-SEP-62 7/8 (stack 548 s, the class 9 min 44 s): 62h read the
  drift counter 0 → 0 although the reconciliation reported drift 1 (the exporter's scrape cache on a fast runner). Fixed (`29ee2b77`: poll
  up to 15 s for the rise), built `-warnaserror`, formatted, pushed 19:00:24Z; no local stack beside the server suites. The demo keeps
  `6c2989498f62` (the later commits change tests and documents only).
- **PR #65's second run** (`29ee2b77`): `prodlike-identity` red again, 7/8 (stack 437 s, the class 9 min 9 s) — 62h passed; 62g read the
  first copy's realm roles between the compensation's enable and its giving back of the roles (`[default-roles-hrmanagement]`). The
  give-back ends by restoring the local login after reading the user and the roles back: the check now waits for that (`083731b6`), built,
  formatted, pushed 19:59:15Z. Both CI findings were races in the test's reads, not in the product; the other reads of the class already
  wait for the cut-off's last step (`IdpDisabledAt`).
- **PR #65's third run** (`083731b6`, run 47413931059): **`prodlike-identity` green** (20:18:27Z → 20:39:28Z, 21 min: AC-SEP-62 8/8),
  `prodlike` and `prodlike-final` green, the lab stages, cycle, policy, leastpriv, E2E, CodeQL and Gitleaks green. **`CI` red on a runner
  fault:** 34 unit tests that start PowerShell crashed with «System.IO.FileLoadException: The given assembly name was invalid» (the name
  arrived corrupted, «PublicKeyToken=b0ﾰ», exit 134) — the same tests passed on the two runs before and locally (7,724/7,724); `meta` and
  the `Acceptance` aggregate followed it. The failed jobs re-run (`gh run rerun --failed`, attempt 2) at 20:56:18Z; no code changed.


## P9 — the final report, the merge, the merge note

- Started 22:20Z. `reports/plan62-final-report.md` completed (19 sections), committed `76af12ef` and pushed 22:21:52Z; its run 47437450835
  (documents only) reused 47413931059 and was green (CodeQL and Gitleaks run anew), 22:44:14Z.
- **PR:** https://github.com/omardefdev/HRManagement/pull/65 — 17 checks green: Gitleaks, CodeQL, CI, E2E, Acceptance images, the stages
  lab-main, lab-rest, prodlike, **prodlike-identity**, prodlike-cycle, prodlike-policy, prodlike-final, leastpriv, meta, Acceptance, Reuse
  check, Dedupe post-merge run (the run of record 47413931059; its failed `CI` job re-run on a runner fault, then `meta` and `Acceptance`).
- **Merged by agent on owner instruction (UTC): 2026-12-04T22:44:32Z** — `gh pr merge 65 --merge`, merge commit `47991f7f`
  («Merge pull request #65 from omardefdev/release/plan-62»).
- `git switch main; git pull --ff-only`: `main` = `origin/main` = `47991f7f`. Post-merge run 47440848333 (push, 22:44:5xZ): **success**
  (Gitleaks, the dedupe of the tested tree; the heavy jobs skipped as designed).
- The working tree after the server checks: their rewrites of committed `acceptance-evidence/` restored (`git checkout`); their untracked
  outputs (four `summary.md`, a replay report) moved to `artifacts/plan62/run-outputs/`; nothing of them committed.
- Keep-awake (`systemd-inhibit`, PID 473041) stopped by its PID at the end.
- This note: local branch `docs/plan-62-merge-note` (not pushed, no PR), for the next plan to bring in.
- Finished (UTC): 2026-12-04T22:47Z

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
- **D20 (P-6) a 409 on the provisioned name `u_{employeeId:N}` links a user without `employee_id`** (the name is derived from the employee
  id; the attributes are then written and read back, and a lost one is a failure); a user of another name is linked only with the attribute.
- **D21 (M4) `AuthUsers/Edit` refuses to re-enable any login whose Keycloak cut-off is confirmed** (a separation's, a status that ends
  access, the reconciliation's): it comes back by the compensation, the status's return or a rehire; the daily run would otherwise disable
  it again. A login only deactivated locally is still enabled there.
- **D22 (P-14) AC-SEP-62 runs in a stage job of its own** (`prodlike-identity`, group `identity`): see P5.

## Server changes and their undo

none yet

## Open issues

none yet

## Next step

None for PLAN-62: merged. The next plan brings in `docs/plan-62-merge-note`. For PLAN-63: the final report's readiness note (the
compensation by marker, the rehire's re-enabling from `IdpDisabledBySeparationId` and the snapshot, the stale command after a cancel, the
record's end after the intervention's cancel).
