1. Fixture: a copy with its account. Its separation approved, decided and notified (Keycloak up; the services' tokens cached).
2. The acceptance stack's Keycloak stopped (its compose project's container); a-contracts-checker executes.
3. → the Auth.Directory party faults after its retries (Keycloak did not answer), the record AwaitingIntervention, the intervention
   opened by the saga naming the party and the cause; no ISeparationCompleted: HR.Core's status of the copy unchanged (Active).
4. Keycloak started and ready; a-contracts-checker resumes the intervention (POST api/process-interventions/{id}/resume) → the
   party completes (auth:idp-disabled:1), the record Completed, the Keycloak user disabled.