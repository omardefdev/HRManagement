1. May 2029's run (55c) holds lines of employees with no bank account: they blocked neither its calculation nor its report.
   before.json: the run's counts in payroll_db.
2. payroll-processor reads the readiness report on the API: the lines without an account are counted as in payroll_db and
   an employee without one is listed by his id.
3. payroll-processor opens the run's page: the «جاهزية الحسابات المصرفية» card shows the same counts, and lists that
   employee with a link to his bank accounts and no id as text.
4. Negative: b-payroll-processor (agency B) asks for the accounts of the agency-A employee of 55a, and tries to register one
   for him → 404 both times; nothing of the account is in the answer, and the employee's accounts are as they were.