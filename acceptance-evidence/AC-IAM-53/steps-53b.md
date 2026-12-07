Precondition: payroll-processor makes a request for an agency-A employee from next month (pending). It is cancelled at the end.
1. Negative: payroll-approver posts the request form (EmployeePayProfiles/Create) and the PUT alias for another employee
   → 403; that employee has no request and his profiles are as they were.
2. Negative: a-payroll-poster (the payroll role and payroll-poster only) posts DeductionTypes/Edit and PayGrades/Delete
   → 403; the deduction type, the grade and the reference change requests are as they were.
3. Negative: b-payroll-approver (agency B) reads agency A's request (API and screen), and approves it on the API and on the
   screen → 404 each; the request is still pending.
Each form post carries a token of a page its user can open, so the answer is the authorization's, not the token check's.