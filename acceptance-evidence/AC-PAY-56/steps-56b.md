1. Precondition, in before.json: agency A has no run of February 2028; the employee 56a raised is found by its adjustment.
2. payroll-processor creates, calculates and submits the Regular run of February 2028.
3. Negative: payroll-approver rejects it without a note. 400; the run is still under review at revision 1, with its lines.
4. payroll-approver rejects it with a note. The run is a draft at revision 2, neither frozen nor validated; the rejected
   version is kept as a revision (its number, its line count, its total, a fingerprint, the note); its lines are gone.
5. payroll-processor enters an adjustment for the employee (approved by payroll-approver) and calculates the same run
   again. It validates at revision 2, and the employee's line carries the adjustment.
6. payroll-processor submits it again; payroll-approver approves it.
7. Negative: payroll-processor asks to calculate the approved run. 400; the run is as it was.