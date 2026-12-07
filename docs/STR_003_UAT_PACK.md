# STR-003 — حزمة UAT (Template)

توقيعات: Product Management + Program.

| # | سيناريو | نتيجة متوقعة | توقيع |
|---|---|---|---|
| U1 | ADR + journeys | أربع رحلات | |
| U2 | 14 slug مطابقة Gateway/Pilot | موجودة في الكتالوج | |
| U3 | Ready ⇒ ملفات uat/runbook/slo | validate PASS | |
| U4 | opsCatalogId ∈ REL-003 | انضمام صحيح | |
| U5 | Agency contract Included/Excluded | walkthrough | |
| U6 | Feature flag gate | Pilot Ready فقط | |
| U7 | REL_001 يشير لـSTR-003 | رابط | |
| U8 | لا «متاحة» لـNotReady | EXCEPTION | |
| U9 | Str003* unit | نجاح | |
| U10 | منصة postgres/rabbitmq غير UI جهة | serviceTier=platform | |

**الحالة:** Template — قالب لم يوقَّع بعد (D-V1-2، PLAN-65): يوقّعه مالك المنتج بملء عمود التوقيع (الاسم والدور والتاريخ) وربط كل سطر بمجلد دليل حي من `acceptance-evidence/` من تشغيل `main`. كتالوج وحدات منتج؛ ONB/تراخيص لاحقاً.
