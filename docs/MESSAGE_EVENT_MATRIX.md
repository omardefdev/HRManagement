# Message Event Matrix (MassTransit)

**Last updated:** 2026-12-05 — PLAN-63: `ISeparationPostCompletionFaulted` added, `ISeparationStepCompleted` retired, `ILeaveCancelled` also published by HR.Contracts' separation party, the separation party messages' `Compensated` flag (§2); 2026-10-29 — PLAN-33 recruitment rows re-checked against `HRManagement.MessageContracts` and the code (fields, `SchemaVersion`, publishers, consumers; hire `IEmployeeCreated`; correlation finding in §6); PLAN-32 `IRecruitmentRequisitionClosed` → Dev.Analytics (§2); PLAN-31 competition events → candidate notifications (§5a); PLAN-30 internal application events → candidate notifications (§5a); 2026-05-29 — hire case workflow, checklist, diwan on completion.

Event categories: **domain** | **workflow integration** | **external seam** | **dead-end**.  
Publishing rules: [EVENT_MESH_AUDIT.md](./EVENT_MESH_AUDIT.md) | Idempotency: [INBOX_IDEMPOTENCY.md](./INBOX_IDEMPOTENCY.md) / [IDEMPOTENCY_STRATEGY.md](./IDEMPOTENCY_STRATEGY.md) | Sagas: [PROCESS_SAGAS.md](./PROCESS_SAGAS.md)

---

## 1. Domain events (wired)

