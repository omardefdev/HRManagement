# قائمة مصالحة رحلة الفصل (FUN-002-C)

استخدم بعد timeout / fault / cancel قبل Resume أو إغلاق التدخل.

| # | فحص | أين |
|---|---|---|
| 1 | SeparationRecord: IsCancelled؟ SeparationEventPublished؟ EffectiveDate | HR.Contracts |
| 2 | SeparationChecklist: خطوات إلزامية + EvidenceRef + OwnerRole | HR.Contracts |
| 3 | Employee status / LegalHold | HR.Core |
| 4 | Contract terminated؟ | HR.Contracts |
| 5 | EmployeePayProfile.IsActive=false؛ التسوية (PLAN-64) بحالتها `Draft`/`OnHold`/`Approved`/`PaymentRequested`/`Paid`/`Cancelled` ومرحلتها المحجوزة (`StatusBeforeHold`)، وأسطرها لمراجعتها الحالية (`EndOfServiceSettlementLines`)، وبصمة مدخلاتها؛ الأقساط التي أخذتها (`DeductionRecords.SettledBySettlementId`)؛ الذمة على الموظف (`EmployeeReceivables`) إن كان الصافي سالباً | Payroll، صفحة «تفاصيل التسوية» و`GET api/payroll/end-of-service/settlements/{id}` |
| 6 | AuthUser.IsActive و`IdpDisabledAt` (القطع في Keycloak مؤكَّد)، `IdpDisabledBySeparationId` | Auth.Directory |
| 7 | بطاقة ملغاة / طلب revoke | IDCard |
| 8 | عهد الموظف معلَّمة (`AssetAssignment.PendingSeparationRecordId`) ومبلَّغة بنوداً في براءة الذمة — لا تُعاد آلياً | Admin.Logistics |
| 9 | وصول IT مُلغى؛ أجهزته معلَّمة ومبلَّغة — لا تُفصل آلياً | IT.Infra |
| 10 | أرشيف قيد | Records.Archive |
| 11 | SeparationSagaState CurrentState | Contracts DB |
| 12 | ProcessIntervention مفتوح؟ | api/process-interventions |
| 13 | براءة الذمة (PLAN-62): `SeparationRecord.ClearanceStatus` (`NotStarted`/`Open`/`Closed`) و`SeparationClearanceItems` (مفتوح/مغلق/مسحوب مع الدليل)؛ `AssetsReturned` و`ItAccessRevoked` تكتملان بإغلاق بنود خدمتهما | HR.Contracts، صفحة السجل «براءة الذمة» |
| 14 | `InsuranceClosed`: بطاقة التأمين ملغاة بالعلامة `separation-saga:{id:N}` (HR.Health طرف إلزامي ثامن) | HR.Health |
| 15 | `PendingRequestsClosed` (PLAN-63): طلبات الإجازة والسلف المعلقة، والإجازات المعتمدة التي تبدأ بعد تاريخ النفاذ، ملغاة بعلامة الفصل (`CancelledBySeparationId`) وسبب «إنهاء خدمة» (HR.Contracts طرف إلزامي، الأول) | HR.Contracts |
| 16 | المنصب الممول (PLAN-63): `Vacant` بنسخة `Vacated` تحمل رقم القرار، و`SeparationEffects` للفصل | HR.Core |
| 17 | الحجز (PLAN-64): «بانتظار براءة الذمة» ما دامت براءة الذمة غير `Closed` كما سمعها Payroll (`SeparationClearanceStates`)، و«بانتظار حصر الإرث» لتسوية تركة — لا يُطلب صرف محجوزة | Payroll |
| 18 | الصرف (PLAN-64): لا مبلغ يُكتب باليد ولا «مدفوعة» يدوياً؛ طلب الصرف يصنع دفعة تسوية نهائية بأمر واحد إلى الحساب المتحقق (`PaymentBatches.EndOfServiceSettlementId`)، و«مدفوعة» من تسوية الدفعة بشخصين فقط؛ الرفض أو الإرجاع يعيدها «معتمدة» بالسبب | Payroll، صفحة دفعات الصرف |

