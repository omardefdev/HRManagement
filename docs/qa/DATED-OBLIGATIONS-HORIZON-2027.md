# الالتزامات المؤرخة حتى 2027-07-01 — للمالك

أعدّته PLAN-68 في 2026-12-08 من [`dated-obligations.json`](dated-obligations.json) ونتائج `scripts/qa/dated-obligations-check.ps1 -AsOfDate`.
القاعدة: تحذير قبل 30 يوماً، وفشل CI قبل 7 أيام. يتغير الالتزام بحالته وقرار مسجل، ولا يتغير بنقل تاريخه.

**ما أغلقته PLAN-68 بالعمل** (لم يعد في الأفق):
- `QA-COVERAGE-TEMPORARY-FLOORS/Payroll.Application` (موعده 2026-12-29، وكان CI سيفشل من 2026-12-22): التغطية المقيسة 90.6% في تشغيل `main` الكامل 47877645784، فعادت الأرضية إلى 75 بحالة `Restored`.
- `QA-ACCEPTANCE-SQL-WRITES` (موعده 2027-01-28): الإعفاءات الأربعة صارت `Closed`.
  - كتابتا AC-08 وAC-19 صارتا fixtures مسماة في `tests/acceptance/fixtures/`.
  - كتابتا الجدولين المؤقتين لم تعودا تُحسبان كتابة في النظام.

**استثناءات STR-002 السبعة ورصد التشريعات** (2027-01-31) في ورقتها: [`../str-legal/STR002-EXPIRY-2027-01-31.md`](../str-legal/STR002-EXPIRY-2027-01-31.md).

**لم يُجدَّد هنا شيء، ولم يُنقل تاريخ، ولم تُغيَّر حالة أي بند دون العمل الذي يغلقه.**

---

## 1. يوم 2027-01-28 — تحذير من 2026-12-29، وCI أحمر من 2027-01-21 (118 بنداً)

### 1.1 عشرة أصناف قبول خارج CI

- **السجل:** `QA-ACCEPTANCE-CI-EXCLUSIONS`، `tests/acceptance/ci-scope.json` → `excluded[]`.
- **يُغلق البند** حين يدخل الصنف CI فيُحذف من القائمة.
- **لا شكل للتجديد في هذا السجل:** لـ`excluded[]` حقل تاريخ ولا حقل حالة له، فلا `Renewed` ولا `Closed`. التجديد يحتاج قراراً من المالك يضيف شكلاً كهذا إلى السجل.
- **ما يتوقف غير الأفق:** لا شيء. `AcceptanceCiScopeTests` وحارس القبول يتحققان من الشكل لا من التاريخ.

ستة من الأصناف ما زالت تسمّي «QA-G» مالكاً، والخارطة استبدلت هذا الرمز. العمود الأخير يقول من يملك العمل اليوم بحسب الخارطة (§5.2–5.4) وحدود PLAN-68:

