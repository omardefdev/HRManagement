# AC-27 DSAR access for an employee: fulfilled, masked, hashed, stored (PRV-002 / GOV-001)

- Persona: `a-compliance`
- Correlation ID: `4a3bc0ae-8927-4914-8f92-2fd234660de0`
- HTTP observations: `3`

## Observed requests

- `POST /api/compliance/api/dsar` -> `201`
- `POST /api/compliance/api/dsar/05b0ccbf-30be-48be-93ab-902b4ffadf67/status` -> `200`
- `POST /api/compliance/api/dsar/05b0ccbf-30be-48be-93ab-902b4ffadf67/fulfill` -> `200`
