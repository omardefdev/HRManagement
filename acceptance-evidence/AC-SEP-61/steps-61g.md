1. The separation records' count, and separation_inbound_rejected_total's Judicial series on hr-contracts-web's /metrics.
2. a-compliance creates a legal case (LegalCases/Create) and closes it on its page → Closed; within 30 seconds no new separation
   record, the Judicial series unchanged. The close posted again (the page's token) → still Closed, the row unchanged.
3. Negative: an ILegalJudgmentIssued with an empty employee (as the close published it before PLAN-61) → no record; the counter's
   {source="Judicial",reason="EmployeeMissing"} rose by one.