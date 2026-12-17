# قائمة مصالحة رحلات الحركة (FUN-003-C)

استخدم بعد timeout / fault / cancel قبل Resume أو إغلاق التدخل على نقل أو انتداب أو ترفيع.

| # | فحص | أين |
|---|---|---|
| 1 | Transfer/Secondment/Loan: IsCancelled؟ EffectiveDate/StartDate؟ Status | HR.Movements |
| 2 | MovementChecklist: خطوات إلزامية + EvidenceRef + OwnerRole | Movements DB |
| 3 | TransferSagaState / SecondmentSagaState CurrentState | Movements DB |
| 4 | ProcessIntervention مفتوح؟ | api/process-interventions |
| 5 | OrgUnitSnapshot للمصدر والهدف | Movements |
| 6 | Employee org assignment | HR.Core |
| 7 | صف `MovementPayEffect` للطلب (النتيجة، طلب التغيير، يسري من، الفرق المعلّق، التعويض)؛ غيابه مع حدث نهائي يُعدّ `movement_pay_effect_missing_total` (PLAN-73) | Payroll |
| 8 | نطاق org في الدليل | Auth.Directory |
| 9 | تذكرة أصول (إن وُجدت) | Admin.Logistics |
| 10 | ILoanAssignmentEnded نُشر عند إغلاق إعارة؟ | bus / outbox |
| 11 | ترفيع (PLAN-74): `Status` و`HoldState` و`ExecutionId`/`ExecutionAttempt` للطلب، و`PromotionSagaStates.CurrentState` للمحاولة | HR.Movements |
| 12 | ترفيع: صف `PromotionPositionHolds` للطلب (محجوز، مُفرج، مشغول) ومنصبه؛ لا منصب محجوز ومطلوب للتعيين معاً؛ لا موظف في منصبين | HR.Core |
| 13 | ترفيع: صف `MovementPayEffect` للمحاولة (النوع 2، `MovementRequestId` = معرّف المحاولة) وطلب التغيير `PromotionRequest:{id}`؛ ودرجة سجل التوظيف (`PayGradeCode`، `GradePromotionRequestId`) | Payroll / HR.Core |
| 14 | ندب: صف `DelegationRecords` للطلب وحالته (نشط، منتهٍ، ملغى) | HR.Core |

## تعويض عند Cancel

`ICancelTransferSaga` / `ICancelSecondmentSaga` / `ICancelPromotionSaga` (PLAN-74) تعيد إرسال `IExecute*Party` بـ`Compensate=true` للأطراف المكتملة (عكس الترتيب):

| طرف | تعويض v1 |
|---|---|
| Payroll | PLAN-73: تغيير عكسي واحد عبر المطبِّق (المصدر «تصحيح»، المرجع `TransferRequest:{id}:compensate`) يعيد الدرجة والأساس والوحدة والنظام من التاريخ نفسه، مرة واحدة؛ إن تغيّر ملف الأجر بعد النقل (نسخة أحدث أو طلب مقدَّم أو مجدول على نسخة النقل) يُرفض باسمه «تغيّر ملف الأجر بعد النقل؛ التعويض يحتاج مراجعة يدوية» ولا يُكتب فوق التغيير اللاحق؛ شهر محسوم منذ بداية النقل يُرفض باسمه «التعويض يمس شهراً محسوماً في الرواتب؛ يحتاج مراجعة يدوية»؛ لا صف أو «لا تغيير»: لا شيء يُلغى. يُعوَّض كلما أُرسلت خطوته ولو لم يصل إقراره. لا يمس تشغيلاً مرحّلاً |
| Payroll — ترفيع (PLAN-74) | تغيير عكسي واحد عبر المطبِّق يعيد الدرجة والأساس من التاريخ نفسه، مرة واحدة؛ إن لم يُطبَّق شيء سُجّل ذلك فلا تطبّق خطوة متأخرة شيئاً؛ وإن تغيّر ملف الأجر بعده: «تغيّر ملف الأجر بعد الترفيع؛ التعويض يحتاج مراجعة يدوية». الطلب يبقى معتمداً بحجزه |
| Auth.Directory | ACK تعويض خفيف (نطاق org) |
| HR.Core / Admin.Logistics | ACK تعويض خفيف |

Resume يعيد Dispatch للأطراف المعلّقة فقط.

Loan = مسار حدث: soft-cancel قبل Active؛ بعد Active → `ILoanAssignmentEnded`.