| Event | Publisher | Consumers | Idempotency | Tests |
|-------|-----------|-----------|-------------|-------|
| `IEmployeeCreated` (contract `SchemaVersion => 8`; carries `NationalIdHash`, never the raw number; v8 (PLAN-82) the optional `ImportId` (the batch that brought him: no hire ticket, no card request) and `ProvisionIdentity` (whether he gets a login now); v7 (PLAN-71) the optional `ServiceStartDate`: the hire date, or the appointment's start of a recruitment hire or a rehire) | HR.Core `EmployeeIntegrationService` (direct employee creation); HR.Core `RecruitmentHireClosureService` on an external hire (same save as `ICandidateAccepted`, with `FundedPositionId`/`PositionCode`/`LegalRegimeId`/`PayrollRegimeCode`; not published for internal mobility) | HR.Contracts (org snapshot + personal-file checklist step; PLAN-71: the year's annual leave balance in proportion to `ServiceStartDate`, and the next year's inside the opening window; never provisions a contract — hire contracts come only from `ICandidateAccepted`, §5), HR.Health, HR.Training, Admin.Logistics, IDCard, Auth.Directory, Payroll, IT.Infra, Dev.Analytics | Inbox filter (+ markers) | Payroll, IT, Analytics, Health |

> **GOV-003:** `IEmployeeCreated` / `IEmployeeStatusChanged` are SoR publish channels for master-employee.v1 — consumers must not rewrite NationalId/FullName.
| `IEmployeeServiceRegimeSet` (PLAN-82, v1: `EmployeeId`, `LegalRegimeId`, `PayrollRegimeCode`, `EffectiveFrom`, `DecisionReference`, `TenantId`; no salary) | HR.Core `ServiceRegimeRequests.DecideAsync` (a regime proposed by one person and approved by another) | Payroll `EmployeeServiceRegimeSetConsumer` (his profile as a created employee's, or a new version of it on the new regime) | Inbox; the profile's own version rules | Unit (`Ops082RegimeClassificationTests`), Postgres (`Ops082RegimeRequestPostgresTests`) |
| `IImportStepRequested` (command, PLAN-82, v1: `ServiceKey`, `BatchId`) | The service that owns the batch, `ImportBatches.RequestStepAsync` (HR.Core, Payroll) | The same service (`ImportStepConsumer` of HR.Core and of Payroll; each passes over the other's `ServiceKey`) | Inbox; the step reads from the batch what is due, so a repeated or late message does nothing twice | Postgres (`Ops082ImportPostgresTests`, `Ops082PayImportHttpTests`) |
| `IIdentityProvisionRequested` (command, PLAN-82, v1: `LoginId`, `BatchId?`, `TenantId`; names nobody and carries no attribute) | Auth.Directory (`IdentityProvisioningBatches`; `EmployeeStatusChangedConsumer` for a rehire) | The same service (`IdentityProvisionRequestedConsumer`, four at a time) | Inbox; a login that is provisioned is left alone; a failure is saved on the login (`Failed`) for «إعادة الفاشلة» | Postgres (`Ops082ProvisionBatchPostgresTests`), harness (`Ops082DeferredLoginTests`) |
| `IEmployeeStatusChanged` | HR.Core | Auth.Directory | Inbox + guard | — |
| `IContractActivated` (v2: `ContractId`, `EmployeeId`, `ContractType` = contract type code, `StartDate`, `EndDate`, `BaseSalary` = `Contract.AgreedBaseSalary`, `PayGradeCode` = `Contract.GradeCode`, `CorrelationId`, `SourceSystem`; default member `TenantId` not set by the publisher) | HR.Contracts `ActivateContractHandler` → `MassTransitEventPublisher.PublishContractActivatedAsync` (contract → `Active`) | Payroll `ContractActivatedConsumer` → `HandleContractActivatedCommand` (pay profile; out-of-range / no salary → review hold `PAY029-RANGE` / `PAY029-NOSAL`) | Inbox + marker | Unit / Idempotent, `Fun029ContractActivatedTests`, `Pay029PayProfileTests`, `ContractActivatedConsumerTests` |
| `ISeparationCompleted` (PLAN-62: the saga sets `SchemaVersion = 3` on the wire; Admin.Logistics, IDCard, IT.Infra and Auth.Directory accept up to 3) | HR.Contracts | Payroll, Archive, IDCard, Admin.Logistics (marks and reports custody no separation holds yet), Auth.Directory (safety net: cuts a login off in Keycloak when its cut-off is not confirmed), IT.Infra (revokes permissions, marks and reports devices), Dev.Analytics | Inbox (+ ref/marker) | Payroll, Analytics, Admin, `Sep062SeparationCompletedVersionTests` |
| `ISeparationClearanceItemsReported` (PLAN-62, v1: `SeparationRecordId`, `EmployeeId`, `Service`, `Items[]` = `ItemType`, `ItemRef`, `Description`, `IsPrivileged`, `ReportedAt`, `TenantId`) | Admin.Logistics (its separation party and safety net: the leaver's open custody), IT.Infra (the same: the devices assigned to him); empty or not | HR.Contracts `SeparationClearanceConsumer` (a row per item; the services that reported) | unique `(SeparationRecordId, Service, ItemRef)`, row lock per record | `Sep062ClearanceStatusTests`, `Sep062ClearancePostgresTests` |
| `ISeparationClearanceItemClosed` (PLAN-62, v1: `SeparationRecordId`, `EmployeeId`, `Service`, `ItemRef`, `Resolution` = `Returned`\|`Lost`\|`WrittenOff`\|`Withdrawn`, `EvidenceRef`, `ClosedByUserId`, `LiabilityAmount`, `ClosedAt`, `TenantId`) | Admin.Logistics `AssetsController.ReturnAssignment` (`Returned`, with the evidence), `AssetLossApprovedConsumer` (`Lost`, or `WrittenOff` for damage beyond repair, with the loss report and the asset's `Value`), its party's compensation (`Withdrawn`); IT.Infra `UserDevicesController.ReturnFromLeaver` (`Returned`, a reference required), its party's compensation (`Withdrawn`) | HR.Contracts `SeparationClearanceConsumer` (closes once; never reopens) | as above | as above |
| `ISeparationClearanceStatusChanged` (PLAN-62, v1: `SeparationRecordId`, `EmployeeId`, `Status` = `NotStarted`\|`Open`\|`Closed`, `OpenItems`, `ChangedAt`, `TenantId`) | HR.Contracts `SeparationClearanceConsumer` (on a change only) | Payroll `SeparationClearanceStatusConsumer` (PLAN-64: the latest status per separation by `ChangedAt` — an older event changes nothing — kept before or after the settlement exists; the settlement held «بانتظار براءة الذمة» until `Closed`; the separation's advisory lock orders it with the party) | Inbox (consumer outbox) | `Sep062ClearanceStatusTests`, `Sep064SettlementPostgresTests` |
| `IMedicalRecommendationIssued` | HR.Health | Compliance | Inbox + marker | Unit |
| `IMedicalDecisionIssued` | HR.Health | HR.Contracts | Inbox | — |
| `ILegalJudgmentIssued` | — (PLAN-61: no publisher until ER-F; Compliance's case close published an empty employee) | HR.Contracts (a `Judicial` Draft by the judgment's reference; an empty employee refused and counted) | Inbox; the source's index | Unit (`Sep061InboundMappingTests`) |
| `IDisciplinaryActionTaken` | Compliance | Payroll (deduction and marker; no profile change since PLAN-61), HR.Contracts (`Dismissal` → one `Disciplinary` Draft, PLAN-61) | `ActionId` marker; the source's index (`SourceKind=Compliance`, `ActionId`) | Payroll, Unit, `Sep061InboundSeparationPostgresTests`, AC-SEP-61e |
| `IAttendanceSummaryPublished` (PLAN-57, v1: `SummaryId`, `Version`, `AttendancePeriodId`, `PeriodStart`, `PeriodEnd`, `EmployeeId`, the six counts — absolute for the version, on working days only —, `Reason` = `Close` \| `Correction` \| `LeaveEvent`, `CorrectionId`, `TenantId`, `OccurredAt`, `CorrelationId`, `SourceSystem`). The latest version wins; payroll records each version once, as a difference | HR.Core `AttendancePeriodService` (the close) and `AttendanceCorrectionService` (an approved correction; a leave decision on a locked day), through the outbox in the save that writes the version | Payroll `AttendanceSummaryPublishedConsumer` | Inbox + the unique `SourceReference` `ATT:{SummaryId}:v{Version}` + the receipt row locked `FOR UPDATE` | `Lva057AttendanceCloseTests`, `Lva057PayrollAttendanceHandoffIntegrationTests`, AC-LVA-57 |
| `IPayrollProcessed` | Payroll | Dev.Analytics | payload `referenceKey` | — |
| `IPayrollReversed` (v1: `PayrollRunId`, `PeriodStart`, `PeriodEnd`, `ReversedNetPay`, `ReversalRequestId`, `ReversedAt`) | Payroll `DecidePayrollReversalHandler` (PLAN-56: an approved reversal of a posted run whose batch had not left) | Dev.Analytics `PayrollReversedConsumer` | payload `referenceKey` (`PayrollReversed:<run>`: a run is reversed once) | — |
| `IPayProfileChangeSubmitted` (v1: `RequestId`, `EmployeeId`, `ChangeKind`, `Source`, `EffectiveFrom`, `RequestedBy`, `OccurredAt`; no amount) | Payroll `SubmitPayProfileChangeHandler` (PLAN-53: a salary or grade change is requested and waits for another person) | — (none yet; PLAN-54..59) | `RequestId` | `Iam053SalaryChangeStateMachineTests`, `Iam053PayProfileChangePostgreSqlTests`, AC-IAM-53 |
| `IPayProfileChangeDecided` (v1: `RequestId`, `EmployeeId`, `Decision` = `Approved`\|`Rejected`, `ResultingState` = `Applied`\|`Scheduled`\|`Rejected`, `DecidedBy`, `OccurredAt`) | Payroll `DecidePayProfileChangeHandler` / `PayProfileChangeApplier` | — (none yet) | `RequestId` | `Iam053SalaryChangeStateMachineTests`, AC-IAM-53 |
| `IPayProfileChangeApplied` (v1: `RequestId`, `EmployeeId`, `NewProfileId`, `PreviousProfileId`, `EffectiveFrom`, `Source`, `SourceReference`, `PayGradeCode`, `BaseSalary`, `PreviousBaseSalary`, `OccurredAt`) | Payroll `PayProfileChangeApplier` (every application: an approved request, a scheduled request that is due, an automatic source) | — (none yet) | `RequestId` | `Iam053SalaryChangeStateMachineTests`, `Iam053PayProfileChangePostgreSqlTests`, `Iam053ActivationJobTests`, AC-IAM-53 |
| `ICardIssued` | IDCard | HR.Contracts `CardIssuedHireChecklistConsumer` | checklist step | — |
| `IComplaintResolved` | Compliance | Dev.Analytics, Records.Archive | payload `referenceKey` / ref `CMP-RES-*` | — |
| `ICardIssued` | IDCard | HR.Contracts, Dev.Analytics | checklist / payload ref | Integration |
| `ISeparationStepCompleted` | — (PLAN-63: retired; marked `[Obsolete]`, published nowhere — the manual items complete on the record itself) | — | — | `sep063-validate.ps1` |
| `ISeparationPostCompletionFaulted` (PLAN-63, v1: `SeparationRecordId`, `EmployeeId`, `Reason`, `OccurredAt`, `TenantId`) | HR.Core `SeparationCompletedConsumer` (the status cannot be set after the completion, through its outbox) | HR.Contracts `SeparationPostCompletionFaultedConsumer` (the record keeps `Completed` with its `PostCompletionIssue`; an intervention that `resolve` closes) | Inbox | `HRCoreConsumerTests`, `Sep063CompensationPostgresTests` |
| `ILoanAssignmentExecuted` | HR.Movements | — (v1 publish) | — | — |

## 2. Workflow integration events

| Event | Publisher | Consumers | Idempotency | Outbox | Tests |
|-------|-----------|-----------|-------------|--------|-------|
| `ILeaveApproved` / `IAdvanceApproved` | HR.Contracts | Payroll, HR.Core, Archive | marker / ref / reason | Yes | Payroll, Unit |
| `ILeaveCancelled` | HR.Contracts `CancelLeaveRequestHandler`; PLAN-63: also its separation party (`ContractsSeparationPartyConsumer`), for an approved leave that starts after the effective date, cancelled through the leave's own cancellation | Payroll `LeaveCancelledConsumer`, HR.Core | Payroll: inbox receipt; HR.Core: inbox | Yes | `Sep063ContractsCompensateTests`, AC-SEP-63e |
| `IExecuteSeparationParty` / `ISeparationPartyCompleted` / `ISeparationPartyFaulted` (PLAN-63: `DecisionNumber` on the command; `Compensated` on both acknowledgements, set by every party from the command's `Compensate`. PLAN-64, v4: `ServiceStartDate`, `ServiceInterruptionDays`, `LeaveDaysBalance`, `LeaveBalanceBasis` — the execution's service snapshot; Payroll's party faults on a command without it, and its evidence is always `eos:{settlement}`) | HR.Contracts' separation saga; each of the nine parties | the parties; the saga (an acknowledgement taken in its mode: execution or compensation) | Inbox (`PartyAckFlow`) | Yes | `Sep063SagaCompensationTests`, `Sep063PartyCompensationTests`, `MassTransitConsumerTests` (v4, the no-snapshot fault) |
| `ITransferExecuted` | HR.Movements | Payroll, Auth.Directory, HR.Core, Admin.Logistics | Payroll: marker; Admin: inbox | — | Admin |
| `ISecondmentExecuted` | HR.Movements | Payroll, Auth.Directory | Payroll: marker; Auth: audit | — | Payroll |
| `ITrainingCompleted` | HR.Training | HR.Core, Payroll | `IntegrationMessageReceipts` / Payroll marker | — | HR.Core, Payroll |
| `IMissionApproved` | HR.Training | Payroll | Payroll: `IntegrationMessageReceipts` (PLAN-80) and the unique reference `mission-allowance:<id>` | — | Payroll |
| `ICandidateAccepted` (v4, `SchemaVersion => 4`) — `EmployeeId`, `EmploymentCategory`, `ExpectedStartDate`, `FullName`, `SourceSystem` = `HR.Core`, `CorrelationId`, `TenantId`, `RecruitmentApplicationId`, `RequisitionId`, `FundedPositionId`, `OfferLetterId`; v4 offer terms (additive, null on v3): `OfferedSalary`, `GradeCode` (offer grade, else the position's), `LegalRegimeId`, `PayrollRegimeCode`, `EmploymentType`, `PositionCode`, `OrgUnitId`, `IsInternalMobility` (always `false` when published) | HR.Core `RecruitmentHireClosureService.PublishHireEventsAsync` — external hires only (HCM-029: internal mobility publishes `IInternalPlacementCompleted` only) | HR.Contracts `CandidateAcceptedConsumer` → `ProcessCandidateAcceptedHandler`: `Appointment` `ServiceTransaction` (→ `InProcess`, lineage columns `RecruitmentApplicationId`/`RequisitionId`/`OfferLetterId`/`ExpectedStartDate`, hire checklist seeded) + a `Pending` contract with the offer terms (§5); unresolved contract type → no contract, `IProcessInterventionRequested`. Not read by the consumer: `FundedPositionId`, `PayrollRegimeCode`, `PositionCode`, `OrgUnitId` | Inbox filter; open `Appointment` exists → lineage/checklist only; contract exists → no second contract; `IsInternalMobility = true` ignored | Yes | `Hcm029CandidateAcceptedV4Tests`, `Fun029CandidateAcceptedV4HandlerTests`, `HireCaseIntegrationTests`; E2E `RecruitmentToHireJourneyE2ETests` (PLAN-33, acceptance profile, `acceptance-evidence/AC-HCM-33`) |
| `IInternalPlacementCompleted` (v1) — `EmployeeId`, `RecruitmentApplicationId`, `RequisitionId`, `FundedPositionId`, `FromOrgUnitId`, `ToOrgUnitId`, `TenantId`, `CorrelationId` | HR.Core `RecruitmentHireClosureService` (internal mobility; no `ICandidateAccepted`, no `IEmployeeCreated`) | HR.Movements `InternalPlacementCompletedConsumer` → draft `TransferRequest` (`Pending`) when both org units are known and differ | a `Pending` transfer for the same employee/from/to is not duplicated | Yes | `InternalHireClosureIntegrationTests` (in `InternalChannelIntegrationTests.cs`), `Hcm029CandidateAcceptedV4Tests` |
| `IRecruitmentRequisitionClosed` (v1, HCM-032 / PLAN-32) — `TenantId`, `RequisitionId`, `OrgUnitId`, `Outcome` (`Closed`/`Cancelled`), `ClosedAt`, `Applicants`, `HiredCount`, `TimeToFillDays`, `ApplicantsPublic`/`Internal`/`HrEntered`/`Legacy`, `OffersAccepted`/`Declined`/`Expired`/`Revoked`, `CorrelationId`, `SourceSystem` | HR.Core `RecruitmentRequisitionClosedEvent.StageAsync`, called in the same save by every close path: hire closure (last vacancy filled), `RecruitmentRequisitionLifecycleService.CloseAsync` / `CancelAsync`, `EstablishmentChangeApplier` (position freeze); aggregates only, no person-level data | Dev.Analytics `RecruitmentRequisitionClosedConsumer` → `RecruitmentRequisitionFact` | unique (TenantId, RequisitionId), upsert | Yes | `Hcm032AnalyticsPublicationTests` |
| `IProcessInterventionRequested` (Hire, outside the saga) | HR.Contracts — unresolved contract type (`ProcessCandidateAcceptedHandler`), overdue commencement (`HireCommencementWatcher`) | HR.Contracts `ProcessInterventionRequestedConsumer` | one open intervention per (Hire, transaction) | Yes | `Fun029ContractTypeResolverTests`, `Fun029CommencementWatchTests` |
| `ITransactionRegisteredInDiwan` | HR.Core `DiwanIntegrationService` | HR.Contracts | Transaction idempotent update | Yes | Inbound |
| `IHireCaseCompleted` | HR.Contracts `PublishHireCaseHandler` | Records.Archive, HR.Core (ديوان) | Archive ref `HIRE-{txn}`; Diwan ref | Yes | Integration |

## 3. External integration seams (consumed, no in-repo publisher)

| Event | Consumer | Intended owner | Test publisher |
|-------|----------|----------------|----------------|
| `ILeaveRequested` | HR.Contracts | Employee portal | Integration tests only |
| `IAdvanceRequested` | HR.Contracts | Finance portal | Integration tests only |
| `IJobChangeRequested` | HR.Contracts | HR.Movements (future) | Integration tests only |
| `IResignationSubmitted` | HR.Contracts | Employee portal | Integration tests only |
| `IEmployeeOfferAccepted` | HR.Contracts `EmployeeOfferAcceptedConsumer` (same `ProcessCandidateAcceptedCommand`, without offer terms) | Recruitment portal | Integration tests only |
| `IProbationEvaluationCompleted` | HR.Contracts | HR evaluation | Integration tests only |

## 4. Dead-end events (published, no v1 consumer)

`ICommencementRecorded`, `IConfirmationApproved`, `IJobUpdateApplied` — HR.Contracts handlers; deferred consumers.

## 5. Workflow fixes (v1)

| Behavior | Detail |
|----------|--------|
| Duplicate contract on hire | `ICandidateAccepted` ينشئ العقد/المعاملة؛ `EmployeeCreatedConsumer` يتخطى العقد عند وجود `Appointment` ويُعلّم P2.1 فقط |
| Hire checklist | `HireChecklists` + `HireWorkflowRules` + `HireWizardController` |
| Diwan on hire complete | `HireCaseCompletedDiwanConsumer` → `ITransactionRegisteredInDiwan` → أرشفة المعاملة |
| Leave/advance | Single `ServiceTransactionId` per request; approval completes same transaction |
| Separation | `PublishSeparationHandler` + `SeparationEventPublished` flag |
| Leave → HR.Core status | `LeaveApprovedConsumer` sets `OnLeave` with reason marker |
| Offer terms to payroll (PLAN-29) | `ICandidateAccepted` v4 terms → `PendingContractProvisioning.CreatePending` (`Contract.Status = Pending`): `GradeCode`, `AgreedBaseSalary` (= `OfferedSalary`), `LegalRegimeId`, `EmploymentType`, `SourceOfferLetterId` (= `OfferLetterId`); unresolved contract type → terms kept in `ServiceTransaction.PendingContractTerms`; `IContractActivated.BaseSalary = AgreedBaseSalary`, `PayGradeCode = GradeCode` (null for contracts created outside recruitment; members exist since v2 — no bump); Payroll resolves the grade in the scale in force at `StartDate`, out-of-range/no salary → review hold |

## 5a. HR.Core internal application events (not bus messages, PLAN-30)

`RecruitmentApplicationEvent` rows (table `RecruitmentApplicationEvents`) are written by
`RecruitmentApplicationEventRecorder` in the **same save** as the change (change tracker only, no PII, append-only except
`NotificationsPlannedAt`). They are **not** published to RabbitMQ; `CandidateNotificationJob` (advisory lock 8675315,
every `Recruitment:Jobs:CandidateNotificationsIntervalSeconds` = 60 s, switch `Recruitment:Jobs:CandidateNotificationsEnabled`)
runs `CandidateNotificationDispatcher` in three passes: offer reminders, planning (rows with `NotificationsPlannedAt IS NULL`
→ at most one `CandidateNotification` per event on the candidate's consented channel, template from
`CandidateNotificationTemplates.TemplateCodeFor`, key `{eventId}:{channel}`, unique per tenant) and sending through
`INotificationChannelSender` via `NotificationChannelSenderRegistry`
([COM_001_NOTIFICATIONS.md](./COM_001_NOTIFICATIONS.md)). Only `Public` intake with consent is notified; internal, HR-entered,
legacy, backfilled and suppressed (`SuppressApplicationEvents`) changes send nothing.

| Event (`EventType`) | Trigger | Candidate message (template) |
|---------------------|---------|------------------------------|
| `Received` | `RecruitmentApplication` added (recorded for every channel; message only when `IntakeChannel = Public`) | `APP_RECEIVED` |
| `StatusChanged` → `Rejected` / `ReserveListed` / `Hired` / `Withdrawn` | application status changed | `APP_REJECTED` (appeal deadline when appealable) / `APP_RESERVE` / `APP_HIRED` / `APP_WITHDRAWN` |
| `StatusChanged` (other targets) | application status changed | — (marked planned) |
| `InterviewScheduled` / `InterviewRescheduled` / `InterviewCancelled` | interview slot added / added as reschedule / cancelled | `INTERVIEW_SCHEDULED` / `INTERVIEW_RESCHEDULED` / `INTERVIEW_CANCELLED` |
| `OfferIssued` | offer status → `Issued` (still `Issued` at planning) | `OFFER_ISSUED` (no salary) |
| `OfferExpiryReminder` | dispatcher pass: `Issued` offer expiring within `Recruitment:OfferReminderHours` (48), one per offer | `OFFER_REMINDER` |
| `OfferAccepted` | offer status → `Accepted` (candidate on `/careers/my` or HR on behalf) | `OFFER_ACCEPTED` |
| `OfferDeclined` / `OfferExpired` / `OfferRevoked` | offer status changed | — (the application `StatusChanged` covers the outcome) |
| `AppealFiled` | `RecruitmentAppeal` added (HR or the candidate on `/careers/my`) | — |
| `AppealDecided` | appeal `Pending` → decided | `APPEAL_DECIDED` (outcome label only); a result objection (`Kind = ResultObjection`, PLAN-31) → `OBJECTION_DECIDED` |
| `AdmissionCardReady` (PLAN-31) | `ExamSeatingService.IssueAdmissionCardsAsync`, one per seated paper | `ADMISSION_CARD_READY` |
| `ResultsPublished` (PLAN-31) | `CompetitionResultsService.PublishAsync`, one per application of the published version | `RESULTS_PUBLISHED` (no score, no rank) |
| `CompetitionAllocated` / `CompetitionReserve` / `CompetitionNotSuccessful` (PLAN-31) | `CompetitionAllocationService.FinalizeAsync` | `COMPETITION_ALLOCATED` / `COMPETITION_RESERVE` (until date) / `COMPETITION_NOT_SUCCESSFUL` |
| `CompetitionReserveRecalled` (PLAN-31) | `CompetitionReserveService` recall onto a vacated requisition | `COMPETITION_RESERVE_RECALLED` |

PLAN-31: for a competition application the generic `StatusChanged` → `Rejected` (kind `CompetitionResult`) and
→ `ReserveListed` messages are suppressed (the finalize events above carry them); other rejections of a competition
application (cancellation, reserve expiry) keep `APP_REJECTED`. The event type `ObjectionDecided` is mapped to
`OBJECTION_DECIDED` but not recorded today (the `AppealDecided` path carries objections). No PLAN-31 bus contract was
added: an allocated candidate's hire publishes `ICandidateAccepted` v4 unchanged (`RequisitionId` = the allocated requisition).

Not an event: the `/careers/my` one-time code (`EventType = OtpRequested` on its `CandidateNotification` row) is sent
synchronously by `CandidateOtpService` and never queued. The same events drive the candidate timeline
(`CandidatePublicStatusProjection`).

## 6. Messaging infrastructure

| Concern | Configuration |
|---------|---------------|
| Retry | `MassTransit:RetryCount` / `RetryIntervalSeconds` (default 3 × 5s) |
| Correlation | `X-Correlation-ID` on HTTP publish via `CorrelationIdFlow` (publish pipe `ApplyOutboundCorrelation` sets the header from `CorrelationIdFlow`, else `Activity.Current.Id`, when absent); `CorrelationIdConsumeFilter` restores it on consume (header, else MassTransit `CorrelationId`) into `CorrelationIdFlow` and the Serilog `LogContext`. HR.Contracts inbound consumers also call `ApplyExecutionContext` (header, else `MessageId`; the body `CorrelationId` is not read). **PLAN-33 finding (follow-up):** on the `ICandidateAccepted` success path HR.Contracts applies the header to its execution context but persists it in no column, and `ProcessCandidateAcceptedHandler` writes no log line on that path (it logs only for internal mobility or an unresolved contract type) — the E2E traces the hire through the gateway audit and the lineage columns instead (`acceptance-evidence/AC-HCM-33/db-checks.json`, `correlation.gap`) |
| Outbox | HR.Contracts, HR.Core, Payroll DbContexts |
| DLQ | RabbitMQ `*_error` queues — [RABBITMQ_OPERATIONS.md](./RABBITMQ_OPERATIONS.md) |
| Versioning | Bump `SchemaVersion`; consumers skip unsupported via `EventSchemaVersion` |
