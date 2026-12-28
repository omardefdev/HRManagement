# PLAN-84 — final report (UX-B: what stopped the manual test)

The plan file `docs/acceptance-plans/PLAN-84-…` and the UX-005 study were **not in the tree**: the agent prompt
(`docs/acceptance-plans/execution/PLAN-84-AGENT-PROMPT.md`) was the specification. No migration.

## For the owner

**What you do now:** nothing to run. Go on with your manual test from its first stage. The step that added grade codes by hand is no
longer needed, and no page needs a typed address. What you added by hand on the demo was left as it was.

**The pages that got a link, and the direct entries**

| Page | Where its link is | Who sees it |
|---|---|---|
| تفويضات الاعتماد المؤقتة (`Delegations`) | HR.Core menu, after «صندوق العمل» | who passes `ManageDelegations` |
| تصحيحات الموظفين (`EmployeeCorrections`) | HR.Core menu, after «الموظفون» | everyone in HR.Core's menu |
| خطط المزايا (`BenefitPlans`) | HR.Core menu, after «الموظفون» | everyone in HR.Core's menu |
| خطابات العرض (`OfferLetters`) | HR.Core menu, after «التوظيف والاستقطاب» | everyone in HR.Core's menu |
| سياسات الترميز (`CodePolicies`) | HR.Core «الحوكمة» | who passes `HrCoreWrite` |
| استيراد البيانات الأولية (`DataImport`) | HR.Core «الحوكمة» | `HrCoreWrite`, central users only |
| استثناءات نظام الخدمة (`ServiceRegimeExceptions`) | HR.Core «الحوكمة» | everyone in HR.Core's menu |
| أذونات المباشرة، فترات الاختبار، القرارات الإدارية | HR.Contracts menu, after «العقود» | the module's users |
| أنواع العقود، ربط أنواع العقود بأنظمة الخدمة | HR.Contracts «الإعدادات والمراجع» (new) | the module's users |
| طلبات الترفيع، طلبات الندب | HR.Movements menu, after «طلبات النقل» | the module's central users |
| طلبات الإعارة | HR.Movements menu, after «طلبات النقل» | the module's users |
| الاستئنافات التأديبية (`DisciplinaryAppeals`) | Compliance menu, after «الإجراءات التأديبية» | central users of the module and the final authority |
| الأطر القانونية للرواتب (`PayrollConfigurations`) | Payroll «الإعدادات والمراجع» (new) | the module's users |
| سوق المواهب الداخلي، التعلّم الإلكتروني | cards of the employee's portal | every employee |
| *(found by the recount)* contacts, qualifications, documents of an employee | «عرض الكل» on the employee's page | who opens the employee's page |
| **Direct entries** in the gateway's «الوحدات»: مراجعة الرواتب (auditor), التحقيقات التأديبية (investigator), الاستئنافات التأديبية (final authority), صندوق العمل (approvers of other modules' steps), تصحيح الامتحانات (exam marker), قوالب السياسات (a policy-only role) | gateway list | who passes the page's policy and not its module's door (central only where the page is) |

**The rules as built, for your word:**
- The demo keeps its own grade codes (`G1`..`G10`, source «بيانات العرض») beside the national ones, so the grade picker shows both;
  converting the demo to the national codes is a choice for later (D-84-1).
- A new pay grade needs its code in the reference first, which a central HR officer adds; the amounts of an existing grade are edited
  whatever the reference holds (D-COD-6). A request is refused when HR.Core cannot be asked (D-84-3).
- A new link follows its page's policy; the links from before this plan were left as they were (they do not all follow their pages).
- The two self-service cards are shown to every employee (D-84-4). **Your word of 2026-12-28:** the e-learning page was opened to the
  employee at the gateway (`Gateway:Ess:AllowedControllers`), and the final authority is **not** offered «سلّم العقوبات» (its list keeps
  `Module.Compliance`).
- `ETL` stays in its menu text; a backlog card's id no longer shows beside a heading or a label; the policy pages keep their internal
  codes until PLAN-88.

## What was built

- **P1 (HR.Core):** `DemoMdmReferencePatch` adds each missing `G1`..`G10` to the default agency at every Demo start, editing nothing;
  the validator's sentences name the code and where it is added; the job's lookup answers the grade's name or the check's sentence;
  the position form shows it under the grade before any post; the reference page's card lists codes in use that the check refuses.
