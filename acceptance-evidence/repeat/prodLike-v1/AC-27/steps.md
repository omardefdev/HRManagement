# AC-27 DSAR access for an employee: fulfilled, masked, hashed, stored (PRV-002 / GOV-001)

- Persona: `a-compliance`
- Correlation ID: `d5a2ce16-4221-46b9-8172-1dcc13e2de86`
- HTTP observations: `3`

## Observed requests

- `POST /api/compliance/api/dsar` -> `201`
- `POST /api/compliance/api/dsar/9154ff83-0963-43d5-8b14-9c3728d95b5e/status` -> `200`
- `POST /api/compliance/api/dsar/9154ff83-0963-43d5-8b14-9c3728d95b5e/fulfill` -> `200`
