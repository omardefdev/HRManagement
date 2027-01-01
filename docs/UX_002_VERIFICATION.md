# UX-002 — حزمة التحقق

| تحقق | دليل | نتيجة |
|---|---|---|
| ADR + جرد | [ADR-UX-002-a11y.md](./ADR-UX-002-a11y.md), [UX_A11Y_INVENTORY.md](./UX_A11Y_INVENTORY.md) | Ready |
| Skip / landmarks / chrome names | `_HrSharedLayout`, Gateway `_Layout`, `_PublicLayout` | OK |
| Focus-visible + print CSS | `syrian-theme.css` | OK |
| Modals / spinner SR | `_HrConfirmModal`, `_OrgUnitTreeModal` | OK |
| Search label + a11y forms JS | `_HrSearchBar`, `a11y-forms.js` | OK |
| جداول متجاوبة | CSS `:has()` + `table-responsive` على Indexes حرجة | OK |
| أسماء أزرار الأيقونة | `fix-icon-button-aria.py` + `check-icon-button-names.py` في CI | OK |
| axe serious/critical | `A11yAxeE2ETests` + `testdata/e2e/axe.min.js` (يتطلب `RUN_PLAYWRIGHT_E2E=true`) | OK |
| لوحة مفاتيح (يدوي) | Tab → skip → محتوى؛ Enter على أزرار الشجرة؛ إغلاق modal بـEsc | قائمة تحقق |
| قارئ شاشة (يدوي) | NVDA/Narrator على Employees Index + Create | موثّق |

## قائمة تدقيق لوحة مفاتيح

1. تفعيل skip-link بـTab والانتقال إلى `#main-content`.
2. التنقل في القائمة الجانبية/البوابة بدون فأرة.
3. فتح/إغلاق modal الحذف بلوحة المفاتيح.
4. اختيار وحدة من شجرة OrgUnit بـEnter/Space.

## حقل يُختار ولا يُكتب (PLAN-85، UX-C)

الحقل الذي يحمل سجلاً أو رمزاً يصرّح بذلك مرة واحدة على النموذج. من هذا التصريح يُرسم المنتقي، ويُعرف ما يتبعه، ويفحص الخادم القيمة قبل الإجراء.

| القطعة | عملها |
|---|---|
| `[HrLookup(HrLookupKind.Employee, InService = true)]` | سجلّ يُختار: موظف، وحدة، منصب، عقد، بطاقة، وظيفة، نظام خدمة. `OfEmployee` و`OfUnit` و`Under` تسمّي الحقل الذي يتبعه، و`NotSameAs` الحقل الذي يجب أن يخالفه |
| `[HrReference(CatalogKind.Qualification)]` | رمز من دليل البيانات المرجعية: درجة، مؤهل، بلد، عملة… |
| `<hr-picker asp-for="…" />` | يرسم القائمة من التصريح نفسه: بحث، واسم القيمة الحالية، وعلامة «قيمة قديمة» لما لا يُعرف، ورفضها تحتها. يعمل بلوحة المفاتيح وبلا سكربت مضمَّن |
| `PickedValueFilter` (يسجّله `AddHrCorePickedValues`) | يفحص كل قيمة مصرَّح بها عند الحفظ. القيمة التي لم تتغيّر تبقى إن كانت صحيحة يوماً، والمصدر الذي لا يجيب يوقف الحفظ |

**حقل جديد في أربعة أسطر:**

1. على خاصية النموذج: `[HrLookup(…)]` أو `[HrReference(…)]` مع `[Display(Name = "…")]` بالعربية؛ فبهذا الاسم تبدأ جملة الرفض.
2. في الصفحة: `<label asp-for="X"></label><hr-picker asp-for="X" />`.
3. في الإجراء: نموذج يعود إلى صفحته يقرأ `ModelState.IsValid`، ونموذج صغير في صفحة تفاصيل يقرأ `this.FormRefusal()`. وفي التعديل يُستدعى `KeepPicked` بالقيمة المحفوظة.
4. سطر الحقل في `tests/architecture/picked-fields.txt`.

**الحارس** (`InputFieldGuardTests`) يقرأ كل صفحة وكل إجراء، ويرفض: معرّفاً يُكتب، ورمزاً يُكتب وله قائمة، ورمزاً بلا تصريح، ومنتقياً يعرض غير ما يفحصه الخادم، ورفضاً لا يقرؤه أحد،
وقائمة تُقطع بلا كلمة، ونموذجاً لا يربطه شيء. ليس له قائمة سقوف. الاستثناء سطر واحد في `InputFieldGuardTests.Exceptions`: القاعدة، والحقل، والصفحة، **والسبب بجملة**. والاستثناء
الذي لم يعد يغطي شيئاً يُسقط الاختبار.

الدليل: `AC-UX-85a..f` (`AcUx85GuardedInputTests`).

## خارج النطاق

L10N-001/002، MOB-001، NAT-005.

## إغلاق

**UX-002 = Done** مع تحديث TRACEABILITY / CI_AND_TESTING.
