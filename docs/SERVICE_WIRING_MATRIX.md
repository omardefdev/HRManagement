# Service wiring matrix (generated)

> Generated from `deploy/wiring/service-wiring.json` by `scripts/int037-render-wiring-doc.ps1`. Do not edit by hand:
> change the JSON and re-run the script. `ProductionWiringMatrixTests` fails when this file is stale.

## Contract for later plans (PLAN-37, P-8)

Any plan that adds a service-to-service client, call or scope, changes a server policy for an endpoint that a
service calls, or removes a registration updates `deploy/wiring/service-wiring.json` **in the same commit**.
`ProductionWiringMatrixTests` enforces it: code -> matrix (every registration and URL key), matrix -> server
policies (every call passes with its scope and fails without it; allow-lists admit only matrix callers), matrix ->
deployment (both production compose chains and k8s), prod-like parity, and the Keycloak scripts.
`scripts/int037-wiring-check.ps1` repeats the deployment check on the rendered `docker compose config` and
`kubectl kustomize` output. Known follow-ups: PLAN-42 (`dsar.subject.erase`, new `api/internal/*` policies, a
secret per service, an authenticated legal-hold gate), PLAN-46 (approval start from IDCard and Compliance),
PLAN-50 (the internal delegation endpoint), PLAN-39 (the production realm generated from this matrix).
PLAN-49 removed the policy-enforce registration from the eight services that never called it: only the owner of a
governed policy domain registers it (`PolicyDomainCatalog`), and `Pol049PolicyDomainCatalogTests` holds that.

## Services

| Service | Keycloak client | Secret variable | URLs | Scopes | Legal packs |
|---|---|---|---|---|---|
| `hr-gateway` | (no service identity; OIDC `hr-gateway-client`) | - | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__AuthDirectoryBaseUrl=http://auth-directory-web:8080` | - | - |
| `hr-core-web` | `svc-hr-core` | `SVC_HR_CORE_CLIENT_SECRET` | `Integration__PayrollBaseUrl=http://payroll-web:8080`, `Integration__HrContractsBaseUrl=http://hr-contracts-web:8080`, `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `file-storage.references`, `payroll.grades.read`, `file-storage.service-upload`, `hr-contracts.lookup`, `payroll.agency-import.read` | `syr003-service-regimes-v1` |
| `hr-contracts-web` | `svc-hr-contracts` | `SVC_HR_CONTRACTS_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `hr-core.workflow`, `hr-core.lookup`, `file-storage.references` | `syr003-service-regimes-v1` |
| `hr-movements-web` | `svc-hr-movements` | `SVC_HR_MOVEMENTS_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__HrContractsBaseUrl=http://hr-contracts-web:8080`, `Integration__PayrollBaseUrl=http://payroll-web:8080` | `hr-core.lookup`, `hr-contracts.lookup`, `payroll.movement-preview` | `syr003-service-regimes-v1` |
| `payroll-web` | `svc-payroll` | `SVC_PAYROLL_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080` | `hr-core.lookup` | - |
| `idcard-web` | `svc-idcard` | `SVC_IDCARD_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `hr-core.workflow`, `file-storage.references`, `hr-core.lookup` | - |
| `records-archive-web` | `svc-records-archive` | `SVC_RECORDS_ARCHIVE_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `hr-core.workflow`, `file-storage.references`, `hr-core.lookup` | - |
| `admin-logistics-web` | `svc-admin-logistics` | `SVC_ADMIN_LOGISTICS_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `hr-core.lookup`, `hr-core.workflow`, `file-storage.references` | - |
| `it-infra-web` | `svc-it-infra` | `SVC_IT_INFRA_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Services__AuthDirectory__BaseUrl=http://auth-directory-web:8080` | `hr-core.workflow`, `directory.sync`, `hr-core.lookup` | - |
| `compliance-web` | `svc-compliance` | `SVC_COMPLIANCE_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__PayrollBaseUrl=http://payroll-web:8080`, `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `hr-core.lookup`, `hr-core.workflow`, `dsar.subject.read`, `dsar.subject.erase`, `file-storage.references` | `syr003-service-regimes-v1` |
| `auth-directory-web` | `svc-auth-directory` | `SVC_AUTH_DIRECTORY_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080` | `hr-core.lookup` | - |
| `hr-health-web` | `svc-hr-health` | `SVC_HR_HEALTH_CLIENT_SECRET` | `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `file-storage.references` | - |
| `hr-training-web` | `svc-hr-training` | `SVC_HR_TRAINING_CLIENT_SECRET` | `Integration__HrCoreBaseUrl=http://hr-core-web:8080`, `Integration__FileStorageBaseUrl=http://file-storage-web:8080` | `file-storage.references`, `hr-core.lookup` | - |
| `dev-analytics-web` | `svc-dev-analytics` | `SVC_DEV_ANALYTICS_CLIENT_SECRET` | - | - | - |
| `file-storage-web` | (none) | - | - | - | - |

