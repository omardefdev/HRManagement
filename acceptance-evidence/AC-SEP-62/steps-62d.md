1. A hire as AC-HCM-29 hires (requisition, offer approved and accepted, Hire, contract activated, decision, Step4Complete) → the hire
   saga. Auth.Directory provisions the hired employee's Keycloak user (create or link, hr-employee, read back): linked by
   KeycloakUserId, realm roles default-roles-* and hr-employee only, employee_id, tenant_id and scope_org_unit_id carried;
   the hire party acknowledges auth:kc:<id> (kept in the audit log); the transaction Archived.
2. Negative: Keycloak stopped right before the Hire (after the steps before it) → the provisioning fails after its retries and is
   saved Failed with its cause; «فشل التزويد» lists it for a-directory-maker. Keycloak started; the rest of the hire → the hire
   saga's Auth.Directory party faults (Failed) → its intervention.
3. a-directory-maker retries (AuthUsers/RetryProvision) → Succeeded and linked; a-contracts-checker resumes the hire intervention →
   the hire completes (Archived), the party auth:kc:<id>.