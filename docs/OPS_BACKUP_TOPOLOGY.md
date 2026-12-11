# OPS-003 — طوبولوجيا النسخ الاحتياطي وPITR

القرار: [ADR-OPS-003-backup-pitr.md](./ADR-OPS-003-backup-pitr.md). التحقق: [OPS_BACKUP_VERIFICATION.md](./OPS_BACKUP_VERIFICATION.md).  
HA الحي: [OPS_DATA_HA_TOPOLOGY.md](./OPS_DATA_HA_TOPOLOGY.md). DR إقليم ثانوي: **OPS-004** — [OPS_DR_TOPOLOGY.md](./OPS_DR_TOPOLOGY.md) / [OPS_DR_BIA_RTO_RPO.md](./OPS_DR_BIA_RTO_RPO.md).

## نطاق البطاقة

| داخل OPS-003 | خارج النطاق |
|---|---|
| WAL/PITR (CNPG → S3) | إقليم ثانوي / DNS failover → **OPS-004** |
| dumps منطقية كاملة (كل قواعد init بما فيها `file_storage_db`) | SIEM كامل → **OBS-003** |
| MinIO mirror + Keycloak realm + DB | Terraform → **OPS-005** |
| كتالوج، checksum، استعادة معزولة، تنبيه تأخر/فساد | |

## أهداف RPO / RTO (نسخ — ليست failover حي)

| مسار | RPO مستهدف | RTO مستهدف (استعادة معزولة) |
|---|---|---|
| CNPG WAL + ScheduledBackup | ≤ 5 دقائق (WAL) / ≤ 24 ساعة (base backup يومي) | ≤ 2 ساعات لاستعادة نقطية drill |
| Logical dump (Compose) | ≤ 24 ساعة | ≤ 4 ساعات لاستعادة كاملة لكل القواعد |
| MinIO object mirror | ≤ 24 ساعة | ≤ 4 ساعات لبادئة اختبار |
| Keycloak realm export | ≤ 24 ساعة (التكوين)؛ الهوية في DB عبر PITR/dump | ≤ 1 ساعة لاستيراد realm |

سجّل القياسات الفعلية بعد كل تدريب في جدول نتائج (انظر [OPS_BACKUP_VERIFICATION.md](./OPS_BACKUP_VERIFICATION.md)).

## Retention tiers

| طبقة | المدة | أين |
|---|---|---|
| Hot | 7 أيام | محلي / بادئة `hot/` |
| Warm | 30 يوماً | دلو `hrm-backups` (افتراضي `BACKUP_RETENTION_DAYS=30`) |
| Cold | 90 يوماً | lifecycle/transition على الدلو (موثّق؛ يُضبط عند المزود) |

Object Lock / WORM: سياسة إلزامية على بادئة الإنتاج؛ stub في overlay إن لم يتوفر المزود بعد.

## مخزن `hrm-backups`

```text
s3://hrm-backups/
  cnpg/           # Barman / CNPG WAL + base
  postgres-dump/  # offsite sync of pg_dump trees
  minio/          # mirrored app buckets
  keycloak/       # realm JSON exports
  catalog/        # backup-catalog.jsonl copies (optional)
```

Secret: `cnpg-backup-store` (S3 endpoint + keys). Encryption: TLS + SSE-S3 أو مفتاح منفصل في `backup-encryption`.

## أدوار least privilege

| دور | الاستخدام |
|---|---|
| Postgres `hrm_backup` | `pg_dump` / CONNECT على قواعد التطبيق — ليس superuser التطبيق | 
| MinIO `backup-reader` | قراءة دلاء التطبيق؛ كتابة `hrm-backups/*` فقط |
| CNPG barman credentials | Secret النسخ فقط — ليس في ConfigMap التطبيقات |

SQL: [`scripts/sql/create-hrm-backup-role.sql`](../scripts/sql/create-hrm-backup-role.sql).

## كتالوج

ملف JSONL (سطر لكل أثر): `takenAt`, `component`, `path`, `checksumSha256`, `bytes`, `expiresAt`, `status`.  
تحديثه على المضيف الواحد من `hrm-backup` (PLAN-70: سطر واحد لكل تشغيل، انظر القسم أدناه) / Jobs k8s.  
IT.Infra `BackupJobs` يزامن الحالة من الكتالوج عند `Run` (لا ينفّذ dump داخل الويب).

