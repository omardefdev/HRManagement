# PLAN-84 progress

Started (UTC): 2026-12-27T20:05:51Z
Pushed (UTC): 2026-12-28T17:50:10Z
Resumed (UTC): 2026-12-27T20:28:18Z — the session restarted mid-P1 (the background build had finished with one compile error).
Resumed (UTC): 2026-12-28T12:34:52Z — the notebook powered off on battery during the image builds (came back on the charger at 15 %).
Resumed (UTC): 2026-12-28T16:15:05Z — the owner plugged the charger in after a second power-off (19 %).

## Phases

| Phase | Status |
|---|---|
| P0 start, preconditions, readings | done |
| P1 grade vocabulary (HR.Core) | done (0f6037de) |
| P2 pay grade from the reference | done (dc0a773c) |
| P3 unit picker follows the branch | done (9d763c93) |
| P4 links, direct entries, reach guard | done (c5688144, e9f67a80) |
| P5 English left, three scanner rules | done (daa99b69) |
| P6 acceptance class, older tests, review, stack | done — AC-UX-84a..d and AcMov73c passed on the local prod-like stack |
| P7 release, push, server, merge | pending |

## Preconditions (P0)

- No other session running (session list: all idle). Main folder `/home/omar/HRManagement`.
- `origin/main` = `9744ca3c` (PR #87 merge). Tree clean.
- ssh `hrm-vps` answers `hrm`; the ED25519 host key matches the recorded one.
- gh: active account `omar2def`; the owner account is signed in with `repo` and `workflow`.
- Power: on the charger, battery 15 % and charging. Disk: 9.4 GB free (below 15 GB: cache prune needed before any image build). Load ~5.
- Plan file `docs/acceptance-plans/PLAN-84-…` absent, UX-005 study absent: this prompt is the specification. The prompt file was written from the pasted text (the host-key fingerprint replaced by a description, for gitleaks).

## Readings (P-3)

- `main`'s last scheduled CI run (52081583184, 2026-12-27) is green: no fix PR needed first.
- **Grade road.** `EstablishmentReferenceValidator` asks `ResolveEffectiveAsync`; `ReferenceDataProvider` reads the agency's own set of a kind, else the national one (national = default agency, `NationalTenant.Id == TenantDefaults.DefaultTenantId`). Unique index `(TenantId, CatalogKind, Code)`. `DemoSeedOrchestrator.ApplyAsync` = `DemoDataSeeder.SeedAsync` + counter reseed, run by `Program.cs` under `SeedProfile.Demo` inside `TenantIdFlow.Set(DefaultTenantId)` (optional seed). Demo jobs/positions carry `G1`..`G6`. `AcceptanceMdmReferencePatch` adds `G1`..`G10` per acceptance agency (unchanged here).
- **Lookups.** `LookupApiController`: `org-units` has no parent parameter; `job-catalog/{id}` answers `JobCatalogLookupDetailDto(Id, Label, Sublabel, GradeCode)`; `reference-data/{kind}/{code}` = `GetByCodeAsync` + active → 200/404. Class is `[OrgScoped(typeof(Employee), OutOfScope = Forbid)]`; a query parameter becomes a scope key by `[FromQuery, OrgScopeId(typeof(OrgScopeUnit))]` (as `RecruitmentRequisitionsController.includeId`).
- **Pickers.** `entity-pickers.js`: org-unit picker loads `/api/lookup/org-units?q=&page=1&pageSize=30`; job picker fills `GradeCode` from `job-catalog/{id}`; reference-grade picker exists (`data-hr-picker="reference-grade"`); vacant-position picker reads the scope by its own code.
- **Payroll.** `PayrollReferenceChangeApplier(IPayrollRepository)` in Payroll.Application; `ValidateAsync` runs in Submit and Decide handlers; `ValidateGradeAsync(id, grade)`. `AddPayrollInfrastructure` registers HR.Core clients under `configuration is not null`, and stand-ins in the `else` branch. Clients live in `HRManagement.ServiceDefaults/Integration/` (model: `HrCoreServiceRecordClient` + `Unavailable…` + `Add…Client`).
- **Wiring matrix.** Payroll: url `Integration__HrCoreBaseUrl`, scope `hr-core.lookup`, 4 registrations and 4 calls; endpoints are keyed (`hr-core.lookup.by-ids` → `/api/lookup/employees/by-ids`, policy `HrManagementPolicies.HrCoreLookup`).
- **Menus — recount from the code** (controllers with an `Index` view and no `asp-controller` in their layout): exactly P-7's seventeen (HR.Core 7, HR.Contracts 5, HR.Movements 3, Compliance 1, Payroll 1) plus the two portal pages (`EssTalent`, HR.Training `EssLearning`). The rest are roots (`Home`), sub-pages or public pages, for the guard's list: HR.Core `Approvals`, `ApprovedCVs`, `CandidatePortal`, `Contacts`, `Documents` (portal card), `EmploymentRecords`, `EssPortal` (gateway list), `PublicCareers`, `Qualifications`, `SelectionCommittees`. No difference with P-7.
- **Override pages with an `Index` view and an outside audience** (policy ≠ module door): Compliance `DisciplinaryInquiries` (er-investigator), `DisciplinaryAppeals`, `DisciplinaryCatalog` (er-decision-authority); Payroll `PayrollAuditRecords` (auditor); HR.Core `WorkInbox` (`HrCoreWorkInbox`: compliance, admin-logistics, idcard, er-decision-authority — none passes `ModuleHrCore`, and the gateway's list shows HR.Core only to who does), `ExamMarking` (exam marker; not in `ModuleHrCore`), `PolicyTemplates` (`PolicyReader`: policy-author/approver roles from configuration), `RecruitmentAppeals` (compliance: reached from HR.Core's compliance branch once inside via the work inbox). `EssPortal`/`EssTalent`/`EssLearning`/Payroll `Ess` → `ModuleEss` (gateway list + portal). `HireWizard` (`HrContractsHireView` = door audience), `CodeGeneration` (no views). Platform pages (`Onboarding`, `TenantQuarantine`, `Workflow*`) render no `Index` view.
- **Text guard.** `InterfaceTextScanner` (ten guarded rules, `GuardedRules`, `Abbreviations` include `ETL`), ceilings under `tests/architecture/ui-text-allowlist/`; `InternalCodeRegex` drops `hr-internal-code` spans from labels.

## Decisions

- **D-P84-1 (P-8 reading):** direct entries go beyond the known four where the reading found an outside audience with no link: `WorkInbox` («صندوق العمل»), `ExamMarking` («جلسات التصحيح»), `PolicyTemplates` («محرك السياسات»). Their audiences (compliance, admin-logistics, idcard, the authority, exam markers, policy-only roles) never pass `ModuleHrCore`, so the gateway shows them no HR.Core link. Links only; no policy changes.

- **D-P84-2 (P-4):** the card on the reference's page and the PostgreSQL test read one service, `UnreferencedGradeCodeReport`, which asks the validator for each code in use — the card and the form cannot disagree.
- **D-P84-3 (P-5):** `PayrollReferenceChangeApplier` takes `IPayGradeReferenceCheck` (Payroll.Application); Infrastructure's `HrCoreGradeReferenceCheck` maps `IHrCoreReferenceClient`'s three answers. The update path compares the stored code ordinally before asking. A code with `/` is escaped as `%2F`; HR.Core's routing keeps it encoded, so such a code is answered 404 — refused, fail-closed.
- **D-P84-4 (P-13):** no IAM-053 integration test creates a grade or changes its code through the applier (they write rows directly, or update keeping `G5`/`G53`); they need no double. The unit test `Iam053ReferenceChangeTests` gets `GradeReferenceDouble.Any()`.

- **D-P84-5 (P-3 recount, P-9):** the guard found three pages nobody linked that P-7 did not name — the employee's `Contacts`, `Qualifications` and `Documents` pages (`Index(employeeId)`); the employee's page now links each («عرض الكل»). Their rows name `Employees/Details.cshtml`.
- **D-P84-6 (P-8):** seven direct entries (`HrDirectEntryCatalog`, Web.Shared): the four known ones plus `WorkInbox` «صندوق العمل», `ExamMarking` «تصحيح الامتحانات», `PolicyTemplates` «قوالب السياسات». HR.Core's layout gained a branch for a policy-only reader (shown «محرك السياسات» only); Payroll's layout shows the reviewer the review page only; Compliance's shows the authority his two pages.
- **D-P84-7 (P-10):** the budget import's title became «استيراد موازنة (تجريبي)».

- **D-P84-8 (review fixes):** the reference client answers «could not ask» for any exception but the caller's cancellation (Polly's breaker and timeout, a refused token); the position form keeps a posted unit; the card's «إضافة رمز» follows `HrCoreWrite` (the header's is left as it was); the unit lookup orders by name then id; the job's answer names the entry the check accepted (`ResolveEffectiveAsync`); HR.Contracts and HR.Movements show their whole menu only to who passes their door (P-8: an HR.Core officer arriving by the hire wizard sees that page only; an outside approver sees none of the lists); Payroll's review link is central only; `ServiceRegimeExceptions/Index.cshtml` keeps its line endings; `raw-enum-loop` also reads `@v.ToString()`; the reach guard checks that a direct entry's `Index` names no narrower policy. The grade code is already trimmed at the submission (no change).
- Run here: the whole unit suite (8874 passed), the architecture project, the integration tests `Ux084|Iam053|Ops069|CrossTenantRls` with Testcontainers (72 passed, `Ux084DemoGradesPostgresTests` included).

