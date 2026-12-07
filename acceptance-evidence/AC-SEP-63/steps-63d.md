1. Fixture: a copy. Its separation (Termination, today) approved, decided and notified while the copy is Active.
2. The copy Retired by the scenario's named SQL allowance (RetiredAllowanceAsync).
3. a-contracts-checker executes → HR.Core's party checks the status before it acknowledges and faults with «لا يمكن تطبيق إنهاء الخدمة
   في HR.Core: حالة الموظف «Retired» لا تنتقل إلى «Terminated».»; the record AwaitingIntervention; the intervention names HR.Core
   and carries the message; HrCoreUpdated not completed; the copy still Retired.
4. Cleanup: a-contracts-checker cancels through the intervention with a reason → the compensation runs → Cancelled.