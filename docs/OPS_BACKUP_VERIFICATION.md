# OPS-003 — قائمة تحقق النسخ وPITR والاستعادة

طوبولوجيا: [OPS_BACKUP_TOPOLOGY.md](./OPS_BACKUP_TOPOLOGY.md). سكربت: [`scripts/verify-backup-catalog.sh`](../scripts/verify-backup-catalog.sh).  
DR إقليم ثانوي = **OPS-004**.

## PLAN-70 (OPS-E): المضيف الواحد — قائمة التحقق بالأدلة

كل بند هنا يُعلَّم فقط مع مرجع دليله (تشغيل CI، سطر كتالوج، صف تمرين)؛ بند لم يُثبت يبقى غير معلّم مع سببه ومالكه. الأدلة:
تشغيل الطلب الأخير الأخضر وأول تشغيل كامل أخضر على `main` بعد الدمج (مجلدا `AC-34` و`AC-OPS-70` في artifact التشغيل)، وفحوص
الخادم في `reports/plan70-final-report.md` §12.

### النسخ الليلي (hrm-backup)

- [x] خدمة `hrm-backup` تعمل في كل نشر بلا ملف تعريف، وصحتها `healthy` — الدليل: AC-OPS-70a على الخادم. ✔ نشر `0367e4ba8ada` (2026-12-12T01:12Z): 22 حاوية سليمة و`hrm-backup` `healthy`؛ سطر التشغيل المجدول 02:30Z.
- [x] كل تشغيل يكتب سطراً واحداً في `backup-catalog.jsonl` (`ok` أو `failed` مع الخطوة والسبب، بلا سر) — الدليل: Ops070BackupCatalogTests، AC-OPS-70b. ✔ PR #75، التشغيل 48914770213 (Ops070BackupCatalogTests، AC-OPS-70b)؛ على الخادم سطر لكل تشغيل (`20261211T232809Z` يدوي، `20261212T023000Z` مجدول).
- [x] تشغيل فاشل يجعل الحاوية غير سليمة ويُفشل `backup-nightly` في الفحص الآلي (smoke) — الدليل: AC-OPS-70b (CI) وOps070BackupCatalogTests (شيفرة الفحص نفسها). ✔ PR #75، التشغيل 48914770213 (AC-OPS-70b: كلمة مرور خاطئة → سطر `failed` عند `stage` وحاوية غير سليمة و`backup-nightly` FAIL).
- [x] نسخة أقدم من 26 ساعة أو لا نسخة بعد اليوم الأول → فشل باسمه — الدليل: Ops070BackupCatalogTests. ✔ PR #75، التشغيل 48914770213 (Ops070BackupCatalogTests: الحالات الثلاث).
- [x] المجموعة كاملة: كل قاعدة بالدور `hrm_backup` مع عدّ جداولها في لقطة التفريغ نفسها، والأدوار، والوثائق، وحلقات المفاتيح الخمس عشرة، و`.env` — الدليل: AC-34 (CI)، Ops070BackupSetTests. ✔ PR #75، التشغيل 48914770213 (AC-34: 18 قاعدة، الحلقة، الوثائق، `.env`)؛ الخادم: 18 قاعدة و16 volume في كل سطر.
- [x] لقطة تُوسم `verified` فقط بعد مطابقة SHA-256 لكل ملف و`pg_restore --list` لكل تفريغ؛ بايت مقلوب يُفشل التشغيل عند `verify` — الدليل: AC-OPS-70c. ✔ PR #75، التشغيل 48914770213 (AC-OPS-70c: بايت مقلوب → `failed` عند `verify`، لا لقطة).
- [x] الاحتفاظ 14 يومياً و8 أسبوعياً و12 شهرياً وكل لقطة `manual`؛ الفحص الأسبوعي `restic check --read-data-subset=10%` — الدليل: سطر الكتالوج الأول على الخادم. ✔ الخادم: `retention: 37 kept, 0 removed` (كل لقطة `manual` باقية)؛ `--check-now` في 2026-12-12T02:54Z: `restic check --read-data-subset=10%: no errors`؛ أول فحص أسبوعي مجدول يوم الأحد 2026-12-13 02:30Z.
- [ ] النسخة خارج الخادم — **غير مفعّلة حتى يسمّي المالك مزوّداً (D-OPS-5)**؛ تظهر `offsite=not-configured` في كل سطر وتحذيراً في الفحص الآلي. المالك: مالك المشروع.

### الاستعادة بأمر واحد

