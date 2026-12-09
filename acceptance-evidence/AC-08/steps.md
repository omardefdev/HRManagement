# AC-08 quarantine: a pre-migration orphan quarantined, its operations refused, resolved to agency A, then allowed

- Persona: `platform-admin`
- Correlation ID: `e6ba9e59-08ec-4def-98b8-1be1f200cabf`
- HTTP observations: `5`

## Observed requests

- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/d13c2889-ddec-4053-8496-cab641c0fe82` -> `409`
- `POST /api/hr-core/api/tenant-quarantine/4ba79c7a-335b-4fb4-b73a-299bcaa94e9a/resolve` -> `200`
- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/d13c2889-ddec-4053-8496-cab641c0fe82` -> `200`
