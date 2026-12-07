1. central-a raises a requisition on a vacant ALEP position, scoped to ALEP, and submits it: its approval instance is stamped
   with an ALEP unit (psql).
2. central-a submits an establishment change (as AC-POL-49 does): its instance has no unit, so it is central (D-52-1).
3. Positive: central-a's list (entityType=RecruitmentRequisition) holds the ALEP instance, and Get answers 200 for it and for the
   central one; br1-mgr's list is not empty.
4. Negative: br1-mgr's lists (all types, and requisitions) hold no instance whose unit is outside RIF or empty (psql on every id),
   and not the ALEP one; Get and History of the ALEP instance, and Get of the central instance → 404.
5. negative-invalid-scope → 403 on the list.
6. The ALEP requisition is cancelled afterwards (best effort, recorded).