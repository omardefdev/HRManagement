# FUN-003 — تحقق الإغلاق

| تحقق | دليل |
|---|---|
| ADR + journey matrix | `docs/ADR-FUN-003-movements-journey-closure.md`, `docs/fun-movements/journey-matrix.json`, `docs/FUN_003_JOURNEY_MATRIX.md` |
| MovementChecklist + AND authority + SoD | Controllers + `MovementChecklistDefaults` + SodMatrixDefaults Secondment/Loan |
| soft-cancel + Compensate | `ICancelTransferSaga` / `ICancelSecondmentSaga` + state machines + interventions Cancel |
| future / end | `MovementWorkflowRules` (تاريخ النفاذ) + Close/`ILoanAssignmentEnded` + `FUN_003_EXCEPTION_PATHS.md` |
| conflict (PLAN-72) | `MovementConflictRules` (الحركة المفتوحة وجدول التعارض للأنواع الخمسة) + `MovementConflictGuard` (قفل لكل موظف في معاملة واحدة عند كل اعتماد وتنفيذ وتفعيل) + قيود MOV072 + أهلية الموظف من HR.Core وHR.Contracts؛ الاختبارات `Mov072*` (وحدة، PostgreSQL بدور التطبيق، HTTP برمز خدمة) وAC-MOV-72a..f |
| pay effect (PLAN-73) | `MovementPayEffectService` (نقطة تطبيق واحدة عبر المطبِّق، صف لكل طلب بفهرس فريد، التعويض) + `MovementPayRules` + التقدير قبل الاعتماد (`api/internal/movement-pay-preview`) والتنفيذ بلا مبلغ + نموذج القراءة `TransferFinancialImpact`؛ الاختبارات `Mov073*` (وحدة، بنية، PostgreSQL بمستهلكات الرواتب الحقيقية بدور التطبيق، HTTP برمز خدمة) وAC-MOV-73a..f |
| Tests | `Fun003*` unit + transfer/secondment saga integration |
| UAT | `FUN_003_UAT_PACK.md` Template (لم توقَّع بعد؛ D-V1-2) |
| Reconciliation | `FUN_003_RECONCILIATION_CHECKLIST.md` |
| Backlog | FUN-003 Blocked في `04-P3` (PLAN-65)؛ TRACEABILITY محدّث |

**الحالة:** Blocked — لا دليل حي لكل النطاق (PLAN-65، D-V1-1): `AC-06` و`AC-IAM-50` يثبتان النقل، و`AC-MOV-72` (PLAN-72) النقل المتكرر والانتداب وبوابة التعارض وأهلية الموظف، و`AC-MOV-73` (PLAN-73) الأثر المالي مرة واحدة عبر المطبِّق والتقدير قبل الاعتماد؛ الإعارة بلا AC حي، وحزمة UAT قالب لم يوقَّع. كانت: Done.
