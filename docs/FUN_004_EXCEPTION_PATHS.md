# مسارات الاستثناء — FUN-004

| مسار | السلوك |
|---|---|
| HR عام يفتح Medical Details | Forbid (سياسة Clinical) أو Summary غير سريري |
| توصية بلا موافقة | رفض؛ EmergencyOverride + audit مسموح |
| بطاقة تأمين منتهية | MarkExpired / Revoke؛ soft-cancel |
| إتمام تدريب بلا خطوة Enrolled | رفض |
| شهادة غير معروفة | Verify → NotFound/Invalid |
| تعيين محقق = المبلغ عنه | رفض SoD |
| إصدار تأديب أثناء Appeal Pending | CanIssue يرفض |
| مرفق غير نظيف FILE-002 | RegisterReference يفشل — رفض الربط |
| إلغاء شكوى مغلقة | مرفوض؛ soft-cancel قبل الإغلاق |
| فصل تأديبي معتمد (`Dismissal`) | لا أثر في الرواتب: ملف الأجر يبقى نشطاً، ويُفتح طلب فصل `Disciplinary` بحالة `Draft` في HR.Contracts؛ ولا ينتهي الملف إلا بـ `ISeparationCompleted` (PLAN-61) |
| ملف أجر عطّله فصل تأديبي قبل PLAN-61 | يُسرد في `api/payroll/disciplinary-deactivations`، ويعيده معتمد الرواتب ملفاً ملفاً بسبب لا يقل عن 20 حرفاً؛ لا إعادة تلقائية، ولا إعادة لموظف له تسوية نهاية خدمة أو ملف نشط آخر أو أثناء حساب رواتب |
| إغلاق قضية قانونية | لا يُنشر حدث، وإعادة الإغلاق مرفوضة على الخادم (PLAN-61) |

راجع [ADR-FUN-004](ADR-FUN-004-health-training-compliance-closure.md).
