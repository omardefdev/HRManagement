# svc-compliance erases with dsar.subject.erase; dsar.subject.read alone is refused

- Persona: `svc-compliance`
- Correlation ID: `7a90b33f-96da-4325-8fbb-3a0e08e55a9f`
- HTTP observations: `2`

## Observed requests

- `POST /api/internal/dsar-subjects/candidates/{id}/anonymize` -> `403`
- `POST /api/internal/dsar-subjects/candidates/{id}/anonymize` -> `200`