## جرد قواعد PostgreSQL (مصادر الحقيقة)

يطابق [`deploy/bootstrap/ensure-databases.sql`](../deploy/bootstrap/ensure-databases.sql) — **16** قاعدة بما فيها `file_storage_db`.

## PLAN-70 (OPS-E): المضيف الواحد — مجموعة النسخ الليلية مصنّفة

على خادم العرض والمضيف الواحد تعمل خدمة `hrm-backup` في كل نشر (لا ملف تعريف): كل ليلة في `BACKUP_SCHEDULE` (افتراضياً
`02:30` بتوقيت الخادم) تأخذ مجموعة كاملة، تتحقق منها، وتحفظها مشفّرة في مستودع `restic` على الخادم
(`/opt/hrm/backups/restic`)، وتنسخها خارجه حين يسمّي المالك مزوّداً (D-OPS-5). الإجراءات:
[`scripts/ops070-backup.sh`](../scripts/ops070-backup.sh) (النسخ)، [`scripts/ops070-restore.sh`](../scripts/ops070-restore.sh)
(الاستعادة بأمر واحد)، [`scripts/verify-backup-catalog.sh`](../scripts/verify-backup-catalog.sh) (قاعدة السلامة الوحيدة).

كل مجلد مُسمّى وكل مسار على المضيف في سلسلة المضيف الواحد مصنّف هنا بواحد من ثلاثة: **في المجموعة** (`in-set`، أو
`in-set-dumps` لعنقود PostgreSQL الذي يُنسخ تفريغاً منطقياً لكل قاعدة لا نسخ ملفات)، **يُعاد بناؤه** من الشيفرة أو بالنشر
(`rebuilt`)، أو **خارج المجموعة** (`left-out`) مع سبب أن فقده لا يكلّف الاستعادة شيئاً. الاختبار `Ops070BackupSetTests` يقارن
هذا الجدول بملفات compose: مجلد مُسمّى جديد يُفشل الاختبار إلى أن يُصنّف هنا، ومجلدات `in-set` هي بالضبط `BACKUP_SET_VOLUMES`
في خدمة `hrm-backup`، كل منها مركّب للقراءة فقط.