## Calls

| Caller | Registration | Endpoint | Target | Server policies | Scope | Note |
|---|---|---|---|---|---|---|
| `hr-core-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `hr-core-web` | `AddPayrollGradeLookup` | `GET /api/internal/pay-grades/{gradeCode}` | payroll-web | `ServicePolicies.PayrollGradeLookup` | `payroll.grades.read` |  |
| `hr-core-web` | `AddCandidateDocumentUploadClient` | `POST /api/files/service-upload` | file-storage-web | `ServicePolicies.FileStorageServiceUpload` | `file-storage.service-upload` |  |
| `hr-core-web` | `AddAgencyPresenceClient` | `POST /api/internal/agency-import/presence` | payroll-web | `ServicePolicies.PayrollAgencyImportS2S` | `payroll.agency-import.read` |  |
| `hr-core-web` | `AddAgencyPresenceClient` | `POST /api/internal/agency-import/presence` | hr-contracts-web | `ServicePolicies.ContractsAgencyImportS2S` | `hr-contracts.lookup` |  |
| `hr-contracts-web` | `AddHrCodeGeneration` | `POST /api/internal/codes/generate` | hr-core-web | `ServicePolicies.CodeGenerate` | `hr-core.workflow` |  |
| `hr-contracts-web` | `AddHrPolicyEnforceClient` | `POST /api/internal/policies/enforce` | hr-core-web | `ServicePolicies.PolicyEnforceS2S` | `hr-core.workflow` |  |
| `hr-contracts-web` | `AddHrCoreLookupClient` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `hr-contracts-web` | `AddHrCoreActiveRegimeClient` | `POST /api/internal/service-regime/active-regimes` | hr-core-web | `ServicePolicies.HrCoreActiveRegimeS2S` | `hr-core.lookup` |  |
| `hr-contracts-web` | `AddEmployeeLifecycleGate` | `GET /api/internal/employees/{employeeId}/lifecycle-flags` | hr-core-web | `ServicePolicies.HrCoreLifecycleS2S` | `hr-core.lookup` |  |
| `hr-contracts-web` | `AddHrCoreServiceRecordClient` | `GET /api/internal/employees/{employeeId}/service-record` | hr-core-web | `ServicePolicies.HrCoreServiceRecordS2S` | `hr-core.lookup` |  |
| `hr-contracts-web` | `AddWorkflowApprovalClient` | `POST /api/workflow-instances` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `hr-contracts-web` | `AddWorkflowApprovalClient` | `POST /api/workflow-instances/{id}/cancel` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `hr-contracts-web` | `AddWorkflowApprovalClient` | `GET /api/workflow-instances/{id}/external-status` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `hr-contracts-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `hr-contracts-web` | `AddHrCoreAgencyDirectory` | `GET /api/internal/agencies` | hr-core-web | `ServicePolicies.HrCoreAgencyDirectory` | `hr-core.lookup` |  |
| `hr-contracts-web` | `AddHrCorePickedValues` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCoreActiveRegimeClient` | `POST /api/internal/service-regime/active-regimes` | hr-core-web | `ServicePolicies.HrCoreActiveRegimeS2S` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCoreApprovalDelegationClient` | `GET /api/internal/approval-delegations/active` | hr-core-web | `ServicePolicies.ApprovalDelegationRead` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCoreAgencyDirectory` | `GET /api/internal/agencies` | hr-core-web | `ServicePolicies.HrCoreAgencyDirectory` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCoreMovementEligibilityClient` | `GET /api/internal/employees/{employeeId}/movement-eligibility` | hr-core-web | `ServicePolicies.HrCoreMovementEligibilityS2S` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCoreMovementEligibilityClient` | `GET /api/internal/employees/{employeeId}/active-sanctions` | hr-core-web | `ServicePolicies.HrCoreLifecycleS2S` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrContractsOpenSeparationClient` | `GET /api/internal/employees/{employeeId}/open-separation` | hr-contracts-web | `ServicePolicies.ContractsOpenSeparationS2S` | `hr-contracts.lookup` |  |
| `hr-movements-web` | `AddPayrollMovementPayPreviewClient` | `GET /api/internal/movement-pay-preview` | payroll-web | `ServicePolicies.PayrollMovementPreviewS2S` | `payroll.movement-preview` |  |
| `hr-movements-web` | `AddPayrollMovementPayPreviewClient` | `GET /api/internal/movement-pay-preview/grades` | payroll-web | `ServicePolicies.PayrollMovementPreviewS2S` | `payroll.movement-preview` |  |
| `hr-movements-web` | `AddHrCorePickedValues` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCorePickedValues` | `GET /api/lookup/org-units` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCorePickedValues` | `POST /api/lookup/org-units/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `hr-movements-web` | `AddHrCorePickedValues` | `GET /api/lookup/regime-transitions` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `payroll-web` | `AddHrCoreLookupClient` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `payroll-web` | `AddHrCoreServiceRegimeClient` | `POST /api/internal/service-regime/payroll-blockers` | hr-core-web | `ServicePolicies.HrCoreInternalS2S` | `hr-core.lookup` |  |
| `payroll-web` | `AddHrCoreServiceRecordClient` | `GET /api/internal/employees/{employeeId}/service-record` | hr-core-web | `ServicePolicies.HrCoreServiceRecordS2S` | `hr-core.lookup` |  |
| `payroll-web` | `AddHrCoreReferenceClient` | `GET /api/lookup/reference-data/{kind}/{code}` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `payroll-web` | `AddHrCoreAgencyDirectory` | `GET /api/internal/agencies` | hr-core-web | `ServicePolicies.HrCoreAgencyDirectory` | `hr-core.lookup` |  |
| `payroll-web` | `AddHrCorePickedValues` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `payroll-web` | `AddHrCorePickedValues` | `GET /api/lookup/reference-data/{kind}/{code}` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `idcard-web` | `AddHrCodeGeneration` | `POST /api/internal/codes/generate` | hr-core-web | `ServicePolicies.CodeGenerate` | `hr-core.workflow` |  |
| `idcard-web` | `AddHrCoreEmployeeStatusClient` | `GET /api/internal/employees/{employeeId}/status` | hr-core-web | `ServicePolicies.HrCoreEmployeeStatusS2S` | `hr-core.lookup` |  |
| `idcard-web` | `AddHrPolicyEnforceClient` | `POST /api/internal/policies/enforce` | hr-core-web | `ServicePolicies.PolicyEnforceS2S` | `hr-core.workflow` |  |
| `idcard-web` | `AddWorkflowApprovalClient` | `POST /api/workflow-instances` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `idcard-web` | `AddWorkflowApprovalClient` | `POST /api/workflow-instances/{id}/cancel` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `idcard-web` | `AddWorkflowApprovalClient` | `GET /api/workflow-instances/{id}/external-status` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `idcard-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `records-archive-web` | `AddHrCodeGeneration` | `POST /api/internal/codes/generate` | hr-core-web | `ServicePolicies.CodeGenerate` | `hr-core.workflow` |  |
| `records-archive-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `records-archive-web` | `AddHrCoreLookupClient` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `admin-logistics-web` | `AddHrCodeGeneration` | `POST /api/internal/codes/generate` | hr-core-web | `ServicePolicies.CodeGenerate` | `hr-core.workflow` |  |
| `admin-logistics-web` | `AddHrPolicyEnforceClient` | `POST /api/internal/policies/enforce` | hr-core-web | `ServicePolicies.PolicyEnforceS2S` | `hr-core.workflow` |  |
| `admin-logistics-web` | `AddHrCoreLookupClient` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `admin-logistics-web` | `AddHrCoreWorkflowClient` | `POST /api/workflow-instances` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `admin-logistics-web` | `AddHrCoreWorkflowClient` | `POST /api/workflow-instances/{id}/cancel` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `admin-logistics-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `admin-logistics-web` | `AddHrCoreAgencyDirectory` | `GET /api/internal/agencies` | hr-core-web | `ServicePolicies.HrCoreAgencyDirectory` | `hr-core.lookup` |  |
| `admin-logistics-web` | `AddHrCorePickedValues` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `it-infra-web` | `AddDirectorySyncClient` | `POST /api/internal/directory/sync-employee` | auth-directory-web | `ServicePolicies.DirectorySync` | `directory.sync` |  |
| `it-infra-web` | `AddHrCodeGeneration` | `POST /api/internal/codes/generate` | hr-core-web | `ServicePolicies.CodeGenerate` | `hr-core.workflow` |  |
| `it-infra-web` | `AddHrCorePickedValues` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `compliance-web` | `AddComplianceDsarCollector` | `GET /api/internal/dsar-subjects/{employeeId}` | hr-core-web | `ServicePolicies.DsarSubjectRead` | `dsar.subject.read` |  |
| `compliance-web` | `AddComplianceDsarCollector` | `GET /api/internal/dsar-subjects/{employeeId}` | payroll-web | `ServicePolicies.DsarSubjectRead` | `dsar.subject.read` |  |
| `compliance-web` | `AddComplianceDsarCollector` | `GET /api/internal/dsar-subjects/{employeeId}/files` | file-storage-web | `ServicePolicies.DsarSubjectRead` | `dsar.subject.read` |  |
| `compliance-web` | `AddHrDsarDeletion` | `POST /api/internal/dsar-subjects/candidates/{applicationId}/anonymize` | hr-core-web | `ServicePolicies.DsarSubjectErase` | `dsar.subject.erase` |  |
| `compliance-web` | `AddHrCodeGeneration` | `POST /api/internal/codes/generate` | hr-core-web | `ServicePolicies.CodeGenerate` | `hr-core.workflow` |  |
| `compliance-web` | `AddHrCoreLookupClient` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `compliance-web` | `AddWorkflowApprovalClient` | `POST /api/workflow-instances` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `compliance-web` | `AddWorkflowApprovalClient` | `POST /api/workflow-instances/{id}/cancel` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `compliance-web` | `AddWorkflowApprovalClient` | `GET /api/workflow-instances/{id}/external-status` | hr-core-web | `HrManagementPolicies.WorkflowExternalStart` | `hr-core.workflow` |  |
| `compliance-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `compliance-web` | `AddHrCoreAgencyDirectory` | `GET /api/internal/agencies` | hr-core-web | `ServicePolicies.HrCoreAgencyDirectory` | `hr-core.lookup` |  |
| `compliance-web` | `AddHrCoreActiveRegimeClient` | `POST /api/internal/service-regime/active-regimes` | hr-core-web | `ServicePolicies.HrCoreActiveRegimeS2S` | `hr-core.lookup` |  |
| `compliance-web` | `AddHrCorePickedValues` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `auth-directory-web` | `AddHrCoreLookupClient` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `auth-directory-web` | `AddHrCoreAgencyDirectory` | `GET /api/internal/agencies` | hr-core-web | `ServicePolicies.HrCoreAgencyDirectory` | `hr-core.lookup` |  |
| `auth-directory-web` | `AddHrCorePickedValues` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `auth-directory-web` | `AddHrCorePickedValues` | `GET /api/lookup/org-units` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |
| `hr-health-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `hr-training-web` | `AddHrFileReferenceClient` | `POST /api/files/{fileId}/references` | file-storage-web | `HrManagementPolicies.ModuleFileStorage`, `ServicePolicies.FileStorageReferences` | `file-storage.references` |  |
| `hr-training-web` | `AddHrCoreLookupClient` | `POST /api/lookup/employees/by-ids` | hr-core-web | `HrManagementPolicies.HrCoreLookup` | `hr-core.lookup` |  |

