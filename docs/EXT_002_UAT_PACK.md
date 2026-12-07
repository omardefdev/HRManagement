# EXT-002 — حزمة UAT (Template)

توقيعات: Integration + Privacy.

| # | سيناريو | نتيجة متوقعة | توقيع |
|---|---|---|---|
| U1 | ADR + blockers | EXT-001/GOV-001/MIG-004 Satisfied؛ soft Blocked/NotStarted | |
| U2 | purpose mismatch | FAIL | |
| U3 | excess field store | FAIL | |
| U4 | mismatch review | PASS | |
| U5 | outage-as-truth / unavailable degrade | FAIL / PASS | |
| U6 | bulk harvest / stale-as-truth | FAIL | |
| U7 | correction + query audit | PASS | |
| U8 | ext002-civil-registry-validate | PASS | |
| U9 | Ext002* unit | نجاح | |

**الحالة:** Template — قالب لم يوقَّع بعد (D-V1-2، PLAN-65): يوقّعه مالك المنتج بملء عمود التوقيع (الاسم والدور والتاريخ) وربط كل سطر بمجلد دليل حي من `acceptance-evidence/` من تشغيل `main`. civil-registry contract gate pack.
