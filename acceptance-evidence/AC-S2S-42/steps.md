# svc-compliance erases with dsar.subject.erase; dsar.subject.read alone is refused

- Persona: `svc-compliance`
- Correlation ID: `cfbba11c-79ab-4f9e-b6b7-abe5824e146d`
- HTTP observations: `2`

## Observed requests

- `POST /api/internal/dsar-subjects/candidates/{id}/anonymize` -> `403`
- `POST /api/internal/dsar-subjects/candidates/{id}/anonymize` -> `200`
