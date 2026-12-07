# MIG-005 — حزمة UAT (Template)

توقيعات: Migration QA + Internal Audit.

| # | سيناريو | نتيجة متوقعة | توقيع |
|---|---|---|---|
| U1 | ADR + blockers | MIG-003/OBS-003 Satisfied؛ soft Blocked | |
| U2 | full accounted | PASS؛ gap=0 | |
| U3 | unexplained gap | FAIL | |
| U4 | financial variance | FAIL | |
| U5 | dual control missing | FAIL | |
| U6 | tamper evidence | FAIL | |
| U7 | checksum + samples | PASS | |
| U8 | agency wave sign-off | PASS (lab) | |
| U9 | mig005-evidence-validate | PASS | |
| U10 | Mig005* unit | نجاح | |

**الحالة:** Template — قالب لم يوقَّع بعد (D-V1-2، PLAN-65): يوقّعه مالك المنتج بملء عمود التوقيع (الاسم والدور والتاريخ) وربط كل سطر بمجلد دليل حي من `acceptance-evidence/` من تشغيل `main`. reconciliation/evidence gate pack.
