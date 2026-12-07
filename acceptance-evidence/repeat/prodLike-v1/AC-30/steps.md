# AC-30 a file reference needs the reference scope: allowed with it, refused without it and nothing written (IAM-004)

- Persona: `a-file-custodian`
- Correlation ID: `d13805c7-3f4c-408d-85ac-1a5f31d1ef1d`
- HTTP observations: `3`

## Observed requests

- `POST /api/files` -> `201`
- `POST /api/files/ee245c4c-10b3-4b39-8375-c87ea8eaf8a2/references` -> `200`
- `POST /api/files/ee245c4c-10b3-4b39-8375-c87ea8eaf8a2/references` -> `401`
