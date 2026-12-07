# AC-28 file scan: clean downloads, EICAR is Infected and refused (FILE-002)

- Persona: `a-file-custodian`
- Correlation ID: `65203093-314f-4cb2-b7cf-86458ae87911`
- HTTP observations: `4`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/e07063af-78c4-43a7-9e80-0ccb336933f3/download` -> `200`
- `POST /api/files` -> `201`
- `GET /api/files/6a47e499-37ee-4bb6-b02b-eb62237da1ae/download` -> `409`
