# IAM-005 — Identity Lifecycle and Cross-Agency Reconciliation

## Objective

Manage the full identity lifecycle — Joiner, Mover, Leaver (JML) — ensuring that transfers do not leave residual permissions, separations revoke all access within SLA, and feed outages never grant access by default.

## JML workflow

Machine-readable lifecycle: [`docs/iam/joiner-mover-leaver.json`](./iam/joiner-mover-leaver.json).

### Joiner

| Step | Owner | SLA |
|---|---|---|
| Create person record (or link existing golden record) | HR Core | At hire |
| Provision accounts (Keycloak realm, service accounts) | Identity Platform | ≤ 1 business day |
| Assign roles per position/grade/org-unit | SoD engine (IAM-003) | At provisioning |
| Verify no privilege overlap (separation of duties) | Compliance | Before activation |

**The Keycloak account at hire (PLAN-62, plan §2).** `IEmployeeCreated` creates the local login `Pending` (username `u_{employeeId:N}`, derived
from the employee id, never the national number), then Auth.Directory provisions its Keycloak user (`IdentityProvisioningService`):

- created, or linked on a 409 only when the existing user carries this employee's `employee_id` (or is the provisioned name `u_{employeeId:N}`
  itself, whose attributes are then written);
- given `Keycloak:DirectorySync:DefaultRealmRoles` (`hr-employee` only; the start-up refuses a role outside `AllowedDefaultRoles`);
- **read back**: `employee_id`, `tenant_id` (and `scope_org_unit_id` when known) and the default role must be in Keycloak; a lost attribute
  (a realm profile that does not declare it) is a failure, never a success. Only then `KeycloakUserId` and `IdpProvisioningStatus=Succeeded`.

A failure retries as a party does (PLAN-40); the last attempt saves `Failed` with its cause, committed with the inbox receipt, and the users'
screen lists it under «فشل التزويد» (counter `identity_provisioning_failed_total`). The directory administrator's **RetryProvision** retries
for real (the same path, read back). The hire saga's Auth.Directory party acknowledges `auth:kc:<id>` only for a `Succeeded` login (kept in
the audit log as `HirePartyAcknowledged` with the transaction); a `Failed` login faults the party into the hire's intervention; a login still
pending waits (transient). Provisioning never touches the user of a login that is inactive or cut off, and a replayed `IEmployeeCreated` for
one provisions nothing.

**The sync is required in Production** (`Keycloak:DirectorySync:Enabled=true`, `Required=true`, `appsettings.Production.json`): with it
required but disabled, without a token, or unable to query users, `auth-directory-web`'s readiness (`/health/ready`, check
`keycloak-directory-sync`) is not ready and the reason is logged (outside Development the endpoint answers the status only); the hire and
separation parties fault naming the disabled sync instead of falling back. The lab and the local profile keep the sync off and not required:
the parties fall back to the local login (`auth:sync-off`).

### Mover (transfer / reorganization)

| Step | Owner | SLA |
|---|---|---|
| Revoke source-org roles and access | Identity Platform | ≤ 4 hours |
| Assign destination-org roles | Identity Platform | After source revocation |
| Reconcile residual permissions | Scheduled scan | Daily |
| Update golden record linkage | MDM-002 | At transfer |

**The branch scope on a transfer is fail-closed (PLAN-52, D-52-4).** When `ITransferExecuted` arrives, Auth.Directory clears the transferred user's `scope_org_unit_id`: locally (`AuthUser.ScopeOrgUnitId`, audited as `ScopeClearedOnTransfer` with the old scope, the units from and to, and the transfer), and, with `Keycloak:DirectorySync:Enabled`, in Keycloak too (the attribute is removed whatever the local value; a failure retries the message, so nothing is half done). With the sync off the token keeps the old scope until the sync runs: a warning and `directory_scope_sync_skipped_total` say so (PLAN-62 makes the sync required in Production). The `branch-manager` role stays, so the user's scope is `InvalidClaim` → 403 everywhere a branch scope applies, never wider access.

