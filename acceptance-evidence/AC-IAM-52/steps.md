## 52a

1. central-a adds a shift to the catalogue (central, D-52-3) for the roster assignments.
2. br2-mgr (ALEP) and br1-mgr (RIF) each make, through their own screens, a Diwan correspondence, a statistics report and an
   inspection visit of their branch, an attendance record of their branch's employee, a roster with an assignment of that
   employee, and a key position with a succession plan and a candidate.
3. Positive: br1-mgr's lists of the six screens show RIF's records; his employee export (Reports/ExportEmployeesCsv, the export
   a branch manager reaches here: the six screens have none) holds the RIF employee.
4. Negative: the same lists show ALEP's records to central-a and not to br1-mgr; his export has no ALEP employee.
5. Negative: br1-mgr, on ALEP's records — attendance details, edit (GET and POST), delete, create for the ALEP employee; roster details, add and remove an assignment, delete; key position edit (GET and POST)
   and delete; succession plan details, add and remove a candidate, delete, a plan on ALEP's key position; Diwan,
   statistics, inspection, roster and key position created in ALEP's unit, Diwan for the ALEP employee; and an ALEP employee
   assigned on his own RIF roster → 404 each. The shift catalogue refuses his write (403). An edit of his own attendance
   record posted with the ALEP employee and another date answers as an edit (200) and moves nothing: the form binds the
   status and the note only (PLAN-57).
6. The rows of ALEP's records (count and md5 of every column), his own attendance record (its employee, day, status and
   note), and the rows a refused write would add are read by psql before and after: identical, and no refused row exists.
7. negative-invalid-scope (branch-manager with a scope that names no unit) → 403 on the attendance details and the roster list.

## 52b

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

## 52c

1. br1-mgr orders supplies for RIF; a-logistics-checker (central) approves; br1-mgr fulfils it and records the receipt; br1-mgr
   records a maintenance of the RIF custody asset (AcceptanceAssetBr1).
2. br2-mgr orders supplies for ALEP.
3. Positive: br1-mgr's supply order, receipt and maintenance lists show RIF's records; br2-mgr's order list shows ALEP's.
4. Negative: his supply order list does not show the ALEP order; the ALEP order's details, edit (GET and POST), add line, cancel,
   fulfil and the receipt form for it → 404; an order in ALEP's unit → 404; an inventory item and a vendor → 403 (D-52-3).
5. The ALEP order's row, its lines and receipts, and the rows a refused write would add are read before and after: identical.

## 52d

1. central-a raises a requisition on a vacant ALEP position, scoped to ALEP, and submits it: its approval instance is stamped
   with an ALEP unit (psql).
2. central-a submits an establishment change (as AC-POL-49 does): its instance has no unit, so it is central (D-52-1).
3. Positive: central-a's list (entityType=RecruitmentRequisition) holds the ALEP instance, and Get answers 200 for it and for the
   central one; br1-mgr's list is not empty.
4. Negative: br1-mgr's lists (all types, and requisitions) hold no instance whose unit is outside RIF or empty (psql on every id),
   and not the ALEP one; Get and History of the ALEP instance, and Get of the central instance → 404.
5. negative-invalid-scope → 403 on the list.
6. The ALEP requisition is cancelled afterwards (best effort, recorded).

## 52e

Test-only precondition (psql, hr_core_db): an internal vacancy comes from a requisition published internally (AC-HCM-26 proves
that path). The test copies the seeded vacancy (its unit is an HQ section) into a RIF vacancy, and into an ALEP vacancy with a
copy of the seeded application for the ALEP employee; neither copy has a requisition.
1. Positive: br1-mgr opens the RIF vacancy (200) and his marketplace list shows it; central-a opens the ALEP vacancy (200) and
   lists it.
2. Negative: br1-mgr → the ALEP vacancy's details, PromoteFromInternal with its application, and ChangeApplicationStatus on it
   → 404; his marketplace list does not show it.
3. Central control: central-a's PromoteFromInternal on the same application is not a 404 (the action refuses an application
   with no requisition), so the 404 is the scope's answer.
4. The vacancy and application rows and the recruitment applications are read before and after: identical.
5. The copies the test wrote are deleted when it ends.