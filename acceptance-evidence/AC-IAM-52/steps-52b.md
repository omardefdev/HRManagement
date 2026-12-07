Test-only precondition (psql, hr_contracts_db): an appointment transaction is made only by a recruitment hire (ICandidateAccepted;
AC-HCM-29 proves that path). The test writes one InProcess appointment for an active RIF employee and one for an active ALEP
employee (neither has a transaction yet), each with the employee snapshot EmployeeCreated writes for a hire.
1. Positive: br1-mgr's HireWizard list shows the RIF transaction; Step2 opens (200); Step3SubmitForApproval moves it to
   PendingApproval; Step3Approve is the management approver's (403, his role) and the state stays PendingApproval.
2. br2-mgr's list shows the ALEP transaction and not the RIF one; central-a opens the ALEP Step2 (200).
3. Negative: br1-mgr → the ALEP transaction's Step2, Step3, Step4 (GET), IssueAppointmentDecision, Step3SubmitForApproval,
   Step3Execute and CompleteMedicalStep (POST) → 404 each; his list does not show it; Index?employeeId=<ALEP employee> keeps
   QA-034's 403.
4. The ALEP transaction's row, its checklist and state history, and the decisions are read before and after: identical.
5. The two transactions and snapshots the test wrote are deleted when it ends.