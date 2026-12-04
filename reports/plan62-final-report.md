# PLAN-62 — final report: access cut off at separation, identity provisioned at hire, and a real clearance (SEP-C)

Branch `feature/plan-62-sep-access-cutoff-clearance` from `origin/main` `e75e1ed5`; release branch `release/plan-62`. The plan
([PLAN-62](../docs/acceptance-plans/PLAN-62-sep-access-cutoff-clearance.md)) is the specification; the agent prompt
([PLAN-62-AGENT-PROMPT](../docs/acceptance-plans/execution/PLAN-62-AGENT-PROMPT.md)) wins where it departs from it. The checkpoint with every
reading is [plan62-progress.md](plan62-progress.md).

<!-- DRAFT until P9: sections 2, 13 (the PR run), 14, 16 and 18 are completed with P7, P8 and the merge. -->

## 1. Summary per phase

| Phase | What it did | Commit |
|-------|-------------|--------|
| P0 | Keep-awake, preconditions, the baseline (accounts and their Keycloak users, the custody the old parties returned, the realm's sync client and profile, the paths that execute separations and hires, the demo's picture) | `63e49e7f` |
| P1 | The leaver: the cut-off in Keycloak itself (snapshot first, roles taken, user disabled, sessions ended, confirmed), the compensation limited to what its separation took, the safety nets, the daily reconciliation, the drift report | `6ce0c3a5` |
| P2 | The provisioning at hire (created or linked, `hr-employee` only, read back), the visible failure and the real retry, the hire party; the sync required in Production with its readiness; the realm's sync client roles and profile attributes | `4fbcadad` |
| P3 | The clearance: Admin.Logistics and IT.Infra report the leaver's custody and devices, their owners close each item with evidence, the record shows its clearance; HR.Health the eighth party; `ISeparationCompleted` published and read as version 3 | `48fbf624` |
| P4 | AC-SEP-62a..h, the leaver fixture's options, the older classes, CI placement, `sep062-validate.ps1` and the drift report script; the reference check | `c4018a9a` |
| P5 | Images and the prod-like stack; AC-SEP-62 twice alone, the other groups after it; leastpriv; the lab groups; the Testcontainers step; the independent review and its fixes | (P5) |
| P6 | The documents and the «الحالة» lines | (P6) |
| P7 | Local gates, the release branch, the PR | (P7) |
| P8 | The demo server, beside the PR's checks | (P8) |
| P9 | This report, the merge, the merge note | (P9) |

## 2. Commits

(Completed at P9 from `git log e75e1ed5..release/plan-62`.)

## 3. Decisions applied and deviations

Each item of the prompt's «Where this prompt departs», with its outcome:

- **`a-leaver-sec` is a second copy, not a persona:** AC-SEP-62g disables the second copy's own login for security on `AuthUsers/Edit` as
  `a-directory-checker` (`hr-admin`) before its separation; `personas.json` stays at 73. Done.
- **The strictness follows `Keycloak:DirectorySync:Required`:** Production and the prod-like stack are strict (the parties fault naming the
  disabled sync, the readiness is red); the lab and the E2E job fall back to the local login with `auth:sync-off`. Done (AC-SEP-62c).
- **A failed provisioning commits its status before the bus gives up:** the `IEmployeeCreated` consumer ends as a party does (PLAN-40): a
  transient failure with retries left rethrows, the last attempt or a non-transient one saves `Failed` (after rolling back to its savepoint)
  and returns. Done (`Sep062ProvisioningTests`, AC-SEP-62d negative).
- **The role snapshot is committed before Keycloak is touched:** `IdentitySnapshotStore` writes it in its own scope and connection (D1);
  a retry reuses it. Done.
- **The realm gives the sync client its roles and the live realm its declared attributes:** every rendered profile carries the
  `service-account-directory-sync` user with `manage-users`, `view-users`, `query-users`; `reconcile.sh` grants exactly those three to a live
  realm and adds the manifest's missing profile attributes, nothing else (D8: also the built-in `roles` default scope, linked by reconcile's
  existing default-scope logic). Done (`Ops039RenderRealmTests`, `Ops039KeycloakRealmImportTests` on a real Keycloak).
- **The readiness check proves the admin permission:** red when the sync is required and disabled, without a token, or when a users query is
  refused; cached a minute; reason logged. Done (AC-SEP-62c).
