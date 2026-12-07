# EXT-005 — حزمة UAT (Template)

توقيعات: API Governance + Integration Architecture.

| # | سيناريو | نتيجة متوقعة | توقيع |
|---|---|---|---|
| U1 | ADR + blockers | IAM-004/TEN-003/INT-002 Satisfied؛ PROD-007 Satisfied؛ live Blocked | |
| U2 | missing owner/SLA | FAIL | |
| U3 | breaking without bump / N-1 compat | FAIL / PASS | |
| U4 | shared DB / certified consumer break | FAIL | |
| U5 | purpose-denied export / schema incompat | FAIL | |
| U6 | throttle exceed / interop | PASS | |
| U7 | deprecation too short | FAIL | |
| U8 | exchange audit | PASS | |
| U9 | ext005-api-exchange-validate | PASS | |
| U10 | Ext005* unit | نجاح | |

**الحالة:** Template — قالب لم يوقَّع بعد (D-V1-2، PLAN-65): يوقّعه مالك المنتج بملء عمود التوقيع (الاسم والدور والتاريخ) وربط كل سطر بمجلد دليل حي من `acceptance-evidence/` من تشغيل `main`. gov data-exchange / API contract gate pack.
