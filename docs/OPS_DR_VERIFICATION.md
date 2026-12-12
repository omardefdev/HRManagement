# OPS-004 — تحقق DR (tabletop + technical)

مراجع: [OPS_DR_TOPOLOGY.md](./OPS_DR_TOPOLOGY.md)، [OPS_DR_BIA_RTO_RPO.md](./OPS_DR_BIA_RTO_RPO.md)، [OPS_DR_COMMUNICATION_TREE.md](./OPS_DR_COMMUNICATION_TREE.md).  
IaC للموقع الثانوي = **OPS-005**. استمرارية ورقية = **BCP-001**. منشآت = **PHY-001**.

## جدول التمارين

| نوع | الحد الأدنى | سكربت / وثيقة |
|---|---|---|
| Tabletop فقد إقليم | كل 6 أشهر | قائمة أدناه |
| Technical failover (lab أو secondary) | كل 3 أشهر | `scripts/dr-failover-drill.sh` |
| Failback + reconcile | مع كل technical ناجح | `scripts/dr-failback-reconcile.sh` |
| DNS check قبل cutover | كل تدريب تقني | `scripts/dr-dns-cutover-check.sh` |

## قائمة Tabletop

- [ ] سيناريو: فقد إقليم Primary (شبكة/منشأة).
- [ ] IC يعيّن الأدوار من شجرة الاتصال.
- [ ] قرار Go/No-Go وفق معايير الوثيقة.
- [ ] اختيار وضع متدهور (إن لزم) وربطه بـBCP-001.
- [ ] مراجعة ترتيب الاستعادة وأهداف RTO الرحلات P0.
- [ ] تسجيل الفجوات → بطاقات (PHY/BCP/OPS-005/…).

## قائمة Technical failover

- [ ] `kubectl kustomize` لـ`dr-secondary` و`dr-secondary-data` ناجح
- [ ] Prechecks كتالوج/HA (أو توثيق التخطي في lab)
- [ ] `bash scripts/dr-failover-drill.sh` (و`DR_APPLY=1` عند وجود عنقود ثانٍ)
- [ ] استعادة بيانات من `hrm-backups` ضمن الهدف
- [ ] `DR_TARGET_URL=https://hr-dr.example.com bash scripts/dr-dns-cutover-check.sh` → 200
- [ ] DNS cutover يدوي بعد Go — قياس RTO الفعلي
- [ ] رحلة تسجيل دخول + بوابة smoke

## قائمة Failback

- [ ] Primary صحّي
- [ ] `bash scripts/dr-failback-reconcile.sh`
- [ ] فحص Primary ثم DNS عودة
- [ ] لا فجوات reconcile غير مفسّرة

## تمارين الاستعادة على المضيف الواحد (PLAN-70)

| التاريخ | أين | النوع | RPO (عمر اللقطة عند البدء) | RTO (من بدء الأمر إلى أول دخول) | النتيجة | الدليل |
|---|---|---|---|---|---|---|
| 2026-12-11 | المختبر (المحلي) | مكوّنات: PostgreSQL مؤقت، قاعدتان، `FORCE`، مجلدان | — | 11–16 ث حتى خطوة القواعد | ناجح: الأدوار والملكية والسياسات والمنح مطابقة للمصدر | `reports/plan70-progress.md` (P-12) |
| 2026-12-11 | المحلي، مرحلة `prodlike-restore` كاملة على مكدس جديد (التشغيلات 6 و7 و9) | نسخ حقيقي، حذف كل volume، استعادة بأمر واحد من النسخة خارج الخادم، ثم الفحوص | 16 / 20 / 14 ث | 296 / 322 / 315 ث | ناجح ثلاث مرات: 18 قاعدة و2 volume، الفهرس متطابق سطراً بسطر (1027)، 51 عدّاً من `acceptance-verify` متطابقة، After 6/6 وAC-01 على النظام المستعاد | `reports/plan70-progress.md` (P6) |
| 2026-12-12 | خادم العرض، المضيف نفسه، مجموعة مخفّضة (`hrm-restore-drill`، `0367e4ba8ada`) | كل القواعد (18) والوثائق وحلقات المفاتيح (16 volume) من أحدث لقطة `verified` (`80aeccd9`)؛ تشغيل البوابة وFile.Storage والحافة وما تحتاجه | 6 792 ث (1 س 53 د) | 1 000 ث (16 د 40 ث) | ناجح: دخول عبر حافة التمرين، 3/3 أرقام وطنية كما في النظام الحي، 5/5 بصمات تخزين، الفهرس مطابق للحي (1027 سطراً)، لا اتصال بوسيط الحي ولا إشعار؛ أُزيل بلا أثر | `artifacts/plan70/vps/` (التقرير النهائي §12) |
| 2026-12-12 | CI، مرحلة `prodlike-restore` (PR #75، التشغيل 48914770213 على `2dc9495e`) | النسخ الحقيقي، حذف كل volume، الاستعادة من النسخة خارج الخادم | 13 ث | 160 ث | ناجح: 18 قاعدة و2 volume، الفهرس متطابق (1027)، 51 عدّاً متطابقة، Before 3/3، After 6/6 (AC-34، AC-OPS-70e/f)، AC-01 على النظام المستعاد | artifact التشغيل (`AC-34`، `AC-OPS-70`) |



## سجل النتائج

| التاريخ | نوع | RPO ملحوظ | RTO ملحوظ | النتيجة | إجراءات / بطاقات |
|---|---|---|---|---|---|
| | tabletop | — | — | | |
| | technical | | | | |
| | failback | | | | |

بعد أول technical ناجح: حدّث خلايا **measured** في [OPS_DR_BIA_RTO_RPO.md](./OPS_DR_BIA_RTO_RPO.md).

## إغلاق البطاقة

- [ ] ADR + BIA + topology + communication tree + verification
- [ ] overlays stub تُبنى بـkustomize
- [x] إشارة: **توفير الموقع كـIaC = OPS-005** (`terraform/envs/dr-secondary`)