| الصنف | سبب الإخراج | المالك في الملف | مالك العمل اليوم |
|-------|--------------|------------------|-------------------|
| `Ac14TemporalOrgStructureTests` | يعيد كتابة وحدة ثابتة في تاريخ ثابت، فلا يتكرر | COD-G | COD-G (الموجة 2ب، الخطة الختامية للتحقق) |
| `Ac17OutboxSurvivesRabbitDownTests` | فوضى مقصودة: يوقف RabbitMQ | QA-G | OPS-F/OPS-H (الموجة 2ب، تمارين التشغيل) |
| `Ac18ConsumerCatchUpTests` | فوضى مقصودة: يوقف خدمة مستهلكة | QA-G | OPS-F/OPS-H (الموجة 2ب) |
| `Ac22PayrollResumeAfterKillTests` | فوضى مقصودة: يقتل خدمة الرواتب | QA-G | OPS-F/OPS-H (الموجة 2ب) |
| `Ac34BackupRestoreLiveTests` | تمرين النسخ والاستعادة | QA-G | OPS-E = PLAN-70 (الموجة 2أ) |
| `Ac35ScopedLookupPerfLiveTests` | قياس الأداء؛ المشغّل المشترك لا يعطي توقيتاً ثابتاً | QA-G | OPS-I (الموجة 3، الأداء على الخادم الهدف) |
| `Ac36ArabicPdfLiveTests` | يحتاج توقيعاً بشرياً على عينات PDF العربية | QA-G | فعل بشري؛ لا تسميه الخارطة باسم خطة |
| `AcInt37VpsServerTests` | يحتاج SSH إلى خادم العرض، والمشغّل لا يملكه | PLAN-37 | فحوص الخادم في مرحلة الخادم لكل خطة (PLAN-68 تشغّلها في P8) |
| `AcOps36VpsBootTests` | يحتاج SSH إلى الخادم أو سلسلة VPS المحلية | PLAN-36 | كما سبق |
| `AcQa34PushableBaselineTests.Ac34_h_…` | يحتاج نتائج تشغيل Windows أصلي بثقافة ar-SA للالتزام نفسه | PLAN-34 | لا جهاز Windows منذ 2026-11-22؛ القرار للمالك |

### 1.2 خمسة استثناءات حوكمة مفتوحة

- **السجل:** `QA-GOVERNANCE-EXCEPTIONS`، [`governance-exceptions.json`](governance-exceptions.json).
- **يُغلق البند** بحالة `Closed` بعد العمل الذي يسميه `closeWhen`.
- **لا شكل للتجديد:** السجل لا يعرف إلا `Closed`.
- **ما يتوقف غير الأفق:** `scripts/scm001-branch-protection-validate.ps1` لا يقبل حماية فرع مرخاة إلا عبر استثناء `Open` لم يفت موعده. فمن 2027-01-29 يفشل فحص حماية `main` الحي إن شُغّل.

| الاستثناء | ما يعنيه | يُغلق حين (`closeWhen`) | المالك |
|-----------|----------|---------------------------|--------|
| `SCM-REVIEW-COUNT-0` | لا مراجع ثانٍ لطلبات الدمج | يوجد مراجع ثانٍ (SYD-017)، فتعود موافقتان ومراجعة مالك الشيفرة وموافقة آخر دفع | omardefdev |
| `SCM-UNSIGNED-COMMITS` | الالتزامات غير موقّعة | يسجّل المالك مفتاح توقيع SSH على GitHub، فتُوقَّع الالتزامات ويعود `required_signatures` | omardefdev |
| `SCM-MERGE-COMMITS` | الدمج بالتزامات دمج | يختار المالك squash أو rebase، فيعود `required_linear_history` | omardefdev |
| `SUP001-DEPENDABOT-ALERTS-TOKEN` | لا رمز لقراءة تنبيهات Dependabot | ينشئ المالك PAT دقيقاً (قراءة التنبيهات وكتابة القضايا) ويحفظه باسم `DEPENDABOT_ALERTS_TOKEN`، ويضبط `DEPENDABOT_ALERTS_TOKEN_CONFIGURED=true` | omardefdev |
| `CI-PLAYWRIGHT-UBUNTU-2404-PIN` | المشغّلات مثبتة على Ubuntu 24.04 لأن Playwright 1.50 لا يعمل على الأحدث | يُرقّى Microsoft.Playwright (طلب Dependabot رقم 20 يعرض 1.61.0) وتُزال التثبيتات | qa |

### 1.3 ‏103 نتائج CodeQL مفتوحة

- **السجل:** `QA-CODEQL-BASELINE`، [`codeql-baseline.json`](codeql-baseline.json).
- **يُغلق البند** بإصلاح النتيجة فتصير `Fixed`.
- **لا شكل للتجديد:** السجل لا يعرف إلا `Open` و`Fixed`، وD-QA-18 يمنع إضافة سطر جديد بدل الإصلاح.
- **ما يتوقف غير الأفق:** `scripts/ci/codeql-sarif-gate.ps1` يفشل على أي نتيجة فات موعد سطرها. فمن **2027-01-29** يصبح الفحص المطلوب `CodeQL` أحمر في كل طلب دمج.

