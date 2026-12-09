# AC-37 journey rebuild: br1-mgr's scoped lookup is in the rebuilt journey with its answer

- Persona: `platform-admin`
- Correlation ID: `4e6b3190-7c62-43cc-a159-25f5217511cc`
- HTTP observations: `2`

## Observed requests

- `GET /api/hr-core/api/lookup/employees` -> `200`
- `GET /api/platform/audit/journey/4e6b3190-7c62-43cc-a159-25f5217511cc` -> `200`
