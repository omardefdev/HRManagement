# Service Trust Inventory (IAM-004)

Inventory of workload identities, API audiences, scopes, and least-privilege infrastructure accounts.
Secrets are never stored in this file — only environment variable names.

## Keycloak confidential clients (service accounts)

**Moved (PLAN-37):** the client, secret variable, URL, scope and call of every service now live in
[`deploy/wiring/service-wiring.json`](../deploy/wiring/service-wiring.json), rendered as
[SERVICE_WIRING_MATRIX.md](SERVICE_WIRING_MATRIX.md). `ProductionWiringMatrixTests` keeps compose, k8s, Keycloak and
the server allow-lists in step with it. Edit the JSON, not a table here.

Gateway remains the only interactive OIDC client (`hr-gateway-client`, secret `KEYCLOAK_HR_GATEWAY_CLIENT_SECRET`).
Service clients use `client_credentials` only.

## API resource audiences

The callers of each audience follow from the scopes in [SERVICE_WIRING_MATRIX.md](SERVICE_WIRING_MATRIX.md) (PLAN-37); the table below is the historical IAM-004 view.
The live evidence of the boundary is acceptance, not this table: `AC-S2S-42` (PLAN-42, positive and negative between services on the prod-like stack) and `AC-30` (svc-hr-core with the reference scope adds a file reference on File.Storage directly; svc-payroll, with no File.Storage scope, gets no token File.Storage accepts: 401, nothing written), from `main`'s run (PLAN-65).

| Resource API | Audience | Valid callers |
|--------------|----------|---------------|
| Auth.Directory internal sync | `api-auth-directory` | `svc-it-infra`, `svc-hr-core` |
| HR.Core lookup | `api-hr-core` | `svc-payroll`, `svc-hr-movements`, `svc-admin-logistics`, `svc-hr-contracts`, `svc-compliance`, `svc-auth-directory`, `svc-it-infra` (PLAN-85: this scope alone for what its forms pick), interactive users via gateway |
| File.Storage references | `api-file-storage` | `svc-hr-core`, `svc-hr-contracts`, `svc-hr-training`, `svc-idcard`, `svc-records-archive` |
| Payroll pay grades (HCM-027) | `api-payroll` | `svc-hr-core` |
| File.Storage service upload (PLAN-30) | `api-file-storage` | `svc-hr-core` |

Configure on each resource server:

```json
"ServiceIdentity": {
  "ApiAudience": "api-hr-core"
}
```

and/or `Keycloak:AdditionalValidAudiences=api-hr-core`.

## Scopes

| Scope | Endpoint | Policy |
|-------|----------|--------|
| `directory.sync` | `POST /api/internal/directory/sync-employee` | `Service.DirectorySync` |
| `hr-core.lookup` | `/api/lookup/**` (S2S) | `HrCore.Lookup` |
| `hr-core.lookup` | `POST /api/lookup/employees/by-ids`, `GET /api/lookup/org-units`, `POST /api/lookup/org-units/by-ids`, `GET /api/lookup/regime-transitions`, `GET /api/lookup/reference-data/{kind}/{code}` (S2S, PLAN-85) | `HrCore.Lookup`. A service asks them while it saves a form, for the values a person picked (`HrCorePickedValueSource`): in the request's agency, nothing kept between two requests, and no answer refuses the save |
| `hr-core.lookup` | `/api/internal/service-regime/**` | `Service.HrCoreInternal` (PLAN-42): service account + scope + `svc-hr-contracts`, `svc-hr-movements`, `svc-payroll` |
| `hr-core.lookup` | `GET /api/internal/employees/{id}/lifecycle-flags` | `Service.HrCoreLifecycle` (PLAN-42): service account + scope + `svc-hr-contracts`, `svc-hr-movements` |
| `hr-core.workflow` | `POST /api/workflow-instances` (S2S) | `HrCoreWrite` / service scope |
| `hr-core.workflow` | `POST /api/internal/policies/enforce` | `Service.PolicyEnforce` (PLAN-42): service account + scope + owner of a domain; the action checks the domain |
| `hr-core.workflow` | `POST /api/internal/codes/generate`, `/preview` | `Service.CodeGenerate` (PLAN-42): service account + scope + owner of a kind; the action checks the kind |
| `dsar.subject.read` | `GET /api/internal/dsar-subjects/**` | `Service.DsarSubjectRead` |
| `dsar.subject.erase` | `POST /api/internal/dsar-subjects/candidates/{id}/anonymize` | `Service.DsarSubjectErase` (PLAN-42): `svc-compliance` alone; the class policy still asks for `dsar.subject.read` too |
| `file-storage.references` | `POST/DELETE /api/files/{id}/references` | `Service.FileStorageReferences` |
| `payroll.grades.read` | `GET /api/internal/pay-grades/{gradeCode}?asOf=yyyy-MM-dd` (Payroll) | `Service.PayrollGradeLookup` — service account + scope + client `svc-hr-core` only |
| `payroll.agency-import.read` | `POST /api/internal/agency-import/presence` (Payroll) | `Service.PayrollAgencyImport` (PLAN-82): service account + scope + client `svc-hr-core` only; it answers numbers and the ids of who lacks something, never a salary |
| `hr-contracts.lookup` | `POST /api/internal/agency-import/presence` (HR.Contracts) | `Service.ContractsAgencyImport` (PLAN-82): service account + scope + client `svc-hr-core` only; it answers numbers and the ids of who lacks something |
| `file-storage.service-upload` | `POST /api/files/service-upload`, `POST /api/files/service-upload/metadata`, `GET /api/files/service-upload/{fileId}/content` (File.Storage) | `Service.FileStorageServiceUpload` — service account + scope + client `svc-hr-core` only |