**العدد بحسب القاعدة والخدمة:**

| القاعدة | العدد | الخدمات |
|---------|-------|---------|
| `cs/web/missing-token-validation` | 78 | HR.Core 30، Payroll 14، File.Storage 10، البوابة 7، HR.Contracts 6، Compliance 4، Dev.Analytics 2، HR.Movements 2، Auth.Directory 1، HR.Training 1، ServiceDefaults 1 |
| `cs/log-forging` | 16 | البوابة 6، HR.Core 5، ServiceDefaults 5 |
| `cs/cleartext-storage-of-sensitive-information` | 3 | ServiceDefaults 3 (`ExtPkiGuard.cs` 1، `SovKeysGuard.cs` 2) |
| `cs/exposure-of-sensitive-information` | 3 | HR.Core 3 (`CandidatePortalService.cs`، `MedicalDecisionIssuedConsumer.cs`، `RecruitmentOfferExpirer.cs`) |
| `cs/path-injection` | 2 | HR.Core 2 (`AgencyManifestLoader.cs`) |
| `cs/web/cookie-secure-not-set` | 1 | ServiceDefaults 1 (`CultureController.cs`) |

**فرز أول بحسب القاعدة** (فرز فقط: ليس إصلاحاً ولا تبريراً):

- **`missing-token-validation` (78):**
  - **ما هي:** إجراءات API تكتب (POST/PUT/DELETE) بلا `[ValidateAntiForgeryToken]`. أكبرها `PayrollApiController` (13) و`FilesApiController` (8)، ثم `DsarRequestsController` و`EmployeeLifecycleController` و`ProcessInterventionsController` (4 لكل منها).
  - **الإصلاح:** يختلف بحسب من يستدعي الإجراء:
    - إجراء تستدعيه صفحة بجلسة كوكي: يُضاف التحقق، ويرسل المستدعي الرمز.
    - إجراء لحسابات الخدمة أو حامل JWT فقط: يُثبت ذلك بسياسة تمنع الكوكي، فتصبح النتيجة غير قابلة للاستغلال وتُغلق بالإصلاح لا بالتبرير.
  - **الحجم:** كبير، ويُوزّع على خطط الخدمات.
- **`log-forging` (16):**
  - **ما هي:** قيم مبنية من الطلب تُكتب في السجلات: المسار، وأسماء الجهات، ومعرّفات من المسار.
  - **الإصلاح:** دالة مشتركة واحدة تزيل أسطر CR/LF وتحدّ الطول، تمر بها هذه السطور.
  - **الحجم:** صغير إلى متوسط.
- **`cleartext-storage` (3):**
  - **ما هي:** حارسا المفاتيح السيادية وExtPKI يكتبان قيمة تُقرأ اسمياً كسر في سجل أو حقل.
  - **الإصلاح:** يُكتب اسم المفتاح أو بصمته بدل القيمة.
  - **الحجم:** صغير.
- **`exposure-of-sensitive-information` (3):**
  - **ما هي:** بيانات مرشح أو قرار طبي تصل إلى سجل.
  - **الإصلاح:** تُكتب المعرّفات وحدها.
  - **الحجم:** صغير.
- **`path-injection` (2):**
  - **ما هي:** مسار ملف بيان الجهة يُبنى من مدخل.
  - **الإصلاح:** حصره في مجلد البيانات المعروف بمقارنة المسار المطلق.
  - **الحجم:** صغير.
- **`cookie-secure-not-set` (1):**
  - **ما هي:** كوكي اللغة بلا `Secure`.
  - **الإصلاح:** `Secure` خارج التطوير.
  - **الحجم:** صغير جداً.

---

## 2. يوم 2027-01-31 — تحذير من 2027-01-01، وCI أحمر من 2027-01-24

