# PLAN-84 progress

Started (UTC): 2026-12-27T20:05:51Z
Resumed (UTC): 2026-12-27T20:28:18Z — the session restarted mid-P1 (the background build had finished with one compile error).

## Phases

| Phase | Status |
|---|---|
| P0 start, preconditions, readings | done |
| P1 grade vocabulary (HR.Core) | done (0f6037de) |
| P2 pay grade from the reference | done (dc0a773c) |
| P3 unit picker follows the branch | pending |
| P4 links, direct entries, reach guard | pending |
| P5 English left, three scanner rules | pending |
| P6 acceptance class, older tests, review, stack | pending |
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

## Open issues

- Disk 9.4 GB free: the build cache is pruned before P6's images.

## Stood still

## Next step

P3: `under` on `GET api/lookup/org-units` (`[FromQuery, OrgScopeId(typeof(OrgScopeUnit))]`), the dependent-picker contract in `entity-pickers.js`, the position form's attributes, the `under` cases in `Ux084LookupTests`. `Ux084DemoGradesPostgresTests` is written but not run yet (runs with the Testcontainers set before the push).
