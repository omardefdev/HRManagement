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