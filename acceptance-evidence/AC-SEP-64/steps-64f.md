1. Fixture: a copy of a-leaver, terminated today → its settlement Draft (no clearance item: Closed).
2. GET and POST ui/payroll/EndOfService/Create (with amounts) → 404; POST ui/payroll/EndOfService/MarkPaid/{id} → 404.
3. a-payroll-multirole (every payroll role in one token) recalculates it with a reason → 403, then approves it → 403 (D-PAY-20:
   such a token passes no financial act); nothing changes.
4. payroll-processor recalculates it with a reason → revision 2, recalculated by him (HR.Core's service record read again);
   his approval → 403 (the recalculator holds no approval); payroll-approver, another person, approves → Approved.