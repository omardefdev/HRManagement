## 62a

1. Fixture: a copy of a-leaver (Employees/Create → IEmployeeCreated → its Keycloak user provisioned, hr-employee); its password
   set in memory through the admin API (directory-sync).
2. The copy signs in twice: a password grant (its refresh token kept) and a cookie session through the gateway (code flow).
3. Its separation (Termination, today) is approved, decided, notified and executed by a-contracts-checker on PLAN-60's path.
4. Within two minutes: the Keycloak user enabled=false, no realm role but default-roles-*, no session online or offline,
   IdpDisabledAt set and the login inactive, AccountDisabled completed with auth:idp-disabled:1.
5. A new password grant is refused; the refresh token from before is refused at its first use; the cookie session is refused at
   its first token refresh (the time from the cut-off recorded).

## 62b

1. Fixture: a copy with its account. Its separation approved, decided and notified (Keycloak up; the services' tokens cached).
2. The acceptance stack's Keycloak stopped (its compose project's container); a-contracts-checker executes.
3. → the Auth.Directory party faults after its retries (Keycloak did not answer), the record AwaitingIntervention, the intervention
   opened by the saga naming the party and the cause; no ISeparationCompleted: HR.Core's status of the copy unchanged (Active).
4. Keycloak started and ready; a-contracts-checker resumes the intervention (POST api/process-interventions/{id}/resume) → the
   party completes (auth:idp-disabled:1), the record Completed, the Keycloak user disabled.

## 62c

1. Fixture: a copy with its account; its separation approved, decided and notified.
2. auth-directory-web recreated with the overlay docker-compose.acceptance-sep062-sync-off.yml → /health/ready 503, and the
   service logs the readiness check's reason (the sync required but disabled).
3. a-contracts-checker executes → the Auth.Directory party faults at once (not transient) naming the disabled sync; the record
   AwaitingIntervention.
4. auth-directory-web recreated as the compose files define it, ready; the intervention resumed → the record Completed.

## 62d

1. A hire as AC-HCM-29 hires (requisition, offer approved and accepted, Hire, contract activated, decision, Step4Complete) → the hire
   saga. Auth.Directory provisions the hired employee's Keycloak user (create or link, hr-employee, read back): linked by
   KeycloakUserId, realm roles default-roles-* and hr-employee only, employee_id, tenant_id and scope_org_unit_id carried;
   the hire party acknowledges auth:kc:<id> (kept in the audit log); the transaction Archived.
2. Negative: Keycloak stopped right before the Hire (after the steps before it) → the provisioning fails after its retries and is
   saved Failed with its cause; «فشل التزويد» lists it for a-directory-maker. Keycloak started; the rest of the hire → the hire
   saga's Auth.Directory party faults (Failed) → its intervention.
3. a-directory-maker retries (AuthUsers/RetryProvision) → Succeeded and linked; a-contracts-checker resumes the hire intervention →
   the hire completes (Archived), the party auth:kc:<id>.

## 62e

1. Fixture: a copy with a privileged asset in its custody (Assets/CreateLegacy, handed over, approved through both steps) and a
   device (UserDevices/Create, a-it).
2. Its separation executed → the record Completed on its date (D-SEP-5); the clearance Open with two items (the asset, the
   device); the asset still InUse with its assignment open; the device still assigned; AssetsReturned and ItAccessRevoked open
   («بنود مفتوحة: 1»).
3. a-contracts-checker: the record's page shows «براءة الذمة» with no action on it; a POST to a guessed close path is refused.
4. a-logistics-maker's return without evidence → refused («دليل»), the item still open; with evidence → the item Closed.
5. a-it's ReturnFromLeaver with its reference → the device detached, its item Closed.
6. → the clearance Closed; AssetsReturned and ItAccessRevoked completed; HR.Contracts' outbox wrote the status change.

## 62f

1. Fixture: a copy with an active insurance card (InsuranceCards/Create, then Activate, a-health).
2. Its separation executed → the record Completed; the card cancelled (IsCancelled, status Revoked) with the reason
   separation-saga:<record:N>; InsuranceClosed completed with health:insurance-cancelled:1.

## 62g

1. Fixture: two copies with their accounts. The second («a-leaver-sec») is disabled for security on AuthUsers/Edit by
   a-directory-checker (hr-admin): its Keycloak user disabled by the directory's own screen.
2. hr-contracts-web recreated with docker-compose.acceptance-sep062-timeout.yml (Sagas__Separation__PartyTimeoutMinutes=1);
   hr-health-web stopped.
3. Both separations approved, decided, notified and executed. The Auth.Directory party completes for both (the first cut off; the
   second already disabled, not taken); HR.Health does not answer → the saga times out into its intervention.
4. Both cancelled through their interventions (POST api/process-interventions/{id}/cancel, with a reason) → the saga compensates:
   the first account enabled again, its realm roles exactly the snapshot's, its attributes kept (a new token carries
   employee_id); the second stays disabled.
5. PLAN-63: the cancel is the record's (through Compensating to Cancelled, with its transaction); hr-health-web started → its held
   command executes and is answered with its compensation (the saga stays Cancelled, InsuranceClosed completes nothing);
   hr-contracts-web recreated as its files define it.
6. At the end, as in every scenario, each copy's Keycloak user is left disabled (the isolation rule of P-11).

## 62h

1. Fixture: a copy with its account; its separation executed → its Keycloak user disabled (IdpDisabledAt set).
2. a-directory-maker runs the reconciliation once (it settles any older drift of the stack); then the user is enabled again by
   hand through the admin API (as an administrator's console would).
3. identity_leaver_drift_total read inside auth-directory-web; a-directory-maker posts the reconciliation (with its antiforgery
   token) → the user disabled again, no realm role but default-roles-*; the counter one higher.
4. Negative: a-contracts-maker's call → 403.