## Registrations

| Registration | Defined in | URL keys | Registered by |
|---|---|---|---|
| `AddHrCodeGeneration` | `src/Shared/HRManagement.ServiceDefaults/CodeGeneration/CodeGenerationClient.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `idcard-web`, `records-archive-web`, `admin-logistics-web`, `it-infra-web`, `compliance-web` |
| `AddHrPolicyEnforceClient` | `src/Shared/HRManagement.ServiceDefaults/Policy/PolicyEnforceClient.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `idcard-web`, `admin-logistics-web` |
| `AddHrCoreLookupClient` | `src/Shared/HRManagement.ServiceDefaults/Integration/HrCoreLookupClient.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `payroll-web`, `records-archive-web`, `admin-logistics-web`, `compliance-web`, `auth-directory-web`, `hr-training-web` |
| `AddHrCoreActiveRegimeClient` | `src/Shared/HRManagement.ServiceDefaults/Integration/HrCoreActiveRegimeClient.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `hr-movements-web`, `compliance-web` |
| `AddHrCoreApprovalDelegationClient` | `src/Shared/HRManagement.ServiceDefaults/Delegation/HttpApprovalDelegationLookup.cs` | `Integration__HrCoreBaseUrl` | `hr-movements-web` |
| `AddHrCoreServiceRegimeClient` | `src/Shared/HRManagement.ServiceDefaults/Integration/HrCoreServiceRegimeClient.cs` | `Integration__HrCoreBaseUrl` | `payroll-web` |
| `AddHrDsarDeletion` | `src/Shared/HRManagement.ServiceDefaults/Privacy/DsarDeletionOrchestrator.cs` | `Integration__HrCoreBaseUrl` | `compliance-web` |
| `AddHrCoreAgencyDirectory` | `src/Shared/HRManagement.ServiceDefaults/Tenancy/KnownTenants.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `hr-movements-web`, `payroll-web`, `admin-logistics-web`, `compliance-web`, `auth-directory-web` |
| `AddHrFileReferenceClient` | `src/Shared/HRManagement.ServiceDefaults/FileReferenceClient.cs` | `Integration__FileStorageBaseUrl` | `hr-core-web`, `hr-contracts-web`, `idcard-web`, `records-archive-web`, `admin-logistics-web`, `compliance-web`, `hr-health-web`, `hr-training-web` |
| `AddPayrollGradeLookup` | `src/Services/HRCore/HR.Core.Infrastructure/Integration/PayrollGradeLookup.cs` | `Integration__PayrollBaseUrl` | `hr-core-web` |
| `AddAgencyPresenceClient` | `src/Services/HRCore/HR.Core.Infrastructure/Integration/AgencyPresenceClient.cs` | `Integration__PayrollBaseUrl`, `Integration__HrContractsBaseUrl` | `hr-core-web` |
| `AddCandidateDocumentUploadClient` | `src/Services/HRCore/HR.Core.Web/Services/CandidateDocumentUploadClient.cs` | `Integration__FileStorageBaseUrl` | `hr-core-web` |
| `AddComplianceDsarCollector` | `src/Services/Compliance/Compliance.Infrastructure/Privacy/HttpDsarSubjectSources.cs` | `Integration__HrCoreBaseUrl`, `Integration__PayrollBaseUrl`, `Integration__FileStorageBaseUrl` | `compliance-web` |
| `AddHrCoreWorkflowClient` | `src/Services/AdminLogistics/Admin.Logistics.Infrastructure/DependencyInjection.cs` | `Integration__HrCoreBaseUrl` | `admin-logistics-web` |
| `AddWorkflowApprovalClient` | `src/Shared/HRManagement.ServiceDefaults/Workflow/CrossService/WorkflowApprovalClientExtensions.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `idcard-web`, `compliance-web` |
| `AddDirectorySyncClient` | `src/Services/ITInfrastructure/IT.Infra.Infrastructure/Integration/HttpDirectoryEntrySyncClient.cs` | `Services__AuthDirectory__BaseUrl` | `it-infra-web` |
| `AddEmployeeLifecycleGate` | `src/Services/HRContracts/HR.Contracts.Infrastructure/DependencyInjection.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web` |
| `AddHrCoreServiceRecordClient` | `src/Shared/HRManagement.ServiceDefaults/Integration/HrCoreServiceRecordClient.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `payroll-web` |
| `AddHrCoreReferenceClient` | `src/Shared/HRManagement.ServiceDefaults/Integration/HrCoreReferenceClient.cs` | `Integration__HrCoreBaseUrl` | `payroll-web` |
| `AddHrCorePickedValues` | `src/Shared/HRManagement.ServiceDefaults/Input/HrCorePickedValueSource.cs` | `Integration__HrCoreBaseUrl` | `hr-contracts-web`, `hr-movements-web`, `payroll-web`, `admin-logistics-web`, `it-infra-web`, `compliance-web`, `auth-directory-web` |
| `AddHrCoreEmployeeStatusClient` | `src/Services/IDCard/IDCard.Infrastructure/Services/HrCoreEmployeeStatusClient.cs` | `Integration__HrCoreBaseUrl` | `idcard-web` |
| `AddHrCoreMovementEligibilityClient` | `src/Services/HRMovements/HR.Movements.Infrastructure/Services/EmployeeMovementEligibilityCheck.cs` | `Integration__HrCoreBaseUrl` | `hr-movements-web` |
| `AddHrContractsOpenSeparationClient` | `src/Services/HRMovements/HR.Movements.Infrastructure/Services/EmployeeMovementEligibilityCheck.cs` | `Integration__HrContractsBaseUrl` | `hr-movements-web` |
| `AddPayrollMovementPayPreviewClient` | `src/Services/HRMovements/HR.Movements.Infrastructure/Services/MovementPayEstimateClient.cs` | `Integration__PayrollBaseUrl` | `hr-movements-web` |

## Scopes

| Scope | Audiences | Granted to | Description |
|---|---|---|---|
| `hr-core.lookup` | `api-hr-core` | `svc-hr-contracts`, `svc-hr-movements`, `svc-payroll`, `svc-idcard`, `svc-records-archive`, `svc-admin-logistics`, `svc-it-infra`, `svc-compliance`, `svc-auth-directory`, `svc-hr-training` | HR.Core employee lookup (S2S) |
| `hr-core.workflow` | `api-hr-core` | `svc-hr-contracts`, `svc-idcard`, `svc-records-archive`, `svc-admin-logistics`, `svc-it-infra`, `svc-compliance` | HR.Core workflow + code generation (S2S) |
| `file-storage.references` | `api-file-storage` | `svc-hr-core`, `svc-hr-contracts`, `svc-idcard`, `svc-records-archive`, `svc-admin-logistics`, `svc-compliance`, `svc-hr-health`, `svc-hr-training` | File.Storage reference registration (S2S) |
| `dsar.subject.read` | `api-hr-core`, `api-payroll`, `api-file-storage` | `svc-compliance` | Compliance DSAR subject collection (S2S) |
| `dsar.subject.erase` | `api-hr-core` | `svc-compliance` | Compliance erases a DSAR candidate in HR.Core (S2S, PLAN-42) |
| `payroll.grades.read` | `api-payroll` | `svc-hr-core` | HR.Core offer salary bounds from Payroll pay grades (S2S, HCM-027) |
| `file-storage.service-upload` | `api-file-storage` | `svc-hr-core` | HR.Core relays candidate document uploads to File.Storage (S2S, PLAN-30) |
| `directory.sync` | `api-auth-directory` | `svc-it-infra` | Auth.Directory synchronization (S2S) |
| `evidence.ingest` | `hr-gateway-client` | - | Gateway evidence ingestion (S2S) |
| `hr-contracts.lookup` | `api-hr-contracts` | `svc-hr-core`, `svc-hr-movements` | HR.Movements reads whether an employee has an open separation record in HR.Contracts (S2S, PLAN-72) |
| `payroll.agency-import.read` | `api-payroll` | `svc-hr-core` | HR.Core reads which employees and units of an imported batch Payroll holds, in numbers (S2S, PLAN-82) |
| `payroll.movement-preview` | `api-payroll` | `svc-hr-movements` | HR.Movements reads Payroll's estimate of a transfer's pay effect and the grades in force, before the approval (S2S, PLAN-73) |

## Allow-list entries without a call (not widened; removal is PLAN-42)


## Legal packs

- `syr003-service-regimes-v1`: source `docs/syr/service-regimes.json`, shipped as `seed-packs/syr003-service-regimes-v1/regimes.json` in `hr-core-web`, `hr-contracts-web`, `hr-movements-web`, `compliance-web`
