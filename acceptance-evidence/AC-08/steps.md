# AC-08 quarantine: a pre-migration orphan quarantined, its operations refused, resolved to agency A, then allowed

- Persona: `platform-admin`
- Correlation ID: `f336e699-e544-41fd-aecf-b04a0d83f359`
- HTTP observations: `5`

## Observed requests

- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/10bbdc15-899f-4691-b411-f6a26ab98405` -> `409`
- `POST /api/hr-core/api/tenant-quarantine/d8ec3e7e-a856-4201-96f4-cd95f7823678/resolve` -> `200`
- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/10bbdc15-899f-4691-b411-f6a26ab98405` -> `200`
