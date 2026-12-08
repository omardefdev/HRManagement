# ADR-QA-002 — استراتيجية تغطية مبنية على المخاطر

| الحقل | القيمة |
|---|---|
| الحالة | Accepted |
| البطاقة | QA-002 (البطاقة 41) |
| التاريخ | 2026-07-28 |

## السياق

QA-001 وفّر Coverlet + دمج Cobertura + عتبة عامة 40%، بلا مصفوفة مخاطر→اختبار، بلا floors لكل assembly، بلا mutation، وبلا سياسة flaky/ownership.

قياس تغطية كل assemblies المضمّنة في `coverlet.runsettings` يبقى منخفضاً بسبب hosts رقيقة وبنى تحتية بلا مسار وحدة (Gateway UI، FileStorage shell، Infrastructures غير محمّلة). استراتيجية مبنية على المخاطر تقيّم البوابة على **مجموعة assemblies حرجة** لا على متوسط يخفي مخاطر الرواتب/النواة خلف ضوضاء غير مستهدفة.

## القرار

1. **مصفوفة** [QA_RISK_TO_TEST_MATRIX.md](./QA_RISK_TO_TEST_MATRIX.md) تربط invariants P0/P1 ومسارات حرجة بطبقات الهرم ومعرّفات اختبار ومالك.
2. **عتبة عامة line coverage = 60%** تُحسب على `gateAssemblies` في [`coverage-floors.json`](../coverage-floors.json) (لا على كل حزمة Coverlet). `COVERAGE_THRESHOLD` يبقى قابلاً للتجاوز المخبري فقط.
3. **أرضيات assemblies** في نفس الملف — لـ`Payroll.*` / `HR.Core.*` / Gateway / ServiceDefaults / `Compliance.*` وغيرها المُدرجة. تُرفع بـratchet ولا تُخفَّض في CI دون تحديث هذا الـADR.
4. **Stryker.NET** على `Payroll.Domain` (`tests/stryker-payroll.json`)؛ workflow مجدول/`workflow_dispatch`؛ عتبة mutation ابتدائية **60%** على النطاق المحدود.
5. **استثناءات Coverlet** موثّقة في [QA_COVERAGE_EXCLUSIONS.md](./QA_COVERAGE_EXCLUSIONS.md)؛ Migrations المولَّدة تبقى مستثناة.
6. **Flaky policy** في [QA_FLAKY_TEST_POLICY.md](./QA_FLAKY_TEST_POLICY.md) — لا إعادة لا نهائية؛ quarantine صريح.
7. **خارج النطاق:** Testcontainers كدليل وحيد (QA-003)؛ E2E رحلات كاملة (QA-004)؛ SBOM (SUP-001).

## العواقب

- CI يفشل دون 60% على `gateAssemblies` أو دون floor لـassembly ظاهر في التقرير.
- Mutation ليس حاجز كل PR؛ nightly يثبت الدرجة المعتمدة.
- توسيع `gateAssemblies` أو رفع floors مسموح؛ التخفيض يتطلب ADR محدّث.

## ملاحظة PLAN-34 (2026-10-30) — أول قياس فعلي للبوابة، D-QA-13

لم تُشغَّل بوابة التغطية في أي جلسة منذ 2026-07-28. أول قياس (CI المحلي على Linux، `scripts/ci-local.ps1`، الوحدة +
التكامل + Testcontainers): التغطية العامة على `gateAssemblies` **90.1%** (العتبة 60%)، وكل الأرضيات ناجحة عدا
**`Payroll.Application` = 73.6%** مقابل أرضية 75%.

القرار (D-QA-13، بلا خفض صامت):
- أرضية `Payroll.Application` = **73** (القيمة المقيسة مقرّبة للأسفل)، مع بند `temporaryFloors` في `coverage-floors.json`
  (`ratchetTo: 75`، `reviewBy: 2026-12-29`، المالك: خطط الرواتب PLAN-56..59).
- البند التزام مؤرخ في [`docs/qa/dated-obligations.json`](qa/dated-obligations.json) (`QA-COVERAGE-TEMPORARY-FLOORS`):
  تُنذر خطوة CI قبل 30 يوماً وتُفشل قبل 7 أيام، فلا يبقى الاستثناء دون قرار.
- `globalThreshold` (60) وبقية الأرضيات بلا تغيير.

## ملاحظة PLAN-68 (2026-12-08) — عودة أرضية `Payroll.Application` إلى 75، D-QA-13

قاست بوابة التغطية في آخر تشغيل كامل على `main` (التشغيل 47877645784 على `add3eba1`، وظيفة CI 146883061661) تغطية
`Payroll.Application` = **90.6%** (2131/2353)، والقيمة نفسها في تشغيل PR #70 (47919454105). القيمة فوق `ratchetTo` (75)،
فعادت الأرضية في `coverage-floors.json` إلى **75** بالقياس وحده، دون اختبار جديد، وصار بند `temporaryFloors` بالحالة
`Restored` مع القيمة المقيسة وتاريخها والتشغيل الذي جاءت منه. تاريخ المراجعة (`reviewBy: 2026-12-29`) لم يتغير، ولم
تُخفَّض أي أرضية ولا `globalThreshold`.
