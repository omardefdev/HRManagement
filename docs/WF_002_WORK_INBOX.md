# WF-002 — Unified National Work Inbox

## Purpose

Provide a single, aggregated work inbox where every user sees their pending tasks, approvals, and action items from all source systems, with aging, SLA, delegation, and escalation support.

## Scope

- Personal and team inbox views
- Tasks, approvals, reviews, and acknowledgements from all sources
- Filters by priority, aging, SLA, and source system
- Delegation of a role for a period, with audit trail (PLAN-50, `ApprovalDelegation`); reassigning one item is **not supported** (`DelegateItemAsync` throws `NotSupportedException`)
- Escalation based on aging or SLA breach — **not implemented** (`EscalateItemAsync` throws `NotSupportedException`; every item's priority is `Normal` with no due date; wave 2, WF-I)
- Source status reconciliation (service outage does not hide tasks)
- Bulk approval controls (governed or prohibited per policy)
- Mobile-friendly access
- Deep links back to source system

## Domain Model

### WorkInboxItem Entity

Represents a single actionable item in a user's work inbox.

```
WorkInboxItem
├── Id (Guid)
├── TenantId (Guid)
├── AssigneeId (Guid) — current owner
├── TeamId (string?) — team queue (if team-based)
├── SourceSystem (string) — originating module/service
├── SourceReferenceId (string) — ID in the source system
├── ItemType (enum) — Approval, Task, Review, Acknowledgement, Information
├── Priority (enum) — Low, Normal, High, Urgent
├── Status (enum) — Pending, InProgress, Completed, Delegated, Escalated, Cancelled
├── Title (string?)
├── Description (string?)
├── DeepLink (string?) — URL/route to source
├── CreatedAt (DateTime)
├── DueDate (DateTime?) — SLA deadline
├── CompletedAt (DateTime?)
├── IsEscalated (bool)
├── DelegatedFromId (string?) — original assignee before delegation
├── AgingDays (computed) — days since creation
```

### IWorkInboxService Interface

Service abstraction for inbox operations.

```csharp
interface IWorkInboxService
├── GetPersonalInboxAsync(assigneeId)
├── GetTeamInboxAsync(teamId)
├── CreateItemAsync(item)
├── CompleteItemAsync(itemId, resolution?)
├── DelegateItemAsync(itemId, newAssigneeId)
├── EscalateItemAsync(itemId, reason)
├── GetPendingCountAsync(assigneeId)
```

## Business Rules

- User sees only own tasks (tenant + assignee scope)
- Item count reconciles with source systems
- Service outage does not hide tasks (items persist independently)
- Bulk approval prohibited or governed per agency policy
- Every delegation/reassignment is audited
- PLAN-50: a delegate sees his principal's items. The inbox loads the user's delegations once and applies the evaluator's rules in its
  bulk check (the step's role through a delegation of that role and type, then every identity rule as the delegate and as the
  principal, and the principal's stored branch scope); such an item carries «بالنيابة عن {الأصيل}» (`OnBehalfOfName`, `DelegatedFromId`),
  and the detail panels say it. The delegate must hold an HR.Core read role to open the inbox and the details (D-50-3).
  `DelegateItemAsync` stays unsupported: reassigning one item is not a delegation; a role is delegated for a period on
  `/ui/hr-core/Delegations`
- Escalation triggers notification to manager — **not implemented** (no escalation; wave 2, WF-I)
- An item waits for a decision only when the entity links that instance (`entity.WorkflowInstanceId == instance.Id`), for all five types (PLAN-44): an approval of any other instance would be lost, because the handler ignores it
- The inbox bars the makers the gates bar, through the same `WorkflowMakerRules.Makers` (PLAN-44)
- External types (`ExternalApprovalTypes`: `AssetAssignment`, `AssetLossReport`) join the inbox (PLAN-45). Their entity lives in the owning service, so the instance is the item: the unit, the requester and the excluded users come from it, and an item waits while the instance is `InProgress`
- `WorkInboxAudience` takes the roles from outside HR.Core from `ExternalApprovalTypes.AudienceRoles`. Such a user sees only their types, no legacy items, and a menu with the inbox alone (PLAN-45)
- An external item opens the generic approval page, `/ui/hr-core/WorkflowApprovals/Details/{instanceId}`: its title, facts (HTML-encoded), a link to the owner's page, the history and the decision panel. GET needs a step role of the pinned definition, the requester or `admin`, and a branch-level holder reads inside their unit only. Approve and reject go through `WorkflowInstanceActionService`, so the page is never wider than the API. PLAN-46 reuses the page and the audience for its types
- PLAN-46 registers `CardRequest` (audience `idcard`), `DisciplinaryAction` and `SeparationRecord` (audience `compliance`). `idcard` joins `HrCoreWorkInbox` and both roles join `WorkflowStepAction`; neither reaches `ModuleHrCore` or `HrCoreReadOnly`, so `/ui/hr-core/Employees` stays 403 for them. A compliance-only user is in the audience now: the inbox shows its appeal reviews and its two external types, and the menu keeps the appeal pages. The card office sees card requests whose current step is `idcard`, never its own (the requester and the submitter are excluded); compliance sees discipline at step 1, the authority at step 2

## Acceptance Criteria Mapping

- [x] User sees only own tasks — `AssigneeId` + `TenantId` filtering (live evidence awaited: `AC-WF-23` in `main`'s run)
- [ ] Count reconciles with sources — the items carry `SourceSystem` + `SourceReferenceId`, but nothing reconciles the counts (PLAN-65: not proven)
- [ ] Service outage tolerance — the inbox is built from HR.Core's entities and instances when it is read; no store of its own (PLAN-65: not proven)
- [x] Bulk approval governed — the bulk check applies the evaluator's rules per item, as the delegate and as the principal (PLAN-50)
- [ ] Every reassignment audited — there is no reassignment of an item; an item reached through a delegation carries `DelegatedFromId` and «بالنيابة عن» (PLAN-50)

## Artifacts

| File | Purpose |
|------|---------|
| `docs/WF_002_WORK_INBOX.md` | This document |
| `ServiceDefaults/Workflow/WorkInboxItem.cs` | Work inbox item entity |
| `ServiceDefaults/Workflow/IWorkInboxService.cs` | Service interface |
| `HR.Core.Web/Controllers/WorkflowApprovalsController.cs` | The generic approval page (PLAN-45) |
| `HR.Core.Web/Services/WorkInboxAudience.cs` | Roles from outside HR.Core, and who reads an approval (PLAN-45) |
| `scripts/wf002-validate.ps1` | Validates WF-002 artifacts |
| `Wf002WorkInboxTests.cs` | Unit tests that read the types by reflection and the files' existence: not behavioural evidence (PLAN-65) |

## Validation

- `scripts/wf002-validate.ps1` and `Wf002WorkInboxTests`: artifact checks (files, types by reflection), not behavioural evidence.
- The live evidence of the inbox: `AC-WF-23` (its actions on seeded items) on the acceptance stack, from `main`'s run (PLAN-65).
