# AC-30 a file reference needs the reference scope: allowed with it, refused without it and nothing written (IAM-004)

- Persona: `a-file-custodian`
- Correlation ID: `64d04e0a-4a45-4cfc-a715-ad3a1534dc32`
- HTTP observations: `3`

## Observed requests

- `POST /api/files` -> `201`
- `POST /api/files/399986ff-c7df-40a0-8efd-9f1bcc70501d/references` -> `200`
- `POST /api/files/399986ff-c7df-40a0-8efd-9f1bcc70501d/references` -> `401`
