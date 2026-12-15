# قائمة مصالحة رحلات الحركة (FUN-003-C)

استخدم بعد timeout / fault / cancel قبل Resume أو إغلاق التدخل على نقل أو انتداب.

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

## تعويض عند Cancel

`ICancelTransferSaga` / `ICancelSecondmentSaga` يعيدان إرسال `IExecute*Party` بـ`Compensate=true` للأطراف المكتملة (عكس الترتيب):

| طرف | تعويض v1 |
|---|---|
| Payroll | PLAN-73: تغيير عكسي واحد عبر المطبِّق (المصدر «تصحيح»، المرجع `TransferRequest:{id}:compensate`) يعيد الدرجة والأساس والوحدة والنظام من التاريخ نفسه، مرة واحدة؛ إن تغيّر ملف الأجر بعد النقل (نسخة أحدث أو طلب مقدَّم أو مجدول على نسخة النقل) يُرفض باسمه «تغيّر ملف الأجر بعد النقل؛ التعويض يحتاج مراجعة يدوية» ولا يُكتب فوق التغيير اللاحق؛ شهر محسوم منذ بداية النقل يُرفض باسمه «التعويض يمس شهراً محسوماً في الرواتب؛ يحتاج مراجعة يدوية»؛ لا صف أو «لا تغيير»: لا شيء يُلغى. يُعوَّض كلما أُرسلت خطوته ولو لم يصل إقراره. لا يمس تشغيلاً مرحّلاً |
| Auth.Directory | ACK تعويض خفيف (نطاق org) |
| HR.Core / Admin.Logistics | ACK تعويض خفيف |

Resume يعيد Dispatch للأطراف المعلّقة فقط.

Loan = مسار حدث: soft-cancel قبل Active؛ بعد Active → `ILoanAssignmentEnded`.
