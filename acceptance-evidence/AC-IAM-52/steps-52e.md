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