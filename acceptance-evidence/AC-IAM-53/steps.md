## 53a

1. Precondition, in before.json: no payroll run of the current month (Damascus date) covers the employee — agency A has no
   Regular run of the month, and no run of another kind holds a line of his (the seed's FinalSettlement and Correction runs
   of some months have no lines). A second run of the class on the same stack stops here: 53a freezes the month, so a
   rerun needs a fresh stack.
   Test-only precondition (psql, payroll_db): the employee's seeded pay profile gets a regime code; the seed leaves it
   empty, and the copy must be proved on a real value. (Since PLAN-55 the bank account is no field of a pay profile.)
2. payroll-processor opens the salary change form of an agency-A employee and requests a salary inside the grade's bounds
   from the first day of the current month, with a reason and a legal reference → the request's page, state PendingApproval;
   the active pay profile is the same row with the same salary.
3. Negative: payroll-processor posts the approval of his own request, on the screen and on the API → 403; the request is as
   it was. (No account holds both payroll-processor and payroll-approver; the rule «not the requester» for a user who
   holds both is proved by Iam053SalaryChangeStateMachineTests and Iam053PayrollScopeHttpTests.)
4. payroll-approver approves on the screen → Applied. The previous version is closed the day before; the new version is the
   only active one, starts on the first day of the month, holds the new salary, and carries the unit, the regime and
   the grade of the previous one. A history row of the previous version
   exists. payroll_db's outbox sequence advanced by the two events (decided, applied) and no outbox row is left.
5. payroll-processor creates the Regular run of the current month, calculates and validates it → frozen. The run's input
   snapshot of the employee names the new version and its salary, and his line's base component is the new salary for the
   whole month.

## 53b

Precondition: payroll-processor makes a request for an agency-A employee from next month (pending). It is cancelled at the end.
1. Negative: payroll-approver posts the request form (EmployeePayProfiles/Create) and the PUT alias for another employee
   → 403; that employee has no request and his profiles are as they were.
2. Negative: a-payroll-poster (the payroll role and payroll-poster only) posts DeductionTypes/Edit and PayGrades/Delete
   → 403; the deduction type, the grade and the reference change requests are as they were.
3. Negative: b-payroll-approver (agency B) reads agency A's request (API and screen), and approves it on the API and on the
   screen → 404 each; the request is still pending.
Each form post carries a token of a page its user can open, so the answer is the authorization's, not the token check's.

## 53c

1. Negative: payroll-processor requests, on the form, a salary one above the grade's maximum → 400; the page names the
   grade, its minimum and its maximum; no request row.
2. Negative: on the API, the same employee with a valid salary from the 15th of next month → 400 («أول يوم من شهر»); no row.
3. Positive control: a valid request from next month → 201, pending.
4. Negative: a second request of the same employee → 409 («طلب تغيير راتب مفتوح»); still one row.
5. The request is cancelled; the employee's pay profiles are as they were through all of it.

## 53d

Precondition: the frozen Regular run of the current month that AC-IAM-53a made (the scenarios run in the order of their names).
1. Positive: payroll-processor requests a raise from the first day of next month; payroll-approver approves → Scheduled;
   the employee's pay profiles are the same rows (nothing is applied before its date).
2. Negative: payroll-processor requests a raise from the first day of the current month for an employee of the frozen run
   (the request is accepted: it is only a request). payroll-approver approves → 409, the message names the month and the
   frozen run; the state is PendingApproval; the employee's profiles, his line and his input snapshot in the run are as
   they were.
3. Both requests are cancelled, so neither employee is left with an open request.

## 53e

The grade: one of agency A that pay profiles name, with no open request, and not G5 (the recruitment classes read G5).
1. payroll-processor posts the grade's edit form with a maximum 1000 higher, a reason and a legal reference → the request's
   page, pending; the grade row is as it was.
2. Negative: payroll-processor posts the approval of his own request → 403; still pending, the grade as it was.
3. payroll-approver approves → applied; the grade's maximum is the new one, its details page shows it, and the request's
   page and row hold the requester, the approver (another person) and the legal reference. (A page names a user by the
   span the browser fills from the gateway's registry, PLAN-67; the row holds both names as text.)
4. Negative: payroll-processor posts the grade's delete request → 409 with «لا تُحذف الدرجة»; the grade remains, and no
   request row is added.
5. The maximum is put back the same way (a request, approved by payroll-approver), so the seed's grade is as it was.