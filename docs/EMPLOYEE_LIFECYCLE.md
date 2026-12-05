# دورة حياة الموظف (DATA-002)

## الحالات

| الحالة | المعنى |
|---|---|
| `Active` | على رأس العمل |
| `OnLeave` / `Suspended` / `Seconded` | حالات مؤقتة قابلة للعودة إلى Active |
| `Terminated` / `Resigned` / `Retired` | عائلة **Separated** (واجهة/تقارير) — قيم مخزّنة منفصلة |
| `Deceased` | وفاة |
| `Merged` | سجل مكرر أُغلق؛ انظر `MergedIntoEmployeeId` |
| `Anonymized` | PII مُستبدَل وفق سياسة — **ليس** hard delete |

```mermaid
stateDiagram-v2
  [*] --> Active
  Active --> OnLeave
  Active --> Suspended
  Active --> Seconded
  Active --> Terminated: Separation
  Active --> Resigned: Separation
  Active --> Retired: Separation
  Active --> Deceased: Separation
  Active --> Merged: MergeWorkflow
  Terminated --> Anonymized: PolicyPurge
  Resigned --> Anonymized: PolicyPurge
  Retired --> Anonymized: PolicyPurge
  Terminated --> PendingActivation: Rehire
  Resigned --> PendingActivation: Rehire
  Retired --> PendingActivation: Rehire
  PendingActivation --> Active: HireCompleted
  Deceased --> Anonymized: PolicyPurge
  OnLeave --> Active
  Suspended --> Active
  Seconded --> Active
```

القواعد في `EmploymentStatusRules` / `EmployeeLifecycleService`. **PLAN-63:** لا يُخرج من حالة منتهية الخدمة (`Terminated`, `Resigned`,
`Retired`, `Deceased`) إلا إعادة التعيين (`StatusChangeSource.Rehire`) — أو `Anonymized` بالدورة القانونية — حتى مع `allowAdminOverride`:
«لا يُخرج من حالة منتهية الخدمة إلا بإعادة التعيين.»

## مصدر واحد للحالات النهائية (PLAN-61)

- كل استدعاء لـ `EmployeeLifecycleService.TryChangeStatus` يسمّي مصدره (`StatusChangeSource`، معامل إلزامي): `ManualEdit`، `Correction`،
  `Medical`، `SeparationCompleted`، `LegalLifecycle`، `Rehire`.
- `Terminated` / `Retired` / `Resigned` / `Deceased` لا تأتي إلا من `SeparationCompleted`، أي من `SeparationCompletedConsumer` بعد تنفيذ رحلة
  إنهاء الخدمة. وأي مصدر آخر يُرفض بـ «الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.»، و`allowAdminOverride` يتجاوز جدول الانتقالات فقط،
  لا قاعدة المصدر.
- `Anonymized` و`Merged` لا تأتيان إلا من `LegalLifecycle`.
- **تعديل الموظف** لا يعرض الحالات النهائية في قائمته، ويرفضها على الخادم برابط رحلة إنهاء الخدمة؛ و**التصحيح** يرفض تصحيحاً يضع حالة نهائية.
- **HR.Health** لا يضع حالة: قرار اللجنة بالتقاعد يفتح طلب فصل `Medical` بحالة `Draft` في HR.Contracts، والتوصية وحدها والمهام المحدودة
  (`LimitedDuties`) لا تفتح شيئاً.
- الاختبار المعماري `TerminalStatusSourceTests` يقرأ كل استدعاء في الشيفرة، و`scripts/sep061-validate.ps1` يكرر الفحص.

## إعادة التعيين (PLAN-63)

- `EmployeeLifecycleService.Rehire`: `Terminated` / `Resigned` / `Retired` ← `PendingActivation` بالمصدر `Rehire` وحده، بسطر تاريخ حالة
  وسجل تدقيق؛ و`Deceased` و`Merged` و`Anonymized` مرفوضة. لا مصدر آخر يُخرج من حالة منتهية الخدمة.
- يستدعيها ربط موظف قائم في التعيين (`RecruitmentHireClosureService`) وفق الأهلية التي سجلها الفصل الأخير (`RehireEligibility`،
  `LastSeparationRecordId`، `LastSeparationType`): مؤهل ← يُقبل؛ يتطلب مراجعة (أو بلا أهلية مسجلة) ← يُقبل فقط بمراجعة للفصل الأخير
  يسجلها معتمد بنفسه (`Employees/RecordRehireReview`، `HrManagementApprove`، سبب ≥ 20 حرفاً)، وليس هو المُعيِّن؛ غير مؤهل أو متوفى ← رفض.
- الحلقة الجديدة سجل وظيفي معلق جديد من تاريخ المباشرة، يُنشطه اكتمال التعيين (`HireCaseCompletedDiwanConsumer`) ← `Active`؛ والحلقة
  السابقة كما هي.
- `IEmployeeStatusChanged` (حالة منتهية ← `PendingActivation`) يجعل Auth.Directory يفعّل الحساب الذي عطّله الفصل وحده، بالدور الافتراضي
  وحده (`hr-employee`)، ويحذف أدواره القديمة من Keycloak ومن صفوف الدليل؛ الحساب المعطّل لسبب آخر يبقى معطّلاً.

## مصفوفة الأحداث

| حدث | الناشر | أثر HR.Core |
|---|---|---|
| `IEmployeeCreated` | `EmployeeIntegrationService` | تعيين أولي + تاريخ حالة |
| `IEmployeeStatusChanged` | `EmployeeIntegrationService.PublishStatusChangedIfNeededAsync` | يُنشر بعد كل انتقال عبر lifecycle (فصل، anonymize، merge، واجهة التعديل) |
| `ISeparationCompleted` | HR.Contracts | `SeparationCompletedConsumer`: سجل وظيفي + تعيين حالة طرفية (Terminated/Resigned/Retired/Deceased) + `IEmployeeStatusChanged` — المصدر الوحيد للحالة الطرفية (PLAN-61)؛ ويسجّل أهلية إعادة التعيين ونوع التوظيف الأخير (PLAN-63)؛ وتعذّر الحالة ← `ISeparationPostCompletionFaulted` (تدخل) |

## حذف قانوني

- **ممنوع:** hard delete لصف `Employee` (واجهة + API ترفضان).
- **Cascade:** `EmploymentStatusHistory` والسجلات الدليلية على `Restrict` حتى لا يضيع التاريخ إن حاول أحد الحذف.
- **Legal hold:** `Employee.LegalHold` يمنع anonymize/merge.
- **Anonymize / Merge:** `EmployeeLifecycleController` — anonymize يستبدل PII؛ merge يعلّم المصدر فقط داخل HR.Core (نقل الرواتب/العقود خارج النطاق).
- **تصحيح ديموغرافي:** جدول `EmployeeCorrection` (before/after JSON، reason، actor، approver).

## مصالحة اليتامى

`scripts/reconcile-employee-orphans.ps1` — يعدّ `EmployeeId` في Payroll / Contracts / Movements غير الموجودة في HR.Core.
