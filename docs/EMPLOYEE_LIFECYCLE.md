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
  Deceased --> Anonymized: PolicyPurge
  OnLeave --> Active
  Suspended --> Active
  Seconded --> Active
```

القواعد في `EmploymentStatusRules` / `EmployeeLifecycleService`. الحالات الطرفية لا تُعاد إلا عبر مسار تصحيح إداري (`allowAdminOverride`).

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

## مصفوفة الأحداث

| حدث | الناشر | أثر HR.Core |
|---|---|---|
| `IEmployeeCreated` | `EmployeeIntegrationService` | تعيين أولي + تاريخ حالة |
| `IEmployeeStatusChanged` | `EmployeeIntegrationService.PublishStatusChangedIfNeededAsync` | يُنشر بعد كل انتقال عبر lifecycle (فصل، anonymize، merge، واجهة التعديل) |
| `ISeparationCompleted` | HR.Contracts | `SeparationCompletedConsumer`: سجل وظيفي + تعيين حالة طرفية (Terminated/Resigned/Retired/Deceased) + `IEmployeeStatusChanged` — المصدر الوحيد للحالة الطرفية (PLAN-61) |

## حذف قانوني

- **ممنوع:** hard delete لصف `Employee` (واجهة + API ترفضان).
- **Cascade:** `EmploymentStatusHistory` والسجلات الدليلية على `Restrict` حتى لا يضيع التاريخ إن حاول أحد الحذف.
- **Legal hold:** `Employee.LegalHold` يمنع anonymize/merge.
- **Anonymize / Merge:** `EmployeeLifecycleController` — anonymize يستبدل PII؛ merge يعلّم المصدر فقط داخل HR.Core (نقل الرواتب/العقود خارج النطاق).
- **تصحيح ديموغرافي:** جدول `EmployeeCorrection` (before/after JSON، reason، actor، approver).

## مصالحة اليتامى

`scripts/reconcile-employee-orphans.ps1` — يعدّ `EmployeeId` في Payroll / Contracts / Movements غير الموجودة في HR.Core.
