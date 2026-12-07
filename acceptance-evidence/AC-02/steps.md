## 02

Persona br1-mgr (agency A, scope BR1).
1. hr_core_db: the employees of BR1's subtree (the units whose materialized path starts with BR1's), as the scope resolver computes it.
2. The BR1 and BR1-department employees: lookup 200, details 200, the list searched by name shows them.
3. The employee export (Reports/ExportEmployeesCsv): its ids equal the BR1 subtree.
Negative (AC-V1-65b): the BR2 employee's details -> 403 (PLAN-52), and no row of his in the export.