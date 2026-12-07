# AC-37 journey rebuild: br1-mgr's scoped lookup is in the rebuilt journey with its answer

- Persona: `platform-admin`
- Correlation ID: `1a01f86f-fd87-4064-8ba7-f93f07b0d498`
- HTTP observations: `2`

## Observed requests

- `GET /api/hr-core/api/lookup/employees` -> `200`
- `GET /api/platform/audit/journey/1a01f86f-fd87-4064-8ba7-f93f07b0d498` -> `200`
