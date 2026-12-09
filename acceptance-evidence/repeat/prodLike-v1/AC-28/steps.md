# AC-28 file scan: clean downloads, EICAR is Infected and refused (FILE-002)

- Persona: `a-file-custodian`
- Correlation ID: `96e91284-bf17-457f-b115-8400db2984cf`
- HTTP observations: `4`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/084aae58-cddb-417f-b766-362644b755da/download` -> `200`
- `POST /api/files` -> `201`
- `GET /api/files/547bde9e-43a8-4c3e-9d1e-bbe06f1a2556/download` -> `409`
