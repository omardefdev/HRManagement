# AC-27 DSAR access for an employee: fulfilled, masked, hashed, stored (PRV-002 / GOV-001)

- Persona: `a-compliance`
- Correlation ID: `6e7b585e-1414-4ccb-8849-9b67e2575062`
- HTTP observations: `3`

## Observed requests

- `POST /api/compliance/api/dsar` -> `201`
- `POST /api/compliance/api/dsar/6ddbc88f-2ef4-458f-b2c3-f62ffcd2056b/status` -> `200`
- `POST /api/compliance/api/dsar/6ddbc88f-2ef4-458f-b2c3-f62ffcd2056b/fulfill` -> `200`
