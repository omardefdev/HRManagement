1. Fixture: a copy. a-contracts-maker creates and submits a Resignation; central-a approves step 1 from his inbox.
2. Negative: a-management-approver rejects step 2 from his inbox with a reason → the record Rejected with that reason, within
   30 seconds; no saga row; Payroll's rows for the copy as they were — its profile untouched (a checksum of the row; the copy's
   contract is pending, so it is Payroll's inactive placeholder: P-12's deviation), no settlement, adjustment or hold —, nothing
   written by Payroll for agency A since the submission
   (settlements, adjustments, holds), and the contract untouched.
3. Cleanup: the rejected record is cancelled with a reason by a-contracts-checker.