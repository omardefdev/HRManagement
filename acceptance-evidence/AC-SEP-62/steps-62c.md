1. Fixture: a copy with its account; its separation approved, decided and notified.
2. auth-directory-web recreated with the overlay docker-compose.acceptance-sep062-sync-off.yml → /health/ready 503, and the
   service logs the readiness check's reason (the sync required but disabled).
3. a-contracts-checker executes → the Auth.Directory party faults at once (not transient) naming the disabled sync; the record
   AwaitingIntervention.
4. auth-directory-web recreated as the compose files define it, ready; the intervention resumed → the record Completed.