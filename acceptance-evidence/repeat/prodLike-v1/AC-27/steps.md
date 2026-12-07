# AC-27 DSAR access for an employee: fulfilled, masked, hashed, stored (PRV-002 / GOV-001)

- Persona: `a-compliance`
- Correlation ID: `be24667e-deb3-42f3-8276-2fcbb60592c0`
- HTTP observations: `3`

## Observed requests

- `POST /api/compliance/api/dsar` -> `201`
- `POST /api/compliance/api/dsar/0d30b63c-996f-427a-b15d-8b351e9de1c2/status` -> `200`
- `POST /api/compliance/api/dsar/0d30b63c-996f-427a-b15d-8b351e9de1c2/fulfill` -> `200`