| المجلد أو المسار | ما يحمله | التصنيف | السبب أو ما يعيد بناءه |
|---|---|---|---|
| `postgres_data` | العنقود: 15 قاعدة تطبيق و`keycloak_db` و`hrm_admin` و`postgres` والأدوار | `in-set-dumps` | `pg_dump -Fc` لكل قاعدة بالدور `hrm_backup` ومعه عدّ صفوف كل جدول في اللقطة نفسها، و`pg_dumpall --globals-only --no-role-passwords` للأدوار |
| `file_storage_data` | وثائق File.Storage (المزوّد Local) | `in-set` | لا توجد في أي مكان آخر؛ `file_storage_db` يشير إليها |
| `gateway_dataprotection_keys` | حلقة مفاتيح البوابة (OIDC، الكعكات، antiforgery) | `in-set` | استعادة مطابقة: الجلسات والنماذج الجارية تبقى صالحة |
| `dp_hr_core` | حلقة مفاتيح HR.Core: تشفّر الرقم الوطني | `in-set` | من دونها لا يُقرأ رقم وطني ويوقف `EmployeePiiKeyRingCanary` HR.Core |
| `dp_hr_contracts` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_hr_health` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_hr_movements` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_hr_training` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_payroll` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_idcard` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_records_archive` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_admin_logistics` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_it_infra` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_dev_analytics` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_compliance` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_auth_directory` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `dp_file_storage` | حلقة مفاتيح الوحدة | `in-set` | استعادة مطابقة |
| `/opt/hrm/shared/.env` | كل كلمات المرور والمفاتيح | `in-set` | كلمات مرور الأدوار المستعادة تأتي منه عبر `hrm-bootstrap`؛ مشفّر في المستودع بمفتاحه |
| `/opt/hrm/secrets/` | شهادة حلقات المفاتيح `dp-cert.pfx` (اختيارية، غير مفعّلة على العرض، D-39-3) | `in-set` | تُؤخذ حين توجد؛ كلمة مرورها في `.env` |
| `rabbitmq_data` | مستخدمو الوسيط وطوبولوجيته والرسائل غير المستهلكة | `rebuilt` | المستخدمون من `rabbitmq-users.json` (الخطوة 6 من `hrm-bootstrap`) والطوبولوجيا من MassTransit؛ رسائل الصندوق الصادر تُرسل ثانية؛ مؤقتات الملاحم المؤجلة الجارية تضيع (مذكورة في RPO) |
| `keycloak_import` | النطاق المُصيَّر (عناصر نائبة وأسماء فقط) | `rebuilt` | `remote-deploy.sh` يملؤه من الإصدار قبل كل `up` |
| `bootstrap_results` | ملف نتيجة لكل نشر (أسماء وأعداد) | `rebuilt` | سجل فقط؛ كل نشر يكتب ملفاً جديداً |
| `clamav_data` | تواقيع ClamAV | `rebuilt` | freshclam وصورة ClamAV نفسها |
| `caddy_data` | حساب ACME والشهادات ومفاتيحها | `rebuilt` | Caddy يصدر شهادات جديدة عند البدء (حدّ Let's Encrypt للشهادات المكرّرة: 5 في الأسبوع) |
| `caddy_config` | إعداد Caddy المحفوظ تلقائياً | `rebuilt` | من `Caddyfile` في كل بدء |
| `hr_core_integration_outbox` | جذر ملفات التكامل في HR.Core: لا مسار إنتاج يكتبه | `left-out` | فارغ على العرض؛ أي ملف فيه تصدير مشتق يحمل بيانات شخصية |
| `payroll_integration_outbox` | ملفات التأمينات المصدّرة عند الطلب | `left-out` | مشتقة تُعاد من `payroll_db`؛ فارغ على العرض |
| `seq_data` | السجلات (نحو 60 GB، نحو 1.7 GB يومياً) | `left-out` | سجلات تشغيل لا تحتاجها الاستعادة |
| `minio_data` | كائنات MinIO (ملف التعريف `minio` غير مفعّل) | `left-out` | File.Storage على Local؛ نسخ التخزين الكائني لم يُبنَ (`hrm-backup` يرفض العمل بغير Local) |
| `/opt/hrm/releases/<tag>` | حزمة الإصدار | `rebuilt` | من وسم git (`deploy.ps1 -Tag`)؛ البيان يسجّل الوسم |
| `/opt/hrm/current`، `current-tag`، `previous-tag`، `deployments.log` | مؤشرات النشر وتاريخه | `rebuilt` | النشر يكتبها |
| `/opt/hrm/shared/.env.bak-*` | نسخ قديمة من `.env` | `left-out` | تجاوزها `.env` الحالي |
| `/opt/hrm/backups/pre-plan*` | التفريغات اليدوية للخطط السابقة | `left-out` | نسخ احتياطية بذاتها؛ أُضيفت مرة واحدة إلى المستودع لقطاتٍ موسومة `manual` (D-70-4) |
| إعداد المضيف (ufw، sshd، swap، `daemon.json`) | | `rebuilt` | `deploy/vps/host-setup.sh` |

### الآثار الخارجية في تمرين الاستعادة

نظام مستعاد يبدأ في مشروع Compose خاص به (`hrm-restore-drill`) ولا يصل إلى شيء خارجه: القائمة الكاملة بكل أثر خارجي وكل
مهمة خلفية مع ما يبقيها داخل المشروع في [`deploy/vps/restore-drill-isolation.json`](../deploy/vps/restore-drill-isolation.json)،
والملف [`docker-compose.restore-drill.yml`](../docker-compose.restore-drill.yml) يطبّقها. المهام التي لا مفتاح لها تنتظر بمفتاح
مشترك `Deployment:RestoreDrill:HoldJobsUntilUtc` (24 ساعة على الأكثر؛ حارس الإنتاج يرفض ما هو أطول أو غير مقروء).
