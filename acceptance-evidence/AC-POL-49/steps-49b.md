Profile: prod-like (PolicyEngine:Contracts.Leave=Shadow on hr-contracts-web and hr-core-web, as the Production files).
Test-only precondition (SQL): an annual leave balance for the portal's employee in the leave's year, when the seed gave none.
1. a-contracts-maker records an annual leave of three working days for the employee of employee-a (the HR page).
2. employee-a asks for two days on the self-service portal (ui/hr-core/EssPortal/Leave): HR.Core publishes ILeaveRequested, HR.Contracts creates the request Pending with its working days.
3. a-contracts-maker edits the first leave down to two days. 4. a-contracts-checker approves it.
5. psql (hr_core_db): four ledger rows, Mode Shadow, CallerClientId svc-hr-contracts, the agency's tenant, each an allow with no «حقل غير معروف في مخطط الحقائق»; the facts hash of each equals the hash of the facts its builder sends (Create 3 days, Create 2 days from the portal, Update 2 days, Approve 2 days with isSelfApproval=false).
6. Negative: sixty working days of maternity leave are recorded (Pending); the engine's own decision is an allow, and the effective Contracts.Leave version holds R-LEAVE-SELF and neither R-LEAVE-MAX nor R-LEAVE-LONG.
7. Negative: a portal request over the approved leave is created Rejected with «مرفوض آلياً: توجد إجازة معتمدة متداخلة مع هذه الفترة.» at the head of its notes; no ledger row for it (the local validation refused before the engine was asked).
8. hr-contracts-web's log: the duration of each Shadow call to HR.Core (policy_client_call ... elapsed_ms=).