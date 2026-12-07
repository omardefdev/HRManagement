# AC-28 file scan: clean downloads, EICAR is Infected and refused (FILE-002)

- Persona: `a-file-custodian`
- Correlation ID: `3cd854e2-e1ec-44ab-a410-90a45cf25e24`
- HTTP observations: `4`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/c9ad4a0d-c160-4d45-b79a-e276ae0bd80e/download` -> `200`
- `POST /api/files` -> `201`
- `GET /api/files/10c4886b-c962-4584-98e7-276ebdf6196c/download` -> `409`
