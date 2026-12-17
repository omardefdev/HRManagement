# FUN-003 — تحقق الإغلاق

| تحقق | دليل |
|---|---|
| ADR + journey matrix | `docs/ADR-FUN-003-movements-journey-closure.md`, `docs/fun-movements/journey-matrix.json`, `docs/FUN_003_JOURNEY_MATRIX.md` |
| MovementChecklist + AND authority + SoD | Controllers + `MovementChecklistDefaults` + SodMatrixDefaults Secondment/Loan |
| soft-cancel + Compensate | `ICancelTransferSaga` / `ICancelSecondmentSaga` + state machines + interventions Cancel |
| future / end | `MovementWorkflowRules` (تاريخ النفاذ) + Close/`ILoanAssignmentEnded` + `FUN_003_EXCEPTION_PATHS.md` |
| conflict (PLAN-72) | `MovementConflictRules` (الحركة المفتوحة وجدول التعارض للأنواع الخمسة) + `MovementConflictGuard` (قفل لكل موظف في معاملة واحدة عند كل اعتماد وتنفيذ وتفعيل) + قيود MOV072 + أهلية الموظف من HR.Core وHR.Contracts؛ الاختبارات `Mov072*` (وحدة، PostgreSQL بدور التطبيق، HTTP برمز خدمة) وAC-MOV-72a..f |
| pay effect (PLAN-73) | `MovementPayEffectService` (نقطة تطبيق واحدة عبر المطبِّق، صف لكل طلب بفهرس فريد، التعويض) + `MovementPayRules` + التقدير قبل الاعتماد (`api/internal/movement-pay-preview`) والتنفيذ بلا مبلغ + نموذج القراءة `TransferFinancialImpact`؛ الاختبارات `Mov073*` (وحدة، بنية، PostgreSQL بمستهلكات الرواتب الحقيقية بدور التطبيق، HTTP برمز خدمة) وAC-MOV-73a..f |
| promotion (PLAN-74) | الدرجة من الرواتب (`PromotionGradeSource`، `grade-standing`) + الأهلية من قيد نظام الخدمة (`PromotionEligibilityService`: مدة الإشغال حتى تاريخ النفاذ والشاغر، بمقياس ومصدر لكل شرط) + حجز المنصب في HR.Core بفهرسين فريدين + ملحمة الترفيع بطرف الرواتب عبر `MovementPayEffectService` + سجل HR.Core المنظّم (درجة، إشغال، ندب) + الرفض والإلغاء بسبب؛ الاختبارات `Mov074*` (وحدة، بنية، PostgreSQL بدور التطبيق، HTTP برمز خدمة، تدفق كامل بالمستهلكات الحقيقية) وAC-MOV-74a..g |
| Tests | `Fun003*` unit + transfer/secondment/promotion saga integration |
| UAT | `FUN_003_UAT_PACK.md` Template (لم توقَّع بعد؛ D-V1-2) |
| Reconciliation | `FUN_003_RECONCILIATION_CHECKLIST.md` |
| Backlog | FUN-003 Blocked في `04-P3` (PLAN-65)؛ TRACEABILITY محدّث |

**الحالة:** Blocked — لا دليل حي لكل النطاق (PLAN-65، D-V1-1): `AC-06` و`AC-IAM-50` يثبتان النقل، و`AC-MOV-72` (PLAN-72) النقل المتكرر والانتداب وبوابة التعارض وأهلية الموظف، و`AC-MOV-73` (PLAN-73) الأثر المالي مرة واحدة عبر المطبِّق والتقدير قبل الاعتماد، و`AC-MOV-74` (PLAN-74) الترفيع الحقيقي: الدرجة من الرواتب والأهلية من نظام الخدمة وحجز المنصب وأثر واحد في الرواتب وHR.Core والرفض والإلغاء بسبب (دليله مجلد `AC-MOV-74`، a..g = Pass، في أثر تشغيل طلب الدمج #80 الأخضر [ci 50009498515](https://github.com/omardefdev/HRManagement/actions/runs/50009498515)، ثم أول تشغيل كامل أخضر على `main` في مذكرة الدمج)؛ الإعارة بلا AC حي، وحزمة UAT قالب لم يوقَّع. كانت: Done.
