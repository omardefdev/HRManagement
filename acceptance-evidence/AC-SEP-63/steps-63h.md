1. Fixture: a copy with an active insurance card.
2. hr-contracts-web recreated with the one-minute timeout; hr-health-web and records-archive-web stopped; the separation executed
   → the saga times out into its intervention, waiting for both.
3. hr-health-web started → its late acknowledgement recorded: HR.Health among the completed parties, only Records.Archive pending,
   the record still AwaitingIntervention; HR.Health's queue took the nine held commands (every party's command reaches every
   party's queue); the card cancelled with the separation's marker.
4. a-contracts-checker resumes the intervention → only Records.Archive is sent again: exactly one more command on HR.Health's
   queue (two if HR.Health were sent again), its card and its last change unchanged.
5. records-archive-web started → Completed; both services and hr-contracts-web restored.