**Assigning the new scope** is the directory administrator's step, after the transfer: set the user's scope to the destination unit (Auth.Directory's user screen, or `scripts/vps/add-demo-user.sh --scope-org-unit-id <unit>` for a demo user), then the user signs in again so his token carries it. Until then he keeps no branch reach. HR.Health's, HR.Contracts' and Admin.Logistics' employee snapshots follow the transfer on their own, so the new unit's records reach him once his scope is set. One receipt per transfer makes a redelivery a no-op; messages are not ordered, so a late first delivery of an older transfer is applied when it arrives.

### Leaver (separation / retirement / termination)

| Step | Owner | SLA |
|---|---|---|
| Disable interactive login | Identity Platform | ≤ 1 hour |
| Revoke API tokens / service credentials | Identity Platform | ≤ 1 hour |
| Archive and anonymize per retention policy | LEG-001 / PRV-001 | Per schedule |
| Orphan account scan | Reconciliation job | Weekly |

**The cut-off at separation (PLAN-62, plan §1).** The separation saga's Auth.Directory party runs `IdentityLeaverService.CutOffAsync` for
every login of the employee, in Keycloak itself:

1. the Keycloak user linked by `KeycloakUserId`, or found as `u_{employeeId:N}` carrying the employee's `employee_id` (never by name alone);
2. **the snapshot first**: the realm roles it is about to take (all but `default-roles-*`) are written to `IdpRemovedRolesJson`, with the
   separation as owner (`IdpDisabledBySeparationId`) when the login was active, **committed on its own** before Keycloak is touched — a
   retry reuses it and a rollback cannot lose it;
3. the roles removed, the user disabled (a partial update: no attribute is lost), its sessions ended and its offline sessions revoked;
4. **confirmed by Keycloak** (`enabled=false`, no session online or offline) before the party acknowledges `auth:idp-disabled:{n}` (with
   `auth:already-disabled`, `auth:no-idp-user`, `auth:unlinked` counts, or `auth:no-account`). Anything unconfirmed faults the party into the
   separation's intervention; a 401/403 from Keycloak is not retried as transient.

A user already disabled for another reason (security, an administrator) is left as it is in Keycloak — no role taken, no owner — and
confirmed locally (inactive, `IdpDisabledAt`). **The compensation** (a cancelled execution, including after the party faulted) gives back
only what its separation's snapshot owns: the user enabled, exactly the roles taken, read back; a login it did not disable stays disabled.
The users' screen never re-enables a login whose cut-off is confirmed (it comes back by the compensation, the status's return, or PLAN-63's
rehire). The status safety nets (`ISeparationCompleted`, `IEmployeeStatusChanged` to an ending status) run the same cut-off when the party
did not; a suspension's cut-off is given back when the suspension ends.

**The daily reconciliation** (`IdentityLeaverReconciliationJob`, every 24 hours, 10 minutes after start, one instance by advisory lock;
on demand `POST api/auth-directory/admin/leaver-reconcile`, policy `AuthDirectory.LeaverReconcile`: `hr-admin`, `auth-directory`): an
inactive login of an employee never cut off is cut off; a confirmed leaver whose Keycloak user is enabled again is disabled again
(`identity_leaver_drift_total`); what it cannot fix is listed on the users' screen («حسابات منفصلين تحتاج معالجة») with its reason.
`GET api/auth-directory/admin/identity-drift` (and `scripts/sep062-identity-drift-report.ps1`) reports, read-only, the logins without a
Keycloak user, the leavers enabled in Keycloak, the failed provisionings and that list.

## Orphan and dormant account policy

- Dormant: no login for 90 days → alert and require re-verification.
- Orphan: no matching HR record → disable within 24 hours.
- Service accounts: named owner, reviewed quarterly.

## Feed outage handling

If the authoritative identity feed is unavailable:
- **No new grants** until feed is restored (fail-closed).
- Existing access continues per last-known-good state.
- Alert within 15 minutes of feed interruption.
- Manual override requires dual approval and EVD-001 evidence record.

## Validation

```powershell
scripts/iam005-validate.ps1
```

## Related cards

- IAM-003 (role management / SoD)
- IAM-004 (service identity)
- MDM-002 (golden person record)
- INT-003 (saga coordination)
- EXT-001 (identity federation)
