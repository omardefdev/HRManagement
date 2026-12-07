## 04

The guessed id is agency B's employee (hr_core_db says so).
1. central-a: lookup -> 404, details -> 404 (the tenant filter: the row is not in agency A's view); the list searched by the name and
   the export hold no row of it.
2. br1-mgr: lookup -> 403 (the scope filter finds no key of his; PLAN-52).
3. Row security: as hr_core_app with app.current_tenant = agency A, SELECT of the id -> 0 rows; with agency B -> 1.