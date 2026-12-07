1. Precondition, in before.json: agency A has no run that touches January to June 2028 (the months of this class). A second
   run of the class on the same stack stops here: a rerun needs a fresh stack. Two agency-A employees are picked.
2. payroll-processor enters an adjustment of +50,000 for the first and of −20,000 for the second on the screen;
   payroll-approver approves both (a manual input counts only after a second person approved it).
3. payroll-processor creates and calculates the Regular run of January 2028. It validates (before PLAN-56 an adjustment
   with an amount failed the whole cycle): calculated, validated, frozen. Each of the two lines carries its adjustment,
   and its net is gross − deductions + adjustments.
4. payroll-processor submits it; payroll-approver approves it. The total at the approval is noted.
5. The independent review a posting needs: acc-auditor opens it and acc-a-auditor-2 closes it, through the gateway.
6. a-payroll-poster posts it. The run's total is the approved total, to the unit; it is the sum of the lines' nets the
   API returns; the batch carries the same amount; and the two payslips (GET api/payroll/payslips/{line}) show the
   adjustments beside the gross and the deductions.