# FUN-003 — مصفوفة رحلات النقل والانتداب والإعارة والترفيع والندب

المصدر: [`fun-movements/journey-matrix.json`](./fun-movements/journey-matrix.json) · ADR: [`ADR-FUN-003-movements-journey-closure.md`](./ADR-FUN-003-movements-journey-closure.md)

## Transfer

| خطوة | إلزامي | مالك | SLA | خدمة |
|---|---|---|---:|---|
| TransferRequest | نعم | hr-movements | 24 | HR.Movements |
| TransferApproved | نعم | hr-management-approver | 48 | HR.Movements |
| FinancialImpact | نعم | payroll | 48 | Payroll |
| OrgSync | نعم | hr-core | 24 | HR.Core |
| DirectoryScope | نعم | auth-directory | 24 | Auth.Directory |
| AssetsMove | لا | admin-logistics | 72 | Admin.Logistics |
| TransferExecuted | نعم | hr-movements | 1 | TransferSaga |

**أطراف saga:** Payroll, HR.Core, Auth.Directory, Admin.Logistics.

## Secondment (انتداب)

| خطوة | إلزامي | مالك | SLA | خدمة |
|---|---|---|---:|---|
| SecondmentRequest / Approved | نعم | hr-movements / approver | 24–48 | HR.Movements |
| PayImpact / DirectoryHost | نعم | payroll / auth | 24–48 | saga parties |
| SecondmentActivated / Ended | نعم | hr-movements | 1–24 | saga + Close |

## Promotion (ترفيع) — PLAN-74

| خطوة | إلزامي | مالك | خدمة |
|---|---|---|---|
| PromotionRequest: الموظف، ثم الدرجة الحالية من الرواتب والمستهدفة من الدرجات الأعلى | نعم | hr-movements | HR.Movements + Payroll (قراءة) |
| PromotionApproved: الدرجة ثانية، شروط نظام الخدمة بمقياسها ومصدرها، التقدير المالي، أمر حجز المنصب | نعم | hr-management-approver | HR.Movements |
| PositionHeld: أقرب منصب حر في الدرجة المستهدفة (أو العودة إلى «مقدَّم» بالسبب) | نعم | hr-core | HR.Core |
| PayEffect: خطوة طرف الرواتب عبر `MovementPayEffectService` | نعم | payroll | PromotionSaga |
| PromotionExecuted (v2): الطلب منفّذ؛ الدرجة في سجل التوظيف؛ الحجز إشغال والمنصب السابق شاغر | نعم | hr-movements / hr-core | PromotionSaga + HR.Core |
| Reject / Cancel بسبب إلزامي (يُفرج عن الحجز) | — | approver / hr-movements | HR.Movements |

**أطراف saga:** Payroll وحده. الخطأ أو المهلة → تدخل (استئناف أو إلغاء يعوّض الرواتب).

## Delegation (ندب)

Approve → Execute (`IDelegationExecuted` → سجل الندب في HR.Core) → Close أو إلغاء ندب نشط (`IDelegationEnded` → السجل منتهٍ أو ملغى)؛ Reject وCancel بسبب إلزامي (PLAN-74). لا أثر مالي (D-MOV-6).

## Loan (إعارة) — event-hardened

Checklist + SoD + صلاحية مصدر/هدف؛ Activate → `ILoanAssignmentExecuted`؛ Close → `ILoanAssignmentEnded` (لا Automatonymous في FUN-003).

**قاعدة:** لا Execute/Activate قبل اكتمال الخطوات الإلزامية بدليل؛ صلاحية AND على المصدر والهدف.

**قاعدة التعارض (PLAN-72):** كل اعتماد وتنفيذ وتفعيل للأنواع الخمسة (النقل، الانتداب، الإعارة، الندب، الترفيع قيد الاعتماد)، وتسجيل
الترفيع، يمرّ بحارس واحد في معاملة واحدة بقفل لكل وكالة وموظف: حالة الموظف من مالكيها (HR.Core وHR.Contracts)، ثم الحركات المفتوحة
وجدول التعارض (تداخل الفترات؛ النقل المنفّذ منتهٍ)، ثم التغيير ورسائله. يُرى ما سيقابله القرار في صفحة التفاصيل قبله، ويُرفض بأسباب
مسمّاة؛ وحالة تتعذّر قراءتها ترفض.
