1. Precondition, in before.json: February's approved run (56b) is found, with its state.
2. payroll-processor sends validate for it. 400, with a message that says a validation does not bring back a run that was
   sent for review, approved, posted, reversed or cancelled. The run's state, revision, flags, total and lines are as
   they were.