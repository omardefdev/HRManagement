# AC-28 file scan: clean downloads, EICAR is Infected and refused (FILE-002)

- Persona: `a-file-custodian`
- Correlation ID: `4c849d02-1663-4035-a544-b02b211834cb`
- HTTP observations: `4`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/d760db85-5f67-4ab5-b7e4-b40c542d9b30/download` -> `200`
- `POST /api/files` -> `201`
- `GET /api/files/ccfcb315-65a2-41a8-ad53-4eb45073acfa/download` -> `409`
