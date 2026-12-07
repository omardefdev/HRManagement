# AC-08 quarantine: a pre-migration orphan quarantined, its operations refused, resolved to agency A, then allowed

- Persona: `platform-admin`
- Correlation ID: `a10bb45f-491f-4491-ab47-73cd9d6026ae`
- HTTP observations: `5`

## Observed requests

- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/e0656ce4-0142-4878-a16e-da78100453a1` -> `409`
- `POST /api/hr-core/api/tenant-quarantine/fceb3766-8583-4070-8785-222eaeb44e59/resolve` -> `200`
- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/e0656ce4-0142-4878-a16e-da78100453a1` -> `200`
