## 01

Persona central-a (agency A, no branch scope).
1. hr_core_db: the tenant of the BR1, BR2 and agency-B employees (the 404 below is the tenant wall, not a missing row).
2. Lookup and details of the BR1 and BR2 employees -> 200; the list searched by each name shows them.
3. The employee export: its ids equal agency A's employees in hr_core_db.
Negative: the agency-B employee -> lookup 404, details 404, absent from the list searched by name and from the export.