- [x] `scripts/ops070-restore.sh` يعيد نظاماً عاملاً إلى مشروع فارغ: الأدوار والملكية والسياسات و`FORCE` كما كانت، والوثائق، والحلقات، والأسرار؛ ثم دخول ورقم وطني ووثيقة وأعداد البيان — الدليل: AC-34 في مرحلة `prodlike-restore`. ✔ PR #75، التشغيل 48914770213 (AC-34: استعادة من النسخة خارج الخادم، الفهرس متطابق، 51 عدّاً متطابقة، دخول ورقم وطني ووثيقة)؛ تمرين الخادم.
- [x] حلقة مفاتيح مفقودة عند نقطة الاستئناف تمنع HR.Core وتسمّي سبب `EmployeePiiKeyRingCanary` — الدليل: AC-OPS-70e. ✔ PR #75، التشغيل 48914770213 (AC-OPS-70e: الاستعادة ترفض عند `start` وتسمّي «حلقة مفاتيح … فارغة»).
- [x] مشروع مستعاد بجانب نظام يعمل لا يصل إلى شيء منه — الدليل: AC-OPS-70f (CI) وتمرين الخادم. ✔ PR #75، التشغيل 48914770213 (AC-OPS-70f) وتمرين الخادم (لا اتصال بوسيط الحي، لا إشعار، الحافة على 127.0.0.1).
- [x] تمرين على المضيف نفسه بمجموعة مخفّضة، مع RTO وRPO مقيسين — الدليل: AC-OPS-70d، صف في [OPS_DR_VERIFICATION.md](./OPS_DR_VERIFICATION.md). تمرين على خادم ثانٍ: بند المالك (D-70-3). ✔ تمرين الخادم 2026-12-12: RTO 1 000 ث، RPO 6 792 ث — صف في OPS_DR_VERIFICATION.

### مفتاح المستودع

- **ما يحميه:** كل لقطة في المستودع مشفّرة به، ومنها نسخة `.env` نفسها (كل كلمات المرور). من دونه لا تُقرأ أي نسخة.
- **أين هو:** `RESTIC_PASSWORD` في `/opt/hrm/shared/.env` على الخادم، ولّده `init-secrets.sh` ولم يُطبع ولم يُنسخ إلى أي مكان.
- **نسخة المالك:** لا توجد حتى يأخذها المالك بنفسه، بأمر واحد يشغّله من جهازه ويحفظ ناتجه في مدير كلمات مرور أو على ورق، ولا
  يلصقه في محادثة أو ملف:
  `ssh hrm-vps "awk -F= '\$1==\"RESTIC_PASSWORD\" {print substr(\$0, length(\$1)+2)}' /opt/hrm/shared/.env"`
- **ما يعنيه فقده:** خادم يُفقد مع غياب نسخة المالك = كل النسخ مفقودة (النسخة خارج الخادم مشفّرة بالمفتاح نفسه ما لم يُضبط
  `BACKUP_OFFSITE_RESTIC_PASSWORD`). لا يُدوَّر المفتاح بتعديل `.env`: المستودع القائم يبقى بمفتاحه.

---

## مسار Kubernetes (CNPG/PITR، MinIO) — G3، لم يتغيّر في PLAN-70

## قبل التدريب

- [ ] جرد التفريغ يشمل `file_storage_db` (على المضيف الواحد صار `scripts/ops070-backup.sh`: كل قاعدة على العنقود)
- [ ] دور `hrm_backup` منشأ ([`scripts/sql/create-hrm-backup-role.sql`](../scripts/sql/create-hrm-backup-role.sql))
- [ ] Secret `cnpg-backup-store` / `backup-encryption` ليست أسرار التطبيق
- [ ] `kubectl kustomize deploy/k8s/data/overlays/production-data-ha` يظهر `ScheduledBackup` + `barmanObjectStore`
- [ ] CronJobs `backup-minio` / `backup-keycloak-realm` مجدولة

## Logical dump

- [ ] تشغيل dump ناجح + `checksums.sha256`
- [ ] تلف متعمد لملف dump → `restore-postgres.sh` أو verify يفشل على checksum
- [ ] استعادة قاعدة واحدة في بيئة معزولة عبر `scripts/restore-postgres.sh --create-db`

## PITR (CNPG)

- [ ] WAL يصل إلى `s3://hrm-backups/cnpg`
- [ ] `RECOVERY_TARGET_TIME=... bash scripts/restore-pitr-drill.sh` ينجح أو يوثّق السبب
- [ ] قياس RTO الفعلي مسجّل أدناه

## MinIO / Keycloak / FileStorage

- [ ] مرآة buckets بما فيها `file-storage` وquarantine
- [ ] `restore-minio-drill.sh` يطابق عدد الكائنات
- [ ] realm export في الكتالوج؛ `keycloak_db` في dump/PITR

## كتالوج وتنبيه

- [ ] `backup-catalog.jsonl` يُحدَّث
- [ ] IT.Infra `BackupJobs` → Run يزامن من الكتالوج (لا stub صامت)
- [ ] `verify-backup-catalog.sh` يفشل إذا تجاوز العمر العتبة أو status≠ok

## نتائج قياس (املأ بعد التدريب)

| التاريخ | المسار | RPO ملحوظ | RTO ملحوظ | ملاحظات |
|---|---|---|---|---|
| 2026-08-24 | AC-34 acceptance-backup-restore.ps1 | logical dump | see acceptance-evidence/AC-34/timing.json | relationship-checks.json |
| | dump كامل | | | |
| | PITR drill | | | |
| | MinIO drill | | | |

**PLAN-70 (AC-34):** التمرين الحي لمرحلة `prodlike-restore` في CI (`scripts/ci/acceptance-restore-drill.ps1`): نسخ حقيقي، حذف كل
volume، استعادة بأمر واحد من النسخة خارج الخادم، ثم الفحوص؛ حلّ محل `acceptance-backup-restore.ps1` (PLAN-13) الذي كان يفرّغ
ويستعيد خمس قواعد في PostgreSQL مؤقت.

## إغلاق البطاقة

- [ ] ADR + topology + verification
- [ ] الإشارة: **DR الإقليم الثانوي = OPS-004**
