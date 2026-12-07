AC-12 (PLAN-59 §2): on a calculated, validated run of D-PAY-22's month:
1. payroll-processor creates, calculates and validates → 200, ResultsFrozen=true.
2. payroll-processor approves → 403 (no approval role).
3. a-payroll-multirole approves → 403, the conflicting pair named.
4. payroll-processor submits; payroll-approver approves, and a-payroll-approver-2 when two are required → Approved.
5. payroll-approver posts → 403 (no poster role).
6. a-payroll-poster posts before the review → 400 «يجب أن يفتح مدقق سجل مراجعة للتشغيل ويغلقه مدقق آخر قبل الترحيل.»
7. auditor opens the review, a-auditor-2 closes it → 200.
8. a-payroll-poster posts → 200, Posted, with its disbursement batch.
In finally: a run not posted is cancelled through POST api/payroll/runs/{id}/cancel.