## Open issues

- **Owner's word (2026-12-28) on the two links the reviews found:**
  1. «التعلّم الإلكتروني»: **opened to the employee** — `"hr-training": ["EssLearning"]` in the gateway's self-service list (appsettings and `GatewayEssOptions` defaults), `GatewayEssRoutingTests` and the runbook updated; `EssLearningController` declares `[OrgScopeNotApplicable]` (self-service by the employee id; its latent org-scope row removed). HR.Training's image is rebuilt.
  2. «سلّم العقوبات» for the authority: **entry and link removed** — the list keeps `Module.Compliance`; the authority keeps «الاستئنافات التأديبية»; `compliance.txt` names the gap (no link for him to a version's page), deferred.
- **D-P84-9 (the stack run):** Payroll's runs list is its default route, so its menu link renders as `/ui/payroll`; 84b now counts that spelling (the auditor's «no runs link» had passed for the wrong reason). The run needed the env files' secrets in its environment, as CI's runner has them.
- Seen for later: a module's static files (`/ui/hr-training/css|js`, `/ui/payroll/css|js`) stay behind the module's door for an employee, so the self-service pages of Payroll and HR.Training may render without their module's own assets.
- Disk: 16 GB free after the cache prune and the Release folders' removal.

- Disk 9.4 GB free: the build cache is pruned before P6's images.

## Stood still

- 2026-12-28 ~05:20–08:10Z: the owner's answer on the two blocked links (asked at ~05:20Z, answered by 08:00Z).
- 2026-12-28 ~12:45–16:15Z: on battery again (the charger disconnected after the restart); the notebook powered off a second time. Back on the charger at 19 % at 16:13Z; waiting for 30 %.
- 2026-12-28 ~08:50–12:30Z: the notebook ran on battery through the image builds and powered off; the gateway's build had failed just before on a DNS drop (`auth.docker.io`). Six images were built and kept; the holds restarted at 12:35Z.

## Next step

P7: merge `origin/main` if it moved; `release/plan-84` from `main` with the feature branch merged `--no-ff`; finish the final report (P-15) and `reports/plan84-pr.md`; the pre-push checks (Release build, the unit suite whole and the architecture project on Release, format, the prepush script, the three CI steps); push and open the PR; the demo server inside CI's wait; merge when every check is green.