### `payroll.grades.read` (HCM-027)

- **Purpose:** HR.Core validates an offer's salary against the grade bounds of the Payroll salary scale active at the proposed
  start date (`PayGradeLookupInternalController`).
- **Tenant:** HR.Core's `ForwardTenantHandler` sends the request tenant in `X-Tenant-ID`; Payroll's `TenantIdMiddleware`
  and EF tenant query filters (plus RLS) scope the read — no tenant bypass. Background callers set the record's tenant
  (`TenantIdFlow`) before calling.
- **Keycloak:** client scope `payroll.grades.read` with audience `api-payroll`, optional scope of `svc-hr-core`
  (`scripts/sync-keycloak-dev-realm.ps1`). HR.Core must request it: `ServiceIdentity__Scope=file-storage.references payroll.grades.read`.
- **Configuration:** `Integration__PayrollBaseUrl` on HR.Core (dev/acceptance compose only). When empty, HR.Core registers
  `UnavailablePayrollGradeLookup` and offers need a salary justification (unverified exception offers).
- **Failure mode:** 5 s timeout; any transport error or non-404 failure is treated as *unavailable*, never as *not found*.

### `file-storage.service-upload` (PLAN-30, FS-030)

- **Purpose:** anonymous candidates cannot call File.Storage, so HR.Core relays their documents with its service identity
  (`FilesServiceUploadController`). Only the `CandidateDocument` constraint profile is accepted (5 MiB; `.pdf`, `.jpg`,
  `.jpeg`, `.png`; magic bytes checked); the file goes through the normal quarantine bucket and scan queue.