**براءة الذمة لا تؤخر اكتمال الفصل** (D-SEP-5): يكتمل السجل في تاريخه وبراءة الذمة مفتوحة، ويغلق كل بند مالكُه بدليل — إعادة العهدة
(`Assets/ReturnAssignment` بدليل، أياً كان الأصل)، أو اعتماد فقدها/شطبها (`loss-report:{id}` مع القيمة)، أو استلام الجهاز
(`UserDevices/ReturnFromLeaver` بمرجع). لا إجراء للموارد البشرية لإغلاق بند أو إعفائه.

## تعويض عند الإلغاء (PLAN-63: إلغاء حقيقي)

الإلغاء بعد التنفيذ مسار واحد: `CancelSeparationCommand` (من صفحة السجل أو عبر التدخل)، بدور `HrContractsApprove` وسبب لا يقل عن 20
حرفاً ← السجل `Compensating` ← `ICancelSeparationSaga` يرسل `IExecuteSeparationParty` بـ`Compensate=true` للأطراف المكتملة (عكس
الترتيب)، ولـ Auth.Directory إن كان الطرف المتعثر، ولـ HR.Contracts دائماً وأخيراً. كل طرف يعيد ما أخذه **هذا الفصل وحده بعلامته**، ولا
يمس صفاً أقدم، ولا يعيد بالموظف وحده:

| طرف | العلامة | التعويض |
|---|---|---|
| HR.Contracts | `Contract.TerminatedBySeparationId` (+ الحالة وتاريخ النهاية قبل الفصل)؛ `LeaveRequest/AdvanceRequest.CancelledBySeparationId` | العقد بحالته وتاريخ نهايته السابقين؛ الطلبات المعلقة `Pending` من جديد؛ الإجازات المعتمدة الملغاة تبقى ملغاة وتُسرد على معاملة الفصل «تُعاد يدوياً» (لا يُنشر اعتماد مرة أخرى) |
| Payroll | `EmployeePayProfile.DeactivatedBySeparationId`؛ استقطاعات الفصل `SourceReference=SeparationRecordId={id}` | يعيد تفعيل الملف الذي أغلقه الفصل (يرفض إن وُجد ملف أحدث نشط: «يوجد ملف أجر أحدث — يلزم تدخل»)؛ يرفض استقطاعات الفصل غير المطبقة؛ يلغي مسودة EOS فقط — تسوية معتمدة أو مدفوعة أو استقطاع مطبق ← «تسوية معتمدة — يلزم عكس مالي» (تدخل؛ لا نقل أموال) |
| HR.Core | `SeparationEffects` (المنصب الذي أخلاه) | يشغل المنصب من جديد إن بقي شاغراً بلا طلب شاغر مفتوح؛ وإلا «المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم تدخل» |
| IDCard | `IssuedCard.RevokedBySeparationId` (+ الحالة وتاريخ الإلغاء والإلغاء العاجل قبل الفصل) | كل بطاقة بحالتها السابقة حرفياً (المفقودة تبقى `Lost`) |
| IT.Infra | `SystemPermissionRecord.RevokedBySeparationId`؛ `UserDevice.PendingSeparationRecordId` | الصلاحيات التي سحبها هذا الفصل وحده تعود؛ بنود الأجهزة `Withdrawn` (PLAN-62) |
| Admin.Logistics | `AssetAssignment.PendingSeparationRecordId` | بنود العهد `Withdrawn`؛ لا تُعاد عهدة آلياً (PLAN-62) |
| Auth.Directory | `AuthUser.IdpDisabledBySeparationId` ولقطة الأدوار | يفعّل الحساب بأدوار اللقطة نفسها ثم يقرأها راجعاً؛ المعطّل لسبب آخر يبقى معطّلاً (PLAN-62) |
| HR.Health | بطاقة التأمين بعلامة `separation-saga:{id:N}` | تُعاد البطاقة التي ألغاها هذا الفصل وحده |
| Records.Archive | — | إقرار تعويض (لا أثر يُعاد) |

تعذّر تعويض طرف ← `ISeparationPartyFaulted` بـ`Compensated=true` ← تدخل، والملحمة تبقى في وضع التعويض (`IsCompensating`). الاستئناف
يرسل التعويض للأطراف المعلّقة وحدها، ولا يُنفّذ الفصل أبداً. اكتمال التعويض ← السجل والمعاملة `Cancelled` في حفظ واحد، وبنود براءة الذمة
المفتوحة `Withdrawn`. لا `ISeparationCompleted` في مسار الإلغاء.
