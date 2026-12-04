# قائمة مصالحة رحلة الفصل (FUN-002-C)

استخدم بعد timeout / fault / cancel قبل Resume أو إغلاق التدخل.

| # | فحص | أين |
|---|---|---|
| 1 | SeparationRecord: IsCancelled؟ SeparationEventPublished؟ EffectiveDate | HR.Contracts |
| 2 | SeparationChecklist: خطوات إلزامية + EvidenceRef + OwnerRole | HR.Contracts |
| 3 | Employee status / LegalHold | HR.Core |
| 4 | Contract terminated؟ | HR.Contracts |
| 5 | EmployeePayProfile.IsActive=false؛ EOS Draft/Cancelled/Paid | Payroll |
| 6 | AuthUser.IsActive و`IdpDisabledAt` (القطع في Keycloak مؤكَّد)، `IdpDisabledBySeparationId` | Auth.Directory |
| 7 | بطاقة ملغاة / طلب revoke | IDCard |
| 8 | عهد الموظف معلَّمة (`AssetAssignment.PendingSeparationRecordId`) ومبلَّغة بنوداً في براءة الذمة — لا تُعاد آلياً | Admin.Logistics |
| 9 | وصول IT مُلغى؛ أجهزته معلَّمة ومبلَّغة — لا تُفصل آلياً | IT.Infra |
| 10 | أرشيف قيد | Records.Archive |
| 11 | SeparationSagaState CurrentState | Contracts DB |
| 12 | ProcessIntervention مفتوح؟ | api/process-interventions |
| 13 | براءة الذمة (PLAN-62): `SeparationRecord.ClearanceStatus` (`NotStarted`/`Open`/`Closed`) و`SeparationClearanceItems` (مفتوح/مغلق/مسحوب مع الدليل)؛ `AssetsReturned` و`ItAccessRevoked` تكتملان بإغلاق بنود خدمتهما | HR.Contracts، صفحة السجل «براءة الذمة» |
| 14 | `InsuranceClosed`: بطاقة التأمين ملغاة بالعلامة `separation-saga:{id:N}` (HR.Health طرف إلزامي ثامن) | HR.Health |

**براءة الذمة لا تؤخر اكتمال الفصل** (D-SEP-5): يكتمل السجل في تاريخه وبراءة الذمة مفتوحة، ويغلق كل بند مالكُه بدليل — إعادة العهدة
(`Assets/ReturnAssignment` بدليل، أياً كان الأصل)، أو اعتماد فقدها/شطبها (`loss-report:{id}` مع القيمة)، أو استلام الجهاز
(`UserDevices/ReturnFromLeaver` بمرجع). لا إجراء للموارد البشرية لإغلاق بند أو إعفائه.

## تعويض عند Cancel

`ICancelSeparationSaga` (أو CancelSeparation soft-cancel بعد النشر) يعيد إرسال `IExecuteSeparationParty` بـ`Compensate=true` للأطراف المكتملة (عكس الترتيب):

| طرف | تعويض v1 |
|---|---|
| Payroll | إلغاء مسودة EOS (`EosStatus.Cancelled`) — **ليس** PAY-003 Reverse لراتب مرحّل |
| Auth.Directory | يعيد ما أخذه هذا الفصل وحده (PLAN-62): الحسابات التي يملكها (`IdpDisabledBySeparationId`) تُفعَّل في Keycloak بأدوار اللقطة نفسها ثم تُقرأ راجعاً؛ الحساب المعطّل لسبب آخر يبقى معطّلاً. ويُعوَّض أيضاً إن كان قد تعثّر بعد لقطته |
| Admin.Logistics / IT.Infra | يسحبان علاماتهما ويغلقان بنودهما `Withdrawn` (PLAN-62)؛ IT يعيد الصلاحيات |
| IDCard / Archive / HR.Core / HR.Health | ACK تعويض خفيف (وسم evidence) — التعويض بالعلامة لـ PLAN-63 |

Resume يعيد Dispatch للأطراف المعلّقة فقط. إلغاء التنفيذ عبر التدخل (`POST api/process-interventions/{id}/cancel`) يتطلب دور الاعتماد
(`HrContractsApprove`) وسبباً لا يقل عن 20 حرفاً؛ ومصير السجل بعد التعويض (يبقى `AwaitingIntervention` ظاهراً) لـ PLAN-63.