- **Ownership:** the upload creates a grant `HolderType=Service`, `HolderId=<caller client id>`, `Module=hr-core`,
  `Visibility=Module`. Metadata and content are served only for files holding a non-revoked Service grant of the calling
  client in the request tenant (the grant's 24 h expiry is not applied); content only when `ScanStatus=Clean`; anything
  else is 404. The new scope grants nothing on `FilesApiController` (`ModuleFileStorage` still needs `file-storage.references`).
- **Tenant:** service tokens carry no `tenant_id`; the caller sends `X-Tenant-ID` (400 when missing).
- **Keycloak:** client scope `file-storage.service-upload` with audience `api-file-storage`, optional scope of `svc-hr-core`
  (`scripts/sync-keycloak-dev-realm.ps1`; not in the realm JSON, like `payroll.grades.read`). HR.Core requests it through
  `ServiceIdentity__Scope` from the wiring matrix (shared compose files and k8s, PLAN-37). Run the sync **before** HR.Core
  requests the scope: Keycloak refuses a token for an unlinked scope (`invalid_scope`), which breaks every HR.Core S2S call.
- **Gateway caller proof:** none. PLAN-42: a service token passes on its own, and no service holds what makes a proof.

## Gateway proof (PLAN-42)

The gateway alone holds the ECDSA private key (`GatewayCallerProof__PrivateKeyPem`); every module holds the public key. A user request needs a v2 proof bound to its token, and it works once. A service account needs none. `api/internal/*` stays exempt because every route there is service-only (`S2s042InternalRoutesAreServiceOnlyTests`). See [ADR-S2S-042](ADR-S2S-042-trust-boundary.md). Secrets per container: [S2S_SECRET_MATRIX.md](S2S_SECRET_MATRIX.md).

## PostgreSQL roles (per database)

| Service | Database | App role | Migrator role |
|---------|----------|----------|---------------|
| HR.Core | `hr_core_db` | `hr_core_app` | `hr_core_migrator` |
| HR.Contracts | `hr_contracts_db` | `hr_contracts_app` | `hr_contracts_migrator` |
| HR.Health | `hr_health_db` | `hr_health_app` | `hr_health_migrator` |
| HR.Movements | `hr_movements_db` | `hr_movements_app` | `hr_movements_migrator` |
| HR.Training | `hr_training_db` | `hr_training_app` | `hr_training_migrator` |
| Payroll | `payroll_db` | `payroll_app` | `payroll_migrator` |
| IDCard | `idcard_db` | `idcard_app` | `idcard_migrator` |
| Records.Archive | `archive_db` | `archive_app` | `archive_migrator` |
| Admin.Logistics | `admin_db` | `admin_app` | `admin_migrator` |
| IT.Infra | `it_infra_db` | `it_infra_app` | `it_infra_migrator` |
| Dev.Analytics | `analytics_db` | `analytics_app` | `analytics_migrator` |
| Compliance | `compliance_db` | `compliance_app` | `compliance_migrator` |
| Auth.Directory | `auth_directory_db` | `auth_directory_app` | `auth_directory_migrator` |
| File.Storage | `file_storage_db` | `file_storage_app` | `file_storage_migrator` |
| Gateway audit | `gateway_audit_db` | `gateway_audit_app` | `gateway_audit_migrator` |

Env pattern: `POSTGRES_HR_CORE_APP_PASSWORD`, etc. See `docker/init-service-roles.sql`.

## RabbitMQ users

| Service | Username | Configure/write/read |
|---------|----------|----------------------|
| Each service | `mq_<service>` (e.g. `mq_payroll`) | configure = read = own endpoint prefix + shared message-type, fault and bus names; write `.*` (PLAN-38, `deploy/bootstrap/rabbitmq-users.json`) |

Shared `RABBITMQ_DEFAULT_USER` is **admin-only** (bootstrap). Application services must use `RabbitMQ__Username` / `RabbitMQ__Password` per service.

## MinIO

| Principal | Access | Buckets |
|-----------|--------|---------|
| `MINIO_ROOT_*` | Bootstrap / console only | all |
| `MINIO_FILESTORAGE_ACCESS_KEY` | File.Storage app only | `hr-core`, `hr-contracts`, `idcard`, `records-archive`, `file-storage` |

Do **not** inject MinIO keys into unrelated services.

## Allowed S2S HTTP calls (allowlist)

| From | To | Path | Scope |
|------|-----|------|-------|
| IT.Infra | Auth.Directory | `/api/internal/directory/sync-employee` | `directory.sync` |
| Payroll | HR.Core | `/api/lookup/**` | `hr-core.lookup` |
| HR.Core / Contracts / Training / IDCard / Archive | File.Storage (via Gateway) | `/api/files/{id}/references` | `file-storage.references` |
| HR.Core | File.Storage (direct) | `/api/files/service-upload/**` | `file-storage.service-upload` |

Any other service→service HTTP call is denied by default (no client / no scope).

### Where `hr-core.workflow` is accepted (PLAN-51, D-51-4)

| Endpoint (HR.Core, direct) | Policy | Owners |
|----------------------------|--------|--------|
| `POST api/workflow-instances`, `POST …/{id}/cancel`, `GET …/{id}/external-status` | `Workflow.ExternalStart` (also its `[ModulePolicyOverride]`) | the owning service of the type (checked per request) |
| `POST api/internal/codes/generate`, `…/preview` | `Service.CodeGenerate` | the owner of the code kind (`CodeKindOwners`) |
| `POST api/internal/policies/enforce` | `Service.PolicyEnforce` | the owner of the policy domain (`PolicyDomainOwners`) |

`HrCore.Write` has no service branch any more (hr-admin, hr-core): a service account writes nothing in HR.Core's records. The reads of
§5 rule 1 keep their service branch (`Module.HrCore`, `HrCore.ReadOnly`, `Workflow.DefinitionRead`). `HrCore.BranchOperation` is gone.
`Iam051DirectServiceWriteTests` calls every HR.Core endpoint of the wiring inventory as its client and full scope set, and proves that a
service with `hr-core.workflow` reaches no other HR.Core write. `scripts/iam051-validate.ps1` refuses a policy that starts accepting the scope.

### Evidence ingest (PLAN-51, D-51-5)

`Service.EvidenceIngest` (`POST api/platform/evidence/artifacts` on the gateway) admits a service account with `evidence.ingest` whose
client is listed in `Evidence:IngestClients`, **empty by default (nobody)**. No client of the repository publishes evidence today; a CI
publisher is added there by configuration.

## Rotation

Rotating `ServiceIdentity__ClientSecret` for one service invalidates only that client's tokens.
Other services continue uninterrupted. See `docs/SERVICE_SECRET_ROTATION.md`.