- **An account with no Keycloak user is no drift:** listed and left; the counter counts only a leaver's user found enabled. Done.
- **The status safety net never re-enables an account a separation disabled.** Done; and since the review (D21) the users' screen refuses to
  re-enable any confirmed cut-off.
- **`ReturnFromLeaver` uses `ItInfraWrite`,** a reference required. Done.
- **A compensated clearance party withdraws its items** (`Withdrawn`, marks cleared). Done.
- **A loss's closure carries the asset's `Value`**, `WrittenOff` for `DamagedBeyondRepair`, `Lost` otherwise. Done.
- **AC-SEP-62g's intervention comes from the saga's timeout** (one-minute overlay, HR.Health stopped), both restored after; the held
  command's fate recorded. Done (see §10).
- **AC-SEP-62a's old session is checked twice** (a refresh token and a cookie session). Done.
- **AcSep62 runs alone** in the `isolated` group (its CI placement in §10).
- **The evidence of record is the PR run's artifact;** nothing committed under `acceptance-evidence/AC-SEP-62/`.

Other decisions (the progress file's D1–D21, each with its reason): the snapshot store (D1), the partial disable (D2), ownership only of a login
active when first touched (D3), the reconciliation acting only on drifted logins (D4), a local login for an orphan Keycloak user of the
provisioned name (D5), no identifier named «account» (D6), the users' screen refusing a separation's login (D7, widened by D21), the `roles`
default scope (D8), first and last names sent (D9), open custody = an `Active` assignment with no return (D10), the clearance serialized by a
row lock (D11), the saga deduping `MandatoryParties` (D12), the missing `SchemaVersion` on the wire (D13), `InsuranceClosed` added only to
records not executed (D14), an acknowledged clearance item counting toward `Completed` (D15), **the separation's intervention cancellable
(D16, below)**, the hire party's evidence in the audit log (D17), persona-linked employees excluded where a class separates a seeded employee
(D18), a late acknowledgement replacing the finalize's placeholder (D19), a 409 on the provisioned name linked without the attribute (D20),
the users' screen refusing any confirmed cut-off (D21), AC-SEP-62 in a stage job of its own (D22).

**D16 — a deviation that brings part of PLAN-63 forward, without deferring anything of this plan.** PLAN-60 refused cancelling an
executing separation through its intervention until PLAN-63. AC-SEP-62g (and the plan's own deliverable: «the compensation gives back only
what this separation took») needs a product path to the compensation, so the interventions' cancel of a separation now publishes
`ICancelSeparationSaga`, gated as PLAN-63's D-SEP-6 will gate any cancelled execution (`HrContractsApprove`, a reason of 20 characters or
more). The saga compensates the parties that acknowledged, and Auth.Directory when it was the party that faulted (the review's M1). **The
record's own end after a compensation stays PLAN-63's:** it stays `AwaitingIntervention`, visible, its intervention `Cancelled`; until
PLAN-63 a new separation of that employee is refused by the open-record index. PLAN-63 owns `Compensating`/`Cancelled` for the record and
the transaction.

## 4. The cut-off

`IdentityLeaverService.CutOffAsync(employeeId, separationRecordId)`, for every login of the employee (or, with none, a Keycloak user of the
provisioned name carrying the employee's `employee_id`, given a local login first):

1. **Link:** `KeycloakUserId`, else the user `u_{employeeId:N}` only when it carries this `employee_id` (never by name alone; another
   person's user is left enabled, listed `auth:unlinked`).
2. **Already disabled for another reason** (security, an administrator) and no snapshot: left as it is in Keycloak — no role taken, no
   owner — and confirmed locally (inactive, `IdpDisabledAt`), so the reconciliation watches it (`auth:already-disabled`).
3. **The snapshot first:** the realm roles but `default-roles-*` into `IdpRemovedRolesJson`, the user id, and the separation as owner
   (`IdpDisabledBySeparationId`) when the login was active — committed on its own before any change; a retry reuses it.
4. **Take:** every realm role but the default one (one given after the snapshot is taken too, and not given back); disable (a partial
   `{"enabled": false}` that keeps every attribute); end the sessions; revoke the offline sessions (consents of every client).
5. **Confirm:** read the user back (`enabled=false`) and count the sessions online and offline (none). Only then the login is inactive,
   `IdpDisabledAt` set, and the party acknowledges `auth:idp-disabled:{n}` (`;auth:already-disabled:n;auth:no-idp-user:n;auth:unlinked:n` when
   any), or `auth:no-account`; a login with no Keycloak user is deactivated locally and listed (`auth:no-idp-user`).

**Failures** throw with the step named (`تعذّر تعطيل حساب الدخول في Keycloak: …`): a wire error, a timeout or a 5xx is transient
(`IdentityProviderUnavailableException`, retried, then the last attempt faults once); a 401/403 (or a token answer of 400) is not; a user
still enabled or sessions left after the steps fault. With the sync required and disabled the party faults naming it. The party never
acknowledges what Keycloak did not confirm; its fault opens the separation's intervention and no `ISeparationCompleted` is published.

**The compensation** (`RestoreAsync`) takes only the logins its separation owns: enables the user, assigns exactly the snapshot's roles, reads
back (enabled, roles present), then clears the cut-off fields; evidence `auth:idp-restored:{n}` or `auth:compensate-noop`. A login it did
not disable stays disabled. **The safety nets** (`ISeparationCompleted`, and `IEmployeeStatusChanged` to an ending status) run the same
cut-off when `IdpDisabledAt` is null, each in a savepoint; a suspension's cut-off is given back when it ends (`ReturnAfterStatusAsync`).

## 5. The reconciliation

`IdentityLeaverReconciler`, daily (`IdentityLeaverReconciliationJob`, advisory lock `4_001_015`, first run 10 minutes after start) and on
demand (`POST api/auth-directory/admin/leaver-reconcile`, `AuthDirectory.LeaverReconcile`, `OrgScopeCentralOnly`, antiforgery). It looks at
the logins of an employee that are inactive and never cut off, and at the confirmed cut-offs whose Keycloak user is enabled again; it acts
only on those logins (D4), never on another active login of the same employee. Exclusions: `Keycloak:DirectorySync:ReconcileExcludedUsernames`
(the acceptance stack's two negative personas). The counter `identity_leaver_drift_total` counts a leaver's user found enabled;
`identity_leaver_safety_net_failed_total` and `identity_provisioning_failed_total` count the other failures. What it cannot fix goes to the
users' screen («حسابات منفصلين تحتاج معالجة») with its reason from the audit log. The drift report
(`GET api/auth-directory/admin/identity-drift`, `scripts/sep062-identity-drift-report.ps1`) lists, read-only, the logins without a Keycloak
user by state, the leavers enabled in Keycloak (confirmed, and inactive ones never cut off — the review's L4), the failed provisionings and
that list. Its result on the stack and on the demo: §10 and §16.

## 6. The provisioning

`IEmployeeCreated` → the local login `Pending` (`u_{employeeId:N}`, never the national number) → `IdentityProvisioningService.EnsureAsync`:
create, or on a 409 link the user of that name only when it carries the employee (or is the provisioned name itself, D20); assign
`DefaultRealmRoles` (`hr-employee`); **read back** `employee_id`, `tenant_id`, `scope_org_unit_id` (a provisioned name that lost them gets them
written once and read again) and the role; then `KeycloakUserId` and `Succeeded`. A failure follows PLAN-40 (§3) and shows in «فشل التزويد»;
`RetryProvision` (and `SyncFromKeycloak`) runs the same path for real. Provisioning never touches an inactive or cut-off login, and a replayed
`IEmployeeCreated` for one provisions nothing (the review's L2). **The hire party** acknowledges `auth:kc:<id>` for a `Succeeded` login (or
`auth:sync-off` where the sync is off and not required), kept in the audit log as `HirePartyAcknowledged` with the transaction (D17); a
`Failed` login faults it into the hire's intervention; a pending one waits. **The default role** is validated at start-up against
`AllowedDefaultRoles`. **The readiness** (`keycloak-directory-sync`, tag `ready`) is red when required and disabled, without a token, or
refused a users query. **Production:** `appsettings.Production.json` sets `Enabled=true`, `Required=true`, `AdminClientId=directory-sync`; the
secret comes from `KEYCLOAK_DIRECTORY_SYNC_SECRET`.

## 7. The realm

`docker/keycloak/realm-manifest.json`: `directorySyncClient` gains `defaultClientScopes ["roles"]` and
`serviceAccountClientRoles.realm-management = [manage-users, view-users, query-users]`; `render-realm.ps1` writes the service account's user
with those client roles in every profile (plan lines `sarole`, `upattr`); the Local template carries it too. `deploy/keycloak/reconcile.sh`
learns two changes, documented in its header: section 4 grants those three roles (`kc add-roles --uid <sa> --cclientid realm-management`),
section 5 inserts the manifest's declared profile attributes the live profile lacks. Tests: `Ops039RenderRealmTests` (+2),
`ProductionWiringMatrixTests` (the reconcile guard narrowed to this one grant), `Ops039KeycloakRealmImportTests` (a real Keycloak 24: the
users query 200, the profile keeps the attributes, the offline revocation). The demo's live realm before and after: §14.

## 8. The clearance

- **Admin.Logistics:** its party (and safety net) marks each `Active` assignment with no return of the leaver
  (`PendingSeparationRecordId`) and reports them (`ISeparationClearanceItemsReported`, empty or not); evidence `admin-logistics:open={n}` or
  `:clear`. The owner closes an item by `Assets/ReturnAssignment` with proof whatever the asset (the review's L1), or by an approved loss
  (`Lost`/`WrittenOff` with `loss-report:{id:N}` and the asset's `Value`). The compensation clears its marks and withdraws its items
  (`admin-logistics:compensate-withdrawn:{n}`).
- **IT.Infra:** its party keeps the permissions' revocation, marks and reports the devices (`it-infra:perm={p}:open={n}`/`:clear`); its safety
  net the same (its ticket says «reported n device(s)»). `UserDevices/ReturnFromLeaver` (`ItInfraWrite`, antiforgery, a reference required)
  detaches the device and closes its item; `UserDevices/Edit` no longer unassigns a held device (the review's M3). The compensation restores
  the permissions and withdraws (`it-infra:compensate-restored-perm={p}:withdrawn={n}`).
- **HR.Contracts:** `SeparationClearanceItem` rows (unique per record, service and item; RLS), `SeparationRecord.ClearanceStatus`
  (`NotStarted` → `Open` → `Closed`) and `ClearanceReportedServices`; `SeparationClearanceConsumer` serializes a record's events with a row
  lock (D11), accepts reports and closures in any order (a closure before its report makes a closed row; a report never reopens), and
  publishes `ISeparationClearanceStatusChanged` on a change. **PLAN-60's rule changed:** `AssetsReturned` and `ItAccessRevoked` keep their
  party's acknowledgement and complete when their service's items are closed or withdrawn («بنود مفتوحة: n» meanwhile); the record still
  completes on its date (D-SEP-5, D15). The record's page shows «براءة الذمة» (each item, its status and evidence) with no action on it; HR
  has no path to close or exempt an item.

## 9. HR.Health and the version

HR.Health is the eighth mandatory party (`Sagas:Separation:MandatoryParties` written out; the saga dedupes, D12): its party cancels the
leaver's active insurance card with the marker `separation-saga:{id:N}` and acknowledges `health:insurance-cancelled:{n}`;
`InsuranceClosed` is the checklist's last item, added by PLAN-60's reconciler only to records not executed yet (D14). **On the wire:**
`Sep062SeparationCompletedVersionTests` found that a publisher omitting `SchemaVersion` sends none and the consumer reads 0, not the
interface's default 3 (D13). The saga now sets `SchemaVersion = 3`, and the four version-checking consumers (Auth.Directory, Admin.Logistics,
IT.Infra, IDCard) accept 3 — proved on the real saga's message.

## 10. AC-SEP-62a..h

`AcSep62AccessClearanceTests` (`[RequiredAcceptance]`), on the prod-like stack with the acceptance Keycloak and the sync required. Each
scenario takes new copies of `a-leaver` (`AcceptanceLeaverFixture`), and ends — whatever happened — with Keycloak running, every service as its
compose files define it, no intervention open, no asset or device assigned to a copy, and every copy's Keycloak user disabled. Local runs
(stack 1, 2026-12-04): **run 1 8/8 in 11 min 26 s (12:50:58Z → 13:02:28Z), run 2 on the same stack 8/8 in 10 min 15 s**; then the
`main` group 102/102 and the isolated classes after them (§13). Readings of run 1:

- **a — the cut-off.** The copy's account (provisioned at its creation, a password set through `directory-sync`) signs in twice: a password
  grant (refresh token kept) and a cookie session through the gateway (`/ui/ess/EssPortal`, code flow). Its separation (Termination, today)
  is approved, decided, notified and executed by `a-contracts-checker`. **2.6 s after the execution** the Keycloak user is disabled, its realm
  roles `[hr-employee]` taken (kept in the snapshot), sessions 2 → 0, offline sessions 0; the login inactive with `IdpDisabledAt` and its
  owner; `AccountDisabled` = `auth:idp-disabled:1`. A new password grant and the old refresh token answer `400 invalid_grant`; **the cookie
  session is refused 241 s after the cut-off**, at the gateway's token refresh (the access token's five minutes). Completed, clearance Closed.
- **b — Keycloak down.** Keycloak stopped (0.56 s) right before the execution: the Auth.Directory party faults after its retries
  («تعذّر تعطيل حساب الدخول في Keycloak: لم يُجب Keycloak عند قراءة المستخدم …»), the record `AwaitingIntervention`, the intervention names the
  party, HR.Core's status still Active (no `ISeparationCompleted`). Keycloak started and ready (15.8 s), the intervention resumed → the party
  completes (`auth:idp-disabled:1`), Completed, the user disabled.
- **c — the sync off while required.** `auth-directory-web` recreated with `Keycloak__DirectorySync__Enabled=false`: `/health/ready` 503 and
  the reason in its log; the execution faults the party at once («… المزامنة مع Keycloak معطّلة والإعداد يشترطها …»); recreated as defined
  (ready 200), resumed → Completed.
- **d — the hire.** A hire through the hire saga (as AC-HCM-29 hires): the user linked by `KeycloakUserId`, roles
  `default-roles-hrmanagement` + `hr-employee` only, `employee_id`, `tenant_id`, `scope_org_unit_id`; the party's evidence
  `auth:kc:<id> transaction=<id>`; Archived. Negative: Keycloak stopped (0.56 s) right before the Hire → `Failed` «… لم يُجب Keycloak عند إنشاء
  المستخدم …» listed in «فشل التزويد», the hire saga in its intervention (party Auth.Directory); Keycloak back (19.0 s), `RetryProvision` by
  `a-directory-maker` → Succeeded and linked («تم تزويد المستخدم في Keycloak والتحقق منه»), resumed → Archived, `auth:kc:<id>`.
- **e — the clearance.** A copy with a privileged asset (handed over and approved) and a device: executed → **Completed with its clearance
  Open, two items**; the asset InUse and its assignment Active, the device still assigned; `AssetsReturned` `false|admin-logistics:open=1`
  and `ItAccessRevoked` `false|it-infra:perm=0:open=1`, each «بنود مفتوحة: 1». The record's «براءة الذمة» has no form; a POST to a guessed
  close path answers 404. `a-logistics-maker`'s return without evidence is refused (the assignment stays Active); with evidence → its item
  Closed; `a-it`'s `ReturnFromLeaver` with a reference → Closed; **the clearance Closed**, both checklist items completed
  (`…;clearance:closed`), and HR.Contracts' outbox wrote the status change (sequence 119 → 120).
- **f — the insurance.** The copy's active card → `IsCancelled`, status Revoked, reason `separation-saga:<record:N>`; `InsuranceClosed`
  `health:insurance-cancelled:1`; the saga Completed with its eight parties.
- **g — the compensation.** Two copies; the second («a-leaver-sec») disabled for security on `AuthUsers/Edit` by `a-directory-checker`
  first. `hr-contracts-web` recreated with the one-minute party timeout, `hr-health-web` stopped; both executed; the Auth party completes for
  both (the first cut off and owned, the second already disabled, not owned); the sagas time out into their interventions; both cancelled
  through them with a reason → **the first account enabled with exactly its roles** (`[default-roles-hrmanagement, hr-employee]`) and a new
  token carrying `employee_id`; **the second stays disabled**; both sagas Cancelled; the records stay `AwaitingIntervention` (PLAN-63).
  **HR.Health's held commands ran at its restart (12:56:10Z), after both sagas were Cancelled:** their acknowledgements were ignored and
  `InsuranceClosed` stayed open — the stale command PLAN-63 owns.
- **h — the reconciliation.** After the cut-off, a first reconciliation settles the stack's older drift; the user enabled again by hand
  through the admin API; `POST …/admin/leaver-reconcile` by `a-directory-maker` → disabled again, only default roles; summary `examined 7,
  drift 1, disabled 1`; `identity_leaver_drift_total` 0 → 1 (read inside `auth-directory-web`); `a-contracts-maker` → 403; the drift report
  200.

**Its place in CI (D22):** `prodlike-identity`, a stage job of its own on its own prod-like stack (group `identity`, after
`prodLike:isolated` in `order[]`, `prodlike-final` waiting for it, timeout 47): PR #64's prodlike job took 35m34s but the nightly run of
2026-12-04 about 52 min, and AC-SEP-62's ~11 min could take `prodlike` past 60 minutes (P-14).

## 11. The existing tests and checks that changed

- `Sep060DecisionAndChecklistTests`, `Fun002SeparationJourneyTests`, `Sep060ExecutionTests` and the integration saga tests: eight parties and
  eleven steps; the parties' new evidence (`it-infra:perm=1:clear`, `admin-logistics:clear`, `auth:idp-disabled:1`). Meaning kept: each party
  acknowledged.
- `Wf045AssetApprovalLoopTests`: the premise flipped (G-SEP-06) — the separation no longer returns custody; the item is reported and open.
- `SeparationCompletedConsumerTests`, `PeripheralConsumerIntegrationTests` (version 3, the lab's settings, the provisioning service
  registered — its two auth tests had been red since P2), `Ops039RenderRealmTests`, `Ops039KeycloakRealmImportTests`,
  `ProductionWiringMatrixTests` (reconcile's one grant).
- `Sep060ExecutionTests.The_interventions_cancel_of_a_separation_needs_the_approver_and_a_reason_then_starts_the_compensation`: the premise
  flipped (D16) — renamed from `…refuses_a_separation_until_PLAN63`.
- Acceptance: `AcOps39KeycloakDataProtectionTests` (one non-service-account user; a start path for the browser sign-in),
  `AcHcm29HireContractTests` (the hire shared with 62d; fresh tokens after Keycloak's restart), `AcS2s42TrustBoundaryTests` and AC-MSG-40's
  40e (persona-linked employees excluded, D18), `AcSep60VpsChecks` (items counted without `InsuranceClosed`), `AcIam52VpsChecks` (the sync is the
  release's own).

## 12. The guards and their own negative tests

`scripts/sep062-validate.ps1` (ten checks over the code: the party confirms before acknowledging, no consumer returns or detaches, the
snapshot store, the default role, the realm's three roles, the readiness tag, HR.Health in the parties, version 3 accepted, the new actions'
policies and antiforgery, the CI placement) with `-SelfTest` (26 planted defects, each refused); `scripts/sep062-identity-drift-report.ps1
-SelfTest` (lists of 0, 1 and 2). The architecture guards (`OutboxPublishOrderingArchitectureTests` for the three events,
`WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `ModuleOverridesAreDeclaredTests`, `InterfaceTextGuardTests`, the TEN-002
tests for the new table) pass with the new actions declared.

## 13. Results

**Local (2026-12-04), the evidence of record being the PR run's artifact:**

| What | Result |
|------|--------|
| Build `-warnaserror` (Debug, after the review) | 0 warnings, 0 errors |
| Unit (the plan's filter: Sep062, Sep060, Fun002, Wf045, PartyAck, the policy/org-scope/interface-text/production-wiring/outbox guards, Iam005, Fun005, consumers) | 550/550 |
| Architecture | 444/444 |
| Integration (touched classes) / Testcontainers step (CI's filter) | 27/27 + 79 / **354 passed, 1 skipped** (`Ops038BootstrapIdempotencyTests`) |
| Scope and workflow guards (Qa066, AcceptanceCiScope, CiStepsParity, Qa041, ownership) | 138/138 |
| `sep062-validate` / `sep061-validate` / `sep060-validate` (+ `-SelfTest`) | PASS (26 / 25 / 23 planted defects refused) |
| Prod-like stack 1: journey; **AC-SEP-62 run 1, run 2**; main; isolated alone; s2s42 | 1/1; **8/8, 8/8**; 102/102; AC-INT-37 8/8, AC-MSG-40 8/8, AC-WF-44 5/5, AC-WF-45 8/8, AC-WF-46 9/9, AC-POL-47 1/1, AC-SEP-60i 1/1, AC-OPS-39 6/8 (39a's premise flipped, fixed; 39f a segfault under load); AC-S2S-42 8/9 (42i needs `kubectl`), AC-WF-46 orphan 1/1 |
| leastpriv (AC-OPS-38, AC-TEN-48) | 9/9 |
| Prod-like stack 2: **AC-SEP-62 first on a fresh stack**; journey; AC-OPS-39 alone | **8/8**; 1/1; 8/8 |
| Lab stack: journey; main | 1/1; 158 passed, 1 skipped, 1 failed (AC-HCM-31's 31e: a random seating draw marks the objector absent — a precondition outside this plan) |
| Drift report on stack 1 after every run | 0 without a Keycloak user, 0 leavers enabled, 0 failed provisionings, 0 needing attention |

**The PR run:** (completed at P9 with its link and each check).

## 14. The server

(Completed after P8.)

## 15. Changes for operators and API clients

- A leaver's Keycloak user is disabled, its realm roles taken and its sessions ended at the execution; a cancelled execution gives back only
  what it took. The users' screen refuses to re-enable a login whose cut-off is confirmed.
- The users' screen lists «فشل التزويد» (with `RetryProvision` on the user's page) and «حسابات منفصلين تحتاج معالجة».
- `POST api/auth-directory/admin/leaver-reconcile` and `GET api/auth-directory/admin/identity-drift` (policy `AuthDirectory.LeaverReconcile`:
  `hr-admin`, `auth-directory`; central only; the POST with its antiforgery token from `GET …/admin/antiforgery`);
  `scripts/sep062-identity-drift-report.ps1` with a signed-in session's cookie or a bearer token by variable name.
- The record's «براءة الذمة»; `UserDevices/ReturnFromLeaver` (a reference required); a leaver's custody returned with proof whatever the
  asset; the parties' new evidence strings (§4, §8, §9); `ISeparationClearanceItemsReported`, `ISeparationClearanceItemClosed`,
  `ISeparationClearanceStatusChanged`.
- `POST api/process-interventions/{id}/cancel` on a separation: `HrContractsApprove` and a reason of 20 characters or more.
- The sync required in Production (`Keycloak:DirectorySync:Enabled`/`Required` from the release's settings), its readiness, its secret.

## 16. For the owner

(Completed after P8: the demo's drift by state, and what the reconciliation could not fix.)

## 17. Items other plans own, and defects for later plans

- **PLAN-63:** the compensation by marker of IDCard, IT (beyond its withdrawal), Admin.Logistics (beyond its withdrawal), Payroll and HR.Core;
  the record's `Compensating`/`Cancelled` after a compensation (D16); the rehire's re-enabling from `IdpDisabledBySeparationId` and the
  snapshot; **a party's command that runs after its saga was cancelled** (62g's finding, §10).
- **PLAN-64:** the settlement held until `ISeparationClearanceStatusChanged(Closed)`, and the loss's amount as a deduction. Note: a cancelled
  execution's withdrawals also close the clearance and publish `Closed`.
- **IAM / IDA wave 2:** session lifetimes, `offline_access`, `employee_id` as a managed attribute; a real second approver for roles; IDCard's and
  IT's acknowledgements at hire.
- **Recorded, not changed** (the review's lows): a status's return re-enables an owner-less inactive login (as before, L5); a late safety-net
  report reopens the clearance while its item stays completed (L7); the readiness checks `query-users` as the plan says (a cancelled hire's
  Keycloak user stays enabled until the daily run, L9).

## 18. Timing

(Completed at P9.)

## 19. Readiness note

- **PLAN-63:** the compensation by marker; the rehire's re-enabling with `IdpDisabledBySeparationId` and `IdpRemovedRolesJson` (only a login a
  separation owns; a security-disabled one stays); the stale command after a cancel (62g); the record's end after the intervention's cancel.
- **PLAN-64:** `ISeparationClearanceStatusChanged` (v1: status, open items) and the loss's `LiabilityAmount` on `ISeparationClearanceItemClosed`.
- **PLAN-65:** the rerun of wave 1 with the sync required.
- **The fixture's new options** (`AccountAsync`, `CustodyAsync`, `DeviceAsync`, `InsuranceAsync`, `LinkedEmployeesSqlListAsync`) and
  `AcSep62AccessClearanceTests`' place in CI (§10).
