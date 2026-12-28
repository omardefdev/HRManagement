# FUN-006 — حزمة UAT (Template)

| # | سيناريو | نتيجة متوقعة | توقيع |
|---|---|---|---|
| U1 | إنشاء عنصر رقمي بتصنيف ret-archive-docs | checklist Classified/Ingested + custody | |
| U2 | PlaceLegalHold ثم RequestDisposal | رفض | |
| U3 | RequestDisposal ثم Approve بنفس المستخدم | رفض SoD | |
| U4 | Approve بمستخدم مختلف بعد انتهاء الاحتفاظ | DisposalRecord + ApprovedBy | |
| U5 | ربط ملف رقمي لم يكتمل فحصه | رفض مع السبب؛ وبعد الفحص تؤخذ البصمة والحجم من مخزن الملفات | |
| U6 | AttestCompleteness | CompletenessAttestation ثابت | |
| U7 | EmployeeCreated يكتب OrgUnitId | حدث قابل للتصفية بالجهة | |
| U8 | Rebuild مرتين | نفس fingerprint | |
| U9 | مستخدم فرع gap-analysis لجهة أخرى | Forbid | |
| U10 | مستخدم فرع بدون طلب إجمالي وطني | أرقام الجهة فقط | |
| U11 | Export workforce CSV | 202 + تحميل | |
| U12 | قائمة «عناصر الأرشيف» بتصفية ← «تصدير الجرد» ← صفحة المهام ← تنزيل | 202 ثم ملف CSV بعناوين عربية وبعدد أسطر القائمة نفسه (فوق 50,000 صف: ملف ZIP واحد من ملفات متتابعة)؛ أمين أرشيف الفرع يحصل على عناصر موظفي فرعه وحدهم | |

**الحالة:** Template — قالب لم يوقَّع بعد (D-V1-2، PLAN-65): يوقّعه مالك المنتج بملء عمود التوقيع (الاسم والدور والتاريخ) وربط كل سطر بمجلد دليل حي من `acceptance-evidence/` من تشغيل `main`. التوقيع الخارجي ضمن UAT-001.
