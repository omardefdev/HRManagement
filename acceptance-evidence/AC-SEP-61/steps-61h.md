1. a-disciplined's active profile closed as HandleDisciplinaryActionHandler closed it before PLAN-61 — inactive, its end now, and a
   dismissal marker of its own (the class's second named SQL allowance: the code that did it is gone; the migration's half of
   AC-SEP-61h is Sep061MigrationPostgreSqlTests').
2. payroll-approver: GET api/payroll/disciplinary-deactivations lists the profile with the marker's action.
3. Negative: payroll-processor's restore → 403; the profile still closed.
4. payroll-approver restores it with a reason of 20 characters or more → active again, no end; a history snapshot of the closed
   profile with the reason; an audit entry DisciplinaryDeactivationRestore; the report no longer lists it.
5. Cleanup: a run that fails in between restores the profile, so it is active at the end of every run.