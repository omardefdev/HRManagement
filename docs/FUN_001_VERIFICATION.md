# FUN-001 — حزمة التحقق

| تحقق | دليل | نتيجة |
|---|---|---|
| ADR + مصفوفة | [ADR-FUN-001](./ADR-FUN-001-hire-journey-closure.md), [JOURNEY_MATRIX](./FUN_001_JOURNEY_MATRIX.md) | Ready |
| Checklist evidence + Directory party | HireChecklist fields؛ Auth.Directory في MandatoryParties؛ `HirePartyAckConsumer` | OK |
| Timeout/fault/compensate/resume | CancelHire + Compensate؛ [RECONCILIATION](./FUN_001_RECONCILIATION_CHECKLIST.md) | OK |
| Exceptions | [EXCEPTION_PATHS](./FUN_001_EXCEPTION_PATHS.md) + unit/integration tests | OK |
| UAT pack | [FUN_001_UAT_PACK.md](./FUN_001_UAT_PACK.md) Template (لم توقَّع بعد؛ D-V1-2) | لم يوقَّع |

## خارج النطاق

FUN-002، ONB-001، HCM-001، FUN-006.

## إغلاق

**الحالة:** Blocked — لا دليل حي بعد (PLAN-65، D-V1-1): الدليل المنتظر `AC-15` من تشغيل Acceptance على `main`، ثم توقيع مالك المنتج (D-V1-3). كانت: «FUN-001 = Done» مع تحديث TRACEABILITY / PROCESS_SAGAS.
