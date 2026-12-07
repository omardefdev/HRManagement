# STR-001 — حزمة UAT (Template)

توقيعات: Program Board + Product + Architecture.

| # | سيناريو | نتيجة متوقعة | توقيع |
|---|---|---|---|
| U1 | قراءة ADR + charter | سوريا + 14 محافظة + رحلات حرجة | |
| U2 | envelope-matrix vs required-indicators | كل id موجود | |
| U3 | تشغيل str001-envelope-validate | PASS؛ لا تخفيض تحت floors | |
| U4 | syria-interim → ASS-SYR-CENSUS | مرتبط؛ SYR-002 Blocked | |
| U5 | Workload/dataset يفصل lab عن CAP | نص صريح | |
| U6 | Assumption register بمالك/تاريخ | صفوف مكتملة | |
| U7 | Exclusions تمنع national scale بلا وثيقة | EXCEPTION متوافق | |
| U8 | Growth 2x scenario | مؤشرات مضاعفة + أسئلة CAP | |
| U9 | Independent review slot | مقيّم أو waiver | |
| U10 | Str001* unit | نجاح | |

**الحالة:** Template — قالب لم يوقَّع بعد (D-V1-2، PLAN-65): يوقّعه مالك المنتج بملء عمود التوقيع (الاسم والدور والتاريخ) وربط كل سطر بمجلد دليل حي من `acceptance-evidence/` من تشغيل `main`. الاعتماد الداخلي للمغلف؛ التعداد الرسمي لاحقاً SYR-002؛ الحمل الوطني CAP-001.