- **P2 (Payroll):** `HrCoreReferenceClient` (the existing lookup, scope `hr-core.lookup`) behind `IPayGradeReferenceCheck`; the applier
  asks on a create and on a code change, at the submission and at the decision; the two forms use the reference's grade picker.
- **P3:** `org-units?under=` (a scope key), the dependent-picker contract (`data-hr-depends-on`, `data-hr-param`, `data-hr-empty-parent`),
  and the position form's unit picker on it.
- **P4:** seventeen menu links and two cards; seven direct entries; menus for roles from outside a door (Payroll, Compliance, HR.Core's
  policy-only reader, HR.Contracts, HR.Movements); `NavigationReachabilityTests` with its lists and two plants.
- **P5:** four drop-downs through the display helper, four menu texts and two titles in Arabic, eight card ids removed; three scanner
  rules (`raw-enum-loop`, `english-nav`, `card-code`) with their plants.
- **P6:** AC-UX-84a..d in the group `reach` of `prodlike-identity`; AC-MOV-73's own grade code added to the reference first; two
  read-only reviews and their fixes.

## Where this prompt departed, with the outcome

(see the prompt's list) — the plan file absent: the prompt was the spec. Payroll asks the existing lookup: no new endpoint, policy or
scope. «In the reference» = an active entry. D-COD-6 built. The reason under the field. New links follow their pages; the old ones
unchanged. Direct entries: **seven**, not four (the work inbox, the exam marking and the policy templates have outside audiences with no
link). «مهام ETL» stays. Eight card ids removed. The demo's data proved on PostgreSQL (`Ux084DemoGradesPostgresTests`). AC-MOV-73 adds
its code first. Nothing created on the demo. No migration, no baseline report, no evidence committed. **And two departures the owner
decided** (above).

## Verified before the push

- On the local production-like stack: **AC-UX-84a..d** and AC-MOV-73's own-grade scenario (`AcMov73c`) passed, once each (84b after its
  test learned Payroll's runs link is the module's root).
- The unit suite whole (8874), the architecture project (483), the integration tests `Ux084|Iam053|Ops069|CrossTenantRls` with
  Testcontainers (72, `Ux084DemoGradesPostgresTests` included), and the checks before the push listed in `artifacts/plan84/after-push.md`.
- Two read-only reviews (the class against the source; the whole diff). Their findings were fixed, and the two that needed a page's
  policy or a gateway rule went to the owner.

## Time

Started 2026-12-27 20:05 UTC. The plan stood still about three hours for the owner's word on the two links, and about seven hours
for two power-offs on battery during the image builds. The in-container NuGet downloads also broke off once; the BuildKit cache was
seeded from the local packages to get past it.

## Older tests adapted

`Est005EstablishmentMdmConsumerTests` (the sentence), `Iam053ReferenceChangeTests` (a double that holds every code),
`GatewayEssRoutingTests` (the e-learning path is self-service), `GuardSelfTests` (the allowed internal code is a rule's key),
`Ops069SeedsPostgresTests` (an Acceptance start holds none of the ten), AC-MOV-73's `OwnGradeAsync`. The IAM-053 HTTP and PostgreSQL tests
create no grade and change no code: no double needed.

## Defects seen for later plans

- The reference pickers offer an entry whose end date has passed, which the establishment's check then refuses (PLAN-85).
- An agency that adds one code of a kind stops seeing the national entries of that kind (G-COD-14).
- The links from before this plan do not all follow their pages' policies (e.g. the reference page's «إضافة رمز» for a read-only user).
- A module's static files stay behind its door for an employee: Payroll's payslips and HR.Training's e-learning pages may render without
  their module's own assets.
- The final authority has no link to a catalogue version's page (he may certify and publish it).

## For the plans after

- **PLAN-81:** a new page needs its link; `NavigationReachabilityTests` says so.
- **PLAN-82:** an import checks its grade codes against the reference; the card on the reference page shows what it left.
- **PLAN-85:** the dependent picker's contract and `HrCoreReferenceClient` are there to reuse; dates join the pickers.
- **PLAN-86:** the lists' standard (paging, search, a stable order — the unit lookup now orders by name then id).
- **PLAN-83:** the deferred items of `reports/wave2a-deferred.md` § PLAN-84.
