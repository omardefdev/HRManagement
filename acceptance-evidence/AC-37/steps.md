# AC-37 journey rebuild: br1-mgr's scoped lookup is in the rebuilt journey with its answer

- Persona: `platform-admin`
- Correlation ID: `7142d324-7d2d-43da-8195-226dd44bebfd`
- HTTP observations: `2`

## Observed requests

- `GET /api/hr-core/api/lookup/employees` -> `200`
- `GET /api/platform/audit/journey/7142d324-7d2d-43da-8195-226dd44bebfd` -> `200`
