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