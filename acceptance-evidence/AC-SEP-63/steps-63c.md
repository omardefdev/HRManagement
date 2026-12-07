1. Fixture: a copy with an active card (IDCard's approval path) and an active insurance card.
2. hr-contracts-web recreated with docker-compose.acceptance-sep062-timeout.yml (one-minute timeout); hr-health-web stopped.
3. The separation executed; once IDCard acknowledged (the card Revoked), idcard-web stopped and the separation cancelled on the
   record's page → the compensation waits for IDCard and times out into its intervention: the record AwaitingIntervention, the
   saga AwaitingIntervention with IsCompensating kept and the compensation's timeout as its reason.
4. The intervention resumed while idcard-web is still stopped → the record and the saga Compensating again.
5. idcard-web started → IDCard's compensation completes → Cancelled; the card Active again.
6. Negative: from the cancel on, the record is never Executing and the saga never AwaitingParties (every state polled is kept).
7. hr-health-web started → its held execution answered with its compensation (the insurance card changed and back as before);
   hr-contracts-web recreated as its files define it.