يُضاف إليهما في الموعد نفسه استثناءات STR-002 السبعة ورصد التشريعات (في ورقتها).

| البند | السجل | ما هو | يُغلق حين | شكل التجديد | المالك |
|-------|--------|-------|-----------|-------------|--------|
| فئة الاختبار `ObjectStorage` (`Qa003MinioFileScanTests`) | `QA-CI-EXCLUSIONS`، `tests/ci-exclusions.json` | لا صورة MinIO مدقّقة ومثبتة بالبصمة؛ File.Storage يعمل بالمزوّد المحلي | تُثبَّت صورة مدقّقة فتعود الفئة إلى CI (`Lifted`) | **موجود:** حالة `Renewed` للبند القديم بتاريخه، وبند جديد بتاريخ جديد، وقرار في `decision-log.json` (سابقة `PG-OPS38-OBJECTSTORAGE-CI`) | الموجة 2 (OPS-E، تخزين الكائنات) |
| `DemoPayrollPreparation` | `QA-ACCEPTANCE-CI-EXCLUSIONS`، `ci-scope.json` | أداة اختيارية تجهّز خادم العرض لعرض الرواتب، وليست فحصاً؛ لا تعمل في CI أبداً | لا يُغلق بالعمل: سبب الإخراج دائم بطبيعته | **لا شكل للتجديد** في `excluded[]` (كما في 1.1)؛ القرار للمالك | DEMO-PAY |

---

## 3. بعد ذلك، قبل 2027-07-01

| البند | التاريخ | تحذير / CI أحمر | ما يتوقف غير الأفق | يُغلق حين | شكل التجديد | المالك |
|-------|---------|-------------------|---------------------|-----------|-------------|--------|
| `EX-MIG001-UNSUPPORTED-ACCESS` (`docs/mig-inventory/source-inventory.json`): نظام الصلاحيات القديم بلا مورّد، فتأجلت هجرته إلى الموجة 2 | 2027-06-30 | من 2027-05-31 / من 2027-06-23 | لا شيء: سكربتات MIG-001 تتحقق من وجود التاريخ فقط | تُهاجَر صلاحيات المصدر أو يُعلن خارج النطاق بقرار | `Closed` أو `Renewed` | agency-it (يوقّع)، migration-office (يراجع) |
| `SUP004-VENDOR-EOL/rabbitmq` (`docs/sup-contracts/vendor-contract-registry.json`): نهاية دعم RabbitMQ 3.13 | 2027-06-30 | من 2027-05-31 / من 2027-06-23 | `scripts/sup004-license-audit.ps1` يفشل بعد مرور التاريخ (من 2027-07-01) | ترقية RabbitMQ (المسار في السجل: StatefulSet متدرج والتحقق من quorum queues) | لا حقل حالة: التاريخ حقيقة من المورّد، ويُغلق بالترقية | العمارة (`architecture`) |

لم تذكر الخطة إلا MIG-001 لهذا اليوم. السجل يحمل في اليوم نفسه بند نهاية دعم RabbitMQ، فأُضيف هنا.

---

## ملخص للمالك

| اليوم الذي يصبح فيه CI أحمر | ما يحتاجه |
|------------------------------|-----------|
| 2027-01-21 | الأصناف العشرة: إدخال في CI، أو قرار يضيف شكل تجديد. استثناءات الحوكمة الخمسة: الأفعال الخمسة في `closeWhen`، ومعظمها بيد المالك على GitHub. نتائج CodeQL الـ103: إصلاحها، ويصبح فحص `CodeQL` نفسه أحمر من 2027-01-29 |
| 2027-01-24 | STR-002 (ورقتها): قرار قانوني. `ObjectStorage`: صورة مدقّقة أو تجديد بقرار. `DemoPayrollPreparation`: قرار |
| 2027-06-23 | MIG-001 ونهاية دعم RabbitMQ 3.13 |
