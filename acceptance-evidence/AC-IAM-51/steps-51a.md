1. a-ess-supervisory (hr-employee + hr-core-supervisory), a-ess-approver (hr-employee + hr-management-approver) and employee-a open
   /ui/ess/EssPortal and /ui/hr-core/EssPortal (200) and a stylesheet each page links (200).
2. Negative: a-ess-supervisory POST /ui/ess/Shifts/Create → 404 (Denied:EssNotExposed in the gateway's audit), POST
   /ui/hr-core/Shifts/Create/Ess → 403; no Shift row is added (psql).
3. Negative: a-ess-approver POST /ui/ess/Delegations/Create and /ui/ess/EmployeeCorrections/Approve/{id} → 404; the correction
   central-a requested stays Pending.
4. The approver's own path (PLAN-50) still works: a-ess-approver approves the same correction on /ui/hr-core/EmployeeCorrections/Approve.