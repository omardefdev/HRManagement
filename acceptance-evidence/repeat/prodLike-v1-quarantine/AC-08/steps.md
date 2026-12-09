# AC-08 quarantine: a pre-migration orphan quarantined, its operations refused, resolved to agency A, then allowed

- Persona: `platform-admin`
- Correlation ID: `28d66a98-9977-4081-a335-f40a8afb7799`
- HTTP observations: `5`

## Observed requests

- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/c51de51f-b142-4bef-9c92-0df340bb4f76` -> `409`
- `POST /api/hr-core/api/tenant-quarantine/3e0042e8-3b45-46f3-8460-2affc89d0f02/resolve` -> `200`
- `GET /api/hr-core/api/tenant-quarantine?resolved=false` -> `200`
- `PATCH /api/hr-core/api/employees/c51de51f-b142-4bef-9c92-0df340bb4f76` -> `200`
